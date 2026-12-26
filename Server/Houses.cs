using System.Collections.Concurrent;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Everyone's houses, and the street they're on. An owner gets their whole house. Everyone else gets
/// only what they could see from outside, until they rob it.
/// </summary>
public sealed class Houses(Database database, Accounts accounts, Money money, Operators operators, Cards cards, Town town, Hideouts hideouts)
{
    public sealed record Row(long Account, int Lot, string? House, string? Live, string Name, long Robbed, int CleanDay, long TapedUntil, bool Disarmed, int Number, Business? Shop)
    {
        /// <summary>Which table it's in.</summary>
        public string Table => Shop == null ? "houses" : "shops";

        public Which Which => Shop == null ? Which.House : Shop.Opened ? Which.Opened : Which.Bought;

        public bool IsTaped => TapedUntil > Database.Now;

        /// <summary>Goes up each time the owner saves it. Writer is which copy of the game that was.</summary>
        public long Version { get; init; }
        public string Writer { get; init; } = "";
    }

    /// <summary>The places somebody can have. One of each at the most.</summary>
    public enum Which { House, Bought, Opened }

    public static Which Asked(bool shop, bool opened) => !shop ? Which.House : opened ? Which.Opened : Which.Bought;

    readonly ConcurrentDictionary<int, (string live, string outside)> _outsides = new();

    /// <summary>
    /// Robbed counts how often something's been stolen, so a game that hasn't heard about it can't put things back. Version is the one a save
    /// was made from, so a game that hasn't seen the newest can't put an old one back. It's missing when the game doesn't know.
    /// </summary>
    public sealed record Text(string? House, long Robbed, bool Disarmed = false, long? Version = null, string? Writer = null, bool Live = false);

    const int LongestWriter = 64;

    /// <summary>
    /// It was made from a version that isn't the newest, and somebody else saved the newest. When it was the same game, it only never heard
    /// that its last save got here.
    /// </summary>
    static bool IsStale(Text given, Row row) => given.Version is >= 0 and var version && version != row.Version && (string.IsNullOrEmpty(given.Writer) || given.Writer != row.Writer);

    /// <summary>How many times each lot has started looking different since the server came up, so games know to ask again.</summary>
    public readonly ConcurrentDictionary<int, int> Changed = new();

    // Filled in by Robberies, which knows.
    public Func<int, bool> IsBeingRobbed = _ => false; // by lot
    public Func<long, int, bool> CanGoBack = (_, _) => false; // to their crew's job there, though they died on it
    public Func<long, int, bool> IsIn = (_, _) => false; // the owner, on this lot
    public Func<long, int, bool> WasJustIn = (_, _) => false; // the owner, on this lot or on their way out of it

    public void Map(WebApplication app)
    {
        money.StillInLiveHouse = StillInLive;
        money.LiveHouse = account => Of(account)?.Live;
        app.MapGet("/house", (HttpRequest r, bool shop = false, bool opened = false) => accounts.WhoIs(r) is { } who ? Find(who, Asked(shop, opened)) is { } row ? Results.Ok(new Text(row.House, row.Robbed, row.Disarmed, row.Version, Live: row.Live != null)) : Results.NotFound() : Results.Unauthorized());
        app.MapPut("/house", Save);
        app.MapGet("/street", Street);
        app.MapGet("/street/{lot:int}/look", Look);
    }

    IResult Save(HttpRequest request, Text given, bool shop = false, bool opened = false)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        var which = Asked(shop, opened);
        if (Find(who, which) is not { } place) return Results.BadRequest("You don't own a shop.");
        if (given.Writer?.Length > LongestWriter) return Results.BadRequest("The server can't read this house. If your game is up to date, that's a bug worth reporting.");
        HouseLayout house;
        try
        {
            house = HouseFile.Read(given.House ?? "");
        }
        catch (Exception e) when (e is FormatException or OverflowException or ArgumentException)
        {
            // Which line it was helps whoever runs the server, and nobody who's playing.
            Terminal.Say("HOUSE", $"{Terminal.Name(who)}'s house couldn't be read: {Terminal.Short(e.Message, 140)}", Shade.Warn);
            return Results.BadRequest("The server can't read this house. If your game is up to date, that's a bug worth reporting.");
        }
        if (HouseRules.Refusal(house, place.Shop) is { } why)
        {
            Terminal.Say("HOUSE", $"{Terminal.Name(who)}'s house was turned down: {why}", Shade.Warn);
            return Results.BadRequest(why);
        }

        // The game tidies as it goes, so this only changes a house that came from somewhere else.
        HouseRules.Tidy(house);
        lock (database.Changing)
        {
            var row = Find(who, which)!;
            if (IsBeingRobbed(row.Lot) || given.Robbed != row.Robbed)
            {
                Terminal.Say("HOUSE", $"lot {row.Lot}  {Terminal.Name(who)}'s changes were turned down: {(IsBeingRobbed(row.Lot) ? "there's a burglar in the house" : "their game hasn't heard about the last break-in")}", Shade.Warn);
                return Results.Conflict();
            }
            if (IsStale(given, row))
            {
                Terminal.Say("HOUSE", $"lot {row.Lot}  {Terminal.Name(who)}'s changes were turned down: they were made to version {given.Version}, and it's on {row.Version}, saved from somewhere else", Shade.Warn);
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
            if (row.Live == null || HouseFile.WithoutLook(text) != HouseFile.WithoutLook(row.Live) && !Rearranged.StillProved(HouseFile.Read(row.Live), house, which == Which.House ? money.CarriedIn(who.Id) : null) || place.Shop is { Opened: true } own && own.Trouble(house) != null)
            {
                house.Proved = false;
                text = HouseFile.Write(house);
            }
            // A new coat of paint shows from the street right away.
            database.Run($"UPDATE {row.Table} SET house = $house, live = CASE WHEN $proved THEN $house ELSE live END, version = version + 1, writer = $writer WHERE lot = $lot", c => c.ExecuteNonQuery(),
                ("$house", text), ("$proved", house.Proved), ("$writer", given.Writer ?? ""), ("$lot", row.Lot));
            if (bill < 0) wallet.Fresh = Math.Min(town.StartingCash, wallet.Fresh - bill); // or buying something and taking it back would make new money old
            money.Save(who.Id, wallet);
            if (house.Proved && which == Which.House) money.ForgetCarried(who.Id);
            if (house.Proved && text != row.Live) LooksDifferent(row.Lot);
            Terminal.Say("HOUSE", $"lot {row.Lot}  {Terminal.Name(who)} saved{(bill > 0 ? $" and paid ${bill}" : bill < 0 ? $" and got ${-bill} back" : "")}: loot {house.Loot.Count} (${house.Loot.Sum(l => l.Value)}), furniture {house.Furniture.Count}, cameras {house.Cameras.Count}, fences {house.Fences.Count}. {(house.Proved ? "Still proved" : "Needs proving")}");
            return Results.Ok(new { house.Proved, live = house.Proved || row.Live != null, version = row.Version + 1, money = money.Show(who.Id, wallet) });
        }
    }

    /// <summary>Somebody's storage unit, if they've got one yet, and how many floors of them each square has. Filled in by Units.</summary>
    public Func<long, (int? unit, int[] floors)> UnitOf = _ => (null, []);

    /// <summary>Every lot that's taken. A neighbor's house is the last one they proved, or nothing if they haven't yet.</summary>
    IResult Street(HttpRequest request, bool full = false)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        full &= SeesAll(who);
        Claim(who);
        var rows = database.Remember("everybody", () => Rows(""));
        long? yard = YardOfTheMonth(rows);
        var thieves = cards.HoldersFor(who.Id);
        var marked = cards.Marked(who.Id); // (0.8)
        var insured = money.Insured();
        var lots = rows.Select(row => new
        {
            // Only on houses: the same flags on a shop would say whose shop it is.
            insured = row.Shop == null && insured.Contains(row.Account),
            yard = row.Shop == null && row.Account == yard, taped = row.IsTaped,
            row.Lot, name = who.Operator ? row.Name : null, row.Number, look = Changed.GetValueOrDefault(row.Lot), mine = row.Account == who.Id && row.Shop == null, shop = row.Account == who.Id && row.Shop != null, opened = row.Account == who.Id && row.Which == Which.Opened, home = IsIn(row.Account, row.Lot), house = row.Account == who.Id && row.Shop == null || row.Live == null ? null : full ? row.Live : OutsideFor(who, row),
            yours = !full && thieves.Contains(row.Account) ? YoursIn(who.Id, row) : [], ours = false,
            // Nice things show from the street: worth keeping, and worth taking. (0.8)
            even = row.Shop == null && marked.TryGetValue(row.Account, out int card) ? card : 0,
            rich = row.Shop == null && row.Live != null ? NiceThings.Tier(NiceThingsIn(row)) : 0,
        }).ToList();
        // Our burglars' houses look like any other house of ours, apart from what's in them.
        lots.AddRange(hideouts.All().Select(p => new
        {
            insured = false, yard = false, taped = false, p.Lot, name = (string?)null, Number = 0, look = Changed.GetValueOrDefault(p.Lot), mine = false, shop = false, opened = false, home = false,
            house = full ? p.Live : (string?)p.Outside, yours = full ? [] : YoursIn(who.Id, p), ours = true,
            even = marked.GetValueOrDefault(Robberies.IdOf(p.Who)), rich = 0, // marked like anybody else's, once they've shown their face
        }));
        var (unit, floors) = UnitOf(who.Id);
        return Results.Ok(new { unit = unit + 1 ?? 0, floors, time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + Town.ShiftMs, shift = Town.ShiftMs, policePercent = (int)MathF.Round(town.Police * 100), lots, closed = money.ClosedTo(who.Id).Where(c => !CanGoBack(who.Id, c.Lot)) });
    }

    /// <summary>An operator, on a server that's set to let them watch. They get every house whole, not just what shows from the street.</summary>
    public bool SeesAll(Account who) => who.Operator && town.Watch;

    /// <summary>One house as it looks from outside right now.</summary>
    IResult Look(HttpRequest request, int lot, bool full = false) => accounts.WhoIs(request) is not { } who ? Results.Unauthorized()
        : OnLot(lot) == null && hideouts.On(lot) is { } place ? Results.Ok(new { insured = false, look = Changed.GetValueOrDefault(lot), house = full && SeesAll(who) ? place.Live : place.Outside, taped = false, yours = full && SeesAll(who) ? [] : YoursIn(who.Id, place) })
        : full && SeesAll(who) ? Results.Ok(new { look = Changed.GetValueOrDefault(lot), house = OnLot(lot)?.Live, taped = OnLot(lot)?.IsTaped == true, yours = Array.Empty<int>() })
        : Results.Ok(new { insured = OnLot(lot) is { Shop: null } whose && money.Insured().Contains(whose.Account), look = Changed.GetValueOrDefault(lot), house = OnLot(lot) is { Live: not null } row ? OutsideFor(who, row) : null, taped = OnLot(lot)?.IsTaped == true, yours = OnLot(lot) is { } at ? YoursIn(who.Id, at) : [] });

    /// <summary>Which of the things anyone can see in this house from outside were stolen from them, as places in its list of loot.</summary>
    int[] YoursIn(long victim, Row row)
    {
        if (row.Live == null || row.Account == victim || row.Shop != null) return [];
        var live = HouseFile.Read(row.Live);
        var yours = WhoseIn(row.Account, live).Where(w => w.Value == victim).Select(w => w.Key).ToList();
        return yours.Count == 0 ? [] : FromOutside(yours, OutsideOf(row.Lot, row.Live));
    }

    static int[] YoursIn(long victim, Hideouts.Place place) => FromOutside([.. place.Things.Where(t => t.thing.Victim == victim).Select(t => t.where)], place.Outside);

    /// <summary>Seen from outside, there's less in the list.</summary>
    static int[] FromOutside(List<LootDef> yours, string outside)
    {
        if (yours.Count == 0) return [];
        var loot = HouseFile.Read(outside).Loot;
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
            var row = Of(holder)!;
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
            var row = Of(account)!;
            string? house = Pulled(row.House), live = Pulled(row.Live);
            database.Run("UPDATE houses SET house = $house, live = $live WHERE account = $account", c => c.ExecuteNonQuery(),
                ("$house", (object?)house ?? DBNull.Value), ("$live", (object?)live ?? DBNull.Value), ("$account", account));
            if (live != row.Live) LooksDifferent(lot);
        }
        return found;
    }

    /// <summary>Leaves a lamp, a TV or a tap on or off, the way blinds get pulled. False if there's nothing there.</summary>
    public bool LeaveOn(long account, int lot, string thing, int state) => Alter(account, lot, house => Appliance.Leave(house, thing, state));

    /// <summary>Puts one of their photos in a frame on their wall. False if there's no frame there.</summary>
    public bool HangPhoto(long account, int lot, string frame, int photo) => Alter(account, lot, house => PhotoFrame.Hang(house, frame, photo));

    /// <summary>Whether the front door's been left standing open.</summary>
    public void LeaveDoor(long account, int lot, bool open) => Alter(account, lot, house =>
    {
        house.FrontOpen = open;
        return true;
    });

    /// <summary>Whatever somebody moved or turned on is still like that when the owner gets home.</summary>
    public bool LeaveMess(long account, int lot, BreakIn job) => Rewrite(account, lot, text => Burglar.LeaveMess(text, job));

    /// <summary>Coal where each thing Krampus took was, and his card on the wall.</summary>
    public bool LeaveCoal(long account, int lot, List<LootDef> stolen) => Rewrite(account, lot, text => Burglar.LeaveCoal(text, stolen));

    /// <summary>Changes something that doesn't need proving, in the house burglars get and in the one being built.</summary>
    bool Alter(long account, int lot, Func<HouseLayout, bool> change) => Rewrite(account, lot, text =>
    {
        var house = HouseFile.Read(text);
        return change(house) ? HouseFile.Write(house) : null;
    });

    /// <summary>The same, for something that gives back the whole house, or null if it's fine as it was.</summary>
    bool Rewrite(long account, int lot, Func<string, string?> change)
    {
        bool found = false;
        string? Changed(string? text)
        {
            if (text == null || change(text) is not { } now) return text;
            found = true;
            return now;
        }
        lock (database.Changing)
        {
            var row = Of(account)!;
            string? house = Changed(row.House), live = Changed(row.Live);
            database.Run("UPDATE houses SET house = $house, live = $live WHERE account = $account", c => c.ExecuteNonQuery(),
                ("$house", (object?)house ?? DBNull.Value), ("$live", (object?)live ?? DBNull.Value), ("$account", account));
            if (live != row.Live) LooksDifferent(lot);
        }
        return found;
    }

    public void LooksDifferent(int lot) => Changed.AddOrUpdate(lot, 1, (_, n) => n + 1);

    /// <summary>Whoever has gone longest without a robbery gets the sign, if they have anything worth taking.</summary>
    long? YardOfTheMonth(List<Row> rows) => rows
        .Where(r => r.Shop == null && r.Live != null && r.CleanDay > 0 && Database.Today - r.CleanDay >= NiceThings.YardDays).OrderBy(r => r.CleanDay)
        .FirstOrDefault(r => NiceThingsIn(r) >= NiceThings.YardValue)?.Account;

    readonly ConcurrentDictionary<int, (string live, int value)> _nice = new();

    /// <summary>What the nice things in somebody's live house come to. Reading a whole house takes a while, so it's only done when it's changed.</summary>
    int NiceThingsIn(Row row)
    {
        if (_nice.TryGetValue(row.Lot, out var known) && known.live == row.Live) return known.value;
        int value = NiceThings.Value(HouseFile.Read(row.Live!));
        _nice[row.Lot] = (row.Live!, value);
        return value;
    }

    public Row Find(Account who) => Claim(who);

    /// <summary>Their house, or a shop they own, which is null if they don't.</summary>
    public Row? Find(Account who, Which which) => which == Which.House ? Claim(who) : Of(who.Id, which);

    /// <summary>Where their house is, or their empty lot. Null for somebody who's never seen the street.</summary>
    public int? LotOf(long account) => database.Remember(("lot of", account), () => database.Run("SELECT lot FROM houses WHERE account = $account", c => c.ExecuteScalar() is long lot ? (int?)lot : null, ("$account", account)));

    Row? Of(long account, Which which = Which.House) => database.Remember(("place of", account, which), () => Rows("WHERE h.account = $account AND h.shop = $shop", ("$account", account), ("$shop", (int)which)).FirstOrDefault());

    public bool HasPhone(long account) => Of(account) is { } row && (row.House ?? "").Split('\n').Any(l => l.StartsWith("item ") && Catalog.IsPhone(l.Split(' ')[1]));

    /// <summary>They've turned the alarm panel to home or away. It stays like that, whether they remembered or not.</summary>
    public void SetPanel(long account, bool home) =>
        database.Run("UPDATE houses SET disarmed = $home WHERE account = $account", c => c.ExecuteNonQuery(), ("$home", home), ("$account", account));

    /// <summary>Every lot that's somebody's.</summary>
    public IReadOnlySet<int> Taken() => database.Remember("taken", () => database.Run("SELECT lot FROM houses UNION SELECT lot FROM shops", command =>
    {
        using var row = command.ExecuteReader();
        var lots = new HashSet<int>();
        while (row.Read()) lots.Add(row.GetInt32(0));
        return lots;
    }));

    /// <summary>Every house of somebody's that can be robbed.</summary>
    public List<(long Account, int Lot)> Built() => [.. Rows("WHERE h.shop = 0 AND h.live IS NOT NULL").Select(r => (r.Account, r.Lot))];

    public Row? OnLot(int lot) => database.Remember(("lot", lot), () => Rows("WHERE h.lot = $lot", ("$lot", lot)).FirstOrDefault());

    /// <summary>The owner has made it through this version, so it's the one that gets robbed from now on.</summary>
    public void GoLive(long account, string house, Which which)
    {
        var proved = HouseFile.Read(house);
        string unproved = HouseFile.Write(proved);
        proved.Proved = true;
        lock (database.Changing)
        {
            var wallet = money.Load(account);
            if (wallet.CleanDay == 0 && which == Which.House) wallet.CleanDay = Database.Today;
            money.Save(account, wallet);
            if (which == Which.House) money.ForgetCarried(account);
            var row = Of(account, which)!;
            database.Run($"UPDATE {row.Table} SET live = $live, house = CASE WHEN house = $was THEN $live ELSE house END WHERE lot = $lot", c => c.ExecuteNonQuery(),
                ("$live", HouseFile.Write(proved)), ("$was", unproved), ("$lot", row.Lot));
            if (which != Which.House && row.Live == null) database.Run("UPDATE shops SET counted = $now WHERE lot = $lot", c => c.ExecuteNonQuery(), ("$now", Database.Now), ("$lot", row.Lot)); // open for business
            LooksDifferent(row.Lot);
        }
    }

    /// <summary>
    /// Splits what a burglar got away with into what's theirs now and what was insured, which is whatever a new player
    /// bought and what's left of their starting cash. Hot is what had been stolen from somebody else already.
    /// </summary>
    public (List<LootDef> taken, List<LootDef> insured) Insure(long account, Which which, IReadOnlyList<LootDef> stolen, ICollection<LootDef> hot)
    {
        lock (database.Changing)
        {
            var wallet = money.Load(account);
            if (!wallet.IsInsured || Of(account, which) is not { } row) return ([.. stolen], []);
            List<LootDef> taken = [], insured = [];
            static Dictionary<string, int> In(string? text) => Shop.Count(text == null ? null : HouseFile.Read(text));
            var (now, live, covered) = (In(row.House), In(row.Live), new Dictionary<string, int>());
            foreach (var item in stolen)
            {
                if (item.InVault)
                {
                    static LootDef Cash(LootDef all, int value) => new() { Id = all.Id, Name = all.Name, Size = all.Size, InVault = true, Value = value };
                    int safe = Math.Min(item.Value, wallet.InsuredInVault);
                    if (safe > 0) insured.Add(Cash(item, safe));
                    if (item.Value > safe) taken.Add(Cash(item, item.Value - safe));
                    continue;
                }
                // Burglars can still see what's been taken out and refunded since the house was proved.
                int left = covered.GetValueOrDefault(item.Id, wallet.Purse.Bought(item.Id) + Math.Max(0, live.GetValueOrDefault(item.Id) - now.GetValueOrDefault(item.Id)));
                bool isCovered = left > 0 && !hot.Contains(item);
                (isCovered ? insured : taken).Add(item);
                covered[item.Id] = isCovered ? left - 1 : left;
            }
            return (taken, insured);
        }
    }

    /// <summary>Takes what was stolen out of the house, and out of whatever its owner has been building since.</summary>
    public void Lose(long account, IReadOnlyList<LootDef> stolen, Which which = Which.House)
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
            var row = Of(account, which)!;
            string? house = Without(row.House);
            var wallet = money.Load(account);
            if (which == Which.House) wallet.TakeHit((row.Live == null ? 0 : HouseFile.Read(row.Live).Loot.Where(l => !l.InVault).Sum(l => l.Value)) + wallet.Purse.Vault, stolen.Sum(l => l.Value));
            int cash = Math.Min(wallet.Purse.Vault, stolen.Where(l => l.InVault).Sum(l => l.Value));
            wallet.Purse.Vault -= cash;
            wallet.CashWas -= cash; // none of it was the insured kind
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
            // Whatever they can't pay back now, they owe: the refund was for something that was still there to steal.
            int lost = wallet.Purse.Pay(owed), owes = owed - lost;
            if (owes > 0) wallet.Purse.Debt += owes;
            if (owed > 0) wallet.Tell($"A burglar got to something before the shop could collect it. Your ${owed:n0} refund went back{(owes > 0 ? $", and you owe ${owes:n0} of it" : "")}.");
            if (which == Which.House)
            {
                // The streak's what made the nice things pay. Say what it cost. (0.8)
                int was = wallet.CleanDays, worth = Without(row.Live) is { } left ? NiceThings.Value(HouseFile.Read(left)) : 0;
                if (was >= 2 && worth > 0)
                    wallet.Tell($"That break-in ended {was} clean days. Your nice things are back to paying ${NiceThings.Pay(worth, 0):n0} a real day, down from ${NiceThings.Pay(worth, was):n0}.");
                wallet.CleanDay = Database.Today;
            }
            money.Save(account, wallet);
            database.Run($"UPDATE {row.Table} SET house = $house, live = $live, robbed = robbed + 1 WHERE lot = $lot", c => c.ExecuteNonQuery(),
                ("$house", (object?)house ?? DBNull.Value), ("$live", (object?)Without(row.Live) ?? DBNull.Value), ("$lot", row.Lot));
            LooksDifferent(row.Lot);
        }
    }

    /// <summary>How many of something are in the house burglars see, but not in the one being built. The same goes for a shop.</summary>
    int StillInLive(long account, string id)
    {
        int In(string? text) => text == null ? 0 : Shop.Count(HouseFile.Read(text)).GetValueOrDefault(id);
        return Rows("WHERE h.account = $account", ("$account", account)).Sum(row => Math.Max(0, In(row.Live) - In(row.House)));
    }

    /// <summary>The same, but you know what your own shop's dog is called. (Issue 93)</summary>
    string OutsideFor(Account who, Row row)
    {
        string outside = OutsideOf(row.Lot, row.Live!);
        if (row.Account != who.Id || row.Shop == null || !outside.Contains("\ndog ")) return outside;
        var (seen, whole) = (HouseFile.Read(outside), HouseFile.Read(row.Live!));
        if (whole.Dog != null) seen.Dog = whole.Dog;
        return HouseFile.Write(seen);
    }

    /// <summary>What's on a lot, as anybody can see it from the street. Null if there's nothing there yet.</summary>
    public HouseLayout? SeenFromStreet(int lot) => OnLot(lot) is { } row ? row.Live == null ? null : HouseFile.Read(OutsideOf(lot, row.Live))
        : HouseFile.Read(hideouts.On(lot)?.Outside ?? HouseFile.Write(StandIns.For(lot)));

    string OutsideOf(int lot, string live)
    {
        if (_outsides.TryGetValue(lot, out var known) && known.live == live) return known.outside;
        string outside = HouseFile.Write(Outside.Of(HouseFile.Read(live)));
        _outsides[lot] = (live, outside);
        return outside;
    }

    /// <summary>The account's lot. On their first visit, they get the first one free.</summary>
    Row Claim(Account who)
    {
        Row? Mine() => Of(who.Id);
        if (Mine() is { } mine) return mine;
        lock (database.Changing)
        {
            int lot = NextLot();
            if (database.Run("INSERT OR IGNORE INTO houses (account, lot) VALUES ($account, $lot)", c => c.ExecuteNonQuery(), ("$account", who.Id), ("$lot", lot)) > 0)
                Terminal.Say("HOUSE", $"lot {lot}  {Terminal.Name(who)} moved in", Shade.Loud);
        }
        return Mine()!;
    }

    /// <summary>The first lot that's nobody's, and isn't kept for the bank's shops.</summary>
    public int NextLot()
    {
        var taken = Taken();
        int lot = 0;
        while (taken.Contains(lot) || Business.On(lot) != null) lot++;
        return lot;
    }

    /// <summary>How many houses there are along each side of the street. It's what every game works out for itself.</summary>
    public int PerSide() => database.Remember("per side", () => Patrols.SideOf(Taken().DefaultIfEmpty(0).Max()));

    List<Row> Rows(string where, params (string, object)[] values) => database.Run(
        $"SELECT h.account, h.lot, h.house, h.live, a.name, h.robbed, CASE WHEN h.shop THEN 0 ELSE COALESCE(m.clean_day, 0) END, CASE WHEN h.shop THEN 0 ELSE COALESCE(m.taped_until, 0) END, h.disarmed, a.provider, a.subject, h.shop, h.kind, h.version, h.writer FROM (SELECT account, lot, house, live, robbed, disarmed, 0 AS shop, '' AS kind, version, writer FROM houses UNION ALL SELECT account, lot, house, live, robbed, 0, CASE WHEN kind = '' THEN 1 ELSE 2 END, kind, version, writer FROM shops) h JOIN accounts a ON a.id = h.account LEFT JOIN money m ON m.account = h.account {where} ORDER BY h.lot", command =>
        {
            using var row = command.ExecuteReader();
            var rows = new List<Row>();
            while (row.Read())
                rows.Add(new Row(row.GetInt64(0), row.GetInt32(1), row.IsDBNull(2) ? null : row.GetString(2), row.IsDBNull(3) ? null : row.GetString(3), row.GetString(4), row.GetInt64(5), row.GetInt32(6), row.GetInt64(7), row.GetBoolean(8), operators.NumberOf(row.GetString(9), row.GetString(10)), (Which)row.GetInt32(11) switch { Which.House => null, Which.Opened => Business.Find(row.GetString(12), true), _ => Business.On(row.GetInt32(1)) }) { Version = row.GetInt64(13), Writer = row.GetString(14) });
            return rows;
        }, values);
}
