using System.Text.Json;
using Api.Data;
using Api.Models;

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
