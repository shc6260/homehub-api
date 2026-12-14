using HomeHub.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace HomeHub.Api.Data;

public class HomeHubDbContext : DbContext
{
    public HomeHubDbContext(DbContextOptions<HomeHubDbContext> options): base(options)
    {
    }

    public DbSet<CalendarEvent> CalendarEvents => Set<CalendarEvent>();
    public DbSet<EventType> EventTypes => Set<EventType>();
    public DbSet<ImportSource> ImportSources => Set<ImportSource>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var calendarEvent = modelBuilder.Entity<CalendarEvent>();
        calendarEvent.HasOne(e => e.EventType)
            .WithMany()
            .HasForeignKey(e => e.EventTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        calendarEvent.HasOne(e => e.ImportSource)
            .WithMany()
            .HasForeignKey(e => e.ImportSourceId)
            .OnDelete(DeleteBehavior.Restrict);

        calendarEvent.HasIndex(e => new { e.ImportSourceId, e.StartDate })
            .HasFilter("import_source_id IS NOT NULL");
    }
}