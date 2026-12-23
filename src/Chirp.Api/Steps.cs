namespace Chirp.Api;

/// <summary>
/// The demo is ONE codebase. CHIRP_STEP (0..12) switches on each caching technique,
/// so every step of the video builds on the one before it.
/// </summary>
public sealed class Steps
{
    public static readonly string[] Names =
    [
        "No cache",                                   // 0
        "Memory cache (cache-aside)",                 // 1
        "Redis distributed cache",                    // 2
        "HybridCache (L1 memory + L2 Redis)",         // 3
        "Eviction + cache warming",                   // 4
        "Hot key, breakdown and stampede",            // 5
        "Thundering herd: rate limit + backoff",      // 6
        "Avalanche: TTL jitter",                      // 7
        "Penetration: null caching + Bloom filter",   // 8
        "Fan-in + fan-out",                           // 9
        "Fan-out on write vs read (timeline)",        // 10
        "Production: Redis down + monitoring",        // 11
        "Bonus: edge cache, write-behind, our own LRU" // 12
    ];

    public int Current { get; }
    public string Name => Names[Current];
    public string Instance { get; } = Environment.GetEnvironmentVariable("INSTANCE_NAME") ?? Environment.MachineName;

    public Steps(IConfiguration config)
    {
        var raw = config["CHIRP_STEP"] ?? "0";
        Current = Math.Clamp(int.TryParse(raw, out var s) ? s : 0, 0, Names.Length - 1);
    }

    // Which cache layer is active
    public bool UseMemory => Current == 1;
    public bool UseRedis => Current == 2;
    public bool UseHybrid => Current >= 3;

    // Extra techniques, switched on step by step
    public bool Warming => Current >= 4;
    public bool StampedeProtection => Current >= 5;   // distributed lock + refresh ahead for the hot key
    public bool RateLimit => Current >= 6;
    public bool TtlJitter => Current >= 7;
    public bool PenetrationProtection => Current >= 8;
    public bool FanIn => Current >= 9;                // batching author lookups
    public bool ParallelFanOut => Current >= 9;       // home page calls in parallel with timeouts
    public bool TimelinePush => Current >= 10;        // fan-out on write (push) + pull for celebrities
    public bool ResilientRedis => Current >= 11;      // survive Redis going down
    public bool HttpCaching => Current >= 12;         // Cache-Control -> browser + edge (nginx as a CDN)
    public bool WriteBehind => Current >= 12;         // likes: Redis counter now, database later in batches
    public bool OwnLru => Current >= 12;              // our own LRU cache for the hottest posts
}
