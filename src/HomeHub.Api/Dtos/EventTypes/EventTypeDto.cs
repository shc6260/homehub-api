using System.Linq.Expressions;
using HomeHub.Api.Models;

namespace HomeHub.Api.Dtos;

public record EventTypeDto(long Id, string Name, string? Color, bool IsSystem)
{
    public static Expression<Func<EventType, EventTypeDto>> Projection =>
        e => new EventTypeDto(e.Id, e.Name, e.Color, e.IsSystem);
}
