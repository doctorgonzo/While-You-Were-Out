using System.Collections.Concurrent;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Everyone's houses, and the street they're on. An owner gets their whole house. Everyone else gets
/// only what they could see from outside, until they rob it.
/// </summary>
public sealed class Houses(Database database, Accounts accounts, Money money)
{
    public sealed record Row(long Account, int Lot, string? House, string? Live, string Name, long Robbed, int CleanDay, long TapedUntil)
    {
        public bool IsTaped => TapedUntil > Database.Now;
    }
    readonly ConcurrentDictionary<long, (string live, string outside)> _outsides = new();

    /// <summary>Robbed counts how often something's been stolen, so a game that hasn't heard about it can't put things back.</summary>
    public sealed record Text(string? House, long Robbed);

    // Filled in by Robberies, which knows.
    public Func<long, bool> IsBeingRobbed = _ => false, IsHome = _ => false;

    public void Map(WebApplication app)
    {
        money.IsBeingRobbed = account => IsBeingRobbed(account);
        money.StillInLiveHouse = StillInLive;
        money.LiveHouse = account => Rows("WHERE h.account = $account", ("$account", account)).FirstOrDefault()?.Live;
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
        lock (database.Changing)
        {
            var row = Claim(who);
            if (IsBeingRobbed(who.Id) || given.Robbed != row.Robbed)
            {
                Terminal.Say("HOUSE", $"lot {row.Lot}  {Terminal.Name(who)}'s changes were turned down: {(IsBeingRobbed(who.Id) ? "there's a burglar in the house" : "their game hasn't heard about the last break-in")}", Shade.Warn);
                return Results.Conflict();
            }
            var had = Shop.Count(row.House == null ? null : HouseFile.Read(row.House));
            var wallet = money.Load(who.Id);
            if (!wallet.Purse.TryRebuild(had, Shop.Count(house), out int bill))
            {
                Terminal.Say("HOUSE", $"lot {row.Lot}  {Terminal.Name(who)} can't afford ${bill}. {Money.Sum(wallet)}", Shade.Warn);
                return Results.BadRequest($"That comes to ${bill:n0}, and you have ${wallet.Purse.Cash:n0}.");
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
            money.Save(who.Id, wallet);
            Terminal.Say("HOUSE", $"lot {row.Lot}  {Terminal.Name(who)} saved{(bill > 0 ? $" and paid ${bill}" : "")}: loot {house.Loot.Count} (${house.Loot.Sum(l => l.Value)}), furniture {house.Furniture.Count}, cameras {house.Cameras.Count}, fences {house.Fences.Count}. {(house.Proved ? "Still proved" : "Needs proving")}");
            return Results.Ok(new { house.Proved, money = money.Show(who.Id, wallet) });
        }
    }

    /// <summary>Every lot that's taken. A neighbor's house is the last one they proved, or nothing if they haven't yet.</summary>
    IResult Street(HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        Claim(who);
        var rows = Rows("");
        long? yard = YardOfTheMonth(rows);
        var lots = rows.Select(row => new
        {
            yard = row.Account == yard, taped = row.IsTaped,
            row.Lot, row.Name, mine = row.Account == who.Id, home = IsHome(row.Account), house = row.Account == who.Id || row.Live == null ? null : OutsideOf(row.Account, row.Live),
        });
        return Results.Ok(new { time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), lots });
    }

    /// <summary>Whoever has gone longest without a robbery gets the sign, if they have anything worth taking.</summary>
    static long? YardOfTheMonth(List<Row> rows) => rows
        .Where(r => r.Live != null && r.CleanDay > 0 && Database.Today - r.CleanDay >= NiceThings.YardDays).OrderBy(r => r.CleanDay)
        .FirstOrDefault(r => NiceThings.Value(HouseFile.Read(r.Live!)) >= NiceThings.YardValue)?.Account;

    public Row Find(Account who) => Claim(who);
    public Row? OnLot(int lot) => Rows("WHERE h.lot = $lot", ("$lot", lot)).FirstOrDefault();

    /// <summary>The owner has made it through this version, so it's the one that gets robbed from now on.</summary>
    public void GoLive(long account, string house)
    {
        var proved = HouseFile.Read(house);
        string unproved = HouseFile.Write(proved);
        proved.Proved = true;
        lock (database.Changing)
        {
            var wallet = money.Load(account);
            if (wallet.CleanDay == 0) wallet.CleanDay = Database.Today;
            money.Save(account, wallet);
            database.Run("UPDATE houses SET live = $live, house = CASE WHEN house = $was THEN $live ELSE house END WHERE account = $account", c => c.ExecuteNonQuery(),
                ("$live", HouseFile.Write(proved)), ("$was", unproved), ("$account", account));
        }
    }

    /// <summary>Takes what was stolen out of the house, and out of whatever its owner has been building since.</summary>
    public void Lose(long account, IReadOnlyList<LootDef> stolen)
    {
        if (stolen.Count == 0) return;
        string? Without(string? text)
        {
            if (text == null) return null;
            var house = HouseFile.Read(text);
            // Things in a stolen safe go with it, so the safe has to be last.
            foreach (var item in stolen.OrderBy(l => l.IsSafe)) house.Lose(item);
            return HouseFile.Write(house);
        }
        lock (database.Changing)
        {
            var row = Rows("WHERE h.account = $account", ("$account", account)).First();
            string? house = Without(row.House);
            var wallet = money.Load(account);
            wallet.TakeHit((row.Live == null ? 0 : HouseFile.Read(row.Live).Loot.Where(l => !l.InVault).Sum(l => l.Value)) + wallet.Purse.Vault, stolen.Sum(l => l.Value));
            wallet.Purse.Vault -= Math.Min(wallet.Purse.Vault, stolen.Where(l => l.InVault).Sum(l => l.Value));
            // If they've been rebuilding, what was stolen may be in storage by now. It's gone either way. And a
            // safe in the new version may have had other things in it, which weren't stolen.
            var before = Shop.Count(row.House == null ? null : HouseFile.Read(row.House));
            var after = Shop.Count(house == null ? null : HouseFile.Read(house));
            foreach (string kind in stolen.Where(l => !l.InVault).Select(l => l.Id).Union(before.Keys))
                wallet.Purse.Store(kind, before.GetValueOrDefault(kind) - after.GetValueOrDefault(kind) - stolen.Count(l => l.Id == kind));
            wallet.CleanDay = Database.Today;
            money.Save(account, wallet);
            database.Run("UPDATE houses SET house = $house, live = $live, robbed = robbed + 1 WHERE account = $account", c => c.ExecuteNonQuery(),
                ("$house", (object?)house ?? DBNull.Value), ("$live", (object?)Without(row.Live) ?? DBNull.Value), ("$account", account));
        }
    }

    /// <summary>How many of something are in the house burglars see, but not in the one being built.</summary>
    int StillInLive(long account, string id)
    {
        int In(string? text) => text == null ? 0 : Shop.Count(HouseFile.Read(text)).GetValueOrDefault(id);
        return Rows("WHERE h.account = $account", ("$account", account)).FirstOrDefault() is { } row ? Math.Max(0, In(row.Live) - In(row.House)) : 0;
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
        lock (database.Changing)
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
        $"SELECT h.account, h.lot, h.house, h.live, a.name, h.robbed, COALESCE(m.clean_day, 0), COALESCE(m.taped_until, 0) FROM houses h JOIN accounts a ON a.id = h.account LEFT JOIN money m ON m.account = h.account {where} ORDER BY h.lot", command =>
        {
            using var row = command.ExecuteReader();
            var rows = new List<Row>();
            while (row.Read())
                rows.Add(new Row(row.GetInt64(0), row.GetInt32(1), row.IsDBNull(2) ? null : row.GetString(2), row.IsDBNull(3) ? null : row.GetString(3), row.GetString(4), row.GetInt64(5), row.GetInt32(6), row.GetInt64(7)));
            return rows;
        }, values);
}
