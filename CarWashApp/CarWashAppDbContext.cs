using CarWashApp.Models;
using Microsoft.EntityFrameworkCore;

namespace CarWashApp;
public class CarWashAppDbContext : DbContext
{
    public CarWashAppDbContext(DbContextOptions<CarWashAppDbContext> options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Staff>()
            .HasIndex(s => s.Username)
            .IsUnique();

        modelBuilder.Entity<Transaction>()
            .Property(t => t.PaymentMethod)
            .HasConversion<string>();

        // One row per shift whose report email has been dealt with, so none is sent twice.
        modelBuilder.Entity<ShiftReportLog>()
            .HasIndex(r => r.ShiftStartUtc)
            .IsUnique();
    }

    public DbSet<Car> Cars { get; set; }
    public DbSet<Transaction> Transactions { get; set; }
    public DbSet<Staff> Staff { get; set; }
    public DbSet<ShiftReportLog> ShiftReports { get; set; }
}
