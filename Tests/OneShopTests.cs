using System.Globalization;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>One shop for everybody who's in it: buying, robbing, or minding it. (docs/plan-seamless.md, step 1)</summary>
public sealed class OneShopTests
{
    static readonly int Diner = Enumerable.Range(0, 60).First(i => Business.On(i)?.Id == "diner");

    static JsonElement At(Player p, int lot, string how, float x, float z)
    {
        var map = Road.OutOfLot(lot, x, z);
        var (along, left) = Road.From(map.X, map.Y);
        var van = Road.OutOfLot(lot, HouseLayout.Curb.X - 7 + 7 * (p.Id % 3), HouseLayout.Curb.Z); // each in a spot of their own
        var (vanAlong, vanLeft) = Road.From(van.X, van.Y);
        return p.Need("POST", "/street/here", new { how, time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = vanAlong, vanZ = vanLeft, vanYaw = 0 });
    }

    static Vector3 Door(HouseLayout house, float outside = 0.9f)
    {
        Assert.That(house.TryGetFrontDoor(out var door, out var outward));
        return new Vector3(door.Center.X + outward.X * outside, 0, door.Center.Z + outward.Z * outside);
    }

    /// <summary>In off the street, the way the game does it.</summary>
    static (JsonElement said, Body body) GoIn(Player p, int lot, Vector3 at, bool walkIn = true, string more = "")
    {
        At(p, lot, "foot", at.X, at.Z);
        var said = p.Need("POST", FormattableString.Invariant($"/street/{lot}/rob?walkin={(walkIn ? "true" : "false")}&x={at.X:0.###}&z={at.Z:0.###}&yaw=0{more}"));
        return (said, new Body(p, "/robbery/" + said.GetProperty("id").GetString(), new Vector3(said.GetProperty("startX").GetSingle(), said.GetProperty("startY").GetSingle(), said.GetProperty("startZ").GetSingle())));
    }

    /// <summary>A window they could put in from outside, and where they'd stand to do it.</summary>
    internal static (int window, Vector3 at) WindowOf(HouseLayout house)
    {
        var job = new BreakIn(house);
        for (int i = 0; i < job.Windows.Count; i++)
            foreach (var way in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
            {
                var at = job.Windows[i].Center + way * 0.8f;
                at.Y = 0;
                if (!house.IsInside(at) && !job.Windows[i].AlongX == (way.X != 0) && Referee.CanStartAt(job, at)) return (i, at);
            }
        Assert.Fail("no window to stand at");
        return default;
    }

    static string Tells(IEnumerable<string> said, string what) => said.LastOrDefault(l => l.StartsWith(what + " ") || l == what);

    static HouseLayout Shop(string kind, out int lot) => StandIns.For(lot = Enumerable.Range(0, 400).First(i => Business.On(i)?.Id == kind));

    /// <summary>The one on the server, with this many customers in it already.</summary>
    static (Referee first, List<Referee> more) Customers(HouseLayout house, int count, float hour = 12, float policeTake = 600)
    {
        house.WalkIn();
        var at = Door(house);
        var first = new Referee(house, false, hour, "", policeTake);
        first.ComeAsCustomer();
        first.Job.StartShift();
        var more = new List<Referee>();
        for (int i = 1; i < count; i++)
        {
            var next = new Referee(first, "", at, 0, true);
            next.ComeAsCustomer();
            more.Add(next);
        }
        return (first, more);
    }

    static string Still(Referee r)
    {
        r.Use();
        var at = r.Job.States[r.Job.Me.Id].Position;
        return FormattableString.Invariant($"move 0.1 {at.X} {at.Y} {at.Z} 0 0 0\n");
    }

    static void Wait(float seconds, params Referee[] who)
    {
        for (float t = 0; t < seconds; t += 0.1f)
            foreach (var r in who) r.Hear(Still(r), 1);
    }

    [Test]
    public void TwoShoppersShareOneShop()
    {
        using var server = new TestServer();
        var (andy, nick) = (server.Join("Andy"), server.Join("Nick"));
        var door = Door(StandIns.For(Diner));
        var (first, a) = GoIn(andy, Diner, door);
        Assert.That(first.GetProperty("customer").GetBoolean());
        a.Stay(0.3f);
        var (second, b) = GoIn(nick, Diner, door);
        Assert.That(second.GetProperty("customer").GetBoolean());
        Assert.That(second.GetProperty("time").GetSingle(), Is.Positive, "it's the one Andy's in, partway through");
        a.Stay(0.3f);
        b.Stay(0.3f);
        a.Stay(0.3f);
        Assert.That(Tells(a.Heard, "rival"), Is.Not.Null, "Andy sees Nick");
        Assert.That(Tells(b.Heard, "rival"), Is.Not.Null, "and Nick sees Andy");
        Assert.That(Tells(a.Heard, "wears"), Is.Not.Null.And.Not.Contain("burglar"), "in his own clothes");
        string clerk(Body x) => string.Join(' ', Tells(x.Send(), "keeper").Split(' ').Take(5));
        Assert.That(clerk(b), Is.EqualTo(clerk(a)), "with the same clerk");

        // One leaves, and it's still the same shop. Straight back in works too.
        nick.Need("DELETE", b.Path);
        a.Stay(0.3f);
        var (again, c) = GoIn(nick, Diner, door);
        Assert.That(again.GetProperty("time").GetSingle(), Is.GreaterThan(second.GetProperty("time").GetSingle()));
        c.Stay(0.3f);
    }

    /// <summary>What they'd lose by dying: what's in the bank, the vault, and on their belt.</summary>
    static string Worth(Player p)
    {
        var money = p.Need("GET", "/money");
        return $"{money.GetProperty("bank")} {money.GetProperty("vault")} {money.GetProperty("belt")}";
    }

    /// <summary>It shut between their game looking and the server hearing, and they'd let go of the door by then. (Door review)</summary>
    [Test]
    public void AShopThatShutsOnSomebodyLetsThemOff()
    {
        var shop = Shop("grocery", out int lot);
        var door = Door(shop);
        void Leaves(TestServer server, string name, bool walkIn, bool goesIn, bool free, string why)
        {
            var p = server.Join(name);
            server.Sql("UPDATE money SET bank = 5000 WHERE account = $0", p.Id);
            p.Need("GET", "/money");
            string before = Worth(p);
            var (said, body) = GoIn(p, lot, door, walkIn);
            Assert.That(said.GetProperty("customer").GetBoolean(), Is.False, "it's shut, so it's a job");
            if (goesIn) body.Stay(0.3f);
            Assert.That(p.Ask("DELETE", body.Path).status, Is.LessThan(300));
            Assert.That(Worth(p), free ? Is.EqualTo(before) : Is.Not.EqualTo(before), why);
            if (free) Assert.That(p.Ask("POST", FormattableString.Invariant($"/street/{lot}/rob?walkin=true&x={door.X:0.###}&z={door.Z:0.###}&yaw=0")).status, Is.EqualTo(400), "and not straight back for another look");
        }
        using (var server = new TestServer(null, "--testHour", "23.05"))
        {
            Leaves(server, "Shopper", walkIn: true, goesIn: false, free: true, "they only wanted some milk");
            Leaves(server, "Burglar", walkIn: false, goesIn: false, free: false, "they asked to rob it");
            Leaves(server, "Chancer", walkIn: true, goesIn: true, free: false, "they went in and had a go");
        }
        using (var server = new TestServer(null, "--testHour", "23.5")) Leaves(server, "Peeker", walkIn: true, goesIn: false, free: false, "it's been shut for ages, so that's only looking around");
    }

    [Test]
    public void AShopStaysOpenWhileItsRobbedAndNobodySellsAnything()
    {
        using var server = new TestServer();
        var (shopper, robber, late) = (server.Join("Shopper"), server.Join("Robber"), server.Join("Late"));
        var house = StandIns.For(Diner);
        var (window, by) = WindowOf(house);
        var (_, s) = GoIn(shopper, Diner, Door(house));
        s.Stay(0.3f);
        server.Sql("UPDATE money SET bank = 5000 WHERE account = $0", shopper.Id);
        string item = Toolbelt.SoldAt(Business.On(Diner)).First().Id;
        (int status, string text) Buy() => shopper.Ask("POST", "/money", new { what = "store", id = item, amount = 1, lot = Diner });
        long bank() => Convert.ToInt64(server.Sql("SELECT vault + bank FROM money WHERE account = $0", shopper.Id)[0][0]);
        long before = bank();
        Assert.That(Buy().status, Is.EqualTo(200), Buy().text);
        Assert.That(bank(), Is.LessThan(before));

        var (said, r) = GoIn(robber, Diner, by, walkIn: false);
        Assert.That(said.GetProperty("customer").GetBoolean(), Is.False, "that one came to rob it");
        r.Stay(0.3f);
        Assert.That(r.Send("window " + window).Any(l => l.StartsWith("back")), Is.False, "and does");
        for (int i = 0; i < 20 && Tells(s.Heard, "keeper")?.StartsWith("keeper 1") != true; i++)
        {
            r.Stay(0.3f);
            s.Stay(0.3f);
        }
        Assert.That(Tells(s.Heard, "keeper"), Does.StartWith("keeper 1"), "the shopper sees the clerk go for it");
        Assert.That(s.Heard, Has.None.StartsWith("over"), "and nobody throws them out");
        before = bank();
        var no = Buy();
        Assert.That((no.status, bank()), Is.EqualTo((400, before)), "a sale during a robbery takes no money");
        Assert.That(no.text, Does.Contain("not serving"));
        var (in_, l) = GoIn(late, Diner, Door(house));
        Assert.That(in_.GetProperty("customer").GetBoolean(), "anybody can still walk in");
        Assert.That(in_.GetProperty("scene").GetString(), Does.Contain($"{(int)EntityKind.Window} {window} "), "and sees what's been smashed");
        l.Stay(0.3f);
    }

    [Test]
    public void OnlyShoppingLeavesNothingBehind()
    {
        using var server = new TestServer();
        var who = server.Join("Shopper");
        server.Sql("UPDATE money SET belt = 'wire_cutters 1', insured_until = 0, fresh = 0 WHERE account = $0", who.Id);
        server.Sql("INSERT INTO cased VALUES ($0, $1, $2)", who.Id, Diner, new Casing(StandIns.For(Diner)).Subjects[0].Id);
        for (int i = 0; i < 2; i++)
        {
            var (_, body) = GoIn(who, Diner, Door(StandIns.For(Diner)));
            body.Stay(0.6f);
            who.Need("DELETE", body.Path);
        }
        foreach (string table in new[] { "robberies", "news_tapes" })
            Assert.That(server.Sql($"SELECT COUNT(*) FROM {table}")[0][0], Is.EqualTo(0L), table);
        Assert.That(server.Sql("SELECT COUNT(*) FROM cased WHERE account = $0", who.Id)[0][0], Is.EqualTo(1L), "their photos are still good");
        Assert.That(who.Need("GET", "/money").GetProperty("belt").GetString(), Does.Contain("wire_cutters"));
        Assert.That(who.Ask("POST", $"/street/{Diner}/rob").status, Is.EqualTo(200), "and they can come back to rob it");
    }

    [Test]
    public void AShoppersFirstCrimeMakesThemABurglar()
    {
        using var server = new TestServer();
        var who = server.Join("Shopper");
        server.Sql("INSERT INTO cased VALUES ($0, $1, $2)", who.Id, Diner, new Casing(StandIns.For(Diner)).Subjects[0].Id);
        var (window, by) = WindowOf(StandIns.For(Diner));
        var (said, body) = GoIn(who, Diner, by);
        Assert.That(said.GetProperty("customer").GetBoolean());
        body.Stay(0.3f);
        Assert.That(body.Heard, Has.None.StartsWith("customer 0"));
        Assert.That(At(who, Diner, "foot", by.X, by.Z).GetProperty("others").GetArrayLength(), Is.Zero);
        var heard = body.Send("window " + window);
        Assert.That(heard, Does.Contain("customer 0"));
        Assert.That(Tells(heard, "cased"), Is.Not.Null, "their photos count from now");
        who.Ask("DELETE", body.Path);
        Assert.That(server.Said, Does.Contain("NOW THEY'RE ROBBING IT"));
        Assert.That(server.Sql("SELECT COUNT(*) FROM cased WHERE account = $0", who.Id)[0][0], Is.EqualTo(0L), "and it was a robbery");
    }

    [Test]
    public void ThePoliceLeaveCustomersAlone()
    {
        var (first, more) = Customers(Shop("diner", out _), 2, policeTake: 20);
        var robber = new Referee(first, "", Door(first.Job.House), 0);
        var job = first.Job;
        robber.Use();
        job.Join(Vector3.Zero, 0, true); // somebody who's only in the way
        robber.Use();
        for (int i = 0; i < 1200 && !job.PoliceHere; i++)
        {
            if (job.PoliceAt == float.MaxValue && i == 0) Assert.That(job.TrySmashWindow(NearestWindow(job, robber)), "couldn't get at a window");
            foreach (var r in new[] { robber, first, more[0] }) r.Hear(Still(r), 1);
        }
        Assert.That(job.PoliceHere, "they never came");
        robber.Leave();
        first.Use();
        float nearest = float.MaxValue;
        for (int i = 0; i < 600; i++)
        {
            foreach (var r in new[] { first, more[0] }) r.Hear(Still(r), 1);
            foreach (var r in new[] { first, more[0] })
            {
                r.Use();
                Assert.That((job.Over, job.Me.Customer, job.Chasing), Is.EqualTo((false, true, false)), $"{i / 10f:0.0}s after");
            }
            for (int c = 0; c < job.CopsSent; c++)
                if (job.IsCopOut(c)) nearest = Math.Min(nearest, job.Robbers.Where(r => r.Customer && !r.Left).Min(r => Vector3.Distance(job.States[r.Id].Position, job.Cops[c].Position)));
        }
        Assert.That(nearest, Is.LessThan(4), "and they had a good look at them");
    }

    /// <summary>Puts them next to a window first.</summary>
    static int NearestWindow(BreakIn job, Referee who)
    {
        var (window, at) = WindowOf(job.House);
        job.States[job.Me.Id].Position = at;
        return window;
    }

    [Test]
    public void NothingInThereHurtsACustomer()
    {
        // Every kind of trap there is, one at a time, right where they're walking.
        foreach (var trap in new[] { "pit", "floor", "wire", "snare", "gas" })
        {
            var house = HouseFile.Read(ServerTests.House);
            foreach (var list in new System.Collections.IList[] { house.Pits, house.ElectricFloors, house.Tripwires, house.Snares, house.Trapdoors, house.Plates }) list.Clear();
            house.Dog = null;
            var spot = new Tile(9, 5);
            for (int x = 0; x < 40; x++)
                for (int z = 0; z < 40; z++)
                    if (house.IsInside(new Tile(x, z).Center) && house.IsInside(new Tile(x + 1, z).Center) && house.IsInside(new Tile(x, z + 1).Center)) spot = new Tile(x, z);
            if (trap == "pit") house.Pits.Add(spot);
            if (trap == "floor") house.ElectricFloors.Add(spot);
            if (trap == "snare") house.Snares.Add(spot);
            if (trap == "gas") house.Plates.Add(spot);
            var job = new BreakIn(house) { StartHour = 12, PoliceTake = 600 };
            job.ComeAsCustomer("Not yours.", true, true);
            for (int i = 0; i < 100; i++)
            {
                job.MoveRobber(spot.Center + new Vector3(0, trap == "pit" && i > 50 ? -2 : 0, 0), 0, 0, 0, 0.05f);
                Assert.That((job.Over, job.IsDown, job.Me.Customer), Is.EqualTo((false, false, true)), trap);
            }
            if (trap == "pit") Assert.That(job.States[job.Me.Id].Position.Y, Is.GreaterThan(-1), "lifted out of it");
        }
    }

    [Test]
    public void NobodyCanShoveACustomerOrTakeAnythingAsOneWhosBarred()
    {
        var (first, more) = Customers(Shop("diner", out _), 2);
        var job = first.Job;
        var robber = new Referee(first, "", job.States[job.Me.Id].Position + new Vector3(0.8f, 0, 0), -90);
        robber.Use();
        Assert.That(job.TryShove(), Is.False, "there's nobody in reach but customers");
        more[0].Use();
        more[0].ComeAsCustomer("That's your own shop.", true);
        int window = NearestWindow(job, more[0]);
        Assert.That(job.TrySmashWindow(window), Is.False);
        Assert.That((job.MayRob, job.WhyNotRob, job.Me.Customer), Is.EqualTo((false, "That's your own shop.", true)));
    }

    [Test]
    public void CustomersDontTakeBurglarsPlaces()
    {
        var house = Shop("diner", out _);
        var (first, more) = Customers(house, BreakIn.MostShoppers);
        var job = first.Job;
        Assert.That((job.HasRoomForCustomer, job.HasRoom), Is.EqualTo((false, true)), "a full shop still has room for a robbery");
        var at = Door(house);
        var burglars = Enumerable.Range(0, BreakIn.MostRobbers).Select(_ => new Referee(first, "", at, 0)).ToList();
        Assert.That((job.HasRoom, job.Burglars, job.Robbers.Count(r => !r.Left)), Is.EqualTo((false, 4, 16)));
        Assert.That(job.Robbers.Select(r => r.Id).Distinct().Count(), Is.EqualTo(16), "nobody shares a place");
        string told = more[0].Hear(Still(more[0]), 1);
        Assert.That(told, Does.Contain("full 1\n"));
        Assert.That(told.Split('\n').Where(l => l.StartsWith("rival ")).Select(l => l.Split(' ')[1]).Distinct().Count(), Is.EqualTo(15), "and everybody sees everybody");
        more[0].Use();
        Assert.That((job.MayRob, job.WhyNotRob), Is.EqualTo((false, "It's crowded enough in there.")), "the fifth one's told why");
        burglars[0].Leave();
        Assert.That(more[0].Hear(Still(more[0]), 1), Does.Contain("full 0\n"));
        more[0].Use();
        Assert.That(job.MayRob);
    }

    [Test]
    public void ACustomerOnTapeIsntTheNews()
    {
        var (first, more) = Customers(Shop("diner", out _), 3);
        Wait(3, first, more[0], more[1]);
        Assert.That(first.Tapes.SelectMany(t => t.Frames).Any(f => f.SawRobber), Is.False);
        first.Use();
        Assert.That(((RobberFlags)first.Job.States[more[0].Job.Robbers[more[0].Robber].Id].State & RobberFlags.Shopping) != 0, "a tape says who was only shopping");
        float now = 0;
        for (int i = 0; i < 400; i++)
        {
            first.Use();
            var job = first.Job;
            var at = job.States[job.Me.Id].Position;
            first.Hear(FormattableString.Invariant($"move 0.1 {at.X} {at.Y} {at.Z} {i * 7 % 360} 0 0\n"), 1); // looking around, so there's something to film
            now = job.Time;
        }
        Assert.That(first.Tapes.Max(t => t.Frames.Count(f => f.Time < now - Referee.KeepsTape - 11)), Is.LessThanOrEqualTo(1), "nobody keeps hours of people buying milk");
        // Written and read back, with people past where the old tapes' numbers ended.
        var tapes = Tape.Read(Tape.Write(first.Tapes));
        Assert.That(tapes.Sum(t => t.Frames.Count), Is.EqualTo(first.Tapes.Sum(t => t.Frames.Count)));
    }

    [Test]
    public void OldTapesStillPlay()
    {
        // What each number means on a tape can't ever change, or everybody's old tapes show the wrong things moving.
        foreach (var house in new[] { DemoHouse.Create(), HouseFile.Read(ServerTests.House), StandIns.For(Diner) })
        {
            var job = new BreakIn(house);
            int extra = BreakIn.MostPeople - BreakIn.MostRobbers;
            Assert.That(job.Entities.Skip(job.Entities.Length - extra).All(e => e.Kind == EntityKind.Robber && e.Index >= BreakIn.MostRobbers), "the new ones are all at the end");
            var before = job.Entities.Take(job.Entities.Length - extra).ToList();
            Assert.That(before.Where(e => e.Kind == EntityKind.Robber).Select(e => e.Index), Is.EqualTo(Enumerable.Range(0, BreakIn.MostRobbers)));
            Assert.That(before[0].Kind, Is.EqualTo(EntityKind.Robber));
            Assert.That(before.Last().Kind, Is.EqualTo(EntityKind.AlarmWire).Or.EqualTo(EntityKind.PhoneLine).Or.EqualTo(EntityKind.Robber)); // not every house has a line to cut
        }
    }

    [Test]
    public void EveryKindOfShopCanBeSharedAndRobbed()
    {
        int seen = 0;
        foreach (var kind in Business.TheBanks.Select(b => b.Id).Distinct())
        {
            if (Enumerable.Range(0, 400).FirstOrDefault(i => Business.On(i)?.Id == kind, -1) is var lot && lot < 0) continue;
            seen++;
            var (first, more) = Customers(StandIns.For(lot), 2);
            var job = first.Job;
            Wait(5, first, more[0]);
            Assert.That((job.Over, job.ClerkKnows, job.Robbed, job.HasCalled), Is.EqualTo((false, false, false, false)), $"{kind}: nobody minds a customer");
            more[0].Use();
            int window = NearestWindow(job, more[0]);
            Assert.That(job.TrySmashWindow(window), $"{kind}: it can be robbed");
            Assert.That((job.Me.Customer, job.Burglars, job.Robbed), Is.EqualTo((false, 1, true)), kind);
            Assert.That(more[0].Hear(Still(more[0]), 1), Does.Contain("customer 0\n"), kind);
            Wait(5, first, more[0]);
            first.Use();
            Assert.That((job.Me.Customer, job.Over), Is.EqualTo((true, false)), $"{kind}: and the other one's still only shopping");
        }
        Assert.That(seen, Is.GreaterThan(10));
    }

    [Test]
    public void ItsAnOrdinaryDayAgainOnceTheRobberysOver()
    {
        var (first, more) = Customers(Shop("diner", out _), 2);
        var job = first.Job;
        var robber = new Referee(first, "", Door(job.House), 0);
        robber.Use();
        Assert.That(job.TrySmashWindow(NearestWindow(job, robber)));
        Wait(3, robber, first, more[0]);
        Assert.That(job.Robbed);
        robber.Leave();
        bool calm = false;
        for (int i = 0; i < 12000 && !calm; i++)
        {
            Wait(0.1f, first, more[0]);
            first.Use();
            calm = job.TryCalm();
        }
        Assert.That(calm, "it settles down in the end");
        Assert.That((job.Robbed, job.ClerkKnows, job.HasCalled, job.PoliceHere), Is.EqualTo((false, false, false, false)));
        Assert.That(first.Hear(Still(first), 1), Does.Contain("calm\n"));
        Assert.That(more[0].Hear(Still(more[0]), 1), Does.Contain("calm\n"));
        // And it can all happen again.
        more[0].Use();
        Assert.That(job.MayRob);
    }

    [Test]
    public void AGameFollowsTheServersClerkAndTurnsWhenItsTold()
    {
        var house = Shop("diner", out _);
        house.WalkIn();
        var game = new BreakIn(HouseFile.Read(HouseFile.Write(house))) { StartHour = 12 };
        game.StartShift();
        game.ComeAsCustomer();
        Assert.That(game.ClerkServes);
        game.MoveRobber(Door(house), 0, 0, 0, 0.1f);
        var (first, _) = Customers(Shop("diner", out _), 1);
        Wait(2, first);
        var told = Tells(first.Hear(Still(first), 1).Split('\n'), "keeper").Split(' ');
        game.HearClerk(told);
        for (int i = 0; i < 100; i++)
        {
            game.MoveRobber(Door(house), 0, 0, 0, 0.05f);
            if (i % 10 == 0) game.HearClerk(told);
        }
        Assert.That(Vector3.Distance(game.Other.Position, StateText.Read(told, 5).Position), Is.LessThan(0.1f));
        (told[1], told[2]) = ("1", "1");
        game.HearClerk(told);
        Assert.That((game.ClerkServes, game.Me.Customer), Is.EqualTo((false, true)));
        game.HearClerk(["keeper", "gone"]);
        Assert.That((game.HasClerk, game.ClerkServes), Is.EqualTo((false, false)));
        game.HearCustomer(false);
        Assert.That((game.Me.Customer, game.Robbed), Is.EqualTo((false, true)));
    }

    static (Player owner, Player robber, HouseLayout shop) Owned(TestServer server, int lot)
    {
        var (owner, robber) = (server.Join("Owner"), server.Join("Robber"));
        server.Sql("UPDATE money SET bank = 10000000 WHERE account = $0", owner.Id);
        owner.Need("POST", "/shops/buy", new { lot });
        return (owner, robber, StandIns.For(lot));
    }

    [Test]
    public void BeingInYourOwnShopDoesntSaveIt()
    {
        using var server = new TestServer(null, "--testHour", "23");
        const int lot = 3;
        var (owner, robber, shop) = Owned(server, lot);
        var door = Door(shop);
        At(owner, lot, "foot", door.X, door.Z);
        owner.Need("POST", "/shops/in");
        owner.Need("POST", "/home?shop=true", new { home = true });
        var (said, o) = GoIn(owner, lot, door);
        Assert.That((said.GetProperty("customer").GetBoolean(), said.GetProperty("key").GetBoolean(), said.GetProperty("barred").GetString()), Is.EqualTo((true, true, "That's your own shop.")), "at any hour");
        o.Stay(0.3f);
        owner.Need("POST", "/home?shop=true", new { home = true });
        o.Stay(0.3f);
        Assert.That(o.Heard, Has.None.StartsWith("over"), "saying they're there doesn't put them out");
        var (window, by) = WindowOf(HouseFile.Read(said.GetProperty("house").GetString()));
        var (job, r) = GoIn(robber, lot, by, walkIn: false);
        Assert.That(job.GetProperty("customer").GetBoolean(), Is.False);
        r.Stay(0.3f);
        var smashed = r.Send("window " + window);
        Assert.That(smashed.Any(l => l.StartsWith("back")), Is.False, string.Join("\n", smashed));
        o.Stay(0.3f);
        Assert.That(Tells(o.Heard, "their"), Does.StartWith($"their {(int)EntityKind.Window} {window} "), "the owner sees it happen");
        Assert.That(o.Heard, Has.None.StartsWith("over"));
        Assert.That(owner.Ask("DELETE", o.Path).status, Is.LessThan(300));
        r.Stay(0.3f);
        Assert.That(r.Heard, Has.None.StartsWith("over"), "and it goes on without them");
    }

    [Test]
    public void AVisitorIsStillThereWhenSomebodyBreaksIn()
    {
        using var server = new TestServer();
        var (robber, amy, ben) = (server.Join("Robber"), server.Join("Amy"), server.Join("Ben"));
        ben.MoveIn(HouseFile.Write(DemoHouse.Create()));
        foreach (var p in new[] { robber, amy, ben }) p.IsAt("foot");
        var door = Door(DemoHouse.Create());
        At(amy, ben.Lot, "foot", door.X, door.Z);
        At(ben, ben.Lot, "foot", door.X + 1, door.Z);
        int key = At(robber, ben.Lot, "foot", door.X + 2, door.Z).GetProperty("others").EnumerateArray().Single(o => o.GetProperty("name").GetString()?.StartsWith("Amy#") == true).GetProperty("key").GetInt32();
        ben.Need("POST", "/crew/invite", new { key });
        amy.Need("POST", "/crew/answer", new { yes = true });
        At(ben, ben.Lot, "foot", 200, -20);
        At(amy, ben.Lot, "foot", door.X, door.Z);
        amy.Need("POST", "/visit", new { lot = ben.Lot });
        var inside = Door(DemoHouse.Create(), -1.5f);
        JsonElement Amy() => At(amy, ben.Lot, "home", inside.X, inside.Z);
        Assert.That(Amy().GetProperty("visit").TryGetProperty("robbed", out _), Is.False);

        var r = robber.Rob(ben);
        r.Stay(0.3f);
        var told = Amy().GetProperty("visit");
        Assert.That((told.GetProperty("on").GetBoolean(), told.GetProperty("robbed").GetBoolean()), Is.EqualTo((true, true)), "nobody puts her out");
        var said = amy.Need("POST", FormattableString.Invariant($"/street/{ben.Lot}/rob?guest=true&x={inside.X}&y=0&z={inside.Z}&yaw=0"));
        Assert.That((said.GetProperty("customer").GetBoolean(), said.GetProperty("placed").GetBoolean(), said.GetProperty("barred").GetString()), Is.EqualTo((true, true, "That's a crewmate's house.")), "she's in there with him, right where she was");
        var a = new Body(amy, "/robbery/" + said.GetProperty("id").GetString(), inside);
        a.Stay(0.3f);
        r.Stay(0.3f);
        a.Stay(0.3f);
        Assert.That(Tells(a.Heard, "rival"), Is.Not.Null);
        Assert.That(Tells(r.Heard, "rival"), Is.Not.Null);

        // He's off, it's quiet again, and she goes back to visiting without going to the door.
        robber.Ask("DELETE", r.Path);
        a.Stay(0.3f);
        Assert.That(a.Heard, Has.None.StartsWith("over"));
        amy.Need("DELETE", a.Path);
        At(amy, ben.Lot, "home", inside.X, inside.Z);
        var (status, text) = amy.Ask("POST", "/visit", new { lot = ben.Lot });
        Assert.That(status, Is.EqualTo(200), text);
        Assert.That(robber.Ask("POST", $"/street/{ben.Lot}/rob?guest=true").status, Is.EqualTo(400), "nobody else can say they were visiting");
    }
}
