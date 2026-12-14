using System.Text;
using HomeHub.Api.Data;
using HomeHub.Api.Dtos;
using HomeHub.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HomeHub.Api.Controllers;

[ApiController]
[Route("api/event-types")]
public class EventTypesController : ControllerBase
{
    private readonly HomeHubDbContext _dbContext;

    public EventTypesController(HomeHubDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    [HttpGet]
    public async Task<ActionResult<List<EventTypeDto>>> GetEventTypes()
    {
        var eventTypes = await _dbContext.EventTypes
            .AsNoTracking()
            .OrderBy(e => e.Id)
            .Select(EventTypeDto.Projection)
            .ToListAsync();

        return Ok(eventTypes);
    }

    [HttpPost]
    public async Task<IActionResult> CreateEventType([FromBody] SaveEventTypeRequest request)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        var error = Validate(name, request.Color);
        if (error is not null)
            return BadRequest(error);

        if (await _dbContext.EventTypes.AnyAsync(e => e.Name == name))
            return Conflict("이미 사용 중인 일정 유형 이름입니다.");

        var eventType = new EventType { Name = name, Color = request.Color, IsSystem = false };
        _dbContext.EventTypes.Add(eventType);

        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, TableName: "event_types" })
        {
            return Conflict("이미 사용 중인 일정 유형 이름입니다.");
        }

        return StatusCode(StatusCodes.Status201Created,
            new EventTypeDto(eventType.Id, eventType.Name, eventType.Color, eventType.IsSystem));
    }

    [HttpPut("{id:long}")]
    public async Task<IActionResult> UpdateEventType([FromRoute] long id, [FromBody] SaveEventTypeRequest request)
    {
        var eventType = await _dbContext.EventTypes.FindAsync(id);
        if (eventType is null)
            return NotFound();

        if (eventType.IsSystem)
            return Conflict("시스템 일정 유형은 수정할 수 없습니다.");

        var name = request.Name?.Trim() ?? string.Empty;
        var error = Validate(name, request.Color);
        if (error is not null)
            return BadRequest(error);

        if (await _dbContext.EventTypes.AnyAsync(e => e.Id != id && e.Name == name))
            return Conflict("이미 사용 중인 일정 유형 이름입니다.");

        eventType.Name = name;
        eventType.Color = request.Color;

        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return NotFound();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, TableName: "event_types" })
        {
            return Conflict("이미 사용 중인 일정 유형 이름입니다.");
        }

        return NoContent();
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> DeleteEventType([FromRoute] long id)
    {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync();

        var eventType = await _dbContext.EventTypes.FindAsync(id);
        if (eventType is null)
            return NotFound();

        if (eventType.IsSystem)
            return Conflict("시스템 일정 유형은 삭제할 수 없습니다.");

        var defaultTypeId = await _dbContext.EventTypes
            .Where(e => e.IsSystem && e.Name == EventType.DefaultName)
            .Select(e => (long?)e.Id)
            .SingleOrDefaultAsync();

        if (defaultTypeId is null)
            return Problem("기본 일정 유형이 설정되어 있지 않습니다.");

        try
        {
            await _dbContext.CalendarEvents
                .Where(e => e.EventTypeId == id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(e => e.EventTypeId, defaultTypeId.Value));

            _dbContext.EventTypes.Remove(eventType);
            await _dbContext.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return NotFound();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            return Conflict("일정 유형에 대한 참조가 변경되었습니다. 다시 시도해 주세요.");
        }

        return NoContent();
    }

    private static string? Validate(string name, string? color)
    {
        if (name.Length == 0 || name.EnumerateRunes().Count() > 100)
            return "일정 유형 이름은 1자 이상 100자 이하여야 합니다.";

        if (color is not null && color.EnumerateRunes().Count() > 20)
            return "일정 유형 색상은 20자 이하여야 합니다.";

        return null;
    }
}
