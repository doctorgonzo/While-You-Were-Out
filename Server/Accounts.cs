using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace WhileYouWereOut.Server;

public sealed record Account(long Id, string Name, bool Operator, bool Unnamed);

/// <summary>Who has an account, and who is signed in. Holds no passwords, and only fingerprints of sign-in tokens.</summary>
public sealed class Accounts(Database database, Operators operators)
{
    static readonly TimeSpan SignInLasts = TimeSpan.FromDays(30);

    /// <summary>The account for someone Discord or Google has vouched for, made on their first visit.</summary>
    public Account FindOrCreate(string provider, string subject, string? name) => database.Run("""
        INSERT INTO accounts (provider, subject, name, created, unnamed) VALUES ($provider, $subject, $name, $now, $unnamed)
        ON CONFLICT (provider, subject) DO UPDATE SET subject = subject RETURNING id, name, provider, subject, unnamed
        """, c => Read(c)!,
        ("$provider", provider), ("$subject", subject), ("$name", name ?? $"Neighbor {RandomNumberGenerator.GetInt32(1000, 10000)}"), ("$now", Database.Now), ("$unnamed", name == null ? 1 : 0));

    /// <summary>The name they picked, if they haven't got one already. It's once only.</summary>
    public bool SetName(long account, string name) => database.Run("UPDATE accounts SET name = $name, unnamed = 0 WHERE id = $id AND unnamed = 1",
        c => c.ExecuteNonQuery() > 0, ("$name", name), ("$id", account));

    /// <summary>What they've picked to wear at home and on a job, and how their van's painted. Empty until they do.</summary>
    public (string Home, string Job, string Van) OutfitsOf(long account) => database.Run("SELECT home_outfit, job_outfit, van FROM accounts WHERE id = $id", command =>
    {
        using var row = command.ExecuteReader();
        return row.Read() ? (row.GetString(0), row.GetString(1), row.GetString(2)) : ("", "", "");
    }, ("$id", account));

    /// <summary>The van stays how it is if there's no telling how they want it.</summary>
    public void Wear(long account, string home, string job, string? van) => database.Run("UPDATE accounts SET home_outfit = $home, job_outfit = $job, van = COALESCE($van, van) WHERE id = $id",
        c => c.ExecuteNonQuery(), ("$home", home), ("$job", job), ("$van", (object?)van ?? DBNull.Value), ("$id", account));

    public bool Exists(string provider, string subject) => database.Run("SELECT COUNT(*) FROM accounts WHERE provider = $provider AND subject = $subject",
        c => (long)c.ExecuteScalar()! > 0, ("$provider", provider), ("$subject", subject));

    /// <summary>Signs an account in. The token is the only copy; the database keeps a fingerprint of it.</summary>
    public string SignIn(long account)
    {
        string token = NewSecret();
        database.Run("DELETE FROM sessions WHERE expires < $now; INSERT INTO sessions VALUES ($token, $account, $expires)", c => c.ExecuteNonQuery(),
            ("$token", Fingerprint(token)), ("$account", account), ("$now", Database.Now), ("$expires", Database.Now + (long)SignInLasts.TotalSeconds));
        return token;
    }

    /// <summary>Who sent this, or null if they aren't signed in.</summary>
    public Account? WhoIs(HttpRequest request)
    {
        var who = Token(request) is { } token ? WhoIs(token) : null;
        // Left where the window's log can find it, so it doesn't have to look them up again.
        if (who != null) request.HttpContext.Items[typeof(Account)] = who;
        return who;
    }

    public static string? Token(HttpRequest request) =>
        AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header) && header.Scheme == "Bearer" ? header.Parameter : null;

    Account? WhoIs(string token) => database.Run("""
        SELECT a.id, a.name, a.provider, a.subject, a.unnamed FROM sessions s JOIN accounts a ON a.id = s.account WHERE s.token = $token AND s.expires > $now
        """, Read, ("$token", Fingerprint(token)), ("$now", Database.Now));

    public void SignOut(string token) => database.Run("DELETE FROM sessions WHERE token = $token", c => c.ExecuteNonQuery(), ("$token", Fingerprint(token)));

    public static string NewSecret() => Base64Url(RandomNumberGenerator.GetBytes(32));
    public static string Fingerprint(string secret) => Base64Url(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
    static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    Account? Read(SqliteCommand command)
    {
        using var row = command.ExecuteReader();
        return row.Read() ? new Account(row.GetInt64(0), row.GetString(1), operators.Has(row.GetString(2), row.GetString(3)), row.GetInt64(4) != 0) : null;
    }
}
