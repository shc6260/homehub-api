using System;
using HomeHub.Api.Data;
using HomeHub.Api.Dtos;
using HomeHub.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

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

        if (request.EventTypeId is long eventTypeId)
        {
            if (!await _dbContext.EventTypes.AnyAsync(e => e.Id == eventTypeId))
                return BadRequest("존재하지 않는 일정 유형입니다.");

            calendarEvent.EventTypeId = eventTypeId;
        }
        else
        {
            var defaultTypeId = await _dbContext.EventTypes
                .Where(e => e.IsSystem && e.Name == EventType.DefaultName)
                .Select(e => (long?)e.Id)
                .SingleOrDefaultAsync();

            if (defaultTypeId is null)
                return Problem("기본 일정 유형이 설정되어 있지 않습니다.");

            calendarEvent.EventTypeId = defaultTypeId.Value;
        }

        _dbContext.CalendarEvents.Add(calendarEvent);

        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.ForeignKeyViolation, TableName: "events" })
        {
            return Conflict("일정 유형이 변경되었습니다. 다시 조회해 주세요.");
        }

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

        if (request.EventTypeId is long eventTypeId &&
            !await _dbContext.EventTypes.AnyAsync(e => e.Id == eventTypeId))
        {
            return BadRequest("존재하지 않는 일정 유형입니다.");
        }

        try
        {
            request.ApplyTo(calendarEvent);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }

        if (request.EventTypeId is long requestedTypeId)
            calendarEvent.EventTypeId = requestedTypeId;

        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.ForeignKeyViolation, TableName: "events" })
        {
            return Conflict("일정 유형이 변경되었습니다. 다시 조회해 주세요.");
        }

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
