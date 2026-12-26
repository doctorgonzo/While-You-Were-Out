using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;
using static WhileYouWereOut.Tests.EverythingOnTests;

namespace WhileYouWereOut.Tests;

/// <summary>There's one neighborhood, and everybody's in it: going through a door never takes anybody out of anybody else's sight.</summary>
public sealed class TogetherTests
{
    static readonly int Diner = Enumerable.Range(0, 400).First(i => Business.On(i)?.Id == "diner");

    static JsonElement Say(Player p, string how, float along, float left) => p.Need("POST", "/street/here",
        new { how, time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = along, vanZ = 0, vanYaw = 0 });

    /// <summary>Somewhere on a lot, in the lot's own terms.</summary>
    static JsonElement On(Player p, int lot, string how, float x, float z)
    {
        var at = Road.OutOfLot(lot, x, z);
        var (along, left) = Road.From(at.X, at.Y);
        return Say(p, how, along, left);
    }

    /// <summary>The only other person there, as somebody's game is told about them: how they're seen, and where on the lot.</summary>
    static (string how, Vector2 at) Other(JsonElement heard, int lot)
    {
        var o = heard.GetProperty("others").EnumerateArray().Single();
        var map = Road.At(o.GetProperty("x").GetSingle(), o.GetProperty("z").GetSingle());
        return (o.GetProperty("how").GetString(), Road.InLot(lot, map.X, map.Y));
    }

    [Test]
    public void SomebodyInAShopIsSeenThroughTheGlassAndByWhoeversInThere()
    {
        using var server = new TestServer();
        var (andy, nick) = (server.Join("Andy"), server.Join("Nick"));
        On(andy, Diner, "foot", 8, -2);
        On(nick, Diner, "foot", 6, -2);
        var said = andy.Need("POST", $"/street/{Diner}/rob?walkin=true");
        var body = new Body(andy, "/robbery/" + said.GetProperty("id").GetString(), new Vector3(said.GetProperty("startX").GetSingle(), 0, said.GetProperty("startZ").GetSingle()));
        body.Stay(0.3f);
        On(andy, Diner, "home", 8, 7); // the shop knows where he really is, whatever his game says

        var (how, at) = Other(On(nick, Diner, "foot", 6, -2), Diner);
        Assert.That(how, Is.EqualTo("home"), "through the glass");
        Assert.That(Vector2.Distance(at, new Vector2(body.At.X, body.At.Z)), Is.LessThan(0.1f), "right where he's standing");

        // Once they're both in there, the shop itself shows them to each other, so the street mustn't as well.
        nick.Need("POST", $"/street/{Diner}/rob?walkin=true");
        Assert.That(On(nick, Diner, "home", 6, 6).GetProperty("others").GetArrayLength(), Is.Zero);
        Assert.That(On(andy, Diner, "home", 9, 8).GetProperty("others").GetArrayLength(), Is.Zero);
    }

    [Test]
    public void SomebodyInAShopWithTheirVanMilesAwayStillHearsWhosInThere()
    {
        using var server = new TestServer();
        var (andy, nick) = (server.Join("Andy"), server.Join("Nick"));
        On(andy, Diner, "home", 8, 7);
        var at = Road.OutOfLot(Diner, 6, 6);
        var (along, left) = Road.From(at.X, at.Y);
        var heard = nick.Need("POST", "/street/here",
            new { how = "home", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = along + 1500, vanZ = 0, vanYaw = 0 });
        Assert.That(Other(heard, Diner).how, Is.EqualTo("home"));
    }

    [Test]
    public void SayingYoureInsideOnlyCountsInAShop()
    {
        using var server = new TestServer();
        var (andy, nick) = (server.Join("Andy"), server.Join("Nick"));
        int house = Enumerable.Range(Diner - 3, 7).First(i => i >= 0 && Business.On(i) == null);
        On(andy, house, "foot", 8, -2);
        On(andy, house, "home", 8, 7);
        Assert.That(Other(On(nick, house, "foot", 6, -2), house).how, Is.EqualTo("in"), "it's not his house");
    }

    [Test]
    public void AnOwnerPlanningTheirPlaceOutIsStillStandingInIt()
    {
        using var server = new TestServer();
        var (andy, nick) = (server.Join("Andy"), server.Join("Nick"));
        andy.MoveIn(HouseFile.Write(DemoHouse.Create()));
        andy.Need("POST", "/home", new { home = true });
        On(andy, andy.Lot, "home", 8, 7);
        // The builder says they're home, and nothing about where they are.
        var until = DateTime.UtcNow.AddSeconds(6);
        while (DateTime.UtcNow < until)
        {
            andy.Need("POST", "/home", new { home = true });
            Thread.Sleep(500);
        }
        Assert.That(Other(On(nick, andy.Lot, "foot", 6, -2), andy.Lot).how, Is.EqualTo("home"));
        // They quit, and they don't blink out in front of somebody who's looking.
        andy.Need("POST", "/home", new { home = false });
        until = DateTime.UtcNow.AddSeconds(3);
        for (int looks = 0; DateTime.UtcNow < until; looks++, Thread.Sleep(20))
            Assert.That(On(nick, andy.Lot, "foot", 6, -2).GetProperty("others").GetArrayLength(), Is.EqualTo(1), $"missing on look {looks}");
        // Nobody's there to see them, and then they've really gone.
        int far = andy.Lot < 31 ? 61 : 0;
        On(nick, far, "foot", 6, -2);
        Thread.Sleep(500);
        On(nick, far, "foot", 6, -2);
        Assert.That(On(nick, andy.Lot, "foot", 6, -2).GetProperty("others").GetArrayLength(), Is.Zero, "until they've really gone");
    }

    /// <summary>One house and then the next, chased from the first, and arrested in the second. Somebody across the street has them the whole way to the jail and out again.</summary>
    [Test]
    public void NobodyVanishesFromTheFirstHouseToTheDayTheyreLetOut()
    {
        using var server = new TestServer(null, EverythingOnTests.On);
        server.Join("Runs it");
        var owners = Enumerable.Range(1, 5).Select(i => server.Join("Owner" + i)).ToList();
        var (robber, watcher) = (server.Join("Robber"), server.Join("Watcher"));
        EverybodyRunsIt(server);
        var (first, second) = owners.SelectMany(a => owners.Select(b => (a, b))).First(p => p.b.Lot == p.a.Lot + 2 || p.b.Lot == p.a.Lot - 2);
        foreach (var owner in new[] { first, second }) owner.MoveIn(ServerTests.House);
        var (at, yaw) = Parking.Outside(first.Lot);
        var eyes = new EverythingOnTests.Eyes(watcher, KeyOf(robber, watcher, at), at);
        eyes.Look("on the street");

        var one = robber.Rob(first);
        eyes.Look("going in");
        Here(robber, "in", at, yaw);
        DriveAwayTests.WithJewelry(one);
        eyes.Look("by the van");
        Assert.That(one.Send("getin 0"), Has.None.StartsWith("back "));
        eyes.Look("getting in");
        CopOn(robber);
        one.Send("sit 0.066");
        Assert.That(DriveAwayTests.DriveOff(one, _ =>
        {
            Here(robber, "in", at, yaw);
            eyes.Look("pulling away");
        }), Has.Some.StartsWith("over Escaped"));
        eyes.Look("off the lot, before their game's said so");
        at = Road.OutOfLot(first.Lot, -7, -5.5f);
        bool chased = Here(robber, "van", at, yaw).GetProperty("heat").GetInt32() == 3;
        eyes.Look("off the lot");
        TestContext.Out.WriteLine($"chased: {chased}");

        (at, yaw) = Parking.Outside(second.Lot);
        for (int i = 0; i < 4; i++, Thread.Sleep(700))
        {
            Here(robber, "van", at, yaw);
            eyes.Look("pulling up next door");
        }
        if (chased)
        {
            Here(robber, "van", at, yaw);
            Assert.That(robber.Ask("POST", $"/street/{second.Lot}/rob"), Is.EqualTo((400, "\"Not with a cop behind you.\"")));
            robber.Need("POST", "/operator/test", new { what = "clear", kind = (string)null, n = 0, on = false });
            for (var waited = Stopwatch.StartNew(); Here(robber, "van", at, yaw).GetProperty("heat").GetInt32() == 3; Thread.Sleep(200)) Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(20));
        }
        Here(robber, "foot", at, yaw);
        eyes.Look("out of the van");
        var two = robber.Rob(second);
        eyes.Look("going in next door");
        Here(robber, "in", at, yaw);
        ServerTests.WalkIn(two);
        eyes.Look("inside");
        CopOn(robber);
        for (int i = 0; i < 300 && !two.Heard.Exists(l => l.StartsWith("over ")); i++)
        {
            two.Stay(0.1f);
            eyes.Look("while the police come");
            if (!two.Heard.Exists(l => l.StartsWith("over "))) Here(robber, "in", at, yaw);
        }
        Assert.That(two.Heard, Has.Some.StartsWith("over Busted"));
        eyes.Look("as the cuffs go on, before their game's said anything");
        Assert.That(Get(Here(robber, "in", at, yaw), "ride"), Is.Not.Null);
        for (var waited = Stopwatch.StartNew(); Get(Here(robber, "in", at, yaw), "ride") != null; Thread.Sleep(150))
        {
            Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(70));
            eyes.Look("on the way to the jail");
        }
        eyes.Look("at the jail");
        bool IsWalked() => Here(robber, "foot", at, yaw).GetProperty("walks").EnumerateArray().Any(w => w.GetProperty("mine").GetBoolean());
        Assert.That(IsWalked(), "a cop has them from the car");
        for (var waited = Stopwatch.StartNew(); IsWalked(); Thread.Sleep(150))
        {
            Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(45));
            Assert.That(eyes.Look("on the way to the cell"), Is.EqualTo("foot"));
        }
        for (int i = 0; i < 5; i++, Thread.Sleep(150))
        {
            Assert.That(Get(Here(robber, "foot", at, yaw), "cell"), Is.Not.Null);
            Assert.That(eyes.Look("in the cell"), Is.EqualTo("foot"));
        }
        robber.Need("POST", "/station/pay");
        eyes.Look("as they're let out");
        Assert.That(IsWalked(), "and one walks them out");
        for (var waited = Stopwatch.StartNew(); IsWalked(); Thread.Sleep(150))
        {
            Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(45));
            Assert.That(eyes.Look("on the way out"), Is.EqualTo("foot"));
        }
        Here(robber, "foot", Jail.WayOut, 0);
        eyes.Look("outside the jail");
        Assert.That(eyes.Saw, Does.Contain("van").And.Contain("home").And.Contain("ride"));
        TestContext.Out.WriteLine(string.Join(", ", eyes.Saw));
    }
}
