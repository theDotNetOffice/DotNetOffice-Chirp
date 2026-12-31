using StackExchange.Redis;

namespace Chirp.Api.Caching;

/// <summary>
/// STEP 5 — distributed lock (Parts 14 and 15): SET key value NX PX 5000.
/// Only ONE server in the whole cluster rebuilds the hot key. The expiry means a crashed holder
/// can't block everyone forever.
/// </summary>
public sealed class RedisLock(IConnectionMultiplexer redis)
{
    public async Task<bool> TryAcquireAsync(string name, TimeSpan expiry)
    {
        try
        {
            return await redis.GetDatabase().StringSetAsync("lock:" + name, Environment.MachineName, expiry, When.NotExists);
        }
        catch (RedisException)
        {
            return true;   // Redis down: let this server do the work rather than nobody
        }
    }
}
