using System;
using System.Linq.Expressions;
using HomeHub.Api.Models;

namespace HomeHub.Api.Dtos;


public class CalendarEventDto
{
    public long Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public DateOnly StartDate { get; set; }

    public DateOnly EndDate { get; set; }

    public TimeOnly? StartTime { get; set; }

    public TimeOnly? EndTime { get; set; }

    public bool IsAllDay { get; set; }

    public string? Color { get; set; }

    public long EventTypeId { get; set; }

    public string EventTypeName { get; set; } = string.Empty;

    public string? EventTypeColor { get; set; }

    public static Expression<Func<CalendarEvent, CalendarEventDto>>
        Projection => e => new CalendarEventDto
        {
            Id = e.Id,
            Title = e.Title,
            Description = e.Description,
            StartDate = e.StartDate,
            EndDate = e.EndDate,
            StartTime = e.StartTime,
            EndTime = e.EndTime,
            IsAllDay = e.IsAllDay,
            Color = e.Color,
            EventTypeId = e.EventTypeId,
            EventTypeName = e.EventType.Name,
            EventTypeColor = e.EventType.Color
        };

    public CalendarEvent ToEntity()
    {
        return new CalendarEvent
        {
            Title = Title,
            Description = Description,
            StartDate = StartDate,
            EndDate = EndDate,
            StartTime = StartTime,
            EndTime = EndTime,
            IsAllDay = IsAllDay,
            Color = Color,
            EventTypeId = EventTypeId
        };
    }
}