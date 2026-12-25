using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The streets around City Hall and the jail. (docs/plan-map.md, step 3)</summary>
public class OutskirtsTests
{
    const int Two = 2 * Road.PerSquare;

    static float InFront((float x0, float z0, float x1, float z1) lot, float z) => Road.From((lot.x0 + lot.x1) / 2, z).along;
    static float CityHall => InFront(Road.CityHall, -14);
    static float Jail => Road.From(-238, 210).along;

    [Test]
    public void NobodyWalksThroughTheWall()
    {
        foreach (int perSide in new[] { Two, 2 * Two })
        {
            // Everywhere can be walked to from everywhere else.
            const int step = 3;
            bool In(int i, int j) => Road.IsInside(i * step + 0.5f, j * step + 0.5f, perSide);
            var seen = new HashSet<(int, int)> { (0, 0) };
            var next = new Queue<(int i, int j)>(seen);
            while (next.TryDequeue(out var at))
                foreach (var to in new[] { (at.i + 1, at.j), (at.i - 1, at.j), (at.i, at.j + 1), (at.i, at.j - 1) })
                    if (In(to.Item1, to.Item2) && seen.Add(to)) next.Enqueue(to);
            for (int i = -200; i < 200; i++)
                for (int j = -100; j < 400; j++) if (In(i, j) && !seen.Contains((i, j))) Assert.Fail($"{i * step}, {j * step} is shut off");

            // The wall has out on one side of it and in on the other, all along, and it closes.
            var ends = new Dictionary<Vector2, int>();
            foreach (var (from, to, outward) in Road.Outline(perSide))
            {
                foreach (var end in new[] { from, to }) ends[end] = ends.GetValueOrDefault(end) + 1;
                float length = Vector2.Distance(from, to);
                for (float on = 0.25f; on < length; on += 1)
                {
                    var at = Vector2.Lerp(from, to, on / length);
                    var (inside, outside) = (at - outward * 0.05f, at + outward * 0.05f);
                    Assert.That((Road.IsInside(inside.X, inside.Y, perSide), Road.IsInside(outside.X, outside.Y, perSide)), Is.EqualTo((true, false)), $"{at}");
                }
            }
            Assert.That(ends.Values, Is.All.EqualTo(2), "it goes all the way around");
        }
    }

    /// <summary>The server doesn't believe anybody who says they're further from a road than this.</summary>
    [Test]
    public void EverywhereIsNearEnoughToARoad()
    {
        foreach (var (x0, z0, x1, z1) in Road.Areas(Two))
            for (float x = x0; x <= x1; x += 2.5f)
                for (float z = z0; z <= z1; z += 2.5f)
                {
                    var (along, left) = Road.From(x, z);
                    Assert.That(Math.Abs(left), Is.LessThan(97), $"{x}, {z}");
                    Assert.That(Vector2.Distance(Road.At(along, left), new Vector2(x, z)), Is.LessThan(0.02f), $"{x}, {z} isn't where it says");
                }
    }

    [Test]
    public void TheLotsAreClearOfEveryRoad()
    {
        foreach (var (x0, z0, x1, z1) in new[] { Road.CityHall, Road.Jail })
            for (float x = x0; x <= x1; x += 2)
                for (float z = z0; z <= z1; z += 2)
                {
                    var (along, left) = Road.From(x, z);
                    Assert.That(Math.Abs(left), Is.GreaterThan(Road.EdgeAt(along) + 2), $"{x}, {z}");
                }
    }

    /// <summary>Shut any one road, and there's still a way from town to both of them.</summary>
    [Test]
    public void ThereAreFourWaysWest()
    {
        var ways = new[] { "Perp Walk", "Filibuster Way", "Slush Fund Street" };
        foreach (var name in ways)
        {
            var side = Road.SideRoads.First(s => s.Name == name);
            Assert.That(Road.IsMain(Road.Junctions.First(j => j.B == side.Starts && j.Across == 0).A));
            Assert.That(Road.IsMain(Road.Junctions.First(j => j.B == side.Ends && j.Across == 0).A));
            float[] ends = [Road.At(side.Starts, 0).X, Road.At(side.Ends, 0).X];
            Assert.That((ends.Max() > Road.TownWest, ends.Min() < Road.TownWest), Is.EqualTo((true, true)), $"{name} goes from town to out there");
        }
        // And the main road's the fourth: one line, so it needs none of them.
        Assert.That(Road.WestEnd, Is.LessThan(-1500));
        Assert.That(ShortWay.Between(0, CityHall).All(w => Road.IsMain(w.from)));
    }

    [Test]
    public void TheJailIsAFairDrive()
    {
        float new_ = ShortWay.Far(Road.CrossingIn(1), Jail), town = ShortWay.Far(Road.CrossingIn(0), Jail);
        TestContext.Out.WriteLine($"{new_:0} m from the new square, {town:0} m from the old one, and City Hall's {ShortWay.Far(Road.CrossingIn(0), CityHall):0} m");
        Assert.That(new_, Is.InRange(200, 380));
        Assert.That(town, Is.LessThan(500));
    }

    /// <summary>A mile of road out there mustn't mean fewer of them in town.</summary>
    [Test]
    public void AsManyComePastAsBefore()
    {
        var from = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc);
        var (patrols, kids, cars) = (new Patrols(Two), new Kids(Two), new Motorists(Two));
        var spots = Enumerable.Range(0, 10).Select(i => Road.PlotStart(i * 3) + 11).ToArray();
        var been = new HashSet<(string, int, int)>();
        for (int s = 0; s < 24 * 3600; s += 4)
        {
            var at = from.AddSeconds(s);
            foreach (var (kind, id, along) in patrols.At(at).Select(o => (o.Kind == PatrolKind.OnFoot ? "foot" : "patrol", o.Id, o.Along))
                         .Concat(kids.At(at).Select(k => ("kid", k.Id, Road.From(k.X, k.Z).along))).Concat(cars.At(at).Select(c => ("car", c.Id, c.Along))))
                for (int i = 0; i < spots.Length; i++)
                    if (Math.Abs(along - spots[i]) < 25) been.Add((kind, id, i));
        }
        foreach (var (kind, before) in Before)
        {
            int now = been.Count(b => b.Item1 == kind);
            TestContext.Out.WriteLine($"(\"{kind}\", {now}),");
            Assert.That(now, Is.EqualTo(before).Within(5).Percent, kind);
        }
    }

    // Counted the same way with the road as it was in 0.9.4, and two squares.
    static readonly (string, int)[] Before = [("foot", 798), ("patrol", 888), ("kid", 1658), ("car", 27014)];
}
