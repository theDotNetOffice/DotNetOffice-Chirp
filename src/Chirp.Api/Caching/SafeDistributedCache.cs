using Microsoft.Extensions.Caching.Distributed;

namespace Chirp.Api.Caching;

/// <summary>
/// STEP 11 — production rule 1: "Redis WILL go down one day" (Part 23).
/// Wraps the Redis IDistributedCache. If Redis fails, we treat it as a cache miss and stop
/// calling it for 10 seconds (a tiny circuit breaker), so a Redis outage is NOT a site outage.
/// HybridCache keeps serving from L1 memory, and the database is protected by its pool limit.
/// </summary>
public sealed class SafeDistributedCache(IDistributedCache inner, ILogger<SafeDistributedCache> log) : IDistributedCache
{
    long _openUntil;   // circuit open until this tick count
    bool Open => Environment.TickCount64 < Interlocked.Read(ref _openUntil);

    void Trip(Exception ex)
    {
        Interlocked.Exchange(ref _openUntil, Environment.TickCount64 + 10_000);
        log.LogWarning("Redis unavailable ({Error}); serving from memory + database for 10 s", ex.GetType().Name);
    }

    public byte[]? Get(string key)
    {
        if (Open) return null;
        try { return inner.Get(key); } catch (Exception ex) { Trip(ex); return null; }
    }

    public async Task<byte[]?> GetAsync(string key, CancellationToken token = default)
    {
        if (Open) return null;
        try { return await inner.GetAsync(key, token); } catch (Exception ex) when (ex is not OperationCanceledException) { Trip(ex); return null; }
    }

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
    {
        if (Open) return;
        try { inner.Set(key, value, options); } catch (Exception ex) { Trip(ex); }
    }

    public async Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
    {
        if (Open) return;
        try { await inner.SetAsync(key, value, options, token); } catch (Exception ex) when (ex is not OperationCanceledException) { Trip(ex); }
    }

    public void Refresh(string key)
    {
        if (Open) return;
        try { inner.Refresh(key); } catch (Exception ex) { Trip(ex); }
    }

    public async Task RefreshAsync(string key, CancellationToken token = default)
    {
        if (Open) return;
        try { await inner.RefreshAsync(key, token); } catch (Exception ex) when (ex is not OperationCanceledException) { Trip(ex); }
    }

    public void Remove(string key)
    {
        if (Open) return;
        try { inner.Remove(key); } catch (Exception ex) { Trip(ex); }
    }

    public async Task RemoveAsync(string key, CancellationToken token = default)
    {
        if (Open) return;
        try { await inner.RemoveAsync(key, token); } catch (Exception ex) when (ex is not OperationCanceledException) { Trip(ex); }
    }
}
