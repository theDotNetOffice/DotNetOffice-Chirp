using Chirp.Api.Caching;
using Chirp.Api.Infrastructure;

namespace Chirp.Api.Services;

public sealed class UserService(Db db, ICacheStrategy cache)
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(60);

    public Task<User?> GetUserAsync(int id, CancellationToken ct = default) =>
        cache.GetOrCreateAsync($"user:{id}",
            token => db.QuerySingleAsync<User>(Sql.UserById, new { id }, token), Ttl, ct);

    /// <summary>STEP 9 (fan-in / batching): many users, ONE query.</summary>
    public async Task<Dictionary<int, User>> GetUsersBatchedAsync(IEnumerable<int> ids, CancellationToken ct = default)
    {
        var list = await db.QueryAsync<User>(Sql.UsersByIds, new { ids = ids.Distinct().ToArray() }, ct);
        return list.ToDictionary(u => u.Id);
    }

    public Task<Profile?> GetProfileAsync(int id, CancellationToken ct = default) =>
        cache.GetOrCreateAsync($"profile:{id}", async token =>
        {
            var user = await db.QuerySingleAsync<User>(Sql.UserById, new { id }, token);
            if (user is null) return null;
            var counts = await db.QuerySingleAsync<Counts>(Sql.ProfileCounts, new { id }, token);
            return new Profile(user, (int)(counts?.Posts ?? 0), (int)(counts?.Following ?? 0));
        }, Ttl, ct);

    /// <summary>Cache invalidation (Part 8): update the database FIRST, then delete the keys.</summary>
    public async Task UpdateBioAsync(int id, string bio, CancellationToken ct = default)
    {
        await db.ExecuteAsync(Sql.UpdateBio, new { id, bio }, ct);
        await cache.RemoveAsync($"user:{id}", ct);
        await cache.RemoveAsync($"profile:{id}", ct);
    }

    public sealed class Counts { public long Posts { get; set; } public long Following { get; set; } }
}
