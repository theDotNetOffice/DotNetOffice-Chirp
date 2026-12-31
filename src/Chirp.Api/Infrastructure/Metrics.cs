using System.Collections.Concurrent;

namespace Chirp.Api.Infrastructure;

/// <summary>
/// Tiny in-process metrics: per-second counters for the last 120 seconds + recent latencies.
/// The Angular "Cache Dashboard" polls /api/metrics on every API instance and adds them up.
/// </summary>
public sealed class Metrics
{
    public const int Window = 120;

    sealed class Bucket
    {
        public long Second;
        public long Requests, DbQueries, Hits, Misses, Errors, Rejected, Rebuilds, Likes;
    }

    readonly Bucket[] _buckets = Enumerable.Range(0, Window).Select(_ => new Bucket()).ToArray();
    readonly ConcurrentQueue<(long ms, double latency)> _latencies = new();
    long _totalDb, _totalHits, _totalMisses, _totalRebuilds, _totalRequests, _totalLikes;

    static long NowSec => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    Bucket Current()
    {
        var now = NowSec;
        var b = _buckets[now % Window];
        if (Interlocked.Read(ref b.Second) != now)
        {
            lock (b)
            {
                if (b.Second != now)
                {
                    b.Requests = b.DbQueries = b.Hits = b.Misses = b.Errors = b.Rejected = b.Rebuilds = b.Likes = 0;
                    b.Second = now;
                }
            }
        }
        return b;
    }

    public void Request(double latencyMs, int status)
    {
        var b = Current();
        Interlocked.Increment(ref b.Requests);
        Interlocked.Increment(ref _totalRequests);
        if (status >= 500) Interlocked.Increment(ref b.Errors);
        if (status == 429) Interlocked.Increment(ref b.Rejected);
        _latencies.Enqueue((Environment.TickCount64, latencyMs));
        while (_latencies.Count > 20000 && _latencies.TryDequeue(out _)) { }
    }

    public void DbQuery() { Interlocked.Increment(ref Current().DbQueries); Interlocked.Increment(ref _totalDb); }
    public void Hit() { Interlocked.Increment(ref Current().Hits); Interlocked.Increment(ref _totalHits); }
    public void Miss() { Interlocked.Increment(ref Current().Misses); Interlocked.Increment(ref _totalMisses); }
    /// <summary>A rebuild of the hot "trending" key (used in the stampede demo).</summary>
    public void Rebuild() { Interlocked.Increment(ref Current().Rebuilds); Interlocked.Increment(ref _totalRebuilds); }

    public void Like() { Interlocked.Increment(ref Current().Likes); Interlocked.Increment(ref _totalLikes); }

    public object Snapshot(Steps steps, double? redisUsedMb, object? extra = null)
    {
        var now = NowSec;
        // last complete second and the 120-second series (oldest first)
        long[] Series(Func<Bucket, long> f) =>
            Enumerable.Range(1, Window).Reverse().Select(i =>
            {
                var sec = now - i;
                var b = _buckets[sec % Window];
                return b.Second == sec ? f(b) : 0;
            }).ToArray();

        var rps = Series(b => b.Requests);
        var db = Series(b => b.DbQueries);
        var hits = Series(b => b.Hits);
        var misses = Series(b => b.Misses);
        var errors = Series(b => b.Errors);
        var rejected = Series(b => b.Rejected);
        var rebuilds = Series(b => b.Rebuilds);
        var likes = Series(b => b.Likes);

        // latency percentiles over the last 5 seconds
        var cutoff = Environment.TickCount64 - 5000;
        var recent = _latencies.Where(x => x.ms >= cutoff).Select(x => x.latency).OrderBy(x => x).ToArray();
        double P(double q) => recent.Length == 0 ? 0 : recent[Math.Min(recent.Length - 1, (int)(q * recent.Length))];

        return new
        {
            instance = steps.Instance,
            step = steps.Current,
            stepName = steps.Name,
            rps = rps[^1],
            dbQps = db[^1],
            hits = hits[^1],
            misses = misses[^1],
            errors = errors[^1],
            rejected = rejected[^1],
            p50 = Math.Round(P(0.50), 1),
            p95 = Math.Round(P(0.95), 1),
            p99 = Math.Round(P(0.99), 1),
            samples = recent.Length,
            totals = new { requests = _totalRequests, db = _totalDb, hits = _totalHits, misses = _totalMisses, trendingRebuilds = _totalRebuilds, likes = _totalLikes },
            redisUsedMb,
            extra,
            series = new { rps, db, hits, misses, errors, rejected, rebuilds, likes }
        };
    }
}
