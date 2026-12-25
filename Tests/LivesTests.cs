using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>People who live somewhere, go out, and come home. (docs/plan-people.md, step 1)</summary>
public sealed class LivesTests
{
    const int PerSide = 32;
    static IEnumerable<int> Lots => Enumerable.Range(0, PerSide * 2).Where(l => Business.On(l) == null);

    [Test]
    public void OneInFiveIsInByDayAndABitOverHalfAtNight()
    {
        double Share(float from, float to)
        {
            int home = 0, all = 0;
            for (int day = 100; day < 130; day++)
                for (float hour = from; hour < to; hour += 0.5f)
                    for (int lot = 0; lot < 400; lot++, all++)
                        if (Lives.IsHome(lot, Lives.Clock(day, hour))) home++;
            return home / (double)all;
        }
        double atDay = Share(8, 18), atNight = Share(18, 32);
        TestContext.Out.WriteLine($"day {atDay:0.000} night {atNight:0.000}");
        Assert.That(atDay, Is.InRange(0.17, 0.24));
        Assert.That(atNight, Is.InRange(0.5, 0.6));
    }

    [Test]
    public void YouCanLearnWhenSomebodyGoesToWork()
    {
        int lot = Lots.First(l => Lives.RoutineOf(l) == Routine.Days);
        var left = new List<double>();
        for (int day = 100; day < 160; day++)
        {
            var out_ = Lives.OutNow(lot, Lives.Clock(day, 12));
            Assert.That(out_, Is.Not.Null, "they work days, or they're away");
            if (!out_!.Away) left.Add((out_.Leaves - Lives.Clock(day, 0)) / Lives.Hour);
        }
        Assert.That(left, Has.Count.GreaterThan(20));
        Assert.That(left.Max() - left.Min(), Is.InRange(0.1, 0.34), "ten minutes in town either way, and never the same");
    }

    [Test]
    public void EveryWayOutIsOneTheyCanWalk()
    {
        foreach (int lot in Lots)
        {
            var way = Lives.WayOut(lot);
            Assert.That(way, Has.Count.GreaterThan(1), $"lot {lot} has no way out");
            float edge = MathF.Abs(way[^1].Y);
            Assert.That(edge, Is.InRange(Road.Edge, Road.Edge + 1), $"lot {lot} stops in the yard");
            foreach (var p in way) Assert.That(Road.HouseAt(p.X), Is.EqualTo(lot / 2), $"lot {lot} goes through next door");
            var at = Road.At(way[^1].X, way[^1].Y);
            var (x, z) = (Road.InLot(lot, at.X, at.Y).X, Road.InLot(lot, at.X, at.Y).Y);
            Assert.That(z, Is.InRange(-3, -2), $"lot {lot} comes out somewhere else than the front ({x}, {z})");
            var house = StandIns.For(lot);
            for (int i = 1; i < way.Count; i++)
                for (float t = 0; t <= 1; t += 0.05f)
                {
                    var on = Vector2.Lerp(way[i - 1], way[i], t);
                    var map = Road.At(on.X, on.Y);
                    var here = Road.InLot(lot, map.X, map.Y);
                    foreach (var (post, half) in FrontYard.Posts(house)) Assert.That(MathF.Max(MathF.Abs(here.X - post.X), MathF.Abs(here.Y - post.Y)), Is.GreaterThan(half + 0.2f), $"lot {lot} walks into a post");
                    Assert.That(house.Pits.Contains(Tile.At(new Vector3(here.X, 0, here.Y))), Is.False, $"lot {lot} walks into a hole");
                }
        }
    }

    [Test]
    public void NobodyJumpsOrIsInTwoPlaces()
    {
        // A whole day, half a second at a time.
        var homes = Lots.ToDictionary(l => l, l => AtHome.Of(StandIns.For(l)));
        var last = new Dictionary<int, Vector2>();
        var began = new DateTime(2026, 12, 25, 6, 0, 0, DateTimeKind.Utc);
        float most = 0;
        int crowd = 0, asked = 0, busiest = 0;
        for (double s = 0; s < TownClock.DaySeconds; s += 0.5)
        {
            var now = began.AddSeconds(s);
            double clock = Lives.Clock(now);
            var here = new Dictionary<int, Vector2>();
            foreach (var one in Lives.Out(now, PerSide, _ => true, null))
            {
                int lot = -1 - one.Id;
                Assert.That(here.ContainsKey(lot), Is.False, $"two of lot {lot}");
                Assert.That(Lives.IsHome(lot, clock), Is.False, $"lot {lot} is out and in");
                here[lot] = new Vector2(one.X, one.Z);
            }
            (crowd, asked, busiest) = (crowd + here.Count, asked + 1, Math.Max(busiest, here.Count));
            foreach (int lot in Lots.Where(l => Lives.IsHome(l, clock)))
            {
                var at = Lives.Inside(homes[lot], lot, clock).Position;
                here[lot] = Road.OutOfLot(lot, at.X, at.Z);
            }
            foreach (var (lot, at) in here)
                if (last.TryGetValue(lot, out var was))
                {
                    float moved = Vector2.Distance(was, at);
                    bool toBed = moved > 1.2f && MathF.Abs((float)(clock % 3600 / Lives.Hour) - Residents.BedAt) < 0.05f || MathF.Abs((float)(clock % 3600 / Lives.Hour) - Residents.UpAt) < 0.05f || clock % 3600 < 1;
                    if (!toBed) Assert.That(moved, Is.LessThan(2.2f), $"lot {lot} jumped at {TownClock.Show((float)(clock % 3600 / Lives.Hour))}, {Lives.RoutineOf(lot)}");
                    most = Math.Max(most, toBed ? 0 : moved);
                }
                else if (last.Count > 0)
                {
                    // Out of nowhere only means from past one end of the road, or out of their car.
                    var (along, _) = Road.From(at.X, at.Y);
                    if (ParkedCars.Of(lot) is { } car && MathF.Abs(car.Along - along) < 1) continue;
                    Assert.That(along < Road.FootWest + 3 || along > Road.NorthEnd(PerSide) + Road.OutOfSight - 3, $"lot {lot} turned up at {along}");
                }
            last = here;
        }
        TestContext.Out.WriteLine($"{crowd / (double)asked:0.0} out at a time, {busiest} at the most, {most:0.00} m the longest step");
        Assert.That(crowd / (double)asked, Is.InRange(1, 8));
    }

    [Test]
    public void SomebodyHeldUpIsntHomeYet()
    {
        int lot = Lots.First(l => Lives.RoutineOf(l) == Routine.Days);
        var trip = Enumerable.Range(100, 20).Select(d => Lives.OutNow(lot, Lives.Clock(d, 12))!).First(o => !o.Away);
        Assert.That(Lives.IsHome(lot, trip.Back + 5));
        Assert.That(Lives.IsHome(lot, trip.Back + 5, 8), Is.False, "still on their way up the walk");
        Assert.That(Lives.IsHome(lot, trip.Back + 9, 8));
        Assert.That(Lives.IsDoorOpen(lot, trip.Leaves + 1) && Lives.IsDoorOpen(lot, trip.Back - 1));
        Assert.That(Lives.IsDoorOpen(lot, trip.Leaves + 60), Is.False);
    }

    [Test]
    public void TheMailOnlyPilesUpForSomebodyWhosAway()
    {
        var seen = new HashSet<int>();
        foreach (int lot in Lots)
            for (int day = 100; day < 120; day++)
            {
                double clock = Lives.Clock(day, 13);
                int mail = Lives.MailAt(lot, clock);
                if (mail > 0) Assert.That(Lives.OutNow(lot, clock)!.Away);
                seen.Add(mail);
            }
        Assert.That(seen, Is.EquivalentTo(new[] { 0, 1, 2, 3 }));
    }

    [Test]
    public void ComingHomeToABreakInTheyUseTheFrontDoor()
    {
        foreach (bool broken in new[] { false, true })
        {
            int lot = Lots.First(l => Lives.RoutineOf(l) == Routine.Days);
            var job = new BreakIn(StandIns.For(lot)) { StartHour = 17 };
            int door = job.Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor);
            if (broken) job.States[job.Id(EntityKind.Door, door)].State = (int)DoorState.Smashed;
            Assert.That(job.ComeHome(Temper.Calls, byDoor: true));
            Assert.That((job.States[job.OtherId].Position - AtHome.Of(job.House)!.Door).Length(), Is.LessThan(0.1f));
            Assert.That(job.IsOpen(door));
            Assert.That(job.ComeHome(Temper.Calls, byDoor: true), Is.False, "there's only one of them");
            Assert.That(job.ResidentKnows, Is.False);
            ResidentTests.Run(job, job.House.Start, 8);
            Assert.That(job.IsOpen(door), Is.EqualTo(broken), "they shut it behind them, if there's still a door");
        }
    }

    [Test]
    public void TheyOpenTheDoorBeforeTheyreThroughIt()
    {
        int lot = Lots.First(l => Lives.RoutineOf(l) == Routine.Days);
        var trip = Enumerable.Range(100, 20).Select(d => Lives.OutNow(lot, Lives.Clock(d, 12))!).First(o => !o.Away);
        Assert.That(Lives.IsArriving(lot, trip.Back - 10), Is.False);
        Assert.That(Lives.IsArriving(lot, trip.Back - 1));
        Assert.That(Lives.IsArriving(lot, trip.Leaves + 1), Is.False, "that's them leaving");
        var job = new BreakIn(StandIns.For(lot)) { StartHour = 17 };
        int door = job.Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor);
        job.OpenUp();
        Assert.That(job.IsOpen(door) && !job.HasResident);
        Assert.That(job.ComeHome(Temper.Calls, byDoor: true));
        ResidentTests.Run(job, job.House.Start, 8);
        Assert.That(job.IsOpen(door), Is.False);
    }

    [Test]
    public void AServerSendsThemHomeInTheMiddleOfIt()
    {
        using var server = new TestServer(null, "--testHour", "12", "--testResidents", "true");
        var burglar = server.Join("Burglar");
        server.Sql("UPDATE houses SET lot = 90 WHERE account = $0", server.Join("Far away").Id);
        int day = (int)(DateTime.Now.Date - DateTime.UnixEpoch).TotalDays;
        int home = Lots.First(l => l != burglar.Lot && Lives.OutNow(l, Lives.Clock(day, 12)) is { Away: false } && Lives.IsHome(l, Lives.Clock(day, 19)));
        var job = burglar.Need("POST", $"/street/{home}/rob");
        string id = job.GetProperty("id").GetString()!;
        var start = StandIns.For(home).Start;
        int number = 0;
        string Step() => burglar.Need("POST", "/robbery/" + id, new { number = ++number, text = FormattableString.Invariant($"move 0.05 {start.X} {start.Y} {start.Z} 0 0 0") }).GetProperty("reply").GetString()!;
        for (int i = 0; i < 3; i++) Assert.That(Step(), Does.Not.Contain("owner "), "they're at work");
        double back = Lives.OutNow(home, Lives.Clock(day, 12))!.Back;
        burglar.Need("POST", "/operator/test", new { what = "hour", n = (back - 1 - Lives.Clock(day, 0)) / Lives.Hour });
        int front = new BreakIn(StandIns.For(home)).Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor);
        string arriving = Step();
        Assert.That(arriving, Does.Contain($"their {(int)EntityKind.Door} {front} "), "the door opens before they're through it");
        Assert.That(arriving, Does.Not.Contain("owner "), "and they aren't in yet");
        burglar.Need("POST", "/operator/test", new { what = "hour", n = 19 });
        Assert.That(Step(), Does.Contain("owner "), "they'd be back by now");
    }
}
