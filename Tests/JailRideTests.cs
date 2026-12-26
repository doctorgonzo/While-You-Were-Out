using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The ride to the jail in the back of a police car. (docs/plan-seamless.md, step 4)</summary>
public sealed class JailRideTests
{
    static readonly string[] On = ["--jailRide", "true"];
    static readonly Vector2 Near = Road.Lot(63).at; // the shortest ride there is

    static JsonElement Here(Player p, Vector2 at, string how = "foot")
    {
        var (along, left) = Road.From(at.X, at.Y);
        return p.Need("POST", "/street/here", new { how, time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw = 90, pitch = 0, flags = 0, vanX = 40, vanZ = -3, vanYaw = 90, moves = 0 });
    }

    static JsonElement? Get(JsonElement here, string what) => here.GetProperty(what) is { ValueKind: JsonValueKind.Object } it ? it : null;
    static Vector2 OnRoad(JsonElement o) => Road.At(o.GetProperty("x").GetSingle(), o.GetProperty("z").GetSingle());
    static Vector2 OnMap(JsonElement o) => new(o.GetProperty("x").GetSingle(), o.GetProperty("z").GetSingle());
    static JsonElement? Car(JsonElement here) => here.GetProperty("cars").EnumerateArray().Where(c => c.GetProperty("lot").GetInt32() == -1).Select(c => (JsonElement?)c).SingleOrDefault();
    static JsonElement? Seen(JsonElement here, int key) => here.GetProperty("others").EnumerateArray().Where(o => o.GetProperty("key").GetInt32() == key).Select(o => (JsonElement?)o).SingleOrDefault();

    static void Arrest(Player p, Vector2 at)
    {
        Here(p, at);
        p.Need("POST", "/operator/test", new { what = "station", kind = (string)null, n = 0, on = false });
    }

    static void EverybodyRunsIt(TestServer server)
    {
        server.Stop();
        File.WriteAllLines(Path.Combine(server.Folder, "operators.txt"), server.Sql("SELECT provider, subject FROM accounts").Select(r => $"{r[0]}:{r[1]}"));
        server.Start();
    }

    [Test]
    public void EveryArrestGetsToTheJail()
    {
        // From in front of every lot, from the back of it, and from anywhere along any road.
        var from = Enumerable.Range(0, 64).SelectMany(l => new[] { Road.Lot(l).at, Road.At(Road.From(Road.Lot(l).at.X, Road.Lot(l).at.Y).along, 0) }).ToList();
        for (int lot = 0; lot < 64; lot++)
            foreach (int way in new[] { 1, -1 })
                if (Road.Step(Road.From(Road.Lot(lot).at.X, Road.Lot(lot).at.Y).along, way, 23) is { } on) from.Add(Road.At(on.along, way * 3));
        foreach (var start in from.Where(JailRide.Needed))
        {
            var ride = new JailRide(start);
            Assert.That(ride.Takes, Is.InRange(5, 60), $"{start}");
            Assert.That(Vector2.Distance(ride.At(0).at, start), Is.LessThan(40), $"{start}");
            Assert.That(Vector2.Distance(ride.At(ride.Takes).at, Jail.DoorOut), Is.LessThan(25), $"{start}");
            Assert.That(ride.At(ride.Takes).speed, Is.Zero);
            var was = ride.At(0);
            for (float s = 0.05f; s < ride.Over; s += 0.05f)
            {
                var now = ride.At(s);
                string when = $"{start}, {s:0.0} of {ride.Takes:0.0} seconds, at {now.at}";
                Assert.That(now.speed, Is.InRange(0, JailRide.Speed + 0.01f), when);
                Assert.That(Vector2.Distance(was.at, now.at), Is.LessThan(JailRide.Speed * 0.05f + 0.05f), when);
                Assert.That(Road.IsTarmac(now.at, 1), when);
                if (now.speed > 1) Assert.That(Math.Abs((now.yaw - was.yaw + 540) % 360 - 180), Is.LessThan(12), when);
                was = now;
            }
        }
    }

    [Test]
    public void SomebodyCaughtAtTheJailIsWalkedIn()
    {
        Assert.That(JailRide.Needed(Jail.DoorOut), Is.False);
        using var server = new TestServer(null, On);
        var boss = server.Join("Runs it");
        Arrest(boss, Jail.DoorOut - new Vector2(0, 3));
        var here = Here(boss, Jail.DoorOut);
        Assert.That(Get(here, "ride"), Is.Null);
        Assert.That(Get(here, "cell"), Is.Not.Null);
    }

    [Test]
    public void ItsOffUntilTheGameCanShowIt()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        Arrest(boss, Near);
        var here = Here(boss, Near);
        Assert.That(Get(here, "ride"), Is.Null);
        Assert.That(Get(here, "cell"), Is.Not.Null);
        Assert.That(Car(here), Is.Null);
    }

    [Test]
    public void AnArrestIsSeenAllTheWayToTheJail()
    {
        using var server = new TestServer(null, On);
        var (boss, friend) = (server.Join("Runs it"), server.Join("Friend"));
        Here(boss, Near);
        int key = Here(friend, Near).GetProperty("others")[0].GetProperty("key").GetInt32();
        Arrest(boss, Near);
        var began = Stopwatch.StartNew();
        float seconds = 0, takes = 0;
        int id = 0, looks = 0;
        var beside = Near;
        for (; ; Thread.Sleep(150))
        {
            Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(60), "never got there");
            // Whatever their game says, they're in the car.
            var mine = Here(boss, Near, new[] { "foot", "van", "home", "in" }[looks % 4]);
            if (Get(mine, "ride") is not { } ride) break;
            (id, takes) = (ride.GetProperty("id").GetInt32(), ride.GetProperty("takes").GetSingle());
            float left = Get(mine, "cell").Value.GetProperty("seconds").GetInt32();
            Assert.That(seconds == 0 || left == seconds, "their time starts when they get there");
            seconds = left;
            if (ride.GetProperty("left").GetSingle() < 1) continue; // it could get there between one look and the next

            var theirs = Here(friend, beside); // along the street with it
            var them = Seen(theirs, key);
            var car = Car(theirs);
            Assert.That(them != null && car != null, $"out of sight after {began.Elapsed.TotalSeconds:0.0} seconds");
            Assert.That((them.Value.GetProperty("how").GetString(), them.Value.GetProperty("taken").GetInt32(), them.Value.GetProperty("driver").GetInt32()), Is.EqualTo(("ride", id, 0)));
            Assert.That((car.Value.GetProperty("id").GetInt32(), car.Value.GetProperty("after").GetInt32(), car.Value.GetProperty("siren").GetBoolean()), Is.EqualTo((id, key, true)));
            Assert.That(Vector2.Distance(OnRoad(them.Value), OnMap(car.Value)), Is.LessThan(12), "that far is what it drives between one and the other");
            beside = OnMap(car.Value) + new Vector2(4, 0);
            looks++;
        }
        Assert.That(looks, Is.GreaterThan(30));
        Assert.That(began.Elapsed.TotalSeconds, Is.InRange(takes - 1, takes + 4));

        // Then they're in their cell, the van's outside, and the car goes on its way with nobody in it.
        var cell = Get(Here(boss, Near), "cell").Value;
        var after = Here(friend, Jail.DoorOut - new Vector2(0, 5));
        var inside = Seen(after, key).Value;
        Assert.That(Jail.IsInCell(cell.GetProperty("cell").GetInt32(), OnRoad(inside)));
        Assert.That(inside.GetProperty("taken").GetInt32(), Is.Zero);
        Assert.That(Vector2.Distance(Road.At(inside.GetProperty("vanX").GetSingle(), inside.GetProperty("vanZ").GetSingle()), Road.At(Jail.VanAlong, Jail.VanLeft)), Is.LessThan(8));
        Assert.That((Car(after)?.GetProperty("siren").GetBoolean(), Car(after)?.GetProperty("after").GetInt32()), Is.EqualTo((false, 0)));
        for (began.Restart(); Car(Here(friend, Jail.DoorOut - new Vector2(0, 5))) != null; Thread.Sleep(300)) Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(40), "it never left");
        boss.Need("POST", "/station/pay");
        Assert.That(server.Said, Does.Not.Contain("jumped from by lot 63"), "being taken away isn't cheating");
    }

    [Test]
    public void ThereIsNoWayOutOfTheRide()
    {
        using var server = new TestServer(null, On);
        var (boss, quits, friend) = (server.Join("Runs it"), server.Join("Quits"), server.Join("Friend"));
        EverybodyRunsIt(server);
        var far = Road.Lot(14).at;
        Here(friend, far);
        Arrest(boss, far);
        Assert.That(Get(Here(boss, far), "ride"), Is.Not.Null);
        Assert.That(boss.Ask("POST", "/station/pay"), Is.EqualTo((400, "\"Not until you get there.\"")));
        foreach (string path in new[] { $"/street/{friend.Lot}/rob", "/crew/ride", "/work/start", "/station/free", "/station/open" })
            Assert.That(boss.Ask("POST", path, new { kind = 0, seat = 1, cell = 0, what = "lever" }).text, Does.Contain("locked up"), path);

        // A few seconds later, it's a car of its own. A few seconds without their game, and they're still in it. Any longer, and they're in the cell.
        Thread.Sleep(5500);
        Here(boss, far);
        Arrest(quits, far);
        int second = Get(Here(quits, far), "ride").Value.GetProperty("id").GetInt32();
        Assert.That(second, Is.Not.EqualTo(Get(Here(boss, far), "ride").Value.GetProperty("id").GetInt32()));
        Thread.Sleep(4000);
        Assert.That(Get(Here(quits, far), "ride")?.GetProperty("id").GetInt32(), Is.EqualTo(second));
        for (int i = 0; i < 11; i++, Thread.Sleep(1000)) Here(boss, far);
        var back = Here(quits, far);
        Assert.That(Get(back, "ride"), Is.Null);
        Assert.That(Get(back, "cell").Value.GetProperty("seconds").GetInt32(), Is.InRange(Jail.Sentence - 3, Jail.Sentence), "and none of it's served");

        // And after a restart on the way.
        Assert.That(Get(Here(boss, far), "ride"), Is.Not.Null);
        server.Stop();
        server.Start();
        var again = Here(boss, far);
        Assert.That(Get(again, "ride"), Is.Null);
        Assert.That(Get(again, "cell").Value.GetProperty("seconds").GetInt32(), Is.InRange(Jail.Sentence - 3, Jail.Sentence));
    }

    [Test]
    public void ThoseCaughtTogetherGoInTheSameCar()
    {
        using var server = new TestServer(null, On);
        var (boss, friend, other) = (server.Join("Runs it"), server.Join("Friend"), server.Join("Elsewhere"));
        EverybodyRunsIt(server);
        Here(friend, Near + new Vector2(5, 0));
        Here(other, Road.Lot(14).at);
        Arrest(boss, Near);
        Arrest(friend, Near + new Vector2(5, 0));
        Arrest(other, Road.Lot(14).at);
        int Ride(Player p) => Get(Here(p, Near), "ride").Value.GetProperty("id").GetInt32();
        Assert.That(Ride(friend), Is.EqualTo(Ride(boss)));
        Assert.That(Ride(other), Is.Not.EqualTo(Ride(boss)));
        Assert.That(Car(Here(boss, Near)), Is.Not.Null, "one car, not two");
    }
}
