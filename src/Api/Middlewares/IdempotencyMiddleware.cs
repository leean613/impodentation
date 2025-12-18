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
    private readonly ILogger<IdempotencyMiddleware> _logger;
    private readonly TimeSpan _cacheTtl;
    private readonly TimeSpan _persistentTtl;

    public IdempotencyMiddleware(RequestDelegate next,
        IConfiguration config, ILogger<IdempotencyMiddleware> logger)
    {
        _next = next;
        _logger = logger;
        _cacheTtl = TimeSpan.FromSeconds(config.GetValue<int>("Idempotency:CacheTtlSeconds", 3600));
        _persistentTtl = TimeSpan.FromDays(config.GetValue<int>("Idempotency:PersistentTtlDays", 30));
    }

    public async Task Invoke(HttpContext context)
    {
        // Resolve scoped service from request scope
        var store = context.RequestServices.GetRequiredService<IIdempotencyStore>();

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

        var cached = await store.GetCachedResponseAsync(key);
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

        var existing = await store.GetAsync(key);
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
                await store.SaveCachedResponseAsync(key, existing.ResponseBody, existing.HttpStatus, _cacheTtl);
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

        await store.SaveAsync(record);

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

            await store.SaveCachedResponseAsync(key, bodyText, context.Response.StatusCode, _cacheTtl);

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
