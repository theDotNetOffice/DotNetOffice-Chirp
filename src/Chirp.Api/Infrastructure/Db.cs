using Dapper;
using Npgsql;

namespace Chirp.Api.Infrastructure;

/// <summary>
/// Every database call goes through here, so we can count queries for the dashboard.
/// DB_LATENCY_MS adds a small delay to each query to behave like a real, remote database
/// (in a real company the database is on another machine, a few milliseconds away).
/// The pool is small on purpose (DB_POOL_SIZE), so heavy load really queues up and fails.
/// </summary>
public sealed class Db
{
    readonly NpgsqlDataSource _ds;
    readonly Metrics _metrics;
    readonly int _latencyMs;

    public Db(IConfiguration config, Metrics metrics)
    {
        _metrics = metrics;
        _latencyMs = int.TryParse(config["DB_LATENCY_MS"], out var l) ? l : 25;
        var pool = int.TryParse(config["DB_POOL_SIZE"], out var p) ? p : 20;
        var cs = new NpgsqlConnectionStringBuilder(config.GetConnectionString("Postgres")
                    ?? "Host=postgres;Database=chirp;Username=chirp;Password=chirp")
        {
            MaxPoolSize = pool,
            Timeout = 5,          // seconds to wait for a free connection before failing
            CommandTimeout = 10
        };
        _ds = NpgsqlDataSource.Create(cs.ConnectionString);
        DefaultTypeMap.MatchNamesWithUnderscores = true;
    }

    /// <param name="extraMs">extra simulated work for heavy queries (e.g. the trending aggregation)</param>
    public async Task<List<T>> QueryAsync<T>(string sql, object? args = null, CancellationToken ct = default, int extraMs = 0)
    {
        _metrics.DbQuery();
        await using var conn = await _ds.OpenConnectionAsync(ct);
        if (_latencyMs + extraMs > 0) await Task.Delay(_latencyMs + extraMs, ct);   // simulated network distance (connection is held, like a real slow query)
        var rows = await conn.QueryAsync<T>(new CommandDefinition(sql, args, cancellationToken: ct));
        return rows.AsList();
    }

    public async Task<T?> QuerySingleAsync<T>(string sql, object? args = null, CancellationToken ct = default) =>
        (await QueryAsync<T>(sql, args, ct)).FirstOrDefault();

    public async Task<int> ExecuteAsync(string sql, object? args = null, CancellationToken ct = default)
    {
        _metrics.DbQuery();
        await using var conn = await _ds.OpenConnectionAsync(ct);
        if (_latencyMs > 0) await Task.Delay(_latencyMs, ct);
        return await conn.ExecuteAsync(new CommandDefinition(sql, args, cancellationToken: ct));
    }
}
