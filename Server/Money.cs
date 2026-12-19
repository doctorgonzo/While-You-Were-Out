using System.Collections.Concurrent;
using System.Security.Cryptography;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Who has how much, what's in their storage, and what they owe. Prices are in Rules/Shop.cs, which the game
/// uses too.
/// </summary>
public sealed class Money(Database database, Accounts accounts)
{
    public sealed class Wallet
    {
        public readonly Purse Purse = new();
        public int DebtDay, PayDay, ShiftDay, Shifts, CleanDay;
        public string News = "";

        /// <summary>How many days it's been since anything was stolen, or since the house first went live.</summary>
        public int CleanDays => CleanDay == 0 ? 0 : Math.Max(0, Database.Today - CleanDay);

        public void Tell(string news) => News = News == "" ? news : News + "    " + news;
    }

    sealed record Shift(DayJobKind Kind, int Seed, DateTime Started);

    public sealed record Move(string? What, string? Id, int Amount);
    public sealed record Start(int Kind);
    public sealed record Finish(string[]? Answers);

    // Filled in by Houses, which knows.
    public Func<long, bool> IsBeingRobbed = _ => false;
    public Func<long, string, int> StillInLiveHouse = (_, _) => 0;
    public Func<long, string?> LiveHouse = _ => null;

    // Filled in by Robberies, from what Walkers knows.
    public Func<long, bool> IsAtStorage = _ => false, IsVanAtStorage = _ => false;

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
        var found = database.Run("SELECT vault, bank, debt, debt_day, pay_day, shift_day, shifts, storage, news, clean_day, van FROM money WHERE account = $account", command =>
        {
            using var row = command.ExecuteReader();
            if (!row.Read()) return null;
            var w = new Wallet { DebtDay = row.GetInt32(3), PayDay = row.GetInt32(4), ShiftDay = row.GetInt32(5), Shifts = row.GetInt32(6), News = row.GetString(8), CleanDay = row.GetInt32(9) };
            (w.Purse.Vault, w.Purse.Bank, w.Purse.Debt) = (row.GetInt32(0), row.GetInt32(1), row.GetInt32(2));
            w.Purse.ReadStorage(row.GetString(7));
            w.Purse.ReadVan(row.GetString(10));
            return w;
        }, ("$account", who));
        if (found == null)
        {
            found = new Wallet { PayDay = today };
            found.Purse.Vault = Shop.StartingCash;
            found.Tell($"You've got ${Shop.StartingCash:n0} and an empty lot. Go in and build something.");
        }
        for (; found.DebtDay < today && found.Purse.Debt is > 0 and < Shop.MostDebt; found.DebtDay++)
            found.Purse.Debt = Math.Min(Shop.MostDebt, found.Purse.Debt + Math.Max(1, found.Purse.Debt * Shop.DebtInterestPercent / 100));
        found.DebtDay = today;
        if (found.ShiftDay != today) (found.ShiftDay, found.Shifts) = (today, 0);
        return found;
    }

    public void Save(long who, Wallet w) => database.Run("""
        INSERT OR REPLACE INTO money (account, vault, bank, debt, debt_day, pay_day, shift_day, shifts, storage, news, clean_day, van)
        VALUES ($account, $vault, $bank, $debt, $debtDay, $payDay, $shiftDay, $shifts, $storage, $news, $cleanDay, $van)
        """, c => c.ExecuteNonQuery(), ("$account", who), ("$vault", w.Purse.Vault), ("$bank", w.Purse.Bank), ("$debt", w.Purse.Debt), ("$debtDay", w.DebtDay),
        ("$payDay", w.PayDay), ("$shiftDay", w.ShiftDay), ("$shifts", w.Shifts), ("$storage", w.Purse.WriteStorage()), ("$news", w.News), ("$cleanDay", w.CleanDay), ("$van", w.Purse.WriteVan()));

    /// <summary>What the game gets to see of it.</summary>
    public object Show(long who, Wallet w, string news = "") => new
    {
        nice = NiceThings.Pay(NiceThings.Value(Live(who)), w.CleanDays), w.CleanDays,
        w.Purse.Vault, w.Purse.Bank, w.Purse.Debt, storage = w.Purse.WriteStorage(), van = w.Purse.WriteVan(), shifts = DayJob.ShiftsADay - w.Shifts, news,
    };

    HouseLayout? Live(long who) => LiveHouse(who) is { } text ? HouseFile.Read(text) : null;

    /// <summary>One day's pay, however long they've been away. A clean week pays its bonus the first time they look after it.</summary>
    void PayUp(long who, Wallet w)
    {
        int value = NiceThings.Value(Live(who)), clean = w.CleanDays, nice = NiceThings.Pay(value, clean);
        int weeks = w.CleanDay == 0 ? 0 : clean / NiceThings.BonusEvery - Math.Max(0, w.PayDay - w.CleanDay) / NiceThings.BonusEvery;
        int bonus = Math.Max(0, weeks) * NiceThings.BonusDays * nice;
        w.PayDay = Database.Today;
        w.Purse.Earn(Shop.Paycheck + nice + bonus);
        w.Tell($"Payday: ${Shop.Paycheck:n0}{(nice > 0 ? $", and ${nice:n0} for your nice things" : "")}.");
        if (bonus > 0) w.Tell($"{clean} days without a robbery: ${bonus:n0} bonus!");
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
            string news = w.News;
            w.News = "";
            Save(who.Id, w);
            return Results.Ok(Show(who.Id, w, news));
        }
    }

    IResult Change(HttpRequest request, Move given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        lock (database.Changing)
        {
            if (IsBeingRobbed(who.Id)) return Results.BadRequest("Not while someone's in your house.");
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
                    purse.Unload();
                    break;
                case "sell":
                    if (!IsAtStorage(who.Id)) return Results.BadRequest("You sell things from the phone in your storage unit.");
                    if (given.Id is not { } id || !Shop.Sells(id) || given.Amount > purse.Stored(id)) return Results.BadRequest("You don't have that many in storage.");
                    // Burglars walk around the last house that was proved. Nobody sells the TV they're about to steal.
                    if (given.Amount > purse.Stored(id) - StillInLiveHouse(who.Id, id)) return Results.BadRequest("That's still in the house burglars see. Prove the new one first.");
                    purse.Store(id, -given.Amount);
                    purse.Earn(Shop.WorthOf(id) * given.Amount);
                    break;
                default: return Results.BadRequest("The server doesn't know how to do that.");
            }
            Save(who.Id, w);
            Terminal.Say("CASH", $"{Terminal.Name(who)}: {given.What} {(given.What == "sell" ? $"{given.Amount} x {Shop.NameOf(given.Id!)}" : given.What == "unload" ? "the van, into storage" : "$" + given.Amount)}. {Sum(w)}");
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

    /// <summary>The burglar made it home. The goods stay in their van until it's unloaded at the storage lot.</summary>
    public void Gain(long robber, IReadOnlyList<LootDef> stolen)
    {
        if (stolen.Count == 0) return;
        lock (database.Changing)
        {
            var w = Load(robber);
            int cash = stolen.Where(l => l.InVault).Sum(l => l.Value);
            var goods = stolen.Where(l => !l.InVault).ToList();
            w.Purse.Vault += cash;
            foreach (var item in goods) w.Purse.Load(item.Id);
            if (cash > 0) w.Tell($"${cash:n0} in cash for your vault.");
            if (goods.Count > 0) w.Tell("What you stole is in your van. Unload it at the storage lot, past the west end of the street.");
            Save(robber, w);
        }
    }

    /// <summary>For dying on a job, or walking out on one.</summary>
    public void ChargeForDying(long robber, string name)
    {
        lock (database.Changing)
        {
            var w = Load(robber);
            int hospital = w.Purse.Pay(w.Purse.Cash * Shop.HospitalPercent / 100), paid = w.Purse.Pay(Shop.ImpoundFee), owed = Shop.ImpoundFee - paid;
            w.Purse.Debt = Math.Min(Shop.MostDebt, w.Purse.Debt + owed);
            w.Tell($"Hospital: ${hospital:n0}. Getting your van back: ${Shop.ImpoundFee:n0}{(owed > 0 ? $", and you owe ${owed:n0} of it" : "")}.");
            // They found the van, and everything in it.
            if (w.Purse.InVan > 0) w.Tell("What was still in your van is gone too.");
            w.Purse.Van.Clear();
            Save(robber, w);
            Terminal.Say("CASH", $"{name} paid ${hospital} to the hospital and ${paid} to the impound lot{(owed > 0 ? $", and owes ${owed} more" : "")}. {Sum(w)}");
        }
    }

    /// <summary>True if this account has already robbed this house of ours today.</summary>
    public bool IsCleanedOut(long robber, int lot) => database.Run("SELECT COUNT(*) FROM cleaned_out WHERE account = $account AND lot = $lot AND day = $day",
        c => (long)c.ExecuteScalar()!, ("$account", robber), ("$lot", lot), ("$day", Database.Today)) > 0;

    public void CleanOut(long robber, int lot) => database.Run("INSERT OR REPLACE INTO cleaned_out VALUES ($account, $lot, $day)",
        c => c.ExecuteNonQuery(), ("$account", robber), ("$lot", lot), ("$day", Database.Today));
}
