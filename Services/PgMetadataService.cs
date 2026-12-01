using Npgsql;
using ProfilePostgres.Models;

namespace ProfilePostgres.Services;

public sealed class PgServerInfo
{
    public string ServerVersion { get; set; } = string.Empty;
    public string CurrentUser { get; set; } = string.Empty;
    public bool IsSuperUser { get; set; }
    public bool HasPgStatStatements { get; set; }
}

public static class PgMetadataService
{
    public static async Task<PgServerInfo> TestConnectionAsync(PgConnectionConfig config, CancellationToken ct = default)
    {
        await using var conn = new NpgsqlConnection(config.BuildConnectionString());
        await conn.OpenAsync(ct);

        var info = new PgServerInfo();

        await using (var cmd = new NpgsqlCommand(
            "/* ProfilePostgres */ SELECT version(), current_user, current_setting('is_superuser') = 'on';", conn))
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            if (await reader.ReadAsync(ct))
            {
                info.ServerVersion = reader.IsDBNull(0) ? string.Empty : reader.GetString(0);
                info.CurrentUser = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                info.IsSuperUser = !reader.IsDBNull(2) && reader.GetBoolean(2);
            }
        }

        await using (var cmdExt = new NpgsqlCommand(
            "/* ProfilePostgres */ SELECT EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'pg_stat_statements');", conn))
        {
            var result = await cmdExt.ExecuteScalarAsync(ct);
            info.HasPgStatStatements = result is bool b && b;
        }

        return info;
    }

    public static async Task<List<string>> ListDatabasesAsync(PgConnectionConfig config, CancellationToken ct = default)
    {
        var databases = new List<string>();
        var targetDb = string.IsNullOrWhiteSpace(config.Database) ? "postgres" : config.Database;

        await using var conn = new NpgsqlConnection(config.BuildConnectionString(overrideDatabase: targetDb));
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(
            "/* ProfilePostgres */ SELECT datname FROM pg_database WHERE datistemplate = false AND datallowconn = true ORDER BY datname;",
            conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        while (await reader.ReadAsync(ct))
        {
            if (!reader.IsDBNull(0))
            {
                databases.Add(reader.GetString(0));
            }
        }

        return databases;
    }
}
