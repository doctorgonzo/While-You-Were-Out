using System;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Traps that come wired already, and the warning about ones that aren't. (0.9)</summary>
public class TrapKitTests
{
    /// <summary>One room, 8 by 8, with the front door in the middle of the south wall and a watch at the far end.</summary>
    static HouseLayout OneRoom()
    {
        var house = new HouseLayout();
        for (int x = 3; x < 11; x++)
            for (int z = 3; z < 11; z++) house.Floors.Add(new Tile(x, z));
        for (int i = 3; i < 11; i++)
        {
            house.Edges.Add(new Edge(i, 3, true, i == 7 ? EdgeKind.FrontDoor : EdgeKind.Wall));
            house.Edges.Add(new Edge(i, 11, true, EdgeKind.Wall));
            house.Edges.Add(new Edge(3, i, false, EdgeKind.Wall));
            house.Edges.Add(new Edge(11, i, false, EdgeKind.Wall));
        }
        Catalog.Find("coffee_table").Place(house, new Vector3(7.5f, 0, 9.5f), 0);
        Catalog.Find("watch").Place(house, new Vector3(7.5f, 0.45f, 9.5f), 0);
        house.Settle();
        return house;
    }

    [Test]
    public void SomebodyStillComesByWhenTheresNothingToTakeAndNoWayUpToTheDoor()
    {
        var house = OneRoom();
        house.Loot.Clear();
        house.Start = new Vector3(500, 0, 500);
        Assert.That(Amateur.Rob(house, 23).Job, Is.Not.Null);
    }

    static readonly Tile JustInside = new(7, 5);

    static HouseLayout With(TrapKit kit, Tile at, int turn)
    {
        var house = OneRoom();
        Assert.That(kit.Find(house, at, turn).Why, Is.Null);
        Assert.That(kit.Place(house, at, turn));
        string before = HouseFile.Write(house);
        HouseRules.Tidy(house);
        Assert.That(HouseFile.Write(house), Is.EqualTo(before), "tidying up takes nothing out");
        Assert.That(HouseRules.Problems(house).Where(p => !p.StartsWith("There's no vault")), Is.Empty);
        Assert.That(HouseRules.Refusal(house), Is.Null);
        Assert.That(LooseWires.Find(house), Is.Empty);
        Assert.That(LooseWires.HasHiddenTrap(house));
        return house;
    }

    [Test]
    public void TheTrapdoorGetsWhoeverWalksIn()
    {
        var came = Amateur.Rob(With(TrapKit.Trapdoor, JustInside, 0), 23);
        Assert.That(came.Caught);
        Assert.That(came.Job.CauseOfDeath, Is.EqualTo("Fell in the pit"));
    }

    [Test]
    public void ThePaintCansHitWhoeverWalksIn()
    {
        var came = Amateur.Rob(With(TrapKit.Cans, JustInside, 0), 23);
        Assert.That(came.Job.Log.Select(l => l.Text), Does.Contain("Somebody took a paint can to the head"));
    }

    [Test]
    public void TheGasGetsLetOut()
    {
        var house = With(TrapKit.GasRoom, new Tile(3, 6), 1);
        Assert.That(Amateur.Rob(house, 23).Job.Log.Select(l => l.Text), Does.Contain("Gas let loose"));
    }

    [Test]
    public void EveryWayItsTurnedWorks([Values(0, 1, 2, 3)] int turn, [Values(0, 1)] int which)
    {
        var house = With(TrapKit.All[which], new Tile(6, 6), turn);
        Assert.That(house.Wires, Has.Count.EqualTo(1));
    }

    [Test]
    public void CostsWhatThePiecesDo()
    {
        var before = Shop.Count(OneRoom());
        foreach (var (kit, at, turn) in new[] { (TrapKit.Trapdoor, JustInside, 0), (TrapKit.Cans, JustInside, 0), (TrapKit.GasRoom, new Tile(3, 6), 1) })
        {
            int more = Shop.Count(With(kit, at, turn)).Sum(p => Shop.PriceOf(p.Key) * (p.Value - before.GetValueOrDefault(p.Key)));
            Assert.That(more, Is.EqualTo(kit.Pieces.Append("gear_breaker").Sum(Shop.PriceOf)), kit.Name);
        }
    }

    [Test]
    public void OneBreakerBoxIsEnough()
    {
        var house = With(TrapKit.Trapdoor, JustInside, 0);
        Assert.That(TrapKit.Cans.Place(house, new Tile(5, 5), 0));
        Assert.That(house.Gears.Count(g => g.Kind == GearKind.Breaker), Is.EqualTo(1));
    }

    [Test]
    public void SaysWhyItWontFit()
    {
        var house = OneRoom();
        Assert.That(TrapKit.Trapdoor.Find(house, new Tile(7, 10), 0).Why, Does.Contain("two floor tiles"));
        Assert.That(TrapKit.Trapdoor.Find(house, new Tile(7, 8), 0).Why, Does.Contain("standing there"), "the table");
        house.Edges.Add(new Edge(7, 6, true, EdgeKind.Wall));
        Assert.That(TrapKit.Trapdoor.Find(house, JustInside, 0).Why, Does.Contain("wall"));
        house.Plates.Add(new Tile(4, 4));
        Assert.That(TrapKit.Trapdoor.Find(house, new Tile(4, 4), 0).Why, Does.Contain("already a trap"));
        string before = HouseFile.Write(house);
        Assert.That(TrapKit.Trapdoor.Place(house, JustInside, 0), Is.False);
        Assert.That(HouseFile.Write(house), Is.EqualTo(before));
    }

    [Test]
    public void SaysWhichTrapsWouldNeverGoOff()
    {
        var house = OneRoom();
        house.Trapdoors.AddRange(new[] { new Tile(5, 5), new Tile(6, 5) });
        house.Tripwires.Add(new Tripwire(new Tile(5, 7), true));
        house.Plates.Add(new Tile(4, 4)); // a bluff
        var loose = LooseWires.Find(house);
        Assert.That(loose.Select(l => l.text.Split(". ")[0]), Is.EqualTo(new[] { "Nothing sets off 2 trapdoors", "A tripwire doesn't set anything off" }));
        Assert.That(LooseWires.HasHiddenTrap(house), Is.False);

        // Through a timer that nothing starts is as good as nothing.
        var timer = new Gear(GearKind.Timer, new Tile(3, 6), 1, 3);
        house.Gears.Add(timer);
        house.Wires.Add(new Wire(timer.Node, new Tile(5, 5)));
        Assert.That(LooseWires.Find(house)[0].nodes, Has.Count.EqualTo(2));
        house.Wires.Add(new Wire(new Tile(5, 7), timer.Node));
        Assert.That(LooseWires.Find(house).Single().text, Does.StartWith("Nothing sets off a trapdoor."));
        Assert.That(LooseWires.HasHiddenTrap(house));
    }

    /// <summary>The house a new player gets has somewhere to put each of them that gets the man who comes that night.</summary>
    [Test]
    public void AKitCanCatchSomebodyInTheFirstHouse()
    {
        HouseLayout First()
        {
            var house = HouseFile.Read(HouseFile.Write(StandIns.Starters[0].house));
            house.Gears.Add(new Gear(GearKind.Breaker, new Tile(8, 9), 3));
            Catalog.Find("tv_crt").Place(house, new Vector3(6, 0, 10), 0);
            house.Settle();
            return house;
        }
        foreach (var kit in new[] { TrapKit.Trapdoor, TrapKit.Cans })
            Assert.That(Enumerable.Range(4, 8).SelectMany(x => Enumerable.Range(4, 7).Select(z => new Tile(x, z))).Any(at =>
            {
                var house = First();
                return kit.Place(house, at, 0) && TrapLog.Read(Amateur.Rob(house, 23).Job.Log).Any(t => t.Hit);
            }), kit.Name);
    }

    /// <summary>Burglars get the last house that was proved, and the game has to be told there is one to be able to say so.</summary>
    [Test]
    public void SaysWhetherTheresAHouseThatsLive()
    {
        using var server = new TestServer();
        var player = server.Join("Builder");
        bool Live(System.Text.Json.JsonElement said) => said.GetProperty("live").GetBoolean();
        Assert.That(Live(player.Need("GET", "/house")), Is.False);
        string plan = HouseFile.Write(OneRoom()), more = HouseFile.Write(With(TrapKit.Trapdoor, JustInside, 0));
        Assert.That(Live(player.Need("PUT", "/house", new { house = plan, robbed = 0 })), Is.False);
        player.MoveIn(plan);
        Assert.That(Live(player.Need("GET", "/house")));
        var saved = player.Need("PUT", "/house", new { house = more, robbed = 0 });
        Assert.That(Live(saved));
        Assert.That(saved.GetProperty("proved").GetBoolean(), Is.False, "the traps aren't in the one they'll rob");
    }

    /// <summary>Nobody's own work of ours should be nagged about.</summary>
    [Test]
    public void OurOwnHousesHaveNoLooseWires()
    {
        foreach (var make in StandIns.All) Assert.That(LooseWires.Find(make()).Select(l => l.text), Is.Empty);
        Assert.That(LooseWires.Find(DemoHouse.Create()).Select(l => l.text), Is.Empty);
        Assert.That(LooseWires.Find(StandIns.FirstJob()).Select(l => l.text), Is.Empty);
    }
}
