using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;

namespace ProfilePostgres.Models;

public class PgConnectionConfig
{
    public string Name { get; set; } = string.Empty;
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5432;
    public string Database { get; set; } = "postgres";
    public string Username { get; set; } = "postgres";

    [JsonIgnore]
    public string Password { get; set; } = string.Empty;

    public bool RememberPassword { get; set; } = false;
    public string? EncryptedPassword { get; set; }
    public string SslMode { get; set; } = "Prefer";
    public int CommandTimeout { get; set; } = 15;
    public DateTime LastUsedUtc { get; set; } = DateTime.UtcNow;

    public const string ProfilerApplicationName = "ProfilePostgres";

    public string DisplayLabel =>
        string.IsNullOrWhiteSpace(Name)
            ? $"{Host}:{Port}/{Database} ({Username})"
            : $"{Name} [{Host}:{Port}/{Database}]";

    public string BuildConnectionString(string? overrideDatabase = null, string? applicationName = null)
    {
        var ssl = Enum.TryParse<SslMode>(SslMode, true, out var parsed)
            ? parsed
            : Npgsql.SslMode.Prefer;

        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = Host.Trim(),
            Port = Port,
            Database = string.IsNullOrWhiteSpace(overrideDatabase) ? Database.Trim() : overrideDatabase.Trim(),
            Username = Username.Trim(),
            Password = Password,
            SslMode = ssl,
            ApplicationName = applicationName ?? ProfilerApplicationName,
            Timeout = 10,
            CommandTimeout = CommandTimeout,
            Pooling = true,
            MaxPoolSize = 10
        };

        return builder.ConnectionString;
    }

    public PgConnectionConfig Clone() => new()
    {
        Name = Name,
        Host = Host,
        Port = Port,
        Database = Database,
        Username = Username,
        Password = Password,
        RememberPassword = RememberPassword,
        EncryptedPassword = EncryptedPassword,
        SslMode = SslMode,
        CommandTimeout = CommandTimeout,
        LastUsedUtc = LastUsedUtc
    };
}

public static class ConnectionStore
{
    private static readonly string StoreFolder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ProfilePostgres");

    private static readonly string StorePath = Path.Combine(StoreFolder, "connections.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static List<PgConnectionConfig> Load()
    {
        try
        {
            if (!File.Exists(StorePath))
                return new List<PgConnectionConfig>();

            var json = File.ReadAllText(StorePath);
            var list = JsonSerializer.Deserialize<List<PgConnectionConfig>>(json, JsonOptions) ?? new();
            foreach (var item in list)
            {
                if (item.RememberPassword && !string.IsNullOrEmpty(item.EncryptedPassword))
                {
                    item.Password = Unprotect(item.EncryptedPassword);
                }
            }
            return list.OrderByDescending(c => c.LastUsedUtc).ToList();
        }
        catch
        {
            return new List<PgConnectionConfig>();
        }
    }

    public static void SaveRecent(PgConnectionConfig config)
    {
        try
        {
            Directory.CreateDirectory(StoreFolder);
            var list = Load();
            var existing = list.FirstOrDefault(c =>
                string.Equals(c.Host, config.Host, StringComparison.OrdinalIgnoreCase) &&
                c.Port == config.Port &&
                string.Equals(c.Database, config.Database, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(c.Username, config.Username, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                list.Remove(existing);
            }

            var copy = config.Clone();
            copy.LastUsedUtc = DateTime.UtcNow;
            copy.EncryptedPassword = copy.RememberPassword && !string.IsNullOrEmpty(copy.Password)
                ? Protect(copy.Password)
                : null;

            list.Insert(0, copy);
            if (list.Count > 20)
                list = list.Take(20).ToList();

            var json = JsonSerializer.Serialize(list, JsonOptions);
            File.WriteAllText(StorePath, json);
        }
        catch
        {
            // Ignore persistence errors so they never block connecting
        }
    }

    private static string Protect(string plain)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(plain);
        return Convert.ToBase64String(bytes);
    }

    private static string Unprotect(string encoded)
    {
        try
        {
            var bytes = Convert.FromBase64String(encoded);
            return System.Text.Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return string.Empty;
        }
    }
}
