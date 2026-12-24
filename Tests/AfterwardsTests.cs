using System;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>What a job says about itself once it's over: what got them, what they missed, and whether there's anything to tell the owner. (0.9, step 4)</summary>
public class AfterwardsTests
{
    static readonly Tile Plate = new(5, 5), Live = new(8, 5);

    /// <summary>One room, 8 by 8, with a door in the south wall, a window in the east one, and a watch on a table.</summary>
    static HouseLayout OneRoom(Action<HouseLayout> furnish = null)
    {
        var house = new HouseLayout { Proved = true };
        for (int x = 3; x < 11; x++)
            for (int z = 3; z < 11; z++) house.Floors.Add(new Tile(x, z));
        for (int i = 3; i < 11; i++)
        {
            house.Edges.Add(new Edge(i, 3, true, i == 7 ? EdgeKind.Doorway : EdgeKind.Wall));
            house.Edges.Add(new Edge(i, 11, true, EdgeKind.Wall));
            house.Edges.Add(new Edge(3, i, false, EdgeKind.Wall));
            house.Edges.Add(new Edge(11, i, false, i == 5 ? EdgeKind.Window : EdgeKind.Wall));
        }
        Catalog.Find("coffee_table").Place(house, new Vector3(7, 0, 8), 0);
        Catalog.Find("watch").Place(house, new Vector3(7, 0.45f, 8), 0);
        furnish?.Invoke(house);
        house.Settle();
        return house;
    }

    static void Stand(BreakIn job, Vector3 at, float seconds)
    {
        for (float t = 0; t < seconds && !job.Over; t += 0.05f) job.MoveRobber(at, 0, 0, 0, 0.05f);
    }

    [Test]
    public void ItSaysAPlateDidIt()
    {
        var job = new BreakIn(OneRoom(h =>
        {
            h.Plates.Add(Plate);
            h.ElectricFloors.Add(Live);
            h.Wires.Add(new Wire(Plate, Live));
        })) { StartHour = 2 };
        Stand(job, Plate.Center, 0.5f);
        Assert.That(job.HowItHappened, Is.Null, "not till it gets them");
        Stand(job, Live.Center, 0.5f);
        Assert.That((job.CauseOfDeath, job.HowItHappened), Is.EqualTo(("Electrocuted", "You stepped on a plate.")));
    }

    [Test]
    public void ItRemembersThroughATimer()
    {
        // The plate's long since popped back up by the time the floor's live.
        var timer = new Gear(GearKind.Timer, new Tile(3, 6), 1, 20);
        var job = new BreakIn(OneRoom(h =>
        {
            h.Plates.Add(Plate);
            h.ElectricFloors.Add(Live);
            h.Gears.Add(timer);
            h.Wires.Add(new Wire(Plate, timer.Node));
            h.Wires.Add(new Wire(timer.Node, Live));
        })) { StartHour = 2 };
        Stand(job, Plate.Center, 0.5f);
        Stand(job, Live.Center, 30);
        Assert.That((job.CauseOfDeath, job.HowItHappened), Is.EqualTo(("Electrocuted", "You stepped on a plate.")));
    }

    [Test]
    public void ItDoesntBlameThemForSomebodyElse()
    {
        var job = new BreakIn(OneRoom(h =>
        {
            h.Plates.Add(Plate);
            h.ElectricFloors.Add(Live);
            h.Wires.Add(new Wire(Plate, Live));
        })) { StartHour = 2 };
        Stand(job, new Vector3(8.5f, 0, 9.5f), 0.1f);
        int other = job.Join(Plate.Center, 0);
        job.Acting = other;
        Stand(job, Plate.Center, 0.5f);
        job.Acting = 0;
        Stand(job, Live.Center, 0.5f);
        Assert.That((job.CauseOfDeath, job.HowItHappened), Is.EqualTo(("Electrocuted", "Somebody stepped on a plate.")));
    }

    [Test]
    public void WhatTheyMissedIsOnlyWhatTheySaw()
    {
        var job = new BreakIn(OneRoom(h => Catalog.Find("vault").Place(h, new Vector3(5, 0, 10.4f), 180))) { StartHour = 2 };
        int watch = job.House.Loot.FindIndex(l => l.Id == "watch"), vault = job.House.Loot.FindIndex(l => l.InVault);
        Assert.That(vault, Is.GreaterThanOrEqualTo(0));
        Assert.That(job.MissedValue([]), Is.Zero);
        Assert.That(job.MissedValue([watch]), Is.EqualTo(job.House.Loot[watch].Value).And.GreaterThan(0));
        Assert.That(job.MissedValue([vault]), Is.Zero, "how much is in a vault is a secret");
        Stand(job, new Vector3(7, 0, 6.6f), 0.2f);
        Assert.That(job.TryTake(watch));
        Assert.That(job.MissedValue([watch]), Is.Zero, "they've got that");
    }

    [Test]
    public void TheEdgeIsWhereWalkingOffCounts()
    {
        var job = new BreakIn(OneRoom()) { StartHour = 2 };
        foreach (var (at, off) in new[] { (new Vector3(7, 0, 5), false), (new Vector3(-2.9f, 0, 5), false), (new Vector3(-3.1f, 0, 5), true), (new Vector3(19.1f, 0, 5), true), (new Vector3(7, 0, 19.1f), true) })
        {
            Assert.That(job.OffTheLot(at), Is.EqualTo(off), $"{at}");
            Assert.That(job.ToTheEdge(at) < 0, Is.EqualTo(off), $"{at}");
        }
        Assert.That(job.ToTheEdge(new Vector3(-2, 0, 5)), Is.EqualTo(1).Within(0.001f));
    }

    static int Tapes(Player owner) => owner.Need("GET", "/tapes").GetProperty("tapes").GetArrayLength();

    static void WalkOff(Body burglar)
    {
        Assert.That(burglar.Walk(-2.8f, -4.5f));
        burglar.Walk(-3.6f, -4.5f);
        Assert.That(burglar.Send("walk"), Has.Some.StartsWith("over Escaped"));
    }

    [Test]
    public void SomebodyWhoLeftItAloneIsNotOnATape()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, robber) = (server.Join("Owner"), server.Join("Robber"));
        owner.MoveIn(HouseFile.Write(OneRoom()));
        WalkOff(robber.Rob(owner));
        Assert.That(Tapes(owner), Is.Zero, "nothing happened");

        var smashes = robber.Rob(owner);
        Assert.That(smashes.Walk(12.2f, -4.5f) && smashes.Walk(12.2f, 5.5f));
        smashes.Send($"window {new BreakIn(OneRoom()).Windows.FindIndex(w => w.X == 11)}");
        Assert.That(smashes.Walk(12.2f, -4.5f));
        WalkOff(smashes);
        Assert.That(Tapes(owner), Is.EqualTo(1), "a broken window's worth knowing about");

        var looks = robber.Rob(owner);
        Assert.That(looks.Walk(7.5f, -4.5f) && looks.Walk(7.5f, 5) && looks.Walk(7.5f, -4.5f));
        WalkOff(looks);
        Assert.That(Tapes(owner), Is.EqualTo(2), "so is somebody who came in, and took nothing");
    }

    [Test]
    public void ACameraStillCatchesThemLeavingItAlone()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, robber) = (server.Join("Owner"), server.Join("Robber"));
        owner.MoveIn(HouseFile.Write(OneRoom(h => h.Cameras.Add(CameraDef.Indoor("Yard", 75, new Vector3(9.5f, 2.45f, 2.9f), 180, new Vector3(7, 0.8f, -4.5f))))));
        WalkOff(robber.Rob(owner));
        Assert.That(Tapes(owner), Is.EqualTo(1));
    }
}
