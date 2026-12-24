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
    public void ABurglarPutsVisitorsOut()
    {
        using var server = new TestServer();
        var (boss, amy, ben) = Crew(server);
        Assert.That(Visit(amy, ben).status, Is.EqualTo(200));
        AtDoor(amy, ben, "home", 1);
        boss.Need("POST", $"/street/{ben.Lot}/rob");
        Assert.That(IsPutOut(AtDoor(amy, ben, "home", 1)));
        Assert.That(Visit(amy, ben).text, Does.Contain("Somebody broke in"));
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
}
