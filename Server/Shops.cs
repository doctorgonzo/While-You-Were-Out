using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Shops people own. The bank sells them, one to a customer, and for a fee anybody can put up one of their own besides. The takings pile up in there while it's open, and whoever gets to them
/// first has them: the owner, by going in, or a burglar.
/// </summary>
public sealed class Shops(Database database, Accounts accounts, Houses houses, Money money, Walkers walkers)
{
    public sealed record Deal(int Lot);
    public sealed record Plan(string? Kind);

    // Filled in by Robberies, which knows.
    /// <summary>Puts somebody in their shop. False if there's a burglar in there, who'd have the same money in their hands.</summary>
    public Func<long, int, bool> TryGoIn = (_, _) => false;

    public void Map(WebApplication app)
    {
        app.MapGet("/shops", List);
        app.MapPost("/shops/buy", Buy);
        app.MapPost("/shops/open", Open);
        app.MapPost("/shops/in", GoIn);
    }

    (double takings, long counted) Counted(int lot) => database.Run("SELECT takings, counted FROM shops WHERE lot = $lot", command =>
    {
        using var row = command.ExecuteReader();
        return row.Read() ? (row.GetDouble(0), row.GetInt64(1)) : (0, Database.Now);
    }, ("$lot", lot));

    double Takings(Houses.Row row)
    {
        if (row.Live == null) return 0; // still being built
        var (then, at) = Counted(row.Lot);
        return row.Shop!.TakingsAt(then, at, Database.Now);
    }

    /// <summary>What there is to steal from it right now, in whole dollars.</summary>
    public int CashIn(int lot)
    {
        lock (database.Changing) return houses.OnLot(lot) is { Shop: not null } row ? (int)Takings(row) : 0;
    }

    void Leave(int lot, double takings) => database.Run("UPDATE shops SET takings = $takings, counted = $now WHERE lot = $lot", c => c.ExecuteNonQuery(), ("$takings", Math.Max(0, takings)), ("$now", Database.Now), ("$lot", lot));

    /// <summary>The shop as a burglar finds it, with what it's taken in where it's kept.</summary>
    public string Stocked(Houses.Row row)
    {
        var house = HouseFile.Read(row.Live!);
        Business.Stock(house, (int)Takings(row));
        return HouseFile.Write(house);
    }

    /// <summary>
    /// The cash that went is gone. The bank's shops have the stock back on the shelves by morning, and it comes out of whatever's left.
    /// In one somebody built, that's only so for the register. They bought the rest themselves, so it's as gone as it would be from a house.
    /// </summary>
    public void Lose(int lot, IReadOnlyList<LootDef> stolen)
    {
        lock (database.Changing)
        {
            if (houses.OnLot(lot) is not { Shop: { } shop } row) return;
            bool Restocks(LootDef l) => !Catalog.IsCash(l.Id) && (!shop.Opened || l.Id == "cash_register");
            int cash = stolen.Where(l => Catalog.IsCash(l.Id)).Sum(l => l.Value), stock = stolen.Where(Restocks).Sum(l => Shop.WorthOf(l.Id));
            double left = Math.Max(0, Takings(row) - cash - stock);
            houses.Lose(row.Account, [.. stolen.Where(l => !Catalog.IsCash(l.Id) && !Restocks(l))], row.Which);
            Leave(lot, left);
            Terminal.Say("CASH", $"lot {lot}  the shop lost ${cash} in cash, and restocking comes to ${stock}. ${left:0} left in there", Shade.Loud);
        }
    }

    /// <summary>Theirs, if they have one, and what the bank's selling, nearest first.</summary>
    object Show(Account who)
    {
        var home = houses.Find(who);
        var mine = houses.Find(who, Houses.Which.Bought);
        var opened = houses.Find(who, Houses.Which.Opened);
        var taken = houses.Taken();
        // As far as the street goes.
        int end = Patrols.SideOf(taken.Max()) * 2;
        return new
        {
            mine = mine?.Lot ?? -1, takings = mine == null ? 0 : (int)Takings(mine),
            opened = opened?.Lot ?? -1, kind = opened?.Shop!.Id ?? "", built = opened?.Live != null, openedTakings = opened == null ? 0 : (int)Takings(opened),
            sale = mine != null ? [] : Enumerable.Range(0, end).Where(l => Business.On(l) != null && !taken.Contains(l)).OrderBy(l => Math.Abs(l / 2 - home.Lot / 2)).ThenBy(l => l).ToArray(),
        };
    }

    IResult List(HttpRequest request) => accounts.WhoIs(request) is { } who ? Results.Ok(Show(who)) : Results.Unauthorized();

    IResult Buy(HttpRequest request, Deal given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        lock (database.Changing)
        {
            // Only along the street as it is. A lot past the end would stretch the street to it, for everybody.
            if (given.Lot < 0 || given.Lot >= houses.PerSide() * 2 || Business.On(given.Lot) is not { } shop) return Results.BadRequest("The bank isn't selling that.");
            if (houses.Find(who, Houses.Which.Bought) != null) return Results.BadRequest("You've already bought a shop.");
            if (houses.Taken().Contains(given.Lot)) return Results.BadRequest("Somebody beat you to it.");
            var wallet = money.Load(who.Id);
            if (wallet.Purse.Cash < shop.Price) return Results.BadRequest("You can't afford that.");
            wallet.Purse.Pay(shop.Price);
            string text = HouseFile.Write(shop.Empty());
            database.Run("INSERT INTO shops (lot, account, house, live, counted) VALUES ($lot, $account, $house, $house, $now)", c => c.ExecuteNonQuery(), ("$lot", given.Lot), ("$account", who.Id), ("$house", text), ("$now", Database.Now));
            money.Save(who.Id, wallet);
            houses.LooksDifferent(given.Lot);
            Terminal.Say("CASH", $"lot {given.Lot}  {Terminal.Name(who)} bought {shop.Name} for ${shop.Price}. {Money.Sum(wallet)}", Shade.Loud);
            return Results.Ok(Show(who));
        }
    }

    /// <summary>An empty lot and a name to put over the door. The rest is up to them.</summary>
    IResult Open(HttpRequest request, Plan given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        lock (database.Changing)
        {
            if (Business.Find(given.Kind ?? "", true) is not { } shop) return Results.BadRequest("The bank hasn't heard of that.");
            houses.Find(who); // or their shop could get the lot their house was going to
            if (houses.Find(who, Houses.Which.Opened) != null) return Results.BadRequest("You've already opened one.");
            var wallet = money.Load(who.Id);
            if (wallet.Purse.Cash < shop.License) return Results.BadRequest("You can't afford that.");
            wallet.Purse.Pay(shop.License);
            int lot = houses.NextLot();
            database.Run("INSERT INTO shops (lot, account, house, counted, kind) VALUES ($lot, $account, $house, $now, $kind)", c => c.ExecuteNonQuery(),
                ("$lot", lot), ("$account", who.Id), ("$house", HouseFile.Write(shop.Layout())), ("$now", Database.Now), ("$kind", shop.Id));
            money.Save(who.Id, wallet);
            houses.LooksDifferent(lot);
            Terminal.Say("CASH", $"lot {lot}  {Terminal.Name(who)} is opening {shop.Name} for ${shop.License}. {Money.Sum(wallet)}", Shade.Loud);
            return Results.Ok(Show(who));
        }
    }

    /// <summary>The owner comes by, and empties the register and the safe.</summary>
    IResult GoIn(HttpRequest request, bool opened = false)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (houses.Find(who, Houses.Asked(true, opened)) is not { } row) return Results.BadRequest("You don't own a shop.");
        if (!walkers.IsOnFootBy(who.Id, row.Lot) && !houses.IsIn(who.Id, row.Lot)) return Results.BadRequest("You're not there.");
        if (!TryGoIn(who.Id, row.Lot)) return Results.BadRequest("It's locked from the inside, and somebody's moving around in there.");
        lock (database.Changing)
        {
            double there = Takings(row);
            int took = (int)there;
            Leave(row.Lot, there - took);
            if (took > 0)
            {
                var wallet = money.Load(who.Id);
                wallet.Purse.Earn(took);
                money.Save(who.Id, wallet);
                Terminal.Say("CASH", $"lot {row.Lot}  {Terminal.Name(who)} collected ${took} from their shop. {Money.Sum(wallet)}");
            }
            return Results.Ok(new { took });
        }
    }
}
