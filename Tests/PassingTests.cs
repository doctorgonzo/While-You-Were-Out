using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>People on the street step around each other. (Issue 84)</summary>
public sealed class PassingTests
{
    const float Grownup = 0.32f, Child = 0.26f, Dog = 0.25f;

    /// <summary>Walks everybody for a while. Says how close two from different groups were drawn, and checks that nobody's jumpy or left out of place.</summary>
    static float Closest(Func<float, Stroller[]> who, float seconds, float dt = 1 / 60f, Func<Vector2, Vector2, bool>? blocked = null)
    {
        var passing = new Passing();
        float closest = float.MaxValue;
        var was = new Dictionary<int, Vector2>();
        for (float t = 0; t < seconds; t += dt)
        {
            var now = who(t);
            passing.Step(now, blocked ?? ((_, _) => false), dt);
            foreach (var one in now)
            {
                var off = passing.Off(one.Id);
                Assert.That(off.Length(), Is.LessThan(Passing.Farthest + 0.01f));
                if (was.TryGetValue(one.Id, out var before)) Assert.That(Vector2.Distance(before, off), Is.LessThan(1.2f * dt), "nobody blinks sideways");
                was[one.Id] = off;
            }
            foreach (var a in now)
                foreach (var b in now)
                    if (a.Id < b.Id && a.Group != b.Group) closest = Math.Min(closest, Vector2.Distance(Drawn(passing, a), Drawn(passing, b)));
        }
        foreach (var (id, off) in was) Assert.That(off.Length(), Is.LessThan(0.01f), $"{id} is back where they were going");
        return closest;
    }

    static Vector2 Drawn(Passing passing, Stroller one) => new Vector2(one.At.X, one.At.Z) + passing.Off(one.Id);
    static Stroller One(int id, float x, float z, float half = Grownup, int group = 0, bool stays = false, bool heels = false, float y = 0) =>
        new(id, group == 0 ? id : group, new Vector3(x, y, z), half, stays, heels);

    [Test]
    public void TwoWhoMeetHeadOnEachStepAside([Values(1.05f, 1.4f, 2.6f, 6)] float speed, [Values(15, 60, 144)] int frames, [Values(0, 0.2f, -0.3f)] float aside) =>
        Assert.That(Closest(t => [One(1, -10 + 1.4f * t, 0), One(2, 10 - speed * t, aside)], 20, 1f / frames), Is.GreaterThan(0.5f));

    [Test]
    public void SomebodyFasterGoesAround() =>
        Assert.That(Closest(t => [One(1, 1.05f * t, 0), One(2, -6 + 2.6f * t, 0)], 20), Is.GreaterThan(0.45f));

    [Test]
    public void SomebodyStandingThereMovesLessAndSomebodyBusyNotAtAll()
    {
        foreach (bool busy in new[] { false, true })
        {
            var passing = new Passing();
            float still = 0, walker = 0;
            for (float t = 0; t < 14; t += 1 / 60f)
            {
                passing.Step([One(1, 0, 0, stays: busy), One(2, -8 + 1.4f * t, 0)], (_, _) => false, 1 / 60f);
                (still, walker) = (Math.Max(still, passing.Off(1).Length()), Math.Max(walker, passing.Off(2).Length()));
            }
            Assert.That(walker, Is.GreaterThan(busy ? 0.6f : 0.38f));
            if (busy) Assert.That(still, Is.Zero);
            else Assert.That(still, Is.InRange(0.1f, walker));
        }
    }

    [Test]
    public void EverybodyGoesAroundAPlayerWhereverTheyGo([Values(0, 1.6f, 6)] float speed, [Values(20, 60, 144)] int frames)
    {
        // Issue 84: they went around each other, and straight through you.
        foreach (float slant in new[] { 0, 0.05f, -0.2f })
        {
            var passing = new Passing();
            float nearest = float.MaxValue;
            for (float t = 0; t < 20; t += 1f / frames)
            {
                Stroller you = One(1, (speed == 0 ? 0 : 8) - speed * t, slant * t, stays: true), walker = One(2, -10 + 1.4f * t, 0);
                passing.Step([you, walker], (_, _) => false, 1f / frames);
                Assert.That(passing.Off(1), Is.EqualTo(Vector2.Zero), "nobody moves the player");
                nearest = Math.Min(nearest, Vector2.Distance(Drawn(passing, you), Drawn(passing, walker)));
            }
            Assert.That(nearest, Is.GreaterThan(0.45f), $"{slant}");
        }
    }

    [Test]
    public void ABunchOfKidsInARingGetsWalkedAroundAndNotThrough()
    {
        Stroller Kid(int i) => One(10 + i, MathF.Sin(i * 2.094f) * 0.75f, MathF.Cos(i * 2.094f) * 0.42f, Child, -5);
        Assert.That(Closest(t => [Kid(0), Kid(1), Kid(2), One(1, -8 + 1.4f * t, 0)], 14), Is.GreaterThan(0.4f));
    }

    [Test]
    public void ADogStaysNextToWhoeverItsWithAndSomebodyComingPassesOnTheOtherSide()
    {
        Assert.That(Closest(t => [One(1, -10 + 1.4f * t, 0), One(2, -9.75f + 1.4f * t, 0.6f, Dog, 1, heels: true), One(3, 10 - 1.4f * t, 0)], 20), Is.GreaterThan(0.45f));
        var passing = new Passing();
        for (int i = 0; i < 100; i++) passing.Step([One(1, 0, 0), One(2, 0, 0.3f, Dog, 1, heels: true)], (_, _) => false, 1 / 60f);
        Assert.That(passing.Off(1), Is.EqualTo(Vector2.Zero));
    }

    [Test]
    public void NobodyStepsIntoAFenceAndOtherFloorsDontCount()
    {
        // Something all along the right side of the one going east.
        bool Fenced(Vector2 a, Vector2 b) => b.Y < -0.1f;
        var passing = new Passing();
        for (float t = 0; t < 20; t += 1 / 60f)
        {
            Stroller[] both = [One(1, -10 + 1.4f * t, 0), One(2, 10 - 1.4f * t, 0)];
            passing.Step(both, Fenced, 1 / 60f);
            foreach (var one in both) Assert.That(Drawn(passing, one).Y, Is.GreaterThan(-0.11f));
        }
        Assert.That(Closest(t => [One(1, -10 + 1.4f * t, 0), One(2, 10 - 1.4f * t, 0, y: 3)], 20), Is.LessThan(0.05f));
    }

    static bool InElevator(Stroller one) => CityHall.IsInLift(new(one.At.X, one.At.Z));

    [Test]
    public void AWholeDayOnTheStreetGoesByWithHardlyAnybodyInAnybody()
    {
        int side = Patrols.SideOf(40);
        var patrols = new Patrols(side);
        var kids = new Kids(side);
        var passing = new Passing();
        var from = new DateTime(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc);
        const float dt = 1 / 15f;
        HashSet<(int, int)> before = [], after = [];
        for (double s = 0; s < 6 * 3600; s += dt)
        {
            var now = from.AddSeconds(s);
            var all = new List<Stroller>();
            foreach (var o in patrols.At(now)) if (o.Kind == PatrolKind.OnFoot) all.Add(One(o.Id, o.X, o.Z));
            foreach (var k in kids.At(now)) all.Add(One(-k.Id - 1, k.X, k.Z, Child, int.MinValue / 2 + (k.Id >> 2)));
            passing.Step(all, (_, _) => false, dt);
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                {
                    if (all[i].Group == all[j].Group) continue;
                    if (InElevator(all[i]) && InElevator(all[j])) continue; // the doors are shut, and everybody rides in the same spot
                    if (Vector2.Distance(new(all[i].At.X, all[i].At.Z), new(all[j].At.X, all[j].At.Z)) < 0.3f) before.Add((all[i].Id, all[j].Id));
                    if (Vector2.Distance(Drawn(passing, all[i]), Drawn(passing, all[j])) < 0.3f) after.Add((all[i].Id, all[j].Id));
                }
        }
        TestContext.Out.WriteLine($"{before.Count} pairs walked through each other, and now it's {after.Count}");
        Assert.That(before.Count, Is.GreaterThan(30));
        Assert.That(after.Count, Is.LessThanOrEqualTo(before.Count / 20));
    }
}
