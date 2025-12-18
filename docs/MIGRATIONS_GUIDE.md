# Database Migrations & Data Persistence Guide

## ✅ Data Persistence is ALREADY Configured!

Your `AppHost/Program.cs` uses `.WithDataVolume()`:
```csharp
var postgres = builder.AddPostgres("postgres")
    .WithDataVolume()  // ← This ensures data persists!
    .WithPgAdmin();
```

This creates a **Docker volume** that persists even when you stop Aspire.

---

## Running Migrations in Visual Studio

### Method 1: Package Manager Console (Recommended)

1. **Open Package Manager Console**:
   - `Tools` → `NuGet Package Manager` → `Package Manager Console`

2. **Select `Api` as Default Project** (dropdown at top)

3. **Run Migration Commands**:
   ```powershell
   # Create a new migration
   Add-Migration InitialCreate
   
   # Apply migrations to database
   Update-Database
   
   # Remove last migration (if needed)
   Remove-Migration
   ```

### Method 2: Terminal (CLI)

```bash
# From solution root
dotnet ef migrations add InitialCreate --project src/Api
dotnet ef database update --project src/Api
dotnet ef migrations remove --project src/Api
```

---

## Current Setup: Auto-Migration

Your `Program.cs` already has **automatic migration** enabled:

```csharp
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();  // Auto-applies migrations on startup
}
```

**This means:**
- ✅ Database is created automatically when you run AppHost
- ✅ Migrations are applied automatically on startup
- ✅ You just need to create the migration files

---

## Step-by-Step: First Time Setup

### Step 1: Create Migration
In **Package Manager Console** (with `Api` selected):
```powershell
Add-Migration InitialCreate
```

This creates files in `src/Api/Migrations/`:
- `YYYYMMDDHHMMSS_InitialCreate.cs`
- `YYYYMMDDHHMMSS_InitialCreate.Designer.cs`
- `AppDbContextModelSnapshot.cs`

### Step 2: Run Your App
Just press **F5** (or run AppHost)!

The migration will apply automatically because of the auto-migration code in `Program.cs`.

---

## Verifying Data Persistence

### Test Data Persistence:

1. **Run AppHost** (F5)
2. **Create an order** via Swagger
3. **Stop AppHost** (Shift + F5)
4. **Run AppHost again** (F5)
5. **Get the order** - it should still be there! ✅

### Why It Works:

Docker creates a persistent volume:
```
Volume Name: aspire-postgres-data (or similar)
Location: Docker Desktop → Volumes
```

Data is stored in this volume, not in the container. When you:
- Stop Aspire → Container stops, volume remains
- Start Aspire → New container, same volume attached
- Data is preserved! ✅

---

## Managing Volumes

### View Volumes
```bash
docker volume ls
```

### Delete Volume (WARNING: Deletes all data!)
```bash
# Find the volume name
docker volume ls | findstr aspire

# Delete it
docker volume rm <volume-name>
```

### Fresh Start (Clean Database)
If you want to start with a clean database:
1. Stop AppHost
2. Delete the volume
3. Start AppHost (new volume created)

---

## Migration Commands Reference

### Package Manager Console

| Command | Description |
|---------|-------------|
| `Add-Migration <Name>` | Create new migration |
| `Update-Database` | Apply pending migrations |
| `Update-Database -Migration <Name>` | Migrate to specific version |
| `Remove-Migration` | Remove last migration |
| `Script-Migration` | Generate SQL script |
| `Get-Migration` | List all migrations |

### .NET CLI

| Command | Description |
|---------|-------------|
| `dotnet ef migrations add <Name>` | Create new migration |
| `dotnet ef database update` | Apply pending migrations |
| `dotnet ef database update <Name>` | Migrate to specific version |
| `dotnet ef migrations remove` | Remove last migration |
| `dotnet ef migrations script` | Generate SQL script |
| `dotnet ef migrations list` | List all migrations |

---

## Common Scenarios

### Scenario 1: Schema Change
1. Modify your model (e.g., add a property to `Order`)
2. Create migration: `Add-Migration AddNewProperty`
3. Run app - migration applies automatically

### Scenario 2: Manual Database Update
If you don't want auto-migration, you can run manually:
```powershell
Update-Database
```

### Scenario 3: Rollback Migration
```powershell
# Remove last migration (if not applied)
Remove-Migration

# Rollback to previous migration (if already applied)
Update-Database -Migration PreviousMigrationName
```

---

## Production Considerations

**For production**, disable auto-migration and use a different approach:

```csharp
// In Production
if (app.Environment.IsProduction())
{
    // Don't auto-migrate - use CI/CD pipeline instead
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    
    // Just verify no pending migrations
    var pending = await db.Database.GetPendingMigrationsAsync();
    if (pending.Any())
    {
        throw new Exception("Database has pending migrations!");
    }
}
```

---

## Troubleshooting

### "Build failed" when running Add-Migration
- Clean and rebuild: `Rebuild Solution`
- Check for compilation errors

### "A migration with that name already exists"
- Use a different name or remove the existing one

### "No DbContext was found"
- Make sure you've selected the correct project (`Api`)

### Data not persisting
- Verify `.WithDataVolume()` is in AppHost
- Check Docker volumes: `docker volume ls`

---

## Summary

✅ **Your setup is ready!** Just:
1. Run `Add-Migration InitialCreate` in Package Manager Console
2. Press F5 to run AppHost
3. Database is created and migration applied automatically
4. Data persists even when you stop Aspire

**That's it!** 🎉
