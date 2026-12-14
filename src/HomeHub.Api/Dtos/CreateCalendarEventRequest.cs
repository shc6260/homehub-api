using System.ComponentModel.DataAnnotations;
using HomeHub.Api.Models;

public class CreateCalendarEventRequest
{
    [Required]
    [StringLength(200)]
    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    public TimeOnly? StartTime { get; set; }

    public TimeOnly? EndTime { get; set; }

    public bool IsAllDay { get; set; }

    public string? Color { get; set; }

    public long? EventTypeId { get; set; }

     public CalendarEvent ToEntity()
    {
        return CalendarEvent.Create(
            Title,
            Description,
            StartDate,
            EndDate,
            StartTime,
            EndTime,
            IsAllDay,
            Color);
    }
}