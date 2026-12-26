using Microsoft.Data.Sqlite;

namespace WhileYouWereOut.Server;

/// <summary>
/// How many people play from each country, each day and each month. Some places have laws about games with a lot of players there,
/// and this is how we know whether that's us. Only the totals are kept. Which country somebody's in never
/// is, and neither is their address. The list of who's been counted this month doesn't say where they were, and it's gone when the
/// month is. (docs/privacy.md)
/// </summary>
public sealed class Countries
{
    const string Unknown = "??";

    readonly Database _database;
    readonly Lock _counting = new();
    readonly HashSet<long> _today = []; // only in memory, so a restart can count somebody twice in one day, and never in a month
    string _day = "";

    public Countries(Database database)
    {
        _database = database;
        // Span is a day, 2026-12-25, or a month, 2026-12.
        database.Run("""
            CREATE TABLE IF NOT EXISTS countries (span TEXT NOT NULL, country TEXT NOT NULL, people INTEGER NOT NULL, PRIMARY KEY (span, country));
            CREATE TABLE IF NOT EXISTS counted (account INTEGER PRIMARY KEY REFERENCES accounts (id) ON DELETE CASCADE, month TEXT NOT NULL);
            """, c => c.ExecuteNonQuery());
    }

    /// <summary>After every request. The first from somebody each day counts them.</summary>
    public async Task Watch(HttpContext context, RequestDelegate next)
    {
        await next(context);
        if (context.Items.TryGetValue(typeof(Account), out var found) && found is Account who && From(context.Request) is { } country) Count(who.Id, country, DateTime.UtcNow);
    }

    /// <summary>What Cloudflare says, or null if it didn't come through there: that's somebody on this PC or this network.</summary>
    static string? From(HttpRequest request)
    {
        string country = request.Headers["CF-IPCountry"].ToString().ToUpperInvariant();
        if (country.Length == 0 && request.Headers["CF-Connecting-IP"].Count == 0) return null;
        return country.Length == 2 && country.All(char.IsAsciiLetterUpper) && country != "XX" ? country : Unknown; // XX is Cloudflare not knowing, and T1 is Tor
    }

    void Count(long account, string country, DateTime now)
    {
        string day = now.ToString("yyyy-MM-dd"), month = day[..7];
        lock (_counting)
        {
            if (day != _day)
            {
                _today.Clear();
                _day = day;
            }
            if (!_today.Add(account)) return;
        }
        try
        {
            lock (_database.Changing)
            {
                _database.Run("DELETE FROM counted WHERE month != $month", c => c.ExecuteNonQuery(), ("$month", month));
                // This comes first: if they've just deleted their account it fails, and they aren't counted.
                bool first = _database.Run("INSERT INTO counted (account, month) VALUES ($account, $month) ON CONFLICT DO NOTHING", c => c.ExecuteNonQuery(), ("$account", account), ("$month", month)) > 0;
                foreach (string span in first ? new[] { day, month } : [day])
                    _database.Run("INSERT INTO countries (span, country, people) VALUES ($span, $country, 1) ON CONFLICT DO UPDATE SET people = people + 1", c => c.ExecuteNonQuery(), ("$span", span), ("$country", country));
            }
        }
        catch (SqliteException e)
        {
            Terminal.Say("WARN", $"countries   couldn't count somebody: {e.Message}", Shade.Warn); // they got their answer all the same
        }
    }

    public sealed record Total(string Country, int People);
    public sealed record Span(string When, List<Total> Totals);

    /// <summary>The newest months and days anybody played, newest first, with the most people first in each.</summary>
    public object Summary(int months, int days) => new { months = Newest(7, months), days = Newest(10, days) };

    List<Span> Newest(int letters, int most) => _database.Run("""
        SELECT span, country, people FROM countries WHERE span IN (SELECT DISTINCT span FROM countries WHERE LENGTH(span) = $letters ORDER BY span DESC LIMIT $most)
        ORDER BY span DESC, people DESC, country
        """, c =>
    {
        var all = new List<Span>();
        using var row = c.ExecuteReader();
        while (row.Read())
        {
            if (all.Count == 0 || all[^1].When != row.GetString(0)) all.Add(new(row.GetString(0), []));
            all[^1].Totals.Add(new(row.GetString(1), row.GetInt32(2)));
        }
        return all;
    }, ("$letters", letters), ("$most", most));
}
