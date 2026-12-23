using Chirp.Api.Caching;
using Chirp.Api.Infrastructure;

namespace Chirp.Api.Services;

/// <summary>
/// STEP 4 — cache warming (Part 12): before traffic arrives, load the hot data.
///   trending, the top 200 profiles, and the 2,000 most-liked posts.
/// Note: they all get the SAME 60 s TTL... until step 7 adds jitter (cache avalanche, Part 17).
/// </summary>
public sealed class CacheWarmer(IServiceProvider sp, ILogger<CacheWarmer> log)
{
    public async Task<int> WarmAsync(CancellationToken ct = default)
    {
        using var scope = sp.CreateScope();
        var s = scope.ServiceProvider;
        var db = s.GetRequiredService<Db>();
        var cache = s.GetRequiredService<ICacheStrategy>();
        var users = s.GetRequiredService<UserService>();
        var posts = s.GetRequiredService<PostService>();
        var trending = s.GetRequiredService<TrendingService>();

        var count = 0;
        await cache.SetAsync(TrendingService.Key, await trending.LoadAsync(ct), TrendingService.ShortTtl, ct); count++;

        foreach (var id in await db.QueryAsync<int>(Sql.TopUserIds, ct: ct))
        {
            await users.GetProfileAsync(id, ct); count++;
        }

        var hot = await db.QueryAsync<long>(Sql.HotPostIds, ct: ct);
        var details = await db.QueryAsync<FeedItem>(Sql.PostsByIds, new { ids = hot.ToArray() }, ct);
        foreach (var p in details)
        {
            await cache.SetAsync($"post:{p.Id}", new PostService.CachedPost(p), PostService.Ttl, ct); count++;
        }
        log.LogInformation("Warmed {Count} keys", count);
        return count;
    }
}

/// <summary>Runs at startup: builds the Bloom filter (step 8) and warms the cache (step 4).</summary>
public sealed class StartupJobs(IServiceProvider sp, Steps steps, BloomFilter bloom, CacheWarmer warmer, ILogger<StartupJobs> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        // give PostgreSQL a moment on first start (the seed runs once and can take a minute)
        for (var attempt = 1; attempt <= 30 && !stop.IsCancellationRequested; attempt++)
        {
            try
            {
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<Db>();
                if (steps.PenetrationProtection)
                {
                    foreach (var id in await db.QueryAsync<long>(Sql.AllPostIds, ct: stop)) bloom.Add(id);
                    log.LogInformation("Bloom filter ready with {Count} post IDs", bloom.Count);
                }
                if (steps.Warming) await warmer.WarmAsync(stop);
                return;
            }
            catch (Exception ex) when (!stop.IsCancellationRequested)
            {
                log.LogInformation("Waiting for the database ({Error})", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(3), stop);
            }
        }
    }
}
