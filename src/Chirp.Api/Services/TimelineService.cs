using Chirp.Api.Caching;
using Chirp.Api.Infrastructure;
using StackExchange.Redis;

namespace Chirp.Api.Services;

/// <summary>
/// STEP 10 — fan-out on WRITE vs fan-out on READ (Part 21).
///  - Normal users: when they post, push the post ID into every follower's Redis list "tl:{followerId}".
///  - Celebrities:  never pushed (that would be millions of writes); their posts are PULLED at read time.
///  - Reading:      my ready-made list + a few fresh celebrity posts, merged and sorted.
/// If Redis is down (step 11), we fall back to the normal pull query.
/// </summary>
public sealed class TimelineService(Db db, IConnectionMultiplexer redis, ICacheStrategy cache, IServiceProvider sp, ILogger<TimelineService> log, Steps steps, RedisCircuit circuit)
{
    const int Keep = 200;
    static string Tl(int userId) => $"tl:{userId}";

    public async Task FanOutOnWriteAsync(long postId, User author, CancellationToken ct)
    {
        if (author.IsCelebrity) return;   // celebrity -> pulled at read time instead
        if (steps.ResilientRedis && circuit.Open) return;   // STEP 11: Redis is down, the list is rebuilt later

        var followers = await db.QueryAsync<int>(Sql.FollowerIds, new { authorId = author.Id }, ct);
        var batch = redis.GetDatabase().CreateBatch();
        var tasks = new List<Task>(followers.Count * 2);
        foreach (var f in followers)
        {
            tasks.Add(batch.ListLeftPushAsync(Tl(f), postId));
            tasks.Add(batch.ListTrimAsync(Tl(f), 0, Keep - 1));
        }
        batch.Execute();
        await Task.WhenAll(tasks);
    }

    public async Task<List<FeedItem>> ReadAsync(int userId, CancellationToken ct)
    {
        // STEP 11: breaker open -> don't even try Redis, use the cached pull feed
        if (steps.ResilientRedis && circuit.Open) return await FallbackAsync(userId, ct);
        try
        {
            var rdb = redis.GetDatabase();
            var ids = (await rdb.ListRangeAsync(Tl(userId), 0, 49)).Select(v => (long)v).ToList();
            if (ids.Count == 0)
            {
                // first visit: build my list once from the database (lazy), then it's kept up to date by pushes
                ids = await db.QueryAsync<long>(Sql.NormalFeedIds, new { userId }, ct);
                if (ids.Count > 0)
                    await rdb.ListRightPushAsync(Tl(userId), ids.Select(i => (RedisValue)i).ToArray());
                ids = ids.Take(50).ToList();
                RequestTrace.Miss();
            }
            else RequestTrace.Hit();

            // pushed posts (details come from the post cache, mostly hits)
            var pushed = await PostDetailsAsync(ids.Take(30).ToList(), ct);

            // pull celebrity posts at read time (cached per celebrity)
            var celebIds = await cache.GetOrCreateAsync($"celebs-followed:{userId}",
                t => db.QueryAsync<int>(Sql.CelebrityFolloweeIds, new { userId }, t), TimeSpan.FromMinutes(5), ct);
            var pulled = new List<FeedItem>();
            foreach (var c in celebIds)
                pulled.AddRange(await cache.GetOrCreateAsync($"celeb-posts:{c}",
                    t => db.QueryAsync<FeedItem>(Sql.RecentPostsByAuthor, new { authorId = c }, t), TimeSpan.FromSeconds(15), ct));

            return pushed.Concat(pulled).OrderByDescending(p => p.CreatedAt).Take(20).ToList();
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            log.LogWarning("Timeline in Redis unavailable ({Error}); pulling from the database", ex.GetType().Name);
            if (steps.ResilientRedis) { circuit.Trip(ex); return await FallbackAsync(userId, ct); }
            var feed = sp.GetRequiredService<FeedService>();
            return await feed.LoadFromDbAsync(userId, ct);
        }
    }

    // pull model through the cache: HybridCache keeps it in memory (L1) while Redis is away
    Task<List<FeedItem>> FallbackAsync(int userId, CancellationToken ct) =>
        cache.GetOrCreateAsync($"feed:{userId}", t => sp.GetRequiredService<FeedService>().LoadFromDbAsync(userId, t), FeedService.Ttl, ct);

    async Task<List<FeedItem>> PostDetailsAsync(List<long> ids, CancellationToken ct)
    {
        var results = await Task.WhenAll(ids.Select(id => cache.GetOrCreateAsync($"post:{id}",
            async t => new PostService.CachedPost(await db.QuerySingleAsync<FeedItem>(Sql.PostById, new { id }, t)),
            PostService.Ttl, ct)));
        return results.Where(r => r.Item is not null).Select(r => r.Item!).ToList();
    }
}
