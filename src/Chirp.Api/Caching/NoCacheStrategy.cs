using Chirp.Api.Infrastructure;

namespace Chirp.Api.Caching;

/// <summary>STEP 0 — no cache at all. Every request runs the SQL query.</summary>
public sealed class NoCacheStrategy : ICacheStrategy
{
    public string Name => "none";

    public Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T>> load, TimeSpan ttl, CancellationToken ct = default)
        => load(ct);

    public Task RemoveAsync(string key, CancellationToken ct = default) => Task.CompletedTask;

    public Task SetAsync<T>(string key, T value, TimeSpan ttl, CancellationToken ct = default) => Task.CompletedTask;
}
