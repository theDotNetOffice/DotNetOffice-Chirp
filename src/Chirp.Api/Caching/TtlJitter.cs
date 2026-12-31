namespace Chirp.Api.Caching;

/// <summary>
/// STEP 7 — cache avalanche fix (Part 17): never give thousands of keys the exact same TTL.
/// 60 s becomes anything between 45 s and 75 s, so expiries spread out instead of hitting the DB together.
/// </summary>
public static class TtlJitter
{
    public static TimeSpan Apply(TimeSpan ttl, double spread = 0.25)
    {
        var factor = 1 + (Random.Shared.NextDouble() * 2 - 1) * spread;   // 0.75 .. 1.25
        return TimeSpan.FromMilliseconds(ttl.TotalMilliseconds * factor);
    }
}
