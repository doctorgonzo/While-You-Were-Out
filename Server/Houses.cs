using System.Collections.Concurrent;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Everyone's houses, and the street they're on. An owner gets their whole house. Everyone else gets
/// only what they could see from outside, until they rob it.
/// </summary>
public sealed class Houses(Database database, Accounts accounts)
{
    public sealed record Row(long Account, int Lot, string? House, string? Live, string Name, long Robbed);
    readonly ConcurrentDictionary<long, (string live, string outside)> _outsides = new();
    readonly Lock _changing = new();

    /// <summary>Robbed counts how often something's been stolen, so a game that hasn't heard about it can't put things back.</summary>
    public sealed record Text(string? House, long Robbed);

    // Filled in by Robberies, which knows.
    public Func<long, bool> IsBeingRobbed = _ => false, IsHome = _ => false;

    public void Map(WebApplication app)
    {
        app.MapGet("/house", (HttpRequest r) => accounts.WhoIs(r) is { } who ? Claim(who) is var row ? Results.Ok(new Text(row.House, row.Robbed)) : Results.NotFound() : Results.Unauthorized());
        app.MapPut("/house", Save);
        app.MapGet("/street", Street);
    }

    IResult Save(HttpRequest request, Text given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        HouseLayout house;
        try
        {
            house = HouseFile.Read(given.House ?? "");
        }
        catch (Exception e) when (e is FormatException or OverflowException)
        {
            return Results.BadRequest("The server can't read this house.");
        }
        if (HouseRules.Refusal(house) is { } why)
        {
            Terminal.Say("HOUSE", $"{Terminal.Name(who)}'s house was turned down: {why}", Shade.Warn);
            return Results.BadRequest(why);
        }

        // The game tidies as it goes, so this only changes a house that came from somewhere else.
        HouseRules.Tidy(house);
        lock (_changing)
        {
            var row = Claim(who);
            if (IsBeingRobbed(who.Id) || given.Robbed != row.Robbed)
            {
                Terminal.Say("HOUSE", $"lot {row.Lot}  {Terminal.Name(who)}'s changes were turned down: {(IsBeingRobbed(who.Id) ? "there's a burglar in the house" : "their game hasn't heard about the last break-in")}", Shade.Warn);
                return Results.Conflict();
            }
            // Proved means it's the same as the house that was. Saying so isn't enough.
            house.Proved = true;
            string text = HouseFile.Write(house);
            if (row.Live == null || HouseFile.WithoutLook(text) != HouseFile.WithoutLook(row.Live))
            {
                house.Proved = false;
                text = HouseFile.Write(house);
            }
            // A new coat of paint shows from the street right away.
            database.Run("UPDATE houses SET house = $house, live = CASE WHEN $proved THEN $house ELSE live END WHERE account = $account", c => c.ExecuteNonQuery(),
                ("$house", text), ("$proved", house.Proved), ("$account", who.Id));
            Terminal.Say("HOUSE", $"lot {row.Lot}  {Terminal.Name(who)} saved: loot {house.Loot.Count} (${house.Loot.Sum(l => l.Value)}), furniture {house.Furniture.Count}, cameras {house.Cameras.Count}, fences {house.Fences.Count}. {(house.Proved ? "Still proved" : "Needs proving")}");
            return Results.Ok(new { house.Proved });
        }
    }

    /// <summary>Every lot that's taken. A neighbor's house is the last one they proved, or nothing if they haven't yet.</summary>
    IResult Street(HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        Claim(who);
        var lots = Rows("").Select(row => new
        {
            row.Lot, row.Name, mine = row.Account == who.Id, home = IsHome(row.Account), house = row.Account == who.Id || row.Live == null ? null : OutsideOf(row.Account, row.Live),
        });
        return Results.Ok(new { time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), lots });
    }

    public Row Find(Account who) => Claim(who);
    public Row? OnLot(int lot) => Rows("WHERE h.lot = $lot", ("$lot", lot)).FirstOrDefault();

    /// <summary>The owner has made it through this version, so it's the one that gets robbed from now on.</summary>
    public void GoLive(long account, string house)
    {
        var proved = HouseFile.Read(house);
        string unproved = HouseFile.Write(proved);
        proved.Proved = true;
        lock (_changing)
            database.Run("UPDATE houses SET live = $live, house = CASE WHEN house = $was THEN $live ELSE house END WHERE account = $account", c => c.ExecuteNonQuery(),
                ("$live", HouseFile.Write(proved)), ("$was", unproved), ("$account", account));
    }

    /// <summary>Takes what was stolen out of the house, and out of whatever its owner has been building since.</summary>
    public void Lose(long account, IReadOnlyList<LootDef> stolen)
    {
        if (stolen.All(l => l.InVault)) return; // the vault's cash comes back by itself, until there's money in the game
        string? Without(string? text)
        {
            if (text == null) return null;
            var house = HouseFile.Read(text);
            // Things in a stolen safe go with it, so the safe has to be last.
            foreach (var item in stolen.OrderBy(l => l.IsSafe)) house.Lose(item);
            return HouseFile.Write(house);
        }
        lock (_changing)
        {
            var row = Rows("WHERE h.account = $account", ("$account", account)).First();
            database.Run("UPDATE houses SET house = $house, live = $live, robbed = robbed + 1 WHERE account = $account", c => c.ExecuteNonQuery(),
                ("$house", (object?)Without(row.House) ?? DBNull.Value), ("$live", (object?)Without(row.Live) ?? DBNull.Value), ("$account", account));
        }
    }

    string OutsideOf(long account, string live)
    {
        if (_outsides.TryGetValue(account, out var known) && known.live == live) return known.outside;
        string outside = HouseFile.Write(Outside.Of(HouseFile.Read(live)));
        _outsides[account] = (live, outside);
        return outside;
    }

    /// <summary>The account's lot. On their first visit, they get the first one free.</summary>
    Row Claim(Account who)
    {
        Row? Mine() => Rows("WHERE h.account = $account", ("$account", who.Id)).FirstOrDefault();
        if (Mine() is { } mine) return mine;
        lock (_changing)
        {
            var taken = Rows("").Select(r => r.Lot).ToHashSet();
            int lot = 0;
            while (taken.Contains(lot)) lot++;
            if (database.Run("INSERT OR IGNORE INTO houses (account, lot) VALUES ($account, $lot)", c => c.ExecuteNonQuery(), ("$account", who.Id), ("$lot", lot)) > 0)
                Terminal.Say("HOUSE", $"lot {lot}  {Terminal.Name(who)} moved in", Shade.Loud);
        }
        return Mine()!;
    }

    List<Row> Rows(string where, params (string, object)[] values) => database.Run(
        $"SELECT h.account, h.lot, h.house, h.live, a.name, h.robbed FROM houses h JOIN accounts a ON a.id = h.account {where} ORDER BY h.lot", command =>
        {
            using var row = command.ExecuteReader();
            var rows = new List<Row>();
            while (row.Read())
                rows.Add(new Row(row.GetInt64(0), row.GetInt32(1), row.IsDBNull(2) ? null : row.GetString(2), row.IsDBNull(3) ? null : row.GetString(3), row.GetString(4), row.GetInt64(5)));
            return rows;
        }, values);
}
