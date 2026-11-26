using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HomeHub.Api.Data;
using HomeHub.Api.Dtos;
using HomeHub.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace HomeHub.Api.Tests.Integration;

[Trait("Category", "DatabaseIntegration")]
public sealed class CalendarEventsApiTests(
    HomeHubWebApplicationFactory factory, ITestOutputHelper output)
    : IClassFixture<HomeHubWebApplicationFactory>, IAsyncLifetime
{
    private const string Events = "/api/calendar-events";
    private static readonly DateOnly Day = new(2026, 11, 27);
    private readonly string _marker = $"HomeHubIntegration-{Guid.NewGuid():N}-";
    private readonly HashSet<long> _candidateIds = [];
    private HttpClient _client = null!;
    private bool _sentCreate;

    public Task InitializeAsync()
    {
        factory.StartServer();
        _client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
        {
            BaseAddress = factory.ClientOptions.BaseAddress
        };
        _client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return Task.CompletedTask;
    }

    [Fact]
    public async Task 기간_조회는_겹치는_일정만_반환한다()
    {
        var overlapping = await CreateAsync(NewRequest("overlap", Day.AddDays(-1), Day));
        var outside = await CreateAsync(NewRequest("outside", Day.AddDays(1), Day.AddDays(1)));

        using var response = await _client.GetAsync($"{Events}?startDate=2026-11-27&endDate=2026-11-27");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = await ReadAsync<CalendarEventDto[]>(response);
        var included = Assert.Single(items, item => item.Id == overlapping.Id);
        Assert.Equal(overlapping.Title, included.Title);
        Assert.DoesNotContain(items, item => item.Id == outside.Id);
        Assert.All(items, item => Assert.True(item.StartDate <= Day && item.EndDate >= Day));
    }

    [Theory]
    [InlineData("startDate=2026-11-28&endDate=2026-11-27")]
    [InlineData("startDate=invalid&endDate=2026-11-27")]
    public async Task 잘못된_기간을_조회하면_잘못된_요청으로_응답한다(string query)
    {
        using var response = await _client.GetAsync($"{Events}?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task 유효한_등록_요청은_조회_주소를_반환하고_요청_값을_저장한다()
    {
        var request = NewRequest("create", Day, Day);
        request.Description = "HTTP integration";
        request.IsAllDay = false;
        request.StartTime = new TimeOnly(9, 0);
        request.EndTime = new TimeOnly(10, 30);
        request.Color = "#3B82F6";

        var created = await CreateAsync(request);
        var read = await GetAsync(created.Id);

        Assert.Equal(created.Id, read.Id);
        Assert.Equal(request.Title, read.Title);
        Assert.Equal(request.Description, read.Description);
        Assert.Equal(request.StartDate, read.StartDate);
        Assert.Equal(request.EndDate, read.EndDate);
        Assert.Equal(request.StartTime, read.StartTime);
        Assert.Equal(request.EndTime, read.EndTime);
        Assert.False(read.IsAllDay);
        Assert.Equal(request.Color, read.Color);
        var row = await ReadRowAsync(created.Id);
        Assert.Equal(request.Title, row.Title);
        Assert.Equal(request.StartTime, row.StartTime);
    }

    [Fact]
    public async Task 제목이_길이_제한을_초과하면_검증_오류로_응답한다()
    {
        var request = NewRequest(new string('x', 201), Day, Day);

        using var response = await PostAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await ReadAsync<ValidationProblemDetails>(response);
        Assert.Contains(nameof(request.Title), problem.Errors.Keys, StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("missing date")]
    [InlineData("reversed dates")]
    [InlineData("missing time")]
    [InlineData("equal times")]
    public async Task 잘못된_날짜나_시간으로_등록하면_잘못된_요청으로_응답한다(string scenario)
    {
        var request = NewRequest("invalid", Day, Day);
        switch (scenario)
        {
            case "missing date":
                request.StartDate = default;
                break;
            case "reversed dates":
                request.EndDate = Day.AddDays(-1);
                break;
            case "missing time":
                request.IsAllDay = false;
                request.StartTime = new TimeOnly(9, 0);
                break;
            case "equal times":
                request.IsAllDay = false;
                request.StartTime = request.EndTime = new TimeOnly(9, 0);
                break;
        }

        using var response = await PostAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task 유효한_수정_요청은_변경을_저장하고_수정_시각을_갱신한다()
    {
        var created = await CreateAsync(NewRequest("before", Day, Day));
        var before = await ReadRowAsync(created.Id);
        var request = NewUpdate("after", Day.AddDays(1));

        var updateStarted = DateTime.UtcNow;
        using var response = await _client.PutAsJsonAsync(EventPath(created.Id), request);
        var updateFinished = DateTime.UtcNow;

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var read = await GetAsync(created.Id);
        Assert.Equal(request.Title, read.Title);
        Assert.Equal(request.StartDate, read.StartDate);
        Assert.Equal(request.EndDate, read.EndDate);
        var after = await ReadRowAsync(created.Id);
        Assert.Equal(request.Title, after.Title);
        Assert.Equal(before.CreatedAt, after.CreatedAt);
        Assert.NotEqual(before.UpdatedAt, after.UpdatedAt);
        // PostgreSQL stores timestamps with microsecond precision.
        Assert.InRange(after.UpdatedAt, updateStarted.AddTicks(-10), updateFinished.AddTicks(10));
    }

    [Fact]
    public async Task 잘못된_시간으로_수정하면_잘못된_요청으로_응답하고_저장값을_유지한다()
    {
        var created = await CreateAsync(NewRequest("original", Day, Day));
        var before = await ReadRowAsync(created.Id);
        var request = NewUpdate("invalid-update", Day.AddDays(1));
        request.IsAllDay = false;
        request.StartTime = request.EndTime = new TimeOnly(9, 0);

        using var response = await _client.PutAsJsonAsync(EventPath(created.Id), request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var read = await GetAsync(created.Id);
        Assert.Equal(before.Title, read.Title);
        Assert.Equal(before.StartDate, read.StartDate);
        Assert.True(read.IsAllDay);
        var after = await ReadRowAsync(created.Id);
        Assert.Equal(before.UpdatedAt, after.UpdatedAt);
    }

    [Fact]
    public async Task 일정을_삭제하면_본문_없는_성공으로_응답하고_이후_조회에서_찾을_수_없다()
    {
        var created = await CreateAsync(NewRequest("delete", Day, Day));

        using var response = await _client.DeleteAsync(EventPath(created.Id));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var lookup = await _client.GetAsync(EventPath(created.Id));
        Assert.Equal(HttpStatusCode.NotFound, lookup.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeHubDbContext>();
        Assert.False(await db.CalendarEvents.AnyAsync(row => row.Id == created.Id));
    }

    [Fact]
    public async Task 이미_삭제한_일정을_수정하거나_삭제하면_찾을_수_없음으로_응답한다()
    {
        var created = await CreateAsync(NewRequest("retired", Day, Day));
        var path = EventPath(created.Id);
        using var firstDelete = await _client.DeleteAsync(path);
        Assert.Equal(HttpStatusCode.NoContent, firstDelete.StatusCode);
        using var lookup = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, lookup.StatusCode);

        using var update = await _client.PutAsJsonAsync(path, NewUpdate("missing", Day));
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);

        using var delete = await _client.DeleteAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        if (!_sentCreate)
            return;

        try
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<HomeHubDbContext>();
            var owned = db.CalendarEvents.Where(row => row.Title.StartsWith(_marker));
            _candidateIds.UnionWith(await owned.Select(row => row.Id).ToListAsync());

            if (_candidateIds.Count != 0)
            {
                var ids = _candidateIds.ToArray();
                await owned.Where(row => ids.Contains(row.Id)).ExecuteDeleteAsync();
                var remaining = await db.CalendarEvents.Where(row => ids.Contains(row.Id))
                    .Select(row => row.Id).ToListAsync();
                if (remaining.Count > 0)
                    throw new InvalidOperationException($"Rows still present for candidate IDs: {string.Join(", ", remaining)}.");
            }
        }
        catch (Exception error)
        {
            var ids = _candidateIds.Count == 0 ? "unknown" : string.Join(", ", _candidateIds.Order());
            var message = $"Calendar event cleanup failed. Marker: {_marker}. Candidate IDs: {ids}.";
            output.WriteLine(message);
            throw new InvalidOperationException(message, error);
        }
    }

    private CreateCalendarEventRequest NewRequest(string suffix, DateOnly start, DateOnly end) => new()
    {
        Title = _marker + suffix,
        StartDate = start,
        EndDate = end,
        IsAllDay = true
    };

    private UpdateCalendarEventRequest NewUpdate(string suffix, DateOnly day) => new()
    {
        Title = _marker + suffix,
        StartDate = day,
        EndDate = day,
        IsAllDay = true
    };

    private Task<HttpResponseMessage> PostAsync(CreateCalendarEventRequest request)
    {
        _sentCreate = true;
        output.WriteLine($"Calendar event test marker: {_marker}");
        return _client.PostAsJsonAsync(Events, request);
    }

    private async Task<(long Id, string Title)> CreateAsync(CreateCalendarEventRequest request)
    {
        using var response = await PostAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await ReadAsync<CalendarEventDto>(response);
        _candidateIds.Add(body.Id);
        output.WriteLine($"Created calendar event ID: {body.Id}");

        var row = await ReadRowAsync(body.Id);
        Assert.Equal(request.Title, row.Title);
        Assert.NotNull(response.Headers.Location);
        var location = new Uri(_client.BaseAddress!, response.Headers.Location);
        Assert.Equal(EventPath(body.Id), location.PathAndQuery);
        Assert.Equal(_client.BaseAddress!.Authority, location.Authority);
        return (body.Id, request.Title);
    }

    private async Task<CalendarEventDto> GetAsync(long id)
    {
        using var response = await _client.GetAsync(EventPath(id));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadAsync<CalendarEventDto>(response);
    }

    private async Task<CalendarEvent> ReadRowAsync(long id)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HomeHubDbContext>();
        return await db.CalendarEvents.AsNoTracking()
            .SingleAsync(row => row.Id == id && row.Title.StartsWith(_marker));
    }

    private static string EventPath(long id) => $"{Events}/{id}";

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) where T : class
    {
        var body = await response.Content.ReadFromJsonAsync<T>();
        return Assert.IsType<T>(body);
    }
}
