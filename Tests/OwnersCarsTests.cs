using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The cars at the curb go to work with whoever they belong to. (docs/plan-people.md)</summary>
public sealed class OwnersCarsTests
{
    const int PerSide = 32;
    static List<ParkedCar> Owned => [.. ParkedCars.On(PerSide).Where(c => c.Owner != null)];
    static int GoesToWork(ParkedCar car) => Enumerable.Range(100, 30).First(d => Lives.OutNow(car.Owner!.Value, Lives.Clock(d, 12)) is { Away: false, Stroll: false });
    static bool DrivesToWork(ParkedCar car) => Lives.RoutineOf(car.Owner!.Value) is Routine.Days or Routine.OutLate;

    static Trip TripOf(ParkedCar car, Motorist m) => new() { Kind = TripKind.Motorist, Id = m.Id, Along = m.Along, Left = m.Left, Speed = m.Speed, Way = m.Way, HalfWide = car.HalfWide, HalfLong = car.HalfLong };

    [Test]
    public void EveryCarIsSomebodysAndMostPeopleHaveNone()
    {
        var owners = Owned.Select(c => c.Owner!.Value).ToList();
        Assert.That(owners, Is.Unique);
        Assert.That(owners, Has.Count.GreaterThan(7).And.Count.LessThan(PerSide));
        Assert.That(owners.Where(l => Business.On(l) != null), Is.Empty);
        foreach (var car in Owned)
        {
            Assert.That(ParkedCars.Of(car.Owner!.Value)!.Value.Along, Is.EqualTo(car.Along));
            Assert.That(Lives.WayOut(car.Owner.Value)[^1].X, Is.EqualTo(car.Along).Within(Road.Plot + 1), "it's right by their house");
        }
        Assert.That(Owned.Count(DrivesToWork), Is.GreaterThan(3));
    }

    [Test]
    public void TheyDriveOffAndComeBackAndNeverJump()
    {
        const double step = 0.25;
        int left = 0, back = 0;
        foreach (var car in Owned)
        {
            int lot = car.Owner!.Value;
            var was = CarIs.Parked;
            Motorist last = default;
            var spot = Road.At(car.Along, car.Left);
            double from = Lives.Clock(100, 6);
            for (double s = 0; s < 3 * TownClock.DaySeconds; s += step)
            {
                double clock = from + s;
                var now = OwnersCars.At(car, PerSide, clock, 0, null, out var going);
                var at = Road.At(going.Along, going.Left);
                if (s > 0)
                {
                    if (was == CarIs.Parked) Assert.That(now, Is.Not.EqualTo(CarIs.Gone), $"lot {lot}: gone from the curb");
                    if (was == CarIs.Gone) Assert.That(now, Is.Not.EqualTo(CarIs.Parked), $"lot {lot}: back out of nowhere");
                    if (was == CarIs.Driving && now == CarIs.Driving) Assert.That(Vector2.Distance(at, Road.At(last.Along, last.Left)), Is.LessThan(2.3f), $"lot {lot} jumped");
                    if (was != now && (was == CarIs.Parked || now == CarIs.Parked)) Assert.That(Vector2.Distance(now == CarIs.Driving ? at : Road.At(last.Along, last.Left), spot), Is.LessThan(0.2f), $"lot {lot} isn't in its spot");
                    if (was == CarIs.Gone && now == CarIs.Driving || was == CarIs.Driving && now == CarIs.Gone)
                    {
                        float along = now == CarIs.Driving ? going.Along : last.Along;
                        Assert.That(along < Road.WestEnd - Road.OutOfSight + 3 || along > Road.NorthEnd(PerSide) + Road.OutOfSight - 3, $"lot {lot} came or went at {along}");
                    }
                }
                if (now == CarIs.Driving)
                {
                    Assert.That(Lives.IsHome(lot, clock), Is.False, $"lot {lot} is in, and driving");
                    Assert.That(Lives.OutNow(lot, clock)!.Seen(clock, PerSide, out _), Is.Null, $"lot {lot} is on foot, and driving");
                    if (was == CarIs.Parked) left++;
                }
                if (now == CarIs.Gone) Assert.That(Lives.IsHome(lot, clock), Is.False, $"lot {lot} is in, without a car");
                if (now == CarIs.Parked && was == CarIs.Driving) back++;
                (was, last) = (now, going);
            }
        }
        TestContext.Out.WriteLine($"{left} left, {back} back");
        Assert.That(left, Is.GreaterThan(10));
        Assert.That(back, Is.GreaterThan(6));
    }

    [Test]
    public void SomebodyWhosHeldUpOnTheRoadIsntHomeYet()
    {
        var car = Owned.First(DrivesToWork);
        int lot = car.Owner!.Value;
        var trip = Lives.OutNow(lot, Lives.Clock(GoesToWork(car), 12))!;
        double stops = trip.Drives(PerSide)!.Value.stops;
        float Late(int id) => id == OwnersCars.ComingId(lot) ? 30 : 0;
        Assert.That(OwnersCars.At(car, PerSide, trip.Back + 1, 0, null, out _), Is.EqualTo(CarIs.Parked));
        Assert.That(OwnersCars.At(car, PerSide, trip.Back + 1, 0, Late, out _), Is.EqualTo(stops + 30 > trip.Back + 1 ? CarIs.Driving : CarIs.Parked), "still on its way, though they'd be in by now");
        Assert.That(OwnersCars.At(car, PerSide, stops + 30 + OwnersCars.Settles + 0.1, 0, Late, out _), Is.EqualTo(CarIs.Parked));
        Assert.That(Lives.IsHome(lot, trip.Back + 1, 30), Is.False);

        // And somebody who's knocked over on the way to it doesn't get driven off without.
        double starts = trip.Drives(PerSide)!.Value.starts;
        Assert.That(OwnersCars.At(car, PerSide, starts + 1, 0, null, out _), Is.EqualTo(CarIs.Driving));
        Assert.That(OwnersCars.At(car, PerSide, starts + 1, 5, null, out _), Is.EqualTo(CarIs.Parked));
    }

    /// <summary>A van's in their spot when they get home. They stop beside it, and pull in once it's gone.</summary>
    [Test]
    public void AVanInTheSpotPutsThemNextToIt()
    {
        foreach (var car in Owned.Where(DrivesToWork))
        {
            int lot = car.Owner!.Value, id = OwnersCars.ComingId(lot);
            double stops = Lives.OutNow(lot, Lives.Clock(GoesToWork(car), 12))!.Drives(PerSide)!.Value.stops, began = stops - 12, t = 0;
            var road = new Motoring();
            var spot = Road.At(car.Along, car.Left);
            float yaw = Road.Turned(car.Along, car.Yaw);
            var van = new InTheRoad { At = spot, Yaw = yaw, HalfWide = Parking.HalfWide, HalfLong = Parking.HalfLong };
            void Run(double seconds, params InTheRoad[] others)
            {
                for (double until = t + seconds; t < until;)
                {
                    t += 0.15;
                    road.Run(0.15f, late =>
                    {
                        var where = OwnersCars.At(car, PerSide, began + t, 0, i => late(TripKind.Motorist, i), out var going);
                        if (where == CarIs.Parked && road.IsBeside(TripKind.Motorist, id)) (where, going) = (CarIs.Driving, OwnersCars.Standing(car, lot));
                        return where == CarIs.Driving ? [TripOf(car, going)] : [];
                    }, others, [], _ => true);
                    if (others.Length > 0 && road.Find(TripKind.Motorist, id) is { Shown: true } there)
                        Assert.That(TrafficTests.AnyIn(van, there.Box with { Yaw = there.Facing }), Is.False, $"lot {lot}: in the van at {t:0.0}, {Road.From(there.Where.X, there.Where.Y)} turned {there.Facing - there.Box.Yaw:0.0} side {there.Side:0.00} speed {there.Speed:0.00} waits {there.Waits:0.0} late {there.Late:0.0}, spot {car.Along} {car.Left}");
                }
            }
            Run(60, van);
            Assert.That(road.IsBeside(TripKind.Motorist, id), $"lot {lot}: next to the van");
            Assert.That(Vector2.Distance(road.Find(TripKind.Motorist, id).Where, spot), Is.LessThan(5), $"lot {lot}");
            Assert.That(road.LateBy(TripKind.Motorist, id), Is.LessThan(20), $"lot {lot} still gets in");
            Run(12);
            Assert.That(road.IsBeside(TripKind.Motorist, id), Is.False, $"lot {lot}: pulled in");
            Assert.That(road.Find(TripKind.Motorist, id).Shown, Is.False, $"lot {lot}: parked again");
        }
    }

    /// <summary>Both rush hours, with everything that drives, and the ones that are still parked.</summary>
    [Test]
    public void RushHourDoesntJamOrCrash([Values(7.2f, 16.6f)] float hour)
    {
        var (patrols, motorists, road) = (new Patrols(PerSide), new Motorists(PerSide), new Motoring());
        var cars = ParkedCars.On(PerSide).ToList();
        var start = new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc);
        while (MathF.Abs(TownClock.HourAt(start) - hour) > 0.05f) start = start.AddSeconds(5);
        var seen = new HashSet<int>();
        for (float t = 0; t < 420; t += 0.15f)
        {
            var now = start.AddSeconds(t);
            CarIs Where(ParkedCar car, Func<TripKind, int, float> late, out Motorist going) => OwnersCars.At(car, PerSide, Lives.Clock(now), 0, i => late(TripKind.Motorist, i), out going);
            var parked = cars.Where(c => Where(c, road.LateBy, out _) == CarIs.Parked && (c.Owner is not { } lot || road.Find(TripKind.Motorist, OwnersCars.ComingId(lot)) is not { Shown: true }))
                .Select(c => new InTheRoad { At = Road.At(c.Along, c.Left), Yaw = Road.Turned(c.Along, c.Yaw), HalfWide = c.HalfWide, HalfLong = c.HalfLong }).ToList();
            road.Run(0.15f, late =>
            {
                var trips = new List<Trip>();
                foreach (var o in patrols.At(now, id => late(TripKind.Patrol, id)))
                    if (o.Kind != PatrolKind.OnFoot) trips.Add(new Trip { Kind = TripKind.Patrol, Id = o.Id, Along = o.Along, Left = o.Left, Speed = o.Speed, Way = o.Left > 0 ? -1 : 1, HalfWide = 0.97f, HalfLong = 2.5f });
                foreach (var m in motorists.At(now, id => late(TripKind.Motorist, id)))
                    trips.Add(new Trip { Kind = TripKind.Motorist, Id = m.Id, Along = m.Along, Left = m.Left, Speed = m.Speed, Way = m.Way, HalfWide = 1, HalfLong = 2.6f });
                foreach (var car in cars)
                    if (Where(car, late, out var going) == CarIs.Driving) trips.Add(TripOf(car, going));
                return trips;
            }, parked, [], _ => true);
            var here = road.Cars.Where(c => c.Shown).ToList();
            foreach (var car in here)
            {
                if (car.Id < 0) seen.Add(car.Id);
                Assert.That(car.Waits, Is.LessThan(30), $"{car.Kind} {car.Id} stuck at {t:0}");
                foreach (var other in here) if (other.Id > car.Id) Assert.That(Vector2.Distance(car.Where, other.Where), Is.GreaterThan(1.7f), $"{car.Id} and {other.Id} at {t:0}");
            }
        }
        TestContext.Out.WriteLine($"{seen.Count} of ours");
        Assert.That(seen, Is.Not.Empty);
    }

    /// <summary>A real server, with somebody watching from across the road.</summary>
    [Test]
    public void AServerSendsThemToWorkAndBack([Values(true, false)] bool leaving)
    {
        // The next time somebody sets out, or pulls in.
        var from = DateTime.UtcNow;
        (ParkedCar car, int shift) Next()
        {
            for (int s = 60; s < 3 * TownClock.DaySeconds; s++)
                foreach (var one in Owned.Where(c => c.Owner > 12))
                    if (OwnersCars.At(one, PerSide, Lives.Clock(from.AddSeconds(s)), 0, null, out var m) == CarIs.Driving && m.Id == (leaving ? OwnersCars.LeavingId(one.Owner!.Value) : OwnersCars.ComingId(one.Owner!.Value))) return (one, s);
            throw new InvalidOperationException("nobody goes anywhere");
        }
        var (car, shift) = Next();
        int id = leaving ? OwnersCars.LeavingId(car.Owner!.Value) : OwnersCars.ComingId(car.Owner!.Value);
        // How long before anything happens. A busy PC can take many seconds to start the server, and a car that's gone by then was never seen.
        const int start = 25;
        // Coming in, it's a long way off to begin with, so this starts when it's nearly there.
        if (!leaving) while (OwnersCars.At(car, PerSide, Lives.Clock(from.AddSeconds(shift + start)), 0, null, out _) == CarIs.Driving) shift++;
        // Without the burglars, who could be living in that very house.
        using var server = new TestServer(null, "--testTraffic", "true", "--testResidents", "true", "--rules:burglarHours", "0", "--testShift", $"{shift - (leaving ? start : 0)}");
        var watcher = server.Join("Watcher");
        var spot = Road.At(car.Along, car.Left);
        float most = 0, least = 999;
        for (var waited = System.Diagnostics.Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < start + 20 && (leaving ? most < 15 : least > 0.3f); Thread.Sleep(100))
        {
            var heard = TrafficTests.Here(watcher, "van", car.Along + 30, -car.Left, 90);
            foreach (var one in heard.GetProperty("traffic").GetProperty("cars").EnumerateArray())
                if (one.GetProperty("id").GetInt32() == id)
                {
                    float far = Vector2.Distance(new(one.GetProperty("x").GetSingle(), one.GetProperty("z").GetSingle()), spot);
                    (most, least) = (MathF.Max(most, far), MathF.Min(least, far));
                }
        }
        TestContext.Out.WriteLine($"{(leaving ? "leaving" : "coming")}: from {least:0.0} to {most:0.0} m off");
        Assert.That(least, Is.LessThan(leaving ? 3 : 0.31f), "in its spot");
        Assert.That(most, Is.GreaterThan(9), "and on the road");
    }
}
