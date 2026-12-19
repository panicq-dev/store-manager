using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using StoreManager.Contracts;

namespace StoreManager.Desktop.Services;

public sealed record OutboxEntry(long Id, string Kind, string Payload, DateTimeOffset CreatedAt, int Attempts, string? LastError);

/// <summary>Banco SQLite local: guarda o cardápio e as configurações para vender sem internet,
/// a fila de vendas offline (outbox) e credenciais para login offline.</summary>
public sealed class LocalCache
{
    private readonly string _connectionString;

    public LocalCache()
    {
        Directory.CreateDirectory(LocalSettingsStore.DataFolder);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(LocalSettingsStore.DataFolder, "cache.db"),
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ToString();
        Execute("""
            CREATE TABLE IF NOT EXISTS kv (key TEXT PRIMARY KEY, value TEXT NOT NULL, updated_at TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS outbox (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                kind TEXT NOT NULL,
                payload TEXT NOT NULL,
                created_at TEXT NOT NULL,
                attempts INTEGER NOT NULL DEFAULT 0,
                last_error TEXT NULL);
            CREATE TABLE IF NOT EXISTS offline_users (
                username TEXT PRIMARY KEY,
                user_json TEXT NOT NULL,
                salt BLOB NOT NULL,
                hash BLOB NOT NULL);
            """);
    }

    private SqliteConnection Open()
    {
        var c = new SqliteConnection(_connectionString);
        c.Open();
        return c;
    }

    private void Execute(string sql, params (string Name, object? Value)[] args)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public void Set<T>(string key, T value) =>
        Execute("INSERT INTO kv(key, value, updated_at) VALUES($k, $v, $u) ON CONFLICT(key) DO UPDATE SET value = $v, updated_at = $u",
            ("$k", key), ("$v", JsonSerializer.Serialize(value, ApiClient.JsonOptions)), ("$u", DateTimeOffset.UtcNow.ToString("O")));

    public T? Get<T>(string key)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT value FROM kv WHERE key = $k";
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() is string json ? JsonSerializer.Deserialize<T>(json, ApiClient.JsonOptions) : default;
    }

    // ---- fila de sincronização ----

    public void Enqueue(string kind, object payload) =>
        Execute("INSERT INTO outbox(kind, payload, created_at) VALUES($k, $p, $c)",
            ("$k", kind), ("$p", JsonSerializer.Serialize(payload, payload.GetType(), ApiClient.JsonOptions)), ("$c", DateTimeOffset.UtcNow.ToString("O")));

    public IReadOnlyList<OutboxEntry> PendingOutbox()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id, kind, payload, created_at, attempts, last_error FROM outbox ORDER BY id";
        using var r = cmd.ExecuteReader();
        var list = new List<OutboxEntry>();
        while (r.Read())
            list.Add(new OutboxEntry(r.GetInt64(0), r.GetString(1), r.GetString(2), DateTimeOffset.Parse(r.GetString(3)),
                r.GetInt32(4), r.IsDBNull(5) ? null : r.GetString(5)));
        return list;
    }

    public int PendingCount()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM outbox";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public void Remove(long id) => Execute("DELETE FROM outbox WHERE id = $id", ("$id", id));

    public void MarkFailed(long id, string error) =>
        Execute("UPDATE outbox SET attempts = attempts + 1, last_error = $e WHERE id = $id", ("$id", id), ("$e", error));

    // ---- login offline ----

    public void RememberUser(string username, string password, UserDto user)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        Execute("""
            INSERT INTO offline_users(username, user_json, salt, hash) VALUES($u, $j, $s, $h)
            ON CONFLICT(username) DO UPDATE SET user_json = $j, salt = $s, hash = $h
            """,
            ("$u", username.Trim().ToLowerInvariant()), ("$j", JsonSerializer.Serialize(user, ApiClient.JsonOptions)), ("$s", salt), ("$h", hash));
    }

    public UserDto? VerifyOfflineUser(string username, string password)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT user_json, salt, hash FROM offline_users WHERE username = $u";
        cmd.Parameters.AddWithValue("$u", username.Trim().ToLowerInvariant());
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        var salt = (byte[])r["salt"];
        var expected = (byte[])r["hash"];
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(expected, actual)
            ? JsonSerializer.Deserialize<UserDto>(r.GetString(0), ApiClient.JsonOptions)
            : null;
    }
}

public static class CacheKeys
{
    public const string Catalog = "catalog";
    public const string StoreSettings = "store_settings";
}
