using BookingManagement.Service.Models;
using Microsoft.EntityFrameworkCore;

namespace BookingManagement.Service.Persistence;

public sealed class BookingDbContext(DbContextOptions<BookingDbContext> options) : DbContext(options)
{
    public DbSet<BookingRecord> Bookings => Set<BookingRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BookingRecord>().HasKey(b => b.BookingId);
        modelBuilder.Entity<BookingRecord>().HasIndex(b => b.ReservationId).IsUnique();
    }
}
