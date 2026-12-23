using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>People are solid when you're on foot, and nobody gets stuck on them.</summary>
public sealed class ElbowRoomTests
{
    const float Room = 0.45f;

    static Bystander Cop(float x, float z, bool pushes = true, float y = 0) => new Bystander(new Vector3(x, y, z), Room, 1.6f, pushes, 0.5f);

    static float Apart(Vector3 a, Bystander b) => new Vector2(a.X - b.At.X, a.Z - b.At.Z).Length();

    [Test]
    public void WalkingPastSomebodySlidesAroundThem([Values(1.8f, 3.2f, 6)] float speed, [Values(30, 60, 144)] int frames, [Values(0.1f, 0.25f, 0.4f)] float aside)
    {
        var room = new ElbowRoom();
        var cop = Cop(0, 0);
        var at = new Vector3(aside, 0, -2);
        float dt = 1f / frames;
        for (float t = 0; t < 5 && at.Z < 1; t += dt)
        {
            var next = room.Step(at, at + new Vector3(0, 0, speed * dt), new[] { cop }, true, dt);
            Assert.That(Vector3.Distance(next, at), Is.LessThanOrEqualTo(Math.Max(speed, ElbowRoom.StepsBack) * dt + 0.0001f), "or the server puts you back");
            if (!room.Squeezing) Assert.That(Apart(next, cop), Is.GreaterThan(Room - 0.005f));
            at = next;
        }
        Assert.That(at.Z, Is.GreaterThanOrEqualTo(1), "and gets by");
    }

    [Test]
    public void NobodyCanPinYouInADoorway()
    {
        // Dead center, with the frame on both sides, so there's no way around.
        var room = new ElbowRoom();
        var cop = Cop(0, 0);
        var at = new Vector3(0, 0, -1);
        const float dt = 1 / 60f;
        float time = 0, blocked = 0;
        for (; time < 5 && at.Z < 0.6f; time += dt)
        {
            var next = room.Step(at, at + new Vector3(0, 0, 3.2f * dt), new[] { cop }, true, dt);
            next.X = Math.Clamp(next.X, -0.1f, 0.1f);
            if (next.Z - at.Z < 0.01f) blocked += dt;
            at = next;
        }
        Assert.That(time, Is.LessThan(1.5f));
        Assert.That(blocked, Is.GreaterThan(0.4f), "but they're in the way first");
        for (int i = 0; i < 60; i++) at = room.Step(at, at + new Vector3(0, 0, 3.2f * dt), new[] { cop }, true, dt);
        Assert.That(room.Squeezing, Is.False, "solid again once you're by");
    }

    [Test]
    public void YouStepBackFromAnOfficerWhoWalksUpAndNotFromAnotherPlayer()
    {
        const float dt = 1 / 60f;
        foreach (bool pushes in new[] { true, false })
        {
            var room = new ElbowRoom();
            var at = Vector3.Zero;
            for (int i = 0; i < 60; i++) at = room.Step(at, at, new[] { Cop(0.1f, 0, pushes) }, false, dt);
            if (pushes) Assert.That(Apart(at, Cop(0.1f, 0)), Is.GreaterThan(Room - 0.01f));
            else Assert.That(at, Is.EqualTo(Vector3.Zero), "nobody gets shoved onto a trap");
            Assert.That(float.IsFinite(at.X + at.Z));
        }
    }

    [Test]
    public void SomebodyWhoIsOnTopOfYouDoesntStopYouLeaving()
    {
        const float dt = 1 / 60f;
        var room = new ElbowRoom();
        var them = Cop(0, 0, pushes: false);
        var at = new Vector3(0.05f, 0, 0);
        for (int i = 0; i < 30; i++) at = room.Step(at, at + new Vector3(3.2f * dt, 0, 0), new[] { them }, true, dt);
        Assert.That(at.X, Is.EqualTo(0.05f + 1.6f).Within(0.01f), "at full speed");
    }

    [Test]
    public void OtherFloorsAndJumpingOverADogDontCount()
    {
        const float dt = 1 / 60f;
        var from = new Vector3(0, 0, -0.45f);
        var to = from + new Vector3(0, 0, 0.05f);
        Assert.That(new ElbowRoom().Step(from, to, new[] { Cop(0, 0, y: 3) }, true, dt), Is.EqualTo(to));
        Assert.That(new ElbowRoom().Step(from, to, new[] { Cop(0, 0, y: -3) }, true, dt), Is.EqualTo(to));
        var dog = new Bystander(Vector3.Zero, 0.45f, 0.5f, false, 0.25f);
        var up = new Vector3(0, 0.6f, 0);
        Assert.That(new ElbowRoom().Step(from + up, to + up, new[] { dog }, true, dt), Is.EqualTo(to + up));
    }

    [Test]
    public void ACrowdNeverThrowsAnybody()
    {
        var luck = new Random(5);
        const float dt = 1 / 60f;
        for (int round = 0; round < 200; round++)
        {
            var room = new ElbowRoom();
            var crowd = new List<Bystander>();
            for (int i = 0; i < 6; i++) crowd.Add(Cop(luck.NextSingle() * 2 - 1, luck.NextSingle() * 2 - 1, i % 2 == 0));
            var at = Vector3.Zero;
            float yaw = luck.NextSingle() * 6.28f;
            var step = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw)) * 6 * dt;
            for (int i = 0; i < 240; i++)
            {
                var next = room.Step(at, at + step, crowd, true, dt);
                Assert.That(Vector3.Distance(at, next), Is.LessThan(6 * dt + 0.0001f));
                at = next;
            }
            Assert.That(at.Length(), Is.GreaterThan(2), "and gets out of it");
        }
    }
}
