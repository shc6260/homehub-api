
using HomeHub.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace HomeHub.Api.Data;

public class HomeHubDbContext : DbContext
{
    public HomeHubDbContext(DbContextOptions<HomeHubDbContext> options): base(options)
    {
    }

    public DbSet<CalendarEvent> CalendarEvents => Set<CalendarEvent>();
}
