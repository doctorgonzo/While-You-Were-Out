using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>What goes wrong with a crew's van on a job: its leader leaves, drops out, or gets arrested. (docs/plan-seamless.md, step 4)</summary>
public sealed class VanTroubleTests
{
    static readonly string[] On = ["--driveAway", "true"];

    static JsonElement Here(Player p, string how, Vector2 van, float yaw) => DriveAwayTests.Here(p, how, van, yaw);

    static (Player owner, Player[] crew, Vector2 at, float yaw) Outside(TestServer server, params string[] names)
    {
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        var crew = DriveAwayTests.CrewOf(server, names);
        var (at, yaw) = Parking.Outside(owner.Lot);
        return (owner, crew, at, yaw);
    }

    static string Leads(Player p, Vector2 at, float yaw)
    {
        p.Need("GET", "/crew"); // which has it looked after
        return Here(p, "foot", at, yaw).GetProperty("crew").EnumerateArray().Where(c => c.GetProperty("leads").GetBoolean()).Select(c => c.GetProperty("name").GetString()).SingleOrDefault() ?? "me";
    }

    /// <summary>The leader's off the job and comes back for whoever's still on it. Quiet is a passenger whose game has nothing to say for a while.</summary>
    [Test]
    public void ALeaderWhoComesBackForSomebodyTakesThemAlong([Values] bool quiet)
    {
        using var server = new TestServer(null, On);
        var (owner, crew, at, yaw) = Outside(server, "Amy", "Cal");
        var (amy, cal) = (crew[0], crew[1]);
        var amys = amy.Rob(owner);
        Here(amy, "in", at, yaw);
        DriveAwayTests.WithJewelry(amys);
        var cals = cal.Rob(owner);
        Assert.That(amys.Send("getin 0"), Has.None.StartsWith("back "));
        Assert.That(DriveAwayTests.DriveOff(amys), Has.Some.StartsWith("over Escaped"));
        int InVan() => amy.Need("GET", "/money").GetProperty("crewVan").GetInt32();
        Assert.That(InVan(), Is.EqualTo(1));
        DriveAwayTests.ToTheVan(cals);

        var spot = Road.OutOfLot(owner.Lot, 5.5f, -5.5f);
        Here(amy, "van", Road.OutOfLot(owner.Lot, -6, -5.5f), yaw);
        Here(amy, "foot", spot, yaw);
        cals.Send("move 0.066 5 0 -3.5 0 0 0");
        Assert.That(cals.Send("getin 1"), Has.None.StartsWith("back "));
        Assert.That(cals.Send("sit 0.066"), Has.None.StartsWith("over"), "she's still parked");
        Here(amy, "van", spot, yaw);
        Assert.That(cals.Send("sit 0.066"), Has.None.StartsWith("over"), "or not off the lot yet");
        var away = Road.OutOfLot(owner.Lot, -80, -5.5f);
        Here(amy, "van", away, yaw);
        if (!quiet) Assert.That(cals.Send("sit 0.066"), Has.Some.StartsWith("over Escaped"));
        int leash = 0;
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 24; Thread.Sleep(250))
        {
            leash = Here(amy, "van", away, yaw).GetProperty("leash").GetInt32();
            Assert.That(leash, Is.GreaterThanOrEqualTo(0), "nobody's been left behind");
            if (leash == 0 && waited.Elapsed.TotalSeconds > (quiet ? 8 : 1)) break;
        }
        Assert.That(leash, Is.Zero);
        if (quiet) Assert.That(cals.Send("sit 0.066"), Has.Some.StartsWith("over Escaped"), "it hears once it asks");
        Assert.That(InVan(), Is.EqualTo(1), "and what she had is still hers to unload");
        Assert.That(DriveAwayTests.SeatOf(cal, away, yaw), Is.EqualTo(1), "still sat up front");
    }

    /// <summary>There's always a van outside a house for somebody robbing it, but sitting in it doesn't get anybody away while the real one's across town.</summary>
    [Test]
    public void SittingInAVanThatWasNeverThereGoesNowhere()
    {
        using var server = new TestServer(null, On);
        var (owner, crew, _, yaw) = Outside(server, "Amy", "Cal");
        Here(crew[0], "van", Road.OutOfLot(owner.Lot, -40, -5.5f), yaw);
        var cals = crew[1].Rob(owner);
        DriveAwayTests.ToTheVan(cals);
        cals.Send("getin 1");
        for (int i = 0; i < 5; i++) Assert.That(cals.Send("sit 0.066"), Has.None.StartsWith("over"));
    }

    [Test]
    public void ADriverWhoDropsOutLetsEverybodyOutAndCanCarryOn()
    {
        using var server = new TestServer(null, On);
        var (owner, crew, at, yaw) = Outside(server, "Amy", "Ben");
        var (amy, ben) = (crew[0], crew[1]);
        var (amys, bens) = (amy.Rob(owner), ben.Rob(owner));
        Here(amy, "in", at, yaw);
        DriveAwayTests.ToTheVan(amys);
        DriveAwayTests.ToTheVan(bens);
        Assert.That(amys.Send("getin 0"), Has.None.StartsWith("back "));
        Assert.That(bens.Send("getin 1"), Has.None.StartsWith("back "));
        var said = new List<string>();
        var van = (x: 4f, speed: 0f);
        for (int i = 0; i < 4; i++) van = DriveAwayTests.Roll(amys, van, said);
        Here(amy, "in", at, yaw);
        Assert.That(said, Has.None.StartsWith("back ").And.None.StartsWith("over "));
        Assert.That(bens.Send("sit 0.066"), Has.Some.StartsWith("van "));
        Assert.That(bens.Send("getout"), Has.Some.StartsWith("back "), "not while it's moving");

        // And that's the last anybody hears of her for a while.
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 15; Thread.Sleep(400))
        {
            bens.Send("sit 0.066");
            Assert.That(Leads(ben, at, yaw), Does.Contain("Amy"), "she has a minute to come back");
        }
        Assert.That(bens.Send("getout"), Has.None.StartsWith("back "), "it's stopped");
        Assert.That(bens.Send("getin 1"), Has.None.StartsWith("back "));
        Assert.That(amys.Send(FormattableString.Invariant($"roll 0.066 {van.x:0.####} -5.5 270")), Has.None.StartsWith("back "), "right where she left it");
        van.speed = 0;
        for (int i = 0; i < 60 && !said.Exists(l => l.StartsWith("over ") || l.StartsWith("back ")); i++) van = DriveAwayTests.Roll(amys, van, said);
        Assert.That(said, Has.Some.StartsWith("over Escaped"));
        Assert.That(bens.Send("sit 0.066"), Has.Some.StartsWith("over Escaped"));
    }

    /// <summary>The user's rule: once the leader's been arrested, anybody in the crew can drive it, and whoever does has the van.</summary>
    [Test]
    public void OnceTheLeadersArrestedAnybodyCanDrive()
    {
        using var server = new TestServer(null, On);
        var (owner, crew, at, yaw) = Outside(server, "Amy", "Ben", "Cal");
        var (amy, ben, cal) = (crew[0], crew[1], crew[2]);
        server.Stop();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        server.Sql("INSERT OR REPLACE INTO lot_scenes (lot, gone, alarm, police, taped) VALUES ($0, '', $1, $2, 0)", owner.Lot, now, now + 15);
        server.Start();
        foreach (var p in crew) Here(p, "foot", at, yaw);
        var amys = amy.Rob(owner);
        Here(amy, "in", at, yaw);
        ServerTests.WalkIn(amys);
        for (int i = 0; i < 600 && !amys.Heard.Exists(l => l.StartsWith("over")); i++) amys.Stay(0.1f);
        Assert.That(amys.Heard, Has.Some.StartsWith("over Busted"));
        // The rest go in once the police have left.
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 90 && Here(ben, "foot", at, yaw).GetProperty("police").EnumerateArray().Any(p => p.GetProperty("lot").GetInt32() == owner.Lot); Thread.Sleep(500)) { }
        Here(cal, "foot", at, yaw);
        var (bens, cals) = (ben.Rob(owner), cal.Rob(owner));
        DriveAwayTests.ToTheVan(bens);
        DriveAwayTests.ToTheVan(cals);
        Assert.That(Leads(ben, at, yaw), Does.Contain("Amy"));
        Assert.That(bens.Send("getin 0"), Has.None.StartsWith("back "));
        Assert.That(cals.Send("getin 0"), Has.Some.StartsWith("back "), "one at a time");
        Assert.That(cals.Send("getin 1"), Has.None.StartsWith("back "));
        Assert.That(Leads(ben, at, yaw), Is.EqualTo("me"), "whoever's driving has the van");
        Assert.That(cals.Send("getout"), Has.None.StartsWith("back "));
        Assert.That(bens.Send("getout"), Has.None.StartsWith("back "));
        Assert.That(cals.Send("getin 0"), Has.None.StartsWith("back "), "and it's still anybody's");
        Assert.That(bens.Send("getin 1"), Has.None.StartsWith("back "));
        Assert.That(Leads(ben, at, yaw), Does.Contain("Cal"));
        Assert.That(DriveAwayTests.DriveOff(cals), Has.Some.StartsWith("over Escaped").And.None.StartsWith("back "));
        Assert.That(bens.Send("sit 0.066"), Has.Some.StartsWith("over Escaped"));
        var gone = Road.OutOfLot(owner.Lot, -6, -5.5f);
        // The server's moved the van to them, and their game has to say it's heard before it's believed about where that is.
        int moves = Here(cal, "in", at, yaw).GetProperty("put") is { ValueKind: JsonValueKind.Object } put ? put.GetProperty("moves").GetInt32() : 0;
        var (along, left) = Road.From(gone.X, gone.Y);
        cal.Need("POST", "/street/here", new { how = "van", time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = yaw, moves });
        var van = Here(ben, "foot", at, yaw).GetProperty("crew").EnumerateArray().Single(c => c.GetProperty("leads").GetBoolean());
        Assert.That(Vector2.Distance(Road.At(van.GetProperty("vanX").GetSingle(), van.GetProperty("vanZ").GetSingle()), gone), Is.LessThan(0.05f), "which is where the compass points");
        Assert.That(DriveAwayTests.SeatOf(ben, gone, yaw), Is.EqualTo(1));
    }

    [Test]
    public void ThePoliceOnlyGoAfterWhoeverDroveOff()
    {
        var first = new Referee(HouseFile.Read(ServerTests.House), false, 2, "", 600);
        var second = new Referee(first, "", first.Job.House.Start, 0);
        first.Use();
        first.Job.Me.DrivesAway = true;
        DriveAwayTests.Near(first, 5, -3.5f);
        Assert.That(first.Hear("getin 0\n", 10), Does.Not.Contain("back "));
        first.Job.HearAlarm(0, first.Job.Time + 2);
        for (int i = 0; i < 100 && !first.Job.PoliceHere; i++) first.Hear("sit 0.1\n", 10);
        Assert.That((first.Job.PoliceHere, first.Job.Over), Is.EqualTo((true, false)));
        string said = "";
        for (float x = 4, speed = 0; x > -20 && !said.Contains("over "); said += first.Hear(FormattableString.Invariant($"roll 0.066 {x:0.####} -5.5 270\n"), 10)) x -= (speed = Math.Min(JobVan.TopSpeed, speed + JobVan.Pull * 0.06f)) * 0.066f;
        Assert.That(said, Does.Contain("over Escaped"));
        Assert.That(first.Job.Pursued);
        second.Use();
        Assert.That(second.Job.Pursued, Is.False, "they're somebody else, and still in the house");
    }

    /// <summary>Anybody can drive once the leader's been arrested, so nobody's riding along while there's nobody at the wheel. Their seat's still given up. (The Count's test)</summary>
    [Test]
    public void AVanSeatIsGivenUpAfterTheLeadersArrest()
    {
        using var server = new TestServer(null, "--driveAway", "true");
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        var crew = DriveAwayTests.CrewOf(server, "Amy", "Ben", "Cal");
        var (amy, ben, cal) = (crew[0], crew[1], crew[2]);
        var (at, yaw) = Parking.Outside(owner.Lot);
        server.Stop();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        server.Sql("INSERT OR REPLACE INTO lot_scenes (lot, gone, alarm, police, taped) VALUES ($0, '', $1, $2, 0)", owner.Lot, now, now + 15);
        server.Start();
        foreach (var p in crew) DriveAwayTests.Here(p, "foot", at, yaw);
        var amys = amy.Rob(owner);
        DriveAwayTests.Here(amy, "in", at, yaw);
        ServerTests.WalkIn(amys);
        for (int i = 0; i < 600 && !amys.Heard.Exists(l => l.StartsWith("over")); i++) amys.Stay(0.1f);
        Assert.That(amys.Heard, Has.Some.StartsWith("over Busted"));
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 90 && DriveAwayTests.Here(ben, "foot", at, yaw).GetProperty("police").EnumerateArray().Any(p => p.GetProperty("lot").GetInt32() == owner.Lot);) Thread.Sleep(1000);
        DriveAwayTests.Here(cal, "foot", at, yaw);
        var (bens, cals) = (ben.Rob(owner), cal.Rob(owner));
        DriveAwayTests.ToTheVan(bens);
        DriveAwayTests.ToTheVan(cals);
        Assert.That(bens.Send("getin 0"), Has.None.StartsWith("back "));
        Assert.That(cals.Send("getin 1"), Has.None.StartsWith("back "));
        Assert.That(DriveAwayTests.SeatOf(cal, at, yaw), Is.EqualTo(1));
        Assert.That(bens.Send("getout"), Has.None.StartsWith("back "));
        Assert.That(cals.Send("getout"), Has.None.StartsWith("back "));
        cals.Send("move 0.066 5 0 -3.5 0 0 0");
        Assert.That(DriveAwayTests.SeatOf(cal, at, yaw), Is.Zero, "they got out");
    }
}
