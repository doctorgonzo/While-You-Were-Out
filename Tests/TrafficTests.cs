using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Cars that look where they're going, and neighbors who mind being run over. (Issue 22)</summary>
public sealed class TrafficTests
{
    const float Dt = 0.1f, Mid = 60;

    /// <summary>Whether something's in something else, whatever sizes they are.</summary>
    static bool In(Vector2 a, float aYaw, Vector2 b, float bYaw, float bWide, float bLong)
    {
        const float wide = 0.99f, half = 2.49f;
        (Vector2 ahead, Vector2 right) Ways(float yaw)
        {
            float turn = yaw * MathF.PI / 180;
            var ahead = new Vector2(MathF.Sin(turn), MathF.Cos(turn));
            return (ahead, new Vector2(ahead.Y, -ahead.X));
        }
        var (af, ar) = Ways(aYaw);
        var (bf, br) = Ways(bYaw);
        foreach (var w in new[] { af, ar, bf, br })
            if (MathF.Abs(Vector2.Dot(b - a, w)) >= half * MathF.Abs(Vector2.Dot(af, w)) + wide * MathF.Abs(Vector2.Dot(ar, w)) + bLong * MathF.Abs(Vector2.Dot(bf, w)) + bWide * MathF.Abs(Vector2.Dot(br, w))) return false;
        return true;
    }

    static InTheRoad Van(float along, float left, float turned = 0) => new() { At = Road.At(along, left), Yaw = Road.YawAt(along) + turned, HalfWide = Parking.HalfWide, HalfLong = Parking.HalfLong };

    /// <summary>Drives one car along the road for a while, past whatever's there. Way is 1 along it and -1 coming back.</summary>
    static List<(float along, float left, float speed)> Drive(Motoring road, int way, float seconds, IReadOnlyList<InTheRoad> things, Func<float, (Vector2, Vector2)[]>? people = null, float speed = 7, int id = 1, Action<float>? each = null)
    {
        var went = new List<(float, float, float)>();
        for (float t = 0; t < seconds; t += Dt)
        {
            float now = t;
            road.Run(Dt, late => [new Trip { Kind = TripKind.Motorist, Id = id, Along = Mid - way * 40 + way * speed * (now - late(TripKind.Motorist, id)), Left = -way * Motorists.Lane, Speed = speed, Way = way, HalfWide = 1, HalfLong = 2.5f }],
                things, people?.Invoke(t) ?? [], _ => true);
            var car = road.Find(TripKind.Motorist, id);
            var (along, left) = Road.From(car.Where.X, car.Where.Y);
            went.Add((along, left, car.Speed));
            foreach (var thing in things)
                Assert.That(In(car.Where, car.Facing, thing.At, thing.Yaw, thing.HalfWide, thing.HalfLong), Is.False, $"in it, {t:0.0} seconds in");
            each?.Invoke(t);
        }
        return went;
    }

    [Test]
    public void ACarGoesAroundAVanInTheRoad([Values(1, -1)] int way, [Values(0f, 1.2f, -1.2f)] float left, [Values(0f, 20f)] float turned)
    {
        var road = new Motoring();
        var went = Drive(road, way, 25, [Van(Mid, left, turned)]);
        Assert.That((went[^1].along - Mid) * way, Is.GreaterThan(20), "it got by");
        Assert.That(went[^1].left, Is.EqualTo(-way * Motorists.Lane).Within(0.15f), "and it's back in its lane");
        Assert.That(went.All(w => MathF.Abs(w.left) < 4), "without going up on the sidewalk");
    }

    [Test]
    public void ACarStopsForSomebodyAndHonksAndThenGoesOn()
    {
        var road = new Motoring();
        var person = Road.At(Mid, -1);
        var went = Drive(road, 1, 25, [], t => t < 9.5f ? [(person, Vector2.Zero)] : []);
        Assert.That(went.Take(95).Max(w => w.along), Is.LessThan(Mid - 2.6f), "it never touched them");
        Assert.That(road.Find(TripKind.Motorist, 1).Honks, Is.GreaterThan(0));
        Assert.That(went[^1].along, Is.GreaterThan(Mid + 20));
    }

    [Test]
    public void ACarTurnsAroundWhereTheRoadIsShut()
    {
        var road = new Motoring();
        var went = Drive(road, 1, 35, [Van(Mid, 2.2f, 90), Van(Mid, -2.2f, 90)]);
        Assert.That(went.Max(w => w.along), Is.LessThan(Mid));
        Assert.That(went[^1].along, Is.LessThan(Mid - 15), "back the way it came");
    }

    [Test]
    public void ACarPullsOverForASiren()
    {
        var road = new Motoring();
        for (float t = 0; t < 6; t += Dt)
        {
            float now = t;
            var police = new InTheRoad { At = Road.At(Mid - 60 + 11 * t, -1), Yaw = Road.YawAt(Mid), Going = new Vector2(11, 0), HalfWide = 1, HalfLong = 2.5f, Siren = true };
            road.Run(Dt, late => [new Trip { Kind = TripKind.Motorist, Id = 1, Along = Mid - 40 + 7 * (now - late(TripKind.Motorist, 1)), Left = -Motorists.Lane, Speed = 7, Way = 1, HalfWide = 1, HalfLong = 2.5f }], [police], [], _ => true);
            var car = road.Find(TripKind.Motorist, 1);
            Assert.That(In(car.Where, car.Facing, police.At, police.Yaw, 1, 2.5f), Is.False, $"{t:0.0}");
        }
        Assert.That(Road.From(road.Find(TripKind.Motorist, 1).Where.X, road.Find(TripKind.Motorist, 1).Where.Y).left, Is.LessThan(-2.5f));
    }

    [Test]
    public void ACarThatIsHitStopsAndHonks()
    {
        var road = new Motoring();
        Drive(road, 1, 3, []);
        var car = road.Find(TripKind.Motorist, 1);
        Assert.That(road.Bump(TripKind.Motorist, 1, car.Where, new Vector2(0, 9)));
        Assert.That(road.Bump(TripKind.Motorist, 1, car.Where, new Vector2(0, 9)), Is.False, "once is one hit");
        float late = car.Late;
        road.Run(Dt, _ => [new Trip { Kind = TripKind.Motorist, Id = 1, Along = Mid, Left = -1.15f, Speed = 7, Way = 1, HalfWide = 1, HalfLong = 2.5f }], [], [], _ => true);
        Assert.That((car.Speed, car.Late > late, car.Bumps), Is.EqualTo((0f, true, 1)));
    }

    /// <summary>A few hours of it, with everything that drives, on a street with cars parked on it.</summary>
    [Test]
    public void TrafficDoesNotJamOrCrash()
    {
        const int side = 32;
        var (patrols, motorists, road) = (new Patrols(side), new Motorists(side), new Motoring());
        var middle = Road.At(Mid, 0);
        var parked = ParkedCars.On(side).Select(c => new InTheRoad { At = Road.At(c.Along, c.Left), Yaw = Road.Turned(c.Along, c.Yaw), HalfWide = c.HalfWide, HalfLong = c.HalfLong }).Where(c => Vector2.Distance(c.At, middle) < 200).ToList();
        var seen = new HashSet<int>();
        for (float t = 0; t < 1500; t += Dt)
        {
            var now = new DateTime(2026, 12, 24, 8, 15, 0, DateTimeKind.Utc).AddSeconds(t);
            road.Run(Dt, late =>
            {
                var trips = new List<Trip>();
                foreach (var o in patrols.At(now, id => late(TripKind.Patrol, id)))
                    if (o.Kind != PatrolKind.OnFoot) trips.Add(new Trip { Kind = TripKind.Patrol, Id = o.Id, Along = o.Along, Left = o.Left, Speed = o.Speed, Way = o.Left > 0 ? -1 : 1, HalfWide = 0.97f, HalfLong = 2.5f });
                foreach (var m in motorists.At(now, id => late(TripKind.Motorist, id)))
                    trips.Add(new Trip { Kind = TripKind.Motorist, Id = m.Id, Along = m.Along, Left = m.Left, Speed = m.Speed, Way = m.Way, HalfWide = 1, HalfLong = 2.6f });
                return trips;
            }, parked, [], at => Vector2.Distance(at, middle) < 130);
            var cars = road.Cars.Where(c => c.Shown).ToList();
            foreach (var car in cars)
            {
                seen.Add(car.Id);
                Assert.That(car.Waits, Is.LessThan(30), $"stuck at {t:0}");
                foreach (var other in cars)
                    if (other.Id > car.Id) Assert.That(Vector2.Distance(car.Where, other.Where), Is.GreaterThan(1.7f), $"in each other at {t:0}");
            }
        }
        Assert.That(seen, Has.Count.GreaterThan(20), "there was some traffic");
    }

    [Test]
    public void WorkTrucksStopWhereTheyAlwaysHave()
    {
        var visits = new[] { Crews.Electric, Crews.Cable, Crews.Gas, Crews.Sanitation }.Select((c, i) => new CrewVisit(c, 40 + i, 100, 400));
        foreach (var truck in CrewTruck.For(visits, 32))
        {
            Assert.That(truck.Away(truck.Arrives), Is.Zero.Within(0.01f));
            var (along, left) = truck.At(0);
            Assert.That((along, MathF.Abs(left) + truck.Side), Is.EqualTo((truck.Gap + truck.Past, Road.Half - 0.12f)).Within(0.001f));
            Assert.That(truck.SpeedAt((truck.Arrives + truck.Leaves) / 2), Is.Zero);
        }
    }

    // People

    static Bystanders WithSomebody(out Func<Func<int, float>, IEnumerable<Townsperson>> walk, Func<float> time)
    {
        walk = late =>
        {
            var at = Road.At(Mid + (time() - late(5)) * 1.2f, 4.75f);
            return [new Townsperson { Id = 5, X = at.X, Z = at.Y, Yaw = 90, Speed = 1.2f, Pace = 1.2f, Way = 1 }];
        };
        var all = new Bystanders();
        all.Run(Dt, walk, [], _ => true);
        return all;
    }

    [Test]
    public void SomebodyRunOverGetsUpAndComplainsAndWalksOn()
    {
        float t = 0;
        var all = WithSomebody(out var walk, () => t);
        Assert.That(all.Knock(5, Road.At(Mid - 3, 4), new Vector2(9, 0)));
        Assert.That(all.Knock(5, Road.At(Mid - 3, 4), new Vector2(9, 0)), Is.False, "they're down already");
        var who = all.Find(5);
        var did = new List<Bystanders.Does>();
        var was = who.At;
        for (; t < 15; t += Dt)
        {
            all.Run(Dt, walk, [], _ => true);
            if (did.Count == 0 || did[^1] != who.Doing) did.Add(who.Doing);
            if (t > 0) Assert.That(Vector2.Distance(was, who.At), Is.LessThan(0.35f), "nobody blinks");
            was = who.At;
        }
        Assert.That(did, Is.EqualTo(new[] { Bystanders.Does.Down, Bystanders.Does.Rise, Bystanders.Does.Fume, Bystanders.Does.Walk }));
        Assert.That(who.Yells, Is.EqualTo(1));
        Assert.That(MathF.Abs(Road.From(who.At.X, who.At.Y).left), Is.EqualTo(4.75f).Within(0.05f), "back on the sidewalk");
    }

    [Test]
    public void PeopleRunFromACrashAndStareAtTheRest([Values(8f, -8f)] float from)
    {
        float t = 0;
        var all = WithSomebody(out var walk, () => t);
        var who = all.Find(5);
        var crash = Road.At(Mid + from, 0);
        float near = Vector2.Distance(who.At, crash);
        for (; t < 3; t += Dt) all.Run(Dt, walk, [new Commotion { Id = 1, At = crash, Scary = true }], _ => true);
        Assert.That(Vector2.Distance(who.At, crash), Is.GreaterThan(near + 6), "away from it, whichever way that is");
        Assert.That(who.Doing, Is.EqualTo(Bystanders.Does.Flee));

        int stared = 0;
        for (int id = 100; id < 120; id++)
        {
            t = 0;
            all = WithSomebody(out walk, () => t);
            for (; t < 1; t += Dt) all.Run(Dt, walk, [new Commotion { Id = id, At = crash }], _ => true);
            if (all.Find(5).Doing == Bystanders.Does.Stare) stared++;
        }
        Assert.That(stared, Is.InRange(8, 20), "most of them");
    }

    [Test]
    public void PoliceOnACallSwerveAndStillGetThere([Values(1, -1)] int way, [Values(1.2f, -1.2f, 0f)] float left)
    {
        var van = new Oncoming(Road.At(Mid, left), Road.YawAt(Mid), Vector2.Zero);
        float was = -way;
        for (float off = 60; off > -60; off -= 0.5f)
        {
            float along = Mid - way * off, over = Swerve.Around(along, -way, way, [van]);
            Assert.That(In(Road.At(along, over), Road.YawAt(along), van.At, van.Yaw, van.HalfWide, van.HalfLong), Is.False, $"{off} short of it");
            Assert.That(MathF.Abs(over - was), Is.LessThan(0.6f), "no blinking sideways");
            was = over;
        }
        Assert.That(was, Is.EqualTo(-way));
    }

    // On the server

    static JsonElement Here(Player p, string how, float along, float left, float yaw, int hit = 0, int hitId = 0) => p.Need("POST", "/street/here", new
    {
        how, time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = yaw, moves = 0, hit, hitId,
    });

    /// <summary>Somebody who'll be by a house in a few seconds, and stay by one for a while, and how many seconds the town's clock has to be moved on for that.</summary>
    internal static (Townsperson who, int shift) OutForAWalk()
    {
        var folk = new Townsfolk(Patrols.SideOf(2));
        for (int shift = 0; shift < 24 * 3600; shift += 20)
        {
            List<Townsperson> Out(int more) => [.. folk.At(DateTime.UtcNow.AddSeconds(shift + more)).Where(p => Road.HouseAt(Road.From(p.X, p.Z).along) >= 0)];
            var later = Out(20);
            foreach (var one in Out(8)) if (later.Any(p => p.Id == one.Id)) return (one, shift);
        }
        throw new InvalidOperationException("Nobody goes for a walk all day.");
    }

    [Test]
    public void RunningSomebodyOverInFrontOfACopStartsAChase()
    {
        // Whoever's out right now, wherever they are.
        var (folk, shift) = OutForAWalk();
        var (along, left) = Road.From(folk.X, folk.Z);
        using var server = new TestServer(null, "--testTraffic", "true", "--testShift", $"{shift}", "--testCop", FormattableString.Invariant($"{along},{-MathF.Sign(left) * 4.75f},0"));
        var driver = server.Join("Driver");
        float lane = MathF.Sign(left) * 2, at = along - 12;
        JsonElement heard = Here(driver, "van", at, lane, 90);
        JsonElement? Them() => heard.GetProperty("traffic").GetProperty("people").EnumerateArray().Where(p => p.GetProperty("id").GetInt32() == folk.Id).Select(p => (JsonElement?)p).FirstOrDefault();
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 20 && Them() == null; Thread.Sleep(100)) heard = Here(driver, "van", at, lane, 90);
        Assert.That(Them(), Is.Not.Null, "their game's told who's out there");

        Here(driver, "van", at, lane, 90, 4, folk.Id);
        heard = Here(driver, "van", at, lane, 90);
        Assert.That(Them()!.Value.GetProperty("doing").GetInt32(), Is.LessThan((int)Bystanders.Does.Down), "nobody's run over by a van that's standing still");

        for (int i = 0; i < 8; i++)
        {
            Thread.Sleep(120);
            var person = new Vector2(Them()!.Value.GetProperty("x").GetSingle(), Them()!.Value.GetProperty("z").GetSingle());
            float to = Road.From(person.X, person.Y).along;
            at = Math.Min(at + 1.1f, to - 2);
            if (at < to - 6) at = to - 6;
            heard = Here(driver, "van", at, lane, 90, i == 7 ? 4 : 0, folk.Id);
        }
        heard = Here(driver, "van", at, lane, 90);
        Assert.That(Them()!.Value.GetProperty("doing").GetInt32(), Is.EqualTo((int)Bystanders.Does.Down), server.Said);
        Assert.That((heard.GetProperty("chase").GetProperty("on").GetBoolean(), heard.GetProperty("heat").GetInt32()), Is.EqualTo((true, 3)));
    }
}
