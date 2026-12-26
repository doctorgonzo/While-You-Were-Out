using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The police car on its way to the jail gets around what's in the road, and nothing keeps it there. (RideAround)</summary>
public class RideAroundTests
{
    const int PerSide = 31;
    const float Wide = 0.9f, Long = 2.3f; // the car, without the room it likes to leave

    static readonly InTheRoad[] Curbs = [.. ParkedCars.On(PerSide).Select(c => new InTheRoad { At = Road.At(c.Along, c.Left), Yaw = Road.Turned(c.Along, c.Yaw), HalfWide = c.HalfWide, HalfLong = c.HalfLong })];

    static InTheRoad Van(Vector2 at, float yaw) => new() { At = at, Yaw = yaw, HalfWide = Parking.HalfWide, HalfLong = Parking.HalfLong };

    static bool Touches((Vector2 at, float yaw, float speed) car, InTheRoad thing)
    {
        Vector2 Way(float yaw) => new(MathF.Sin(yaw * MathF.PI / 180), MathF.Cos(yaw * MathF.PI / 180));
        Vector2 a = Way(car.yaw), b = Way(thing.Yaw), aSide = new(a.Y, -a.X), bSide = new(b.Y, -b.X), off = thing.At - car.at;
        if (off.Length() > 8) return false;
        return new[] { a, aSide, b, bSide }.All(w => MathF.Abs(Vector2.Dot(off, w)) < Long * MathF.Abs(Vector2.Dot(a, w)) + Wide * MathF.Abs(Vector2.Dot(aSide, w)) + thing.HalfLong * MathF.Abs(Vector2.Dot(b, w)) + thing.HalfWide * MathF.Abs(Vector2.Dot(bSide, w)));
    }

    /// <summary>All the way there. How long it took, and what it touched on the way.</summary>
    static (float takes, List<string> hits) Goes(JailRide ride, Func<float, IReadOnlyList<InTheRoad>> things, IReadOnlyList<Vector2> people = null, string what = "", float most = 200)
    {
        const float dt = 0.1f;
        var car = new RideAround(ride);
        var hits = new List<string>();
        float took = 0;
        var was = car.Where;
        for (; car.So < ride.Takes; took += dt)
        {
            if (took > most) Assert.Fail($"{what}: stuck at {was.at}, {car.So:0.0} of {ride.Takes:0.0} seconds along");
            float so = car.So;
            var there = things(took);
            car.Run(dt, there, people ?? []);
            Assert.That(car.So, Is.GreaterThanOrEqualTo(so), what);
            var now = car.Where;
            Assert.That(Vector2.Distance(was.at, now.at), Is.LessThan(JailRide.Speed * dt * 1.35f + 0.1f), $"{what}: a jump after {took:0.0} seconds");
            was = now;
            foreach (var thing in there)
                if (Touches(now, thing)) hits.Add($"{what}: into what's at {thing.At} from {now.at}, {took:0.0} seconds in, {car.Side:0.0} over");
            foreach (var person in people ?? [])
                if (Touches(now, new InTheRoad { At = person, Yaw = now.yaw, HalfWide = 0.25f, HalfLong = 0.25f })) hits.Add($"{what}: over somebody at {person}");
        }
        return (took, hits);
    }

    [Test]
    public void ItGoesPastEveryParkedCar([Values(0, 1, 2, 3)] int part, [Values] bool sentFor)
    {
        var hits = new List<string>();
        for (int lot = part; lot < PerSide * 2; lot += 4)
        {
            var (at, yaw) = Parking.Outside(lot);
            if (!JailRide.Needed(at)) continue;
            JailRide ride;
            if (sentFor) ride = new(at, null, true);
            else
            {
                // The one that came for them, parked behind their van.
                var spot = Police.Coming(lot, StandIns.For(lot).Van, 0, false, out float turned);
                ride = new(Road.OutOfLot(lot, spot.X, spot.Z), (turned + Road.Lot(lot).yaw + 360) % 360);
            }
            InTheRoad[] all = [.. Curbs, Van(at, yaw)];
            var (takes, into) = Goes(ride, _ => all, what: $"lot {lot}");
            hits.AddRange(into.Take(1));
            Assert.That(takes, Is.LessThan(ride.Takes + 25), $"lot {lot} takes forever");
        }
        Assert.That(hits, Is.Empty);
    }

    /// <summary>A long straight bit of the way there, and how far along it this many seconds in is.</summary>
    static (JailRide ride, Vector2 at, float yaw) Straight()
    {
        var ride = new JailRide(Parking.Outside(20).at);
        for (float s = JailRide.Loads + 3; s < ride.Takes; s += 0.25f)
            if (Enumerable.Range(-8, 20).All(i => MathF.Abs(ride.At(s + i * 0.25f).yaw - ride.At(s).yaw) < 0.5f) && ride.At(s) is var (at, yaw, _)) return (ride, at, yaw);
        throw new InvalidOperationException("nowhere's straight");
    }

    static Vector2 Right(float yaw) => new(MathF.Cos(yaw * MathF.PI / 180), -MathF.Sin(yaw * MathF.PI / 180));

    [Test]
    public void ItGoesAroundAVanInTheRoad([Values(-2f, -0.5f, 0f, 1f)] float over, [Values(0f, 25f)] float turned)
    {
        var (ride, at, yaw) = Straight();
        InTheRoad[] all = [Van(at + Right(yaw) * over, yaw + turned)];
        var (takes, hits) = Goes(ride, _ => all);
        Assert.That(hits, Is.Empty);
        Assert.That(takes, Is.LessThan(ride.Takes + 6));
    }

    [Test]
    public void ItDoesntDriveThroughWhoeverIsInFront([Values(0f, 6f, -7f)] float speed)
    {
        var (ride, at, yaw) = Straight();
        var ahead = new Vector2(Right(yaw).Y * -1, Right(yaw).X);
        // In the same lane, or coming the other way in theirs.
        float over = speed < 0 ? -1.2f : 0, there = Enumerable.Range(0, 2000).Select(i => i * 0.02f).MinBy(s => Vector2.Distance(ride.At(s).at, at));
        InTheRoad Other(float t) => new() { At = at + Right(yaw) * over + ahead * speed * (t - there), Yaw = speed < 0 ? yaw + 180 : yaw, Going = ahead * speed, HalfWide = 0.95f, HalfLong = 2.2f };
        var (_, hits) = Goes(ride, t => MathF.Abs(t - there) < 9 ? [Other(t)] : []);
        Assert.That(hits, Is.Empty);
    }

    [Test]
    public void ItGoesAroundSomebodyStandingThere()
    {
        var (ride, at, _) = Straight();
        var (takes, hits) = Goes(ride, _ => [], [at]);
        Assert.That(hits, Is.Empty);
        Assert.That(takes, Is.LessThan(ride.Takes + 6));
    }

    /// <summary>From one side to the other. It waits a while, and then it goes anyway: nobody's stuck in the back of it for good.</summary>
    [Test]
    public void NothingHoldsItForGood([Values] bool people)
    {
        var (ride, at, yaw) = Straight();
        InTheRoad[] vans = people ? [] : [.. Enumerable.Range(-3, 7).Select(i => Van(at + Right(yaw) * (i * 2), yaw))];
        Vector2[] crowd = people ? [.. Enumerable.Range(-14, 29).Select(i => at + Right(yaw) * (i * 0.6f))] : [];
        var (takes, hits) = Goes(ride, _ => vans, crowd, most: 60);
        Assert.That(hits, Is.Not.Empty, "it wasn't in the way after all");
        Assert.That(takes, Is.InRange(ride.Takes + 3, ride.Takes + 25));
    }

    /// <summary>What everybody's game does with what it's told: it slows down when the car does, and never goes back.</summary>
    [Test]
    public void TheClockKeepsUpWithOneThatStops()
    {
        var clock = new RideClock(0);
        float so = 0, was = 0;
        for (int i = 0; i < 600; i++)
        {
            float rate = i is > 200 and < 400 ? 0 : 1;
            so += rate / 60;
            if (i % 12 == 0) clock.Hear(so, rate);
            clock.Run(1 / 60f);
            Assert.That(clock.Now, Is.GreaterThanOrEqualTo(was));
            Assert.That(clock.Now, Is.EqualTo(so).Within(0.4f), $"{i / 60f:0.0} seconds in");
            was = clock.Now;
        }
    }
}
