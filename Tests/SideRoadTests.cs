using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The roads that turn off the main one, and that nothing on the main one moved to make room for them. (docs/plan-map.md, step 1)</summary>
public sealed class SideRoadTests
{
    const int Two = 32;

    static IEnumerable<Road.Side> All => Road.SideRoads;

    static float FromPlot(int lot, Vector2 at)
    {
        var p = Road.InLot(lot, at.X, at.Y);
        const float near = -HouseLayout.Yard, far = HouseLayout.LotSize + HouseLayout.Yard;
        return Vector2.Distance(p, new Vector2(Math.Clamp(p.X, near, far), Math.Clamp(p.Y, near, far)));
    }

    [Test]
    public void EveryLotStaysPut()
    {
        for (int lot = 0; lot < Road.MostSquares * Road.PerSquare * 2; lot++)
        {
            Assert.That(Road.Lot(lot), Is.EqualTo(RoadBefore.Lot(lot)), $"lot {lot}");
            Assert.That(Road.PlotStart(lot / 2), Is.EqualTo(RoadBefore.PlotStart(lot / 2)));
        }
    }

    [Test]
    public void EverySpotInTownKeepsItsNumbers()
    {
        int kept = 0, moved = 0;
        for (float x = -90; x < 260; x += 1.7f)
            for (float z = -190; z < 330; z += 1.7f)
            {
                var (along, left) = RoadBefore.From(x, z);
                if (x < Road.JoinsAt) continue; // it was woods, and now it's the outskirts
                bool matters = Math.Abs(left) <= Road.Edge || Math.Abs(left) <= Road.Back && RoadBefore.HouseAt(along) >= 0 || StorageLot.Contains(x, z) || PoliceStation.Contains(x, z);
                var now = Road.From(x, z);
                if (Math.Abs(now.along - along) < 0.005f && Math.Abs(now.left - left) < 0.005f) kept++;
                else if (matters) Assert.Fail($"{x}, {z} was {along}, {left} and now it's {Road.From(x, z)}");
                else moved++;
            }
        for (float along = Road.JoinsAt; along < 3000; along += 3.1f)
        {
            Assert.That(Vector2.Distance(Road.At(along, 2), RoadBefore.At(along, 2)), Is.LessThan(0.005f));
            Assert.That(Road.YawAt(along), Is.EqualTo(RoadBefore.YawAt(along)));
        }
        Assert.That(kept, Is.GreaterThan(19 * moved / 10)); // only out in the grass, where a new road's nearer now
    }

    [Test]
    public void NoStreetHasAGapOrAKink()
    {
        foreach (var side in All)
            for (float along = side.Starts; along < side.Ends - 0.25f; along += 0.25f)
            {
                foreach (float left in new[] { -side.Edge + 0.5f, 0, side.Edge - 0.5f })
                    Assert.That(Vector2.Distance(Road.At(along, left), Road.At(along + 0.25f, left)), Is.InRange(0.1f, 0.45f), $"{side.Name}, {along - side.Starts} on");
                float turn = Math.Abs((Road.YawAt(along + 0.25f) - Road.YawAt(along) + 540) % 360 - 180);
                Assert.That(turn, Is.LessThan(2), $"{side.Name}, {along - side.Starts} on");
            }
    }

    [Test]
    public void AJunctionIsOnePlace()
    {
        foreach (var junction in Road.Junctions)
        {
            Assert.That(junction.Across, Is.LessThan(10));
            if (!Road.IsMain(junction.B)) Assert.That(Road.SideAt(junction.B), Is.Not.SameAs(Road.SideAt(junction.A)));
        }
        foreach (var side in All)
        {
            Assert.That(Road.Junctions.Count(j => j.B == side.Starts && j.Across == 0), Is.EqualTo(1), $"the start of {side.Name}");
            Assert.That(Road.Junctions.Count(j => j.B == side.Ends && j.Across == 0), Is.EqualTo(side.IsDeadEnd ? 0 : 1), $"the end of {side.Name}");
        }
    }

    [Test]
    public void NoStreetIsInAYard()
    {
        foreach (var side in All)
            for (float along = side.Starts; along <= side.Ends; along += 0.5f)
                for (int lot = 0; lot < Two * 2; lot++)
                    Assert.That(FromPlot(lot, Road.At(along, 0)), Is.GreaterThan(side.Edge - 0.06f), $"{side.Name}, {along - side.Starts} on, and lot {lot}");
        foreach (var side in All.Where(s => s.IsDeadEnd))
            for (int lot = 0; lot < Two * 2; lot++)
                Assert.That(FromPlot(lot, Road.At(side.Ends, 0)), Is.GreaterThan(Road.Turnaround + 1.5f), $"turning around in {side.Name}, and lot {lot}");
    }

    [Test]
    public void NoTwoStreetsOverlapWhereThereIsNoJunction()
    {
        var main = new List<Vector2>();
        for (float along = Road.WestEnd; along < Road.NorthEnd(Two); along += 1) main.Add(Road.At(along, 0));
        foreach (var side in All)
            for (float along = side.Starts; along <= side.Ends; along += 0.5f)
            {
                var at = Road.At(along, 0);
                if (All.Append(null).Any(o => o != side && IsByJunction(side, o, at))) continue;
                float near = float.MaxValue;
                foreach (var m in main) near = MathF.Min(near, Vector2.DistanceSquared(m, at));
                Assert.That(MathF.Sqrt(near), Is.GreaterThan(side.Edge + Road.Edge), $"{side.Name}, {along - side.Starts} on, and the main road");
                foreach (var other in All.Where(o => o != side))
                    for (float a = other.Starts; a <= other.Ends; a += 1)
                        Assert.That(Vector2.Distance(Road.At(a, 0), at), Is.GreaterThan(side.Edge + other.Edge), $"{side.Name} and {other.Name}");
            }
    }

    [Test]
    public void NumbersNeverOverlap()
    {
        foreach (var side in All)
        {
            Assert.That(side.Length, Is.LessThan(600));
            foreach (float along in new[] { side.Starts - 90, side.Starts, side.Ends, side.Ends + 90 }) Assert.That(Road.SideAt(along), Is.SameAs(side));
        }
        for (float along = -900; along < 20000; along += 97) Assert.That(Road.IsMain(along));
    }

    /// <summary>Near where these two meet. That's a lot of road where one curves off the other.</summary>
    static bool IsByJunction(Road.Side one, Road.Side other, Vector2 at) => Meetings.Any(m => (m.a == one && m.b == other || m.a == other && m.b == one) && Vector2.Distance(m.at, at) < m.reach);

    static readonly List<(Road.Side a, Road.Side b, Vector2 at, float reach)> Meetings = Road.Junctions.Select(j =>
        (Road.SideAt(j.A), Road.SideAt(j.B), Road.At(j.A, 0), MathF.Abs(MathF.Sin((Road.YawAt(j.A) - Road.YawAt(j.B)) * MathF.PI / 180)) < 0.6f ? 36f : 15f)).ToList();

    [Test]
    public void EverySpotOnOneGoesThereAndBack()
    {
        foreach (var side in All)
            for (float along = side.Starts + 6; along < side.Ends - 6; along += 0.7f)
                foreach (float left in new[] { -side.Half, 0, side.Half * 0.7f })
                {
                    var at = Road.At(along, left);
                    var back = Road.From(at.X, at.Y);
                    if (Road.IsMain(back.along) && Math.Abs(back.left) <= Road.Edge && IsByJunction(side, null, at)) continue; // still in the junction
                    // Or in one with another side road, where it's on both.
                    if (Road.SideAt(back.along) is { } other && other != side && IsByJunction(side, other, at)) continue;
                    Assert.That(back.along, Is.EqualTo(along).Within(0.02f), side.Name);
                    Assert.That(back.left, Is.EqualTo(left).Within(0.02f), side.Name);
                    Assert.That(Road.IsTarmac(at, 0.1f), side.Name);
                }
    }

    [Test]
    public void NothingIsInTheWayWhereARoadTurnsOff()
    {
        foreach (var side in All)
        {
            foreach (float end in side.IsDeadEnd ? new[] { side.Starts } : new[] { side.Starts, side.Ends })
                for (float on = 0; on < 25; on += 0.25f)
                    foreach (float left in new[] { -side.Half + 0.1f, 0, side.Half - 0.1f })
                        Assert.That(Road.IsTarmac(Road.At(end + (end == side.Starts ? on : -on), left)), $"{side.Name}, {on} in, {left} over");
        }
    }

    [Test]
    public void EveryStreetHasItsOwnName()
    {
        var names = All.Select(s => s.Name).Concat(Road.WestStreets.Skip(1).Select(w => w.name)).Concat(Enumerable.Range(0, Road.MostSquares * Road.Sides).Select(Road.NameOf)).ToList();
        Assert.That(names, Is.Unique);
        foreach (var side in All) Assert.That(Road.NameAt(side.Starts + 20), Is.EqualTo(side.Name));
    }

    [Test]
    public void SteppingOnGoesOntoWhateverTheRoadJoinsAndStopsAtADeadEnd()
    {
        foreach (var side in All)
        {
            Assert.That(Road.Step(side.Starts + 20, 1, 5), Is.EqualTo((side.Starts + 25, 1)));
            Assert.That(Road.SideAt(Road.Step(side.Starts + 20, -1, 40).Value.along), Is.Not.SameAs(side), $"out of the start of {side.Name}");
            var past = Road.Step(side.Ends - 5, 1, 30);
            if (side.IsDeadEnd) Assert.That(past, Is.Null);
            else Assert.That(Road.IsMain(past.Value.along), $"out of the end of {side.Name}");
        }
        Assert.That(Road.Step(0, -1, 0 - Road.WestEnd + 5), Is.Null, "there's nothing out there");
    }

    [Test]
    public void VansParkOnOneAndNeverPastTheEndOrInTheJunction()
    {
        foreach (var side in All)
        {
            var parked = new List<(Vector2 at, float yaw)>();
            float along = side.Starts + side.Length / 2, left = side.Half - 1.05f;
            for (int i = 0; i < (side.Length < 40 ? 4 : 6); i++)
            {
                var (a, l, yaw) = Parking.Near(along, left, Road.Turned(along, 90), parked);
                var at = Road.At(a, l);
                Assert.That(Road.SideAt(a), Is.SameAs(side));
                Assert.That(a, Is.InRange(side.Starts + 6, side.Ends), side.Name);
                Assert.That(parked.Any(o => Parking.Overlap(at, yaw, o.at, o.yaw)), Is.False, $"{side.Name}, van {i + 1}");
                Assert.That(Road.IsTarmac(at), side.Name);
                parked.Add((at, yaw));
            }
        }
    }

    // The way there

    static List<float> Spots()
    {
        var spots = new List<float>();
        foreach (var side in All) spots.AddRange([side.Starts + 15, side.Starts + side.Length / 2, side.Ends - 15]);
        for (float along = Road.WestEnd + 10; along < 1100; along += 113) spots.Add(along);
        return spots;
    }

    [Test, Explicit]
    public void HowLongFindingTheWayTakes()
    {
        var spots = Spots();
        for (int pass = 0; pass < 3; pass++)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int n = 0;
            float sum = 0;
            for (; n < 4000; n++) sum += ShortWay.Far(spots[n * 7 % spots.Count], spots[n * 13 % spots.Count]);
            TestContext.Out.WriteLine($"way: {clock.Elapsed.TotalMicroseconds / n:0.0} us");
            clock.Restart();
            for (n = 0; n < 40000; n++) sum += Road.From(n * 7 % 550 - 420, n * 13 % 380 - 120).along;
            TestContext.Out.WriteLine($"from: {clock.Elapsed.TotalMicroseconds / n:0.0} us");
        }
    }

    [Test]
    public void ThereIsAWayFromEverywhereToEverywhere()
    {
        var spots = Spots();
        foreach (float a in spots)
            foreach (float b in spots.Where(s => s <= a)) // the way back is the same way
            {
                var way = ShortWay.Between(a, b);
                Assert.That((way[0].from, way[^1].to), Is.EqualTo((a, b)), $"{a} to {b}");
                foreach (var (from, to) in way) Assert.That(Road.SideAt(from), Is.SameAs(Road.SideAt(to)), $"{a} to {b}");
                for (int i = 1; i < way.Count; i++) Assert.That(Vector2.Distance(Road.At(way[i - 1].to, 0), Road.At(way[i].from, 0)), Is.LessThan(10), $"{a} to {b} jumps");
                float far = ShortWay.Far(a, b);
                Assert.That(far, Is.LessThan(6000), $"{a} to {b}");
                Assert.That(ShortWay.Far(b, a), Is.EqualTo(far).Within(0.05f), $"{a} to {b}, and back");
                Assert.That(far, Is.GreaterThan(Vector2.Distance(Road.At(a, 0), Road.At(b, 0)) - 0.05f), $"{a} to {b}");
                if ((spots.IndexOf(a) + spots.IndexOf(b)) % 6 != 0) continue; // it looks for the way again at every step
                // Nobody jumps on the way.
                var was = Road.At(a, 0);
                for (float on = 3; on <= far; on += 3)
                {
                    var at = Road.At(ShortWay.On(a, b, on).along, 0);
                    Assert.That(Vector2.Distance(was, at), Is.LessThan(11.5f), $"{a} to {b}, {on} m on");
                    was = at;
                }
                Assert.That(ShortWay.On(a, b, far + 1).along, Is.EqualTo(b).Within(0.01f), $"{a} to {b}");
            }
    }

    /// <summary>It used to go around in circles between two junctions at the same spot, and never come back.</summary>
    [Test]
    public void EveryWayIsFoundAndIsNoLongerThanTheMainRoad()
    {
        var spots = Road.Junctions.SelectMany(j => new[] { j.A, j.B, j.A + 0.3f, j.B - 0.3f }).Concat(Spots()).ToList();
        var search = Task.Run(() =>
        {
            foreach (float a in spots)
                foreach (float b in spots)
                {
                    float far = ShortWay.Far(a, b);
                    if (Road.IsMain(a) && Road.IsMain(b) && far > Math.Abs(a - b) + 0.1f) return $"{a} to {b} is {far}";
                }
            return null;
        });
        Assert.That(search.Wait(18000), "it's going around in circles");
        Assert.That(search.Result, Is.Null);
    }

    [Test]
    public void TheNewSquareIsJoinedOnBothSides()
    {
        // Round by Fence Post Road, and up behind the houses.
        float corner = Road.PlotStart(6) + 11, there = Road.PlotStart(Road.PerSquare + 6) + 11;
        var way = ShortWay.Between(corner, there);
        Assert.That(way.Any(w => Road.SideAt(w.from)?.Name == "Long Way Home"));
        Assert.That(ShortWay.Far(corner, there), Is.LessThan(Math.Abs(there - corner) / 2), "that's a lot shorter than the main road");
        Assert.That(ShortWay.Between(-20, Road.PlotStart(Road.PerSquare) + 5).All(w => Road.IsMain(w.from)), "and from the west end, the main road is");
    }

    [Test]
    public void TheAlleyIsAShortcutAndADeadEndIsNot()
    {
        var alley = All.First(s => s.Name == "Shortcut Alley");
        float top = 10, bottom = Road.Junctions.First(j => j.B == alley.Ends).A;
        Assert.That(ShortWay.Between(top, bottom).Any(w => Road.SideAt(w.from) == alley));
        foreach (float a in Spots().Where(Road.IsMain))
            foreach (float b in Spots().Where(Road.IsMain))
                Assert.That(ShortWay.Between(a, b).All(w => Road.SideAt(w.from) is not { IsDeadEnd: true }), $"{a} to {b}");
    }
}
