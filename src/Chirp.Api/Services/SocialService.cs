using Chirp.Api.Caching;
using Chirp.Api.Infrastructure;

namespace Chirp.Api.Services;

/// <summary>
/// Comments and retweets: the "social" part of Chirp.
/// Comments are read far more than written -> cache-aside per post, deleted when someone comments.
/// A retweet pushes the post into the retweeter's followers' timelines (same path as step 10).
/// </summary>
public sealed class SocialService(Db db, ICacheStrategy cache, Steps steps, TimelineService timeline, UserService users)
{
    static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    public sealed record CachedComments(List<Comment> Items);

    public async Task<List<Comment>> GetCommentsAsync(long postId, CancellationToken ct) =>
        (await cache.GetOrCreateAsync($"comments:{postId}",
            async t => new CachedComments(await db.QueryAsync<Comment>(Sql.CommentsByPost, new { postId }, t)), Ttl, ct)).Items;

    public async Task<long?> AddCommentAsync(long postId, NewComment c, CancellationToken ct)
    {
        var id = await db.QuerySingleAsync<long?>(Sql.InsertComment, new { postId, authorId = c.AuthorId, text = c.Text }, ct);
        if (id is null) return null;                        // no such post
        await cache.RemoveAsync($"comments:{postId}", ct);  // write: update the database, then delete the cached copies
        await cache.RemoveAsync($"post:{postId}", ct);      // (the comment count changed)
        return id;
    }

    public async Task<int?> RetweetAsync(long postId, int userId, CancellationToken ct)
    {
        var count = await db.QuerySingleAsync<int?>(Sql.InsertRetweet, new { userId, postId }, ct);
        if (count is null) return null;                     // already retweeted (or no such post)
        await cache.RemoveAsync($"post:{postId}", ct);
        if (steps.TimelinePush && await users.GetUserAsync(userId, ct) is { } me)
            await timeline.FanOutOnWriteAsync(postId, me, ct);   // my followers see it in their timelines
        return count;
    }
}
