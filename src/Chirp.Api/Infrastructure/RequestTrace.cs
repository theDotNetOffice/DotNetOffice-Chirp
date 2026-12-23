using System.Diagnostics;

namespace Chirp.Api.Infrastructure;

/// <summary>
/// Remembers, for the current HTTP request, whether the cache was hit or missed.
/// The middleware turns it into response headers the Angular app shows on every card:
///   X-Cache: HIT / MISS / NONE    X-Served-By: api1    X-Elapsed-Ms: 3
/// </summary>
public sealed class RequestTrace
{
    static readonly AsyncLocal<RequestTrace?> _current = new();
    public static RequestTrace? Current => _current.Value;

    public int Hits, Misses, Uncached;

    public string Summary => Misses > 0 ? "MISS" : Hits > 0 ? "HIT" : "NONE";

    public static void Hit() { if (_current.Value is { } t) Interlocked.Increment(ref t.Hits); }
    public static void Miss() { if (_current.Value is { } t) Interlocked.Increment(ref t.Misses); }

    public static IApplicationBuilder UseRequestTrace(IApplicationBuilder app, Steps steps, Metrics metrics) =>
        app.Use(async (ctx, next) =>
        {
            if (!ctx.Request.Path.StartsWithSegments("/api") || ctx.Request.Path.StartsWithSegments("/api/metrics"))
            {
                await next();
                return;
            }
            var trace = new RequestTrace();
            _current.Value = trace;
            var sw = Stopwatch.StartNew();
            ctx.Response.OnStarting(() =>
            {
                ctx.Response.Headers["X-Cache"] = trace.Summary;
                ctx.Response.Headers["X-Served-By"] = steps.Instance;
                ctx.Response.Headers["X-Elapsed-Ms"] = sw.Elapsed.TotalMilliseconds.ToString("0");
                ctx.Response.Headers["X-Step"] = steps.Current.ToString();
                return Task.CompletedTask;
            });
            try
            {
                await next();
            }
            catch (Exception ex) when (!ctx.Response.HasStarted)
            {
                // Overloaded database / pool exhausted: show it as a 503, like a real outage.
                ctx.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                await ctx.Response.WriteAsJsonAsync(new { error = ex.GetType().Name, message = ex.Message });
            }
            finally
            {
                metrics.Request(sw.Elapsed.TotalMilliseconds, ctx.Response.StatusCode);
            }
        });
}
