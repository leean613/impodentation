using Api.Models;

namespace Api.Services;

public interface IIdempotencyStore
{
    Task<IdempotencyRecord?> GetAsync(string key);
    Task SaveAsync(IdempotencyRecord record);
    Task SaveCachedResponseAsync(string key, string responseJson, int status, TimeSpan ttl);
    Task<(string? body, int? status)?> GetCachedResponseAsync(string key);
}
