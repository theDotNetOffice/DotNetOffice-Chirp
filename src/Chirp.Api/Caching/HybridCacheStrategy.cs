using Chirp.Api.Infrastructure;
using Microsoft.Extensions.Caching.Hybrid;

namespace Chirp.Api.Caching;

/// <summary>
/// STEP 3+ — HybridCache (Part 22 of the series).
/// L1 = memory on each server (fast), L2 = Redis (shared).
/// Bonus: concurrent requests for the same key share ONE database call (stampede protection per server).
/// </summary>
public sealed class HybridCacheStrategy(HybridCache cache, Metrics metrics, Steps steps) : ICacheStrategy
{
    public string Name => "hybrid";

    public async Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T>> load, TimeSpan ttl, CancellationToken ct = default)
    {
        var missed = false;
        var value = await cache.GetOrCreateAsync(
            key,
            async token =>
            {
                missed = true;                    // the factory only runs on a miss
                return await load(token);
            },
            Options(ttl),
            cancellationToken: ct);

        if (missed) { metrics.Miss(); RequestTrace.Miss(); }
        else { metrics.Hit(); RequestTrace.Hit(); }
        return value;
    }

    public async Task RemoveAsync(string key, CancellationToken ct = default) => await cache.RemoveAsync(key, ct);

    public async Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default) =>
        await cache.SetAsync(key, value, Options(ttl), cancellationToken: ct);

    HybridCacheEntryOptions Options(TimeSpan ttl)
    {
        // STEP 7: random jitter so keys created together don't expire together (cache avalanche)
        var l2 = steps.TtlJitter ? TtlJitter.Apply(ttl) : ttl;
        // L1 stays short: other servers may hold an old copy for at most this long (Part 9)
        var l1 = TimeSpan.FromSeconds(Math.Min(10, l2.TotalSeconds));
        return new HybridCacheEntryOptions { Expiration = l2, LocalCacheExpiration = l1 };
    }
}
