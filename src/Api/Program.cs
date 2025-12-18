using Api.Data;
using Api.Dtos;
using Api.Hosted;
using Api.Middlewares;
using Api.Models;
using Api.Services;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// config
builder.AddNpgsqlDbContext<AppDbContext>("db");

builder.AddRedisClient("redis");
builder.Services.AddSingleton<IRedisCache, RedisCache>();
builder.Services.AddScoped<IIdempotencyStore, EfIdempotencyStore>();

builder.Services.AddHostedService<IdempotencyCleanupService>();

builder.Services.AddLogging();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.OperationFilter<Api.Swagger.IdempotencyKeyOperationFilter>();
    
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "Idempotency API",
        Version = "v1",
        Description = "API with Idempotency and ETag support"
    });
});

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

// GLOBAL EXCEPTION HANDLER
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/problem+json";

        var problem = Results.Problem(
            title: "An unexpected error occurred.",
            detail: exception?.Message,
            statusCode: StatusCodes.Status500InternalServerError
        );

        await problem.ExecuteAsync(context);
    });
});

// Auto-apply migrations on startup (Development only)
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    
    // Retry logic for database connection
    var maxRetries = 5;
    var delay = TimeSpan.FromSeconds(2);
    
    for (int i = 0; i < maxRetries; i++)
    {
        try
        {
            logger.LogInformation("Attempting to apply database migrations (attempt {Attempt}/{MaxRetries})...", i + 1, maxRetries);
            
            // Migrate() will create the database if it doesn't exist, then apply migrations
            db.Database.Migrate();
            logger.LogInformation("Database migrations applied successfully");
            break;
        }
        catch (Exception ex) when (i < maxRetries - 1)
        {
            logger.LogWarning(ex, "Error while migrating database (attempt {Attempt}/{MaxRetries}). Retrying in {Delay} seconds...", 
                i + 1, maxRetries, delay.TotalSeconds);
            await Task.Delay(delay);
            delay = TimeSpan.FromSeconds(delay.TotalSeconds * 2); // Exponential backoff
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred while migrating the database after {MaxRetries} attempts", maxRetries);
            throw;
        }
    }
    
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRateLimiter();



// Use idempotency middleware before endpoints
app.UseMiddleware<IdempotencyMiddleware>();
app.MapDefaultEndpoints();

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

app.MapGet("/orders", async (AppDbContext db) =>
{
    var orders = await db.Orders.ToListAsync();
    return Results.Ok(orders);
});

app.MapGet("/orders/{id:guid}", async (Guid id, AppDbContext db, HttpContext http) =>
{
    var order = await db.Orders.FindAsync(id);
    if (order == null) return Results.NotFound();

    var etag = order.RowVersion.ToString();
    http.Response.Headers.ETag = $"\"{etag}\"";
    return Results.Ok(order);
});

app.MapPut("/orders/{id:guid}", async (Guid id, Order dto, AppDbContext db, HttpContext http) =>
{
    var current = await db.Orders.FindAsync(id);
    if (current == null) return Results.NotFound();

    if (!http.Request.Headers.TryGetValue("If-Match", out var im)) return Results.StatusCode(428);

    var clientTag = im.ToString().Trim('"');
    var currentTag = current.RowVersion.ToString();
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

    var newTag = current.RowVersion.ToString();
    http.Response.Headers.ETag = $"\"{newTag}\"";
    return Results.Ok(current);
});

app.Run();
