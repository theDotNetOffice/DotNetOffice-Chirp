using Chirp.Api.Infrastructure;
using Microsoft.Extensions.Caching.Memory;

namespace Chirp.Api.Caching;

/// <summary>
/// STEP 1 — IMemoryCache (cache-aside, Part 4 of the series).
/// Super fast, but each API server has its OWN copy:
/// update your bio on api1 and api2 keeps showing the old one until its TTL ends.
/// </summary>
public sealed class MemoryCacheStrategy(IMemoryCache cache, Metrics metrics) : ICacheStrategy
{
    public string Name => "memory";

    public async Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T>> load, TimeSpan ttl, CancellationToken ct = default)
    {
        // 1. check the cache
        if (cache.TryGetValue(key, out T? cached) && cached is not null)
        {
            metrics.Hit(); RequestTrace.Hit();
            return cached;
        }

        // 2. miss -> read the database
        metrics.Miss(); RequestTrace.Miss();
        var value = await load(ct);

        // 3. store it with a TTL, 4. return it
        cache.Set(key, value, ttl);
        return value;
    }

    public Task RemoveAsync(string key, CancellationToken ct = default)
    {
        cache.Remove(key);          // only removes it on THIS server
        return Task.CompletedTask;
    }

    public Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default)
    {
        cache.Set(key, value, ttl);
        return Task.CompletedTask;
    }
}
