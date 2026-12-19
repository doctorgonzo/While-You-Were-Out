using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace WhileYouWereOut.Server;

public sealed record Account(long Id, string Name);

/// <summary>Who has an account, and who is signed in. Holds no passwords, and only fingerprints of sign-in tokens.</summary>
public sealed class Accounts
{
    static readonly TimeSpan SignInLasts = TimeSpan.FromDays(30);
    readonly string _connection;

    public Accounts(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _connection = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true }.ToString();
        Run("""
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS accounts (
                id INTEGER PRIMARY KEY AUTOINCREMENT, provider TEXT NOT NULL, subject TEXT NOT NULL,
                name TEXT NOT NULL, created INTEGER NOT NULL, UNIQUE (provider, subject));
            CREATE TABLE IF NOT EXISTS sessions (
                token TEXT PRIMARY KEY, account INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, expires INTEGER NOT NULL);
            """, c => c.ExecuteNonQuery());
    }

    /// <summary>The account for someone Discord or Google has vouched for, made on their first visit.</summary>
    public Account FindOrCreate(string provider, string subject, string? name) => Run("""
        INSERT INTO accounts (provider, subject, name, created) VALUES ($provider, $subject, $name, $now)
        ON CONFLICT (provider, subject) DO UPDATE SET subject = subject RETURNING id, name
        """, c => Read(c)!,
        ("$provider", provider), ("$subject", subject), ("$name", name ?? $"Neighbor {RandomNumberGenerator.GetInt32(1000, 10000)}"), ("$now", Now));

    /// <summary>Signs an account in. The token is the only copy; the database keeps a fingerprint of it.</summary>
    public string SignIn(long account)
    {
        string token = NewSecret();
        Run("DELETE FROM sessions WHERE expires < $now; INSERT INTO sessions VALUES ($token, $account, $expires)", c => c.ExecuteNonQuery(),
            ("$token", Fingerprint(token)), ("$account", account), ("$now", Now), ("$expires", Now + (long)SignInLasts.TotalSeconds));
        return token;
    }

    public Account? WhoIs(string token) => Run("""
        SELECT a.id, a.name FROM sessions s JOIN accounts a ON a.id = s.account WHERE s.token = $token AND s.expires > $now
        """, Read, ("$token", Fingerprint(token)), ("$now", Now));

    public void SignOut(string token) => Run("DELETE FROM sessions WHERE token = $token", c => c.ExecuteNonQuery(), ("$token", Fingerprint(token)));

    public static string NewSecret() => Base64Url(RandomNumberGenerator.GetBytes(32));
    public static string Fingerprint(string secret) => Base64Url(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
    static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    static Account? Read(SqliteCommand command)
    {
        using var row = command.ExecuteReader();
        return row.Read() ? new Account(row.GetInt64(0), row.GetString(1)) : null;
    }

    T Run<T>(string sql, Func<SqliteCommand, T> use, params (string, object)[] values)
    {
        using var connection = new SqliteConnection(_connection);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value);
        return use(command);
    }
}
