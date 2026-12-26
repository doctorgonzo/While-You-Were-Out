using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;
using static WhileYouWereOut.Tests.EverythingOnTests;

namespace WhileYouWereOut.Tests;

/// <summary>
/// Driving off, the ride to the jail, the walk to the cell, and bodies that stay each have a switch. They can be turned on one at a time, or one can be
/// turned off in a hurry, and nobody's ever stuck over it. (docs/plan-seamless.md, step 4)
/// </summary>
public sealed class SwitchTests
{
    static string[] Only(string mix) => [.. mix.Split(' ', StringSplitOptions.RemoveEmptyEntries).SelectMany(s => new[] { "--" + s, "true" })];
    static bool IsWalked(JsonElement here) => here.GetProperty("walks").EnumerateArray().Any(w => w.GetProperty("mine").GetBoolean());
    static bool IsHeld(JsonElement here) => Get(here, "cell") != null || Get(here, "ride") != null;
    static int Cash(Player p) => p.Need("GET", "/money") is var m ? m.GetProperty("bank").GetInt32() + m.GetProperty("vault").GetInt32() - m.GetProperty("debt").GetInt32() : 0;

    /// <summary>Two houses to rob, and somebody who's about to. They run the place, so they can send the police after themselves.</summary>
    static (Player robber, Player first, Player second, Vector2 at, float yaw) Street(TestServer server)
    {
        var (robber, first, second) = (server.Join("Robber"), server.Join("First"), server.Join("Second"));
        first.MoveIn(ServerTests.House);
        second.MoveIn(ServerTests.House);
        EverybodyRunsIt(server);
        var (at, yaw) = Parking.Outside(first.Lot);
        Here(robber, "foot", at, yaw);
        return (robber, first, second, at, yaw);
    }

    static void Busted(Player robber, Body body, Vector2 at, float yaw)
    {
        Here(robber, "in", at, yaw);
        ServerTests.WalkIn(body);
        CopOn(robber);
        for (int i = 0; i < 400 && !body.Heard.Exists(l => l.StartsWith("over ")); i++)
        {
            body.Stay(0.1f);
            Here(robber, "in", at, yaw);
        }
        Assert.That(body.Heard, Has.Some.StartsWith("over Busted"));
    }

    /// <summary>Stopped in the road until they've got them out of the van.</summary>
    static void BustedOnTheRoad(Player robber, Body body, int lot, Vector2 at, float yaw)
    {
        Here(robber, "in", at, yaw);
        DriveAwayTests.WithJewelry(body);
        Assert.That(body.Send("getin 0"), Has.None.StartsWith("back "));
        Assert.That(DriveAwayTests.DriveOff(body, _ => Here(robber, "in", at, yaw)), Has.Some.StartsWith("over Escaped"));
        var away = Road.OutOfLot(lot, -40, -5.5f);
        if (Here(robber, "van", away, yaw).GetProperty("heat").GetInt32() != 3)
            robber.Need("POST", "/operator/test", new { what = "cop", kind = (string)null, n = 0, on = true });
        for (var waited = Stopwatch.StartNew(); !IsHeld(Here(robber, "van", away, yaw)); Thread.Sleep(100)) Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(40), "they never got them");
    }

    /// <summary>They get to a cell, can pay their way out of it, and end up outside with nothing holding them.</summary>
    static void GetsInAndOut(Player robber, Vector2 at, float yaw)
    {
        int status = 0;
        for (var waited = Stopwatch.StartNew(); status != 204; Thread.Sleep(200))
        {
            Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(110), "they never got to where they could pay");
            Assert.That(IsHeld(Here(robber, "foot", at, yaw)), "out for nothing");
            status = robber.Ask("POST", "/station/pay").status;
        }
        for (var waited = Stopwatch.StartNew(); Here(robber, "foot", Jail.WayOut, 0) is var here && (IsHeld(here) || IsWalked(here)); Thread.Sleep(200)) Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(45), "they never got out");
    }

    /// <summary>Everything still works for them afterward.</summary>
    static void CanRob(Player robber, Player owner)
    {
        var (at, yaw) = Parking.Outside(owner.Lot);
        for (int i = 0; i < 3; i++, Thread.Sleep(300)) Here(robber, "foot", at, yaw);
        var body = robber.Rob(owner);
        ServerTests.WalkIn(body);
        Assert.That(body.Heard, Has.None.StartsWith("over "));
    }

    [TestCase("jailWalk")]
    [TestCase("jailRide")]
    [TestCase("driveAway")]
    [TestCase("bodiesStay")]
    [TestCase("driveAway jailWalk")]
    [TestCase("jailRide jailWalk")]
    [TestCase("driveAway jailRide")]
    public void WhateversOnAnArrestGoesToACellAndOutAgain(string mix)
    {
        using var server = new TestServer(null, Only(mix));
        var (robber, first, second, at, yaw) = Street(server);
        Busted(robber, robber.Rob(first), at, yaw);
        Here(robber, "in", at, yaw);
        GetsInAndOut(robber, at, yaw);
        CanRob(robber, second);
    }

    [TestCase("driveAway")]
    [TestCase("driveAway jailWalk")]
    [TestCase("driveAway jailRide")]
    public void AndSoDoesOneOnTheRoad(string mix)
    {
        using var server = new TestServer(null, Only(mix));
        var (robber, first, second, at, yaw) = Street(server);
        BustedOnTheRoad(robber, robber.Rob(first), first.Lot, at, yaw);
        GetsInAndOut(robber, at, yaw);
        CanRob(robber, second);
    }

    /// <summary>In a settings file, with or without the quotes. The file's beside the secrets, where the rented machine has its own.</summary>
    [TestCase("true", true)]
    [TestCase("\"true\"", true)]
    [TestCase("false", false)]
    public void TheSettingsFileTurnsItOn(string says, bool on)
    {
        using var server = new TestServer();
        var (robber, first, _, at, yaw) = Street(server);
        server.Stop();
        File.WriteAllText(Path.Combine(server.Folder, "server.json"), $"{{ \"jailRide\": {says} }}");
        server.Start();
        Here(robber, "foot", at, yaw);
        Busted(robber, robber.Rob(first), at, yaw);
        Assert.That(Get(Here(robber, "in", at, yaw), "ride") != null, Is.EqualTo(on));
    }

    // Turned off, or on, with somebody in the middle of it

    [Test]
    public void ARestartOnTheWayToTheJailPutsThemInTheCell([Values("", "jailWalk", "jailRide jailWalk")] string then)
    {
        using var server = new TestServer(null, Only("jailRide jailWalk"));
        var (robber, first, second, at, yaw) = Street(server);
        Busted(robber, robber.Rob(first), at, yaw);
        Assert.That(Get(Here(robber, "in", at, yaw), "ride"), Is.Not.Null);
        server.RestartWith(Only(then));
        var here = Here(robber, "foot", at, yaw);
        Assert.That(Get(here, "ride"), Is.Null);
        Assert.That(Get(here, "cell"), Is.Not.Null, "out for nothing");
        GetsInAndOut(robber, at, yaw);
        CanRob(robber, second);
    }

    [Test]
    public void ARestartInTheMiddleOfAWalkLeavesThemWhereItWasGoing([Values] bool isOut)
    {
        using var server = new TestServer(null, Only("jailWalk"));
        var (robber, first, second, _, _) = Street(server);
        var door = Jail.DoorOut - new Vector2(0, 3);
        Here(robber, "foot", door, 0);
        robber.Need("POST", "/operator/test", new { what = "station", kind = (string)null, n = 0, on = false });
        Assert.That(IsWalked(Here(robber, "foot", door, 0)));
        if (isOut)
        {
            for (var waited = Stopwatch.StartNew(); robber.Ask("POST", "/station/pay").status != 204; Thread.Sleep(200))
            {
                Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(45));
                Here(robber, "foot", door, 0);
            }
            Assert.That(IsWalked(Here(robber, "foot", door, 0)));
        }
        int had = Cash(robber);
        server.RestartWith();
        var here = Here(robber, "foot", door, 0);
        Assert.That(IsWalked(here), Is.False);
        Assert.That(Get(here, "cell") != null, Is.EqualTo(!isOut));
        Assert.That(Cash(robber), Is.EqualTo(had), "charged twice");
        if (!isOut) GetsInAndOut(robber, door, 0);
        CanRob(robber, second);
    }

    /// <summary>The same as any restart in the middle of a job: it's off, and what they brought with them and what the owner had is all still there.</summary>
    [Test]
    public void ARestartAtTheWheelCallsTheJobOff([Values] bool turnedOff)
    {
        using var server = new TestServer(null, Only("driveAway"));
        var (robber, first, second, at, yaw) = Street(server);
        string Owns(Player p) => p.Need("GET", "/money") is var m ? string.Join(" | ", new[] { "vault", "bank", "belt", "bench", "storage", "van" }.Select(w => $"{w} {m.GetProperty(w)}")) : "";
        var (before, theirs) = (Owns(robber), Owns(first));
        var body = robber.Rob(first);
        Here(robber, "in", at, yaw);
        DriveAwayTests.WithJewelry(body);
        Assert.That(body.Send("pockets"), Has.None.StartsWith("back "));
        Assert.That(body.Send("getin 0"), Has.None.StartsWith("back "));
        body.Send("sit 0.066");
        server.RestartWith(turnedOff ? [] : Only("driveAway"));
        Assert.That(robber.Ask("POST", body.Path, null).status, Is.InRange(400, 499), "that job's gone");
        Assert.That((Owns(robber), Owns(first)), Is.EqualTo((before, theirs)));
        Assert.That(IsHeld(Here(robber, "van", at, yaw)), Is.False);
        CanRob(robber, second);
    }

    [Test]
    public void ARestartWithSomebodyLyingDeadLetsThemUp([Values("", "bodiesStay")] string then)
    {
        using var server = new TestServer(null, Only("bodiesStay"));
        var (robber, first, second, at, yaw) = Street(server);
        var watcher = server.Join("Watcher");
        BodyTests.Electrocuted(robber.Rob(first));
        int Lying() => Bodies(Here(watcher, "foot", at, yaw)).Length;
        Assert.That(Lying(), Is.EqualTo(1));
        server.RestartWith(Only(then));
        Here(robber, "in", at, yaw);
        Assert.That(Lying(), Is.Zero);
        Here(robber, "foot", at, yaw);
        CanRob(robber, second);
    }

    /// <summary>A game from before any of this still says "drive", which the server won't take, so it can only leave on foot. Asking for a newer one is what keeps it out.</summary>
    [Test]
    public void AGameFromBeforeItIsKeptOutByTheVersion()
    {
        using var server = new TestServer(null, Only("driveAway"));
        var (robber, first, _, at, yaw) = Street(server);
        var body = robber.Rob(first);
        Here(robber, "in", at, yaw);
        DriveAwayTests.ToTheVan(body);
        Assert.That(body.Send("drive"), Has.Some.StartsWith("back "));
        server.RestartWith([.. Only("driveAway"), "--testVersion", "0.10.3"]);
        using var old = new HttpRequestMessage(HttpMethod.Get, server.Address + "/money");
        old.Headers.Add("X-WYWO-Version", "0.10.2");
        using var http = new HttpClient();
        using var said = http.Send(old);
        Assert.That(said.Content.ReadAsStringAsync().Result, Does.Contain("Version 0.10.3 is out"));
    }
}
