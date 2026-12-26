using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Crewmates going in each other's houses (docs/plan-crews.md).</summary>
public sealed class VisitTests
{
    static JsonElement Here(Player p, string how, float x = 0, float z = 0) => p.Need("POST", "/street/here",
        new { how, time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x, y = 0, z, yaw = 0, pitch = 0, flags = 0, vanX = 0, vanZ = 0, vanYaw = 0 });

    static JsonElement AtDoor(Player p, Player owner, string how = "foot", float inward = -1.2f)
    {
        DemoHouse.Create().TryGetFrontDoor(out var door, out var outward);
        var at = Road.OutOfLot(owner.Lot, door.Center.X - outward.X * inward, door.Center.Z - outward.Z * inward);
        var (along, left) = Road.From(at.X, at.Y);
        return Here(p, how, along, left);
    }

    static (int status, string text) Visit(Player p, Player owner)
    {
        AtDoor(p, owner);
        return p.Ask("POST", "/visit", new { lot = owner.Lot });
    }

    /// <summary>Boss runs the server, Amy and Ben are a crew, and Ben has a house.</summary>
    static (Player boss, Player amy, Player ben) Crew(TestServer server, HouseLayout house = null)
    {
        var (boss, amy, ben) = (server.Join("Boss"), server.Join("Amy"), server.Join("Ben"));
        foreach (var p in new[] { boss, amy, ben }) Here(p, "foot");
        ben.MoveIn(HouseFile.Write(house ?? DemoHouse.Create()));
        Team(boss, amy, ben);
        return (boss, amy, ben);
    }

    /// <summary>The demo house has nothing but doorways inside, so this one gets a door hung in the first.</summary>
    static HouseLayout WithADoor()
    {
        var house = DemoHouse.Create();
        int at = house.Edges.FindIndex(e => e.Kind == EdgeKind.Doorway);
        house.Edges[at] = new Edge(house.Edges[at].X, house.Edges[at].Z, house.Edges[at].AlongX, EdgeKind.Door);
        return house;
    }

    static void Team(Player boss, Player amy, Player ben)
    {
        int key = Here(boss, "foot").GetProperty("others").EnumerateArray().Single(o => o.GetProperty("name").GetString()?.StartsWith("Ben#") == true).GetProperty("key").GetInt32();
        amy.Need("POST", "/crew/invite", new { key });
        ben.Need("POST", "/crew/answer", new { yes = true });
    }

    static bool IsPutOut(JsonElement here) => here.GetProperty("visit") is { ValueKind: JsonValueKind.Object } v && !v.GetProperty("on").GetBoolean();

    [Test]
    public void ACrewmateCanGoInWhileTheOwnersOutAndItIsntARobbery()
    {
        using var server = new TestServer();
        var (_, amy, ben) = Crew(server);
        var (status, text) = Visit(amy, ben);
        Assert.That(status, Is.EqualTo(200), text);
        var house = HouseFile.Read(JsonDocument.Parse(text).RootElement.GetProperty("house").GetString());
        Assert.That(house.TryGetFrontDoor(out _, out _));
        Assert.That(house.Loot.Any(l => l.Inside != null), Is.False, "nobody's told what's hidden where");

        AtDoor(amy, ben, "home", 1);
        var seen = Here(ben, "foot").GetProperty("crew")[0];
        Assert.That(seen.GetProperty("how").GetString(), Is.EqualTo("home"), "and she's seen walking around in there");
        Assert.That(seen.GetProperty("lives").GetInt32(), Is.EqualTo(amy.Lot + 1));
        Assert.That(server.Sql("SELECT COUNT(*) FROM robberies")[0][0], Is.EqualTo(0L));
        Assert.That(ben.Need("POST", "/home", new { home = true }).GetProperty("burglar").GetBoolean(), Is.False);

        amy.Need("DELETE", "/visit");
        Assert.That(IsPutOut(AtDoor(amy, ben)), Is.False, "she left by herself");
        Assert.That(amy.Ask("POST", "/visit/thing", new { key = "x", state = 1 }).status, Is.EqualTo(400));
    }

    [Test]
    public void NobodyElseCanGoInAndOnlyFromTheDoor()
    {
        using var server = new TestServer();
        var (boss, amy, ben) = Crew(server);
        Assert.That(Visit(boss, ben).status, Is.EqualTo(400), "not in the crew, even if they run the server");
        Assert.That(Visit(ben, ben).status, Is.EqualTo(400), "their own house is a different thing");
        Here(amy, "foot", 0, 0);
        DemoHouse.Create().TryGetFrontDoor(out var door, out _);
        var far = Road.OutOfLot(ben.Lot, door.Center.X, door.Center.Z - 40);
        var (along, left) = Road.From(far.X, far.Y);
        Here(amy, "foot", along, left);
        Assert.That(amy.Ask("POST", "/visit", new { lot = ben.Lot }), Is.EqualTo((400, "\"You have to be at the door.\"")));
        Assert.That(amy.Ask("POST", $"/street/{ben.Lot}/rob").status, Is.EqualTo(400), "and there's still no robbing it");
    }

    [Test]
    public void SomebodyWhoStopsBeingACrewmateIsPutOutAndWaitsAnHourToRobIt()
    {
        using var server = new TestServer();
        var (boss, amy, ben) = Crew(server);
        Assert.That(Visit(amy, ben).status, Is.EqualTo(200));
        AtDoor(amy, ben, "home", 1);
        amy.Need("POST", "/crew/leave");
        Assert.That(IsPutOut(AtDoor(amy, ben, "home", 1)));
        Assert.That(Visit(amy, ben).status, Is.EqualTo(400));
        var (status, text) = amy.Ask("POST", $"/street/{ben.Lot}/rob");
        Assert.That((status, text), Is.EqualTo((400, "\"You were just in there as a friend. Give it 60 min.\"")));

        // Going back in the crew for a moment doesn't get them out of it, and neither does it start again.
        server.Sql("UPDATE guests SET parted = parted - 1800");
        Team(boss, amy, ben);
        amy.Need("POST", "/crew/leave");
        Assert.That(amy.Ask("POST", $"/street/{ben.Lot}/rob").text, Does.Contain("Give it 30 min."));

        server.Sql("UPDATE guests SET parted = parted - 1801");
        amy.Need("POST", $"/street/{ben.Lot}/rob");
    }

    [Test]
    public void ACrewmateWhoNeverWentInCanRobThemAsSoonAsTheyLeave()
    {
        using var server = new TestServer();
        var (_, amy, ben) = Crew(server);
        amy.Need("POST", "/crew/leave");
        amy.Need("POST", $"/street/{ben.Lot}/rob");
    }

    [Test]
    public void ABurglarDoesntPutVisitorsOut() // docs/plan-seamless.md, step 1
    {
        using var server = new TestServer();
        var (boss, amy, ben) = Crew(server);
        Assert.That(Visit(amy, ben).status, Is.EqualTo(200));
        AtDoor(amy, ben, "home", 1);
        boss.Need("POST", $"/street/{ben.Lot}/rob");
        var here = AtDoor(amy, ben, "home", 1);
        Assert.That(IsPutOut(here), Is.False);
        Assert.That(here.GetProperty("visit").GetProperty("robbed").GetBoolean(), "she's told, so her game can put her in there with him");
    }

    [Test]
    public void WhatEitherOfThemOpensOrTurnsOnTheOtherSees()
    {
        using var server = new TestServer();
        var plan = WithADoor();
        var (_, amy, ben) = Crew(server, plan);
        ben.Need("POST", "/home", new { home = true });
        var job = new BreakIn(plan, living: true);
        int inner = job.Doors.FindIndex(d => d.Kind == EdgeKind.Door), front = job.Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor);
        string KeyOf(int d) => Leftovers.KeyOf(EntityKind.Door, job.States[job.Id(EntityKind.Door, d)]);
        var lamp = plan.Appliances.First(a => Appliance.Of(a.Id) is { } kind && kind.CanBe(Appliance.On) && (kind.AtFirst & Appliance.On) == 0);
        Assert.That(ben.Ask("POST", "/visit/thing", new { key = KeyOf(inner), state = 1 }).status, Is.EqualTo(400), "nobody's there to see it");

        Assert.That(Visit(amy, ben).status, Is.EqualTo(200));
        ben.Need("POST", "/visit/thing", new { key = KeyOf(inner), state = DoorState.Open });
        amy.Need("POST", "/visit/thing", new { key = Appliance.NameOf(lamp), state = Appliance.On });
        foreach (var here in new[] { AtDoor(amy, ben, "home", 1), AtDoor(ben, ben, "home", 1) })
        {
            var things = here.GetProperty("visit").GetProperty("things").EnumerateArray().ToDictionary(t => t.GetProperty("key").GetString(), t => t.GetProperty("state").GetInt32());
            Assert.That(things, Is.EquivalentTo(new Dictionary<string, int> { [KeyOf(inner)] = DoorState.Open, [Appliance.NameOf(lamp)] = Appliance.On }));
        }
        var kept = HouseFile.Read((string)server.Sql("SELECT house FROM houses WHERE account = $0", ben.Id)[0][0]);
        Assert.That(kept.Appliances.First(a => Appliance.NameOf(a) == Appliance.NameOf(lamp)).Left, Is.EqualTo(Appliance.On), "it stays on once she's gone");

        Assert.That(amy.Ask("POST", "/visit/thing", new { key = KeyOf(front), state = 1 }).status, Is.EqualTo(400), "the front door's the owner's to leave open");
        Assert.That(amy.Ask("POST", "/visit/thing", new { key = KeyOf(inner), state = DoorState.Smashed }).status, Is.EqualTo(400));
        // The rest of the house is only for whoever lives there. Amy's own is all these would touch.
        Assert.That(amy.Ask("POST", "/front", new { what = "panel", on = true }).status, Is.EqualTo(400));
        Assert.That(amy.Ask("POST", "/repair", new { key = "Window:0.0,0.0,0.0" }).status, Is.EqualTo(400));
    }

    [Test]
    public void NothingInTheHouseGoesOffForAVisitor()
    {
        var plan = DemoHouse.Create();
        var job = new BreakIn(plan, shopping: true);
        job.WelcomeIn();
        var built = (EntityState[])job.States.Clone();
        foreach (var tile in plan.Plates.Concat(plan.Pits).Concat(plan.ElectricFloors).Concat(plan.Tripwires.Select(t => t.Tile)).Concat(plan.Snares).Concat(plan.Trapdoors).Concat(plan.Floors))
            for (int i = 0; i < 5; i++) job.MoveRobber(tile.Center, 0, 0, RobberFlags.None, 0.2f);
        Assert.That(job.Over || job.IsDown, Is.False);
        foreach (var (kind, index, id) in job.Everything())
            if (kind is EntityKind.Plate or EntityKind.ElectricFloor or EntityKind.Tripwire or EntityKind.Trapdoor or EntityKind.Snare or EntityKind.Gear or EntityKind.Hanging)
                Assert.That(job.States[id].State, Is.EqualTo(built[id].State), $"{kind} {index}");
        Assert.That(Enumerable.Range(0, plan.Pits.Count).All(i => job.IsPlanked(EntityKind.Pit, i)), "and the pits are boarded over");
        Assert.That(Enumerable.Range(0, job.Doors.Count).Any(job.IsLocked), Is.False);
        Assert.That(plan.Loot.Where((_, i) => job.CanTake(i)), Is.Empty);
    }

    static JsonElement InHouse(Player p, Player owner, string dog, string near)
    {
        var at = Road.OutOfLot(owner.Lot, 8, 8);
        var (along, left) = Road.From(at.X, at.Y);
        return p.Need("POST", "/street/here", new { how = "home", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = 0, vanZ = 0, vanYaw = 0, dog, near }).GetProperty("visit");
    }

    [Test]
    public void OneGameRunsTheDogForEverybodyInThere()
    {
        const string amys = "0 1 0 1 4 0 4 90 0 1", bens = "1 2 0 2 6 0 6 45 0 2";
        using var server = new TestServer();
        var (_, amy, ben) = Crew(server);
        Assert.That(Visit(amy, ben).status, Is.EqualTo(200));

        var hers = InHouse(amy, ben, amys, "0 5 0 5");
        Assert.That(hers.GetProperty("lead").GetBoolean(), "there's nobody else to");
        Assert.That(hers.GetProperty("dog").GetString(), Is.Null);

        Thread.Sleep(1200);
        // Ben gets home. He's told what it's doing first, and then it's his.
        ben.Need("POST", "/home", new { home = true });
        var his = InHouse(ben, ben, bens, "0 7 0 7");
        Assert.That((his.GetProperty("lead").GetBoolean(), his.GetProperty("dog").GetString()), Is.EqualTo((false, amys)));
        Thread.Sleep(1200);
        InHouse(amy, ben, amys, "2 5 0 5.5");
        his = InHouse(ben, ben, bens, "0 7 0 7");
        Assert.That(his.GetProperty("lead").GetBoolean());
        var other = his.GetProperty("others").EnumerateArray().Single();
        Assert.That((other.GetProperty("pets").GetInt32(), other.GetProperty("z").GetSingle()), Is.EqualTo((2, 5.5f)));
        hers = InHouse(amy, ben, amys, "2 5 0 5.5");
        Assert.That((hers.GetProperty("lead").GetBoolean(), hers.GetProperty("dog").GetString()), Is.EqualTo((false, bens)));

        // Nonsense isn't passed on, and a game that's stopped saying loses it.
        foreach (string bad in new[] { "99 2 0 2 6 0 6 45 0 2", "1 2 0 2 NaN 0 6 45 0 2", "1 2 0 2 1e9 0 6 45 0 2", "hello", null })
        {
            InHouse(ben, ben, bad, "0 7 0 7");
            Assert.That(InHouse(amy, ben, amys, "2 5 0 5.5").GetProperty("dog").GetString(), Is.EqualTo(bens), bad);
        }
        Thread.Sleep(3100);
        InHouse(ben, ben, null, "0 7 0 7");
        Assert.That(InHouse(amy, ben, amys, "2 5 0 5.5").GetProperty("lead").GetBoolean(), "his has stopped");
    }

    [TestCase(Dogs.Bed), TestCase(Dogs.House)]
    public void TheDogsInTheSamePlaceInBothGames(string home)
    {
        var plans = Enumerable.Range(0, 240).Select(StandIns.For).Where(h => h.DogHome?.Id == home && BreakIn.RoundOf(h).Legs.Count > 0).Take(4).ToList();
        Assert.That(plans, Is.Not.Empty);
        foreach (var plan in plans)
        {
            // The same as the games do it: ten times a second, and a while on the way.
            var owner = new BreakIn(HouseFile.Read(HouseFile.Write(plan)), living: true) { StartHour = 9 };
            var guest = new BreakIn(HouseFile.Read(HouseFile.Write(plan)), shopping: true) { StartHour = 15 };
            guest.WelcomeIn();
            plan.TryGetFrontDoor(out var door, out var outward);
            var (inside, outside) = (door.Center - outward * 1.5f, door.Center + outward);
            var sent = new Queue<(float at, string text)>();
            const float dt = 1 / 30f, late = 0.15f;
            float next = 0;
            void Run(float seconds, string when)
            {
                for (float t = 0; t < seconds; t += dt)
                {
                    owner.MoveRobber(inside, 0, 0, RobberFlags.None, dt);
                    guest.MoveRobber(outside, 0, 0, RobberFlags.None, dt);
                    if (owner.Time >= next) { sent.Enqueue((owner.Time + late, owner.DogText)); next = owner.Time + 0.1f; }
                    while (sent.Count > 0 && sent.Peek().at <= owner.Time)
                    {
                        Assert.That(BreakIn.TryReadDog(sent.Dequeue().text, out var mind, out var goal, out var dog));
                        guest.TellDog(mind, dog, goal);
                    }
                    if (guest.DogIsTold) Assert.That((owner.Dog.Position - guest.Dog.Position).Length(), Is.LessThan(1.1f), when);
                }
            }
            Run(1, "coming in");
            Assert.That(guest.DogIsTold);
            Run(40, "saying hello");
            Assert.That(owner.DogThinks, Is.EqualTo(BreakIn.DogMind.Round).Or.EqualTo(BreakIn.DogMind.Return));
            owner.GreetToo(outside, true);
            Assert.That((owner.DogThinks, owner.DogGreets), Is.EqualTo((BreakIn.DogMind.Greet, (Vector3?)outside)));
            Run(40, "greeting them");
            Assert.That(owner.DogGreets, Is.Null);
            Run(60, "going about its day");
            Assert.That(guest.DogThinks, Is.EqualTo(owner.DogThinks));

            // Nobody's saying any more, so it carries on by itself from there.
            var was = guest.Dog.Position;
            for (int i = 0; i < 90; i++)
            {
                guest.MoveRobber(outside, 0, 0, RobberFlags.None, dt);
                Assert.That((guest.Dog.Position - was).Length(), Is.LessThan(0.6f), "it jumped");
                was = guest.Dog.Position;
            }
            Assert.That(guest.DogIsTold, Is.False);
        }
    }

    [Test]
    public void PettingItInOneGamePetsItInTheOther()
    {
        var plan = Enumerable.Range(0, 240).Select(StandIns.For).First(h => h.DogHome != null && BreakIn.RoundOf(h).Legs.Count > 0);
        var (owner, guest) = (new BreakIn(plan, living: true), new BreakIn(plan, shopping: true));
        guest.WelcomeIn();
        var far = new Vector3(0, 0, -6);
        owner.MoveRobber(far, 0, 0, RobberFlags.None, 0.03f);
        guest.MoveRobber(far, 0, 0, RobberFlags.None, 0.03f);
        var awake = new EntityState { Position = guest.Dog.Position, State = (int)DogMode.Sitting };
        guest.TellDog(BreakIn.DogMind.Greet, awake, default);
        guest.MoveRobber(awake.Position + Vector3.UnitX, 0, 0, RobberFlags.None, 0.03f);
        Assert.That(guest.TryPet());
        Assert.That((guest.TimesPetted, guest.DogThinks), Is.EqualTo((1, BreakIn.DogMind.Pet)));
        guest.TellDog(BreakIn.DogMind.Greet, awake, default); // from before the other game knew
        Assert.That(guest.DogThinks, Is.EqualTo(BreakIn.DogMind.Pet));
        owner.TellDog(BreakIn.DogMind.Greet, awake, default); // so it isn't asleep
        owner.PetBy(awake.Position + Vector3.UnitX);
        Assert.That(owner.DogThinks, Is.EqualTo(BreakIn.DogMind.Pet));
        Assert.That(owner.DogGoal, Is.EqualTo(awake.Position + Vector3.UnitX));
    }

    [Test]
    public void TheOtherPetsKeepTheSameTimeEverywhere()
    {
        double clock = DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond;
        var rolls = new List<float>();
        for (int i = 0; i < 2000; i++)
        {
            var (roll, along) = Pets.Mood(i % 7 * 31 - 60, clock + i * 6, 6);
            Assert.That(along, Is.InRange(0, 6.001f));
            // Two games never look at quite the same moment.
            if (along < 5.8f) Assert.That(Pets.Mood(i % 7 * 31 - 60, clock + i * 6 + 0.1, 6).roll, Is.EqualTo(roll));
            rolls.Add(roll);
        }
        for (int tenth = 0; tenth < 10; tenth++) Assert.That(rolls.Count(r => (int)(r * 10) == tenth), Is.InRange(130, 270), "they do a bit of everything");
    }
}
