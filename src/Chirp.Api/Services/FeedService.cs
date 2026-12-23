using Chirp.Api.Caching;
using Chirp.Api.Infrastructure;

namespace Chirp.Api.Services;

/// <summary>
/// The home feed: latest 20 posts from people I follow.
/// Steps 0-9: fan-out on READ (pull), optionally cached.
/// Step 10+: fan-out on WRITE (push) for normal users, pull for celebrities -> TimelineService.
/// </summary>
public sealed class FeedService(Db db, ICacheStrategy cache, UserService users, Steps steps, TimelineService timeline)
{
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    public async Task<List<FeedItem>> GetFeedAsync(int userId, CancellationToken ct = default)
    {
        if (steps.TimelinePush)
            return await timeline.ReadAsync(userId, ct);

        return await cache.GetOrCreateAsync($"feed:{userId}", token => LoadFromDbAsync(userId, token), Ttl, ct);
    }

    /// <summary>Pull: query the posts, then attach the authors.</summary>
    public async Task<List<FeedItem>> LoadFromDbAsync(int userId, CancellationToken ct)
    {
        var posts = await db.QueryAsync<Post>(Sql.FeedPosts, new { userId }, ct);
        return await AttachAuthorsAsync(posts, ct);
    }

    public async Task<List<FeedItem>> AttachAuthorsAsync(List<Post> posts, CancellationToken ct)
    {
        Dictionary<int, User> authors;
        if (steps.FanIn)
        {
            // STEP 9 fan-in / batching: 20 posts -> ONE users query
            authors = await users.GetUsersBatchedAsync(posts.Select(p => p.AuthorId), ct);
        }
        else
        {
            // Before step 9: the classic N+1 -> one lookup per post (each may be a DB query)
            authors = new Dictionary<int, User>();
            foreach (var id in posts.Select(p => p.AuthorId).Distinct())
                if (await users.GetUserAsync(id, ct) is { } u) authors[id] = u;
        }

        return posts.Where(p => authors.ContainsKey(p.AuthorId))
            .Select(p =>
            {
                var a = authors[p.AuthorId];
                return new FeedItem(p.Id, p.Text, p.Likes, p.CreatedAt, a.Id, a.Handle, a.Name, a.IsCelebrity, p.Comments, p.Retweets);
            }).ToList();
    }
}
