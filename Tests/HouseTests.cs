using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Houses survive being saved, and the ones that come with the game are ones a player could have built.</summary>
public sealed class HouseTests
{
    public static IEnumerable<TestCaseData> OurHouses()
    {
        for (int i = 0; i < StandIns.All.Count; i++) yield return new TestCaseData(StandIns.All[i]()).SetArgDisplayNames($"stand-in {i}");
        for (int i = 0; i < StandIns.All.Count; i++) yield return new TestCaseData(StandIns.Flipped(StandIns.All[i]())).SetArgDisplayNames($"stand-in {i} flipped");
        foreach (var (name, _, house) in StandIns.Starters) yield return new TestCaseData(house).SetArgDisplayNames("starter " + name);
        yield return new TestCaseData(StandIns.FirstJob()).SetArgDisplayNames("first job");
        yield return new TestCaseData(StandIns.Biggest()).SetArgDisplayNames("biggest");
        yield return new TestCaseData(Business.Grocery.Layout()).SetArgDisplayNames("grocery");
        yield return new TestCaseData(Business.Gas.Layout()).SetArgDisplayNames("gas station");
        foreach (var shop in Business.TheBanks.Skip(2)) yield return new TestCaseData(shop.Layout()).SetArgDisplayNames(shop.Id);
    }

    /// <summary>The bank's shops after the first two are checked the way somebody's own is, and that's where the clerk's rounds come from.</summary>
    [Test, NonParallelizable]
    public void TheBanksShopsWouldPassAsAnybodys()
    {
        var gone = new List<string>();
        StandIns.Dropped = what => gone.Add(what);
        try
        {
            foreach (var shop in Business.TheBanks.Skip(2))
            {
                var house = shop.Layout();
                Assert.That(shop.Trouble(house), Is.Null, shop.Id);
                Assert.That(shop.Shift?.Path, Is.Not.Null.And.Not.Empty, shop.Id);
                Assert.That(house.Cameras.Count(c => c.Smashable), Is.GreaterThanOrEqualTo(3), shop.Id);
                Assert.That(house.Loot.Any(l => l.Id == Catalog.OfficeSafe && shop.IsBack(l.Position)), shop.Id);
                Assert.That(shop.Outside.Any(o => o.model.StartsWith("sign_")), shop.Id);
            }
        }
        finally
        {
            StandIns.Dropped = null;
        }
        Assert.That(gone, Is.Empty);
    }

    /// <summary>No block has two of the same, and the ones that aren't built yet are groceries and gas stations till they are.</summary>
    [Test]
    public void EveryBlockHasADifferentPair()
    {
        var pairs = Enumerable.Range(0, 8).Select(b => (Business.On(b * Business.Block + 3)!, Business.On(b * Business.Block + 6)!)).ToList();
        Assert.That(pairs[0], Is.EqualTo((Business.Grocery, Business.Gas)));
        Assert.That(pairs.All(p => p.Item1.Id != p.Item2.Id));
        Assert.That(pairs.SelectMany(p => new[] { p.Item1.Id, p.Item2.Id }), Does.Contain("pawn").And.Contain("liquor").And.Contain("pharmacy").And.Contain("jeweler").And.Contain(Business.BankId));
        Assert.That(Business.ToOpen.Select(b => b.Id).ToList(), Has.Count.EqualTo(20).And.Unique);
        Assert.That(pairs.Take(Business.Blocks).SelectMany(p => new[] { p.Item1.Id, p.Item2.Id }), Does.Contain("hardware"), "the smallest street there is has somewhere to buy tools");
    }

    [TestCaseSource(nameof(OurHouses))]
    public void ComesBackTheSameFromAFile(HouseLayout house)
    {
        string text = HouseFile.Write(house);
        Assert.That(HouseFile.Write(HouseFile.Read(text)), Is.EqualTo(text));
        Assert.That(HouseFile.Write(HouseFile.Read(text.Replace("\n", "\r\n"))), Is.EqualTo(text), "with Windows line ends");
    }

    /// <summary>Ours never have to be proved, so nobody minds that there's no vault at the first job.</summary>
    [TestCaseSource(nameof(OurHouses))]
    public void HasNothingWrongWithIt(HouseLayout house) =>
        Assert.That(HouseRules.Problems(house).Where(p => !p.StartsWith("There's no vault")), Is.Empty);

    /// <summary>What none of our own houses have, so the files above wouldn't show it going missing.</summary>
    [Test]
    public void ADogIsSavedWithItsHouse()
    {
        var house = DemoHouse.Create();
        Catalog.Find(Dogs.House).Place(house, new Vector3(1.5f, 0, 1.5f), 0);
        house.Dog = new DogDef(Dogs.Coats[1].id, "Rex");
        var again = HouseFile.Read(HouseFile.Write(house));
        Assert.That((again.Dog?.Coat, again.Dog?.Name, again.DogHome?.Id), Is.EqualTo((Dogs.Coats[1].id, "Rex", Dogs.House)));
    }

    [Test]
    public void ACameraNeedsABreakerBox()
    {
        var house = DemoHouse.Create();
        Assert.That(house.Cameras.Any(c => c.Smashable));
        Assert.That(HouseRules.Refusal(house), Is.Null);
        house.Gears.RemoveAll(g => g.Kind == GearKind.Breaker);
        Assert.That(HouseRules.Refusal(house), Does.Contain("breaker box"));
        house.Cameras.RemoveAll(c => c.Smashable);
        Assert.That(HouseRules.Refusal(house), Is.Null, "the one by the front door doesn't");
    }

    /// <summary>A trap moved onto another that's wired to the same thing, and a floor laid over a pit, used to leave a house the server turned down from then on.</summary>
    [Test]
    public void AMoveCannotLeaveTheSameThingTwice()
    {
        var house = DemoHouse.Create();
        house.Settle();
        HouseRules.Tidy(house);
        var (wire, pit) = (house.Wires.First(), house.Floors.First(f => f.Y == 0 && !house.Stairs.Any(s => s.Tiles.Contains(f))));
        int wires = house.Wires.Count;
        house.Wires.Add(wire);
        Assert.That(HouseRules.Refusal(house), Does.Contain("two wires"));
        HouseRules.Tidy(house);
        Assert.That((HouseRules.Refusal(house), house.Wires.Count), Is.EqualTo(((string)null, wires)));
        house.Pits.Add(pit);
        Assert.That(HouseRules.Refusal(house), Is.Not.Null);
        HouseRules.Tidy(house);
        Assert.That(HouseRules.Refusal(house), Is.Null);
        Assert.That(house.Pits, Does.Contain(pit), "the pit was there first");
    }

    [Test]
    public void ABuilderIsToldBeforeTheServerSaysNo()
    {
        static HouseLayout With(int lamps)
        {
            var house = DemoHouse.Create();
            while (house.Furniture.Count + house.Loot.Count < lamps) house.Furniture.Add(new FurnitureDef { Id = house.Furniture[0].Id, Position = house.Furniture[0].Position, Yaw = house.Furniture[0].Yaw });
            return house;
        }
        Assert.That(HouseRules.Blocks(With(599), With(600)), Is.Null);
        Assert.That(HouseRules.Blocks(With(600), With(601)), Is.EqualTo("A house can only have 600 pieces of furniture and valuables"));
        Assert.That(HouseRules.Blocks(With(605), With(604)), Is.Null, "taking things out one at a time");

        var dark = DemoHouse.Create();
        dark.Gears.RemoveAll(g => g.Kind == GearKind.Breaker);
        Assert.That(HouseRules.Blocks(DemoHouse.Create(), dark), Does.Contain("breaker box"));
        Assert.That(HouseRules.Blocks(dark, dark), Is.Null, "a house from before the rule");
    }

    [Test]
    public void AStarterCanBeProvedAsItComes()
    {
        foreach (var (name, _, house) in StandIns.Starters) Assert.That(HouseRules.Problems(house), Is.Empty, name);
        // Without its front door that's the first thing it says, and everywhere it lights up for one is somewhere one works.
        foreach (var (name, _, house) in StandIns.Starters)
        {
            var door = house.Edges.Single(e => e.Kind == EdgeKind.FrontDoor);
            house.Edges.Remove(door);
            house.Edges.Add(new Edge(door.X, door.Z, door.AlongX, EdgeKind.Wall, door.Y));
            Assert.That(HouseRules.Problems(house)[0], Does.StartWith("There's no front door"), name);
            var spots = HouseRules.DoorSpots(house).ToList();
            Assert.That(spots.Any(s => s.SamePlace(door)), Is.True, name);
            foreach (var spot in spots)
            {
                house.Edges.Remove(spot);
                house.Edges.Add(new Edge(spot.X, spot.Z, spot.AlongX, EdgeKind.FrontDoor, spot.Y));
                Assert.That(house.TryGetFrontDoor(out _, out _), Is.True, $"{name}, {spot.Center}");
                house.Edges.RemoveAt(house.Edges.Count - 1);
                house.Edges.Add(spot);
            }
        }
    }

    [TestCaseSource(nameof(OurHouses))]
    public void CanBeBrokenInto(HouseLayout house)
    {
        var job = new BreakIn(house);
        for (int i = 0; i < 100; i++) job.MoveRobber(new Vector3(7, 0, -4.5f), 0, 0, 0, 0.1f);
        Assert.That(job.Over, Is.False, "standing at the van for ten seconds shouldn't end it");
        Assert.That(house.TryGetFrontDoor(out _, out _));
    }

    /// <summary>Walks the whole house from the van, through every door that opens and over anything that can be jumped, without stepping on a trigger.</summary>
    [TestCaseSource(nameof(OurHouses))]
    public void EverythingInItCanBeReached(HouseLayout house) => Assert.That(OutOfReach(house), Is.Empty);

    /// <summary>One of our burglars could live in any of these, with anything he's stolen.</summary>
    [TestCaseSource(nameof(OurHouses))]
    public void ThereIsRoomForWhatABurglarStole(HouseLayout house)
    {
        if (house.Business != null) return;
        string[] items = ["big_screen_tv", "watch", "painting_large", "stereo_system", "jewelry_box", "accordion", "tv_crt", "silverware"];
        string before = HouseFile.Write(house);
        var put = Stash.Put(house, items);
        Assert.That(put.Count(p => p != null), Is.GreaterThanOrEqualTo(6));
        var again = HouseFile.Read(before);
        Stash.Put(again, items);
        Assert.That(HouseFile.Write(again), Is.EqualTo(HouseFile.Write(house)), "everything's in the same place every time");
        var shown = Outside.Of(HouseFile.Read(HouseFile.Write(house))).Loot;
        Assert.That(put.Count(p => p != null && shown.Any(l => l.Id == p.Id && (l.Position - p.Position).Length() < 0.05f)), Is.GreaterThanOrEqualTo(4), "most of it shows from the street");
        Assert.That(OutOfReach(house), Is.Empty);
    }

    static List<string> OutOfReach(HouseLayout house)
    {
        house.Settle();
        var plan = new BreakIn(house);
        for (int i = 0; i < plan.Doors.Count; i++)
        {
            var state = plan.States[plan.Id(EntityKind.Door, i)];
            state.State = DoorState.Open;
            plan.Correct(EntityKind.Door, i, state);
        }
        var solids = new Solids(plan);
        var triggers = house.Plates.Concat(house.Tripwires.Select(t => t.Tile)).ToHashSet();
        var inTheWay = house.Furniture.Cast<Placed>().Concat(house.Loot.Where(l => l.Inside == null && !l.InVault))
            .Where(f => Catalog.Find(f.Id) is { } kind && !kind.Flat && !kind.OnWall && !kind.OnWindow && f.Position.Y % HouseLayout.StoryHeight < 0.2f)
            .Select(f => (at: f.Position, half: HouseRules.Footprint(f.Box, f.Yaw) / 2)).ToList();
        const float step = 0.25f;
        bool Blocked(Vector3 p) => inTheWay.Any(f => HouseLayout.StoryOf(p.Y + 0.1f) == HouseLayout.StoryOf(f.at.Y + 0.1f) && MathF.Abs(p.X - f.at.X) < f.half.X + 0.15f && MathF.Abs(p.Z - f.at.Z) < f.half.Z + 0.15f);
        (int, int, int) Key(Vector3 p) => ((int)MathF.Floor(p.X / step), (int)MathF.Floor(p.Z / step), (int)MathF.Round(p.Y));
        var start = new Vector3(MathF.Floor(house.Start.X / step) * step + step / 2, 0, MathF.Floor(house.Start.Z / step) * step + step / 2);
        var seen = new Dictionary<(int, int, int), Vector3> { [Key(start)] = start };
        var next = new Queue<Vector3>(seen.Values);
        while (next.TryDequeue(out var p))
            foreach (var way in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
                foreach (float far in new[] { step, 5 * step, 6 * step })
                {
                    var to = p + way * far;
                    if (to.X < -3 || to.Z < -6 || to.X > 19 || to.Z > 19 || Blocked(to) || solids.StopsWalking(p, to, -1)) continue;
                    to.Y = solids.Support(to);
                    if (MathF.Abs(to.Y - p.Y) > (far == step ? 0.4f : 0.05f) || to.Y > -0.5f && triggers.Contains(Tile.At(to + Vector3.UnitY * 0.1f))) continue;
                    if (seen.TryAdd(Key(to), to)) next.Enqueue(to);
                }
        bool Reached(Vector3 goal) => seen.Values.Any(p => HouseLayout.StoryOf(p.Y + 0.1f) == HouseLayout.StoryOf(goal.Y + 0.1f) && new Vector2(p.X - goal.X, p.Z - goal.Z).Length() < 1.5f &&
            !solids.StopsWalking(p, new Vector3(goal.X, p.Y, goal.Z), -1));
        return house.Loot.Where(l => l.Inside == null && !Reached(l.Position)).Select(l => $"{l.Id} at {l.Position}").ToList();
    }

    /// <summary>Ours play by the same rules as anybody, and never get stuck or take more than they should.</summary>
    [Test]
    public void OurBurglarsManageEveryHouse()
    {
        var wrong = new System.Collections.Concurrent.ConcurrentBag<string>();
        var messes = new System.Collections.Concurrent.ConcurrentBag<string>();
        var haul = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
        var houses = StandIns.All.SelectMany((kind, i) => new[] { ($"stand-in {i}", kind()), ($"stand-in {i} flipped", StandIns.Flipped(kind())) })
            .Concat(StandIns.Starters.Select(s => ("starter " + s.Item1, s.Item3))).Append(("first job", StandIns.FirstJob())).Append(("biggest", StandIns.Biggest()))
            .Select(h => (name: h.Item1, text: HouseFile.Write(h.Item2))).ToList();
        var runs = houses.SelectMany((h, i) => Crook.All.Select(w => (h.name, h.text, w, seed: i)));
        Parallel.ForEach(runs, TestServer.OnePerCore, run =>
        {
            var (name, text, who, seed) = run;
            var house = HouseFile.Read(text);
            house.VaultCash = 5000;
            house.Settle();
            var referee = new Referee(house, false, 23, who.Tools, 150);
            string reports = Burglar.Rob(who, referee, seed).Reports;
            var job = referee.Job;
            string said = $"{who.Name} in {name}: {job.Outcome} {job.CauseOfDeath} after {job.Time:0}s";
            if (!job.Over || job.CauseOfDeath == "Gave up") wrong.Add(said + ", and got stuck");
            if (referee.Refusals > 0) wrong.Add(said + ", and did something he couldn't have");
            if (job.Stolen.Count() > who.Takes || job.Stolen.Any(l => l.InVault || l.IsSafe)) wrong.Add($"{said}, and took {string.Join(", ", job.Stolen.Select(l => l.Name))}");
            if (who.Wants == Wants.TheTv && job.Stolen.Any(l => Appliance.Of(l.Id)?.IsTv != true)) wrong.Add(said + ", and took something that isn't a TV");
            if ((who.MessesAbout || who.Lingers) && Burglar.LeaveMess(text, job) is { } mess)
            {
                messes.Add(name);
                var after = HouseFile.Read(mess);
                if (HouseRules.Refusal(HouseFile.Read(text)) == null && HouseRules.Refusal(after) is { } refusal) wrong.Add($"{said}, and left it so that {refusal}");
                if (after.Loot.Count != HouseFile.Read(text).Loot.Count) wrong.Add(said + ", and things went missing from the mess");
                if (after.Proved != HouseFile.Read(text).Proved) wrong.Add(said + ", and the owner would have to prove it again");
            }
            if (who.IsMonster && Burglar.LeaveCoal(text, job.Stolen) is { } left)
            {
                var (was, after) = (HouseFile.Read(text), HouseFile.Read(left));
                if (HouseFile.WithoutLook(left) != HouseFile.WithoutLook(text) || after.Proved != was.Proved) wrong.Add(said + ", and the coal changed the house");
                if (after.Coal.Count != Math.Min(job.Stolen.Count(), HouseLayout.MostCoal) || after.Card == null) wrong.Add($"{said}, and left {after.Coal.Count} coal for {job.Stolen.Count()} things, {(after.Card == null ? "without" : "with")} a card");
            }
            if (job.Stolen.Any()) haul.AddOrUpdate(who.Name, 1, (_, n) => n + 1);
            // The reports are the recording, so they have to come out the same.
            var again = HouseFile.Read(text);
            again.VaultCash = 5000;
            again.Settle();
            var replay = new Referee(again, false, 23, who.Tools, 150);
            replay.Hear(reports, 10000);
            if (replay.Job.Outcome != job.Outcome || !replay.Job.Stolen.Select(l => l.Id).SequenceEqual(job.Stolen.Select(l => l.Id))) wrong.Add(said + ", and the recording comes out different");
        });
        Assert.That(wrong, Is.Empty);
        foreach (var who in Crook.All) Assert.That(haul.GetValueOrDefault(who.Name), Is.GreaterThan(10), who.Name);
        Assert.That(messes.Distinct().Count(), Is.GreaterThan(12));
    }

    [Test]
    public void ATrapOnlyWorksOnceOnEachOfThem()
    {
        int caught = 0;
        Parallel.ForEach(StandIns.All.SelectMany(make => new[] { Crook.All[0], Crook.All[3] }.Select(who => (make, who))), TestServer.OnePerCore, visit =>
            {
                var (make, who) = visit;
                string text = HouseFile.Write(make());
                (Burglar burglar, BreakIn job) Visit(IEnumerable<Tile> knows)
                {
                    var house = HouseFile.Read(text);
                    house.Settle();
                    var referee = new Referee(house, false, 23, who.Tools, 150);
                    return (Burglar.Rob(who, referee, 1, knows), referee.Job);
                }
                var (first, _) = Visit([]);
                var learned = first.Learned.ToList();
                if (learned.Count == 0) return;
                Interlocked.Increment(ref caught);
                var (second, _) = Visit(learned);
                Assert.That(second.Learned.Intersect(learned), Is.Empty, who.Name);
            });
        Assert.That(caught, Is.GreaterThan(3));
    }

    /// <summary>The game quietly takes out whatever doesn't fit, so a chair in a wall would never be seen again.</summary>
    [Test, NonParallelizable]
    public void NothingWasLeftOutOfOurHouses()
    {
        var gone = new List<string>();
        int at = 0;
        StandIns.Dropped = what => gone.Add($"house {at}: {what}");
        try
        {
            for (at = 0; at < StandIns.All.Count * 2; at++)
            {
                var house = StandIns.All[at / 2]();
                if (at % 2 == 1) StandIns.Flipped(house);
            }
        }
        finally
        {
            StandIns.Dropped = null;
        }
        Assert.That(gone, Is.Empty);
    }

    /// <summary>Somebody who's alone on a new server has four blocks of different houses to rob, and then the same ones again in the next square.</summary>
    [Test]
    public void NoTwoHousesOnTheStreetAreTheSame()
    {
        const int lots = Road.PerSquare * 2;
        for (int first = 0; first < Patrols.SideOf(0) * 2; first += lots)
        {
            var houses = Enumerable.Range(first, lots).Where(l => Business.On(l) == null).Select(l => HouseFile.Write(StandIns.For(l))).ToList();
            Assert.That(houses, Has.Count.EqualTo(24).And.Unique, $"from lot {first}");
        }
        foreach (var kind in StandIns.All) Assert.That(HouseFile.Write(StandIns.Flipped(StandIns.Flipped(kind()))).Split('\n').Where(l => l.StartsWith("floor")), Is.EquivalentTo(HouseFile.Write(kind()).Split('\n').Where(l => l.StartsWith("floor"))));
    }

    static IEnumerable<int> NewSquare => Enumerable.Range(Road.PerSquare * 2, Road.PerSquare * 2);

    [Test]
    public void EveryHouseInTheNewSquareCanBeRobbed()
    {
        foreach (int lot in NewSquare.Where(l => Business.On(l) == null))
        {
            var house = StandIns.For(lot);
            Assert.That(house.Loot, Is.Not.Empty, $"lot {lot}");
            Assert.That(OutOfReach(house), Is.Empty, $"lot {lot}");
        }
    }

    [Test]
    public void EveryShopInTheNewSquareOpens()
    {
        var shops = NewSquare.Where(l => Business.On(l) != null).ToList();
        Assert.That(shops.Select(l => Business.On(l).Id).ToList(), Has.Count.EqualTo(8).And.Unique);
        foreach (int lot in shops)
        {
            var job = new BreakIn(Business.On(lot).Layout(), living: false, shopping: true) { StartHour = 12 };
            job.WelcomeIn();
            job.StartShift();
            Assert.That(job.HasClerk, Business.On(lot).Name);
        }
    }

    [Test]
    public void ANewPlayerStillGetsTheFirstFreeLotAndTheNewSquareIsOpen()
    {
        using var server = new TestServer();
        var (first, second) = (server.Join("First"), server.Join("Second"));
        Assert.That((first.Lot, second.Lot), Is.EqualTo((0, 1)));
        int house = NewSquare.First(l => Business.On(l) == null), shop = NewSquare.First(l => Business.On(l) != null);
        first.Need("POST", $"/street/{house}/rob");
        server.Sql("UPDATE money SET bank = 10000000 WHERE account = $0", second.Id);
        second.Need("POST", "/shops/buy", new { lot = shop });
        Assert.That(first.Ask("POST", $"/street/{Road.PerSquare * 4}/rob").status, Is.EqualTo(400), "there's no third one");
        Assert.That(server.Join("Third").Lot, Is.EqualTo(2), "with a shop taken in the new square");
    }

    [Test]
    public void NobodyIsMovedByTheNewSquare()
    {
        using var server = new TestServer();
        var people = Enumerable.Range(0, 3).Select(i => server.Join($"Neighbor {i}")).ToList();
        foreach (var p in people) p.MoveIn(HouseFile.Write(StandIns.For(p.Lot)));
        server.Sql("UPDATE houses SET lot = 31 WHERE account = $0", people[2].Id); // the last lot there was
        server.Sql("UPDATE money SET bank = 1234 WHERE account = $0", people[1].Id);
        List<string> Rows() => new[] { "SELECT account, lot, house, live FROM houses ORDER BY account", "SELECT account, bank FROM money ORDER BY account" }.SelectMany(q => server.Sql(q)).Select(r => string.Join("|", r)).ToList();
        var before = Rows();
        server.Stop();
        server.Start();
        people[0].Need("GET", "/street");
        Assert.That(Rows(), Is.EqualTo(before));
        Assert.That(server.Join("Newcomer").Lot, Is.EqualTo(2));
    }

    [Test]
    public void WhatOurHousesAreWorth()
    {
        foreach (var kind in StandIns.All)
        {
            var house = kind();
            TestContext.Progress.WriteLine($"worth {kind.Method.Name,-10} ${house.Loot.Where(l => !l.InVault).Sum(l => l.Value),6}  {house.Loot.Count} things");
        }
    }

    /// <summary>Whatever somebody sends as a house, the server says no and carries on. It only expects these two kinds of trouble.</summary>
    [Test]
    public void RubbishIsTurnedDownAndNothingWorse()
    {
        var luck = new Random(7);
        var good = HouseFile.Write(DemoHouse.Create()).Split('\n');
        for (int n = 0; n < 3000; n++)
        {
            var lines = good.ToList();
            for (int k = 0; k < 3; k++)
            {
                int at = luck.Next(1, lines.Count);
                var words = lines[at].Split(' ');
                words[luck.Next(words.Length)] = luck.Next(7) switch { 0 => "", 1 => "NaN", 2 => "999999999999", 3 => "-1", 4 => "nonsense", 5 => "1e30", _ => "0" };
                lines[at] = string.Join(" ", luck.Next(5) == 0 ? words.Take(words.Length - 1) : words);
            }
            string text = string.Join("\n", lines);
            try
            {
                HouseRules.Refusal(HouseFile.Read(text));
            }
            catch (Exception e) when (e is FormatException or OverflowException)
            {
            }
            catch (Exception e)
            {
                Assert.Fail($"{e.GetType().Name}: {e.Message}\n{string.Join("\n", lines.Except(good))}\n{e.StackTrace}");
            }
        }
    }

    [Test]
    public void EverythingForSaleHasAPriceAndAName()
    {
        Assert.Multiple(() =>
        {
            foreach (var item in Catalog.All.Where(c => !Catalog.IsCash(c.Id)))
            {
                Assert.That(Shop.NameOf(item.Id), Is.Not.Empty, item.Id);
                Assert.That(Shop.PriceOf(item.Id), Is.GreaterThanOrEqualTo(0), item.Id);
                if (item.IsLoot) Assert.That(Shop.WorthOf(item.Id), Is.LessThanOrEqualTo(Shop.PriceOf(item.Id)), item.Id + " mustn't sell for more than it costs");
            }
            Assert.That(Catalog.All.Select(c => c.Id), Is.Unique);
        });
    }

    /// <summary>A poster as wide as the wall between two others used to go right into the corner.</summary>
    [Test]
    public void NothingHungUpEndsUpInTheNextWall()
    {
        var house = new HouseLayout();
        for (int x = 0; x < 4; x++) for (int z = 0; z < 4; z++) house.Floors.Add(new Tile(x, z));
        for (int i = 0; i < 4; i++)
        {
            house.Edges.AddRange(new[] { new Edge(i, 0, true, EdgeKind.Wall), new Edge(i, 4, true, i == 2 ? EdgeKind.Window : EdgeKind.Wall), new Edge(0, i, false, EdgeKind.Wall), new Edge(4, i, false, EdgeKind.Wall) });
        }
        house.Settle();
        (bool fits, Vector3 at) Hang(float x, float z, float yaw, float wide, params (Vector3, float)[] others)
        {
            var at = new Vector3(x, 1.5f, z);
            return (HouseRules.FitOnWall(house, ref at, yaw, wide, others), at);
        }
        void At((bool fits, Vector3 at) got, float x, float z)
        {
            Assert.That(got.fits);
            Assert.That(Vector3.Distance(got.at, new Vector3(x, 1.5f, z)), Is.LessThan(0.002f), got.at.ToString());
        }
        At(Hang(0.5f, 0.1f, 0, 1), 0.6f, 0.1f); // the snek poster, in either corner of every wall
        At(Hang(3.5f, 0.1f, 0, 1), 3.4f, 0.1f);
        At(Hang(0.1f, 0.5f, 90, 1), 0.1f, 0.6f);
        At(Hang(3.9f, 3.5f, 270, 1), 3.9f, 3.4f);
        At(Hang(1.5f, 0.1f, 0, 1), 1.5f, 0.1f); // it's fine where it is
        At(Hang(0.5f, 0.1f, 0, 3), 1.6f, 0.1f);
        At(Hang(1.5f, 3.9f, 180, 1.18f), 1.41f, 3.9f); // and not over the window
        Assert.That(Hang(3.5f, 3.9f, 180, 1).fits, Is.False, "there's a window on one side, and a wall on the other");
        At(Hang(1.5f, 0.1f, 0, 1, (new Vector3(0.6f, 1.5f, 0.1f), 1)), 1.6f, 0.1f); // next to another
        Assert.That(Hang(1.5f, 0.1f, 0, 1, (new Vector3(1.5f, 1.5f, 0.1f), 1)).fits, Is.False, "on top of another");
        house.Edges.Add(new Edge(2, 0, false, EdgeKind.Doorway));
        At(Hang(1.5f, 0.1f, 0, 1), 1.4f, 0.1f); // a wall in the middle of the room
        At(Hang(1.5f, -0.1f, 180, 1), 1.5f, -0.1f); // which isn't there on the outside

        Catalog.Find(Catalog.Snek).Place(house, new Vector3(0.5f, 1.5f, 0.1f), 0);
        HouseRules.Tidy(house);
        Assert.That(house.Furniture.Single(f => f.Id == Catalog.Snek).Position.X, Is.EqualTo(0.6f).Within(0.002f), "the ones that are up already, too");
        string once = HouseFile.Write(house);
        HouseRules.Tidy(house);
        Assert.That(HouseFile.Write(house), Is.EqualTo(once));
    }
}
