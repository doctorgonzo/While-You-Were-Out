using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The two burglars who only come in December. (docs/plan-santa.md)</summary>
public sealed class SantaTests
{
    [Test]
    public void SantaOnlyComesAtChristmasAndWantsThePresents()
    {
        var santa = Crook.All.Single(c => c.IsSeasonal && !c.IsMonster);
        double Share(DateTime utc, bool first = false)
        {
            var luck = new Random(1);
            return Enumerable.Range(0, 4000).Count(_ => Crook.Next(utc, first, luck) == santa) / 4000.0;
        }
        Assert.That(Share(new(2026, 12, 24)), Is.InRange(0.22, 0.28));
        Assert.That(Share(new(2026, 12, 24), first: true), Is.InRange(0.22, 0.28), "he always leaves something to watch");
        foreach (var day in new DateTime[] { new(2026, 7, 4), new(2026, 11, 30), new(2027, 1, 2) }) Assert.That(Share(day), Is.Zero, $"{day}");
        Assert.That((Outfits.OnTape(santa.Outfit), Outfits.OnJob(santa.Outfit)), Is.EqualTo((santa.Outfit, Outfits.Job[0])), "it shows on a tape, and nobody can pick it");
        Assert.That(Crook.All.Select(c => c.Id), Is.EqualTo(Enumerable.Range(1, Crook.All.Length)), "they're known by number");

        // With a present in the house, it's what he takes, however little it's worth next to everything else.
        int tried = 0, took = 0, watched = 0;
        Parallel.ForEach(StandIns.All.Take(9), TestServer.OnePerCore, make =>
        {
            var house = HouseFile.Read(HouseFile.Write(make()));
            var shelf = house.Loot.FirstOrDefault(l => l is { InVault: false, Inside: null, OnWall: false, IsSafe: false, StaysPut: false } && l.Size == LootSize.Small);
            if (shelf == null) return;
            shelf.Id = "present_4";
            house = HouseFile.Read(HouseFile.Write(house));
            if (house.Loot.All(l => l.Id != "present_4")) return;
            house.Settle();
            var referee = new Referee(house, false, 23, santa.Tools, 400);
            Burglar.Rob(santa, referee, 3);
            if (!referee.Job.Stolen.Any()) return;
            Interlocked.Increment(ref tried);
            if (referee.Job.Stolen.Any(l => l.Id == "present_4")) Interlocked.Increment(ref took);
            if (Enumerable.Range(0, referee.Job.Appliances.Count).Any(i => referee.Job.KindOf(i).IsTv && referee.Job.IsRunning(i))) Interlocked.Increment(ref watched);
        });
        TestContext.Out.WriteLine($"{took} of {tried} took the present, and {watched} left a TV on");
        Assert.That(tried, Is.GreaterThan(5));
        Assert.That(took, Is.EqualTo(tried));
        Assert.That(watched, Is.GreaterThan(2));
    }

    [Test]
    public void SantaRobsARealHouseAndTheTapeShowsHim()
    {
        using var server = new TestServer(null, "--testBurglars", "true", "--testBurglar", "6");
        var owner = server.Join("Owner");
        owner.MoveIn(HouseFile.Write(StandIns.For(1)));
        owner.Need("POST", "/home", new { home = false });
        long Tapes() => (long)server.Sql("SELECT COUNT(*) FROM robberies WHERE owner = $0", owner.Id)[0][0];
        for (int i = 0; i < 120 && Tapes() == 0; i++) Thread.Sleep(250);
        var tape = server.Sql("SELECT robber, outfit FROM robberies");
        Assert.That(tape, Has.Count.EqualTo(1));
        Assert.That((tape[0][0], tape[0][1]), Is.EqualTo((-6L, Outfits.BadSanta)));
    }

    [Test]
    public void KrampusOnlyComesForRobbers()
    {
        Assert.That(Enumerable.Range(0, 9).Select(Crook.KrampusShare), Is.EqualTo(new[] { 0, 0.1, 0.2, 0.3, 0.4, 0.5, 0.5, 0.5, 0.5 }).Within(0.001));
        var luck = new Random(2);
        Assert.That(Enumerable.Range(0, 4000).Select(_ => Crook.Next(new(2026, 12, 24), false, luck)), Has.None.EqualTo(Crook.Krampus), "he isn't anybody's turn");
        Assert.That((Season.Began(new(2026, 12, 24)), Season.Began(new(2027, 1, 1)), Season.Began(new(2026, 12, 1))), Is.EqualTo((new DateTime(2026, 12, 1), new DateTime(2026, 12, 1), new DateTime(2026, 12, 1))));
        Assert.That((Outfits.OnTape(Outfits.Krampus), Outfits.OnJob(Outfits.Krampus)), Is.EqualTo((Outfits.Krampus, Outfits.Job[0])), "it shows on a tape, and nobody can pick it");
    }

    [Test]
    public void KrampusSniffsStuffsHisBasketAndLaughsAtTheCamera()
    {
        int laughs = 0, took = 0, three = 0, robbed = 0, stuffed = 0, watched = 0;
        Parallel.ForEach(StandIns.All, TestServer.OnePerCore, make =>
        {
            var house = HouseFile.Read(HouseFile.Write(make()));
            house.Settle();
            var referee = new Referee(house, false, 23, Crook.Krampus.Tools, 400);
            string reports = Burglar.Rob(Crook.Krampus, referee, 5).Reports;
            int things = referee.Job.Stolen.Count();
            if (things == 0) return;
            Interlocked.Increment(ref robbed);
            Interlocked.Add(ref took, things);
            if (things == 3) Interlocked.Increment(ref three);
            RobberFlags Did(string line) => (RobberFlags)int.Parse(line.Split(' ')[^1]) & (RobberFlags.Crouched | RobberFlags.Light);
            var moves = reports.Split('\n').Where(l => l.StartsWith("move ")).Select(Did).ToList();
            Assert.That(moves, Has.Some.EqualTo(Burglar.Sniffs));
            if (moves.Contains(Burglar.StuffsBasket)) Interlocked.Increment(ref stuffed);
            if (house.Cameras.Any(c => c.Smashable)) Interlocked.Increment(ref watched);
            // It has to be on a tape, or he's laughing at nobody.
            if (referee.Tapes.SelectMany(t => t.Frames).Any(f => f.SawRobber && f.Seen.Any(c => c.Entity == referee.Job.Me.Id && ((RobberFlags)c.State.State & Burglar.Laughs) == Burglar.Laughs))) Interlocked.Increment(ref laughs);
        });
        TestContext.Out.WriteLine($"{robbed} of {StandIns.All.Count()} houses robbed of {took} things, all three from {three}. He filled his basket in {stuffed}, and laughed on tape in {laughs} of {watched} with a camera inside");
        Assert.Multiple(() =>
        {
            Assert.That(three, Is.GreaterThan(robbed / 2));
            Assert.That(stuffed, Is.GreaterThan(2));
            Assert.That(laughs, Is.GreaterThan(2));
        });
    }

    [Test]
    public void KrampusLeavesCoalWhichComesUpInOneGo()
    {
        var house = StandIns.For(1);
        string text = HouseFile.Write(house);
        string left = Burglar.LeaveCoal(text, HouseFile.Read(text).Loot.Where(l => !l.InVault && l.Inside == null).Take(2))!;
        var after = HouseFile.Read(left);
        Assert.That((after.Coal.Count, after.Card.HasValue, HouseFile.Write(after)), Is.EqualTo((2, true, left)));
        after.Coal.Clear();
        after.Card = null;
        Assert.That(HouseFile.Write(after), Is.EqualTo(text), "swept up, it's the house it was");
        Assert.That(Burglar.LeaveCoal(text, []), Is.Null);
        Assert.That(() => HouseFile.Read(left + "coal 1 0 1\ncoal 2 0 2\n"), Throws.InstanceOf<FormatException>());
    }

    [Test]
    public void HisBasketCantBeBoughtOrSold()
    {
        var purse = new Purse { Vault = 5000 };
        Dictionary<string, int> none = [], one = new() { [Catalog.KrampusBasket] = 1 };
        Assert.That(purse.TryRebuild(none, one, out _), Is.False, "not without winning it");
        purse.Store(Catalog.KrampusBasket, 1);
        Assert.That((purse.TryRebuild(none, one, out int bill), bill, purse.Stored(Catalog.KrampusBasket)), Is.EqualTo((true, 0, 0)));
        Assert.That((purse.TryRebuild(one, none, out bill), bill, purse.Stored(Catalog.KrampusBasket)), Is.EqualTo((true, 0, 1)), "taken out, it goes back in storage");
        Assert.That((Shop.WorthOf(Catalog.KrampusBasket), purse.Vault), Is.EqualTo((0, 5000)));
    }

    /// <summary>One room, with a motion sensor that opens the floor just inside the door. None of it shows.</summary>
    static HouseLayout Hungry()
    {
        var house = new HouseLayout { Proved = true };
        for (int x = 3; x < 11; x++)
            for (int z = 3; z < 11; z++) house.Floors.Add(new Tile(x, z));
        for (int i = 3; i < 11; i++)
        {
            house.Edges.Add(new Edge(i, 3, true, i == 7 ? EdgeKind.FrontDoor : EdgeKind.Wall));
            foreach (var wall in new[] { new Edge(i, 11, true, EdgeKind.Wall), new Edge(3, i, false, EdgeKind.Wall), new Edge(11, i, false, EdgeKind.Wall) }) house.Edges.Add(wall);
        }
        var sensor = new Gear(GearKind.Sensor, new Tile(6, 10), 2);
        house.Gears.Add(sensor);
        house.Gears.Add(new Gear(GearKind.Breaker, new Tile(9, 10), 2));
        foreach (var t in house.Floors.Where(t => t.Z < 7))
        {
            house.Trapdoors.Add(t);
            house.Wires.Add(new Wire(sensor.Node, new Node(t, 0)));
        }
        Catalog.Find("coffee_table").Place(house, new System.Numerics.Vector3(7, 0, 9), 0);
        Catalog.Find("watch").Place(house, new System.Numerics.Vector3(7, 0.45f, 9), 0);
        house.Settle();
        return house;
    }

    [Test]
    public void ATrapHeCantSeeGetsHim()
    {
        for (int seed = 0; seed < 8; seed++)
        {
            var referee = new Referee(HouseFile.Read(HouseFile.Write(Hungry())), false, 23, "", 400);
            Burglar.Rob(Crook.Krampus, referee, seed);
            Assert.That((referee.Job.Outcome, referee.Job.Stolen.Count()), Is.EqualTo((Outcome.Died, 0)), $"{seed}: {referee.Job.CauseOfDeath} after {referee.Job.Time:0}s");
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void KrampusRobsARealHouse(bool trapped)
    {
        using var server = new TestServer(null, "--testBurglars", "true", "--testBurglar", "7", "--testHour", "23");
        var owner = server.Join("Owner");
        var house = trapped ? Hungry() : StandIns.For(1);
        owner.MoveIn(HouseFile.Write(house));
        owner.Need("POST", "/home", new { home = false });
        long Tapes() => (long)server.Sql("SELECT COUNT(*) FROM robberies WHERE owner = $0", owner.Id)[0][0];
        for (int i = 0; i < 120 && Tapes() == 0; i++) Thread.Sleep(250);
        Thread.Sleep(500); // what he leaves comes after the tape
        var tape = server.Sql("SELECT robber, outfit, outcome FROM robberies")[0];
        Assert.That((tape[0], tape[1], tape[2]), Is.EqualTo(((object)-7L, (object)Outfits.Krampus, (object)(trapped ? "Died" : "Escaped"))));
        var live = HouseFile.Read((string)server.Sql("SELECT live FROM houses WHERE account = $0", owner.Id)[0][0]);
        Assert.That((live.Coal.Count > 0, live.Card != null, live.Proved), Is.EqualTo((!trapped, !trapped, true)));
        string storage = (string)server.Sql("SELECT storage FROM money WHERE account = $0", owner.Id)[0][0];
        Assert.That(storage.Contains(Catalog.KrampusBasket), Is.EqualTo(trapped));
        if (trapped) Assert.That(owner.Ask("POST", "/money", new { what = "sell", id = Catalog.KrampusBasket, amount = 1 }).status, Is.EqualTo(400));
    }
}
