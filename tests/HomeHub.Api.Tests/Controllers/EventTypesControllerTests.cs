using HomeHub.Api.Controllers;
using HomeHub.Api.Data;
using HomeHub.Api.Dtos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HomeHub.Api.Tests.Controllers;

public class EventTypesControllerTests
{
    [Fact]
    public async Task 유형_등록은_이름을_다듬고_같은_이름을_거부한다()
    {
        await using var db = CreateDbContext();
        var controller = new EventTypesController(db);

        var result = Assert.IsType<ObjectResult>(await controller.CreateEventType(
            new SaveEventTypeRequest { Name = "  가족  ", Color = "#123456" }));
        Assert.Equal(201, result.StatusCode);
        var dto = Assert.IsType<EventTypeDto>(result.Value);
        Assert.Equal("가족", dto.Name);
        Assert.Equal("#123456", dto.Color);
        Assert.False(dto.IsSystem);
        Assert.IsType<ConflictObjectResult>(await controller.CreateEventType(
            new SaveEventTypeRequest { Name = "가족" }));
        Assert.Equal(1, await db.EventTypes.CountAsync());
    }

    [Theory]
    [InlineData(null, 0, 0)]
    [InlineData("   ", 0, 0)]
    [InlineData(null, 101, 0)]
    [InlineData("가족", 0, 21)]
    public async Task 길이_제한에_맞지_않는_유형은_저장하지_않는다(
        string? name, int nameLength, int colorLength)
    {
        await using var db = CreateDbContext();
        var controller = new EventTypesController(db);
        var request = new SaveEventTypeRequest
        {
            Name = nameLength == 0 ? name : new string('가', nameLength),
            Color = colorLength == 0 ? null : new string('a', colorLength)
        };

        Assert.IsType<BadRequestObjectResult>(await controller.CreateEventType(request));
        Assert.False(await db.EventTypes.AnyAsync());
    }

    private static HomeHubDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<HomeHubDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new HomeHubDbContext(options);
    }
}
