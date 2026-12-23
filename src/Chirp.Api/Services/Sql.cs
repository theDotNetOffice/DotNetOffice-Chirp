namespace Chirp.Api.Services;

/// <summary>All SQL in one place, so it's easy to show in the video.</summary>
public static class Sql
{
    public const string FeedItemColumns = """
        p.id AS Id, p.text AS Text, p.likes AS Likes, p.created_at AS CreatedAt,
        u.id AS AuthorId, u.handle AS AuthorHandle, u.name AS AuthorName, u.is_celebrity AS AuthorIsCelebrity
        """;

    // Home feed (fan-out on READ / pull): latest posts from everyone I follow
    public const string FeedPosts = """
        SELECT p.id, p.author_id, p.text, p.likes, p.created_at
        FROM posts p
        JOIN follows f ON f.followee_id = p.author_id
        WHERE f.follower_id = @userId
        ORDER BY p.created_at DESC
        LIMIT 20
        """;

    public const string UserById = "SELECT id, handle, name, bio, followers, is_celebrity FROM users WHERE id = @id";

    // STEP 9 fan-in: one query for many authors instead of one query per post (N+1)
    public const string UsersByIds = "SELECT id, handle, name, bio, followers, is_celebrity FROM users WHERE id = ANY(@ids)";

    public const string ProfileCounts = """
        SELECT (SELECT count(*) FROM posts WHERE author_id = @id) AS posts,
               (SELECT count(*) FROM follows WHERE follower_id = @id) AS following
        """;

    // The "hot key": same answer for everyone, expensive to compute
    public static readonly string Trending = $"""
        SELECT {FeedItemColumns}
        FROM posts p JOIN users u ON u.id = p.author_id
        WHERE p.created_at > now() - interval '24 hours'
        ORDER BY p.likes DESC
        LIMIT 10
        """;

    public static readonly string PostById = $"SELECT {FeedItemColumns} FROM posts p JOIN users u ON u.id = p.author_id WHERE p.id = @id";

    public static readonly string PostsByIds = $"SELECT {FeedItemColumns} FROM posts p JOIN users u ON u.id = p.author_id WHERE p.id = ANY(@ids)";

    public const string InsertPost = "INSERT INTO posts (author_id, text) VALUES (@authorId, @text) RETURNING id";

    public const string LikeOne = "UPDATE posts SET likes = likes + 1 WHERE id = @id";
    public const string LikeBatch = "UPDATE posts p SET likes = p.likes + v.n FROM unnest(@ids, @counts) AS v(id, n) WHERE p.id = v.id";
    public const string UpdateBio = "UPDATE users SET bio = @bio WHERE id = @id";

    public const string WhoToFollow = """
        SELECT id, handle, name, bio, followers, is_celebrity FROM users
        WHERE id NOT IN (SELECT followee_id FROM follows WHERE follower_id = @userId) AND id <> @userId
        ORDER BY followers DESC
        LIMIT 3
        """;

    public const string FollowerIds = "SELECT follower_id FROM follows WHERE followee_id = @authorId";

    public const string CelebrityFolloweeIds = """
        SELECT f.followee_id FROM follows f JOIN users u ON u.id = f.followee_id
        WHERE f.follower_id = @userId AND u.is_celebrity
        """;

    public static readonly string RecentPostsByAuthor = $"""
        SELECT {FeedItemColumns} FROM posts p JOIN users u ON u.id = p.author_id
        WHERE p.author_id = @authorId ORDER BY p.created_at DESC LIMIT 20
        """;

    public const string NormalFeedIds = """
        SELECT p.id FROM posts p
        JOIN follows f ON f.followee_id = p.author_id
        JOIN users u ON u.id = p.author_id
        WHERE f.follower_id = @userId AND NOT u.is_celebrity
        ORDER BY p.created_at DESC
        LIMIT 200
        """;

    public const string AllPostIds = "SELECT id FROM posts";
    public const string HotPostIds = "SELECT id FROM posts ORDER BY likes DESC LIMIT 2000";
    public const string TopUserIds = "SELECT id FROM users ORDER BY followers DESC LIMIT 200";
    public const string RandomUserId = "SELECT id FROM users WHERE NOT is_celebrity ORDER BY random() LIMIT 1";
}
