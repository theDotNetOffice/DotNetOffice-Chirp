namespace Chirp.Api;

public sealed class User
{
    public int Id { get; set; }
    public string Handle { get; set; } = "";
    public string Name { get; set; } = "";
    public string Bio { get; set; } = "";
    public int Followers { get; set; }
    public bool IsCelebrity { get; set; }
}

public sealed class Post
{
    public long Id { get; set; }
    public int AuthorId { get; set; }
    public string Text { get; set; } = "";
    public int Likes { get; set; }
    public int Comments { get; set; }
    public int Retweets { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed record FeedItem(long Id, string Text, int Likes, DateTime CreatedAt, int AuthorId, string AuthorHandle, string AuthorName, bool AuthorIsCelebrity, int Comments = 0, int Retweets = 0);

public sealed record Profile(User User, int PostCount, int Following);

public sealed record HomePage(Profile? Me, List<FeedItem> Feed, List<FeedItem> Trending, List<User> WhoToFollow, List<string> Notes);

public sealed record NewPost(int AuthorId, string Text);

public sealed record NewBio(string Bio);

public sealed record Comment(long Id, long PostId, int AuthorId, string AuthorName, string AuthorHandle, string Text, DateTime CreatedAt);

public sealed record NewComment(int AuthorId, string Text);

public sealed record RetweetBody(int UserId);
