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
