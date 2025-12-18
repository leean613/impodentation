using Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Api.Data;

public class AppDbContext : DbContext
{
    public DbSet<Order> Orders { get; set; } = default!;
    public DbSet<IdempotencyRecord> IdempotencyRecords { get; set; } = default!;

    public AppDbContext(DbContextOptions<AppDbContext> opts) : base(opts) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>()
            .Property(o => o.RowVersion)
            .IsRowVersion()
            .IsConcurrencyToken();


        modelBuilder.Entity<IdempotencyRecord>().HasKey(i => i.IdempotencyKey);
        modelBuilder.Entity<IdempotencyRecord>()
            .HasIndex(i => i.ExpiresAt)
            .HasDatabaseName("IX_Idempotency_ExpiresAt");
    }
}
