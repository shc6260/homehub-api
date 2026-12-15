using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace HomeHub.Api.Dtos;

public record ScheduleImportRequest(
    long EventTypeId,
    [Required] string ImportSourceName,
    [Required, MinLength(1)] ConfirmedScheduleDto[] Schedules);


public sealed record ApplyScheduleImportRequest(
    long EventTypeId,
    string ImportSourceName,
    ConfirmedScheduleDto[] Schedules,
    [Required, MaxLength(512)] string PreviewToken)
    : ScheduleImportRequest(EventTypeId, ImportSourceName, Schedules);

public sealed record ConfirmedScheduleDto(
    DateOnly Date,
    string? Title,
    string? StartTime,
    string? EndTime,
    [Required] string WorkStatus,
    bool IsExcluded);

public sealed record ImportSourceDto(long Id, string Name);

[JsonConverter(typeof(JsonStringEnumConverter<ScheduleImportAction>))]
public enum ScheduleImportAction { INSERT, UPDATE, UNCHANGED, DELETE, NONE, SKIP, CONFLICT }

public sealed record ImportEventDto(long Id, long EventTypeId, string Title, DateOnly StartDate, DateOnly EndDate,
    TimeOnly? StartTime, TimeOnly? EndTime, bool IsAllDay, string? Description, string? Color,
    DateTime CreatedAt, DateTime UpdatedAt);

public sealed record ScheduleImportRow(DateOnly Date, ImportEventDto[] ExistingSchedules,
    ConfirmedScheduleDto ProposedSchedule, DateOnly? ProposedEndDate, ScheduleImportAction Action);

public sealed record ScheduleImportCounts(int Inserted, int Updated, int Deleted, int Unchanged,
    int Skipped, int Conflicts, int None);

public sealed record ScheduleImportPreview(long? ImportSourceId, string ImportSourceName, bool WillCreateImportSource,
    ScheduleImportRow[] Rows, ScheduleImportCounts Counts, string? PreviewToken);

public sealed record ScheduleImportResult(ImportSourceDto ImportSource, bool CreatedImportSource,
    ScheduleImportCounts Counts);
