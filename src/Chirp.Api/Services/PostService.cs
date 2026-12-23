using Chirp.Api.Caching;
using Chirp.Api.Infrastructure;

namespace Chirp.Api.Services;

/// <summary>
/// Single post page: /api/posts/{id}. This is where bots attack with IDs that don't exist
/// (cache penetration, Part 18).
/// </summary>
public sealed class PostService(Db db, ICacheStrategy cache, Steps steps, BloomFilter bloom, TimelineService timeline, UserService users)
{
    // STEP 12 (Part 11): our own LRU, a tiny cache for the hottest posts, in front of everything else
    public readonly LruCache<long, FeedItem> Lru = new(capacity: 500, ttl: TimeSpan.FromSeconds(5));

    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan NotFoundTtl = TimeSpan.FromSeconds(30);

    /// <summary>A cached answer that can also say "not found" (null caching).</summary>
    public sealed record CachedPost(FeedItem? Item);

    public async Task<FeedItem?> GetAsync(long id, CancellationToken ct = default)
    {
        var key = $"post:{id}";

        if (steps.OwnLru && Lru.TryGet(id, out var hot)) { RequestTrace.Hit(); return hot; }
        var item = await GetCachedAsync(id, key, ct);
        if (steps.OwnLru && item is not null) Lru.Set(id, item);
        return item;
    }

    async Task<FeedItem?> GetCachedAsync(long id, string key, CancellationToken ct)
    {

        if (!steps.PenetrationProtection)
        {
            // Classic cache-aside: only things that exist get cached.
            // A fake ID misses, hits the database, finds nothing... and the next request does it all again.
            var found = await cache.GetOrCreateAsync(key, async t => new CachedPost(await LoadAsync(id, t)), Ttl, ct);
            if (found.Item is null) await cache.RemoveAsync(key, ct);   // nothing to keep
            return found.Item;
        }

        // STEP 8, fix 3: validate early
        if (id <= 0 || id > 999_999_999) return null;

        // STEP 8, fix 2: Bloom filter at the gate. "Definitely not" -> 404 without touching cache or DB
        if (!bloom.MightContain(id)) { RequestTrace.Hit(); return null; }

        // STEP 8, fix 1: null caching. "Not found" is cached too, with a short TTL
        var cached = await cache.GetOrCreateAsync(key, async t => new CachedPost(await LoadAsync(id, t)), NotFoundTtl, ct);
        return cached.Item;
    }

    Task<FeedItem?> LoadAsync(long id, CancellationToken ct) => db.QuerySingleAsync<FeedItem>(Sql.PostById, new { id }, ct);

    public async Task<long> CreateAsync(NewPost p, CancellationToken ct = default)
    {
        var id = await db.QuerySingleAsync<long>(Sql.InsertPost, new { authorId = p.AuthorId, text = p.Text }, ct);
        bloom.Add(id);                                        // keep the Bloom filter fresh (Part 18 challenge!)
        await cache.RemoveAsync($"profile:{p.AuthorId}", ct); // post count changed
        if (steps.TimelinePush && await users.GetUserAsync(p.AuthorId, ct) is { } author)
            await timeline.FanOutOnWriteAsync(id, author, ct); // STEP 10: push into followers' timelines
        return id;
    }
}
