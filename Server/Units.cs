using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Whose storage unit is whose. Everybody has one of their own, near where they live, and it's always the same one. The lots grow a floor
/// when there are none left. (docs/plan-seamless.md, step 2)
/// </summary>
public sealed class Units
{
    const float SeenFrom = 60; // meters

    readonly Database _database;
    readonly Accounts _accounts;
    readonly Houses _houses;
    readonly Walkers _walkers;

    public Units(Database database, Accounts accounts, Houses houses, Walkers walkers)
    {
        (_database, _accounts, _houses, _walkers) = (database, accounts, houses, walkers);
        database.Run("""
            CREATE TABLE IF NOT EXISTS units (account INTEGER PRIMARY KEY REFERENCES accounts (id) ON DELETE CASCADE, unit INTEGER NOT NULL UNIQUE);
            CREATE TABLE IF NOT EXISTS storage_floors (square INTEGER PRIMARY KEY, floors INTEGER NOT NULL);
            """, c => c.ExecuteNonQuery());
        // Everybody who lived here before there were any, in the order of the street.
        foreach (long account in Longs("SELECT account FROM houses WHERE account NOT IN (SELECT account FROM units) ORDER BY lot")) Settle(account);
        (walkers.OwnUnit, walkers.Settle, walkers.StockOf, walkers.Floors) = (Of, account => Settle(account), account => Stock(account).number, Floors);
        houses.UnitOf = account => (Settle(account), Floors());
    }

    public void Map(WebApplication app) => app.MapGet("/storage/{key:int}", Shelves);

    List<long> Longs(string sql) => _database.Run(sql, c =>
    {
        using var row = c.ExecuteReader();
        var all = new List<long>();
        while (row.Read()) all.Add(row.GetInt64(0));
        return all;
    });

    /// <summary>Their unit, or null if they haven't got one yet.</summary>
    public int? Of(long account) => _database.Remember(("unit", account), () => _database.Run("SELECT unit FROM units WHERE account = $account", c => c.ExecuteScalar() is long unit ? (int?)unit : null, ("$account", account)));

    /// <summary>How many floors there are in each square.</summary>
    public int[] Floors() => _database.Remember("storage floors", () =>
    {
        var floors = new int[Road.SquaresFor(_houses.PerSide())];
        Array.Fill(floors, 1);
        return _database.Run("SELECT square, floors FROM storage_floors", c =>
        {
            using var row = c.ExecuteReader();
            while (row.Read()) if (row.GetInt32(0) < floors.Length) floors[row.GetInt32(0)] = Math.Clamp(row.GetInt32(1), 1, StorageLot.MostFloors);
            return floors;
        });
    });

    /// <summary>
    /// Their unit, which they're given now if they've moved in and haven't got one. Null if it takes a new floor, and there's somebody at
    /// the lot who'd see it turn up. They get it as soon as there isn't.
    /// </summary>
    public int? Settle(long account)
    {
        if (Of(account) is { } has) return has;
        lock (_database.Changing)
        {
            if (Of(account) is { } had) return had;
            if (_houses.LotOf(account) is not { } lot) return null;
            var floors = Floors();
            var taken = Longs("SELECT unit FROM units").Select(u => (int)u).ToHashSet();
            if (StorageLot.Pick(lot / 2 / Road.PerSquare, StorageLot.DoorOf(lot) - 1, floors.Length, taken, s => floors[s], _walkers.IsAnybodyAtStorage) is not { } pick) return null;
            if (pick.grows is { } square)
            {
                _database.Run("INSERT OR REPLACE INTO storage_floors VALUES ($square, $floors)", c => c.ExecuteNonQuery(), ("$square", square), ("$floors", floors[square] + 1));
                Terminal.Say("HOUSE", $"the storage lot in square {square + 1} has {floors[square] + 1} floors now", Shade.Loud);
            }
            _database.Run("INSERT INTO units VALUES ($account, $unit)", c => c.ExecuteNonQuery(), ("$account", account), ("$unit", pick.unit));
            return pick.unit;
        }
    }

    /// <summary>What's on their shelves for anybody to see, and a number that's different whenever it is.</summary>
    (string best, int number) Stock(long account) => _database.Remember(("shelves", account), () =>
    {
        var purse = new Purse();
        purse.ReadStorage(_database.Run("SELECT storage FROM money WHERE account = $account", c => c.ExecuteScalar() as string ?? "", ("$account", account)));
        string best = StorageLot.BestOf(purse.Storage);
        return (best, best.GetHashCode() & int.MaxValue | 1);
    });

    /// <summary>What can be seen in somebody's unit, by anybody who's near it while the door's up.</summary>
    IResult Shelves(HttpRequest request, int key)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (_walkers.WhoHasKey(key) is not { } them || Of(them) is not { } unit || !_walkers.IsUnitOpen(them) || !_walkers.IsNearUnit(who.Id, unit, SeenFrom)) return Results.BadRequest("The door's down.");
        var (best, number) = Stock(them);
        return Results.Ok(new { best, number });
    }
}
