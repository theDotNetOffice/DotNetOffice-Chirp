using Chirp.Api.Infrastructure;
using Chirp.Api.Caching;
using StackExchange.Redis;

namespace Chirp.Api.Services;

/// <summary>
/// Likes (Parts 5 and 6).
/// Before step 12: every like is one UPDATE in the database (write straight through to the DB).
/// Step 12: write-behind. A like only increments a counter in Redis; LikeFlusher writes all
/// pending likes to PostgreSQL in ONE batch every 2 seconds.
/// </summary>
public sealed class LikeService(Db db, Steps steps, IConnectionMultiplexer redis, Metrics metrics, RedisCircuit circuit)
{
    public const string Pending = "likes:pending";

    public async Task LikeAsync(long postId, CancellationToken ct)
    {
        metrics.Like();
        if (!steps.WriteBehind)
        {
            await db.ExecuteAsync(Sql.LikeOne, new { id = postId }, ct);   // 1 like = 1 database write
            return;
        }
        try
        {
            if (circuit.Open) throw new RedisConnectionException(ConnectionFailureType.UnableToConnect, "circuit open");
            await redis.GetDatabase().HashIncrementAsync(Pending, postId);   // fast: just a counter in Redis
        }
        catch (RedisException ex)
        {
            circuit.Trip(ex);
            await db.ExecuteAsync(Sql.LikeOne, new { id = postId }, ct);     // Redis down: write directly, never lose the like
        }
    }

    public async Task<long> PendingAsync()
    {
        try { return await redis.GetDatabase().HashLengthAsync(Pending); } catch { return -1; }
    }
}

public sealed class LikeFlusher(Db db, Steps steps, IConnectionMultiplexer redis, ILogger<LikeFlusher> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        if (!steps.WriteBehind) return;
        var batchKey = $"likes:flushing:{steps.Instance}";
        while (!stop.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(2), stop);
            try
            {
                var r = redis.GetDatabase();
                // take the pending likes atomically (only one server gets each batch)
                if (!await r.KeyExistsAsync(LikeService.Pending)) continue;
                try { await r.KeyRenameAsync(LikeService.Pending, batchKey, When.NotExists); } catch (RedisServerException) { continue; }
                var entries = await r.HashGetAllAsync(batchKey);
                if (entries.Length == 0) continue;
                var ids = entries.Select(e => (long)e.Name).ToArray();
                var counts = entries.Select(e => (int)e.Value).ToArray();
                await db.ExecuteAsync(Sql.LikeBatch, new { ids, counts }, stop);   // ONE write for the whole batch
                await r.KeyDeleteAsync(batchKey);
                log.LogInformation("write-behind: flushed {Likes} likes for {Posts} posts in one query", counts.Sum(), ids.Length);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning("like flush failed: {Error}", ex.Message); }
        }
    }
}
