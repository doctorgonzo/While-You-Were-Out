using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>What people sent in with "Report a bug" from 0.10.0.</summary>
public sealed class ReportedTests
{
    static bool IsOn((float x0, float z0, float x1, float z1) r, float x, float z) => x >= r.x0 && x <= r.x1 && z >= r.z0 && z <= r.z1;

    [Test]
    public void NothingGrowsOnAParksPaths()
    {
        const int perSide = Road.PerSquare * 4;
        int refused = 0;
        for (int square = 0; square < Road.SquaresFor(perSide); square++)
        {
            foreach (var (x0, z0, x1, z1, many) in Road.Stands(square))
            {
                var random = new Random(square);
                int grown = 0, tried = 2000;
                for (int i = 0; i < tried; i++)
                {
                    float x = x0 + (x1 - x0) * random.NextSingle(), z = z0 + (z1 - z0) * random.NextSingle();
                    if (Road.IsOnPath(new Vector2(x, z), 1.2f, perSide))
                    {
                        refused++;
                        continue;
                    }
                    grown++;
                    Assert.That(Road.Paths(square).Any(p => IsOn(p, x, z)), Is.False);
                }
                Assert.That(grown, Is.GreaterThan(tried / 3), $"square {square}: most of the {many} trees are still there");
            }
        }
        Assert.That(refused, Is.GreaterThan(0), "they really were planted across the paths");
    }

    [Test]
    public void EveryPartOfAPathIsKeptClear()
    {
        const int perSide = Road.PerSquare * 2;
        foreach (var (x0, z0, x1, z1) in Enumerable.Range(0, 2).SelectMany(Road.Paths))
        {
            Assert.That(x1 > x0 && z1 > z0);
            foreach (var at in new[] { new Vector2(x0, z0), new Vector2(x1, z1), new Vector2((x0 + x1) / 2, (z0 + z1) / 2), new Vector2(x0 - 1, z0 - 1) })
                Assert.That(Road.IsOnPath(at, 1.2f, perSide), $"{at}");
        }
    }

    [Test]
    public void AShutterIsDownUntilTheresAWayIn()
    {
        foreach (int shut in new[] { DoorState.Shut, DoorState.Locked }) Assert.That(Business.IsShutterUp(EntityKind.Door, shut), Is.False);
        foreach (int open in new[] { DoorState.Open, DoorState.Wedged, DoorState.Smashed }) Assert.That(Business.IsShutterUp(EntityKind.Door, open));
        Assert.That(Business.IsShutterUp(EntityKind.Window, 0), Is.False);
        Assert.That(Business.IsShutterUp(EntityKind.Window, 1), "and a broken window's somewhere to climb in");
    }

    [Test]
    public void EveryBunksLadderIsAtTheEndByTheBars()
    {
        var bunks = JailPlan.Furniture.Where(f => f.model == "cell_bunk").ToList();
        Assert.That(bunks, Has.Count.EqualTo(Jail.Cells));
        foreach (var bunk in bunks)
        {
            float bars = JailPlan.Furniture.Where(f => f.model == "jail_cell_front").OrderBy(f => Vector2.Distance(new(f.x, f.z), new(bunk.x, bunk.z))).First().x;
            float ladder = bunk.yaw == 0 ? -1 : 1; // it's on the west end as it's modeled
            Assert.That(ladder, Is.EqualTo(Math.Sign(bars - bunk.x)), $"{bunk}");
        }
    }
}
