namespace Api.Services;

public interface IRedisCache
{
    Task SetStringAsync(string key, string value, TimeSpan ttl);
    Task<string?> GetStringAsync(string key);
    Task<bool> KeyExistsAsync(string key);
    Task RemoveAsync(string key);
}
