using HomeHub.Api.Controllers;
using HomeHub.Api.Data;
using HomeHub.Api.Dtos;
using HomeHub.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HomeHub.Api.Tests.Controllers;

public class CalendarEventsControllerTests
{
    private const long DefaultTypeId = 42;
    private static readonly DateOnly EventDate = new(2026, 11, 27);

    [Fact]
    public async Task 유효한_생성_요청은_일정을_저장하고_생성_결과를_반환한다()
    {
        await using var db = CreateDbContext();
        var controller = new CalendarEventsController(db);
        var request = new CreateCalendarEventRequest
        {
            Title = " Family dinner ",
            StartDate = EventDate,
            EndDate = EventDate,
            IsAllDay = true
        };

        var result = await controller.CreateEvent(request);

        var created = Assert.IsType<CreatedAtActionResult>(result);
        Assert.Equal(nameof(CalendarEventsController.GetEvent), created.ActionName);
        var saved = await db.CalendarEvents.AsNoTracking().SingleAsync();
        Assert.Equal(saved.Id, Assert.IsType<long>(created.RouteValues!["id"]));
        Assert.Equal("Family dinner", saved.Title);
        Assert.Equal(DefaultTypeId, saved.EventTypeId);
        Assert.Null(saved.ImportSourceId);
    }

    [Fact]
    public async Task 기간_조회는_요청한_기간과_겹치는_일정을_반환한다()
    {
        await using var db = CreateDbContext();
        var controller = new CalendarEventsController(db);
        var overlapping = await AddEventAsync(db, EventDate.AddDays(-1), EventDate);
        await AddEventAsync(db, EventDate.AddDays(1), EventDate.AddDays(1));

        var result = await controller.GetEvents(EventDate, EventDate);

        var ok = Assert.IsType<OkObjectResult>(result);
        var item = Assert.Single(Assert.IsAssignableFrom<IEnumerable<CalendarEventDto>>(ok.Value));
        Assert.Equal(overlapping.Id, item.Id);
        Assert.Equal(DefaultTypeId, item.EventTypeId);
        Assert.Equal(EventType.DefaultName, item.EventTypeName);
    }

    [Fact]
    public async Task 존재하지_않는_일정을_조회하면_찾을_수_없음_결과를_반환한다()
    {
        await using var db = CreateDbContext();
        var controller = new CalendarEventsController(db);

        var result = await controller.GetEvent(42);

        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task 유효한_수정_요청은_변경을_저장하고_본문_없는_성공_결과를_반환한다()
    {
        await using var db = CreateDbContext();
        var controller = new CalendarEventsController(db);
        var existing = await AddEventAsync(db, EventDate, EventDate);
        var request = new UpdateCalendarEventRequest
        {
            Title = "Rescheduled",
            StartDate = EventDate.AddDays(1),
            EndDate = EventDate.AddDays(1),
            IsAllDay = true
        };

        var result = await controller.UpdateEvent(existing.Id, request);

        Assert.IsType<NoContentResult>(result);
        var saved = await db.CalendarEvents.AsNoTracking().SingleAsync();
        Assert.Equal("Rescheduled", saved.Title);
        Assert.Equal(request.StartDate, saved.StartDate);
    }

    [Fact]
    public async Task 잘못된_시간으로_수정하면_잘못된_요청_결과를_반환하고_일정을_유지한다()
    {
        await using var db = CreateDbContext();
        var controller = new CalendarEventsController(db);
        var existing = await AddEventAsync(db, EventDate, EventDate);
        var request = new UpdateCalendarEventRequest
        {
            Title = "Rescheduled",
            StartDate = EventDate,
            EndDate = EventDate,
            StartTime = new TimeOnly(9, 0),
            EndTime = new TimeOnly(9, 0)
        };

        var result = await controller.UpdateEvent(existing.Id, request);

        Assert.IsType<BadRequestObjectResult>(result);
        var saved = await db.CalendarEvents.AsNoTracking().SingleAsync();
        Assert.Equal("Original event", saved.Title);
    }

    [Fact]
    public async Task 존재하는_일정을_삭제하면_일정을_제거하고_본문_없는_성공_결과를_반환한다()
    {
        await using var db = CreateDbContext();
        var controller = new CalendarEventsController(db);
        var existing = await AddEventAsync(db, EventDate, EventDate);

        var result = await controller.DeleteEvent(existing.Id);

        Assert.IsType<NoContentResult>(result);
        Assert.False(await db.CalendarEvents.AnyAsync());
    }

    [Fact]
    public async Task 일정_등록과_수정에서_존재하지_않는_유형을_거부한다()
    {
        await using var db = CreateDbContext();
        var controller = new CalendarEventsController(db);
        var existing = await AddEventAsync(db, EventDate, EventDate);
        var create = new CreateCalendarEventRequest
        {
            Title = "New event", StartDate = EventDate, EndDate = EventDate,
            IsAllDay = true, EventTypeId = 999
        };
        var update = new UpdateCalendarEventRequest
        {
            Title = "Changed event", StartDate = EventDate, EndDate = EventDate,
            IsAllDay = true, EventTypeId = 999
        };

        Assert.IsType<BadRequestObjectResult>(await controller.CreateEvent(create));
        Assert.IsType<BadRequestObjectResult>(await controller.UpdateEvent(existing.Id, update));
        var saved = await db.CalendarEvents.AsNoTracking().SingleAsync();
        Assert.Equal("Original event", saved.Title);
        Assert.Equal(DefaultTypeId, saved.EventTypeId);
    }

    private static HomeHubDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<HomeHubDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new HomeHubDbContext(options);
        db.EventTypes.Add(new EventType { Id = DefaultTypeId, Name = EventType.DefaultName, IsSystem = true });
        db.SaveChanges();
        return db;
    }

    private static async Task<CalendarEvent> AddEventAsync(
        HomeHubDbContext db, DateOnly startDate, DateOnly endDate)
    {
        var entity = CalendarEvent.Create("Original event", null, startDate, endDate, null, null, true, null);
        entity.EventTypeId = DefaultTypeId;
        db.CalendarEvents.Add(entity);
        await db.SaveChangesAsync();
        return entity;
    }
}
