using Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<AppDbContext>();

        // Local design-time connection string (NOT used by Aspire runtime)
        builder.UseNpgsql("Host=localhost;Port=5432;Database=apidb;Username=postgres;Password=truongan123");

        return new AppDbContext(builder.Options);
    }
}
