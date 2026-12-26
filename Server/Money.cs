using System.Collections.Concurrent;
using System.Security.Cryptography;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Who has how much, what's in their storage, and what they owe. Prices are in Rules/Shop.cs, which the game
/// uses too.
/// </summary>
public sealed partial class Money(Database database, Accounts accounts, Cards cards, Town town)
{
    public sealed class Wallet
    {
        public readonly Purse Purse = new();
        public int DebtDay, PayDay, ShiftDay, Shifts, CleanDay, Bounty, HitWorth, HitLost;
        public long HitAt, TapedUntil;

        /// <summary>
        /// A new player's starting cash and whatever they buy is insured for their first few days: a burglar gets nothing for it, and
        /// it goes back. Otherwise anybody could start a second account and rob it. Fresh is how much of that cash they still have.
        /// </summary>
        public long InsuredUntil;
        public int Fresh, CashWas;
        public bool IsInsured => InsuredUntil > Database.Now;
        public bool WarnedOfInsurance; // they've been told it's their last day of it
        public bool HadFirstHaul; // what they took on the practice job, which only counts once

        /// <summary>How much of what's in the vault a burglar wouldn't get to keep. What's in the bank counts as starting cash first.</summary>
        public int InsuredInVault => !IsInsured ? 0 : Math.Clamp(Fresh - Purse.Bank, 0, Purse.Vault);
        public string News = "";
        public long PoliceDeafUntil; // since they called 911 for nothing
        public int Busts, BustDays; // their record, and how many days they've played since the last one

        /// <summary>How many days it's been since anything was stolen, or since the house first went live.</summary>
        public int CleanDays => CleanDay == 0 ? 0 : Math.Max(0, Database.Today - CleanDay);

        /// <summary>Counts what was just stolen. Losing too much in one go brings the police, who keep everyone else out for a while.</summary>
        public void TakeHit(int worth, int lost)
        {
            if (Database.Now - HitAt > Shop.TapedHours * 3600) (HitAt, HitWorth, HitLost) = (Database.Now, worth, 0);
            HitLost += lost;
            if (HitLost * 100L < HitWorth * (long)Shop.TapedPercent) return;
            TapedUntil = Database.Now + Shop.TapedHours * 3600;
            Tell("You lost so much that the police taped off your house, and nobody could rob it again before you got home.");
        }

        public void Tell(string news) => News = News == "" ? news : News + "    " + news;
    }

    sealed record Shift(DayJobKind Kind, int Seed, DateTime Started);

    public sealed record Move(string? What, string? Id, int Amount, int Lot = -1);
    public sealed record Start(int Kind);
    /// <summary>A house someone can't rob for now, and how many seconds that lasts. 0 is until tomorrow.</summary>
    public sealed record Shut(int Lot, bool Died, int Left);
    public sealed record Finish(string[]? Answers);

    // Filled in by Houses, which knows.
    public Func<long, bool> IsBeingRobbed = _ => false;

    /// <summary>Whether there's somebody at the counter in the shop on a lot to take the money. Not in the middle of a robbery.</summary>
    public Func<int, bool> IsServing = _ => true;

    /// <summary>They've bought something to eat, and put it in their pocket: who, what, and how many.</summary>
    public Action<long, string, int> Pocketed = (_, _, _) => { };
    public Func<long, string, int> StillInLiveHouse = (_, _) => 0;
    public Func<long, string?> LiveHouse = _ => null;

    /// <summary>Filled in by Walls: how many of other people's pieces show on their places. (0.8.10)</summary>
    public Func<long, int> PaintOn = _ => 0;

    /// <summary>What their nice things pay a day, and how much of that the graffiti's costing them.</summary>
    (int nice, int lost) NicePay(long who, int clean)
    {
        int value = NiceThings.Value(Live(who)), nice = NiceThings.Pay(value, clean), lost = nice * Graffiti.CutPercent(value, PaintOn(who)) / 100;
        return (nice - lost, lost);
    }

    // Filled in by Robberies, from what Walkers knows.
    public Func<long, int, Business?> ShopNear = (_, _) => null; // the shop on that lot, if they're at its door
    public Func<long, bool> IsAtStorage = _ => false, IsVanAtStorage = _ => false, IsVanHome = _ => false, HasPhone = _ => false, IsOnJob = _ => false, IsWanted = _ => false;

    // What they've carried in from the van since their house was last proved. Forgotten in a restart, and then they only have to prove it again.
    readonly Dictionary<long, List<string>> _carriedIn = [];

    public string[] CarriedIn(long who)
    {
        lock (_carriedIn) return _carriedIn.TryGetValue(who, out var brought) ? [.. brought] : [];
    }

    public void ForgetCarried(long who)
    {
        lock (_carriedIn) _carriedIn.Remove(who);
    }

    /// <summary>Filled in by Phones: whether they've called the man, and could still be talking to him.</summary>
    public Func<long, bool> IsWithTheMan = _ => false;

    readonly ConcurrentDictionary<long, Shift> _shifts = new();

    public void Map(WebApplication app)
    {
        app.MapGet("/money", Look);
        app.MapPost("/money", Change);
        app.MapPost("/work/start", Begin);
        app.MapPost("/work/finish", End);
    }

    /// <summary>Call with the database's lock held, and keep it until after Save.</summary>
    public Wallet Load(long who)
    {
        int today = Database.Today;
        var found = database.Run("SELECT vault, bank, debt, debt_day, pay_day, shift_day, shifts, storage, news, clean_day, van, bench, belt, bounty, hit_worth, hit_lost, hit_at, taped_until, drone, disguise, bought, insured_until, fresh, change, police_deaf, busts, bust_days, insured_warned, pearl, rack, first_haul FROM money WHERE account = $account", command =>
        {
            using var row = command.ExecuteReader();
            if (!row.Read()) return null;
            var w = new Wallet { DebtDay = row.GetInt32(3), PayDay = row.GetInt32(4), ShiftDay = row.GetInt32(5), Shifts = row.GetInt32(6), News = row.GetString(8), CleanDay = row.GetInt32(9) };
            (w.Purse.Vault, w.Purse.Bank, w.Purse.Debt) = (row.GetInt32(0), row.GetInt32(1), row.GetInt32(2));
            w.Purse.ReadStorage(row.GetString(7));
            w.Purse.ReadVan(row.GetString(10));
            Toolbelt.Read(row.GetString(11), w.Purse.Bench);
            Toolbelt.Read(row.GetString(12), w.Purse.Belt);
            (w.Bounty, w.HitWorth, w.HitLost, w.HitAt, w.TapedUntil) = (row.GetInt32(13), row.GetInt32(14), row.GetInt32(15), row.GetInt64(16), row.GetInt64(17));
            (w.Purse.HasDrone, w.Purse.HasDisguise) = (row.GetBoolean(18), row.GetBoolean(19));
            w.Purse.ReadBought(row.GetString(20));
            (w.InsuredUntil, w.Fresh, w.Purse.Change, w.PoliceDeafUntil) = (row.GetInt64(21), row.GetInt32(22), row.GetInt32(23), row.GetInt64(24));
            (w.Busts, w.BustDays, w.WarnedOfInsurance) = (row.GetInt32(25), row.GetInt32(26), row.GetBoolean(27));
            (w.Purse.HasPearl, w.Purse.HasRack) = (row.GetBoolean(28), row.GetBoolean(29));
            w.HadFirstHaul = row.GetBoolean(30);
            return w;
        }, ("$account", who));
        if (found == null)
        {
            found = new Wallet { PayDay = today, InsuredUntil = Database.Now + Shop.InsuredDays * 86400, Fresh = town.StartingCash };
            found.Purse.Vault = town.StartingCash;
            found.Purse.Store(Catalog.Phone, 1);
            found.Tell($"You've got ${town.StartingCash:n0}, an empty lot, and a phone in storage to hang up once there's a wall. Go in and build something. For your first {Shop.InsuredDays} real days that money, and whatever you buy, is insured: a burglar gets nothing for it, and you get it back.{(town.BurglarHours > 0 ? " Not every burglar around here is a real person. Nobody's going to tell you which." : "")}");
        }
        found.CashWas = found.Purse.Cash;
        for (; found.DebtDay < today && found.Purse.Debt is > 0 and < Shop.MostDebt; found.DebtDay++)
            found.Purse.Debt = Math.Min(Shop.MostDebt, found.Purse.Debt + Math.Max(1, found.Purse.Debt * Shop.DebtInterestPercent / 100));
        found.DebtDay = today;
        if (found.ShiftDay != today) (found.ShiftDay, found.Shifts) = (today, 0);
        return found;
    }

    public void Save(long who, Wallet w)
    {
        // Starting cash gets spent first.
        w.Fresh = Math.Clamp(w.Fresh - Math.Max(0, w.CashWas - w.Purse.Cash), 0, w.Purse.Cash);
        w.CashWas = w.Purse.Cash;
        Write(who, w);
    }

    void Write(long who, Wallet w)
    {
        try
        {
            Put(who, w);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e) when (e.SqliteErrorCode == 19 && accounts.NameOf(who) == null)
        {
            // Somebody who's deleted their account since. There's no wallet to put it in.
        }
    }

    void Put(long who, Wallet w) => database.Run("""
        INSERT OR REPLACE INTO money (account, vault, bank, debt, debt_day, pay_day, shift_day, shifts, storage, news, clean_day, van, bench, belt, bounty, hit_worth, hit_lost, hit_at, taped_until, drone, disguise, bought, insured_until, fresh, change, police_deaf, busts, bust_days, insured_warned, pearl, rack, first_haul)
        VALUES ($account, $vault, $bank, $debt, $debtDay, $payDay, $shiftDay, $shifts, $storage, $news, $cleanDay, $van, $bench, $belt, $bounty, $hitWorth, $hitLost, $hitAt, $tapedUntil, $drone, $disguise, $bought, $insuredUntil, $fresh, $change, $policeDeaf, $busts, $bustDays, $warned, $pearl, $rack, $firstHaul)
        """, c => c.ExecuteNonQuery(), ("$account", who), ("$vault", w.Purse.Vault), ("$bank", w.Purse.Bank), ("$debt", w.Purse.Debt), ("$debtDay", w.DebtDay),
        ("$payDay", w.PayDay), ("$shiftDay", w.ShiftDay), ("$shifts", w.Shifts), ("$storage", w.Purse.WriteStorage()), ("$news", w.News), ("$cleanDay", w.CleanDay), ("$van", w.Purse.WriteVan()),
        ("$bench", Toolbelt.Write(w.Purse.Bench)), ("$belt", Toolbelt.Write(w.Purse.Belt)),
        ("$bounty", w.Bounty), ("$hitWorth", w.HitWorth), ("$hitLost", w.HitLost), ("$hitAt", w.HitAt), ("$tapedUntil", w.TapedUntil), ("$pearl", w.Purse.HasPearl), ("$rack", w.Purse.HasRack), ("$drone", w.Purse.HasDrone), ("$disguise", w.Purse.HasDisguise), ("$bought", w.Purse.WriteBought()), ("$insuredUntil", w.InsuredUntil), ("$fresh", w.Fresh), ("$change", w.Purse.Change), ("$policeDeaf", w.PoliceDeafUntil), ("$busts", w.Busts), ("$bustDays", w.BustDays), ("$warned", w.WarnedOfInsurance), ("$firstHaul", w.HadFirstHaul));

    /// <summary>Everybody who's still insured.</summary>
    public HashSet<long> Insured() => database.Run("SELECT account FROM money WHERE insured_until > $now", c =>
    {
        using var row = c.ExecuteReader();
        var found = new HashSet<long>();
        while (row.Read()) found.Add(row.GetInt64(0));
        return found;
    }, ("$now", Database.Now));

    /// <summary>What the game gets to see of it.</summary>
    public object Show(long who, Wallet w, string news = "") => Show(who, w, news, NicePay(who, w.CleanDays));

    object Show(long who, Wallet w, string news, (int nice, int lost) pay) => new
    {
        pay.nice, paint = pay.lost, w.CleanDays,
        w.Purse.Vault, covered = w.InsuredInVault, w.Purse.Bank, w.Purse.Change, w.Purse.Debt, storage = w.Purse.WriteStorage(), van = w.Purse.WriteVan(), crewVan = CrewHaulIn(who), bench = Toolbelt.Write(w.Purse.Bench), belt = Toolbelt.Write(w.Purse.Belt), w.Bounty, drone = w.Purse.HasDrone, disguise = w.Purse.HasDisguise, pearl = w.Purse.HasPearl, rack = w.Purse.HasRack, bought = w.Purse.WriteBought(), shifts = DayJob.ShiftsADay - w.Shifts, news, pay = town.Paycheck,
    };

    HouseLayout? Live(long who) => LiveHouse(who) is { } text ? HouseFile.Read(text) : null;

    /// <summary>One day's pay, however long they've been away. A clean week pays its bonus the first time they look after it.</summary>
    void PayUp(long who, Wallet w)
    {
        int clean = w.CleanDays;
        var (nice, lost) = NicePay(who, clean);
        int weeks = w.CleanDay == 0 ? 0 : clean / NiceThings.BonusEvery - Math.Max(0, w.PayDay - w.CleanDay) / NiceThings.BonusEvery;
        int bonus = Math.Max(0, weeks) * NiceThings.BonusDays * nice;
        w.PayDay = Database.Today;
        // Only the days they play count.
        if (w.Busts > 0 && ++w.BustDays >= Shop.RecordFades)
        {
            (w.Busts, w.BustDays) = (0, 0);
            w.Tell("Your record's clean again.");
        }
        w.Purse.Earn(town.Paycheck + nice + bonus);
        // What the nice things are worth to them, spelled out: it's the whole reason to keep them. (0.8)
        w.Tell(nice > 0
            ? $"Payday: ${town.Paycheck:n0}, plus ${nice:n0} from your nice things ({clean} day{(clean == 1 ? "" : "s")} clean, x{NiceThings.Streak(clean):0.0})."
            : $"Payday: ${town.Paycheck:n0}. Nice things in your house would pay you every real day.");
        if (lost > 0) w.Tell($"The graffiti on your place cost you ${lost:n0} of that.");
        if (bonus > 0) w.Tell($"{clean} days without a robbery: ${bonus:n0} bonus!");
    }

    /// <summary>A bonus straight into their purse, and the news of it.</summary>
    public void Bonus(long who, int amount, string news)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            w.Purse.Earn(amount);
            w.Tell(news);
            Save(who, w);
        }
    }

    /// <summary>From the admin window, for trying things out: money straight into their bank. Says what they've got now.</summary>
    public string GiveToBank(long who, int amount)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            w.Purse.Bank = (int)Math.Min(int.MaxValue, (long)w.Purse.Bank + amount);
            Save(who, w);
            return Sum(w);
        }
    }

    public static string Sum(Wallet w) => $"Vault ${w.Purse.Vault}, bank ${w.Purse.Bank}{(w.Purse.Debt > 0 ? $", owes ${w.Purse.Debt}" : "")}";

    /// <summary>Looking also collects the day's paycheck, and hears the news once.</summary>
    IResult Look(HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        lock (database.Changing)
        {
            var w = Load(who.Id);
            if (w.PayDay < Database.Today)
            {
                PayUp(who.Id, w);
                Terminal.Say("CASH", $"{Terminal.Name(who)} got their paycheck. {Sum(w)}");
            }
            if (w.InsuredUntil > 0 && !w.IsInsured)
            {
                (w.InsuredUntil, w.Fresh) = (0, 0);
                w.Tell("Your insurance has run out. From now on, burglars keep what they take.");
            }
            else if (w.IsInsured && !w.WarnedOfInsurance && w.InsuredUntil - Database.Now is <= 86400 and var left)
            {
                w.WarnedOfInsurance = true;
                string when = left > 5400 ? $"{(left + 1800) / 3600} hours" : left > 60 ? $"{(left + 59) / 60} minutes" : "a minute";
                w.Tell($"Your new player insurance runs out in {when}. After that, burglars keep whatever they take.");
            }
            string news = w.News;
            w.News = "";
            Save(who.Id, w);
            return Results.Ok(Show(who.Id, w, news));
        }
    }

    IResult Change(HttpRequest request, Move given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        // Not asked with the lock held, since it can wait on a break-in, and those wait on this.
        if (given.What is "sell" or "sellall" or "buy" or "drone" or "disguise" or "pearl" or "rack" && !IsWithTheMan(who.Id)) return Results.BadRequest("You're not on the phone with him.");
        lock (database.Changing)
        {
            if (IsBeingRobbed(who.Id)) return Results.BadRequest("The bank's line is busy. Try again in a few minutes.");
            if (given.Amount <= 0) return Results.BadRequest("How much?");
            var w = Load(who.Id);
            var purse = w.Purse;
            switch (given.What)
            {
                case "deposit":
                    if (given.Amount > purse.Vault) return Results.BadRequest("There isn't that much in the vault.");
                    purse.Vault -= given.Amount;
                    purse.Bank += given.Amount - (int)Math.Ceiling(given.Amount * (Shop.BankFeePercent / 100m));
                    break;
                case "withdraw":
                    if (given.Amount > purse.Bank) return Results.BadRequest("There isn't that much in the bank.");
                    purse.Bank -= given.Amount;
                    purse.Vault += given.Amount;
                    break;
                case "repay":
                    purse.Debt -= purse.Pay(Math.Min(given.Amount, purse.Debt));
                    break;
                case "unload":
                    if (!IsVanAtStorage(who.Id)) return Results.BadRequest("The van has to be at the storage lot.");
                    if (IsWanted(who.Id)) return Results.BadRequest("Not with the police after you.");
                    purse.Unload();
                    Save(who.Id, w); // the cuts below load their own wallets, this one included
                    SplitCrewHaul(who.Id);
                    w = Load(who.Id);
                    break;
                case "carry":
                    // Out of the van and into the house by hand. The house it's in gets saved right after, and takes it out of storage.
                    if (!IsVanHome(who.Id)) return Results.BadRequest("The van has to be outside your house.");
                    if (IsWanted(who.Id)) return Results.BadRequest("Not with the police after you.");
                    if (!purse.TryCarryIn(given.Id!)) return Results.BadRequest("That isn't in the van any more.");
                    lock (_carriedIn) (_carriedIn.TryGetValue(who.Id, out var brought) ? brought : _carriedIn[who.Id] = []).Add(given.Id!);
                    break;
                case "firstjob":
                    // The first night's house is only on their own PC, so all there is to go by is what's in it. (Issue 53)
                    if (w.HadFirstHaul || !w.IsInsured || LiveHouse(who.Id) != null) return Results.BadRequest("That's only for your first night.");
                    var left = StandIns.FirstJob().Loot.Select(l => l.Id).ToList();
                    var took = (given.Id ?? "").Split(',');
                    if (took.Length > left.Count || !took.All(left.Remove)) return Results.BadRequest("That wasn't in there.");
                    foreach (string each in took)
                        if (Appliance.Of(each) is { IsTv: true }) purse.Store(each, 1); // for the house they're about to build, which needs one
                        else purse.Load(each);
                    w.HadFirstHaul = true;
                    break;
                case "sell":
                    if (!IsAtStorage(who.Id) && !HasPhone(who.Id)) return Results.BadRequest("You sell things by phone: the one in your storage unit, or one on your own wall.");
                    if (given.Id != null && Catalog.IsTrophyId(given.Id)) return Results.BadRequest("He won't touch that. Nobody will.");
                    if (given.Id is not { } id || !Shop.Sells(id) || given.Amount > purse.Stored(id)) return Results.BadRequest("You don't have that many in storage.");
                    // Burglars walk around the last house that was proved. Nobody sells the TV they're about to steal.
                    if (given.Amount > purse.Stored(id) - StillInLiveHouse(who.Id, id)) return Results.BadRequest("That's still in the house burglars see. Prove the new one first.");
                    purse.Store(id, -given.Amount);
                    cards.Gone(id, who.Id, given.Amount); // nobody will ever see it again
                    purse.Earn(Shop.WorthOf(id) * given.Amount);
                    break;
                case "sellall":
                    if (!IsAtStorage(who.Id) && !HasPhone(who.Id)) return Results.BadRequest("You sell things by phone: the one in your storage unit, or one on your own wall.");
                    int kinds = 0;
                    foreach (var (each, stored) in purse.Storage.ToList())
                    {
                        int spare = Math.Min(stored, stored - StillInLiveHouse(who.Id, each)); // what's in the house burglars see stays, as above
                        if (spare <= 0 || !Shop.Sells(each) || Catalog.IsTrophyId(each)) continue;
                        purse.Store(each, -spare);
                        cards.Gone(each, who.Id, spare);
                        purse.Earn(Shop.WorthOf(each) * spare);
                        kinds++;
                    }
                    if (kinds == 0) return Results.BadRequest(purse.Storage.Count == 0 ? "There's nothing in storage." : "That's still in the house burglars see. Prove the new one first.");
                    break;
                case "buy":
                    if (!IsAtStorage(who.Id) && !HasPhone(who.Id)) return Results.BadRequest("You buy tools by phone: the one in your storage unit, or one on your own wall.");
                    if (Toolbelt.Find(given.Id) is not { IsSnack: false } tool) return Results.BadRequest("He doesn't sell those.");
                    if (Toolbelt.Count(purse.Bench, tool.Id) + (long)given.Amount > Toolbelt.MostOwned) return Results.BadRequest("There's no room for more of those on the bench.");
                    if (tool.Price * given.Amount > purse.Cash) return Results.BadRequest("You can't afford that.");
                    purse.Pay(tool.Price * given.Amount);
                    Toolbelt.Add(purse.Bench, tool.Id, given.Amount);
                    break;
                case "store":
                    // Over the counter, at a shop that's open. Tools go on the bench, same as from him. (Issues 27 and 28) What's to eat
                    // goes in their pocket, as long as there's room. (0.9)
                    if (ShopNear(who.Id, given.Lot) is not { } store || !store.IsOpenAt(Town.Hour)) return Results.BadRequest("You buy those at the counter, while the shop's open.");
                    if (Toolbelt.Find(given.Id) is not { } sold || !Toolbelt.SoldAt(store).Contains(sold)) return Results.BadRequest("They don't sell those here.");
                    if (!IsServing(given.Lot)) return Results.BadRequest("They're not serving right now.");
                    int pocketed = sold.IsSnack && !IsOnJob(who.Id) ? Math.Clamp(Toolbelt.Pocket - Toolbelt.SnacksIn(purse.Belt), 0, given.Amount) : 0;
                    if (given.Amount > pocketed && Toolbelt.Count(purse.Bench, sold.Id) + (long)given.Amount - pocketed > Toolbelt.MostOwned) return Results.BadRequest("There's no room for more of those on the bench.");
                    if (Toolbelt.StorePrice(sold) * (long)given.Amount > purse.Cash) return Results.BadRequest("You can't afford that.");
                    purse.Pay(Toolbelt.StorePrice(sold) * given.Amount);
                    Toolbelt.Add(purse.Belt, sold.Id, pocketed);
                    if (pocketed > 0) Pocketed(who.Id, sold.Id, pocketed);
                    Toolbelt.Add(purse.Bench, sold.Id, given.Amount - pocketed);
                    break;
                case "drone" or "disguise" or "pearl" or "rack":
                    if (!IsAtStorage(who.Id) && !HasPhone(who.Id)) return Results.BadRequest("You buy things by phone: the one in your storage unit, or one on your own wall.");
                    var (has, price) = given.What switch
                    {
                        "drone" => (purse.HasDrone, Shop.DronePrice), "disguise" => (purse.HasDisguise, Shop.DisguisePrice),
                        "pearl" => (purse.HasPearl, Shop.PearlPrice), _ => (purse.HasRack, Shop.RackPrice),
                    };
                    if (has) return Results.BadRequest("You've already got one.");
                    if (purse.Cash < price) return Results.BadRequest("You can't afford that.");
                    purse.Pay(price);
                    if (given.What == "drone") purse.HasDrone = true;
                    else if (given.What == "disguise") purse.HasDisguise = true;
                    else if (given.What == "pearl") purse.HasPearl = true;
                    else purse.HasRack = true;
                    break;
                case "pack":
                case "unpack":
                    if (!IsAtStorage(who.Id) || IsOnJob(who.Id)) return Results.BadRequest("You pack for a job at the bench in your storage unit.");
                    if (!purse.TryPack(given.Id!, given.What == "pack")) return Results.BadRequest("That doesn't fit.");
                    break;
                default: return Results.BadRequest("The server doesn't know how to do that.");
            }
            Save(who.Id, w);
            Terminal.Say("CASH", $"{Terminal.Name(who)}: {given.What} {(given.What == "sell" ? $"{given.Amount} x {Shop.NameOf(given.Id!)}" : given.What is "drone" or "disguise" or "pearl" or "rack" ? "bought one" : given.What == "sellall" ? "everything in storage" : given.What == "unload" ? "the van, into storage" : given.What == "carry" ? $"a {Shop.NameOf(given.Id!)} in from the van" : given.What == "firstjob" ? $"kept what they took on their first night ({given.Id})" : given.What is "buy" or "pack" or "unpack" ? $"{given.Amount} x {Toolbelt.Find(given.Id)!.Name}" : "$" + given.Amount)}. {Sum(w)}");
            return Results.Ok(Show(who.Id, w));
        }
    }

    IResult Begin(HttpRequest request, Start given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!Enum.IsDefined((DayJobKind)given.Kind)) return Results.BadRequest("Nobody's hiring for that.");
        lock (database.Changing)
            if (Load(who.Id).Shifts >= DayJob.ShiftsADay) return Results.BadRequest("No more shifts today. Come back tomorrow.");
        var shift = new Shift((DayJobKind)given.Kind, RandomNumberGenerator.GetInt32(1, int.MaxValue), DateTime.UtcNow);
        _shifts[who.Id] = shift;
        return Results.Ok(new { shift.Seed });
    }

    IResult End(HttpRequest request, Finish given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!_shifts.TryRemove(who.Id, out var shift)) return Results.BadRequest("You're not on a shift.");
        var tasks = DayJob.Shift(shift.Kind, shift.Seed);
        if (given.Answers is not { Length: DayJob.Tasks } answers || (DateTime.UtcNow - shift.Started).TotalSeconds < DayJob.FastestShift ||
            !tasks.Zip(answers).All(t => DayJob.IsRight(t.First.answer, t.Second)))
        {
            Terminal.Say("CASH", $"{Terminal.Name(who)}'s {DayJob.NameOf(shift.Kind)} shift didn't add up, so no pay", Shade.Warn);
            return Results.BadRequest("The boss isn't paying for that.");
        }
        lock (database.Changing)
        {
            var w = Load(who.Id);
            if (w.Shifts >= DayJob.ShiftsADay) return Results.BadRequest("No more shifts today. Come back tomorrow.");
            w.Shifts++;
            w.Purse.Earn(DayJob.Pay);
            Save(who.Id, w);
            Terminal.Say("CASH", $"{Terminal.Name(who)} worked a {DayJob.NameOf(shift.Kind)} shift for ${DayJob.Pay}. {Sum(w)}");
            return Results.Ok(Show(who.Id, w));
        }
    }

    // After a break-in

    public int VaultOf(long who)
    {
        lock (database.Changing) return Load(who).Purse.Vault;
    }

    public bool HasDrone(long who) => database.Remember(("drone", who), () =>
    {
        lock (database.Changing) return Load(who).Purse.HasDrone;
    });

    public bool HasPearl(long who)
    {
        lock (database.Changing) return Load(who).Purse.HasPearl;
    }

    public int ToolRoomOf(long who)
    {
        lock (database.Changing) return Load(who).Purse.ToolRoom;
    }

    public bool HasDisguise(long who)
    {
        lock (database.Changing) return Load(who).Purse.HasDisguise;
    }

    /// <summary>Somebody's seen through it, so nobody's going to fall for it again.</summary>
    public void LoseDisguise(long robber, string name)
    {
        lock (database.Changing)
        {
            var w = Load(robber);
            if (!w.Purse.HasDisguise) return;
            w.Purse.HasDisguise = false;
            w.Tell("Everybody's heard about you and that uniform. You'll need a new one.");
            Save(robber, w);
            Terminal.Say("CASH", $"{name}'s uniform is no good any more");
        }
    }

    /// <summary>For the test bots: their kit, straight onto the belt.</summary>
    public void SetBelt(long who, IEnumerable<string> tools)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            w.Purse.Belt.Clear();
            foreach (string id in tools)
                if (Toolbelt.Find(id) is { IsSnack: false } tool) Toolbelt.Add(w.Purse.Belt, tool.Id, 1);
            Save(who, w);
        }
    }

    /// <summary>For an operator, trying things out: one more on the belt from nowhere, or one off it and onto the bench. False if it won't go.</summary>
    public bool AddTool(long who, Tool tool, int by)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            if (by < 0 ? Toolbelt.Count(w.Purse.Belt, tool.Id) == 0 : !Toolbelt.Fits(w.Purse.Belt, tool, w.Purse.ToolRoom)) return false;
            Toolbelt.Add(w.Purse.Belt, tool.Id, by);
            if (by < 0) Toolbelt.Add(w.Purse.Bench, tool.Id, 1);
            Save(who, w);
            return true;
        }
    }

    /// <summary>The same: a record as bad as they like.</summary>
    public void SetRecord(long who, int busts)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            (w.Busts, w.BustDays) = (busts, 0);
            Save(who, w);
        }
    }

    /// <summary>What they've packed for a job.</summary>
    public string BeltOf(long who) => database.Remember(("belt", who), () =>
    {
        lock (database.Changing) return Toolbelt.Write(Load(who).Purse.Belt);
    });

    /// <summary>They got away, with whatever tools they didn't use.</summary>
    public void ComeBack(long robber, Dictionary<string, int> left)
    {
        lock (database.Changing)
        {
            var w = Load(robber);
            w.Purse.Belt.Clear();
            foreach (var tool in left) w.Purse.Belt[tool.Key] = tool.Value;
            Save(robber, w);
        }
    }

    /// <summary>They picked these up off their own floor.</summary>
    public void PutOnBench(long who, Dictionary<string, int> tools)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            foreach (var tool in tools) Toolbelt.Add(w.Purse.Bench, tool.Key, tool.Value);
            Save(who, w);
        }
    }

    /// <summary>They died in there. Their tools are on the floor in there, and they can't try this house again for a while, apart from one trip back for the tools.</summary>
    public void Caught(long robber, int lot, Dictionary<string, int> dropped)
    {
        lock (database.Changing)
        {
            var w = Load(robber);
            bool again = ClosedTo(robber).Exists(c => c.Lot == lot); // they'd died in there already, so this was their trip back
            string them = dropped.Values.Sum() == 1 ? "it" : "them";
            if (dropped.Count > 0) w.Tell($"You dropped {Toolbelt.Describe(dropped)} in there. {(again ? "That was your one trip back." : $"You get one trip back for {them}, if nobody else gets {them} first.")}");
            w.Purse.Belt.Clear();
            Save(robber, w);
            database.Run("INSERT OR REPLACE INTO locked_out (account, lot, day, at, tools, back) VALUES ($account, $lot, $day, $at, $tools, $back)", c => c.ExecuteNonQuery(), ("$account", robber), ("$lot", lot), ("$day", Database.Today), ("$at", Database.Now),
                ("$tools", Toolbelt.Write(dropped)), ("$back", again));
        }
    }

    /// <summary>What they dropped when they died in there, if they haven't been back in since. Null once they have.</summary>
    public Dictionary<string, int>? TripBack(long robber, int lot)
    {
        if (database.Run("SELECT tools FROM locked_out WHERE account = $account AND lot = $lot AND back = 0", c => c.ExecuteScalar() as string,
            ("$account", robber), ("$lot", lot)) is not { } dropped) return null;
        var tools = new Dictionary<string, int>();
        Toolbelt.Read(dropped, tools);
        return tools;
    }

    /// <summary>They've been in there and come out alive. If they'd died in there before, that was their trip back.</summary>
    public void WentBack(long robber, int lot) =>
        database.Run("UPDATE locked_out SET back = 1 WHERE account = $account AND lot = $lot", c => c.ExecuteNonQuery(), ("$account", robber), ("$lot", lot));

    /// <summary>Stealing from real people puts a price on your head. It only goes up once a day for each house. Somebody who's about to settle it isn't told.</summary>
    public void RaiseBounty(long robber, int lot, int stolen, bool tell)
    {
        lock (database.Changing)
        {
            if (IsCleanedOut(robber, lot)) return;
            CleanOut(robber, lot);
            var w = Load(robber);
            w.Bounty = Math.Min(Shop.MostBounty, w.Bounty + stolen * Shop.BountyPercent / 100);
            if (tell && w.Bounty > 0) w.Tell($"There's a ${w.Bounty:n0} bounty on you until somebody stops you. If it's in a player's house, they get it.");
            Save(robber, w);
        }
    }

    /// <summary>
    /// They've been stopped, so the price on their head is paid and gone. Whoever's house or shop it was in gets it, and the police keep it anywhere
    /// else. It comes out of the burglar's own money, as far as that goes, or dying at a friend's would be a way to print it. (Issue 54)
    /// </summary>
    public void SettleBounty(long robber, long? owner, string place, bool arrested)
    {
        lock (database.Changing)
        {
            var w = Load(robber);
            if (w.Bounty <= 0) return;
            int bounty = w.Bounty, paid = w.Purse.Pay(bounty);
            w.Bounty = 0;
            string who = owner == null ? "The police" : $"Whoever owns the {place}";
            w.Tell(paid == 0 ? $"There was ${bounty:n0} on your head, and you're broke. It's forgotten."
                : paid < bounty ? $"{who} got ${paid:n0} of the ${bounty:n0} on your head. That's all you had, so it's settled."
                : $"{who} got the ${bounty:n0} on your head. That's settled.");
            Save(robber, w);
            Terminal.Say("CASH", $"{accounts.Logged(robber)}'s ${bounty} bounty is settled, and {(owner == null ? "the police" : $"account #{owner}")} got ${paid}. {Sum(w)}", Shade.Loud);
            if (owner is not { } home || paid == 0) return;
            var theirs = Load(home);
            theirs.Purse.Vault += paid;
            // They're told, or nobody'd know there was one to collect. (Issue 16)
            theirs.Tell($"A burglar {(arrested ? "got arrested" : "died")} in your {place}. The ${paid:n0} on their head is in your vault.");
            Save(home, theirs);
        }
    }

    /// <summary>A caught crewmate talked, and the police traced the van to them: a bounty of their own, though they never got caught. (Crews)</summary>
    public void Traced(long member, int bounty)
    {
        lock (database.Changing)
        {
            var w = Load(member);
            w.Bounty = Math.Min(Shop.MostBounty, w.Bounty + bounty);
            w.Tell($"A crewmate got caught and talked. The police traced the van to you, and there's a ${w.Bounty:n0} bounty on you now.");
            Save(member, w);
        }
    }

    /// <summary>
    /// The houses this account can't rob for now, because they died in there: ours for a while, somebody's own house until tomorrow.
    /// Cleaning a place out doesn't close it any more. It's empty till it's restocked, for everybody. (Issue 34)
    /// </summary>
    public List<Shut> ClosedTo(long robber) => database.Run("""
        SELECT lot, 1, at, 1 FROM locked_out WHERE account = $account AND at > $since AND lot NOT IN (SELECT lot FROM houses)
        UNION ALL SELECT lot, 1, at, 0 FROM locked_out WHERE account = $account AND day = $day AND lot IN (SELECT lot FROM houses)
        ORDER BY 3 DESC
        """, c =>
    {
        using var row = c.ExecuteReader();
        var found = new List<Shut>();
        while (row.Read()) found.Add(new(row.GetInt32(0), row.GetInt32(1) == 1, row.GetInt32(3) == 0 ? 0 : (int)(row.GetInt64(2) + StandIns.ReopensAfter - Database.Now)));
        return found;
    }, ("$account", robber), ("$day", Database.Today), ("$since", Database.Now - StandIns.ReopensAfter));

    /// <summary>Coming home takes the police tape down, and starts the count again. True if there was any.</summary>
    public bool TakeTapeDown(long who)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            if (w.HitAt == 0 && w.TapedUntil == 0) return false;
            bool was = w.TapedUntil > Database.Now;
            w.HitAt = w.TapedUntil = 0;
            Save(who, w);
            return was;
        }
    }

    /// <summary>The burglar made it home. The goods stay in their van until it's unloaded at the storage lot.</summary>
    public void Gain(long robber, IReadOnlyList<LootDef> stolen, IReadOnlyList<LootDef> insured)
    {
        if (stolen.Count + insured.Count == 0) return;
        lock (database.Changing)
        {
            var w = Load(robber);
            int cash = stolen.Where(l => l.InVault).Sum(l => l.Value);
            var goods = stolen.Where(l => !l.InVault).ToList();
            w.Purse.Vault += cash;
            foreach (var item in goods) w.Purse.Load(item.Id);
            if (cash > 0) w.Tell($"${cash:n0} in cash for your vault.");
            if (goods.Count > 0) w.Tell("What you stole is in your van. Unload it at the storage lot, or carry it in from the back of the van at home.");
            if (insured.Count > 0)
                w.Tell($"They've only just moved in, so some of it was insured and it all went back: {string.Join(", ", insured.Select(l => l.InVault ? $"${l.Value:n0} in cash" : "the " + l.Name.ToLowerInvariant()))}.");
            Save(robber, w);
        }
    }

    // Crews: everything a crew gets away with rides in the leader's van, and gets fenced and split evenly when they unload it.
    // Nobody keeps anything from a crew job. Only whoever was in the crew when the job started gets a cut. (docs/plan-crews.md)

    bool _crewHaulReady;

    void CrewHaulTable()
    {
        if (_crewHaulReady) return;
        database.Run("CREATE TABLE IF NOT EXISTS crew_haul (id INTEGER PRIMARY KEY, leader INTEGER NOT NULL, what TEXT NOT NULL, worth INTEGER NOT NULL, shares TEXT NOT NULL)", c => c.ExecuteNonQuery());
        if (database.Run("SELECT COUNT(*) FROM pragma_table_info('crew_haul') WHERE name = 'incident'", c => (long)c.ExecuteScalar()!) == 0)
            database.Run("ALTER TABLE crew_haul ADD COLUMN incident TEXT NOT NULL DEFAULT ''", c => c.ExecuteNonQuery());
        _crewHaulReady = true;
    }

    public void GainForCrew(long robber, long leader, IReadOnlyList<long> shares, IReadOnlyList<LootDef> stolen, IReadOnlyList<LootDef> insured, string incident)
    {
        if (stolen.Count + insured.Count == 0) return;
        lock (database.Changing)
        {
            CrewHaulTable();
            foreach (var item in stolen)
                database.Run("INSERT INTO crew_haul (leader, what, worth, shares, incident) VALUES ($leader, $what, $worth, $shares, $incident)", c => c.ExecuteNonQuery(),
                    ("$leader", leader), ("$what", item.Name), ("$worth", item.InVault ? item.Value : Shop.WorthOf(item.Id)), ("$shares", string.Join(",", shares)), ("$incident", incident));
            var w = Load(robber);
            if (stolen.Count > 0) w.Tell(robber == leader ? "The crew's haul is in your van. Unload it at storage, and it gets fenced and split evenly."
                : "What you took is in the crew van. It gets fenced and split evenly when it's unloaded at storage.");
            if (insured.Count > 0) w.Tell($"They've only just moved in, so some of it was insured and went back: {string.Join(", ", insured.Select(l => l.InVault ? $"${l.Value:n0} in cash" : "the " + l.Name.ToLowerInvariant()))}.");
            Save(robber, w);
        }
    }

    /// <summary>The crew van's somebody else's now, and so is unloading it. Who gets a cut stays the same.</summary>
    public void HandHaul(long from, long to)
    {
        CrewHaulTable();
        database.Run("UPDATE crew_haul SET leader = $to WHERE leader = $from", c => c.ExecuteNonQuery(), ("$from", from), ("$to", to));
    }

    /// <summary>
    /// The leader drove off in the middle of a job, so what's in the van from it is nobody's. Only in that crew's van: another crew can have
    /// been in on the same break-in, and theirs is theirs. (Crews)
    /// </summary>
    public void VoidHaul(IEnumerable<string> incidents, IReadOnlyList<long> crew)
    {
        CrewHaulTable();
        foreach (string incident in incidents)
            foreach (long leader in crew)
                database.Run("DELETE FROM crew_haul WHERE incident = $incident AND leader = $leader", c => c.ExecuteNonQuery(), ("$incident", incident), ("$leader", leader));
    }

    /// <summary>Their account's going, and what's theirs goes with it. What was in a crew's van has been handed on by now.</summary>
    public void Forget(long account)
    {
        _shifts.TryRemove(account, out _);
        _paid.TryRemove(account, out _);
        lock (database.Changing)
        {
            CrewHaulTable();
            database.Run("DELETE FROM crew_haul WHERE leader = $leader", c => c.ExecuteNonQuery(), ("$leader", account));
        }
    }

    /// <summary>How many things of the crew's are in their van.</summary>
    public int CrewHaulIn(long leader)
    {
        lock (database.Changing)
        {
            CrewHaulTable();
            return database.Run("SELECT COUNT(*) FROM crew_haul WHERE leader = $leader", c => (int)(long)c.ExecuteScalar()!, ("$leader", leader));
        }
    }

    readonly System.Collections.Concurrent.ConcurrentDictionary<long, int> _paid = [];

    /// <summary>Goes up when a crewmate's unloading pays them, which their game wouldn't know to ask about.</summary>
    public int PaidOf(long account) => _paid.GetValueOrDefault(account);

    /// <summary>Fences everything of the crew's in their van and pays out the cuts. Called with the lock held. Returns what it came to.</summary>
    int SplitCrewHaul(long leader)
    {
        CrewHaulTable();
        var rows = database.Run("SELECT worth, shares FROM crew_haul WHERE leader = $leader", c =>
        {
            var list = new List<(int worth, long[] shares)>();
            using var row = c.ExecuteReader();
            while (row.Read()) list.Add(((int)row.GetInt64(0), row.GetString(1).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(long.Parse).ToArray()));
            return list;
        }, ("$leader", leader));
        if (rows.Count == 0) return 0;
        database.Run("DELETE FROM crew_haul WHERE leader = $leader", c => c.ExecuteNonQuery(), ("$leader", leader));
        // Each job's take is split among whoever was in on that job. What doesn't divide goes to the leader, who drove it home.
        var cuts = new Dictionary<long, int>();
        foreach (var group in rows.GroupBy(r => string.Join(",", r.shares)))
        {
            long[] shares = [.. group.First().shares.Where(m => accounts.NameOf(m) != null)]; // somebody can have deleted their account since
            if (shares.Length == 0) shares = [leader];
            int total = group.Sum(r => r.worth), each = total / shares.Length;
            foreach (long m in shares) cuts[m] = cuts.GetValueOrDefault(m) + each;
            cuts[leader] = cuts.GetValueOrDefault(leader) + total - each * shares.Length;
        }
        foreach (var (member, cut) in cuts)
        {
            if (cut <= 0) continue;
            var w = Load(member);
            w.Purse.Earn(cut);
            w.Tell($"The crew's haul was fenced. Your cut: ${cut:n0}.");
            Save(member, w);
            _paid.AddOrUpdate(member, 1, (_, n) => n + 1);
        }
        int all = rows.Sum(r => r.worth);
        Terminal.Say("CASH", $"{accounts.Logged(leader)} unloaded the crew van: ${all:n0} fenced and split {cuts.Count} ways");
        return all;
    }

    /// <summary>They stole their own things back. The bonus is only for the first time they rob a house that day.</summary>
    public void TakeBack(long robber, IReadOnlyList<LootDef> returned, bool pays)
    {
        lock (database.Changing)
        {
            var w = Load(robber);
            int bonus = pays ? returned.Sum(l => l.Value) * Shop.TakenBackPercent / 100 : 0;
            w.Purse.Vault += bonus;
            w.Tell($"You got your own {string.Join(" and ", returned.Select(l => l.Name.ToLowerInvariant()))} back.{(bonus > 0 ? $" That's worth a ${bonus:n0} bonus." : "")}");
            Save(robber, w);
            Terminal.Say("CASH", $"a burglar stole back ${returned.Sum(l => l.Value)} of their own things, for a ${bonus} bonus. {Sum(w)}", Shade.Loud);
        }
    }

    /// <summary>For walking into their own traps. Returns what it came to.</summary>
    /// <summary>Materials for fixing something at home. False, and nothing taken, if there isn't the cash.</summary>
    public bool PayForRepair(long who, string name, int cost, string what)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            if (w.Purse.Cash < cost) return false;
            w.Purse.Pay(cost);
            Save(who, w);
            Terminal.Say("CASH", $"{name} paid ${cost} to fix {what}. {Sum(w)}");
            return true;
        }
    }

    public int PayOwnHospital(long who, string name)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            int paid = w.Purse.Pay(Math.Min(Shop.OwnHospital, w.Purse.Cash));
            Save(who, w);
            Terminal.Say("CASH", $"{name} paid the hospital ${paid}, thanks to their own house. {Sum(w)}");
            return paid;
        }
    }

    /// <summary>For dying on a job, or walking out on one.</summary>
    /// <param name="vanWaits">Their crew's still on the job and they can go back in, so nobody's towed anything.</param>
    public void ChargeForDying(long robber, string name, bool vanWaits = false)
    {
        lock (database.Changing)
        {
            var w = Load(robber);
            if (vanWaits)
            {
                int bill = w.Purse.Pay(w.Purse.Cash * Shop.HospitalPercent / 100);
                w.Tell($"Hospital: ${bill:n0}.");
                Save(robber, w);
                Terminal.Say("CASH", $"{name} paid ${bill} to the hospital, and their crew's van is still there. {Sum(w)}");
                return;
            }
            int hospital = w.Purse.Pay(w.Purse.Cash * Shop.HospitalPercent / 100), paid = w.Purse.Pay(Shop.ImpoundFee), owed = Shop.ImpoundFee - paid;
            w.Purse.Debt = Math.Min(Shop.MostDebt, w.Purse.Debt + owed);
            w.Tell($"Hospital: ${hospital:n0}. Getting your van back: ${Shop.ImpoundFee:n0}{(owed > 0 ? $", and you owe ${owed:n0} of it" : "")}.");
            // They found the van, and everything in it.
            if (w.Purse.InVan > 0) w.Tell("What was still in your van is gone too.");
            foreach (var item in w.Purse.Van) cards.Gone(item.Key, robber, item.Value);
            w.Purse.Van.Clear();
            Save(robber, w);
            Terminal.Say("CASH", $"{name} paid ${hospital} to the hospital and ${paid} to the impound lot{(owed > 0 ? $", and owes ${owed} more" : "")}. {Sum(w)}");
        }
    }

    /// <summary>For still being there when the police came. They keep the tools, but the van comes back with everything from before in it.</summary>
    public void Bust(long robber, string name, Dictionary<string, int> left, int haul, bool first, bool shoved)
    {
        lock (database.Changing)
        {
            var w = Load(robber);
            int fine = Shop.BustFine(haul, w.Busts, w.BustDays, first, shoved);
            (w.Busts, w.BustDays) = (w.Busts + (shoved ? 2 : 1), 0);
            w.Tell($"Busted. The fine is ${fine:n0}. {(shoved ? $"${Shop.ShoveFine} of that is for shoving a cop. " : "")}It's on your record, so the next one costs more, until you've kept clean for {Shop.RecordFades} days.");
            ToEvidence(w, robber, left);
            LosesCuts(robber);
            Arrest(robber, fine, first); // before it's saved, so nothing that goes wrong leaves them with no tools and no fine
            Save(robber, w);
            Terminal.Say("CASH", $"{name} has a ${fine} fine to pay, with {w.Busts} on their record. {Sum(w)}");
        }
    }

    /// <summary>Filled in by Evidence, which has a box for it.</summary>
    public Action<long, Dictionary<string, int>> Kept = (_, _) => { };

    /// <summary>Everything off their belt, and into the evidence room for a day. What's to eat doesn't make it that far. Called with the money held.</summary>
    void ToEvidence(Wallet w, long who, Dictionary<string, int> left)
    {
        var tools = left.Where(t => t.Value > 0 && Toolbelt.Find(t.Key) is { IsSnack: false }).ToDictionary(t => t.Key, t => t.Value);
        if (tools.Count > 0)
        {
            Kept(who, tools);
            w.Tell($"The police kept {Toolbelt.Describe(tools)}. It's in the evidence room for 24 hours.");
        }
        if (Toolbelt.SnacksIn(left) > 0) w.Tell("They ate your snacks.");
        w.Purse.Belt.Clear();
    }

    /// <summary>For an operator trying out the station: what's on their belt goes the way it would.</summary>
    public void KeepBelt(long who)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            ToEvidence(w, who, new Dictionary<string, int>(w.Purse.Belt));
            Save(who, w);
        }
    }

    /// <summary>As much of this as fits goes on their belt. Returns what did.</summary>
    public Dictionary<string, int> TakeBack(long who, Dictionary<string, int> tools)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            var took = new Dictionary<string, int>();
            foreach (var (id, count) in tools)
                for (int i = 0; i < count && Toolbelt.Find(id) is { } tool && Toolbelt.Fits(w.Purse.Belt, tool, w.Purse.ToolRoom); i++)
                {
                    Toolbelt.Add(w.Purse.Belt, id, 1);
                    Toolbelt.Add(took, id, 1);
                }
            if (took.Count > 0) Save(who, w);
            return took;
        }
    }

    /// <summary>Filled in by Lockup, which takes them to the station. They pay on the way out. (docs/plan-station.md)</summary>
    public Action<long, int, bool> Arrest = (_, _, _) => { };

    /// <summary>What getting out of the station cost them, whether they paid it all or sat it out.</summary>
    public void PayBustFine(long who, int fine)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            int paid = w.Purse.Pay(fine), owed = fine - paid;
            w.Purse.Debt = Math.Min(Shop.MostDebt, w.Purse.Debt + owed);
            w.Tell($"You're out. That cost you ${fine:n0}{(owed > 0 ? $", and you owe ${owed:n0} of it" : "")}.");
            Save(who, w);
            Terminal.Say("CASH", $"paid ${paid} of a ${fine} fine to get out. {Sum(w)}");
        }
    }

    /// <summary>
    /// The police have their van, with everything in it: theirs, their crew's, and as much of the cash as they've still got. Returns what it was worth.
    /// (docs/plan-cops.md)
    /// </summary>
    public int SeizeVan(long who, int cash)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            int took = Math.Min(Math.Max(0, cash), w.Purse.Vault), worth = took;
            foreach (var (id, count) in w.Purse.Van)
            {
                worth += Shop.WorthOf(id) * count;
                cards.Gone(id, who, count);
            }
            w.Purse.Van.Clear();
            w.Purse.Vault -= took;
            PutAsideForCrew(who);
            worth += database.Run("SELECT COALESCE(SUM(worth), 0) FROM crew_haul WHERE leader = $leader", c => (int)(long)c.ExecuteScalar()!, ("$leader", who));
            database.Run("DELETE FROM crew_haul WHERE leader = $leader", c => c.ExecuteNonQuery(), ("$leader", who));
            if (worth > 0) w.Tell($"The police kept everything in your van{(took > 0 ? $", and ${took:n0} in cash" : "")}.");
            Save(who, w);
            Terminal.Say("CASH", $"the police emptied {accounts.Logged(who)}'s van: ${worth:n0}. {Sum(w)}");
            return worth;
        }
    }

    /// <summary>Caught out on the road, with whatever's on their belt.</summary>
    public void BustOnRoad(long who, string name, int haul, bool first)
    {
        lock (database.Changing)
        {
            Bust(who, name, new Dictionary<string, int>(Load(who).Purse.Belt), haul, first, false);
            SettleBounty(who, null, "", true);
        }
    }

    /// <summary>Caught at something that's no reason to take their tools: just the fine.</summary>
    public void FineFor(long who, string what)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            int paid = w.Purse.Pay(Shop.Fine), owed = Shop.Fine - paid;
            w.Purse.Debt = Math.Min(Shop.MostDebt, w.Purse.Debt + owed);
            w.Tell($"The fine for {what} is ${Shop.Fine:n0}{(owed > 0 ? $", and you owe ${owed:n0} of it" : "")}.");
            Save(who, w);
            Terminal.Say("CASH", $"paid ${paid} of a ${Shop.Fine} fine for {what}. {Sum(w)}");
        }
    }

    /// <summary>How much of a record they've got left, in busts. It fades a little each day they play. (docs/plan-cops.md)</summary>
    public float RecordOf(long who)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            return w.Busts * Math.Clamp(Shop.RecordFades - w.BustDays, 0, Shop.RecordFades) / (float)Shop.RecordFades;
        }
    }

    public bool HasQuarter(long who)
    {
        lock (database.Changing) return Load(who).Purse.HasCoin(WhileYouWereOut.Rules.Phones.Coin);
    }

    /// <summary>One call from a payphone. False if they're flat broke.</summary>
    public bool PayQuarter(long who)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            if (!w.Purse.PayCoin(WhileYouWereOut.Rules.Phones.Coin)) return false;
            Save(who, w);
            return true;
        }
    }

    /// <summary>How many seconds until 911 takes their calls again, or 0.</summary>
    public int PoliceDeafFor(long who)
    {
        lock (database.Changing) return (int)Math.Max(0, Load(who).PoliceDeafUntil - Database.Now);
    }

    /// <summary>They called 911, and nobody was robbing them.</summary>
    public void FalseAlarm(long who)
    {
        const int fine = WhileYouWereOut.Rules.Phones.FalseAlarm;
        lock (database.Changing)
        {
            var w = Load(who);
            int paid = w.Purse.Pay(fine), owed = fine - paid;
            w.Purse.Debt = Math.Min(Shop.MostDebt, w.Purse.Debt + owed);
            w.PoliceDeafUntil = Database.Now + WhileYouWereOut.Rules.Phones.NoMoreCallsFor * 60;
            w.Tell($"You called 911 for nothing. That's ${fine:n0}{(owed > 0 ? $", and you owe ${owed:n0} of it" : "")}.");
            Save(who, w);
            Terminal.Say("CASH", $"paid ${paid} of a ${fine} fine for calling 911 for nothing. {Sum(w)}");
        }
    }

    /// <summary>Something nobody can buy, straight into storage, and the news of it.</summary>
    public void Win(long who, string trophy, string news)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            w.Purse.Store(trophy, 1);
            w.Tell(news);
            Save(who, w);
        }
    }

    /// <summary>How many different places they've robbed since then, whoever's they were.</summary>
    public int RobbedSince(long who, DateTime utc) => database.Run("SELECT COUNT(*) FROM cleaned_out WHERE account = $account AND at >= $since",
        c => Convert.ToInt32(c.ExecuteScalar()), ("$account", who), ("$since", new DateTimeOffset(utc).ToUnixTimeSeconds()));

    public void Tell(long who, string news)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            w.Tell(news);
            Save(who, w);
        }
    }

    /// <summary>On their belt, and not on a job, which has its own.</summary>
    public bool Has(long who, string tool)
    {
        lock (database.Changing) return Toolbelt.Count(Load(who).Purse.Belt, tool) > 0;
    }

    public bool UseTool(long who, string tool)
    {
        lock (database.Changing)
        {
            var w = Load(who);
            if (Toolbelt.Count(w.Purse.Belt, tool) == 0) return false;
            Toolbelt.Add(w.Purse.Belt, tool, -1);
            Save(who, w);
            return true;
        }
    }

    /// <summary>True if this account has already stolen from this house today.</summary>
    public bool IsCleanedOut(long robber, int lot) => database.Run("SELECT COUNT(*) FROM cleaned_out WHERE account = $account AND lot = $lot AND day = $day",
        c => (long)c.ExecuteScalar()!, ("$account", robber), ("$lot", lot), ("$day", Database.Today)) > 0;

    public void CleanOut(long robber, int lot) => database.Run("INSERT OR REPLACE INTO cleaned_out (account, lot, day, at) VALUES ($account, $lot, $day, $at)",
        c => c.ExecuteNonQuery(), ("$account", robber), ("$lot", lot), ("$day", Database.Today), ("$at", Database.Now));
}
