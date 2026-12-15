using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HomeHub.Api.Data;
using HomeHub.Api.Dtos;
using HomeHub.Api.Models;
using HomeHub.Api.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HomeHub.Api.Controllers;

[ApiController]
[Route("api/schedule-imports")]
public sealed class ScheduleImportsController(HomeHubDbContext db, IDataProtectionProvider protection) : ControllerBase
{
    private readonly ITimeLimitedDataProtector _tokens =
        protection.CreateProtector("HomeHub.ScheduleImport.Preview.v1").ToTimeLimitedDataProtector();

    [HttpPost("preview")]
    [ProducesResponseType<ScheduleImportPreview>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Preview(ScheduleImportRequest request, CancellationToken cancellationToken)
    {
        var error = Validate(request, out var sourceName, out var confirmed);
        if (error is not null)
            return BadRequest(error);

        if (!await EventTypeExistsAsync(request.EventTypeId, cancellationToken))
            return BadRequest("존재하지 않는 일정 유형입니다.");

        var plan = await CompareAsync(sourceName, request.EventTypeId, confirmed, cancellationToken);
        var token = plan.Counts.Conflicts == 0
            ? _tokens.Protect(Fingerprint(request.EventTypeId, plan), TimeSpan.FromMinutes(30))
            : null;
        return Ok(plan with { PreviewToken = token });
    }

    [HttpPost("apply")]
    [ProducesResponseType<ScheduleImportResult>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Apply(ApplyScheduleImportRequest request, CancellationToken cancellationToken)
    {
        var error = Validate(request, out var sourceName, out var confirmed);
        if (error is not null)
            return BadRequest(error);

        string fingerprint;
        try
        {
            fingerprint = _tokens.Unprotect(request.PreviewToken);
        }
        catch (CryptographicException)
        {
            return PreviewRequired();
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // The existing API can change these rows and the index is not unique.
            // Block event writes between comparison and commit, including inserts into empty dates.
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE public.events IN SHARE ROW EXCLUSIVE MODE", cancellationToken);

            if (!await EventTypeExistsAsync(request.EventTypeId, cancellationToken))
                return PreviewRequired();

            var plan = await CompareAsync(sourceName, request.EventTypeId, confirmed, cancellationToken);
            if (plan.Counts.Conflicts != 0 || fingerprint != Fingerprint(request.EventTypeId, plan))
                return PreviewRequired();

            var sourceId = plan.ImportSourceId;
            if (sourceId is null)
            {
                var source = new ImportSource { Name = sourceName };
                db.ImportSources.Add(source);
                await db.SaveChangesAsync(cancellationToken);
                sourceId = source.Id;
            }

            foreach (var row in plan.Rows)
            {
                switch (row.Action)
                {
                    case ScheduleImportAction.INSERT:
                        var added = CalendarEvent.Create(row.ProposedSchedule.Title!, null, row.Date,
                            row.ProposedEndDate!.Value, ParseTime(row.ProposedSchedule.StartTime),
                            ParseTime(row.ProposedSchedule.EndTime), false, null);
                        added.EventTypeId = request.EventTypeId;
                        added.ImportSourceId = sourceId;
                        db.CalendarEvents.Add(added);
                        break;
                    case ScheduleImportAction.UPDATE:
                        var updated = (await db.CalendarEvents.FindAsync([row.ExistingSchedules[0].Id], cancellationToken))!;
                        updated.Update(row.ProposedSchedule.Title!, updated.Description, row.Date,
                            row.ProposedEndDate!.Value, ParseTime(row.ProposedSchedule.StartTime),
                            ParseTime(row.ProposedSchedule.EndTime), false, updated.Color);
                        updated.EventTypeId = request.EventTypeId;
                        break;
                    case ScheduleImportAction.DELETE:
                        var deleted = (await db.CalendarEvents.FindAsync([row.ExistingSchedules[0].Id], cancellationToken))!;
                        db.CalendarEvents.Remove(deleted);
                        break;
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Ok(new ScheduleImportResult(new ImportSourceDto(sourceId.Value, sourceName),
                plan.WillCreateImportSource, plan.Counts));
        }
        catch (DbUpdateConcurrencyException)
        {
            return PreviewRequired();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException postgres && IsConflict(postgres))
        {
            return PreviewRequired();
        }
        catch (PostgresException ex) when (IsConflict(ex))
        {
            return PreviewRequired();
        }
    }

    private Task<bool> EventTypeExistsAsync(long id, CancellationToken cancellationToken) =>
        db.EventTypes.AnyAsync(type => type.Id == id, cancellationToken);

    private async Task<ScheduleImportPreview> CompareAsync(string sourceName, long eventTypeId,
        ConfirmedScheduleDto[] confirmed, CancellationToken cancellationToken)
    {
        var sourceId = await db.ImportSources.Where(source => source.Name == sourceName)
            .Select(source => (long?)source.Id).SingleOrDefaultAsync(cancellationToken);
            
        List<ImportEventDto> existingEvents = [];
        if (sourceId is not null)
        {
            var requestedDates = confirmed.Select(schedule => schedule.Date).ToArray();
            existingEvents = await db.CalendarEvents.AsNoTracking()
                .Where(row => row.ImportSourceId == sourceId && requestedDates.Contains(row.StartDate))
                .OrderBy(row => row.Id)
                .Select(row => new ImportEventDto(row.Id, row.EventTypeId, row.Title, row.StartDate, row.EndDate,
                    row.StartTime, row.EndTime, row.IsAllDay, row.Description, row.Color, row.CreatedAt, row.UpdatedAt))
                .ToListAsync(cancellationToken);
        }

        var existingByDate = existingEvents.ToLookup(row => row.StartDate);
        var rows = confirmed
            .Select(proposed => BuildPreviewRow(proposed, existingByDate[proposed.Date].ToArray(), eventTypeId))
            .ToArray();

        var rowsByAction = rows.ToLookup(row => row.Action);
        var summary = new ScheduleImportCounts(
            Inserted: rowsByAction[ScheduleImportAction.INSERT].Count(),
            Updated: rowsByAction[ScheduleImportAction.UPDATE].Count(),
            Deleted: rowsByAction[ScheduleImportAction.DELETE].Count(),
            Unchanged: rowsByAction[ScheduleImportAction.UNCHANGED].Count(),
            Skipped: rowsByAction[ScheduleImportAction.SKIP].Count(),
            Conflicts: rowsByAction[ScheduleImportAction.CONFLICT].Count(),
            None: rowsByAction[ScheduleImportAction.NONE].Count());

        return new ScheduleImportPreview(sourceId, sourceName, sourceId is null, rows, summary, null);
    }

    private static ScheduleImportRow BuildPreviewRow(
        ConfirmedScheduleDto proposed, ImportEventDto[] existing, long eventTypeId)
    {
        var start = ParseTime(proposed.StartTime);
        var end = ParseTime(proposed.EndTime);
        DateOnly? endDate = null;

        if (proposed.WorkStatus == nameof(WorkStatus.WORK) && !proposed.IsExcluded)
            endDate = end < start ? proposed.Date.AddDays(1) : proposed.Date;

        var action = Decide(existing, proposed, eventTypeId, endDate, start, end);
        return new ScheduleImportRow(proposed.Date, existing, proposed, endDate, action);
    }

    private static ScheduleImportAction Decide(ImportEventDto[] existing, ConfirmedScheduleDto proposed,
        long eventTypeId, DateOnly? endDate, TimeOnly? start, TimeOnly? end)
    {
        if (existing.Length > 1)
            return ScheduleImportAction.CONFLICT;
        if (proposed.IsExcluded || proposed.WorkStatus == nameof(WorkStatus.UNCERTAIN))
            return ScheduleImportAction.SKIP;
        if (proposed.WorkStatus == nameof(WorkStatus.OFF))
            return existing.Length == 0 ? ScheduleImportAction.NONE : ScheduleImportAction.DELETE;
        if (existing.Length == 0)
            return ScheduleImportAction.INSERT;

        var row = existing[0];
        return row.Title == proposed.Title && row.EndDate == endDate && row.StartTime == start &&
            row.EndTime == end && row.EventTypeId == eventTypeId && !row.IsAllDay
            ? ScheduleImportAction.UNCHANGED : ScheduleImportAction.UPDATE;
    }

    private static string? Validate(ScheduleImportRequest request, out string sourceName,
        out ConfirmedScheduleDto[] confirmed)
    {
        sourceName = request.ImportSourceName?.Trim() ?? "";
        confirmed = [];
        if (sourceName.Length == 0 || sourceName.EnumerateRunes().Count() > 100 || sourceName.Contains('\0'))
            return "반영 대상 이름은 1자 이상 100자 이하여야 합니다.";
        if (request.EventTypeId <= 0)
            return "일정 유형은 필수입니다.";
        if (request.Schedules is not { Length: > 0 })
            return "확정 일정이 필요합니다.";

        var dates = new HashSet<DateOnly>();
        foreach (var row in request.Schedules)
        {
            if (row is null || row.Date == default || !dates.Add(row.Date))
                return "날짜는 필수이며 같은 날짜를 두 번 제출할 수 없습니다.";
            if (row.WorkStatus is not (nameof(WorkStatus.WORK) or nameof(WorkStatus.OFF) or nameof(WorkStatus.UNCERTAIN)))
                return "근무 상태가 올바르지 않습니다.";

            var start = ParseTime(row.StartTime);
            var end = ParseTime(row.EndTime);
            if ((row.StartTime is not null && start is null) || (row.EndTime is not null && end is null))
                return "출퇴근 시간은 HH:mm 형식이어야 합니다.";
            if (row.WorkStatus == nameof(WorkStatus.OFF) && (start is not null || end is not null))
                return "휴무 일정에는 출퇴근 시간을 입력할 수 없습니다.";
            if (row.IsExcluded || row.WorkStatus != nameof(WorkStatus.WORK))
                continue;

            if (string.IsNullOrWhiteSpace(row.Title) || row.Title.Trim().Length > 200 || row.Title.Contains('\0'))
                return "근무 일정 제목은 1자 이상 200자 이하여야 합니다.";
            if (start is null || end is null || start == end || (row.Date == DateOnly.MaxValue && end < start))
                return "근무 일정의 출퇴근 시간을 확인해 주세요.";
        }

        confirmed = request.Schedules.OrderBy(row => row.Date)
            .Select(row => row with { Title = row.Title?.Trim() }).ToArray();
        return null;
    }

    private static TimeOnly? ParseTime(string? value) =>
        ScheduleExtractionService.TryParseTime(value, out var time) ? time : null;

    private static string Fingerprint(long eventTypeId, ScheduleImportPreview plan) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { eventTypeId, plan })));

    private ObjectResult PreviewRequired() =>
        Problem(statusCode: 409, title: "반영 미리보기를 다시 확인해 주세요.",
            extensions: new Dictionary<string, object?> { ["code"] = "PREVIEW_REQUIRED" });

    private static bool IsConflict(PostgresException ex) => ex.SqlState is
        PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure ||
        ex is { SqlState: PostgresErrorCodes.UniqueViolation, TableName: "import_sources" };
}
