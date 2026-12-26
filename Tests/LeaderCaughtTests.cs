using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;
using static WhileYouWereOut.Tests.EverythingOnTests;

namespace WhileYouWereOut.Tests;

/// <summary>
/// A leader drives off without somebody, and gets arrested on the road. What was in the van is split as cash between whoever was on the job and hasn't been
/// arrested by the time it's over. (The user's rule)
/// </summary>
public sealed class LeaderCaughtTests
{
    const float Gone = 80, Near = 40; // meters down the road. The first starts the 20 seconds, and the second doesn't

    static string News(Player p) => p.Need("GET", "/money").GetProperty("news").GetString();
    static int Bank(Player p) => p.Need("GET", "/money") is var m ? m.GetProperty("bank").GetInt32() + m.GetProperty("vault").GetInt32() : 0;
    static int Owed(TestServer server) => Convert.ToInt32(server.Sql("SELECT COUNT(*) FROM crew_owed")[0][0]);

    /// <summary>Amy's got away with the van, and as much in it as this. The rest are still in the house.</summary>
    static (Player amy, Vector2 away, float yaw, List<(Player who, Body body)> left) DrivenOff(TestServer server, int worth, string[] others, float far = Gone)
    {
        var (owner, crew, at, yaw) = Outside(server, [.. others.Prepend("Amy")]);
        var bodies = crew.Select(p => p.Rob(owner)).ToList();
        foreach (var p in crew) Here(p, "in", at, yaw);
        if (worth > 0)
        {
            DriveAwayTests.WithJewelry(bodies[0]);
            Assert.That(bodies[0].Send("pockets"), Has.None.StartsWith("back "), "it's in the van");
        }
        else DriveAwayTests.ToTheVan(bodies[0]);
        Assert.That(bodies[0].Send("getin 0"), Has.None.StartsWith("back "));
        Assert.That(DriveAwayTests.DriveOff(bodies[0], _ =>
        {
            foreach (var body in bodies.Skip(1)) body.Stay(0.1f);
        }), Has.Some.StartsWith("over Escaped"));
        if (worth > 0) server.Sql("UPDATE crew_haul SET worth = $0", worth);
        Assert.That(crew[0].Need("GET", "/money").GetProperty("crewVan").GetInt32(), Is.EqualTo(worth > 0 ? 1 : 0));
        return (crew[0], Road.OutOfLot(owner.Lot, -far, -5.5f), yaw, [.. crew.Skip(1).Zip(bodies.Skip(1))]);
    }

    static void Stay(List<(Player who, Body body)> left)
    {
        foreach (var (_, body) in left)
            if (!IsOver(body)) body.Stay(0.1f);
    }

    static bool IsOver(Body body) => body.Heard.Exists(l => l.StartsWith("over "));
    static bool IsBusted(Body body) => body.Heard.Exists(l => l.StartsWith("over Busted"));

    /// <summary>Stopped in the road until the police have her out of the van.</summary>
    static void Arrested(Player amy, Vector2 at, float yaw, List<(Player who, Body body)> left)
    {
        Here(amy, "van", at, yaw);
        Assert.That(amy.Need("POST", "/operator/test", new { what = "cop", kind = (string)null, n = 0, on = true }).GetProperty("said").GetString(), Does.Contain("after your van"));
        var waited = Stopwatch.StartNew();
        for (JsonElement here; Get(here = Here(amy, "van", at, yaw), "ride") == null && Get(here, "cell") == null; Thread.Sleep(100))
        {
            Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(18), "they never got her");
            Stay(left);
        }
        TestContext.Out.WriteLine($"arrested after {waited.Elapsed.TotalSeconds:0.0} s");
        Assert.That(amy.Need("GET", "/money").GetProperty("crewVan").GetInt32(), Is.Zero, "the van's the police's now");
    }

    /// <summary>Until the van's been gone too long.</summary>
    static void TimeRunsOut(Player amy, Vector2 at, float yaw, List<(Player who, Body body)> left)
    {
        for (var waited = Stopwatch.StartNew(); left.Exists(l => !IsOver(l.body)); Thread.Sleep(100))
        {
            Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(30), "the job never ended");
            if (Here(amy, "in", at, yaw).GetProperty("leash").GetInt32() == -1) return; // it's off, for everybody who was still in there
            Stay(left);
        }
    }

    static void PaidOnce(TestServer server, Player who, int before, int cut)
    {
        Assert.That(News(who), Does.Contain($"The police got Amy. Your cut: ${cut:n0}."));
        Assert.That(Bank(who), Is.EqualTo(before + cut));
        Assert.That(who.Need("GET", "/money").GetProperty("van").GetString() + who.Need("GET", "/money").GetProperty("storage").GetString(), Does.Not.Contain("jewelry"), "cash, and not the thing itself");
    }

    [Test]
    public void OnlyWhoeverIsntArrestedGetsACut()
    {
        using var server = new TestServer(null, On);
        var (amy, away, yaw, left) = DrivenOff(server, 900, ["Ben", "Cal"], Near);
        var before = left.ToDictionary(l => l.who, l => Bank(l.who));
        Arrested(amy, away, yaw, left);
        Assert.That(Owed(server), Is.EqualTo(1));
        foreach (var (who, _) in left) Assert.That(News(who), Does.Not.Contain("Your cut"), "it isn't over yet");
        CopOn(left[0].who); // who gets whichever of them it finds first
        for (var waited = Stopwatch.StartNew(); !left.Exists(l => IsOver(l.body)); Thread.Sleep(100))
        {
            Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(60), "nobody came for them");
            Stay(left);
            Here(amy, "in", away, yaw);
        }
        // Which ends it for the other one before they can be got too, and an arrest is still remembered.
        server.Stop();
        server.Start();
        for (var waited = Stopwatch.StartNew(); Owed(server) > 0; Thread.Sleep(200)) Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(15), "it's over for all of them, and they never got it");
        var (busted, free) = (left.Where(l => IsBusted(l.body)).ToList(), left.Where(l => !IsBusted(l.body)).ToList());
        Assert.That((busted.Count, free.Count), Is.EqualTo((1, 1)));
        PaidOnce(server, free[0].who, before[free[0].who], 900);
        foreach (var p in new[] { amy, busted[0].who }) Assert.That(News(p), Does.Not.Contain("Your cut"));
        Assert.That(Owed(server), Is.Zero);
    }

    /// <summary>Giving up in there is dying, and that isn't jail. What doesn't divide goes to nobody.</summary>
    [Test]
    public void WhoeverDiedStillGetsTheirsAndItsSplitEvenly()
    {
        using var server = new TestServer(null, On);
        var (amy, away, yaw, left) = DrivenOff(server, 901, ["Ben", "Cal"]);
        Arrested(amy, away, yaw, left);
        left[0].who.Need("DELETE", left[0].body.Path);
        var before = left.ToDictionary(l => l.who, l => Bank(l.who));
        TimeRunsOut(amy, away, yaw, [left[1]]);
        foreach (var (who, _) in left) PaidOnce(server, who, before[who], 450);
        Assert.That(News(amy), Does.Not.Contain("Your cut"));
    }

    [Test]
    public void NobodyGetsAnythingIfTheyreAllArrested()
    {
        using var server = new TestServer(null, On);
        var (amy, away, yaw, left) = DrivenOff(server, 900, ["Ben"], Near);
        Arrested(amy, away, yaw, left);
        CopOn(left[0].who);
        TimeRunsOut(amy, away, yaw, left);
        Assert.That(IsBusted(left[0].body), "they didn't get him in time");
        foreach (var p in new[] { amy, left[0].who }) Assert.That(News(p), Does.Not.Contain("Your cut"));
        Assert.That(Owed(server), Is.Zero);
    }

    [Test]
    public void AnEmptyVanIsNothingToSplit()
    {
        using var server = new TestServer(null, On);
        var (amy, away, yaw, left) = DrivenOff(server, 0, ["Ben"]);
        Arrested(amy, away, yaw, left);
        TimeRunsOut(amy, away, yaw, left);
        Assert.That(News(left[0].who), Does.Not.Contain("Your cut"));
    }

    /// <summary>The server goes down with the two of them still in there, which ends it for them.</summary>
    [Test]
    public void ARestartInTheMiddlePaysThemOnce()
    {
        using var server = new TestServer(null, On);
        var (amy, away, yaw, left) = DrivenOff(server, 900, ["Ben", "Cal"]);
        var before = left.ToDictionary(l => l.who, l => Bank(l.who));
        Arrested(amy, away, yaw, left);
        for (int i = 0; i < 2; i++)
        {
            server.Stop();
            // And one where the driver was still being chased, so nobody was arrested for it.
            server.Sql("INSERT INTO crew_owed (incident, leader, worth, shares, ready) VALUES ('x', $0, 5000, $1, 0)", amy.Id, $"{amy.Id},{left[0].who.Id}");
            server.Start();
            for (var waited = Stopwatch.StartNew(); Owed(server) > 0; Thread.Sleep(200)) Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(15), "they never got it");
            foreach (var (who, _) in left)
                if (i == 0) PaidOnce(server, who, before[who], 450);
                else Assert.That((News(who), Bank(who)), Is.EqualTo(("", before[who] + 450)), "and that's all of it");
        }
    }

    /// <summary>With nobody left on the job there's nothing new about it: the police have the van, and what's in it.</summary>
    [Test]
    public void ThePoliceKeepItWhenNobodysLeftBehind()
    {
        using var server = new TestServer(null, On);
        var (amy, away, yaw, left) = DrivenOff(server, 900, ["Ben"]);
        amy.Need("POST", "/crew/end"); // which has Ben out of there, and he's not been arrested
        Arrested(amy, away, yaw, []);
        Assert.That(Owed(server), Is.Zero);
        Assert.That(News(left[0].who), Does.Not.Contain("Your cut"));
    }
}
