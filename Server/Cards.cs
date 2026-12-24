using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// A card for each person who's been seen robbing somebody, and whose things are whose. Owners are only ever told
/// the number on the card and what they called it. Who it really is never leaves the server.
/// </summary>
public sealed class Cards(Database database, Accounts accounts)
{
    public sealed record Naming(string? Name);

    public void Map(WebApplication app)
    {
        app.MapGet("/grudges", List);
        app.MapPut("/grudges/{number:int}", Name);
    }

    /// <summary>The card this burglar is on at this house, or a new one. Numbers only mean something to this owner.</summary>
    public int For(long owner, long robber)
    {
        lock (database.Changing)
        {
            database.Run("""
                INSERT OR IGNORE INTO cards (owner, number, robber) SELECT $owner, COALESCE(MAX(number), 0) + 1, $robber FROM cards WHERE owner = $owner
                """, c => c.ExecuteNonQuery(), ("$owner", owner), ("$robber", robber));
            return database.Run("SELECT number FROM cards WHERE owner = $owner AND robber = $robber", c => (int)(long)c.ExecuteScalar()!, ("$owner", owner), ("$robber", robber));
        }
    }

    /// <summary>
    /// Whose houses are marked for this owner: everyone who robbed them with their face showing, on a tape they've watched or in
    /// person, or painted it in front of a camera, since they last got even. Their card number, by who they are, which never leaves the server. (0.8)
    /// </summary>
    public Dictionary<long, int> Marked(long owner) => database.Run("""
        SELECT c.robber, c.number FROM cards c WHERE c.owner = $owner AND EXISTS (
            SELECT 1 FROM robberies r WHERE r.owner = c.owner AND r.robber = c.robber AND r.face AND (r.seen OR r.met) AND r.at > c.evened
            UNION ALL SELECT 1 FROM graffiti g WHERE g.owner = c.owner AND g.account = c.robber AND g.face AND g.at > c.evened)
        """, command =>
    {
        using var row = command.ExecuteReader();
        var found = new Dictionary<long, int>();
        while (row.Read()) found[row.GetInt64(0)] = row.GetInt32(1);
        return found;
    }, ("$owner", owner));

    /// <summary>If this robbery gets them even with that burglar, says so and clears the mark. What they called them, or their number.</summary>
    public string? GotEven(long avenger, long robber)
    {
        lock (database.Changing)
        {
            if (!Marked(avenger).TryGetValue(robber, out int number)) return null;
            database.Run("UPDATE cards SET evened = $now WHERE owner = $owner AND robber = $robber", c => c.ExecuteNonQuery(),
                ("$now", DateTimeOffset.UtcNow.ToUnixTimeSeconds()), ("$owner", avenger), ("$robber", robber));
            string name = database.Run("SELECT name FROM cards WHERE owner = $owner AND number = $number", c => (string)c.ExecuteScalar()!, ("$owner", avenger), ("$number", number));
            return Grudges.NameOf(number, name);
        }
    }

    /// <summary>What's on the board. Nothing goes up there until the owner has watched the tape, unless they were there.</summary>
    IResult List(HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        var visits = database.Run("""
            SELECT r.card, c.name, r.at, r.hour, r.outcome, r.stolen, r.tools, r.entry, r.met, r.log FROM robberies r JOIN cards c ON c.owner = r.owner AND c.number = r.card
            WHERE r.owner = $owner AND (r.seen OR r.met) ORDER BY r.id DESC
            """, command =>
        {
            using var row = command.ExecuteReader();
            var found = new List<(int number, string name, object visit)>();
            while (row.Read())
                found.Add((row.GetInt32(0), row.GetString(1), new
                {
                    at = row.GetInt64(2), hour = row.GetFloat(3), outcome = row.GetString(9).Contains(BreakIn.JustLeft) ? "Left" : row.GetString(4), stolen = row.GetString(5),
                    tools = row.GetString(6), entry = row.GetString(7), met = row.GetBoolean(8),
                }));
            return found;
        }, ("$owner", who.Id));
        var (unknown, unwatched) = database.Run("SELECT COALESCE(SUM(card = 0 AND seen), 0), COALESCE(SUM(NOT seen AND NOT binned AND incident = 0), 0) FROM robberies WHERE owner = $owner", command =>
        {
            using var row = command.ExecuteReader();
            row.Read();
            return (row.GetInt32(0), row.GetInt32(1));
        }, ("$owner", who.Id));
        return Results.Ok(new
        {
            cards = visits.GroupBy(v => v.number).Select(g => new { number = g.Key, g.First().name, visits = g.Select(v => v.visit) }), // newest visit first
            unknown, unwatched,
        });
    }

    IResult Name(HttpRequest request, int number, Naming given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        string name = Grudges.Tidy(given.Name);
        int found = database.Run("UPDATE cards SET name = $name WHERE owner = $owner AND number = $number", c => c.ExecuteNonQuery(), ("$name", name), ("$owner", who.Id), ("$number", number));
        return found == 0 ? Results.BadRequest("There's no such card.") : Results.Ok(new { name });
    }

    // Stolen things

    /// <summary>What somebody has that was stolen, and who from, oldest first.</summary>
    public List<(string item, long victim)> HeldBy(long holder) => database.Run("SELECT item, victim FROM marks WHERE holder = $holder ORDER BY id", command =>
    {
        using var row = command.ExecuteReader();
        var found = new List<(string, long)>();
        while (row.Read()) found.Add((row.GetString(0), row.GetInt64(1)));
        return found;
    }, ("$holder", holder));

    /// <summary>Everyone who has something of this account's.</summary>
    public HashSet<long> HoldersFor(long victim) => database.Run("SELECT DISTINCT holder FROM marks WHERE victim = $victim", command =>
    {
        using var row = command.ExecuteReader();
        var found = new HashSet<long>();
        while (row.Read()) found.Add(row.GetInt64(0));
        return found;
    }, ("$victim", victim));

    public void Mark(string item, long victim, long holder) => database.Run("INSERT INTO marks (item, victim, holder) VALUES ($item, $victim, $holder)",
        c => c.ExecuteNonQuery(), ("$item", item), ("$victim", victim), ("$holder", holder));

    public void Unmark(string item, long victim, long holder) => database.Run("DELETE FROM marks WHERE id = (SELECT MAX(id) FROM marks WHERE item = $item AND victim = $victim AND holder = $holder)",
        c => c.ExecuteNonQuery(), ("$item", item), ("$victim", victim), ("$holder", holder));

    /// <summary>They've got rid of some that weren't in their house. The stolen ones go first.</summary>
    public void Gone(string item, long holder, int count) => database.Run(
        "DELETE FROM marks WHERE id IN (SELECT id FROM marks WHERE item = $item AND holder = $holder ORDER BY id DESC LIMIT $count)",
        c => c.ExecuteNonQuery(), ("$item", item), ("$holder", holder), ("$count", count));
}
