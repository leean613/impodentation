# ASP.NET Core Production Template — Idempotency + ETag + Redis + EF Core

**What this repo contains (ready to copy)**

- Minimal .NET 8 Web API with:
  - Idempotency middleware (Redis + EF persistent store)
  - ETag via EF Core RowVersion
  - Rate limiting (per API key example)
  - Background cleanup job for expired idempotency records
  - Docker Compose for Postgres + Redis
  - EF Core migrations scaffolding notes

---

## Project structure

```
/ (root)
  docker-compose.yml
  .gitignore
  README.md
  src/Api/Api.csproj
  src/Api/Program.cs
  src/Api/appsettings.Development.json
  src/Api/Models/Order.cs
  src/Api/Models/IdempotencyRecord.cs
  src/Api/Data/AppDbContext.cs
  src/Api/Dtos/CreateOrderDto.cs
  src/Api/Services/IRedisCache.cs
  src/Api/Services/RedisCache.cs
  src/Api/Services/IIdempotencyStore.cs
  src/Api/Services/EfIdempotencyStore.cs
  src/Api/Middlewares/IdempotencyMiddleware.cs
  src/Api/Hosted/IdempotencyCleanupService.cs
```

---

> **NOTE**: This document contains full source files for the template. Copy them into your project folder.

---

## `docker-compose.yml`

```yaml
version: "3.8"
services:
  db:
    image: postgres:15
    restart: always
    environment:
      POSTGRES_USER: postgres
      POSTGRES_PASSWORD: postgres
      POSTGRES_DB: apidb
    ports:
      - "5432:5432"
    volumes:
      - pgdata:/var/lib/postgresql/data

  redis:
    image: redis:7
    ports:
      - "6379:6379"

volumes:
  pgdata:
```

---

## `src/Api/Api.csproj`

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.EntityFrameworkCore" Version="8.0.0" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="8.0.0">
      <PrivateAssets>all</PrivateAssets>
    </PackageReference>
    <PackageReference Include="Npgsql.EntityFrameworkCore.PostgreSQL" Version="8.0.0" />
    <PackageReference Include="StackExchange.Redis" Version="2.7.100" />
    <PackageReference Include="Swashbuckle.AspNetCore" Version="6.5.0" />
  </ItemGroup>
</Project>
```

---

## `src/Api/appsettings.Development.json`

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=apidb;Username=postgres;Password=postgres"
  },
  "Redis": {
    "Connection": "localhost:6379"
  },
  "Idempotency": {
    "CacheTtlSeconds": 3600,
    "PersistentTtlDays": 30
  },
  "RateLimiting": {
    "RequestsPerMinute": 120
  },
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft": "Warning"
    }
  }
}
```

---

## `src/Api/Models/Order.cs`

```csharp
using System.ComponentModel.DataAnnotations;

namespace Api.Models;

public class Order
{
    [Key]
    public Guid Id { get; set; }

    public string CustomerId { get; set; } = default!;

    public string ProductId { get; set; } = default!;

    public int Quantity { get; set; }

    public DateTime CreatedAt { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}
```

---

## `src/Api/Models/IdempotencyRecord.cs`

```csharp
using System.ComponentModel.DataAnnotations;

namespace Api.Models;

public class IdempotencyRecord
{
    [Key]
    public string IdempotencyKey { get; set; } = default!;

    public string RequestHash { get; set; } = default!;

    public int HttpStatus { get; set; }
    public string ResponseBody { get; set; } = default!;

    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }

    public bool Completed { get; set; }
}
```

---

## `src/Api/Data/AppDbContext.cs`

```csharp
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
        modelBuilder.Entity<Order>().Property(o => o.RowVersion).IsRowVersion();
        modelBuilder.Entity<IdempotencyRecord>().HasKey(i => i.IdempotencyKey);
        modelBuilder.Entity<IdempotencyRecord>()
            .HasIndex(i => i.ExpiresAt)
            .HasDatabaseName("IX_Idempotency_ExpiresAt");
    }
}
```

---

## `src/Api/Dtos/CreateOrderDto.cs`

```csharp
namespace Api.Dtos;

public record CreateOrderDto(string CustomerId, string ProductId, int Quantity);
```

---

## `src/Api/Services/IRedisCache.cs`

```csharp
namespace Api.Services;

public interface IRedisCache
{
    Task SetStringAsync(string key, string value, TimeSpan ttl);
    Task<string?> GetStringAsync(string key);
    Task<bool> KeyExistsAsync(string key);
    Task RemoveAsync(string key);
}
```

---

## `src/Api/Services/RedisCache.cs`

```csharp
using StackExchange.Redis;

namespace Api.Services;

public class RedisCache : IRedisCache
{
    private readonly IDatabase _db;
    public RedisCache(IConnectionMultiplexer multiplexer)
    {
        _db = multiplexer.GetDatabase();
    }

    public Task SetStringAsync(string key, string value, TimeSpan ttl) =>
        _db.StringSetAsync(key, value, ttl);

    public async Task<string?> GetStringAsync(string key)
    {
        var v = await _db.StringGetAsync(key);
        return v.HasValue ? v.ToString() : null;
    }

    public Task<bool> KeyExistsAsync(string key) =>
        _db.KeyExistsAsync(key);

    public Task RemoveAsync(string key) => _db.KeyDeleteAsync(key);
}
```

---

## `src/Api/Services/IIdempotencyStore.cs`

```csharp
using Api.Models;

namespace Api.Services;

public interface IIdempotencyStore
{
    Task<IdempotencyRecord?> GetAsync(string key);
    Task SaveAsync(IdempotencyRecord record);
    Task SaveCachedResponseAsync(string key, string responseJson, int status, TimeSpan ttl);
    Task<(string? body, int? status)?> GetCachedResponseAsync(string key);
}
```

---

## `src/Api/Services/EfIdempotencyStore.cs`

```csharp
using System.Text.Json;
using Api.Data;
using Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Api.Services;

public class EfIdempotencyStore : IIdempotencyStore
{
    private readonly AppDbContext _db;
    private readonly IRedisCache _cache;
    private readonly ILogger<EfIdempotencyStore> _logger;

    public EfIdempotencyStore(AppDbContext db, IRedisCache cache, ILogger<EfIdempotencyStore> logger)
    {
        _db = db;
        _cache = cache;
        _logger = logger;
    }

    public async Task<IdempotencyRecord?> GetAsync(string key)
    {
        return await _db.IdempotencyRecords.FindAsync(key);
    }

    public async Task SaveAsync(IdempotencyRecord record)
    {
        _db.IdempotencyRecords.Add(record);
        await _db.SaveChangesAsync();
    }

    public Task SaveCachedResponseAsync(string key, string responseJson, int status, TimeSpan ttl)
    {
        var payload = JsonSerializer.Serialize(new { status, body = responseJson });
        return _cache.SetStringAsync($"idem:{key}", payload, ttl);
    }

    public async Task<(string? body, int? status)?> GetCachedResponseAsync(string key)
    {
        var payload = await _cache.GetStringAsync($"idem:{key}");
        if (payload == null) return null;
        var doc = JsonSerializer.Deserialize<JsonElement>(payload);
        var status = doc.GetProperty("status").GetInt32();
        var body = doc.GetProperty("body").GetString();
        return (body, status);
    }
}
```

---

## `src/Api/Middlewares/IdempotencyMiddleware.cs`

```csharp
using System.Security.Cryptography;
using System.Text;
using Api.Data;
using Api.Models;
using Api.Services;
using Microsoft.EntityFrameworkCore;

namespace Api.Middlewares;

public class IdempotencyMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IIdempotencyStore _store;
    private readonly ILogger<IdempotencyMiddleware> _logger;
    private readonly TimeSpan _cacheTtl;
    private readonly TimeSpan _persistentTtl;

    public IdempotencyMiddleware(RequestDelegate next, IIdempotencyStore store,
        IConfiguration config, ILogger<IdempotencyMiddleware> logger)
    {
        _next = next;
        _store = store;
        _logger = logger;
        _cacheTtl = TimeSpan.FromSeconds(config.GetValue<int>("Idempotency:CacheTtlSeconds", 3600));
        _persistentTtl = TimeSpan.FromDays(config.GetValue<int>("Idempotency:PersistentTtlDays", 30));
    }

    public async Task Invoke(HttpContext context)
    {
        if (!HttpMethods.IsPost(context.Request.Method))
        {
            await _next(context);
            return;
        }

        if (!context.Request.Headers.TryGetValue("Idempotency-Key", out var keyValues))
        {
            _logger.LogWarning("Missing Idempotency-Key");
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Missing Idempotency-Key header");
            return;
        }

        var key = keyValues.First();

        var cached = await _store.GetCachedResponseAsync(key);
        if (cached != null)
        {
            _logger.LogInformation("Idempotency cache hit for {key}", key);
            context.Response.StatusCode = cached.Value.status.Value;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(cached.Value.body!);
            return;
        }

        // read body and compute hash
        string requestBody;
        context.Request.EnableBuffering();
        using (var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true))
        {
            requestBody = await reader.ReadToEndAsync();
            context.Request.Body.Position = 0;
        }

        var reqHash = ComputeHash(context.Request.Path + "|" + requestBody);

        var existing = await _store.GetAsync(key);
        if (existing != null)
        {
            if (existing.RequestHash != reqHash)
            {
                context.Response.StatusCode = StatusCodes.Status409Conflict;
                await context.Response.WriteAsync("Idempotency key reuse with different payload");
                return;
            }

            if (existing.Completed)
            {
                _logger.LogInformation("Idempotency persistent hit for {key}", key);
                context.Response.StatusCode = existing.HttpStatus;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(existing.ResponseBody);
                await _store.SaveCachedResponseAsync(key, existing.ResponseBody, existing.HttpStatus, _cacheTtl);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status409Conflict;
            await context.Response.WriteAsync("Idempotency key in use");
            return;
        }

        var now = DateTime.UtcNow;
        var record = new IdempotencyRecord
        {
            IdempotencyKey = key,
            RequestHash = reqHash,
            HttpStatus = 0,
            ResponseBody = string.Empty,
            CreatedAt = now,
            ExpiresAt = now.Add(_persistentTtl),
            Completed = false
        };

        await _store.SaveAsync(record);

        var originalBody = context.Response.Body;
        await using var memStream = new MemoryStream();
        context.Response.Body = memStream;

        try
        {
            await _next(context);

            memStream.Seek(0, SeekOrigin.Begin);
            var bodyText = await new StreamReader(memStream).ReadToEndAsync();

            // update record via direct DB context to avoid stale tracked entity issues
            using (var scope = context.RequestServices.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var rec = await db.IdempotencyRecords.FindAsync(record.IdempotencyKey);
                if (rec != null)
                {
                    rec.Completed = true;
                    rec.HttpStatus = context.Response.StatusCode;
                    rec.ResponseBody = bodyText;
                    await db.SaveChangesAsync();
                }
            }

            await _store.SaveCachedResponseAsync(key, bodyText, context.Response.StatusCode, _cacheTtl);

            memStream.Seek(0, SeekOrigin.Begin);
            await memStream.CopyToAsync(originalBody);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing idempotent request {key}", key);
            using (var scope = context.RequestServices.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var rec = await db.IdempotencyRecords.FindAsync(key);
                if (rec != null) db.IdempotencyRecords.Remove(rec);
                await db.SaveChangesAsync();
            }

            context.Response.Body = originalBody;
            throw;
        }
        finally
        {
            context.Response.Body = originalBody;
        }
    }

    private static string ComputeHash(string input)
    {
        using var sha = SHA256.Create();
        var bytes = Encoding.UTF8.GetBytes(input);
        var hash = sha.ComputeHash(bytes);
        return Convert.ToHexString(hash);
    }
}
```

---

## `src/Api/Hosted/IdempotencyCleanupService.cs`

```csharp
using Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Api.Hosted;

public class IdempotencyCleanupService : BackgroundService
{
    private readonly IServiceProvider _sp;
    private readonly ILogger<IdempotencyCleanupService> _logger;
    private readonly TimeSpan _interval = TimeSpan.FromHours(6);

    public IdempotencyCleanupService(IServiceProvider sp, ILogger<IdempotencyCleanupService> logger)
    {
        _sp = sp;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var now = DateTime.UtcNow;
                var expired = db.IdempotencyRecords.Where(r => r.ExpiresAt <= now);
                var count = await expired.CountAsync(stoppingToken);
                if (count > 0)
                {
                    db.IdempotencyRecords.RemoveRange(expired);
                    await db.SaveChangesAsync(stoppingToken);
                    _logger.LogInformation("Cleaned up {count} idempotency records", count);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error cleaning idempotency records");
            }

            await Task.Delay(_interval, stoppingToken);
        }
    }
}
```

---

## `src/Api/Program.cs`

```csharp
using Api.Data;
using Api.Dtos;
using Api.Middlewares;
using Api.Models;
using Api.Services;
using Api.Hosted;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// config
builder.Services.AddDbContext<AppDbContext>(opts =>
    opts.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(builder.Configuration["Redis:Connection"]));
builder.Services.AddSingleton<IRedisCache, RedisCache>();
builder.Services.AddScoped<IIdempotencyStore, EfIdempotencyStore>();

builder.Services.AddHostedService<IdempotencyCleanupService>();

builder.Services.AddLogging();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Rate limiting per API key sample
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
    {
        var apiKey = http.Request.Headers["X-Api-Key"].FirstOrDefault()
                     ?? http.Connection.RemoteIpAddress?.ToString() ?? "anon";
        return RateLimitPartition.GetTokenBucketLimiter(apiKey, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = builder.Configuration.GetValue<int>("RateLimiting:RequestsPerMinute", 120),
            ReplenishmentPeriod = TimeSpan.FromMinutes(1),
            TokensPerPeriod = builder.Configuration.GetValue<int>("RateLimiting:RequestsPerMinute", 120),
            AutoReplenishment = true,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 0
        });
    });
});

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.UseRateLimiter();

// Use idempotency middleware before endpoints
app.UseMiddleware<IdempotencyMiddleware>();

app.MapPost("/orders", async (CreateOrderDto dto, AppDbContext db) =>
{
    var order = new Order
    {
        Id = Guid.NewGuid(),
        CustomerId = dto.CustomerId,
        ProductId = dto.ProductId,
        Quantity = dto.Quantity,
        CreatedAt = DateTime.UtcNow
    };

    db.Orders.Add(order);
    await db.SaveChangesAsync();

    return Results.Created($"/orders/{order.Id}", order);
});

app.MapGet("/orders/{id:guid}", async (Guid id, AppDbContext db, HttpContext http) =>
{
    var order = await db.Orders.FindAsync(id);
    if (order == null) return Results.NotFound();

    var etag = Convert.ToBase64String(order.RowVersion);
    http.Response.Headers.ETag = $"\"{etag}\"";
    return Results.Ok(order);
});

app.MapPut("/orders/{id:guid}", async (Guid id, Order dto, AppDbContext db, HttpContext http) =>
{
    var current = await db.Orders.FindAsync(id);
    if (current == null) return Results.NotFound();

    if (!http.Request.Headers.TryGetValue("If-Match", out var im)) return Results.StatusCode(428);

    var clientTag = im.ToString().Trim('"');
    var currentTag = Convert.ToBase64String(current.RowVersion);
    if (clientTag != currentTag) return Results.StatusCode(412);

    current.ProductId = dto.ProductId;
    current.Quantity = dto.Quantity;
    current.CreatedAt = DateTime.UtcNow;

    try
    {
        await db.SaveChangesAsync();
    }
    catch (DbUpdateConcurrencyException)
    {
        return Results.StatusCode(412);
    }

    var newTag = Convert.ToBase64String(current.RowVersion);
    http.Response.Headers.ETag = $"\"{newTag}\"";
    return Results.Ok(current);
});

app.Run();
```

---

## `.gitignore`

```
bin/
obj/
.vs/
*.db
.env
secrets.json

# User secrets
secrets.settings

# EF Migrations
*.sql
```

---

## `README.md` (short)

```markdown
# Idempotency + ETag Template (.NET 8)

Run with Docker (Postgres + Redis) and local dotnet app.

## Quick start

1. `docker compose up -d`
2. Update connection string in `src/Api/appsettings.Development.json` if needed
3. From `src/Api` run migrations:
   - `dotnet tool install --global dotnet-ef` (if not installed)
   - `dotnet ef migrations add InitialCreate`
   - `dotnet ef database update`
4. `dotnet run` from `src/Api`

## How to test idempotency

1. Generate a UUID as `Idempotency-Key`.
2. `POST /orders` with header `Idempotency-Key: <uuid>` and body.
3. Repeat the same `POST` with same key — server responds with cached response and does not create a second order.

## Notes

- Use a secrets manager for production credentials
- Consider gateway-level rate limiting for distributed deployments
```

---

## Next actions you might want me to do

- Provide a single ZIP containing these files (I can prepare the zipped repo in this canvas if you want).
- Add xUnit integration tests that run against the Docker Compose stack.
- Add OpenTelemetry tracing + example Jaeger configuration.
- Improve swagger docs with `Idempotency-Key` header documented.

---

_End of template._

