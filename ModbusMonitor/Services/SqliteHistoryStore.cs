using Microsoft.Data.Sqlite;
using ModbusMonitor.Models;

namespace ModbusMonitor.Services;

public sealed class SqliteHistoryStore
{
    private readonly string _connStr;

    public SqliteHistoryStore(string dbPath)
    {
        _connStr = $"Data Source={dbPath};Cache=Shared";
    }

    public async Task InitAsync()
    {
        await using var conn = new SqliteConnection(_connStr);
        await conn.OpenAsync();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode=WAL;
            PRAGMA synchronous=NORMAL;

            CREATE TABLE IF NOT EXISTS samples(
                device_id TEXT NOT NULL,
                tag_id TEXT NOT NULL,
                ts_ms INTEGER NOT NULL,
                value REAL NOT NULL,
                quality INTEGER NOT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_samples
                ON samples(device_id, tag_id, ts_ms);
            """;

        await cmd.ExecuteNonQueryAsync();
    }

    public async Task WriteBatchAsync(IReadOnlyList<Sample> batch, CancellationToken ct)
    {
        if (batch.Count == 0) return;

        await using var conn = new SqliteConnection(_connStr);
        await conn.OpenAsync(ct);
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText =
            "INSERT INTO samples(device_id, tag_id, ts_ms, value, quality) VALUES($d, $t, $ts, $v, $q);";

        var pd = cmd.CreateParameter(); pd.ParameterName = "$d"; cmd.Parameters.Add(pd);
        var pt = cmd.CreateParameter(); pt.ParameterName = "$t"; cmd.Parameters.Add(pt);
        var pts = cmd.CreateParameter(); pts.ParameterName = "$ts"; cmd.Parameters.Add(pts);
        var pv = cmd.CreateParameter(); pv.ParameterName = "$v"; cmd.Parameters.Add(pv);
        var pq = cmd.CreateParameter(); pq.ParameterName = "$q"; cmd.Parameters.Add(pq);

        foreach (var s in batch)
        {
            pd.Value = s.DeviceId;
            pt.Value = s.TagId;
            pts.Value = s.TimestampMs;
            pv.Value = s.Value;
            pq.Value = (int)s.Quality;

            await cmd.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }
}