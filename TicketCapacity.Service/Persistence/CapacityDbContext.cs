using Microsoft.EntityFrameworkCore;

namespace TicketCapacity.Service.Persistence;

public sealed class CapacityEntity
{
    public string ResourceId { get; set; } = string.Empty;
    public int TotalCapacity { get; set; }
    public int AvailableCapacity { get; set; }
}

public sealed class ReservationEntity
{
    public string ReservationId { get; set; } = string.Empty;
    public string ResourceId { get; set; } = string.Empty;
    public int Seats { get; set; }
}

public sealed class ProcessedReleaseEntity
{
    public string ReleaseId { get; set; } = string.Empty;
    public DateTimeOffset ProcessedAtUtc { get; set; }
}

public sealed class CapacityDbContext(DbContextOptions<CapacityDbContext> options) : DbContext(options)
{
    public DbSet<CapacityEntity> Capacities => Set<CapacityEntity>();
    public DbSet<ReservationEntity> Reservations => Set<ReservationEntity>();
    public DbSet<ProcessedReleaseEntity> ProcessedReleases => Set<ProcessedReleaseEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CapacityEntity>().HasKey(c => c.ResourceId);
        modelBuilder.Entity<ReservationEntity>().HasKey(r => r.ReservationId);
        modelBuilder.Entity<ProcessedReleaseEntity>().HasKey(p => p.ReleaseId);
    }
}
