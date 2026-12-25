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
        Assert.That(went.Last(w => w.along > Road.JoinsAt + 15).left, Is.EqualTo(-way * Motorists.Lane).Within(0.15f), "and it's back in its lane");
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

    // Nobody's connection is even, so neither is anything the server's asked

    static float Uneven(Random luck) => 0.1f + 0.15f * luck.NextSingle() + (luck.Next(25) == 0 ? 0.3f : 0);

    static Trip Neighbor(int way, float into) =>
        new() { Kind = TripKind.Motorist, Id = 1, Along = Mid - way * 40 + way * 7 * into, Left = -way * Motorists.Lane, Speed = 7, Way = way, HalfWide = 1.06f, HalfLong = 2.88f };

    static InTheRoad Drawn(Motoring.Car car) => new() { At = car.Where, Yaw = car.Facing, HalfWide = 1.06f, HalfLong = 2.88f };

    static Vector2 Ahead(float yaw) => new(MathF.Sin(yaw * MathF.PI / 180), MathF.Cos(yaw * MathF.PI / 180));

    internal static bool AnyIn(InTheRoad a, InTheRoad b) => !new[] { a.Yaw, a.Yaw + 90, b.Yaw, b.Yaw + 90 }.Any(yaw =>
    {
        var way = Ahead(yaw);
        float Reach(InTheRoad one) => one.HalfLong * MathF.Abs(Vector2.Dot(Ahead(one.Yaw), way)) + one.HalfWide * MathF.Abs(Vector2.Dot(Ahead(one.Yaw + 90), way));
        return MathF.Abs(Vector2.Dot(b.At - a.At, way)) >= Reach(a) + Reach(b);
    });

    [Test]
    public void ACarGoesAsFarAsItsSpeedSaysHoweverUnevenlyItsAsked([Values(1, -1)] int way)
    {
        var (road, luck) = (new Motoring(), new Random(3));
        Vector2? was = null;
        for (float t = 0; t < 8;)
        {
            float gap = Uneven(luck), now = t += gap;
            road.Run(gap, late => [Neighbor(way, now - late(TripKind.Motorist, 1))], [], [], _ => true);
            var car = road.Find(TripKind.Motorist, 1);
            if (was is { } from && t > 4) Assert.That(Vector2.Distance(from, car.Where), Is.EqualTo(7 * gap).Within(0.05f), $"{t:0.0}");
            was = car.Where;
        }
    }

    [Test]
    public void ACarThatsStoppedStaysPut()
    {
        var (road, luck) = (new Motoring(), new Random(4));
        InTheRoad[] shut = [Van(Mid, 2.2f, 90), Van(Mid, -2.2f, 90)];
        Vector2? stood = null;
        for (float t = 0; t < 14;)
        {
            float gap = Uneven(luck), now = t += gap;
            road.Run(gap, late => [Neighbor(1, now - late(TripKind.Motorist, 1))], shut, [], _ => true);
            var car = road.Find(TripKind.Motorist, 1);
            if (t < 9) continue;
            stood ??= car.Where;
            Assert.That(Vector2.Distance(stood.Value, car.Where), Is.LessThan(0.02f), $"{t:0.0}");
        }
    }

    [Test]
    public void AHiccupHoldsACarUpAndDoesntThrowItDownTheRoad()
    {
        var road = new Motoring();
        float t = 0;
        void Go(float gap)
        {
            float now = t += gap;
            road.Run(gap, late => [Neighbor(1, now - late(TripKind.Motorist, 1))], [], [], _ => true);
        }
        for (int i = 0; i < 30; i++) Go(Dt);
        var was = road.Find(TripKind.Motorist, 1).Where;
        Go(2);
        Assert.That(Vector2.Distance(was, road.Find(TripKind.Motorist, 1).Where), Is.InRange(7 * 0.55f, 7 * 0.6f * 1.25f), "it's late now, so it hurries");
    }

    /// <summary>The longest car there is, between a van and a truck, turning as it goes.</summary>
    [Test]
    public void ACarsCornersStayOutOfWhatItSqueezesPast([Values(1, -1)] int way, [Values(-2.7f, -2.2f, -1.6f)] float van, [Values(5.5f, 7, 9, 11)] float further)
    {
        var (road, luck) = (new Motoring(), new Random(5));
        InTheRoad[] things = [Van(Mid, van * way), new() { At = Road.At(Mid + way * further, 2.83f * way), Yaw = Road.YawAt(Mid), HalfWide = 1.05f, HalfLong = 2.75f }];
        float most = 0, along = 0;
        for (float t = 0; t < 25 && (along - Mid) * way < 18 || t < 1;)
        {
            float gap = Uneven(luck), now = t += gap;
            road.Run(gap, late => [Neighbor(way, now - late(TripKind.Motorist, 1))], things, [], _ => true);
            var car = road.Find(TripKind.Motorist, 1);
            foreach (var thing in things) Assert.That(AnyIn(Drawn(car), thing), Is.False, $"in it, {t:0.0} seconds in");
            along = Road.From(car.Where.X, car.Where.Y).along;
            most = MathF.Max(most, MathF.Abs(car.Facing - Road.Turned(along, way > 0 ? 90 : 270)));
        }
        Assert.That((along - Mid) * way, Is.GreaterThan(17.9f), "it got by");
        Assert.That(most, Is.GreaterThan(4), "and it steered, and didn't slide over sideways");
    }

    /// <summary>An hour of neighbors both ways, past a van at the curb and a truck with its cones out, turning as they go.</summary>
    [Test]
    public void NobodysCornersEndUpInAnybodyElse()
    {
        InTheRoad van = Van(Mid, -2.7f), truck = new() { At = Road.At(Mid + 5, 2.83f), Yaw = Road.YawAt(Mid), HalfWide = 1.05f, HalfLong = 2.75f };
        var middle = Road.At(Mid, 0);
        float inside = 0, most = 0;
        for (int half = 0; half < 4; half++)
        {
            var (road, motorists, luck) = (new Motoring(), new Motorists(32) { Busy = 1.2f }, new Random(half));
            var start = new DateTime(2026, 12, 24, 8, 15, 0, DateTimeKind.Utc).AddMinutes(half * 30);
            for (float t = 0; t < 900;)
            {
                float gap = Uneven(luck);
                var now = start.AddSeconds(t += gap);
                road.Run(gap, late =>
                [
                    .. motorists.At(now, id => late(TripKind.Motorist, id)).Select(m =>
                    {
                        var (wide, @long, _) = ParkedCars.SizeOf(m.Model);
                        return new Trip { Kind = TripKind.Motorist, Id = m.Id, Along = m.Along, Left = m.Left, Speed = m.Speed, Way = m.Way, HalfWide = wide, HalfLong = @long };
                    }),
                    new Trip { Kind = TripKind.Truck, Id = 9, Along = Mid + 5, Left = 2.83f, Way = -1, HalfWide = 1.05f, HalfLong = 2.75f, Before = 1.3f, Behind = 3.8f, Beside = 0.2f },
                ], [van], [], at => Vector2.Distance(at, middle) < 130);
                InTheRoad Turned(Motoring.Car car) => car.Box with { Yaw = car.Facing, HalfWide = car.Box.HalfWide - 0.03f, HalfLong = car.Box.HalfLong - 0.03f };
                var cars = road.Cars.Where(c => c.Shown && c.Kind == TripKind.Motorist && Vector2.Distance(c.Where, middle) < 45).ToList();
                foreach (var car in cars)
                {
                    most = MathF.Max(most, MathF.Abs(car.Facing - car.Box.Yaw));
                    if (AnyIn(Turned(car), van) || AnyIn(Turned(car), truck) || cars.Any(o => o.Id > car.Id && AnyIn(Turned(car), Turned(o)))) inside += gap;
                }
            }
        }
        Assert.That(most, Is.GreaterThan(10), "they do turn");
        Assert.That(inside, Is.LessThan(1), "seconds, in an hour");
    }

    [Test]
    public void CarsGoAroundTheConesAndNotOverThem([Values(Crews.Electric, Crews.Cable, Crews.Sewer)] string company, [Values(1, -1)] int way)
    {
        // One on a straight bit of road.
        var truck = Enumerable.Range(0, 200).SelectMany(i => CrewTruck.For([new CrewVisit(company, i, 60, 400)], 32))
            .First(t => MathF.Abs(Road.YawAt(t.Gap - 28) - Road.YawAt(t.Gap + 28)) < 0.1f && MathF.Abs(Road.YawAt(t.Gap - 28) - Road.YawAt(t.Gap)) < 0.1f);
        var (before, behind, beside) = truck.Cones((truck.Arrives + truck.Leaves) / 2);
        Assert.That(new[] { before, behind, beside }, Is.All.GreaterThan(0));
        Assert.That(new[] { truck.Cones(truck.Arrives - 1), truck.Cones(truck.Leaves + 1) }, Is.All.EqualTo((0f, 0f, 0f)), "nothing's out while it's driving");

        // Where CrewsAtWork stands them: two behind it, and one at its front corner, or around the manhole.
        float at = truck.Gap + truck.Past, inside = truck.Left + truck.Way * truck.Side;
        var cones = new List<Vector2> { Road.At(at - truck.Way * (truck.Half + 1), inside), Road.At(at - truck.Way * (truck.Half + 2), truck.Left) };
        if (company == Crews.Sewer) foreach (var (x, z) in new[] { (1.6f, 3.1f), (1.6f, 0.6f), (-1.2f, 0.6f) }) cones.Add(Road.At(truck.Gap + truck.Way * (CrewTruck.Manhole + x), -truck.Way * z));
        else cones.Add(Road.At(at + truck.Way * (truck.Half + 1), inside));

        var road = new Motoring();
        float along = truck.Gap - way * 28;
        for (float t = 0; t < 40 && (along - truck.Gap) * way < 15; t += Dt)
        {
            float now = t;
            road.Run(Dt, late =>
            [
                new Trip { Kind = TripKind.Truck, Id = 9, Along = at, Left = truck.Left, Way = truck.Way, HalfWide = truck.Side, HalfLong = truck.Half, Before = before, Behind = behind, Beside = beside },
                new Trip { Kind = TripKind.Motorist, Id = 1, Along = truck.Gap - way * 28 + way * 7 * (now - late(TripKind.Motorist, 1)), Left = -way * Motorists.Lane, Speed = 7, Way = way, HalfWide = 1.06f, HalfLong = 2.88f },
            ], [], [], _ => true);
            var car = road.Find(TripKind.Motorist, 1);
            foreach (var cone in cones)
                Assert.That(AnyIn(Drawn(car), new InTheRoad { At = cone, HalfWide = 0.1f, HalfLong = 0.1f }), Is.False, $"over a cone, {t:0.0} seconds in");
            along = Road.From(car.Where.X, car.Where.Y).along;
        }
        Assert.That((along - truck.Gap) * way, Is.GreaterThan(14.9f), "it got by");
    }

    /// <summary>What's drawn, from messages that turn up late and unevenly.</summary>
    [Test]
    public void ACarIsDrawnGoingSmoothly([Values(0.05f, 0.15f, 0.3f)] float trip)
    {
        var (clock, been, luck, mail) = (new ServerClock(), new Playback(), new Random(6), new Queue<(double said, double comes)>());
        double next = 0;
        Vector2? was = null;
        int drawn = 0;
        for (int frame = 0; frame < 60 * 30; frame++)
        {
            double here = 500 + frame / 60.0, there = frame / 60.0; // the two clocks have nothing to do with each other
            if (there >= next)
            {
                double takes = trip * (1 + 0.5 * luck.NextDouble());
                mail.Enqueue((there, here + takes / 2));
                next = there + Math.Max(0.1, takes);
            }
            while (mail.Count > 0 && mail.Peek().comes <= here)
            {
                var (said, comes) = mail.Dequeue();
                clock.Hear(said, comes);
                been.Hear(said, new Vector2(0, (float)(7 * said)), 0, 7);
            }
            clock.Run(here, 1 / 60f);
            if (!been.At(clock.Now, out var at, out _, out _)) continue;
            if (was is { } from && frame > 300)
            {
                drawn++;
                Assert.That((at.Y - from.Y) * 60, Is.EqualTo(7).Within(0.8f), $"at {there:0.00} seconds");
                Assert.That(7 * there - at.Y, Is.InRange(0, 7 * (0.15 + 2.5 * trip)), "and not far behind");
            }
            was = at;
        }
        Assert.That(drawn, Is.GreaterThan(1000));
    }

    [Test]
    public void ATurnIsPlayedBackTheShortWayAroundAndAFreshServerStartsOver()
    {
        var been = new Playback();
        Assert.That(been.At(1, out _, out _, out _), Is.False);
        been.Hear(10, Vector2.Zero, 350, 5);
        been.Hear(11, new Vector2(4, 0), 10, 7);
        Assert.That(been.At(10.5, out var at, out float yaw, out float speed));
        Assert.That((at.X, yaw % 360, speed), Is.EqualTo((2f, 0f, 6f)));
        been.Hear(1, new Vector2(9, 9), 0, 0);
        been.At(1, out at, out _, out _);
        Assert.That(at, Is.EqualTo(new Vector2(9, 9)));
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

    [Test]
    public void WorkTrucksPullUpOutsideAHouse()
    {
        int moved = 0;
        foreach (string company in Crews.Companies)
            for (int id = 0; id < 200; id++)
            {
                if (CrewTruck.Of(new CrewVisit(company, id, 100, 400), 32) is not { } truck) continue;
                float past = truck.Way * truck.Past, at = truck.Gap + truck.Past;
                if (company is Crews.Electric or Crews.Sewer || truck.IsAtBooth) continue; // they have to be where the work is
                if (truck.IsNorth && truck.Spot / 2 % Road.PerBlock == 0)
                {
                    Assert.That(past, Is.Zero, "there's only a corner ahead");
                    continue;
                }
                moved++;
                int lot = truck.IsNorth ? truck.Spot - 2 : truck.Spot;
                Assert.That(Road.HouseAt(at), Is.EqualTo(lot / 2), "outside the house it's facing");
                Assert.That(past + truck.Half, Is.GreaterThan(HouseLayout.Yard + 2), "and past the edge of the yard");

                // Clear of the van, and of the first police car, which stops behind it.
                var box = (at: Road.At(at, truck.Left), yaw: Road.Turned(at, truck.Way > 0 ? 90 : 270));
                var (van, yaw) = Parking.Outside(lot);
                var behind = Road.OutOfLot(lot, new HouseLayout().Van.X + 6.5f, new HouseLayout().Van.Z);
                foreach (var (spot, halfWide, halfLong) in new[] { (van, Parking.HalfWide, Parking.HalfLong), (behind, 1f, 2.5f) })
                    Assert.That(AnyIn(new InTheRoad { At = spot, Yaw = yaw, HalfWide = halfWide, HalfLong = halfLong }, new InTheRoad { At = box.at, Yaw = box.yaw, HalfWide = truck.Side, HalfLong = truck.Half }), Is.False, $"{company} at {truck.Spot}");
            }
        Assert.That(moved, Is.GreaterThan(500));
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

    internal static JsonElement Here(Player p, string how, float along, float left, float yaw, int hit = 0, int hitId = 0) => p.Need("POST", "/street/here", new
    {
        how, time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = yaw, moves = 0, hit, hitId,
    });

    /// <summary>Somebody who'll be by a house in a few seconds, and stay by one for a while, and how many seconds the town's clock has to be moved on for that.</summary>
    internal static (Townsperson who, int shift) OutForAWalk()
    {
        var folk = new Townsfolk(Patrols.SideOf(2));
        for (int shift = 0; shift < 24 * 3600; shift += 20)
        {
            List<Townsperson> Out(int more) => [.. folk.At(DateTime.UtcNow.AddSeconds(shift + more)).Where(p => p.Id > 1000000000 && Road.HouseAt(Road.From(p.X, p.Z).along) >= 0)]; // and not down a side street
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

        // It hits them the moment it gets there, since the server only remembers for about a second how fast it was going.
        bool there = false;
        var last = Stopwatch.StartNew();
        for (int i = 0; !there; i++)
        {
            Assert.That(i, Is.LessThan(100), "it never got to them");
            Thread.Sleep(120);
            float moved = 9 * (float)last.Elapsed.TotalSeconds;
            last.Restart();
            var person = new Vector2(Them()!.Value.GetProperty("x").GetSingle(), Them()!.Value.GetProperty("z").GetSingle());
            float to = Road.From(person.X, person.Y).along;
            there = i >= 2 && at + moved >= to - 2;
            at = Math.Clamp(at + moved, to - 7, to - 2);
            heard = Here(driver, "van", at, lane, 90, there ? 4 : 0, folk.Id);
        }
        heard = Here(driver, "van", at, lane, 90);
        Assert.That(Them()!.Value.GetProperty("doing").GetInt32(), Is.EqualTo((int)Bystanders.Does.Down), server.Said);
        Assert.That((heard.GetProperty("chase").GetProperty("on").GetBoolean(), heard.GetProperty("heat").GetInt32()), Is.EqualTo((true, 3)));
    }

    /// <summary>The server stops talking about a car before it's out of sight, and starts after it's in sight. It used to stop dead for a second at that line, and then jump.</summary>
    [Test]
    public void ACarGoesOutOfTheServersReachWithoutAJump()
    {
        var (clock, been, over) = (new ServerClock(), new Playback(), new Handover());
        var luck = new Random(3);
        double next = 0, heard = -10;
        bool told = false;
        Vector2? was = null;
        for (int frame = 0; frame < 60 * 40; frame++)
        {
            double now = frame / 60.0;
            var timetable = new Vector2(0, (float)(7 * now));
            if (now >= next)
            {
                next = now + 0.1 + 0.15 * luck.NextDouble();
                clock.Hear(now, now + 0.03);
                told = now is > 10 and < 25; // when it's near enough
                if (told)
                {
                    been.Hear(now, timetable, 0, 7);
                    heard = now;
                }
            }
            clock.Run(now + 0.03, 1 / 60f);
            bool by = told && now - heard < 1.5 && been.Reaches(clock.Now);
            been.At(clock.Now, out var spot, out _, out _);
            var drawn = over.Over(by ? spot : timetable, by, 1 / 60f);
            if (was is { } from && frame > 60) Assert.That((drawn.Y - from.Y) * 60, Is.EqualTo(7).Within(2.5f), $"at {now:0.00} seconds");
            was = drawn;
        }
        Assert.That(Math.Abs(was!.Value.Y - 7 * (60 * 40 - 1) / 60f), Is.LessThan(0.05f), "back on its timetable by the end");
    }

    [Test]
    public void SomethingALongWayOffIsJustPutThere()
    {
        var over = new Handover();
        over.Over(new Vector2(0, 0), false, 0.02f);
        Assert.That(over.Over(new Vector2(0, 50), true, 0.02f), Is.EqualTo(new Vector2(0, 50)));
    }

    /// <summary>It used to be nobody's business that it had gone, so games that still had it only a little late drew it driving straight back in, through everybody.</summary>
    [Test]
    public void EverybodyHearsAboutACarThatTurnedAroundAndLeft()
    {
        var road = new Motoring();
        const float starts = Mid - 60, speed = 7;
        InTheRoad[] shut = [Van(Mid, 2.6f, 90), Van(Mid, -2.6f, 90), Van(Mid, 0, 90)];
        bool turned = false, left = false;
        float back = 0;
        for (float t = 1; t < 200 && back == 0; t += Dt)
        {
            float now = t;
            road.Run(Dt, late => now - late(TripKind.Motorist, 1) is var into && into < 0 ? []
                : [new Trip { Kind = TripKind.Motorist, Id = 1, Along = starts + speed * into, Left = -Motorists.Lane, Speed = speed, Way = 1, HalfWide = 1, HalfLong = 2.5f }], shut, [], _ => true);
            var car = road.Find(TripKind.Motorist, 1);
            turned |= car.Turned;
            Assert.That(car.Shown || car.Held || car.Gone, $"{t:0.0} seconds in, nobody's said where it is");
            if (car.Gone)
            {
                left = true;
                Assert.That(now - car.Late, Is.LessThan(Dt), "going by that, it hasn't set out yet");
            }
            else if (left) back = t;
        }
        Assert.That((turned, left), Is.EqualTo((true, true)));
        Assert.That(back, Is.GreaterThan(0), "and later it has another go");
    }
}
