namespace Chirp.Api.Caching;

/// <summary>
/// One interface, four implementations. The services never know which cache is running:
///   Step 0  -> NoCacheStrategy        (every request goes to PostgreSQL)
///   Step 1  -> MemoryCacheStrategy    (IMemoryCache, inside each API server)
///   Step 2  -> RedisCacheStrategy     (IDistributedCache, shared Redis)
///   Step 3+ -> HybridCacheStrategy    (HybridCache: L1 memory + L2 Redis, stampede protection)
/// </summary>
public interface ICacheStrategy
{
    string Name { get; }

    /// <summary>Cache-aside: return the cached value, or run <paramref name="load"/> once, store it and return it.</summary>
    Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T>> load, TimeSpan ttl, CancellationToken ct = default);

    /// <summary>Invalidate after a write ("update the database, then delete the key").</summary>
    Task RemoveAsync(string key, CancellationToken ct = default);

    /// <summary>Put a fresh value (used by warming and refresh-ahead).</summary>
    Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default);
}
