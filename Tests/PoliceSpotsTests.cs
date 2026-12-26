using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The police never stop inside anything, and whoever cuffed somebody stays with them till there's a car. (PoliceSpots, TakenCars)</summary>
public class PoliceSpotsTests
{
    static InTheRoad Van(Vector2 at, float yaw) => new() { At = at, Yaw = yaw, HalfWide = Parking.HalfWide, HalfLong = Parking.HalfLong };

    /// <summary>The police on their way to a lot, with vans about, till they've all stopped.</summary>
    static BreakIn Comes(int lot, bool otherWay, int officers, Func<float, IReadOnlyList<InTheRoad>> vans)
    {
        var job = new BreakIn(StandIns.For(lot)) { StartHour = 2, PoliceTake = 5, StartedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
        job.InRoadNow = () => vans(job.PoliceAt - job.Time);
        job.PutOnBeat(lot, new Patrols(Road.PerSquare));
        job.HearAlarm(0, 3);
        job.MoveRobber(job.House.Start, 0, 0, 0, 0.05f);
        job.Leave(0);
        job.HearAnswer(12345, 0, otherWay);
        for (int i = 0; i < 900 && !job.PoliceHere; i++) job.Idle(0.1f);
        Assert.That(job.PoliceHere);
        if (officers > 2) job.HearCop(officers - 1, BreakIn.CopMind.Waiting, job.Cops[0], default);
        job.Idle(3);
        return job;
    }

    static (Vector2 at, float yaw) Car(int lot, BreakIn job, int car, bool otherWay)
    {
        var at = Police.Coming(lot, job.House.Van, 0, otherWay && car == 0, out float yaw, job.SpotOf(car));
        return (Road.OutOfLot(lot, at.X, at.Z), (yaw + Road.Lot(lot).yaw + 360) % 360);
    }

    [Test]
    public void ThePoliceStopWhereThereIsRoom([Values(0, 1, 2, 3)] int part, [Values] bool otherWay, [Values(2, 4)] int officers)
    {
        var wrong = new List<string>();
        for (int lot = part; lot < 62; lot += 4)
        {
            if (Business.On(lot) != null) continue;
            var usual = new HouseLayout().Van;
            (Vector2, float) On(float behind)
            {
                var spot = Police.Coming(lot, usual, 0, false, out float turned, behind);
                return (Road.OutOfLot(lot, spot.X, spot.Z), (turned + Road.Lot(lot).yaw + 360) % 360);
            }
            var (first, yaw) = On(0);
            var (second, yawTwo) = On(BreakIn.SecondCar);
            // Theirs outside, one right where the first car goes, one half in the way of the second, and one that parks when they're nearly there.
            foreach (var (what, late, vans) in new[]
            {
                ("nothing", 0f, Array.Empty<InTheRoad>()),
                ("one on the first", 0f, [Van(first, yaw)]),
                ("one on each", 0f, [Van(first, yaw), Van(second, yawTwo)]),
                ("a late one", 1.5f, [Van(first, yaw)]),
            })
            {
                var all = vans.Append(Van(Parking.Outside(lot).at, Parking.Outside(lot).yaw)).ToArray();
                var job = Comes(lot, otherWay, officers, left => left < late || late == 0 ? all : all[^1..]);
                var things = all.Concat(ParkedCars.On(31).Select(c => new InTheRoad { At = Road.At(c.Along, c.Left), Yaw = Road.Turned(c.Along, c.Yaw), HalfWide = c.HalfWide, HalfLong = c.HalfLong })).ToList();
                for (int car = 0; car < officers / 2; car++)
                {
                    var (at, faces) = Car(lot, job, car, otherWay);
                    foreach (var thing in things)
                        if (RideAround.Hits(at, faces, thing.At, thing.Yaw, thing.HalfWide, thing.HalfLong, 0)) wrong.Add($"lot {lot}, {what}: car {car} at {at} is in what's at {thing.At}, {job.SpotOf(car):0.0} back");
                    if (!Road.IsTarmac(at)) wrong.Add($"lot {lot}, {what}: car {car} is off the road");
                    if (MathF.Abs(job.SpotOf(car)) > 45) wrong.Add($"lot {lot}, {what}: car {car} stopped {job.SpotOf(car):0} m off");
                }
                if (officers > 2 && RideAround.Hits(Car(lot, job, 0, otherWay).at, Car(lot, job, 0, otherWay).yaw, Car(lot, job, 1, otherWay).at, Car(lot, job, 1, otherWay).yaw, 0.97f, 2.4f, 0)) wrong.Add($"lot {lot}, {what}: in each other");
            }
        }
        Assert.That(wrong, Is.Empty);
    }

    /// <summary>They get out right by the car, on their feet and not in anybody's van, and they make it up to the house and back.</summary>
    [Test]
    public void TheOfficersGetOutBesideItAndGetBackToIt([Values(4, 5, 11, 26, 40)] int lot)
    {
        var (van, yaw) = Parking.Outside(lot);
        var spot = Police.Coming(lot, new HouseLayout().Van, 0, false, out _);
        var job = Comes(lot, false, 2, _ => [Van(van, yaw), Van(Road.OutOfLot(lot, spot.X, spot.Z), yaw)]);
        for (int i = 0; i < 100 && !(job.IsCopOut(0) && job.IsCopOut(1)); i++) job.Idle(0.1f);
        var car = job.CarLeft!.Value.at;
        Assert.That(MathF.Abs(job.SpotOf(0)), Is.GreaterThan(4), "there was a van there");
        for (int i = 0; i < 2; i++) Assert.That(Vector3.Distance(job.Cops[i].Position with { Y = car.Y }, car), Is.LessThan(12));
        float furthest = 0, began = job.Time;
        for (int i = 0; i < 150; i++)
        {
            job.Idle(0.1f);
            furthest = MathF.Max(furthest, Vector3.Distance(job.Cops[0].Position, car));
        }
        Assert.That(furthest, Is.GreaterThan(5), "they're stuck by the car");
        while (job.SendCopsOff())
        {
            Assert.That(job.Time - began, Is.LessThan(90), "they never got back");
            var was = Enumerable.Range(0, 2).Select(i => (isOut: job.IsCopOut(i), at: job.Cops[i].Position)).ToArray();
            job.Idle(0.1f);
            for (int i = 0; i < 2; i++)
                if (was[i].isOut && !job.IsCopOut(i)) Assert.That(Vector2.Distance(new(was[i].at.X, was[i].at.Z), new(car.X, car.Z)), Is.LessThan(3), "gone before they got to it");
        }
    }

    [Test]
    public void ACopOnTheStreetStaysTillTheresACar()
    {
        const long you = 42;
        var chases = new StreetChases();
        var at = Road.At(45, -4.75f);
        var from = Road.At(40, -1);
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var cop = new Officer { Id = 7, Kind = PatrolKind.OnFoot, X = from.X, Z = from.Y, Yaw = 90, Heading = 90 };
        bool painting = true, kept = false;
        chases.IsKept = who => who == you && kept;
        void Run(float seconds)
        {
            for (float t = 0; t < seconds; t += 0.1f) chases.Run(now = now.AddSeconds(0.1), false, [cop], painting ? [(you, at)] : [], _ => at, _ => false, _ => (painting, kept) = (false, true), [(you, at)], _ => default);
        }
        for (int i = 0; i < 100 && !kept; i++) Run(0.1f);
        Assert.That(kept, "never caught");
        Run(9);
        Assert.That(chases.Now.Single().GoingBack, Is.False, "they walked off with nobody there to take them");
        Assert.That(Vector2.Distance(chases.Now.Single().At, at), Is.LessThan(3));
        kept = false;
        Run(1);
        Assert.That(chases.Now.All(c => c.GoingBack), "and the car's there now");
    }

    /// <summary>With the rest of a crew still in there or not, whoever cuffed them stands there till the car comes, and an empty house keeps going for it.</summary>
    [Test]
    public void ACopInAHouseStaysTillTheresACar()
    {
        var job = RulesTests.Responded(new Vector3(7, 0, 7), 0);
        Assert.That(job.CauseOfDeath, Is.EqualTo(BreakIn.Cuffed));
        bool kept = false; // nobody's sent for one yet
        job.IsKept = _ => kept;
        int cop = Enumerable.Range(0, job.CopsSent).MinBy(i => Vector3.Distance(job.Cops[i].Position, new(7, 0, 7)));
        var stood = job.Cops[cop].Position;
        job.Leave(0);
        job.SendCopsOff();
        for (int i = 0; i < 10; i++) job.Idle(0.1f);
        kept = true;
        for (int i = 0; i < 120; i++) job.Idle(0.1f);
        Assert.That(job.StillGoing);
        Assert.That(Vector3.Distance(job.Cops[cop].Position, stood), Is.LessThan(0.1f), "they walked off with nobody there to take them");
        kept = false;
        for (int i = 0; i < 60; i++) job.Idle(0.1f);
        Assert.That(Vector3.Distance(job.Cops[cop].Position, stood), Is.GreaterThan(2), "and the car's there now");
    }

    [Test]
    public void EveryPaneThatSlopesCanBeSeenFromInside()
    {
        // The back window and a side one, as the model has them: a sheet, and a pane.
        Vector3[] at = [new(-0.7f, 0.96f, -1.55f), new(0.7f, 0.96f, -1.55f), new(0, 1.38f, -0.85f), new(0.88f, 1, -0.5f), new(0.88f, 1, 0.5f), new(0.88f, 1.3f, 0)];
        var both = CopCar.BothSides([0, 1, 2, 3, 4, 5], i => at[i]);
        Assert.That(both, Is.EqualTo(new[] { 0, 1, 2, 3, 4, 5, 0, 2, 1 }));
    }
}
