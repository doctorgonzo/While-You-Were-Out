using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

/// <summary>The street bends and crosses itself, and everybody has to agree about where that puts things.</summary>
public class RoadTests
{
    const int Full = 16; // houses on each side, with nobody past the fourth block

    static Vector2 Center(int lot) => Road.At(Road.PlotStart(lot / 2) + Road.Plot / 2, lot % 2 == 0 ? Road.Edge + Road.Plot / 2 : -Road.Edge - Road.Plot / 2);

    [Test]
    public void NoTwoPlotsAreInTheSamePlace([Values(Full, Full + 4)] int perSide)
    {
        for (int a = 0; a < perSide * 2; a++)
            for (int b = 0; b < a; b++)
            {
                var apart = Vector2.Abs(Center(a) - Center(b));
                Assert.That(MathF.Max(apart.X, apart.Y), Is.GreaterThanOrEqualTo(Road.Plot - 0.01f), $"lots {a} and {b}");
            }
    }

    [Test]
    public void NoPlotIsOnTheRoad([Values(Full, Full + 4)] int perSide)
    {
        for (float along = Road.WestEnd - 30; along < Road.NorthEnd(perSide) + 30; along += 0.5f)
            for (int lot = 0; lot < perSide * 2; lot++)
            {
                var apart = Vector2.Abs(Road.At(along, 0) - Center(lot));
                Assert.That(MathF.Max(apart.X, apart.Y), Is.GreaterThan(Road.Plot / 2 + Road.Half), $"{along} and lot {lot}");
            }
    }

    [Test]
    public void ItHasNoGaps()
    {
        foreach (float left in new[] { -4.75f, 0, 4.75f })
            for (float along = Road.WestEnd; along < Road.NorthEnd(Full); along += 0.25f)
                Assert.That(Vector2.Distance(Road.At(along, left), Road.At(along + 0.25f, left)), Is.LessThan(0.5f), $"{along}");
    }

    [Test]
    public void AnywhereOnTheMapGoesThereAndBack()
    {
        for (float x = Road.WestEnd; x < Road.EastEnd; x += 1.3f)
            for (float z = Road.SouthEnd; z < 29; z += 1.3f)
            {
                var (along, left) = Road.From(x, z);
                Assert.That(Vector2.Distance(Road.At(along, left), new Vector2(x, z)), Is.LessThan(0.01f), $"{x}, {z}");
                Assert.That(MathF.Abs(left), Is.LessThan(100)); // or the server wouldn't believe it
            }
    }

    [Test]
    public void EverySpotInAPlotIsInThatPlot()
    {
        for (int lot = 0; lot < Full * 2; lot++)
            foreach (float x in new[] { -2.5f, 8, 18.5f })
                foreach (float z in new[] { -2.5f, 8, 18.5f })
                {
                    var (corner, yaw) = Road.Lot(lot);
                    var way = HouseLayout.Facing(yaw);
                    var at = corner + new Vector2(way.Z, -way.X) * x + new Vector2(way.X, way.Z) * z;
                    Assert.That(Vector2.Distance(Road.InLot(lot, at.X, at.Y), new Vector2(x, z)), Is.LessThan(0.01f));
                    var (along, left) = Road.From(at.X, at.Y);
                    Assert.That((Road.HouseAt(along) * 2 + (left > 0 ? 0 : 1)), Is.EqualTo(lot));
                    Assert.That(Front.Sprays(lot, along, 1, left) && Front.IsOutside(lot, along, left));
                }
    }

    /// <summary>They all walk and drive it, all day.</summary>
    [Test]
    public void EverybodyStaysOnTheStreet()
    {
        var patrols = new Patrols(Full);
        var kids = new Kids(Full);
        int seen = 0;
        for (int i = 0; i < 4000; i++)
        {
            var at = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc).AddSeconds(i * 11);
            foreach (var (x, z) in patrols.At(at).Select(o => (o.X, o.Z)).Concat(kids.At(at).Select(k => (k.X, k.Z))))
            {
                seen++;
                Assert.That(MathF.Abs(Road.From(x, z).left), Is.LessThan(Road.Edge), $"{x}, {z}");
            }
        }
        Assert.That(seen, Is.GreaterThan(1000));
    }

    /// <summary>A cop who's right outside sees a burglar on the lawn, whichever side of the square it is.</summary>
    [Test]
    public void APatrolPassesEveryHouse([Values(0, 1, 9, 10, 17, 19, 24, 27, 31)] int lot)
    {
        var (corner, _) = Road.Lot(lot);
        var from = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        var patrols = new Patrols(Full) { Fixed = (PatrolKind.Car, from) };
        float nearest = Enumerable.Range(0, 400).SelectMany(s => patrols.At(from.AddSeconds(s))).Select(o => Road.InLot(lot, o.X, o.Z)).Where(p => p.X is > 0 and < 16).Min(p => MathF.Abs(p.Y));
        Assert.That(nearest, Is.EqualTo(Road.ToLot).Within(1.01f));
    }
}
