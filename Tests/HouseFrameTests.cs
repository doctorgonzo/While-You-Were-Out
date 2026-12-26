using System.Text.RegularExpressions;
using System.Globalization;
using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The street stays still, and a house is worked out from wherever it stands. (docs/plan-seamless.md, step 3a)</summary>
public sealed class HouseFrameTests
{
    const int Count = Road.PerSquare * 2 * 8; // a town with eight squares, which is a lot of people

    static HouseFrame Of(int lot)
    {
        var (at, yaw) = Road.Lot(lot);
        return new HouseFrame(new Vector3(at.X, 0, at.Y), yaw);
    }

    static float Apart(float a, float b) => MathF.Abs(MathF.IEEERemainder(a - b, 360));

    static IEnumerable<Vector3> Spots()
    {
        for (float x = -HouseLayout.Yard; x <= HouseLayout.LotSize + HouseLayout.Yard; x += 1.37f)
            for (float z = -HouseLayout.Yard; z <= HouseLayout.LotSize + HouseLayout.Yard; z += 1.73f)
                foreach (float y in new[] { -2f, 0, 4.61f }) yield return new Vector3(x, y, z);
    }

    [Test]
    public void ASpotComesBackTheSame()
    {
        for (int lot = 0; lot < Count; lot++)
        {
            var frame = Of(lot);
            foreach (var spot in Spots()) Assert.That(Vector3.Distance(frame.House(frame.World(spot)), spot), Is.LessThan(0.001f), $"lot {lot}, {spot}");
            for (float yaw = 0; yaw < 360; yaw += 7) Assert.That(Apart(frame.HouseYaw(frame.WorldYaw(yaw)), yaw), Is.LessThan(0.001f), $"lot {lot}, {yaw}");
        }
    }

    /// <summary>However big the town gets, though spots a long way out aren't as exact.</summary>
    [Test]
    public void ItHoldsAtTheVeryEnd()
    {
        int last = Road.PerSquare * 2 * Road.MostSquares - 1;
        float worst = 0;
        foreach (var spot in Spots()) worst = MathF.Max(worst, Vector3.Distance(Of(last).House(Of(last).World(spot)), spot));
        TestContext.Out.WriteLine($"{Road.Lot(last).at.Length():0} m out, {worst * 1000:0.00} mm off");
        Assert.That(worst, Is.LessThan(0.005f));
    }

    /// <summary>The server has its own way of putting a spot in a lot on the map, and they'd better agree.</summary>
    [Test]
    public void ItsWhereTheMapSaysItIs()
    {
        for (int lot = 0; lot < Count; lot++)
            foreach (var spot in Spots())
            {
                var map = Road.OutOfLot(lot, spot.X, spot.Z);
                Assert.That(Vector3.Distance(Of(lot).World(spot), new Vector3(map.X, spot.Y, map.Y)), Is.LessThan(0.002f), $"lot {lot}, {spot}");
            }
    }

    [Test]
    public void AheadIsStillAhead()
    {
        static Vector3 Ahead(float yaw) => new(MathF.Sin(yaw * MathF.PI / 180), 0, MathF.Cos(yaw * MathF.PI / 180));
        for (int lot = 0; lot < Count; lot++)
            for (float yaw = 0; yaw < 360; yaw += 11)
            {
                Assert.That(Vector3.Distance(Of(lot).WorldWay(Ahead(yaw)), Ahead(Of(lot).WorldYaw(yaw))), Is.LessThan(0.0001f));
                Assert.That(Vector3.Distance(Of(lot).HouseWay(Ahead(yaw)), Ahead(Of(lot).HouseYaw(yaw))), Is.LessThan(0.0001f));
            }
    }

    [Test]
    public void OneNobodysSetChangesNothing()
    {
        foreach (var spot in Spots()) Assert.That((default(HouseFrame).World(spot), default(HouseFrame).House(spot)), Is.EqualTo((spot, spot)));
        Assert.That((default(HouseFrame).WorldYaw(37), default(HouseFrame).HouseYaw(37)), Is.EqualTo((37f, 37f)));
        Assert.That(default(HouseFrame).HouseBox(Vector3.One), Is.EqualTo(Vector3.One));
    }

    /// <summary>What's worked out to be out of sight had better not be sticking out of the box it was worked out from.</summary>
    [Test]
    public void ATurnedBoxHoldsAllOfIt()
    {
        var half = new Vector3(3, 1, 0.5f);
        for (int lot = 0; lot < Count; lot++)
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 })
                {
                    var (corner, box) = (Of(lot).HouseWay(half * new Vector3(x, 1, z)), Of(lot).HouseBox(half));
                    Assert.That(MathF.Abs(corner.X) <= box.X + 0.001f && MathF.Abs(corner.Z) <= box.Z + 0.001f, $"lot {lot}");
                }
    }

    /// <summary>The same steps, taken out in the world at one lot, and told to the server the way the game tells it.</summary>
    static (List<(Vector3 at, float yaw)> told, string ended) Rob(HouseFrame frame)
    {
        var house = StandIns.For(Enumerable.Range(0, 60).First(l => Business.On(l) == null && StandIns.For(l).TryGetFrontDoor(out _, out _)));
        var job = new BreakIn(house) { StartHour = 2 };
        Assert.That(house.TryGetFrontDoor(out var door, out var outward));
        var told = new List<(Vector3, float)>();
        var here = frame.World(house.Start);
        void Walk(Vector3 to)
        {
            var goal = frame.World(to);
            for (int i = 0; i < 400 && Vector3.Distance(here, goal) > 0.01f && !job.Over; i++)
            {
                var way = goal - here;
                here += way * MathF.Min(1, 0.15f / way.Length());
                float yaw = frame.HouseYaw(MathF.Atan2(way.X, way.Z) * 180 / MathF.PI);
                job.MoveRobber(frame.House(here), yaw, 0, 0, 0.05f);
                told.Add((job.States[job.Me.Id].Position, yaw));
            }
        }
        Walk(door.Center + outward * 1.2f);
        int front = Enumerable.Range(0, job.Doors.Count).First(i => job.Doors[i].Kind == EdgeKind.FrontDoor);
        for (int i = 0; i < 20 && !job.IsOpen(front) && !job.TryUseDoor(front); i++) job.TrySmash(front);
        Walk(door.Center - outward * 1.2f);
        for (int i = 0; i < house.Loot.Count; i++)
        {
            Walk(house.Loot[i].Position with { Y = HouseLayout.StoryOf(house.Loot[i].Position.Y) * HouseLayout.StoryHeight } + new Vector3(0.6f, 0, 0));
            job.TryTake(i);
        }
        Walk(door.Center + outward * 1.2f);
        Walk(house.Start);
        return (told, FormattableString.Invariant($"{job.Over} {job.Outcome} {job.CauseOfDeath} {string.Join(",", job.Stolen.Select(l => l.Name))} {string.Join(",", job.States.Select(s => s.State))}"));
    }

    /// <summary>Every house there is faces one of four ways, since none are on a bend. One that's crooked had better work too, in case.</summary>
    [Test]
    public void TheServerHearsTheSameRobbery()
    {
        var plain = Rob(default);
        TestContext.Out.WriteLine($"{plain.told.Count} steps, {plain.ended}");
        Assert.That(plain.told.Count, Is.GreaterThan(100));
        var places = Enumerable.Range(0, Count).GroupBy(l => MathF.Round(Road.Lot(l).yaw)).Select(g => (name: $"lot {g.Last()} at {g.Key}", at: Of(g.Last()))).ToList();
        Assert.That(places, Has.Count.EqualTo(4));
        int farthest = Enumerable.Range(0, Count).MaxBy(l => Road.Lot(l).at.Length());
        places.Add(($"lot {farthest}, the farthest", Of(farthest)));
        places.Add(("a crooked one", new HouseFrame(new Vector3(812, 0, -455), 37.3f)));
        foreach (var (name, at) in places)
        {
            var there = Rob(at);
            Assert.That(there.ended, Is.EqualTo(plain.ended), name);
            Assert.That(there.told.Count, Is.EqualTo(plain.told.Count), name);
            for (int i = 0; i < plain.told.Count; i++)
            {
                Assert.That(Vector3.Distance(there.told[i].at, plain.told[i].at), Is.LessThan(0.005f), $"{name}, step {i}");
                Assert.That(Apart(there.told[i].yaw, plain.told[i].yaw), Is.LessThan(0.5f), $"{name}, step {i}");
            }
        }
    }

    /// <summary>
    /// A rules spot is where something is in its house, and the compiler can't tell one from a spot on the street. Anything that puts a
    /// thing somewhere, casts a ray, or plays a sound has to go through the house's frame first. (docs/plan-one-body.md, step 3a)
    /// </summary>
    [Test]
    public void NobodySkipsTheFrame()
    {
        // The builder and the tapes have a house to themselves, in the middle of the world. The drone's spots are street ones already.
        string[] alone = ["Builder.cs", "BuilderMoves.cs", "TapeScreen.cs", "Autopilot.cs"], fine = ["_homing.Step("];
        var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "Game", "Assets", "WhileYouWereOut", "Play"))) folder = folder.Parent;
        var found = new List<string>();
        int read = 0;
        foreach (string file in Directory.GetFiles(Path.Combine(folder!.FullName, "Game", "Assets", "WhileYouWereOut", "Play"), "*.cs"))
        {
            if (alone.Contains(Path.GetFileName(file))) continue;
            read++;
            foreach (string line in File.ReadLines(file))
                if (Regex.IsMatch(line, @"(\.position = |\.SetPositionAndRotation\(|Physics\.\w+\(|Sounds\.Play\w*\().*\.ToUnity\(\)")
                    && !Regex.IsMatch(line, @"InWorld|OutWorld|ToStreet|TransformPoint|TransformDirection") && !fine.Any(line.Contains)) found.Add($"{Path.GetFileName(file)}: {line.Trim()}");
        }
        Assert.That(read, Is.GreaterThan(50));
        Assert.That(found, Is.Empty);
    }
}
