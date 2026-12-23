using System.Threading.RateLimiting;
using Chirp.Api;
using Chirp.Api.Caching;
using Chirp.Api.Infrastructure;
using Chirp.Api.Services;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);
var steps = new Steps(builder.Configuration);
builder.Services.AddSingleton(steps);
builder.Services.AddSingleton<Metrics>();
builder.Services.AddSingleton<Db>();

// ---------- Redis (always running as infrastructure; used for caching from step 2) ----------
var redisCs = builder.Configuration.GetConnectionString("Redis")
              ?? "redis:6379,abortConnect=false,connectTimeout=2000,syncTimeout=1000,allowAdmin=true";
var redisOptions = ConfigurationOptions.Parse(redisCs);
// STEP 11: when Redis is down, fail at once instead of queueing commands until a timeout
if (steps.ResilientRedis) redisOptions.BacklogPolicy = BacklogPolicy.FailFast;
var mux = ConnectionMultiplexer.Connect(redisOptions);
builder.Services.AddSingleton<IConnectionMultiplexer>(mux);

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<RedisCircuit>();
builder.Services.AddSingleton<IDistributedCache>(sp =>
{
    IDistributedCache redis = new RedisCache(Options.Create(new RedisCacheOptions
    {
        InstanceName = "chirp:",
        ConnectionMultiplexerFactory = () => Task.FromResult<IConnectionMultiplexer>(mux)
    }));
    // STEP 11: survive Redis going down
    return steps.ResilientRedis ? new SafeDistributedCache(redis, sp.GetRequiredService<RedisCircuit>()) : redis;
});
builder.Services.AddHybridCache();   // uses the IDistributedCache above (Redis) as its L2

// ---------- the cache for this step ----------
builder.Services.AddSingleton<ICacheStrategy>(sp => steps.Current switch
{
    0 => new NoCacheStrategy(),
    1 => ActivatorUtilities.CreateInstance<MemoryCacheStrategy>(sp),
    2 => ActivatorUtilities.CreateInstance<RedisCacheStrategy>(sp),
    _ => ActivatorUtilities.CreateInstance<HybridCacheStrategy>(sp)
});

builder.Services.AddSingleton<BloomFilter>(_ => new BloomFilter());
builder.Services.AddSingleton<RedisLock>();
builder.Services.AddSingleton<UserService>();
builder.Services.AddSingleton<TimelineService>();
builder.Services.AddSingleton<FeedService>();
builder.Services.AddSingleton<TrendingService>();
builder.Services.AddSingleton<PostService>();
builder.Services.AddSingleton<HomeService>();
builder.Services.AddSingleton<LikeService>();
builder.Services.AddSingleton<SocialService>();
builder.Services.AddHostedService<LikeFlusher>();
builder.Services.AddSingleton<CacheWarmer>();
builder.Services.AddHostedService<StartupJobs>();
builder.Services.AddHostedService<TrendingRefresher>();

// ---------- STEP 6: thundering herd protection (Part 16) ----------
// per-user token bucket + a cap on requests in flight. Extra requests get 429 + Retry-After,
// and well-behaved clients retry with backoff + jitter.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = (ctx, _) =>
    {
        ctx.HttpContext.Response.Headers.RetryAfter = "1";
        return ValueTask.CompletedTask;
    };
    static bool Exempt(HttpContext c) => !c.Request.Path.StartsWithSegments("/api") || c.Request.Path.StartsWithSegments("/api/metrics");

    var perUser = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        !steps.RateLimit || Exempt(ctx)
            ? RateLimitPartition.GetNoLimiter("none")
            : RateLimitPartition.GetTokenBucketLimiter(
                ctx.Request.Headers["X-User-Id"].ToString() is { Length: > 0 } u ? u : ctx.Connection.RemoteIpAddress?.ToString() ?? "anon",
                _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = 10, TokensPerPeriod = 5, ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                    QueueLimit = 0, AutoReplenishment = true
                }));
    var inFlight = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
        !steps.RateLimit || Exempt(ctx)
            ? RateLimitPartition.GetNoLimiter("none")
            : RateLimitPartition.GetConcurrencyLimiter("all",
                _ => new ConcurrencyLimiterOptions { PermitLimit = 60, QueueLimit = 0 }));
    o.GlobalLimiter = PartitionedRateLimiter.CreateChained(perUser, inFlight);
});

var app = builder.Build();
RequestTrace.UseRequestTrace(app, steps, app.Services.GetRequiredService<Metrics>());
app.UseRateLimiter();

// ---------- API ----------
var api = app.MapGroup("/api");

api.MapGet("/step", () => new { step = steps.Current, name = steps.Name, instance = steps.Instance, cache = app.Services.GetRequiredService<ICacheStrategy>().Name });

api.MapGet("/feed/{userId:int}", (int userId, FeedService feed, CancellationToken ct) => feed.GetFeedAsync(userId, ct));

api.MapGet("/trending", async (HttpContext http, TrendingService trending, CancellationToken ct) =>
{
    // STEP 12 (Part 2): the same answer for everyone for a few seconds -> let the browser and the edge keep it
    if (steps.HttpCaching) http.Response.Headers.CacheControl = "public, max-age=5";
    return await trending.GetAsync(ct);
});

api.MapGet("/home/{userId:int}", (int userId, HomeService home, CancellationToken ct) => home.GetAsync(userId, ct));

api.MapGet("/users/random", async (Db db, CancellationToken ct) => new { id = await db.QuerySingleAsync<int>(Sql.RandomUserId, ct: ct) });

api.MapGet("/users/{id:int}", async (int id, UserService users, CancellationToken ct) =>
    await users.GetProfileAsync(id, ct) is { } p ? Results.Ok(p) : Results.NotFound());

api.MapPut("/users/{id:int}/bio", async (int id, NewBio body, UserService users, CancellationToken ct) =>
{
    await users.UpdateBioAsync(id, body.Bio, ct);
    return Results.NoContent();
});

api.MapGet("/posts/hot-ids", (Db db, CancellationToken ct) => db.QueryAsync<long>(Sql.HotPostIds, ct: ct));

api.MapGet("/posts/{id:long}", async (long id, PostService posts, CancellationToken ct) =>
    await posts.GetAsync(id, ct) is { } p ? Results.Ok(p) : Results.NotFound());

api.MapPost("/posts/{id:long}/like", async (long id, LikeService likes, CancellationToken ct) =>
{
    await likes.LikeAsync(id, ct);
    return Results.Accepted();
});

api.MapGet("/posts/{id:long}/comments", (long id, SocialService social, CancellationToken ct) => social.GetCommentsAsync(id, ct));

api.MapPost("/posts/{id:long}/comments", async (long id, NewComment body, SocialService social, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(body.Text) || body.Text.Length > 280) return Results.BadRequest("1 to 280 characters");
    return await social.AddCommentAsync(id, body, ct) is { } cid ? Results.Created($"/api/posts/{id}/comments/{cid}", new { id = cid }) : Results.NotFound();
});

api.MapPost("/posts/{id:long}/retweet", async (long id, RetweetBody body, SocialService social, CancellationToken ct) =>
    await social.RetweetAsync(id, body.UserId, ct) is { } n ? Results.Ok(new { retweets = n }) : Results.Ok(new { retweets = (int?)null, note = "already retweeted" }));

api.MapPost("/posts", async (NewPost body, PostService posts, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(body.Text) || body.Text.Length > 280) return Results.BadRequest("1 to 280 characters");
    var id = await posts.CreateAsync(body, ct);
    return Results.Created($"/api/posts/{id}", new { id });
});

api.MapPost("/admin/warm", async (CacheWarmer warmer, CancellationToken ct) => new { warmed = await warmer.WarmAsync(ct) });

api.MapPost("/admin/flush", async (IConnectionMultiplexer redis, IMemoryCache memory) =>
{
    foreach (var ep in redis.GetEndPoints()) await redis.GetServer(ep).FlushDatabaseAsync();
    (memory as MemoryCache)?.Compact(1.0);
    return Results.Ok(new { flushed = true, note = "HybridCache L1 copies expire within 10 s (or restart the API)" });
});

api.MapGet("/metrics", async (Metrics metrics, IConnectionMultiplexer redis, LikeService likes, PostService posts) =>
{
    double? usedMb = null;
    try
    {
        var server = redis.GetServer(redis.GetEndPoints()[0]);
        var info = await server.InfoAsync("memory").WaitAsync(TimeSpan.FromMilliseconds(300));
        var used = info.SelectMany(g => g).FirstOrDefault(kv => kv.Key == "used_memory").Value;
        if (double.TryParse(used, out var bytes)) usedMb = Math.Round(bytes / 1024 / 1024, 1);
    }
    catch { /* Redis down: dashboard shows it */ }
    object? extra = steps.Current >= 12 ? new { pendingLikes = await likes.PendingAsync(), lru = posts.Lru.Stats() } : null;
    return Results.Ok(metrics.Snapshot(steps, usedMb, extra));
});

app.MapGet("/health", () => "ok");

app.Run();
