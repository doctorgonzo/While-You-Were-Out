using System.Globalization;
using System.Numerics;
using System.Text;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Moving about while a door sticks, and the server believing it. (docs/plan-one-body.md, step 3d)</summary>
public sealed class FootstepsTests
{
    static HouseLayout House() => HouseFile.Read(HouseFile.Write(StandIns.For(3)));

    /// <summary>A step back from the front door, and which way's out and which way's along.</summary>
    static (Vector3 at, Vector3 outward, Vector3 along) Doorstep(HouseLayout house)
    {
        Assert.That(house.TryGetFrontDoor(out var door, out var outward));
        var away = new Vector3(outward.X, 0, outward.Z);
        return (new Vector3(door.Center.X, 0, door.Center.Z) + away * 1.2f, away, new Vector3(away.Z, 0, -away.X));
    }

    /// <summary>The game's side of it, and what the server makes of the report.</summary>
    static (Referee server, BreakIn game) Go(Vector3 asked, Vector3 now, Footsteps? steps, float real = 0.5f)
    {
        var server = new Referee(House(), false, 12);
        server.StartAt(asked, 0);
        var game = new BreakIn(House());
        game.States[game.Me.Id].Position = asked;
        var report = new StringBuilder();
        game.Moved = dt =>
        {
            var p = game.States[game.Me.Id].Position;
            report.Append(string.Format(CultureInfo.InvariantCulture, "move {0:0.######} {1:0.####} {2:0.####} {3:0.####} 0 0 0\n", dt, p.X, p.Y, p.Z));
        };
        steps?.Retrace(game, now, 0, 0, RobberFlags.None);
        game.MoveRobber(now, 0, 0, RobberFlags.None, 1 / 15f);
        server.Hear(report.ToString(), real + 1.5f);
        return (server, game);
    }

    static Footsteps Walked(params Vector3[] corners)
    {
        var steps = new Footsteps();
        for (int i = 1; i < corners.Length; i++)
            for (float t = 0; t <= 1; t += 0.05f) steps.Add(Vector3.Lerp(corners[i - 1], corners[i], t));
        return steps;
    }

    [Test]
    public void SomebodySuddenlySomewhereElseIsPutBack()
    {
        var (at, outward, _) = Doorstep(House());
        Assert.That(Go(at, at + outward * 1.5f, null).server.Refusals, Is.EqualTo(1), "then this whole thing isn't needed");
    }

    [TestCase(0.3f, 0)]
    [TestCase(2.2f, 0)]
    [TestCase(1.5f, 1)]
    [TestCase(1.5f, -1)]
    public void WalkingThereIsBelieved(float back, float aside)
    {
        var (at, outward, along) = Doorstep(House());
        var (corner, now) = (at + outward * back, at + outward * back + along * aside);
        var (server, game) = Go(at, now, Walked(at, corner, now));
        Assert.That(server.Refusals, Is.Zero);
        var there = server.Job.States[server.Job.Me.Id].Position;
        Assert.That(new Vector2(there.X - now.X, there.Z - now.Z).Length(), Is.LessThan(0.01f));
        Assert.That(server.Job.Time, Is.EqualTo(game.Time).Within(0.01f), "their clocks don't agree");
    }

    [Test]
    public void PacingUpAndDownTakesNoTimeAtAll()
    {
        var (at, outward, _) = Doorstep(House());
        var steps = new Footsteps();
        for (int i = 0; i < 2000; i++) steps.Add(at + outward * (1 + MathF.Sin(i * 0.05f)));
        var (server, game) = Go(at, at + outward * 0.1f, steps);
        Assert.That(server.Refusals, Is.Zero);
        Assert.That(game.Time, Is.LessThan(0.7f));
    }
}
