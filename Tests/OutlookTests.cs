using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>What of the street has to be drawn from inside a house.</summary>
public sealed class OutlookTests
{
    /// <summary>One room, 4 by 4, with a window in its south wall and a front door in its west one.</summary>
    static HouseLayout Room(EdgeKind south = EdgeKind.Window)
    {
        var house = new HouseLayout();
        for (int x = 4; x < 8; x++)
        {
            for (int z = 4; z < 8; z++) house.Floors.Add(new Tile(x, z));
            house.Edges.Add(new Edge(x, 4, true, x == 5 ? south : EdgeKind.Wall));
            house.Edges.Add(new Edge(x, 8, true, EdgeKind.Wall));
            house.Edges.Add(new Edge(4, x, false, x == 6 ? EdgeKind.FrontDoor : EdgeKind.Wall));
            house.Edges.Add(new Edge(8, x, false, EdgeKind.Wall));
        }
        return house;
    }

    static readonly Vector3 Eye = new Vector3(5.5f, 1.6f, 6), Small = new Vector3(0.5f);

    static bool Sees(Outlook outlook, Vector3 eye, Vector3 thing)
    {
        var rooms = new HashSet<Tile>();
        outlook.AddRooms(eye, rooms);
        return outlook.Ways.Where(w => rooms.Contains(w.Inside) && outlook.IsClear(w)).Any(w => Outlook.Through(w, eye, out _) is { } view && view.Sees(thing, Small));
    }

    [Test]
    public void OnlyWhatsThroughTheWindowIsSeen()
    {
        var outlook = new Outlook(new BreakIn(Room()));
        Assert.That(outlook.IsShutIn(Eye));
        Assert.That(Sees(outlook, Eye, new Vector3(5.5f, 1, -20)), "straight out");
        Assert.That(Sees(outlook, Eye, new Vector3(-15, 1, -20)), Is.False, "off to the side");
        Assert.That(Sees(outlook, Eye, new Vector3(5.5f, 1, 30)), Is.False, "behind the back wall");
    }

    [Test]
    public void AShutDoorHidesTheStreetAndAnOpenOneDoesnt()
    {
        var job = new BreakIn(Room());
        var outlook = new Outlook(job);
        var eye = new Vector3(6, 1.6f, 6.5f);
        var thing = new Vector3(-20, 1, 6.5f);
        Assert.That(Sees(outlook, eye, thing), Is.False);
        job.States[job.Id(EntityKind.Door, 0)] = new EntityState { State = DoorState.Open };
        Assert.That(Sees(outlook, eye, thing));
    }

    [Test]
    public void AWindowInAnotherRoomDoesntCountUntilTheDoorsOpen()
    {
        var house = Room();
        for (int x = 4; x < 8; x++) house.Edges.Add(new Edge(x, 6, true, x == 5 ? EdgeKind.Door : EdgeKind.Wall));
        var job = new BreakIn(house);
        var outlook = new Outlook(job);
        var eye = new Vector3(5.5f, 1.6f, 7);
        var thing = new Vector3(5.5f, 1, -20);
        int door = job.Id(EntityKind.Door, job.Doors.ToList().FindIndex(d => d.Kind == EdgeKind.Door));
        outlook.Tick(10);
        Assert.That(Sees(outlook, eye, thing), Is.False);
        job.States[door] = new EntityState { State = DoorState.Open };
        Assert.That(Sees(outlook, eye, thing));
        job.States[door] = new EntityState { State = DoorState.Shut };
        outlook.Tick(11);
        Assert.That(Sees(outlook, eye, thing), "it's still swinging");
        outlook.Tick(12);
        Assert.That(Sees(outlook, eye, thing), Is.False);
    }

    [Test]
    public void AHoleInAWallIsAWayToSeeOut()
    {
        var job = new BreakIn(Room(EdgeKind.Wall));
        var outlook = new Outlook(job);
        Assert.That(Sees(outlook, Eye, new Vector3(5.5f, 1, -20)), Is.False);
        int wall = job.Walls.ToList().FindIndex(w => w.AlongX && w.X == 5 && w.Z == 4);
        job.States[job.Id(EntityKind.Wall, wall)] = new EntityState { State = 1 };
        Assert.That(Sees(outlook, Eye, new Vector3(5.5f, 1, -20)));
    }

    [Test]
    public void AHatchInTheRoofOnlyShowsWhatsUpThere()
    {
        var house = Room();
        house.Stairs.Add(new Stairs(new Tile(6, 6), 0, true));
        var outlook = new Outlook(new BreakIn(house));
        var hatch = outlook.Ways.Where(w => w.Outward == Vector3.UnitY).ToList();
        Assert.That(hatch, Has.Count.EqualTo(4));
        Assert.That(outlook.IsShutIn(Eye));
        Assert.That(outlook.IsShutIn(new Vector3(6.5f, 4.6f, 6.5f)), Is.False, "up on top");
        var under = new Vector3(6.5f, 1.6f, 6.5f);
        Assert.That(Sees(outlook, under, new Vector3(6.5f, 12, 6.5f)), "right overhead");
        Assert.That(Sees(outlook, under, new Vector3(6.5f, 1, 30)), Is.False, "down the street");
    }

    [Test]
    public void OutsideOrOnTheRoofEverythingIsSeen()
    {
        var outlook = new Outlook(new BreakIn(Room()));
        Assert.That(outlook.IsShutIn(new Vector3(2, 1.6f, 6)), Is.False);
        Assert.That(outlook.IsShutIn(new Vector3(6, 4.6f, 6)), Is.False);
    }

    [Test]
    public void UpAgainstTheGlassItCantTell()
    {
        var outlook = new Outlook(new BreakIn(Room()));
        var window = outlook.Ways.Single(w => w.Kind == EntityKind.Window);
        Outlook.Through(window, new Vector3(5.5f, 1.6f, 4.1f), out bool certain);
        Assert.That(certain, Is.False);
        Outlook.Through(window, Eye, out certain);
        Assert.That(certain);
    }

    /// <summary>Everything a straight look gets to has to be drawn, wherever it's from. Checked against what the break-in itself says is in the way.</summary>
    [Test]
    public void ACameraOutsideSeesOnlyWhatsInFrontOfIt()
    {
        var eye = new Vector3(6, 2.5f, 3.4f);
        var view = Outlook.From(eye, -Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY, 1, 0.75f);
        Assert.That(view.Sees(new Vector3(6, 1, -10), Small), Is.True, "across the street");
        Assert.That(view.Sees(new Vector3(-5, 1, -10), Small), Is.True, "at the edge of the picture");
        Assert.That(view.Sees(new Vector3(6, 2.5f, 3), Small), Is.True, "right in front of it");
        Assert.That(view.Sees(new Vector3(6, 0.5f, 3.2f), Small), Is.False, "on the ground right under it");
        Assert.That(view.Sees(new Vector3(6, 1, 20), Small), Is.False, "behind it");
        Assert.That(view.Sees(new Vector3(-30, 1, -10), Small), Is.False, "off to one side");
        Assert.That(view.Sees(new Vector3(6, 30, -10), Small), Is.False, "up in the sky");
    }

    [Test]
    public void NothingInPlainSightIsEverLeftOut()
    {
        var random = new Random(1992);
        float Any(float from, float to) => from + (to - from) * (float)random.NextDouble();
        int seen = 0, hidden = 0;
        var hatched = Room();
        hatched.Stairs.Add(new Stairs(new Tile(6, 6), 0, true));
        foreach (var house in new[] { Room(), hatched, DemoHouse.Create() })
        {
            var job = new BreakIn(house);
            var outlook = new Outlook(job);
            var solids = new Solids(job);
            for (int i = 0; i < 40000; i++)
            {
                var eye = new Vector3(Any(0, 16), 1.6f, Any(0, 16));
                if (!outlook.IsShutIn(eye)) continue;
                float turn = Any(0, MathF.PI * 2), far = Any(20, 90);
                var thing = new Vector3(8 + MathF.Cos(turn) * far, Any(0.5f, 30), 8 + MathF.Sin(turn) * far);
                if (outlook.Ways.Where(outlook.IsClear).Any(w => { Outlook.Through(w, eye, out bool certain); return !certain; })) continue;
                if (Sees(outlook, eye, thing)) seen++;
                else
                {
                    hidden++;
                    Assert.That(solids.Hides(eye, thing), $"{thing} from {eye}");
                }
            }
        }
        Assert.That(seen, Is.GreaterThan(100));
        Assert.That(hidden, Is.GreaterThan(100));
    }
}
