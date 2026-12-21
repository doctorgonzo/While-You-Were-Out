using System.Collections.Concurrent;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// What each burglar has photographed of which houses. The pictures stay on their own computer. This only
/// remembers what was in them, and it's used up by the next job there.
/// </summary>
public sealed class Casings
{
    const float HighestOnFoot = 2.8f; // in the middle of a jump
    static readonly TimeSpan BetweenPhotos = TimeSpan.FromSeconds(0.5);

    /// <summary>Where the camera was, measured from the lot's own corner.</summary>
    public sealed record Photo(float X, float Y, float Z, float Yaw, float Pitch)
    {
        public bool IsSensible => Math.Abs(X) < 60 && Math.Abs(Y) < 30 && Math.Abs(Z) < 60 && float.IsFinite(Yaw) && Math.Abs(Pitch) <= 90;
    }

    readonly Database _database;
    readonly Accounts _accounts;
    readonly Houses _houses;
    readonly Walkers _walkers;
    readonly Hideouts _hideouts;
    readonly ConcurrentDictionary<long, DateTime> _last = new();

    public Casings(Database database, Accounts accounts, Houses houses, Walkers walkers, Hideouts hideouts)
    {
        _hideouts = hideouts;
        (_database, _accounts, _houses, _walkers) = (database, accounts, houses, walkers);
        database.Run("CREATE TABLE IF NOT EXISTS cased (account INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, lot INTEGER NOT NULL, thing TEXT NOT NULL, PRIMARY KEY (account, lot, thing))",
            c => c.ExecuteNonQuery());
    }

    public void Map(WebApplication app)
    {
        app.MapGet("/cased", List);
        app.MapPost("/street/{lot:int}/photo", Take);
    }

    IResult List(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        var lots = _database.Run("SELECT lot, thing FROM cased WHERE account = $account", command =>
        {
            using var row = command.ExecuteReader();
            var found = new List<(int lot, string thing)>();
            while (row.Read()) found.Add((row.GetInt32(0), row.GetString(1)));
            return found;
        }, ("$account", who.Id)).GroupBy(f => f.lot).Select(g => new { lot = g.Key, things = g.Select(f => f.thing) });
        return Results.Ok(new { lots });
    }

    /// <summary>Works out what's really in the picture, and answers with everything they've got on this house.</summary>
    IResult Take(HttpRequest request, int lot, Photo given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (lot is < 0 or > 10_000 || !given.IsSensible) return Results.BadRequest("There's nothing in that one.");
        var now = DateTime.UtcNow;
        if (_last.TryGetValue(who.Id, out var last) && now - last < BetweenPhotos) return Results.BadRequest("Let it wind on first.");
        _last[who.Id] = now;
        if (!_walkers.IsOnFootBy(who.Id, lot) || !_walkers.CouldShoot(who.Id, lot, given.X, given.Z)) return Results.BadRequest("You're not there.");
        if (_walkers.IsWet(who.Id)) return Results.BadRequest("The lens is soaked.");
        if (given.Y > HighestOnFoot && !_walkers.IsFlying(who.Id)) return Results.BadRequest("You'd need a drone for that one.");
        var row = _houses.OnLot(lot);
        if (row != null && (row.Account == who.Id || row.Live == null)) return Results.BadRequest("There's nothing there to case.");
        var house = HouseOn(lot, row);
        var casing = new Casing(house);
        var shown = casing.InFrame(new(given.X, given.Y, given.Z), given.Yaw, given.Pitch);
        foreach (var subject in shown)
            _database.Run("INSERT OR IGNORE INTO cased VALUES ($account, $lot, $thing)", c => c.ExecuteNonQuery(), ("$account", who.Id), ("$lot", lot), ("$thing", subject.Id));
        var things = Filmed(who.Id, lot);
        Terminal.Say("WALK", $"{Terminal.Name(who)} took a photo of lot {lot}: {(shown.Count == 0 ? "nothing useful" : Casing.Describe(shown))}. {casing.Seconds(things)}s so far");
        return Results.Ok(new { things });
    }

    HouseLayout HouseOn(int lot, Houses.Row? row) => (row?.Live ?? _hideouts.On(lot)?.Live) is { } live ? HouseFile.Read(live) : StandIns.For(lot);

    HashSet<string> Filmed(long account, int lot) => _database.Run("SELECT thing FROM cased WHERE account = $account AND lot = $lot", command =>
    {
        using var row = command.ExecuteReader();
        var found = new HashSet<string>();
        while (row.Read()) found.Add(row.GetString(0));
        return found;
    }, ("$account", account), ("$lot", lot));

    /// <summary>The extra time they've earned at this house, as it is now.</summary>
    public int SecondsAt(long account, int lot, Houses.Row? row) => Filmed(account, lot) is { Count: > 0 } things ? new Casing(HouseOn(lot, row)).Seconds(things) : 0;

    /// <summary>After a job, what they knew about the place is old news.</summary>
    /// <summary>A crew's casing: everybody's photos of the house put together, each thing counted once, up to the usual most. (Crews)</summary>
    public int SecondsAt(IEnumerable<long> crew, int lot, Houses.Row? row)
    {
        var things = crew.SelectMany(m => Filmed(m, lot)).ToHashSet();
        return things.Count > 0 ? new Casing(HouseOn(lot, row)).Seconds(things) : 0;
    }

    /// <summary>Whoever in the crew has photos of the house.</summary>
    public List<long> WhoCased(IEnumerable<long> crew, int lot) => crew.Where(m => Filmed(m, lot).Count > 0).ToList();

    public void UseUp(long account, int lot) => _database.Run("DELETE FROM cased WHERE account = $account AND lot = $lot", c => c.ExecuteNonQuery(), ("$account", account), ("$lot", lot));
}
