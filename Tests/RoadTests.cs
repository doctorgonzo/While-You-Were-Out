using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

/// <summary>The street bends and crosses itself, and everybody has to agree about where that puts things.</summary>
public class RoadTests
{
    const int Full = 16, Two = 32; // houses on each side of one square, and of two

    static Vector2 Center(int lot) => Road.At(Road.PlotStart(lot / 2) + Road.Plot / 2, lot % 2 == 0 ? Road.Edge + Road.Plot / 2 : -Road.Edge - Road.Plot / 2);

    [Test]
    public void EveryStorageDoorIsAtTheStorageLot()
    {
        // As the game builds it: the yard's middle is half the lot west of where the houses start, eight doors in two rows of four.
        const float front = Road.Half + 1.5f + 11, rowWidth = 12, apart = 3;
        for (int door = 0; door < StorageLot.Doors; door++)
        {
            float x = -StorageLot.Length / 2 + (door < 4 ? -1 : 1) * rowWidth / 2 + (door % 4 - 1.5f) * apart;
            foreach (float z in new[] { front - 1.2f, front + 1.6f, 8f })
            {
                // What the game sends, and where the server puts it back.
                var (along, left) = Road.From(x, z);
                var back = Road.At(along, left);
                Assert.That(StorageLot.Contains(back.X, back.Y), $"door {door + 1}, {z:0.0} in from the road");
            }
        }
        Assert.That(StorageLot.Contains(-StorageLot.Length - 5, 10), Is.False, "past the west end");
        Assert.That(StorageLot.Contains(5, 10), Is.False, "the first house's yard");
    }

    [Test]
    public void NoTwoPlotsAreInTheSamePlace([Values(Full, Two, 3 * Full)] int perSide)
    {
        for (int a = 0; a < perSide * 2; a++)
            for (int b = 0; b < a; b++)
            {
                var apart = Vector2.Abs(Center(a) - Center(b));
                Assert.That(MathF.Max(apart.X, apart.Y), Is.GreaterThanOrEqualTo(Road.Plot - 0.01f), $"lots {a} and {b}");
            }
    }

    [Test]
    public void NoPlotIsOnTheRoad([Values(Full, Two)] int perSide)
    {
        for (float along = Road.WestEnd - 30; along < Road.NorthEnd(perSide) + 30; along += 0.5f)
            for (int lot = 0; lot < perSide * 2; lot++)
            {
                var apart = Vector2.Abs(Road.At(along, 0) - Center(lot));
                // Where the road bends past the inside corner of a square it comes within a centimeter of the last plot, by this measure.
                Assert.That(MathF.Max(apart.X, apart.Y), Is.GreaterThan(Road.Plot / 2 + Road.Half - 0.02f), $"{along} and lot {lot}");
            }
    }

    [Test]
    public void ItHasNoGaps([Values(Full, Two)] int perSide)
    {
        foreach (float left in new[] { -4.75f, 0, 4.75f })
            for (float along = Road.WestEnd; along < Road.NorthEnd(perSide); along += 0.25f)
                Assert.That(Vector2.Distance(Road.At(along, left), Road.At(along + 0.25f, left)), Is.LessThan(0.5f), $"{along}");
    }

    [Test]
    public void AnywhereOnTheMapGoesThereAndBack([Values(Full, Two, 3 * Full)] int perSide)
    {
        foreach (var (x0, z0, x1, z1) in Road.Areas(perSide))
        for (float x = x0; x < x1; x += 1.3f)
            for (float z = z0; z < z1; z += 1.3f)
            {
                var (along, left) = Road.From(x, z);
                Assert.That(Vector2.Distance(Road.At(along, left), new Vector2(x, z)), Is.LessThan(0.01f), $"{x}, {z}");
                Assert.That(MathF.Abs(left), Is.LessThan(100)); // or the server wouldn't believe it
            }
    }

    [Test]
    public void EverySpotInAPlotIsInThatPlot()
    {
        for (int lot = 0; lot < Two * 2; lot++)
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
    public void EverybodyStaysOnTheStreet([Values(Full, Two)] int perSide)
    {
        var patrols = new Patrols(perSide);
        var kids = new Kids(perSide);
        int seen = 0;
        for (int i = 0; i < 4000; i++)
        {
            var at = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc).AddSeconds(i * 11);
            foreach (var (x, z) in patrols.At(at).Select(o => (o.X, o.Z)).Concat(kids.At(at).Select(k => (k.X, k.Z))))
            {
                seen++;
                // City Hall is where they come from, and it has a path up to it.
                var hall = CityHall.Building;
                if (hall.IsInside(new Vector2(x, z)) || MathF.Abs(x - hall.Middle.X) < 2 && z < hall.Middle.Y && z > Road.At(Road.FootWest, Road.Edge).Y) continue;
                Assert.That(MathF.Abs(Road.From(x, z).left), Is.LessThan(Road.Edge), $"{x}, {z}");
                Assert.That(Road.IsInside(x, z, perSide) || Road.From(x, z).along < Road.WestEnd || Road.From(x, z).along > Road.NorthEnd(perSide), $"{x}, {z}");
            }
        }
        Assert.That(seen, Is.GreaterThan(1000));
    }

    /// <summary>A cop who's right outside sees a burglar on the lawn, whichever side of the square it is.</summary>
    [Test]
    public void APatrolPassesEveryHouse([Range(0, 63)] int lot)
    {
        var (corner, _) = Road.Lot(lot);
        var from = new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);
        var patrols = new Patrols(Two) { Fixed = (PatrolKind.Car, from) };
        float nearest = Enumerable.Range(0, 900).SelectMany(s => patrols.At(from.AddSeconds(s))).Select(o => Road.InLot(lot, o.X, o.Z)).Where(p => p.X is > 0 and < 16).Min(p => MathF.Abs(p.Y));
        Assert.That(nearest, Is.EqualTo(Road.ToLot).Within(1.01f));
    }

    /// <summary>Every side of every square is its own street, so wherever two meet, the signs say two different names.</summary>
    [Test]
    public void NoTwoStreetsHaveTheSameName()
    {
        var names = Enumerable.Range(0, 64 * Road.Sides).Select(Road.NameOf).ToList();
        Assert.That(names, Is.Unique);
        Assert.That(Road.NameOf(0), Is.EqualTo("Larceny Lane"));
    }

    /// <summary>Every house and every bit of road is somewhere you can go, and the squares don't run into each other.</summary>
    [Test]
    public void EveryHouseAndAllTheRoadAreInside([Values(Full, Two, 3 * Full)] int perSide)
    {
        for (int lot = 0; lot < perSide * 2; lot++)
            Assert.That(Road.IsInside(Center(lot).X, Center(lot).Y, perSide), $"lot {lot}");
        for (float along = Road.WestEnd + 1; along < Road.NorthEnd(perSide) - 1; along += 2)
            foreach (float left in new[] { -Road.Back, 0, Road.Back })
            {
                var at = Road.At(along, left);
                if (Road.HouseAt(along) >= 0 || left == 0) Assert.That(Road.IsInside(at.X, at.Y, perSide), $"{along}, {left}");
            }
    }

    [Test]
    public void ThereAreAlwaysTwoSquares()
    {
        foreach (int last in new[] { 0, 1, 31, 32, 63 }) Assert.That(Patrols.SideOf(last), Is.EqualTo(Two), $"lot {last}");
        Assert.That(Patrols.SideOf(64), Is.EqualTo(Two + Full));
    }

    /// <summary>A house in the second square is on its own street, which isn't any of the first square's.</summary>
    [Test]
    public void TheSecondSquareHasStreetsOfItsOwn()
    {
        var first = Enumerable.Range(0, Full).Select(Road.StreetOfHouse).Distinct().ToList();
        var second = Enumerable.Range(Full, Full).Select(Road.StreetOfHouse).Distinct().ToList();
        Assert.That(first, Is.EquivalentTo(new[] { 0, 1, 2, 3 }));
        Assert.That(second, Is.EquivalentTo(new[] { 4, 5, 6, 7 }));
        for (int house = 0; house < Two; house++)
            Assert.That(Road.StreetAt(Road.PlotStart(house) + Road.Plot / 2), Is.EqualTo(Road.StreetOfHouse(house)), $"house {house}");
    }
}
