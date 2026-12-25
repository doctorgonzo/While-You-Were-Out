using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Cones that get driven through, and drones that don't fly through houses.</summary>
public sealed class StreetThingsTests
{
    [Test]
    public void AConeGetsKnockedOutOfTheWay([Values(1.5f, 6, 15)] float speed, [Values(30, 60, 144)] int frames, [Values(-0.7f, 0, 0.4f)] float across)
    {
        var cone = new Toppled(new Vector2(across, 0));
        float dt = 1f / frames;
        int heard = 0;
        for (float t = 0; t < 14 / speed + 3; t += dt)
        {
            float z = Math.Min(-7 + speed * t, 7); // and it stops there
            var van = new Oncoming(new Vector2(0, z), 0, z < 7 ? new Vector2(0, speed) : Vector2.Zero);
            if (cone.Step(new[] { van }, (_, _) => false, 0.2f, dt)) heard++;
        }
        Assert.That(cone.IsHit);
        Assert.That(cone.Down, Is.EqualTo(1));
        Assert.That(heard, Is.InRange(1, 6), "a clatter, and not a machine gun");
        Assert.That(Math.Abs(cone.At.X), Is.GreaterThan(Parking.HalfWide), "off to the side");
        Assert.That(cone.At.Length(), Is.LessThan(30));
    }

    [Test]
    public void AConeStandsUntilThenAndStopsAtAWall()
    {
        var cone = new Toppled(Vector2.Zero);
        var parked = new Oncoming(Vector2.Zero, 0, Vector2.Zero);
        var goingBy = new Oncoming(new Vector2(3, 0), 0, new Vector2(0, 15));
        for (int i = 0; i < 60; i++) Assert.That(cone.Step(new[] { parked, goingBy }, (_, _) => false, 0.2f, 1 / 60f), Is.False);
        Assert.That(cone.IsHit, Is.False);
        Assert.That(cone.At, Is.EqualTo(Vector2.Zero));
        var van = new Oncoming(new Vector2(0, -2), 0, new Vector2(0, 10));
        cone.Step(new[] { van }, (_, to) => to.Y > 1, 0.2f, 1 / 60f);
        for (int i = 0; i < 120; i++) cone.Step(Array.Empty<Oncoming>(), (_, to) => to.Y > 1, 0.2f, 1 / 60f);
        Assert.That(cone.At.Y, Is.InRange(0.1f, 1));
    }

    /// <summary>One's two meters long, and a van can catch it by either end. (Issue 112)</summary>
    [Test]
    public void ABarricadeGoesOverWhereverItIsHit([Values(-1.9f, -1, 0, 1, 1.9f)] float across, [Values(2, 12)] float speed)
    {
        var along = new Vector2(1, 0);
        var barricade = new Toppled(new Vector2(across, 0));
        const float dt = 1 / 60f;
        for (float t = 0; t < 14 / speed + 3; t += dt)
        {
            float z = Math.Min(-7 + speed * t, 7);
            var van = new Oncoming(new Vector2(0, z), 0, z < 7 ? new Vector2(0, speed) : Vector2.Zero);
            barricade.Step(new[] { van }, (_, _) => false, 0.3f, dt, along);
        }
        Assert.That(barricade.IsHit);
        Assert.That(barricade.Down, Is.EqualTo(1));
        Assert.That(barricade.At.Length(), Is.LessThan(30));
        var missed = new Toppled(new Vector2(3.5f, 0));
        missed.Step(new[] { new Oncoming(Vector2.Zero, 0, new Vector2(0, 12)) }, (_, _) => false, 0.3f, dt, along);
        Assert.That(missed.IsHit, Is.False, "going by it isn't hitting it");
    }

    /// <summary>It lies a meter ahead of where it stood, and none of that goes in the house.</summary>
    [TestCase(4)]
    [TestCase(10)]
    public void ABarricadeStopsShortOfTheHouse(float speed)
    {
        const float wall = 2.6f;
        var barricade = new Toppled(Vector2.Zero);
        for (int i = 0; i < 180; i++)
            barricade.Step(i == 0 ? new[] { new Oncoming(new Vector2(0, -2), 0, new Vector2(0, speed)) } : Array.Empty<Oncoming>(), (_, to) => to.Y > wall, 0.3f, 1 / 60f, new Vector2(1, 0), 1);
        Assert.That(barricade.At.Y, Is.InRange(wall - 1.3f, wall - 1));
    }

    /// <summary>A bump tips one over. It takes some speed to snap it in half. (Issue 113)</summary>
    [TestCase(2, false)]
    [TestCase(5, false)]
    [TestCase(8, true)]
    [TestCase(14, true)]
    public void ABarricadeOnlyBreaksWhenItIsHitHard(float speed, bool breaks)
    {
        var barricade = new Toppled(Vector2.Zero);
        barricade.Step(new[] { new Oncoming(new Vector2(0, -2), 0, new Vector2(0, speed)) }, (_, _) => false, 0.3f, 1 / 60f, new Vector2(1, 0));
        Assert.That(barricade.IsHit);
        Assert.That(barricade.IsBroken, Is.EqualTo(breaks));
        barricade.Step(new[] { new Oncoming(barricade.At, 0, new Vector2(0, 14)) }, (_, _) => false, 0.3f, 1 / 60f, new Vector2(1, 0));
        Assert.That(barricade.IsBroken, Is.EqualTo(breaks), "being run over again doesn't change which it is");
    }

    /// <summary>Lying down it's wider than its middle, and it's never hit quite straight on, so both ends and its legs have to stop outside too.</summary>
    [Test]
    public void NoneOfABarricadeEndsUpInTheWall([Values(-0.5f, -0.2f, 0, 0.3f, 0.6f)] float slant, [Values(3, 6, 9, 14)] float speed, [Values(0, 0.4f, -0.4f)] float turned)
    {
        const float wall = 2.6f, reach = 1.7f;
        var along = new Vector2(MathF.Cos(turned), MathF.Sin(turned));
        var front = new Vector2(-along.Y, along.X);
        var barricade = new Toppled(Vector2.Zero);
        var way = new Vector2(MathF.Sin(slant), MathF.Cos(slant));
        var van = new Oncoming(-way * 1.6f, slant * 180 / MathF.PI, way * speed);
        for (float t = 0; t < 4; t += 1 / 60f)
            barricade.Step(t < 0.02f ? new[] { van } : Array.Empty<Oncoming>(), (_, to) => to.Y > wall, 0.3f, 1 / 60f, along, reach);
        Assert.That(barricade.IsHit);
        foreach (int end in new[] { -1, 1 }) Assert.That((barricade.At + along * end + front * reach).Y, Is.LessThanOrEqualTo(wall), $"end {end}");
    }

    [Test]
    public void EveryCompanyHasSomewhereToWork()
    {
        const int gaps = 16; // along one square
        var boxes = Enumerable.Range(0, gaps * 2).Select(Crews.BoxAt).ToList();
        foreach (string company in new[] { Crews.Electric, Crews.Telephone, Crews.Gas, Crews.Water, Crews.Cable, Crews.Oil })
            Assert.That(boxes.Count(b => b == company), Is.GreaterThanOrEqualTo(3), company);
        Assert.That(boxes[1], Is.Null, "by the phone booth");
        Assert.That(boxes.Count(b => b == null), Is.GreaterThanOrEqualTo(6), "not on every corner");
    }

    const float Size = 0.24f;
    readonly record struct Box(Vector3 Min, Vector3 Max)
    {
        public bool Has(Vector3 p, float r) => p.X > Min.X - r && p.X < Max.X + r && p.Y > Min.Y - r && p.Y < Max.Y + r && p.Z > Min.Z - r && p.Z < Max.Z + r;
    }

    static readonly Box Ground = new(new(-99, -1, -99), new(99, 0, 99));
    static readonly Box House = new(new(-6, 0, 5), new(6, 9.5f, 15)); // higher than it likes to fly

    static Func<Vector3, Vector3, float> Room(params Box[] solid) => (from, to) =>
    {
        float far = Vector3.Distance(from, to);
        int steps = (int)MathF.Ceiling(far / 0.02f);
        for (int i = 1; i <= steps; i++)
            if (solid.Any(b => b.Has(Vector3.Lerp(from, to, (float)i / steps), Size) && !b.Has(from, Size))) return far * (i - 1) / steps;
        return far;
    };

    static (FlyHome trip, Vector3 at, float took, float highest) Fly(Vector3 from, Vector3 home, params Box[] solid)
    {
        var trip = new FlyHome(Room(solid));
        var at = from;
        float took = 0, highest = 0;
        const float dt = 1 / 60f;
        for (; took < 20 && !trip.Done && !trip.GaveUp; took += dt)
        {
            var next = trip.Step(at, home, dt);
            Assert.That(Vector3.Distance(at, next), Is.LessThan(10 * dt + 0.001f), "it flies, and doesn't jump");
            Assert.That(solid.Any(b => b.Has(next, Size - 0.03f)), Is.False, $"in something at {next}");
            at = next;
            highest = Math.Max(highest, at.Y);
        }
        return (trip, at, took, highest);
    }

    [Test]
    public void ADroneComesStraightBackWhenNothingsInTheWay()
    {
        var (trip, at, took, highest) = Fly(new(0, 3, 20), new(0, 1.8f, 0), Ground);
        Assert.That(trip.Done);
        Assert.That(took, Is.LessThan(2.2f));
        Assert.That(highest, Is.LessThan(3.1f));
        Assert.That(Vector3.Distance(at, new(0, 1.8f, 0)), Is.LessThan(0.5f));
    }

    [Test]
    public void ADroneGoesOverAHouse()
    {
        var home = new Vector3(0, 1.8f, 0);
        var (trip, at, took, highest) = Fly(new(1, 2, 18), home, Ground, House);
        Assert.That(trip.Done);
        Assert.That(highest, Is.GreaterThan(9.7f));
        Assert.That(took, Is.LessThan(6));
        Assert.That(Vector3.Distance(at, home), Is.LessThan(0.5f));
    }

    [Test]
    public void ADroneUnderAPorchComesOutFirst()
    {
        var porch = new Box(new(-3, 2.6f, 15), new(3, 2.8f, 18));
        var (trip, at, _, _) = Fly(new(0, 1.5f, 16), new(0, 1.8f, 0), Ground, House, porch);
        Assert.That(trip.Done);
        Assert.That(at.Z, Is.LessThan(1));
    }

    [Test]
    public void ADroneLandsBesideARoofThatsOverYou()
    {
        var roof = new Box(new(-2, 2.6f, -2), new(2, 2.8f, 2));
        var wall = new Box(new(-2, 0, 2), new(2, 2.8f, 2.2f));
        var (trip, at, _, _) = Fly(new(0, 1.5f, 18), new(0, 1.8f, 0), Ground, House, roof, wall);
        Assert.That(trip.Done);
        Assert.That(new Vector2(at.X, at.Z).Length(), Is.LessThan(5));
        Assert.That(at.Y, Is.LessThan(3));
    }

    [Test]
    public void ADroneThatsBoxedInGivesUp()
    {
        var box = new[] { new Box(new(-2, 0, 17), new(2, 4, 17.2f)), new Box(new(-2, 0, 20.8f), new(2, 4, 21)), new Box(new(-2, 0, 17), new(-1.8f, 4, 21)), new Box(new(1.8f, 0, 17), new(2, 4, 21)), new Box(new(-2, 3.8f, 17), new(2, 4, 21)) };
        var (trip, _, took, _) = Fly(new(0, 1.5f, 19), new(0, 1.8f, 0), box.Append(Ground).ToArray());
        Assert.That(trip.GaveUp);
        Assert.That(took, Is.LessThan(16));
    }
}
