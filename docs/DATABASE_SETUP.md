# Database Setup with .NET Aspire

## Understanding Aspire Database Provisioning

### What Aspire DOES:
✅ Provisions the Postgres container  
✅ Configures connection strings  
✅ Exposes ports and networking  
✅ Provides pgAdmin for management  
✅ Creates persistent volumes  

### What Aspire DOES NOT DO:
❌ Create the database  
❌ Create tables/schema  
❌ Run migrations  

## Solution: Auto-Apply Migrations

I've updated `Program.cs` to automatically apply migrations on startup:

```csharp
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
}
```

This ensures your database is always up-to-date in development.

## Manual Migration Steps (Alternative)

If you prefer manual control:

### 1. Create Initial Migration
```bash
cd src/Api
dotnet ef migrations add InitialCreate
```

### 2. Apply Migration
With Aspire running:
```bash
dotnet ef database update
```

## Checking Database with pgAdmin

1. Run the AppHost
2. Open Aspire Dashboard (http://localhost:18888)
3. Click on **postgres** → **pgAdmin**
4. Login with credentials from dashboard
5. Browse to Servers → PostgreSQL → Databases → apidb

## Connection String

Aspire automatically sets this up, but for reference:
```
Host=localhost;Port=5432;Database=apidb;Username=postgres;Password=<generated>
```

You can see the actual connection in the Aspire Dashboard under the postgres resource.

## Troubleshooting

### Database Still Doesn't Exist?

1. **Check migrations exist**:
   ```bash
   ls src/Api/Migrations/
   ```
   
   If empty, create initial migration:
   ```bash
   dotnet ef migrations add InitialCreate -p src/Api
   ```

2. **Check Postgres is running**:
   - Open Aspire Dashboard
   - Verify postgres shows "Running"

3. **View logs**:
   - In Aspire Dashboard, click on postgres
   - Check logs for any errors

### Migration Errors?

If you get "pending model changes":
```bash
cd src/Api
dotnet ef migrations add UpdateSchema
```

## Production Considerations

**Don't auto-migrate in production!**

Instead:
- Use migration scripts in CI/CD
- Apply migrations during deployment
- Use database migration tools (Flyway, Liquibase)
- Maintain migration history in version control

Example production approach:
```csharp
if (app.Environment.IsProduction())
{
    // Verify migrations are applied, but don't auto-apply
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var pendingMigrations = await db.Database.GetPendingMigrationsAsync();
    if (pendingMigrations.Any())
    {
        throw new InvalidOperationException("Database has pending migrations!");
    }
}
```

## Database Seeding

To add seed data:

```csharp
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
    
    // Seed data
    if (!db.Orders.Any())
    {
        db.Orders.Add(new Order 
        { 
            Id = Guid.NewGuid(),
            CustomerId = "seed-customer",
            ProductId = "seed-product",
            Quantity = 1,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }
}
```

## Next Steps

Now you should:
1. ✅ Build the solution
2. ✅ Run the AppHost
3. ✅ Verify database is created automatically
4. ✅ Test the API in Swagger
