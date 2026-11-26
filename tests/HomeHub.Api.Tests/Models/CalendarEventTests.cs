using HomeHub.Api.Models;

namespace HomeHub.Api.Tests.Models;

public class CalendarEventTests
{
    private static readonly DateOnly EventDate = new(2026, 11, 27);
    private static readonly TimeOnly Morning = new(9, 0);
    private static readonly TimeOnly Afternoon = new(14, 0);

    [Fact]
    public void 종일_일정을_생성하면_시간_없이_속성을_설정한다()
    {
        var endDate = EventDate.AddDays(1);

        var entity = CalendarEvent.Create("Family trip", "Pack lunch",
            EventDate, endDate, null, null, true, "#44AA66");

        Assert.Equal("Family trip", entity.Title);
        Assert.Equal("Pack lunch", entity.Description);
        Assert.Equal(EventDate, entity.StartDate);
        Assert.Equal(endDate, entity.EndDate);
        Assert.Null(entity.StartTime);
        Assert.Null(entity.EndTime);
        Assert.True(entity.IsAllDay);
        Assert.Equal("#44AA66", entity.Color);
    }

    [Fact]
    public void 시간_지정_일정을_생성하면_날짜와_시간을_유지한다()
    {
        var entity = CalendarEvent.Create("Appointment", null,
            EventDate, EventDate, Morning, Afternoon, false, null);

        Assert.Equal("Appointment", entity.Title);
        Assert.Null(entity.Description);
        Assert.Equal(EventDate, entity.StartDate);
        Assert.Equal(EventDate, entity.EndDate);
        Assert.Equal(Morning, entity.StartTime);
        Assert.Equal(Afternoon, entity.EndTime);
        Assert.False(entity.IsAllDay);
        Assert.Null(entity.Color);
    }

    [Fact]
    public void 일정을_생성하면_제목의_앞뒤_공백을_제거한다()
    {
        const string title = " \tFamily dinner \r\n";

        var entity = CalendarEvent.Create(title, null,
            EventDate, EventDate, null, null, true, null);

        Assert.Equal("Family dinner", entity.Title);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t\r\n")]
    public void 제목이_없으면_생성_시_인수_예외가_발생한다(string? title)
    {
        Assert.Throws<ArgumentException>(() => CalendarEvent.Create(title!, null,
            EventDate, EventDate, null, null, true, null));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 시작일이나_종료일이_기본값이면_생성_시_인수_예외가_발생한다(bool missingStartDate)
    {
        var startDate = missingStartDate ? default : EventDate;
        var endDate = missingStartDate ? EventDate : default;

        Assert.Throws<ArgumentException>(() => CalendarEvent.Create("Trip", null,
            startDate, endDate, null, null, true, null));
    }

    [Fact]
    public void 종료일이_시작일보다_빠르면_생성_시_인수_예외가_발생한다()
    {
        var endDate = EventDate.AddDays(-1);

        Assert.Throws<ArgumentException>(() => CalendarEvent.Create("Trip", null,
            EventDate, endDate, null, null, true, null));
    }

    [Fact]
    public void 종일_일정을_생성하면_입력한_시작과_종료_시간을_제거한다()
    {
        var entity = CalendarEvent.Create("Holiday", null,
            EventDate, EventDate, Afternoon, Morning, true, null);

        Assert.True(entity.IsAllDay);
        Assert.Null(entity.StartTime);
        Assert.Null(entity.EndTime);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void 시간_지정_일정에서_시작이나_종료_시간이_없으면_인수_예외가_발생한다(bool missingStartTime)
    {
        TimeOnly? startTime = missingStartTime ? null : Morning;
        TimeOnly? endTime = missingStartTime ? Afternoon : null;

        Assert.Throws<ArgumentException>(() => CalendarEvent.Create("Appointment", null,
            EventDate, EventDate, startTime, endTime, false, null));
    }

    [Theory]
    [InlineData(14)]
    [InlineData(15)]
    public void 같은_날_시작_시간이_종료_시간과_같거나_늦으면_인수_예외가_발생한다(int startHour)
    {
        var startTime = new TimeOnly(startHour, 0);

        Assert.Throws<ArgumentException>(() => CalendarEvent.Create("Appointment", null,
            EventDate, EventDate, startTime, Afternoon, false, null));
    }

    [Fact]
    public void 다음_날_자정에_끝나는_일정의_날짜와_시간을_유지한다()
    {
        var startTime = new TimeOnly(23, 30);
        var endTime = TimeOnly.MinValue;
        var endDate = EventDate.AddDays(1);

        var entity = CalendarEvent.Create("Night shift", null,
            EventDate, endDate, startTime, endTime, false, null);

        Assert.Equal(EventDate, entity.StartDate);
        Assert.Equal(endDate, entity.EndDate);
        Assert.Equal(startTime, entity.StartTime);
        Assert.Equal(endTime, entity.EndTime);
        Assert.False(entity.IsAllDay);
    }

    [Fact]
    public void 유효한_값으로_수정하면_일정_속성과_수정_시각을_갱신한다()
    {
        var entity = ExistingEvent();
        var createdAt = entity.CreatedAt;
        var previousUpdatedAt = entity.UpdatedAt;
        var startDate = EventDate.AddDays(1);
        var endDate = EventDate.AddDays(2);
        var startTime = new TimeOnly(10, 30);
        var endTime = new TimeOnly(16, 0);

        var beforeUpdate = DateTime.UtcNow;
        entity.Update(" Rescheduled ", "New details", startDate, endDate,
            startTime, endTime, false, "#112233");
        var afterUpdate = DateTime.UtcNow;

        Assert.Equal("Rescheduled", entity.Title);
        Assert.Equal("New details", entity.Description);
        Assert.Equal(startDate, entity.StartDate);
        Assert.Equal(endDate, entity.EndDate);
        Assert.Equal(startTime, entity.StartTime);
        Assert.Equal(endTime, entity.EndTime);
        Assert.False(entity.IsAllDay);
        Assert.Equal("#112233", entity.Color);
        Assert.Equal(createdAt, entity.CreatedAt);
        Assert.True(entity.UpdatedAt > previousUpdatedAt);
        Assert.InRange(entity.UpdatedAt, beforeUpdate, afterUpdate);
        Assert.Equal(DateTimeKind.Utc, entity.UpdatedAt.Kind);
    }

    [Fact]
    public void 시간_지정_일정을_종일로_바꾸면_시작과_종료_시간을_제거한다()
    {
        var entity = ExistingEvent();

        entity.Update(entity.Title, entity.Description, entity.StartDate, entity.EndDate,
            entity.StartTime, entity.EndTime, true, entity.Color);

        Assert.True(entity.IsAllDay);
        Assert.Null(entity.StartTime);
        Assert.Null(entity.EndTime);
    }

    [Theory]
    [InlineData("", 16)]
    [InlineData("Rescheduled", 15)]
    public void 제목이_없거나_시작과_종료_시간이_같으면_예외가_발생하고_기존_값을_유지한다(string title, int endHour)
    {
        var entity = ExistingEvent();
        var originalState = Snapshot(entity);
        var newDate = EventDate.AddDays(1);
        var endTime = new TimeOnly(endHour, 0);

        Assert.Throws<ArgumentException>(() => entity.Update(title, "New details",
            newDate, newDate, new TimeOnly(15, 0), endTime, false, "#112233"));

        Assert.Equal(originalState, Snapshot(entity));
    }

    [Fact]
    public void 기존과_동일한_값으로_수정해도_수정_시각을_갱신한다()
    {
        var entity = ExistingEvent();
        var originalState = Snapshot(entity);

        var beforeUpdate = DateTime.UtcNow;
        entity.Update(entity.Title, entity.Description, entity.StartDate, entity.EndDate,
            entity.StartTime, entity.EndTime, entity.IsAllDay, entity.Color);
        var afterUpdate = DateTime.UtcNow;

        Assert.True(entity.UpdatedAt > originalState.UpdatedAt);
        Assert.InRange(entity.UpdatedAt, beforeUpdate, afterUpdate);
        Assert.Equal(originalState with { UpdatedAt = entity.UpdatedAt }, Snapshot(entity));
    }

    private static CalendarEvent ExistingEvent()
    {
        var entity = CalendarEvent.Create("Appointment", "Original details",
            EventDate, EventDate, Morning, Afternoon, false, "#44AA66");
        entity.Id = 42;
        entity.CreatedAt = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        entity.UpdatedAt = entity.CreatedAt.AddDays(1);
        return entity;
    }

    private static (long Id, string Title, string? Description, DateOnly StartDate, DateOnly EndDate,
        TimeOnly? StartTime, TimeOnly? EndTime, bool IsAllDay, string? Color,
        DateTime CreatedAt, DateTime UpdatedAt) Snapshot(CalendarEvent entity) =>
        (entity.Id, entity.Title, entity.Description, entity.StartDate, entity.EndDate,
            entity.StartTime, entity.EndTime, entity.IsAllDay, entity.Color,
            entity.CreatedAt, entity.UpdatedAt);
}
