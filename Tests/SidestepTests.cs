using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Nobody on foot is ever drawn under a van.</summary>
public sealed class SidestepTests
{
    static bool IsUnder(Vector2 p, Oncoming van) => Sidestep.Out(p, van, 0.15f) != p;

    /// <summary>A van driven straight north past somebody. Says how far they got pushed and how often they jumped.</summary>
    static (int jumps, float farthest, float end) DriveBy(float x, float speed, float dt, Vector2 walks = default, Func<Vector2, Vector2, bool>? blocked = null)
    {
        var step = new Sidestep();
        int jumps = 0;
        float farthest = 0;
        for (float t = 0; t < 80 / speed + 4; t += dt)
        {
            var van = new Oncoming(new Vector2(0, -30 + speed * t), speed < 0 ? 180 : 0, new Vector2(0, speed));
            var at = new Vector2(x, 0) + walks * t;
            if (step.Step(at, new[] { van }, blocked ?? ((_, _) => false), dt)) jumps++;
            Assert.That(IsUnder(at + step.Off, van), Is.False, $"{x} to the side, at {speed} m/s, after {t:0.00} s");
            farthest = Math.Max(farthest, step.Off.Length());
        }
        return (jumps, farthest, step.Off.Length());
    }

    [Test]
    public void NobodyEndsUpUnderAVanHoweverItsDriven()
    {
        foreach (float dt in new[] { 1 / 144f, 1 / 60f, 1 / 15f })
            foreach (float speed in new[] { 1f, 3.5f, 10f })
                foreach (float x in new[] { -1f, -0.4f, 0, 0.1f, 0.8f, 1.3f })
                    foreach (var walks in new[] { Vector2.Zero, new Vector2(0, 1.4f), new Vector2(0.5f, 0), new Vector2(0, -2.6f) })
                    {
                        var (_, farthest, end) = DriveBy(x, speed, dt, walks);
                        Assert.That(farthest, Is.LessThan(3.2f), "and it's a jump, not a flight");
                        Assert.That(end, Is.LessThan(0.01f), "then they're back where they were going");
                    }
    }

    [Test]
    public void TheyJumpOnceForAFastOneAndNotForOneGoingBy()
    {
        Assert.That(DriveBy(0.3f, 10, 1 / 60f).jumps, Is.EqualTo(1));
        Assert.That(DriveBy(2, 10, 1 / 60f), Is.EqualTo((0, 0f, 0f)), "it isn't anywhere near them");
        Assert.That(DriveBy(0.3f, 1, 1 / 60f).jumps, Is.Zero, "anybody can walk out of the way of that");
    }

    [Test]
    public void TheyJumpAwayFromAWall()
    {
        // The wall's just to the right of the van, which is the side they're on.
        var step = new Sidestep();
        for (float t = 0; t < 3; t += 1 / 60f)
            step.Step(new Vector2(0.3f, 0), new[] { new Oncoming(new Vector2(0, -12 + 10 * t), 0, new Vector2(0, 10)) }, (_, to) => to.X > 1.2f, 1 / 60f);
        var under = new Sidestep();
        float left = 0;
        for (float t = 0; t < 1.4f; t += 1 / 60f)
        {
            under.Step(new Vector2(0.3f, 0), new[] { new Oncoming(new Vector2(0, -12 + 10 * t), 0, new Vector2(0, 10)) }, (_, to) => to.X > 1.2f, 1 / 60f);
            left = Math.Min(left, 0.3f + under.Off.X);
        }
        Assert.That(left, Is.LessThan(-1));
    }

    [Test]
    public void TheyDiveToTheSideAndRollWhereTheyLand()
    {
        foreach (float x in new[] { -0.3f, 0.3f })
        {
            var step = new Sidestep();
            float since = -1;
            Vector2 landed = default;
            bool leapt = false;
            for (float t = 0; t < 8; t += 1 / 60f)
            {
                bool jumps = step.Step(new Vector2(x, 0), new[] { new Oncoming(new Vector2(0, -12 + 10 * t), 0, new Vector2(0, 10)) }, (_, _) => false, 1 / 60f);
                Assert.That(jumps && since >= 0, Is.False, "once is enough");
                if (jumps)
                {
                    since = 0;
                    leapt = step.Leaping;
                    Assert.That(step.Way.X, Is.EqualTo(Math.Sign(x)).Within(0.01f), "straight out to the side they're on");
                }
                else if (since >= 0) since += 1 / 60f;
                if (since > 0.46f && landed == default)
                {
                    landed = step.Off;
                    Assert.That(step.Leaping, Is.False);
                }
                if (landed != default && since < 0.85f) Assert.That(Vector2.Distance(step.Off, landed), Is.LessThan(0.05f), "nobody slides while they're rolling");
            }
            Assert.That(leapt && Math.Abs(landed.X) > 0.8f);
            Assert.That(step.Off, Is.EqualTo(Vector2.Zero), "and then they're back where they were");
        }
    }

    [TestCase(0, 1.4f, 0.5f)]
    [TestCase(0, 1.4f, 0)]
    [TestCase(1.4f, 0, 0.5f)] // straight at the side of it
    [TestCase(1, 1, 0)]
    [TestCase(0, 2.6f, -0.3f)]
    public void AParkedVanGetsWalkedAround(float x, float z, float vanAt)
    {
        var van = new[] { new Oncoming(new Vector2(vanAt, 0), 0, Vector2.Zero) };
        var step = new Sidestep();
        var walks = new Vector2(x, z);
        var was = walks * -5;
        for (float t = -5; t < 9; t += 1 / 60f)
        {
            var at = walks * t;
            Assert.That(step.Step(at, van, (_, _) => false, 1 / 60f), Is.False, "nothing to jump at");
            var here = at + step.Off;
            Assert.That(IsUnder(here, van[0]), Is.False, $"{t:0.00}: {here}");
            Assert.That(Vector2.Distance(was, here), Is.LessThan(0.12f), $"and nobody blinks sideways, {t:0.00}: {was} to {here}");
            was = here;
        }
        Assert.That(step.Off, Is.EqualTo(Vector2.Zero));
    }

    [TestCase(1, 2.5f, 11)] // a police car on its way
    [TestCase(1.4f, 4, 9)] // the garbage truck
    [TestCase(1.4f, 4, 0)]
    public void ItsTheWholeOfABiggerOneTheyStayOutOf(float halfWide, float halfLong, float speed)
    {
        foreach (float x in new[] { -1.3f, -0.4f, 0.2f, 1.2f })
        {
            var step = new Sidestep();
            for (float t = 0; t < 12; t += 1 / 60f)
            {
                var truck = new Oncoming(new Vector2(0, -30 + speed * t), 0, new Vector2(0, speed), halfWide, halfLong);
                var at = speed > 0 ? new Vector2(x, 0) : new Vector2(x, -45 + 2.5f * t);
                step.Step(at, new[] { truck }, (_, _) => false, 1 / 60f);
                Assert.That(truck.Covers(at + step.Off), Is.False, $"{x} to the side, after {t:0.00} s");
            }
        }
    }
}
