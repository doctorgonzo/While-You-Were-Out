using System.Collections.Concurrent;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Everyone's houses, and the street they're on. An owner gets their whole house. Everyone else gets
/// only what they could see from outside, until they rob it.
/// </summary>
public sealed class Houses(Database database, Accounts accounts, Money money, Operators operators, Cards cards, Town town)
{
    public sealed record Row(long Account, int Lot, string? House, string? Live, string Name, long Robbed, int CleanDay, long TapedUntil, bool Disarmed, int Number)
    {
        public bool IsTaped => TapedUntil > Database.Now;
    }
    readonly ConcurrentDictionary<long, (string live, string outside)> _outsides = new();

    /// <summary>Robbed counts how often something's been stolen, so a game that hasn't heard about it can't put things back.</summary>
    public sealed record Text(string? House, long Robbed, bool Disarmed = false);

    /// <summary>How many times each lot has started looking different since the server came up, so games know to ask again.</summary>
    public readonly ConcurrentDictionary<int, int> Changed = new();

    // Filled in by Robberies, which knows.
    public Func<long, bool> IsBeingRobbed = _ => false, IsHome = _ => false;

    public void Map(WebApplication app)
    {
        money.IsBeingRobbed = account => IsBeingRobbed(account);
        money.StillInLiveHouse = StillInLive;
        money.LiveHouse = account => Rows("WHERE h.account = $account", ("$account", account)).FirstOrDefault()?.Live;
        app.MapGet("/house", (HttpRequest r) => accounts.WhoIs(r) is { } who ? Claim(who) is var row ? Results.Ok(new Text(row.House, row.Robbed, row.Disarmed)) : Results.NotFound() : Results.Unauthorized());
        app.MapPut("/house", Save);
        app.MapGet("/street", Street);
        app.MapGet("/street/{lot:int}/look", Look);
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
            return Results.BadRequest($"The server can't read this house. {e.Message}. If your game is up to date, that's a bug worth reporting.");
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
            // Moving their own things about by hand is fine too, as long as they're no harder to get to.
            if (row.Live == null || HouseFile.WithoutLook(text) != HouseFile.WithoutLook(row.Live) && !Rearranged.StillProved(HouseFile.Read(row.Live), house))
            {
                house.Proved = false;
                text = HouseFile.Write(house);
            }
            // A new coat of paint shows from the street right away.
            database.Run("UPDATE houses SET house = $house, live = CASE WHEN $proved THEN $house ELSE live END WHERE account = $account", c => c.ExecuteNonQuery(),
                ("$house", text), ("$proved", house.Proved), ("$account", who.Id));
            money.Save(who.Id, wallet);
            if (house.Proved && text != row.Live) LooksDifferent(row.Lot);
            Terminal.Say("HOUSE", $"lot {row.Lot}  {Terminal.Name(who)} saved{(bill > 0 ? $" and paid ${bill}" : bill < 0 ? $" and got ${-bill} back" : "")}: loot {house.Loot.Count} (${house.Loot.Sum(l => l.Value)}), furniture {house.Furniture.Count}, cameras {house.Cameras.Count}, fences {house.Fences.Count}. {(house.Proved ? "Still proved" : "Needs proving")}");
            return Results.Ok(new { house.Proved, money = money.Show(who.Id, wallet) });
        }
    }

    /// <summary>Every lot that's taken. A neighbor's house is the last one they proved, or nothing if they haven't yet.</summary>
    IResult Street(HttpRequest request, bool full = false)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        full &= SeesAll(who);
        Claim(who);
        var rows = Rows("");
        long? yard = YardOfTheMonth(rows);
        var thieves = cards.HoldersFor(who.Id);
        var lots = rows.Select(row => new
        {
            yard = row.Account == yard, taped = row.IsTaped,
            row.Lot, name = who.Operator ? row.Name : null, row.Number, look = Changed.GetValueOrDefault(row.Lot), mine = row.Account == who.Id, home = IsHome(row.Account), house = row.Account == who.Id || row.Live == null ? null : full ? row.Live : OutsideOf(row.Account, row.Live),
            yours = !full && thieves.Contains(row.Account) ? YoursIn(who.Id, row) : [],
        });
        return Results.Ok(new { time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), policePercent = (int)MathF.Round(town.Police * 100), lots, closed = money.ClosedTo(who.Id) });
    }

    /// <summary>An operator, on a server that's set to let them watch. They get every house whole, not just what shows from the street.</summary>
    public bool SeesAll(Account who) => who.Operator && town.Watch;

    /// <summary>One house as it looks from outside right now.</summary>
    IResult Look(HttpRequest request, int lot, bool full = false) => accounts.WhoIs(request) is not { } who ? Results.Unauthorized()
        : full && SeesAll(who) ? Results.Ok(new { look = Changed.GetValueOrDefault(lot), house = OnLot(lot)?.Live, taped = OnLot(lot)?.IsTaped == true, yours = Array.Empty<int>() })
        : Results.Ok(new { look = Changed.GetValueOrDefault(lot), house = OnLot(lot) is { Live: { } live } row ? OutsideOf(row.Account, live) : null, taped = OnLot(lot)?.IsTaped == true, yours = OnLot(lot) is { } at ? YoursIn(who.Id, at) : [] });

    /// <summary>Which of the things anyone can see in this house from outside were stolen from them, as places in its list of loot.</summary>
    int[] YoursIn(long victim, Row row)
    {
        if (row.Live == null || row.Account == victim) return [];
        var live = HouseFile.Read(row.Live);
        var yours = WhoseIn(row.Account, live).Where(w => w.Value == victim).Select(w => w.Key).ToList();
        if (yours.Count == 0) return [];
        // Seen from outside, there's less in the list.
        var loot = HouseFile.Read(OutsideOf(row.Account, row.Live)).Loot;
        return [.. Enumerable.Range(0, loot.Count).Where(i => yours.Any(y => y.Inside == null && y.Id == loot[i].Id && (y.Position - loot[i].Position).Length() < 0.05f))];
    }

    /// <summary>Who the stolen things in somebody's live house really belong to.</summary>
    public Dictionary<LootDef, long> WhoseIn(long holder, HouseLayout live)
    {
        var marks = cards.HeldBy(holder);
        if (marks.Count == 0) return [];
        lock (database.Changing)
        {
            var purse = money.Load(holder).Purse;
            var row = Rows("WHERE h.account = $account", ("$account", holder)).First();
            var here = Shop.Count(live);
            var building = Shop.Count(row.House == null ? null : HouseFile.Read(row.House));
            return StolenGoods.Find(live, marks, id => purse.Stored(id) + purse.Van.GetValueOrDefault(id) + building.GetValueOrDefault(id) - here.GetValueOrDefault(id));
        }
    }

    /// <summary>Opens or shuts what's hanging in a window, in the house burglars get and in the one being built. False if there's nothing there.</summary>
    public bool PullBlinds(long account, int lot, string window, bool shut)
    {
        bool found = false;
        string? Pulled(string? text)
        {
            if (text == null) return null;
            var house = HouseFile.Read(text);
            found |= Front.CoveringOn(house, window) != null;
            return Front.Pull(house, window, shut) ? HouseFile.Write(house) : text;
        }
        lock (database.Changing)
        {
            var row = Rows("WHERE h.account = $account", ("$account", account)).First();
            string? house = Pulled(row.House), live = Pulled(row.Live);
            database.Run("UPDATE houses SET house = $house, live = $live WHERE account = $account", c => c.ExecuteNonQuery(),
                ("$house", (object?)house ?? DBNull.Value), ("$live", (object?)live ?? DBNull.Value), ("$account", account));
            if (live != row.Live) LooksDifferent(lot);
        }
        return found;
    }

    /// <summary>Leaves a lamp, a TV or a tap on or off, the way blinds get pulled. False if there's nothing there.</summary>
    public bool LeaveOn(long account, int lot, string thing, int state) => Alter(account, lot, house => Appliance.Leave(house, thing, state));

    /// <summary>Whether the front door's been left standing open.</summary>
    public void LeaveDoor(long account, int lot, bool open) => Alter(account, lot, house =>
    {
        house.FrontOpen = open;
        return true;
    });

    /// <summary>Changes something that doesn't need proving, in the house burglars get and in the one being built.</summary>
    bool Alter(long account, int lot, Func<HouseLayout, bool> change)
    {
        bool found = false;
        string? Changed(string? text)
        {
            if (text == null) return null;
            var house = HouseFile.Read(text);
            if (!change(house)) return text;
            found = true;
            return HouseFile.Write(house);
        }
        lock (database.Changing)
        {
            var row = Rows("WHERE h.account = $account", ("$account", account)).First();
            string? house = Changed(row.House), live = Changed(row.Live);
            database.Run("UPDATE houses SET house = $house, live = $live WHERE account = $account", c => c.ExecuteNonQuery(),
                ("$house", (object?)house ?? DBNull.Value), ("$live", (object?)live ?? DBNull.Value), ("$account", account));
            if (live != row.Live) LooksDifferent(lot);
        }
        return found;
    }

    public void LooksDifferent(int lot) => Changed.AddOrUpdate(lot, 1, (_, n) => n + 1);

    /// <summary>Whoever has gone longest without a robbery gets the sign, if they have anything worth taking.</summary>
    static long? YardOfTheMonth(List<Row> rows) => rows
        .Where(r => r.Live != null && r.CleanDay > 0 && Database.Today - r.CleanDay >= NiceThings.YardDays).OrderBy(r => r.CleanDay)
        .FirstOrDefault(r => NiceThings.Value(HouseFile.Read(r.Live!)) >= NiceThings.YardValue)?.Account;

    public Row Find(Account who) => Claim(who);

    public bool HasPhone(long account) => Rows("WHERE h.account = $account", ("$account", account)).FirstOrDefault() is { } row && (row.House ?? "").Contains("\nitem " + Catalog.Phone + " ");

    /// <summary>They've turned the alarm panel to home or away. It stays like that, whether they remembered or not.</summary>
    public void SetPanel(long account, bool home) =>
        database.Run("UPDATE houses SET disarmed = $home WHERE account = $account", c => c.ExecuteNonQuery(), ("$home", home), ("$account", account));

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
            LooksDifferent(Rows("WHERE h.account = $account", ("$account", account)).First().Lot);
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
            foreach (var item in stolen.OrderBy(l => l.Room > 0)) house.Lose(item);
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
            int owed = 0;
            foreach (string kind in stolen.Where(l => !l.InVault).Select(l => l.Id).Union(before.Keys))
            {
                int more = before.GetValueOrDefault(kind) - after.GetValueOrDefault(kind) - stolen.Count(l => l.Id == kind);
                // Not in the new version and not in storage, so they'd had their money back for it while it was still there to steal.
                owed += Math.Max(0, -more - wallet.Purse.Stored(kind)) * Shop.PriceOf(kind);
                wallet.Purse.Store(kind, more);
            }
            if (wallet.Purse.Pay(owed) is > 0 and var lost) wallet.Tell($"A burglar got to something before the shop could collect it. Your ${lost:n0} refund went back.");
            wallet.CleanDay = Database.Today;
            money.Save(account, wallet);
            database.Run("UPDATE houses SET house = $house, live = $live, robbed = robbed + 1 WHERE account = $account", c => c.ExecuteNonQuery(),
                ("$house", (object?)house ?? DBNull.Value), ("$live", (object?)Without(row.Live) ?? DBNull.Value), ("$account", account));
            LooksDifferent(row.Lot);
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
            while (taken.Contains(lot) || Business.On(lot) != null) lot++;
            if (database.Run("INSERT OR IGNORE INTO houses (account, lot) VALUES ($account, $lot)", c => c.ExecuteNonQuery(), ("$account", who.Id), ("$lot", lot)) > 0)
                Terminal.Say("HOUSE", $"lot {lot}  {Terminal.Name(who)} moved in", Shade.Loud);
        }
        return Mine()!;
    }

    List<Row> Rows(string where, params (string, object)[] values) => database.Run(
        $"SELECT h.account, h.lot, h.house, h.live, a.name, h.robbed, COALESCE(m.clean_day, 0), COALESCE(m.taped_until, 0), h.disarmed, a.provider, a.subject FROM houses h JOIN accounts a ON a.id = h.account LEFT JOIN money m ON m.account = h.account {where} ORDER BY h.lot", command =>
        {
            using var row = command.ExecuteReader();
            var rows = new List<Row>();
            while (row.Read())
                rows.Add(new Row(row.GetInt64(0), row.GetInt32(1), row.IsDBNull(2) ? null : row.GetString(2), row.IsDBNull(3) ? null : row.GetString(3), row.GetString(4), row.GetInt64(5), row.GetInt32(6), row.GetInt64(7), row.GetBoolean(8), operators.NumberOf(row.GetString(9), row.GetString(10))));
            return rows;
        }, values);
}
