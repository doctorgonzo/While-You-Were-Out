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
    public void AShopWithItsRegisterLeftOpenCanBeWalkedInto()
    {
        using var server = new TestServer(null, "--testHour", "23");
        var shopper = server.Join("Shopper");
        shopper.Need("GET", "/street");
        var open = new Dictionary<int, string>();
        foreach (var kind in Business.TheBanks.Select(b => b.Id))
        {
            int lot = Enumerable.Range(0, 200).FirstOrDefault(i => Business.On(i)?.Id == kind, -1);
            if (lot < 0) continue;
            var plan = new BreakIn(StandIns.For(lot));
            var start = (EntityState[])plan.States.Clone();
            foreach (var box in plan.House.Loot.Where(l => l.Id == "cash_register")) plan.States[plan.Id(EntityKind.Appliance, plan.ApplianceOf(box))].State |= Appliance.Open;
            for (int i = 0; i < plan.States.Length; i++) if (plan.Entities[i].Kind == EntityKind.SafeDoor) plan.States[i].State = 1;
            open[lot] = Leftovers.Write(Leftovers.Take(plan, start));
        }
        server.Stop();
        foreach (var (lot, left) in open)
            server.Sql("INSERT OR REPLACE INTO lot_scenes (lot, gone, alarm, police, taped, left, left_at) VALUES ($0, '', 0, 0, 0, $1, $2)", lot, left, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        server.Start();
        int emptied = 0, looked = 0;
        foreach (int lot in open.Keys)
        {
            if (shopper.Ask("GET", $"/shops/{lot}/look") is (400, var why) && why.Contains("nothing there")) continue; // the town isn't that long yet
            looked++;
            string file = shopper.Need("GET", $"/shops/{lot}/look").GetProperty("house").GetString()!;
            HouseLayout? house = null;
            Assert.That(() => house = HouseFile.Read(file), Throws.Nothing, Business.On(lot).Id);
            int cash(HouseLayout h) => h.Loot.Count(l => Catalog.IsCash(l.Id) && l.Inside != null);
            if (cash(house!) < cash(StandIns.For(lot))) emptied++;
        }
        TestContext.Out.WriteLine($"{looked} shops, and {emptied} of them emptied");
        Assert.That(emptied, Is.GreaterThan(5), "and there's nothing left in the ones that are open");
    }

    [Test]
    public void TheJailsLibraryHasBooks()
    {
        var library = Jail.Building.Rooms.Single(r => r.Name == "LIBRARY");
        var shelves = JailPlan.Furniture.Where(f => f.model is "bookshelf" or "library_shelf" && f.x > library.X0 && f.x < library.X1 && f.z > library.Z0 && f.z < library.Z1).ToList();
        Assert.That(shelves.Count(s => s.model == "bookshelf"), Is.GreaterThanOrEqualTo(10));
        Assert.That(shelves.Count(s => s.model == "library_shelf"), Is.EqualTo(1), "the joke only works once");
        foreach (var s in shelves) Assert.That(Jail.Building.IsSolid(Jail.Building.Middle + new Vector2(s.x, s.z - (s.model == "library_shelf" ? 0.15f : 0))), $"{s}: nobody walks through it");
        Assert.That(Jail.Building.IsSolid(Jail.Building.Middle + new Vector2(-12.5f, -12)), Is.False, "and there's room to walk in");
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
