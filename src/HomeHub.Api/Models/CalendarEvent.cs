
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HomeHub.Api.Models;

[Table("events", Schema = "public")]
public class CalendarEvent
{
    [Key]
    [Column("id")]
    public long Id { get; set; }

    [Required]
    [Column("title")]
    public string Title { get; set; } = string.Empty;

    [Column("description")]
    public string? Description { get; set; }

    [Required]
    [Column("start_date")]
    public DateOnly StartDate { get; set; }

    [Required]
    [Column("end_date")]
    public DateOnly EndDate { get; set; }

    [Column("start_time")]
    public TimeOnly? StartTime { get; set; }

    [Column("end_time")]
    public TimeOnly? EndTime { get; set; }

    [Required]
    [Column("is_all_day")]
    public bool IsAllDay { get; set; }

    [Column("color")]
    public string? Color { get; set; }

    [Column("event_type_id")]
    public long EventTypeId { get; set; }

    public EventType EventType { get; set; } = null!;

    [Column("import_source_id")]
    public long? ImportSourceId { get; set; }

    public ImportSource? ImportSource { get; set; }

    [Required]
    [Column("created_at")]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public DateTime CreatedAt { get; set; }

    [Required]
    [Column("updated_at")]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public DateTime UpdatedAt { get; set; }

    public static CalendarEvent Create(
     string title,
     string? description,
     DateOnly startDate,
     DateOnly endDate,
     TimeOnly? startTime,
     TimeOnly? endTime,
     bool isAllDay,
     string? color)
    {
        var entity = new CalendarEvent();

        entity.ApplyFields(
            title,
            description,
            startDate,
            endDate,
            startTime,
            endTime,
            isAllDay,
            color);

        return entity;
    }

    public void Update(
        string title,
        string? description,
        DateOnly startDate,
        DateOnly endDate,
        TimeOnly? startTime,
        TimeOnly? endTime,
        bool isAllDay,
        string? color)
    {
        ApplyFields(
            title,
            description,
            startDate,
            endDate,
            startTime,
            endTime,
            isAllDay,
            color);

        UpdatedAt = DateTime.UtcNow;
    }

    private void ApplyFields(
        string title,
        string? description,
        DateOnly startDate,
        DateOnly endDate,
        TimeOnly? startTime,
        TimeOnly? endTime,
        bool isAllDay,
        string? color)
    {
        // 1. 입력 검증
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("제목은 필수입니다.");

        if (startDate == default || endDate == default)
            throw new ArgumentException("시작일과 종료일은 필수입니다.");

        if (startDate > endDate)
            throw new ArgumentException(
                "종료일은 시작일보다 빠를 수 없습니다.");

        if (!isAllDay)
        {
            if (!startTime.HasValue || !endTime.HasValue)
                throw new ArgumentException(
                    "시간 지정 일정은 시작 및 종료 시간이 필요합니다.");

            if (startDate == endDate &&
                startTime.Value >= endTime.Value)
                throw new ArgumentException(
                    "같은 날짜의 종료 시간은 시작 시간보다 늦어야 합니다.");
        }

        // 2. 검증 성공 후 상태 변경
        Title = title.Trim();
        Description = description;
        StartDate = startDate;
        EndDate = endDate;
        StartTime = isAllDay ? null : startTime;
        EndTime = isAllDay ? null : endTime;
        IsAllDay = isAllDay;
        Color = color;
    }
}
