using System.Net;
using System.Net.Http.Json;
using HomeHub.Api.Controllers;
using HomeHub.Api.Data;
using HomeHub.Api.Dtos;
using HomeHub.Api.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace HomeHub.Api.Tests.Integration;

[Trait("Category", "DatabaseIntegration")]
public sealed class ScheduleImportsApiTests(HomeHubWebApplicationFactory factory)
    : IClassFixture<HomeHubWebApplicationFactory>, IAsyncLifetime
{
    private readonly string _name = $"HomeHubImport-{Guid.NewGuid():N}";
    private static readonly DateOnly Day = new(2026, 12, 15);
    private HttpClient _client = null!;
    private long _type;
    private bool _wrote;

    public async Task InitializeAsync()
    {
        factory.StartServer();
        _client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            BaseAddress = factory.ClientOptions.BaseAddress
        };
        await using var scope = factory.Services.CreateAsyncScope();
        _type = await scope.ServiceProvider.GetRequiredService<HomeHubDbContext>().EventTypes
            .Where(row => row.IsSystem && row.Name == EventType.DefaultName).Select(row => row.Id).SingleAsync();
    }

    [Fact]
    public async Task ImportLifecyclePreservesIdsAndProtectedDates()
    {
        var initial = Request(Work(Day), Work(Day.AddDays(1)), Work(Day.AddDays(2)),
            Work(Day.AddDays(3)), Work(Day.AddDays(4)));
        var preview = await PreviewAsync(initial);
        Assert.True(preview.WillCreateImportSource);
        Assert.Equal(5, preview.Counts.Inserted);
        Assert.DoesNotContain(await SourcesAsync(), row => row.Name == _name);

        var created = await ApplyAsync(initial, preview);
        Assert.True(created.CreatedImportSource);
        Assert.Equal(5, created.Counts.Inserted);
        Assert.Equal(_name, created.ImportSource.Name);
        Assert.Contains(created.ImportSource, await SourcesAsync());

        var repeat = await PreviewAsync(initial);
        Assert.Equal(created.ImportSource.Id, repeat.ImportSourceId);
        Assert.Equal(5, repeat.Counts.Unchanged);
        Assert.Equal(0, (await ApplyAsync(initial, repeat)).Counts.Inserted);
        var ids = repeat.Rows.Select(row => Assert.Single(row.ExistingSchedules).Id).ToArray();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeHubDbContext>();
        var other = new ImportSource { Name = _name + "-other" };
        db.ImportSources.Add(other);
        var otherEvent = CalendarEvent.Create(_name + "-other", null, Day, Day, null, null, true, null);
        otherEvent.EventTypeId = _type;
        otherEvent.ImportSource = other;
        var direct = CalendarEvent.Create(_name + "-direct", null, Day, Day, null, null, true, null);
        direct.EventTypeId = _type;
        db.CalendarEvents.AddRange(otherEvent, direct);
        var anotherType = new EventType { Name = _name };
        db.EventTypes.Add(anotherType);
        await db.SaveChangesAsync();

        var change = Request(
            Work(Day) with { EndTime = "06:00", StartTime = "22:00" },
            new(Day.AddDays(1), null, null, null, "OFF", false),
            new(Day.AddDays(2), null, "09:00", null, "UNCERTAIN", false),
            new(Day.AddDays(3), null, null, null, "OFF", true)) with { EventTypeId = anotherType.Id };
        var changes = await PreviewAsync(change);
        Assert.Equal(new ScheduleImportCounts(0, 1, 1, 0, 2, 0, 0), changes.Counts);
        Assert.Equal(Day.AddDays(1), changes.Rows[0].ProposedEndDate);
        Assert.Equal(changes.Counts, (await ApplyAsync(change, changes)).Counts);

        var updated = await db.CalendarEvents.AsNoTracking().SingleAsync(row => row.Id == ids[0]);
        Assert.Equal(anotherType.Id, updated.EventTypeId);
        Assert.Equal(Day.AddDays(1), updated.EndDate);
        Assert.False(await db.CalendarEvents.AnyAsync(row => row.Id == ids[1]));
        var protectedIds = new[] { ids[2], ids[3], ids[4], direct.Id, otherEvent.Id };
        Assert.Equal(5, await db.CalendarEvents.CountAsync(row => protectedIds.Contains(row.Id)));
    }

    [Fact]
    public async Task RejectsStalePreviewAndReportsDuplicateRows()
    {
        var request = Request(Work(Day));
        var initial = await PreviewAsync(request);
        var created = await ApplyAsync(request, initial);
        var preview = await PreviewAsync(request);
        var original = Assert.Single(Assert.Single(preview.Rows).ExistingSchedules);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeHubDbContext>();
        await db.CalendarEvents.Where(row => row.Id == original.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Title, _name + "-changed"));

        using var stale = await PostApplyAsync(request, preview);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal(_name + "-changed", await db.CalendarEvents.Where(row => row.Id == original.Id)
            .Select(row => row.Title).SingleAsync());

        var duplicate = CalendarEvent.Create(_name + "-duplicate", null, Day, Day, null, null, true, null);
        duplicate.EventTypeId = _type;
        duplicate.ImportSourceId = created.ImportSource.Id;
        db.CalendarEvents.Add(duplicate);
        await db.SaveChangesAsync();

        var conflict = await PreviewAsync(request);
        Assert.Equal(1, conflict.Counts.Conflicts);
        Assert.Null(conflict.PreviewToken);
        Assert.Equal(2, Assert.Single(conflict.Rows).ExistingSchedules.Length);
    }

    [Fact]
    public async Task ConcurrentCreationRequiresNewPreviewAndReusesSource()
    {
        var request = Request(Work(Day));
        var firstPreview = await PreviewAsync(request);
        var secondPreview = await PreviewAsync(request);
        var responses = await Task.WhenAll(PostApplyAsync(request, firstPreview), PostApplyAsync(request, secondPreview));
        using var successful = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        using var stale = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        var source = (await ReadAsync<ScheduleImportResult>(successful)).ImportSource;

        var fresh = await PreviewAsync(request);
        Assert.Equal(1, fresh.Counts.Unchanged);
        var repeated = await ApplyAsync(request, fresh);
        Assert.Equal(source, repeated.ImportSource);
        Assert.False(repeated.CreatedImportSource);
    }

    [Fact]
    public async Task FailedEventSaveRollsBackNewSource()
    {
        var request = Request(Work(Day));
        var preview = await PreviewAsync(request);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeHubDbContext>();
        var options = new DbContextOptionsBuilder<HomeHubDbContext>()
            .UseNpgsql(db.Database.GetDbConnection()).AddInterceptors(new FailAfterEventSave()).Options;
        await using var failingDb = new HomeHubDbContext(options);
        var controller = new ScheduleImportsController(failingDb,
            scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>());

        _wrote = true;
        var error = await Assert.ThrowsAsync<DbUpdateException>(() =>
            controller.Apply(ToApply(request, preview), CancellationToken.None));
        Assert.Equal("Injected event save failure.", error.Message);

        Assert.False(await db.ImportSources.AnyAsync(source => source.Name == _name));
        Assert.False(await db.CalendarEvents.AnyAsync(row => row.Title == _name));
    }

    private sealed class FailAfterEventSave : SaveChangesInterceptor
    {
        private int _saves;

        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (++_saves == 2)
                throw new DbUpdateException("Injected event save failure.");

            return ValueTask.FromResult(result);
        }
    }

    private ScheduleImportRequest Request(params ConfirmedScheduleDto[] schedules) => new(_type, $" {_name} ", schedules);
    private ConfirmedScheduleDto Work(DateOnly date) => new(date, _name, "09:00", "18:00", "WORK", false);

    private async Task<ImportSourceDto[]> SourcesAsync() =>
        (await _client.GetFromJsonAsync<ImportSourceDto[]>("/api/import-sources"))!;

    private async Task<ScheduleImportPreview> PreviewAsync(ScheduleImportRequest request)
    {
        using var response = await _client.PostAsJsonAsync("/api/schedule-imports/preview", request);
        return await ReadAsync<ScheduleImportPreview>(response);
    }

    private async Task<ScheduleImportResult> ApplyAsync(ScheduleImportRequest request, ScheduleImportPreview preview)
    {
        using var response = await PostApplyAsync(request, preview);
        return await ReadAsync<ScheduleImportResult>(response);
    }

    private Task<HttpResponseMessage> PostApplyAsync(ScheduleImportRequest request, ScheduleImportPreview preview)
    {
        _wrote = true;
        return _client.PostAsJsonAsync("/api/schedule-imports/apply", ToApply(request, preview));
    }

    private static ApplyScheduleImportRequest ToApply(ScheduleImportRequest request, ScheduleImportPreview preview) =>
        new(request.EventTypeId, request.ImportSourceName, request.Schedules, Assert.IsType<string>(preview.PreviewToken));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Assert.IsType<T>(await response.Content.ReadFromJsonAsync<T>());
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        if (!_wrote)
            return;

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeHubDbContext>();
        await db.CalendarEvents.Where(row => row.Title.StartsWith(_name)).ExecuteDeleteAsync();
        await db.ImportSources.Where(row => row.Name == _name || row.Name == _name + "-other").ExecuteDeleteAsync();
        await db.EventTypes.Where(row => row.Name == _name && !row.IsSystem).ExecuteDeleteAsync();
    }
}
