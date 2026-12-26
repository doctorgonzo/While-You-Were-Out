using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Somebody's game goes quiet where people can see them. (docs/plan-seamless.md)</summary>
public sealed class QuittingTests
{
    static JsonElement Here(Player p, Vector2 stands, (Vector2 at, float yaw) van, string how = "foot")
    {
        var (x, z) = Road.From(stands.X, stands.Y);
        var (vanX, vanZ) = Road.From(van.at.X, van.at.Y);
        return p.Need("POST", "/street/here", new { how, time = Environment.TickCount64 / 1000.0, x, y = 0, z, yaw = 0, pitch = 0, flags = 0, vanX, vanZ, vanYaw = van.yaw, moves = 0 });
    }

    static (Vector2 at, float yaw) Along(float along, float left = 2.95f) => (Road.At(along, left), Road.Turned(along, 270));

    readonly record struct Look(string How, Vector2 Body, Vector2 Van, bool Away, double Time);

    static Look? Seen(JsonElement here, int key) => here.GetProperty("others").EnumerateArray().Where(o => o.GetProperty("key").GetInt32() == key).Select(o => (Look?)new Look(o.GetProperty("how").GetString(),
        Road.At(o.GetProperty("x").GetSingle(), o.GetProperty("z").GetSingle()), Road.At(o.GetProperty("vanX").GetSingle(), o.GetProperty("vanZ").GetSingle()), o.GetProperty("away").GetBoolean(), o.GetProperty("time").GetDouble())).SingleOrDefault();

    static int KeyOf(JsonElement here) => here.GetProperty("others").EnumerateArray().Single().GetProperty("key").GetInt32();

    /// <summary>A straight bit of the main road, with nobody living on it who matters.</summary>
    const float Middle = 60;

    [Test]
    public void TheWayOutNeverJumps()
    {
        for (int lot = 0; lot < 62; lot++)
        {
            var (at, yaw) = Parking.Outside(lot);
            var drive = Departure.Drive(at, yaw);
            Assert.That(drive, Is.Not.Null, $"lot {lot}");
            var walk = Departure.Walk(at);
            Assert.That(walk, Is.Not.Null, $"lot {lot}");
            foreach (var (way, fastest) in new[] { (drive, 11f), (walk, 1.6f) })
            {
                var was = way.At(0).at;
                Assert.That(Vector2.Distance(was, at), Is.LessThan(0.1f));
                for (float t = 0.2f; t < Math.Min(90, way.Takes); t += 0.2f)
                {
                    var now = way.At(t).at;
                    Assert.That(Vector2.Distance(was, now), Is.LessThan(fastest * 0.2f + 0.05f), $"lot {lot}, after {t:0.0} seconds");
                    was = now;
                }
            }
            for (float t = 0; t < Math.Min(60, drive.Takes); t += 0.5f) Assert.That(Road.IsTarmac(drive.At(t).at, 0.8f), $"lot {lot}, off the road after {t:0.0} seconds");
        }
    }

    /// <summary>They stand there for a minute, and then they go over to the van and drive off, or walk if it's nowhere near.</summary>
    [Test]
    public void WhoeverQuitsGoesOffOutOfSight([Values] bool vanNear, [Values] bool bodies)
    {
        using var server = bodies ? new TestServer(null, "--bodiesStay", "true") : new TestServer();
        var (ben, watcher) = (server.Join("Ben"), server.Join("Watcher"));
        var van = Along(vanNear ? Middle + 8 : Middle + 60);
        var stands = Road.At(Middle, 5);
        var mine = Along(Middle - 20, -2.95f);
        var eyes = Road.At(Middle, -5);
        Here(ben, stands, van);
        int key = KeyOf(Here(watcher, eyes, mine));
        var quit = Stopwatch.StartNew();
        Look? was = null;
        double wasAt = 0;
        bool walked = false, drove = false;
        for (; ; Thread.Sleep(200))
        {
            double t = quit.Elapsed.TotalSeconds;
            Assert.That(t, Is.LessThan(vanNear ? 130 : 220), "they never left");
            // The watcher stays put, and only loses sight of them because they've gone.
            var look = Seen(Here(watcher, eyes, mine), key);
            if (look is not { } now)
            {
                Assert.That(t, Is.GreaterThan(60), "gone in front of somebody");
                Assert.That(was, Is.Not.Null);
                Assert.That(Vector2.Distance(vanNear ? was.Value.Van : was.Value.Body, eyes), Is.GreaterThan(120), "gone in front of somebody");
                break;
            }
            if (t < 58)
            {
                Assert.That(now.How, Is.EqualTo("foot"));
                Assert.That(Vector2.Distance(now.Body, stands), Is.LessThan(0.1f), $"after {t:0.0} seconds");
                if (t > 6) Assert.That(now.Away, "so they're nothing to bump into");
            }
            if (was is { } before)
            {
                float gap = (float)(t - wasAt) + 0.5f;
                if (now.How == "foot" && before.How == "foot") Assert.That(Vector2.Distance(now.Body, before.Body), Is.LessThan(1.7f * gap + 0.1f));
                Assert.That(Vector2.Distance(now.Van, before.Van), Is.LessThan(11.5f * gap + 0.1f));
                Assert.That(now.Time, Is.GreaterThanOrEqualTo(before.Time));
            }
            walked |= now.How == "foot" && Vector2.Distance(now.Body, stands) > 2;
            drove |= now.How == "van";
            if (!vanNear && now.How == "in") break; // they've walked out of sight, and the van's still there to look at
            (was, wasAt) = (now, t);
        }
        Assert.That(walked);
        Assert.That(drove, Is.EqualTo(vanNear));
        if (!vanNear) Assert.That(Vector2.Distance(was.Value.Body, eyes), Is.GreaterThan(120));
    }

    [Test]
    public void ABadConnectionLooksLikeStandingStill()
    {
        using var server = new TestServer();
        var (ben, watcher) = (server.Join("Ben"), server.Join("Watcher"));
        var van = Along(Middle + 8);
        var stands = Road.At(Middle, 5);
        var mine = Along(Middle - 20, -2.95f);
        Here(ben, stands, van);
        int key = KeyOf(Here(watcher, Road.At(Middle, -5), mine));
        for (var quit = Stopwatch.StartNew(); quit.Elapsed.TotalSeconds < 25; Thread.Sleep(300))
            Assert.That(Seen(Here(watcher, Road.At(Middle, -5), mine), key) is { How: "foot" } look && Vector2.Distance(look.Body, stands) < 0.1f, $"after {quit.Elapsed.TotalSeconds:0.0} seconds");
        Assert.That(Here(ben, stands, van).GetProperty("put").ValueKind, Is.EqualTo(JsonValueKind.Null));
        var back = Seen(Here(watcher, Road.At(Middle, -5), mine), key);
        Assert.That(back is { How: "foot", Away: false } it && Vector2.Distance(it.Van, van.at) < 0.1f, "as if nothing had happened");
        Assert.That(server.Said, Does.Not.Contain("jumped from"));
    }

    /// <summary>Nobody's there to see it, so there's nothing left of them for whoever comes by next.</summary>
    [Test]
    public void WithNobodyAroundTheyreJustGone()
    {
        using var server = new TestServer();
        var (ben, watcher) = (server.Join("Ben"), server.Join("Watcher"));
        var far = Enumerable.Range(0, 62).Select(Parking.Outside).First(s => Vector2.Distance(s.at, Road.At(Middle, 0)) > 160);
        Here(ben, Road.At(Middle, 5), Along(Middle + 8));
        for (var quit = Stopwatch.StartNew(); quit.Elapsed.TotalSeconds < 14; Thread.Sleep(500)) Here(watcher, far.at, far);
        Assert.That(Here(watcher, Road.At(Middle, -5), Along(Middle - 20, -2.95f)).GetProperty("others").GetArrayLength(), Is.Zero);
    }

    /// <summary>With the police after them, they don't get to go anywhere. They're still caught, the same as before.</summary>
    [Test]
    public void QuittingDoesntGetYouAwayFromThePolice()
    {
        using var server = new TestServer(null, "--rules:policePercent", "25");
        var (robber, neighbor, van) = Chased(server);

        var before = Here(neighbor, van.at, van).GetProperty("others").EnumerateArray().Single(o => o.GetProperty("how").GetString() == "van");
        int key = before.GetProperty("key").GetInt32();
        var stood = Seen(Here(neighbor, van.at, van), key).Value.Van;
        long Bounty() => (long)server.Sql("SELECT bounty FROM money WHERE account = $0", robber.Id)[0][0];
        Assert.That(Bounty(), Is.GreaterThan(0));
        var quit = Stopwatch.StartNew();
        for (; Bounty() > 0; Thread.Sleep(200))
        {
            Assert.That(quit.Elapsed.TotalSeconds, Is.LessThan(40), "they were never arrested");
            Assert.That(Seen(Here(neighbor, van.at, van), key) is { How: "van" } look && Vector2.Distance(look.Van, stood) < 0.1f || Bounty() == 0, $"after {quit.Elapsed.TotalSeconds:0.0} seconds");
        }
        Assert.That(Here(robber, van.at, van).GetProperty("cell").GetProperty("on").GetBoolean(), "and that's where they are when they come back");
    }

    /// <summary>
    /// Nobody's after them. They only go quiet, each a moment after the last, and whoever's looking is asking all the time. The server used to forget
    /// somebody for good if it tidied up just before it had noticed that they'd quit.
    /// </summary>
    [Test]
    public void NobodyWhoQuitsIsMissedForAMoment()
    {
        const int many = 10;
        using var server = new TestServer();
        var watcher = server.Join("Watcher");
        var quitters = Enumerable.Range(0, many).Select(i => server.Join($"Quits {i}")).ToArray();
        var (eyes, mine) = (Road.At(Middle, -5), Along(Middle - 20, -2.95f));
        void Stands(int i) => Here(quitters[i], Road.At(Middle - 10 + 2 * i, 5), Along(Middle + 10 + 7 * i));
        for (int i = 0; i < many; i++) Stands(i);
        var keys = Here(watcher, eyes, mine).GetProperty("others").EnumerateArray().Select(o => o.GetProperty("key").GetInt32()).ToArray();
        Assert.That(keys, Has.Length.EqualTo(many));
        for (int i = 0; i < many; i++, Thread.Sleep(130)) Stands(i);
        int looks = 0;
        for (var quit = Stopwatch.StartNew(); quit.Elapsed.TotalSeconds < 10; Thread.Sleep(30))
        {
            var here = Here(watcher, eyes, mine);
            var gone = keys.Where(k => Seen(here, k) is not { How: "foot" }).ToArray();
            Assert.That(gone, Is.Empty, $"missing after {quit.Elapsed.TotalSeconds:0.00} seconds");
            looks++;
        }
        Assert.That(looks, Is.GreaterThan(80), "it wasn't looking often enough");
    }

    /// <summary>However they're standing, they go around their van and not through it, and everybody's game can show them climb in from there.</summary>
    [Test]
    public void TheyWalkAroundTheirVanToGetIn()
    {
        var van = Road.At(Middle, -3);
        foreach (float yaw in new[] { 0f, 37, 90, 215 })
            for (int turn = 0; turn < 360; turn += 10)
                foreach (bool blocked in new[] { false, true })
                {
                    float a = turn * MathF.PI / 180;
                    var feet = van + new Vector2(MathF.Sin(a), MathF.Cos(a)) * 5;
                    string where = $"facing {yaw}, standing at {turn}, blocked {blocked}";
                    Vector2? shut = blocked ? Departure.ToVan(feet, van, yaw).At(1000).at : null;
                    var way = Departure.ToVan(feet, van, yaw, at => shut is { } no && Vector2.Distance(at, no) < 0.5f);
                    var last = feet;
                    for (float t = 0; t < way.Takes + 0.1f; t += 0.05f)
                    {
                        var at = way.At(t).at;
                        Assert.That(Vector2.Distance(at, last), Is.LessThan(0.3f), where);
                        Assert.That(Parking.IsAt(van, yaw, at, 0), Is.False, where);
                        last = at;
                    }
                    if (shut is { } other) Assert.That(Vector2.Distance(last, other), Is.GreaterThan(2), where);
                    float r = yaw * MathF.PI / 180;
                    Vector2 ahead = new(MathF.Sin(r), MathF.Cos(r)), right = new(ahead.Y, -ahead.X);
                    var climb = Boarding.Van(new Vector3(Vector2.Dot(last - van, right), 0, Vector2.Dot(last - van, ahead)), 0);
                    Assert.That(climb, Is.Not.Null, where);
                    Assert.That(climb.Takes, Is.LessThan(2.5f), where);
                }
        Assert.That(Departure.ToVan(van + new Vector2(5, 0), van, 0, _ => true), Is.Null, "blocked on both sides, they walk instead");
    }

    /// <summary>They quit with the police after them, and whoever's looking sees them driven off to the jail. (JailRides.SeenRiding)</summary>
    [Test]
    public void WhoeversArrestedAfterQuittingIsSeenTakenAway()
    {
        using var server = new TestServer(null, "--rules:policePercent", "25", "--jailRide", "true");
        var (robber, neighbor, van) = Chased(server);
        int key = Here(neighbor, van.at, van).GetProperty("others").EnumerateArray().Single(o => o.GetProperty("how").GetString() == "van").GetProperty("key").GetInt32();
        var beside = van.at;
        Vector2? last = null;
        int rode = 0;
        bool caught = false;
        for (var quit = Stopwatch.StartNew(); ; Thread.Sleep(150))
        {
            Assert.That(quit.Elapsed.TotalSeconds, Is.LessThan(110), "it never got there");
            var here = Here(neighbor, beside, van);
            var look = Seen(here, key);
            caught = caught || (long)server.Sql("SELECT bounty FROM money WHERE account = $0", robber.Id)[0][0] == 0;
            if (look is not { How: not "in" } now)
            {
                Assert.That(rode, Is.GreaterThan(20), $"gone in front of somebody after {quit.Elapsed.TotalSeconds:0.0} seconds");
                break;
            }
            if (now.How != "ride") continue;
            Assert.That(caught);
            if (last is { } before) Assert.That(Vector2.Distance(now.Body, before), Is.LessThan(20), "a jump");
            if (!here.GetProperty("cars").EnumerateArray().Any(c => c.GetProperty("after").GetInt32() == key))
            {
                // Unless it's only now let them out. They're looked in on a few times a second, so it can say so first.
                Assert.That(Vector2.Distance(now.Body, Jail.DoorOut), Is.LessThan(40), $"in no police car after {quit.Elapsed.TotalSeconds:0.0} seconds, {rode} looks in");
                (last, rode) = (now.Body, rode + 1);
                continue;
            }
            (last, beside) = (now.Body, now.Body + new Vector2(4, 0));
            rode++;
        }
        Assert.That(Vector2.Distance(last.Value, Jail.DoorOut), Is.LessThan(40), "all the way to the jail");
        Assert.That(Here(robber, van.at, van).GetProperty("cell").GetProperty("on").GetBoolean());
    }

    /// <summary>They're in the back of the car already when they quit, and it doesn't empty itself on the way.</summary>
    [Test]
    public void QuittingInThePoliceCarLeavesThemInIt([Values] bool beforeItComes)
    {
        using var server = new TestServer(null, "--jailRide", "true");
        var (boss, friend) = (server.Join("Boss"), server.Join("Friend"));
        server.Stop();
        File.WriteAllLines(Path.Combine(server.Folder, "operators.txt"), server.Sql("SELECT provider, subject FROM accounts").Select(r => $"{r[0]}:{r[1]}"));
        server.Start();
        // From the farthest off there is, so it's a long way.
        var from = Enumerable.Range(0, 62).Select(Parking.Outside).MaxBy(s => new JailRide(s.at).Takes);
        Here(boss, from.at, from);
        int key = KeyOf(Here(friend, from.at, Along(Middle)));
        boss.Need("POST", "/operator/test", new { what = "station", kind = (string)null, n = 0, on = false });
        for (var began = Stopwatch.StartNew(); began.Elapsed.TotalSeconds < (beforeItComes ? 2 : new JailRide(from.at, null, true).Arrives + 2); Thread.Sleep(200)) Here(boss, from.at, from);
        var beside = from.at;
        Vector2 last = default;
        int looks = 0, waits = 0;
        for (var quit = Stopwatch.StartNew(); ; Thread.Sleep(150))
        {
            Assert.That(quit.Elapsed.TotalSeconds, Is.LessThan(90), "it never got there");
            var here = Here(friend, beside, Along(Middle));
            var car = here.GetProperty("cars").EnumerateArray().Where(c => c.GetProperty("lot").GetInt32() == -1).Select(c => (JsonElement?)c).SingleOrDefault();
            if (car is not { } police || police.GetProperty("after").GetInt32() != key) break; // it's got there
            var at = new Vector2(police.GetProperty("x").GetSingle(), police.GetProperty("z").GetSingle());
            string when = $"after {quit.Elapsed.TotalSeconds:0.0} seconds";
            var them = here.GetProperty("others").EnumerateArray().Where(o => o.GetProperty("key").GetInt32() == key).Select(o => (JsonElement?)o).SingleOrDefault();
            Assert.That(them, Is.Not.Null, when);
            if (them.Value.GetProperty("cuffed").GetBoolean())
            {
                // Out of the van, by the curb, till it's there.
                Assert.That(looks, Is.Zero, when);
                Assert.That(them.Value.GetProperty("how").GetString(), Is.EqualTo("foot"), when);
                Assert.That(Vector2.Distance(Seen(here, key).Value.Body, from.at), Is.LessThan(4), when);
                waits++;
                continue;
            }
            beside = at + new Vector2(4, 0);
            Assert.That((them.Value.GetProperty("how").GetString(), them.Value.GetProperty("taken").GetInt32()), Is.EqualTo(("ride", police.GetProperty("id").GetInt32())), when);
            if (quit.Elapsed.TotalSeconds > 6 && looks > 6) Assert.That(Vector2.Distance(Seen(here, key).Value.Body, at), Is.LessThan(12), when);
            last = at;
            looks++;
        }
        Assert.That(looks, Is.GreaterThan(60), "long enough to have been missed");
        Assert.That(waits, beforeItComes ? Is.GreaterThan(10) : Is.Zero);
        Assert.That(Vector2.Distance(last, Jail.DoorOut), Is.LessThan(40));
        Assert.That(Here(boss, from.at, from).GetProperty("cell").GetProperty("on").GetBoolean());
    }

    /// <summary>Drives off with something while the police are there, so they come after them.</summary>
    static (Player robber, Player neighbor, (Vector2 at, float yaw) van) Chased(TestServer server)
    {
        var (owner, robber, neighbor) = (server.Join("Owner"), server.Join("Robber"), server.Join("Neighbor"));
        var house = DemoHouse.Create();
        house.Proved = true;
        owner.MoveIn(HouseFile.Write(house));
        var body = robber.Rob(owner);
        ServerTests.WalkIn(body);
        ServerTests.StealJewelry(body);
        foreach (var (x, z) in new[] { (9.4f, 5.5f), (9.4f, 4f), (8.5f, 2.2f), (8.5f, 1.2f), (8.5f, -4.5f), (5f, -4.5f), (5f, -3.5f) })
            for (int tries = 0; tries < 3 && !body.Walk(x, z); tries++) { }
        var van = Parking.Outside(owner.Lot);
        bool Arrived() => Here(neighbor, van.at, van).GetProperty("police").EnumerateArray().Any(p => p.GetProperty("lot").GetInt32() == owner.Lot && p.GetProperty("cops").GetArrayLength() > 0);
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 60 && !Arrived();) body.Stay(0.1f);
        Here(robber, van.at, van, "van");
        Assert.That(body.Send("drive"), Has.Some.StartsWith("over Escaped"));
        Assert.That(Here(robber, van.at, van, "van").GetProperty("chase").GetProperty("on").GetBoolean());
        return (robber, neighbor, van);
    }
}
