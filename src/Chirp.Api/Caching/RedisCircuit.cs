namespace Chirp.Api.Caching;

/// <summary>
/// STEP 11: ONE circuit breaker for every Redis call in the app (cache, timelines, locks).
/// After a Redis failure it stays open for 10 seconds: nobody waits on Redis, we go around it.
/// </summary>
public sealed class RedisCircuit(ILogger<RedisCircuit> log)
{
    long _openUntil;   // open until this tick count
    public bool Open => Environment.TickCount64 < Interlocked.Read(ref _openUntil);

    public void Trip(Exception ex)
    {
        if (Open) return;
        Interlocked.Exchange(ref _openUntil, Environment.TickCount64 + 10_000);
        log.LogWarning("Redis unavailable ({Error}); serving from memory + database for 10 s", ex.GetType().Name);
    }
}
