using System.Text.Json;
using Chirp.Api.Infrastructure;
using Microsoft.Extensions.Caching.Distributed;

namespace Chirp.Api.Caching;

/// <summary>
/// STEP 2 — Redis through IDistributedCache (Part 3 of the series).
/// All API servers share ONE cache, so a delete on api1 is seen by api2 too.
/// The cost: every read is a network hop + JSON, and nothing stops a stampede yet.
/// </summary>
public sealed class RedisCacheStrategy(IDistributedCache redis, Metrics metrics) : ICacheStrategy
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public string Name => "redis";

    public async Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T>> load, TimeSpan ttl, CancellationToken ct = default)
    {
        var bytes = await redis.GetAsync(key, ct);
        if (bytes is not null)
        {
            metrics.Hit(); RequestTrace.Hit();
            return JsonSerializer.Deserialize<T>(bytes, Json)!;
        }

        metrics.Miss(); RequestTrace.Miss();
        var value = await load(ct);
        await SetAsync(key, value, ttl, ct);
        return value;
    }

    public Task RemoveAsync(string key, CancellationToken ct = default) => redis.RemoveAsync(key, ct);

    public Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default) =>
        redis.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(value, Json),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl }, ct);
}
