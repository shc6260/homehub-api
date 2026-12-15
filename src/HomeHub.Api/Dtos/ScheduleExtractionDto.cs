using System.Text.Json.Serialization;

namespace HomeHub.Api.Dtos;

[JsonConverter(typeof(JsonStringEnumConverter<ExtractionStatus>))]
public enum ExtractionStatus { SUCCESS, PARTIAL, FAILED }

[JsonConverter(typeof(JsonStringEnumConverter<ExtractionError>))]
public enum ExtractionError { UNREADABLE_IMAGE, INVALID_DOCUMENT, INCOMPLETE_IMAGE, MISSING_INFORMATION, UNKNOWN }

[JsonConverter(typeof(JsonStringEnumConverter<WorkStatus>))]
public enum WorkStatus { WORK, OFF, UNCERTAIN }

public sealed record ScheduleExtractionDto(
    ExtractionStatus Status,
    ExtractionError? ErrorCode,
    string? ErrorMessage,
    string[] Warnings,
    ExtractedScheduleDto[] Schedules);

public sealed record ExtractedScheduleDto(
    int Month,
    int Day,
    [property: JsonConverter(typeof(JsonStringEnumConverter<DayOfWeek>))] DayOfWeek DayOfWeek,
    string? StartTime,
    string? EndTime,
    string? AttendanceCode,
    WorkStatus WorkStatus);
