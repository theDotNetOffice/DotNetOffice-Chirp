using Chirp.Api.Caching;
using Chirp.Api.Infrastructure;

namespace Chirp.Api.Services;

/// <summary>
/// "Trending" is the HOT KEY: everyone asks for the same thing, and it's expensive to build.
/// Steps 1-4: plain cache with a short TTL -> when it expires under load, many requests rebuild it
///            (cache breakdown / stampede, Parts 14-15). Watch "trending rebuilds" on the dashboard.
/// Step 3+:   HybridCache merges rebuilds inside each server (one per server).
/// Step 5+:   refresh-ahead in the background + a Redis lock -> ONE rebuild in the whole cluster,
///            and readers never see an empty key.
/// </summary>
public sealed class TrendingService(Db db, ICacheStrategy cache, Metrics metrics, Steps steps)
{
    public const string Key = "trending";
    public static readonly TimeSpan ShortTtl = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan LongTtl = TimeSpan.FromSeconds(60);
    const int ExpensiveMs = 400;   // simulated heavy aggregation (counting likes across many posts)

    public Task<List<FeedItem>> GetAsync(CancellationToken ct = default) =>
        cache.GetOrCreateAsync(Key, LoadAsync, steps.StampedeProtection ? LongTtl : ShortTtl, ct);

    public async Task<List<FeedItem>> LoadAsync(CancellationToken ct)
    {
        metrics.Rebuild();
        return await db.QueryAsync<FeedItem>(Sql.Trending, ct: ct, extraMs: ExpensiveMs);
    }
}

/// <summary>
/// STEP 5 — refresh ahead + distributed lock (Parts 14-15).
/// Every 4 seconds, ONE server (whoever wins the Redis lock) rebuilds "trending" and overwrites it
/// with a long TTL. The key never goes empty, so there is nothing to stampede on.
/// </summary>
public sealed class TrendingRefresher(IServiceProvider sp, Steps steps, ILogger<TrendingRefresher> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        if (!steps.StampedeProtection) return;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var scope = sp.CreateScope();
                var lck = scope.ServiceProvider.GetRequiredService<RedisLock>();
                if (await lck.TryAcquireAsync("trending", TimeSpan.FromSeconds(4)))
                {
                    var trending = scope.ServiceProvider.GetRequiredService<TrendingService>();
                    var cache = scope.ServiceProvider.GetRequiredService<ICacheStrategy>();
                    var value = await trending.LoadAsync(stop);
                    await cache.SetAsync(TrendingService.Key, value, TrendingService.LongTtl, stop);
                }
            }
            catch (Exception ex) when (!stop.IsCancellationRequested)
            {
                log.LogWarning(ex, "trending refresh failed");
            }
            await Task.Delay(TimeSpan.FromSeconds(4), stop);
        }
    }
}
