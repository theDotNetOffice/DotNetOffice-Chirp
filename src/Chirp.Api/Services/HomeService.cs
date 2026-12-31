using Chirp.Api.Caching;
using Chirp.Api.Infrastructure;

namespace Chirp.Api.Services;

/// <summary>
/// The home page needs 4 things: my profile, my feed, trending, and "who to follow".
/// That's FAN-OUT (Part 20): one request -> many calls.
///  - Before step 9: called one after another, so the times add up, and the slow call blocks the page.
///  - Step 9+:      called in PARALLEL (Task.WhenAll), and the slow, optional call gets a timeout + fallback.
/// "Who to follow" is slow 1 time in 20 (2 seconds) to show tail latency.
/// </summary>
public sealed class HomeService(UserService users, FeedService feed, TrendingService trending, Db db, ICacheStrategy cache, Steps steps)
{
    static readonly TimeSpan SuggestTimeout = TimeSpan.FromMilliseconds(300);

    public async Task<HomePage> GetAsync(int userId, CancellationToken ct = default)
    {
        var notes = new List<string>();

        if (!steps.ParallelFanOut)
        {
            var me = await users.GetProfileAsync(userId, ct);
            var f = await feed.GetFeedAsync(userId, ct);
            var t = await trending.GetAsync(ct);
            var s = await WhoToFollowAsync(userId, ct);
            notes.Add("sequential: total time = sum of all four calls");
            return new HomePage(me, f, t, s, notes);
        }

        var meTask = users.GetProfileAsync(userId, ct);
        var feedTask = feed.GetFeedAsync(userId, ct);
        var trendTask = trending.GetAsync(ct);
        var suggestTask = WithTimeout(WhoToFollowCachedAsync(userId, ct), SuggestTimeout);

        await Task.WhenAll(meTask, feedTask, trendTask, suggestTask);   // total time = slowest call

        var suggestions = suggestTask.Result;
        if (suggestions is null) notes.Add("who-to-follow timed out after 300 ms -> fallback shown");
        notes.Add("parallel: total time = slowest call");
        return new HomePage(meTask.Result, feedTask.Result, trendTask.Result, suggestions ?? Fallback, notes);
    }

    static readonly List<User> Fallback = [new User { Id = 1, Handle = "dotnetoffice", Name = "The DotNet Office", Bio = "Follow for system design" }];

    Task<List<User>> WhoToFollowCachedAsync(int userId, CancellationToken ct) =>
        cache.GetOrCreateAsync($"suggest:{userId}", t => WhoToFollowAsync(userId, t), TimeSpan.FromSeconds(60), ct);

    async Task<List<User>> WhoToFollowAsync(int userId, CancellationToken ct)
    {
        // tail latency: 1 call in 20 is slow (a busy recommendation service)
        var extra = Random.Shared.Next(20) == 0 ? 2000 : 40;
        return await db.QueryAsync<User>(Sql.WhoToFollow, new { userId }, ct, extraMs: extra);
    }

    static async Task<T?> WithTimeout<T>(Task<T> task, TimeSpan timeout) where T : class
    {
        var done = await Task.WhenAny(task, Task.Delay(timeout));
        return done == task && task.IsCompletedSuccessfully ? task.Result : null;
    }
}
