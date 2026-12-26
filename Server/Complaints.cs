namespace WhileYouWereOut.Server;

/// <summary>
/// Players telling whoever runs the server about somebody. Nobody goes by name on the street, so they say who by where that person is, whose
/// house it is, which tape they're on, or which card's theirs, and the server knows who that was. Only the admin window ever shows any of
/// it, and whoever it's about never hears. Crash reports are something else, in Reports. (0.9)
/// </summary>
public sealed class Complaints
{
    const int MostADay = 10, Newest = 200;
    const long KeptFor = 90 * 86_400; // seconds, for one that's been dealt with

    /// <summary>What there is to complain about.</summary>
    static readonly Dictionary<string, string> Reasons = new()
    {
        ["cheating"] = "Cheating", ["harassing"] = "Harassing", ["name"] = "Rude name", ["house"] = "Rude house", ["kids"] = "Not OK for kids", ["illegal"] = "Illegal",
    };

    /// <summary>These can't wait, so they're on top in the admin window.</summary>
    static readonly string[] Urgent = ["illegal", "kids"];
    static readonly string IsUrgent = $"why IN ('{string.Join("', '", Urgent)}')";

    readonly Database _database;
    readonly Accounts _accounts;
    readonly Houses _houses;
    readonly Hideouts _hideouts;
    readonly Walkers _walkers;
    readonly Crews _crews;

    public Complaints(Database database, Accounts accounts, Houses houses, Hideouts hideouts, Walkers walkers, Crews crews)
    {
        (_database, _accounts, _houses, _hideouts, _walkers, _crews) = (database, accounts, houses, hideouts, walkers, crews);
        // About is null for one of our own burglars, which whoever sent it isn't told.
        database.Run("""
            CREATE TABLE IF NOT EXISTS complaints (
                id INTEGER PRIMARY KEY AUTOINCREMENT, at INTEGER NOT NULL, sender INTEGER REFERENCES accounts (id) ON DELETE SET NULL,
                about INTEGER REFERENCES accounts (id) ON DELETE CASCADE, why TEXT NOT NULL, place TEXT NOT NULL, called TEXT NOT NULL, done INTEGER NOT NULL DEFAULT 0);
            """, c => c.ExecuteNonQuery());
    }

    public void Map(WebApplication app) => app.MapPost("/complain", Complain);

    /// <summary>One of these says who: their number on the street, their lot, a tape of the sender's, or a card on the crew board.</summary>
    public sealed record ComplaintIn(string? Why, int Key = 0, int Lot = -1, long Tape = 0, int Card = 0);

    IResult Complain(HttpRequest request, ComplaintIn given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (given.Why == null || !Reasons.ContainsKey(given.Why)) return Results.BadRequest("What did they do?");
        if (Whose(who.Id, given) is not { } found) return Results.BadRequest("There's nobody there to report.");
        long? about = found.about;
        if (about == who.Id) return Results.BadRequest("That's you.");
        lock (_database.Changing)
        {
            long now = Database.Now;
            // The same thing twice is one report, until somebody's looked at it.
            if (_database.Run("SELECT COUNT(*) FROM complaints WHERE sender = $sender AND about IS $about AND why = $why AND NOT done AND ($about IS NOT NULL OR place = $place)", c => (long)c.ExecuteScalar()!,
                ("$sender", who.Id), ("$about", (object?)about ?? DBNull.Value), ("$why", given.Why), ("$place", found.place)) > 0) return Results.NoContent();
            // The urgent ones have a day's worth of their own, so rude houses can't use them up.
            if (_database.Run($"SELECT COUNT(*) FROM complaints WHERE sender = $sender AND at > $since AND ({IsUrgent}) = $urgent", c => (long)c.ExecuteScalar()!,
                ("$sender", who.Id), ("$since", now - 86_400), ("$urgent", Urgent.Contains(given.Why))) >= MostADay)
                return Results.BadRequest("That's enough reports for one day.");
            _database.Run("INSERT INTO complaints (at, sender, about, why, place, called) VALUES ($at, $sender, $about, $why, $place, $called)", c => c.ExecuteNonQuery(),
                ("$at", now), ("$sender", who.Id), ("$about", (object?)about ?? DBNull.Value), ("$why", given.Why), ("$place", found.place), ("$called", about is { } them ? _accounts.NameOf(them) ?? "" : ""));
        }
        Terminal.Say("AUTH", about is { } one ? $"{Terminal.Name(who)} reported account #{one}: {Reasons[given.Why].ToLowerInvariant()}. {(Urgent.Contains(given.Why) ? "Look at it today. " : "")}It's in the admin window" : $"{Terminal.Name(who)} reported one of our own burglars", Shade.Loud);
        return Results.NoContent();
    }

    /// <summary>Who that is, and where. Null if there's nobody, and about is null for one of ours.</summary>
    (long? about, string place)? Whose(long sender, ComplaintIn given)
    {
        if (given.Key != 0) return _walkers.WhoHasKey(given.Key) is { } walking ? (walking, "On the street") : null;
        if (given.Card != 0) return _crews.WhoseCard(given.Card) is { } posted ? (posted, _crews.Of(posted) is { } crew ? $"On the crew board, leading \"{crew.Name}\"" : "On the crew board") : null;
        if (given.Tape != 0)
            return _database.Run("SELECT robber, at FROM robberies WHERE id = $id AND owner = $owner", c =>
            {
                using var row = c.ExecuteReader();
                if (!row.Read()) return ((long?, string)?)null;
                long robber = row.GetInt64(0);
                if (robber > 0 && _accounts.NameOf(robber) == null) return null; // they've gone
                return (robber > 0 ? robber : null, $"On tape {given.Tape}");
            }, ("$id", given.Tape), ("$owner", sender));
        if (given.Lot < 0) return null;
        if (_houses.OnLot(given.Lot) is { } row) return (row.Account, $"{(row.Shop == null ? "The house" : "The shop")} on lot {given.Lot}");
        return _hideouts.On(given.Lot) != null ? (null, $"The house on lot {given.Lot}") : null;
    }

    /// <summary>Forgets the ones that were dealt with, once they're old enough. (Wiping)</summary>
    public void Tidy()
    {
        lock (_database.Changing) _database.Run("DELETE FROM complaints WHERE done AND at < $old", c => c.ExecuteNonQuery(), ("$old", Database.Now - KeptFor));
    }

    // For the admin window

    /// <summary>What nobody's dealt with yet: the urgent ones, then the rest, newest first.</summary>
    public object Waiting() => _database.Run($"""
        SELECT c.id, c.at, c.why, c.place, c.called, c.about, a.name, a.banned, c.sender, s.name, (SELECT COUNT(DISTINCT sender) FROM complaints o WHERE o.about = c.about)
        FROM complaints c LEFT JOIN accounts a ON a.id = c.about LEFT JOIN accounts s ON s.id = c.sender WHERE NOT c.done ORDER BY c.{IsUrgent} DESC, c.id DESC LIMIT $newest
        """, c =>
    {
        using var row = c.ExecuteReader();
        var all = new List<object>();
        while (row.Read())
            all.Add(new
            {
                id = row.GetInt64(0), at = row.GetInt64(1), why = Reasons.GetValueOrDefault(row.GetString(2), row.GetString(2)), urgent = Urgent.Contains(row.GetString(2)), place = row.GetString(3), called = row.GetString(4),
                about = row.IsDBNull(5) ? (long?)null : row.GetInt64(5), name = row.IsDBNull(6) ? null : row.GetString(6), banned = !row.IsDBNull(7) && row.GetBoolean(7),
                sender = row.IsDBNull(8) ? (long?)null : row.GetInt64(8), by = row.IsDBNull(9) ? null : row.GetString(9), people = row.GetInt64(10),
            });
        return all;
    }, ("$newest", Newest));

    /// <summary>Somebody's looked at it. False if there's no such report.</summary>
    public bool Finish(long id) => _database.Run("UPDATE complaints SET done = 1 WHERE id = $id", c => c.ExecuteNonQuery() > 0, ("$id", id));
}
