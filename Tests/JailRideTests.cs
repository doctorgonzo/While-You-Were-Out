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
            Assert.That(ride.At(JailRide.Loads).at, Is.EqualTo(ride.At(0).at), "it waits for them to get in");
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

    /// <summary>Where a police car's parked outside a lot, on the map, the way everybody's game shows it.</summary>
    static (Vector2 at, float yaw) Parked(int lot, bool otherWay, float behind)
    {
        var spot = Police.Coming(lot, StandIns.For(lot).Van, 0, otherWay, out float yaw, behind);
        return (Road.OutOfLot(lot, spot.X, spot.Z), (yaw + Road.Lot(lot).yaw + 360) % 360);
    }

    [Test]
    public void TheCarThatCameForThemIsTheOneThatTakesThem([Values(0, 1, 2)] int how)
    {
        var (otherWay, behind) = (how == 1, how == 2 ? BreakIn.SecondCar : 0);
        for (int lot = 0; lot < 64; lot++)
        {
            var (at, yaw) = Parked(lot, otherWay, behind);
            if (!JailRide.Needed(at)) continue;
            var ride = new JailRide(at, yaw);
            var plain = new JailRide(at);
            var inFront = StandIns.For(lot).Van;
            var van = Road.OutOfLot(lot, inFront.X, inFront.Z);
            float along = (Road.Lot(lot).yaw + 90) * MathF.PI / 180;
            var vanWay = new Vector2(MathF.Sin(along), MathF.Cos(along));
            Assert.That(Vector2.Distance(ride.At(0).at, at), Is.LessThan(0.05f), $"lot {lot}");
            Assert.That(Turn(ride.At(0).yaw, yaw), Is.LessThan(0.5f), $"lot {lot}");
            Assert.That(ride.At(JailRide.Loads).at, Is.EqualTo(ride.At(0).at), "it waits for them to get in");
            Assert.That(ride.Takes, Is.LessThan(plain.Takes + 14), $"lot {lot} takes the long way");
            Assert.That(Vector2.Distance(ride.At(ride.Takes).at, plain.At(plain.Takes).at), Is.LessThan(1.1f), $"lot {lot}");
            var was = ride.At(0);
            for (float s = 0.02f; s < ride.Over; s += 0.02f)
            {
                var now = ride.At(s);
                string when = $"lot {lot}, {s:0.00} of {ride.Takes:0.0} seconds, at {now.at}, turned {now.yaw:0}, {now.speed:0.0} m/s";
                Assert.That(Vector2.Distance(was.at, now.at), Is.LessThan(JailRide.Speed * 0.02f + 0.03f), when);
                Assert.That(Turn(now.yaw, was.yaw), Is.LessThan(6), when);
                Assert.That(Road.IsTarmac(now.at, Vector2.Distance(now.at, at) < 20 ? 0.6f : 1), when);
                if (s < 12) Assert.That(Overlap(now.at, now.yaw, 0.85f, 2.2f, van, vanWay, Parking.HalfWide, Parking.HalfLong), Is.False, "through their van: " + when);
                if (behind > 0 && s < 12) Assert.That(Overlap(now.at, now.yaw, 0.85f, 2.2f, Parked(lot, false, 0).at, vanWay, 0.85f, 2.2f), Is.False, "through the other police car: " + when);
                was = now;
            }
        }
        static float Turn(float a, float b) => Math.Abs(((a - b) % 360 + 540) % 360 - 180);
    }

    /// <summary>Two rectangles, by whether anything keeps them apart along either one's sides.</summary>
    static bool Overlap(Vector2 a, float yaw, float aWide, float aLong, Vector2 b, Vector2 bWay, float bWide, float bLong)
    {
        var aWay = new Vector2(MathF.Sin(yaw * MathF.PI / 180), MathF.Cos(yaw * MathF.PI / 180));
        Vector2 aSide = new(aWay.Y, -aWay.X), bSide = new(bWay.Y, -bWay.X), off = b - a;
        foreach (var axis in new[] { aWay, aSide, bWay, bSide })
            if (Math.Abs(Vector2.Dot(off, axis)) > Math.Abs(Vector2.Dot(aWay, axis)) * aLong + Math.Abs(Vector2.Dot(aSide, axis)) * aWide + Math.Abs(Vector2.Dot(bWay, axis)) * bLong + Math.Abs(Vector2.Dot(bSide, axis)) * bWide) return false;
        return true;
    }

    /// <summary>Through a real server, with somebody's van left right in its way, and everybody told the same thing about it.</summary>
    [Test]
    public void ItGoesAroundAPlayersVan()
    {
        using var server = new TestServer(null, "--jailRide", "true", "--testTraffic", "true");
        var (boss, friend) = (server.Join("Runs it"), server.Join("Friend"));
        EverybodyRunsIt(server);
        var ride = new JailRide(Near, null, true);
        // Halfway along the longest straight bit of the way there.
        float when = Enumerable.Range(0, 400).Select(i => ride.Arrives + JailRide.Loads + 3 + i * 0.1f).Where(s => s < ride.Takes - 3)
            .MinBy(s => Enumerable.Range(-20, 41).Max(i => Math.Abs(((ride.At(s + i * 0.1f).yaw - ride.At(s).yaw) % 360 + 540) % 360 - 180)));
        var (at, yaw, _) = ride.At(when);
        var (along, left) = Road.From(at.X, at.Y);
        JsonElement Blocks() => friend.Need("POST", "/street/here", new { how = "foot", time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left + 5, yaw = 90, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = yaw, moves = 0 });
        Blocks();
        Arrest(boss, Near);
        float most = 0, nearest = float.MaxValue;
        for (var began = Stopwatch.StartNew(); ; Thread.Sleep(80))
        {
            Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(ride.Takes + 30), "it never got there");
            var here = Here(boss, Near);
            Blocks();
            if (Get(here, "ride") is null) break;
            if (Car(here) is not { } car) continue;
            nearest = Math.Min(nearest, Vector2.Distance(OnMap(car), at));
            most = Math.Max(most, Math.Abs(car.GetProperty("side").GetSingle()));
            Assert.That(RideAround.Hits(OnMap(car), car.GetProperty("yaw").GetSingle(), at, yaw, Parking.HalfWide, Parking.HalfLong, -0.1f), Is.False, $"through the van at {began.Elapsed.TotalSeconds:0.0} seconds");
            // Where every game puts it, from what it's told.
            var drawn = RideAround.Beside(ride.At(car.GetProperty("so").GetSingle()), car.GetProperty("side").GetSingle(), car.GetProperty("leans").GetSingle());
            Assert.That(Vector2.Distance(drawn.at, OnMap(car)), Is.LessThan(0.3f));
        }
        Assert.That(nearest, Is.LessThan(6), "it never came by");
        Assert.That(most, Is.GreaterThan(1), "it never moved over");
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
            if (ride.GetProperty("comes").GetSingle() is > 0 and var comes)
            {
                // It isn't there yet, and they're standing where they were caught.
                if (comes < 0.5f) continue;
                var stands = Seen(Here(friend, Near), key).Value;
                Assert.That((stands.GetProperty("how").GetString(), stands.GetProperty("taken").GetInt32(), stands.GetProperty("cuffed").GetBoolean()), Is.EqualTo(("foot", 0, true)));
                Assert.That(Vector2.Distance(OnRoad(stands), Near), Is.LessThan(0.5f));
                continue;
            }
            if (ride.GetProperty("left").GetSingle() < 1) continue; // it could get there between one look and the next

            var theirs = Here(friend, beside); // along the street with it
            var them = Seen(theirs, key);
            var car = Car(theirs);
            Assert.That(them != null && car != null, $"out of sight after {began.Elapsed.TotalSeconds:0.0} seconds");
            Assert.That((them.Value.GetProperty("how").GetString(), them.Value.GetProperty("taken").GetInt32(), them.Value.GetProperty("driver").GetInt32()), Is.EqualTo(("ride", id, 0)));
            Assert.That((car.Value.GetProperty("id").GetInt32(), car.Value.GetProperty("after").GetInt32(), car.Value.GetProperty("siren").GetBoolean()), Is.EqualTo((id, key, true)));
            Assert.That(Vector2.Distance(OnRoad(them.Value), OnMap(car.Value)), Is.LessThan(12), "that far is what it drives between one and the other");
            // The friend's game works out the drive for itself.
            var drawn = new JailRide(new(car.Value.GetProperty("fromX").GetSingle(), car.Value.GetProperty("fromZ").GetSingle()), null, car.Value.GetProperty("comes").GetBoolean()).At(car.Value.GetProperty("so").GetSingle());
            Assert.That(Vector2.Distance(drawn.at, OnMap(car.Value)), Is.LessThan(0.3f), "and it's the same one");
            beside = OnMap(car.Value) + new Vector2(4, 0);
            looks++;
        }
        Assert.That(looks, Is.GreaterThan(30));
        Assert.That(began.Elapsed.TotalSeconds, Is.InRange(takes - 1, takes + 4));

        // Then they're in their cell, the van's still where they left it, since it can't come here with somebody looking, and the car goes on its way with nobody in it.
        var cell = Get(Here(boss, Near), "cell").Value;
        var after = Here(friend, Jail.DoorOut - new Vector2(0, 5));
        var inside = Seen(after, key).Value;
        Assert.That(Jail.IsInCell(cell.GetProperty("cell").GetInt32(), OnRoad(inside)));
        Assert.That(inside.GetProperty("taken").GetInt32(), Is.Zero);
        Assert.That(Vector2.Distance(Road.At(inside.GetProperty("vanX").GetSingle(), inside.GetProperty("vanZ").GetSingle()), Road.At(40, -3)), Is.LessThan(8));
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
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < new JailRide(far, null, true).Arrives + JailRide.Loads + 0.5f; Thread.Sleep(500)) Here(boss, far);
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

    [Test]
    public void ACarThatsLeavingDoesntWaitForAnybodyElse()
    {
        using var server = new TestServer(null, On);
        var (boss, friend) = (server.Join("Runs it"), server.Join("Friend"));
        EverybodyRunsIt(server);
        var by = Near + new Vector2(5, 0);
        Here(friend, by);
        Arrest(boss, Near);
        int first = Get(Here(boss, Near), "ride").Value.GetProperty("id").GetInt32();
        Thread.Sleep(TimeSpan.FromSeconds(new JailRide(Near, null, true).Arrives + JailRide.Loads + 0.7f));
        Arrest(friend, by);
        var ride = Get(Here(friend, by), "ride").Value;
        Assert.That(ride.GetProperty("id").GetInt32(), Is.Not.EqualTo(first));
        Assert.That(ride.GetProperty("comes").GetSingle(), Is.GreaterThan(1), "theirs isn't there yet");
    }

    [Test]
    public void TheClockIsSmoothHoweverTheNewsComes()
    {
        var luck = new Random(5);
        var clock = new RideClock(0);
        float real = 0, next = 0;
        for (int frame = 0; frame < 60 * 40; frame++)
        {
            const float dt = 1 / 60f;
            real += dt;
            if (real > next)
            {
                clock.Hear(real - (float)luck.NextDouble() * 0.1f); // it takes a moment to get here, and never the same one
                next = real + 0.1f + (float)luck.NextDouble() * 0.2f;
            }
            float was = clock.Now;
            clock.Run(dt);
            Assert.That((clock.Now - was) / dt, Is.InRange(0.84f, 1.16f), $"at {real:0.00}");
            Assert.That(clock.Now, Is.EqualTo(real).Within(0.3f));
        }
        clock.Hear(real + 0.6f);
        for (int frame = 0; frame < 60 * 5; frame++) clock.Run(1 / 60f);
        Assert.That(clock.Now, Is.EqualTo(real + 5.6f).Within(0.15f), "a little is made up");
        clock.Hear(20);
        clock.Run(0.1f);
        Assert.That(clock.Now, Is.EqualTo(20.1f).Within(0.01f), "and a lot is put right at once");
    }

    [Test]
    public void EverybodyInTheBackHasASeatOfTheirOwn()
    {
        int[] keys = [40, 7, 19];
        Assert.That(keys.Select(k => CopCar.SeatOf(keys, k, false)), Is.EqualTo(new[] { 2, 0, 1 }));
        Assert.That(keys.Select(k => CopCar.SeatOf(keys, k, true)), Is.EqualTo(new[] { 3, 1, 2 }), "the first one's yours");
        Assert.That(CopCar.SeatOf([1, 2, 3, 4, 5], 5, false), Is.EqualTo(-1), "and nobody sits on the driver");
    }

    /// <summary>With the real model. If that's ever changed, this says whether the inside still fits.</summary>
    [Test]
    public void YouCanSeeOutOfThePoliceCarAndIntoIt()
    {
        var (points, triangles) = WheelCutTests.Biggest("police_car");
        float removed = 0;
        for (int i = 0; i < triangles.Count; i += 3)
        {
            Vector3 a = points[triangles[i]], b = points[triangles[i + 1]], c = points[triangles[i + 2]];
            if (!CopCar.IsSide(a, b, c)) continue;
            if (new[] { a, b, c }.All(p => p.Y > 0.35f && p.Y < CopCar.Sill - 0.01f && Math.Abs(p.Z) < 1.25f)) continue; // the doors have backs of their own
            if (new[] { a, b, c }.All(p => p.Y > CopCar.Sill - 0.01f && p.Y < CopCar.Lintel + 0.01f)) continue; // and so do the windows
            removed += Vector3.Cross(b - a, c - a).Length() / 2;
        }
        float panels = CopCar.Panels().Sum(p => (p.Front - p.Back) * (p.HighBack - p.LowBack + p.HighFront - p.LowFront) / 2), windows = CopCar.Windows.Sum(w => (w.Y - w.X) * (CopCar.Lintel - CopCar.Sill));
        Assert.That(removed, Is.EqualTo(2 * (panels + windows)).Within(0.03f), "what's put in isn't what came out");
        foreach (var window in CopCar.Windows)
            Assert.That(points.Count(p => Math.Abs(Math.Abs(p.X) - CopCar.Side) < 0.01f && (Math.Abs(p.Z - window.X) < 0.01f || Math.Abs(p.Z - window.Y) < 0.01f) && Math.Abs(p.Y - CopCar.Sill) < 0.01f), Is.GreaterThanOrEqualTo(4), "a hole where there's no window");
        foreach (var p in CopCar.Panels())
        {
            Assert.That(p.HighBack, Is.GreaterThan(p.LowBack));
            Assert.That(p.HighFront, Is.GreaterThan(p.LowFront));
        }
        Assert.That(CopCar.Panels().Sum(p => p.Front - p.Back), Is.EqualTo(4.7f + 0.66f + 0.7f).Within(0.001f), "all of it, and twice at a window");

        bool Clear(Vector3 from, Vector3 to) => !CopCar.Inside.Any(b => Hits(from, to - from, b));
        var eyes = CopCar.Eyes;
        Assert.That(CopCar.Inside.Any(b => Vector3.Abs(eyes - b.Middle) is var off && off.X < b.Size.X / 2 + 0.1f && off.Y < b.Size.Y / 2 + 0.1f && off.Z < b.Size.Z / 2 + 0.1f), Is.False, "their eyes are in something");
        Assert.That(Clear(eyes, new(8, 1, -0.5f)), "the window next to them");
        Assert.That(Clear(eyes, new(-8, 1, -0.5f)), "the one across from them");
        Assert.That(Clear(eyes, new(0.25f, 1.35f, -8)), "the back window");
        Assert.That(Enumerable.Range(0, 40).Count(i => Clear(eyes, new(-4 + i * 0.2f, 1.2f, 9))), Is.GreaterThan(15), "up ahead, between the bars");
        foreach (int side in new[] { 0, 1 })
            Assert.That(Clear(new(CopCar.Seats[side].X > 0 ? 5 : -5, 1.6f, -0.6f), CopCar.Seats[side] + new Vector3(0, 0.85f, -0.05f)), "from the sidewalk");
        // Somebody sitting is about 1.16 m from the floor to the top of their head.
        foreach (var seat in CopCar.Seats) Assert.That(seat.Y + 1.16f * CopCar.Fits, Is.LessThan(1.336f), "through the roof");
    }

    static bool Hits(Vector3 from, Vector3 way, CopCar.Block block)
    {
        float enter = 0, leave = 1;
        for (int axis = 0; axis < 3; axis++)
        {
            float low = block.Middle[axis] - block.Size[axis] / 2, high = block.Middle[axis] + block.Size[axis] / 2;
            if (Math.Abs(way[axis]) < 1e-6f)
            {
                if (from[axis] < low || from[axis] > high) return false;
                continue;
            }
            float a = (low - from[axis]) / way[axis], b = (high - from[axis]) / way[axis];
            (enter, leave) = (Math.Max(enter, Math.Min(a, b)), Math.Min(leave, Math.Max(a, b)));
        }
        return enter < leave;
    }
}
