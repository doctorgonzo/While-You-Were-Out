using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using WhileYouWereOut.Rules;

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

    /// <summary>Set from the server's settings. Without premium, everybody's in the free clothes, whatever they picked before.</summary>
    public bool LockPremium;

    /// <summary>What they've picked to wear at home and on a job, and how their van's painted. Empty until they do.</summary>
    public (string Home, string Job, string Van) OutfitsOf(long account)
    {
        var picked = Picked(account);
        if (!LockPremium || HasPremium(account)) return picked;
        if (Outfits.IsFree(picked.Home, picked.Job, picked.Van is "" ? null : picked.Van)) return picked;
        var (home, job, van) = Outfits.Plain(picked.Home, picked.Job, picked.Van);
        return (home, job, van);
    }

    (string Home, string Job, string Van) Picked(long account) => database.Remember(("clothes", account), () => database.Run("SELECT home_outfit, job_outfit, van FROM accounts WHERE id = $id", command =>
    {
        using var row = command.ExecuteReader();
        return row.Read() ? (row.GetString(0), row.GetString(1), row.GetString(2)) : ("", "", "");
    }, ("$id", account)));

    /// <summary>The voice they picked, which is never premium, or empty until they do.</summary>
    public string VoiceOf(long account) => database.Remember(("voice", account), () => database.Run("SELECT voice FROM accounts WHERE id = $id", c => c.ExecuteScalar() as string ?? "", ("$id", account)));

    /// <summary>The van and the voice stay how they are if there's no telling how they want them.</summary>
    public void Wear(long account, string home, string job, string? van, string? voice = null) => database.Run("UPDATE accounts SET home_outfit = $home, job_outfit = $job, van = COALESCE($van, van), voice = COALESCE($voice, voice) WHERE id = $id",
        c => c.ExecuteNonQuery(), ("$home", home), ("$job", job), ("$van", (object?)van ?? DBNull.Value), ("$voice", (object?)voice ?? DBNull.Value), ("$id", account));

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
        if (request.HttpContext.Items.TryGetValue(typeof(Account), out var found)) return found as Account;
        var who = Token(request) is { } token ? WhoIs(token) : null;
        // Left where the window's log can find it, so it doesn't have to look them up again.
        if (who != null) request.HttpContext.Items[typeof(Account)] = who;
        return who;
    }

    public static string? Token(HttpRequest request) =>
        AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header) && header.Scheme == "Bearer" ? header.Parameter : null;

    Account? WhoIs(string token)
    {
        string print = Fingerprint(token);
        var (who, until) = database.Remember(("session", print), () => database.Run("""
            SELECT a.id, a.name, a.provider, a.subject, a.unnamed, s.expires FROM sessions s JOIN accounts a ON a.id = s.account WHERE s.token = $token AND a.banned = 0
            """, ReadUntil, ("$token", print)));
        return until > Database.Now ? who : null;
    }

    /// <summary>Their name, as other players see it. Null if there's nobody with that number.</summary>
    public string? NameOf(long account) => database.Remember(("name", account), () => database.Run("SELECT name FROM accounts WHERE id = $id", c => c.ExecuteScalar() as string, ("$id", account)));

    /// <summary>Them, for the window: their name and number, or "somebody" when it's anonymous.</summary>
    public string Logged(long account) => Terminal.Full ? $"{NameOf(account)}#{account}" : "somebody";

    public bool IsBanned(long account) => database.Run("SELECT banned FROM accounts WHERE id = $id", c => c.ExecuteScalar() is long banned && banned != 0, ("$id", account));

    /// <summary>On an answer to somebody who isn't signed in any more: why not, if they were thrown out. Their game says so and closes.</summary>
    public const string OutHeader = "X-WYWO-Out";

    readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _thrownOut = new(); // by the fingerprint of their sign-in, until the server stops

    /// <summary>Says "kicked" or "banned" on every answer to a game that was.</summary>
    public Task Watch(HttpContext context, RequestDelegate next)
    {
        if (!_thrownOut.IsEmpty && Token(context.Request) is { } token && _thrownOut.TryGetValue(Fingerprint(token), out string? why)) context.Response.Headers[OutHeader] = why;
        return next(context);
    }

    void Remember(long account, string why)
    {
        foreach (string print in database.Run("SELECT token FROM sessions WHERE account = $id", c =>
        {
            using var row = c.ExecuteReader();
            var all = new List<string>();
            while (row.Read()) all.Add(row.GetString(0));
            return all;
        }, ("$id", account))) _thrownOut[print] = why;
    }

    /// <summary>Signed out everywhere, and their game closes. They can sign straight back in.</summary>
    public void Kick(long account)
    {
        Remember(account, "kicked");
        SignOutEverywhere(account);
    }

    public void Ban(long account, bool banned)
    {
        if (banned) Remember(account, "banned");
        SetBanned(account, banned);
    }

    void SetBanned(long account, bool banned) => database.Run("UPDATE accounts SET banned = $banned WHERE id = $id; DELETE FROM sessions WHERE account = $id AND $banned = 1",
        c => c.ExecuteNonQuery(), ("$banned", banned ? 1 : 0), ("$id", account));

    /// <summary>Premium from whoever runs the place, for nothing. Taking it back leaves premium that was bought. False if there's nobody with that number.</summary>
    public bool Gift(long account, bool given) => database.Run("UPDATE accounts SET gifted = $given WHERE id = $id", c => c.ExecuteNonQuery() > 0, ("$given", given ? 1 : 0), ("$id", account));

    public bool HasPremium(long account) => database.Remember(("premium", account), () => database.Run("SELECT gifted != 0 OR itch != '' FROM accounts WHERE id = $id", c => c.ExecuteScalar() is long has && has != 0, ("$id", account)));

    public bool IsOperator(long account) => database.Run("SELECT provider, subject FROM accounts WHERE id = $id", command =>
    {
        using var row = command.ExecuteReader();
        return row.Read() && operators.Has(row.GetString(0), row.GetString(1));
    }, ("$id", account));

    public sealed record Somebody(long Id, string Name, long Joined, bool Banned, bool Gifted);

    /// <summary>Everybody with an account, newest first.</summary>
    public List<Somebody> Everybody() => database.Run("SELECT id, name, created, banned, gifted FROM accounts ORDER BY id DESC", command =>
    {
        using var row = command.ExecuteReader();
        var all = new List<Somebody>();
        while (row.Read()) all.Add(new(row.GetInt64(0), row.GetString(1), row.GetInt64(2), row.GetInt64(3) != 0, row.GetInt64(4) != 0));
        return all;
    });

    public sealed record Entry(long Id, string Name, string Provider, long Joined, bool Banned, bool Gifted, bool Bought, bool Operator, bool HasHouse, int? Lot);

    /// <summary>Everybody with an account, newest first, with everything the admin window shows.</summary>
    public List<Entry> Ledger() => database.Run("""
        SELECT a.id, a.name, a.provider, a.subject, a.created, a.banned, a.gifted, a.itch != '', EXISTS (SELECT 1 FROM houses h WHERE h.account = a.id),
            (SELECT h.lot FROM houses h WHERE h.account = a.id)
        FROM accounts a ORDER BY a.id DESC
        """, command =>
    {
        using var row = command.ExecuteReader();
        var all = new List<Entry>();
        while (row.Read())
            all.Add(new(row.GetInt64(0), row.GetString(1), row.GetString(2), row.GetInt64(4), row.GetInt64(5) != 0, row.GetInt64(6) != 0, row.GetInt64(7) != 0,
                operators.Has(row.GetString(2), row.GetString(3)), row.GetInt64(8) != 0, row.IsDBNull(9) ? null : row.GetInt32(9)));
        return all;
    });

    /// <summary>Whatever they bought on itch stops counting here. False if they hadn't.</summary>
    public bool ForgetItch(long account) => database.Run("UPDATE accounts SET itch = '' WHERE id = $id AND itch != ''", c => c.ExecuteNonQuery() > 0, ("$id", account));

    /// <summary>Every game they're signed in on has to sign in again.</summary>
    public void SignOutEverywhere(long account) => database.Run("DELETE FROM sessions WHERE account = $id", c => c.ExecuteNonQuery(), ("$id", account));

    /// <summary>A new name, whether or not they'd picked one. False if there's nobody with that number.</summary>
    public bool Rename(long account, string name) => database.Run("UPDATE accounts SET name = $name, unnamed = 0 WHERE id = $id", c => c.ExecuteNonQuery() > 0, ("$name", name), ("$id", account));

    public void SignOut(string token) => database.Run("DELETE FROM sessions WHERE token = $token", c => c.ExecuteNonQuery(), ("$token", Fingerprint(token)));

    public static string NewSecret() => Base64Url(RandomNumberGenerator.GetBytes(32));
    public static string Fingerprint(string secret) => Base64Url(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
    static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    (Account? who, long until) ReadUntil(SqliteCommand command)
    {
        using var row = command.ExecuteReader();
        return row.Read() ? (new Account(row.GetInt64(0), row.GetString(1), operators.Has(row.GetString(2), row.GetString(3)), row.GetInt64(4) != 0), row.GetInt64(5)) : (null, 0);
    }

    Account? Read(SqliteCommand command)
    {
        using var row = command.ExecuteReader();
        return row.Read() ? new Account(row.GetInt64(0), row.GetString(1), operators.Has(row.GetString(2), row.GetString(3)), row.GetInt64(4) != 0) : null;
    }
}
