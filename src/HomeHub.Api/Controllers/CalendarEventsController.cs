using System;
using HomeHub.Api.Data;
using HomeHub.Api.Dtos;
using HomeHub.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HomeHub.Api.Controllers;

[ApiController]
[Route("api/calendar-events")]
public class CalendarEventsController : ControllerBase
{
    #region Fields

    private readonly HomeHubDbContext _dbContext;

    #endregion


    #region Constructors

    public CalendarEventsController(HomeHubDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    #endregion


    [HttpGet]
    public async Task<IActionResult> GetEvents(
    [FromQuery] DateOnly startDate,
    [FromQuery] DateOnly endDate)
    {
        if (startDate == default || endDate == default)
            return BadRequest("시작일과 종료일은 필수입니다.");

        if (startDate > endDate)
            return BadRequest("시작일은 종료일보다 클 수 없습니다.");

        var events = await _dbContext.CalendarEvents
            .AsNoTracking()
            .Where(e =>
                e.StartDate <= endDate &&
                e.EndDate >= startDate)
            .OrderBy(e => e.StartDate)
            .ThenBy(e => e.StartTime)
            .Select(CalendarEventDto.Projection)
            .ToListAsync();

        return Ok(events);
    }

    [HttpGet("{id:long}")]
    public async Task<ActionResult<CalendarEventDto>> GetEvent(long id)
    {
        var calendarEvent = await _dbContext.CalendarEvents
            .AsNoTracking()
            .Where(e => e.Id == id)
            .Select(CalendarEventDto.Projection)
            .FirstOrDefaultAsync();

        if (calendarEvent is null)
            return NotFound();

        return Ok(calendarEvent);
    }

    [HttpPost]
    public async Task<IActionResult> CreateEvent(
    [FromBody] CreateCalendarEventRequest request)
    {
        if (request.StartDate == default ||
            request.EndDate == default)
        {
            return BadRequest("시작일과 종료일은 필수입니다.");
        }

        if (request.StartDate > request.EndDate)
            return BadRequest("시작일은 종료일보다 클 수 없습니다.");

        CalendarEvent calendarEvent;
        try
        {
            calendarEvent = request.ToEntity();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }

        _dbContext.CalendarEvents.Add(calendarEvent);

        await _dbContext.SaveChangesAsync();

        return CreatedAtAction(
            nameof(GetEvent),
            new { id = calendarEvent.Id },
            new { calendarEvent.Id }
        );
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> UpdateEvent(
    [FromRoute] long id,
    [FromBody] UpdateCalendarEventRequest request)
    {
        var calendarEvent = await _dbContext.CalendarEvents
            .FirstOrDefaultAsync(e => e.Id == id);

        if (calendarEvent is null)
            return NotFound();

        try
        {
            request.ApplyTo(calendarEvent);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }

        await _dbContext.SaveChangesAsync();

        return NoContent();
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> DeleteEvent(
    [FromRoute] long id)
    {
        var calendarEvent = await _dbContext.CalendarEvents
            .FindAsync(id);

        if (calendarEvent is null)
            return NotFound();

        _dbContext.CalendarEvents.Remove(calendarEvent);

        await _dbContext.SaveChangesAsync();

        return NoContent();
    }
}
