using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>A hand on a door while the server's asked about it. (docs/plan-one-body.md, step 3d)</summary>
public sealed class DoorwayTests
{
    const float Dt = 1 / 60f, Near = 1.2f;

    /// <summary>Runs it till it's over, with an answer after this long. How long it took.</summary>
    static float Go(Doorway door, float answered, bool yes = true, string? why = null, Action<Doorway>? each = null, float most = 20)
    {
        bool told = false;
        while (!door.IsOver && door.Since < most)
        {
            if (!told && door.Since >= answered) Assert.That(told = door.Answer(yes, why));
            door.Run(Dt, Near);
            each?.Invoke(door);
        }
        return door.Since;
    }

    [TestCase(0)]
    [TestCase(0.1f)]
    [TestCase(0.3f)]
    public void AQuickAnswerNeverShows(float answered)
    {
        var door = new Doorway();
        float took = Go(door, answered, each: d => Assert.That(d.Now, Is.Not.EqualTo(Doorway.Is.Sticking)));
        Assert.That(door.Now, Is.EqualTo(Doorway.Is.Open));
        Assert.That(took, Is.EqualTo(Doorway.TurnTakes).Within(0.03f), "it's always the same");
        Assert.That((door.Handle, door.Rattles), Is.EqualTo((1f, 0)));
    }

    [Test]
    public void ItOpensAsSoonAsItCan()
    {
        foreach (float answered in new[] { 0.4f, 0.49f, 0.8f, 2.3f, 7 })
            Assert.That(Go(new Doorway(), answered), Is.EqualTo(answered).Within(0.05f));
    }

    [Test]
    public void ASlowOneSticks()
    {
        var door = new Doorway();
        float stuck = -1, lowest = 1;
        var shoulders = new HashSet<int>();
        var harder = new List<int>();
        Go(door, 3, each: d =>
        {
            Assert.That(d.Handle, Is.InRange(0, 1));
            if (d.Now != Doorway.Is.Sticking) return;
            if (stuck < 0) stuck = d.Since;
            lowest = MathF.Min(lowest, d.Handle);
            if (d.IsShoulder) shoulders.Add(d.Rattles);
            else if (harder.Count == 0 || harder[^1] != d.Harder) harder.Add(d.Harder);
        });
        Assert.That(stuck, Is.EqualTo(Doorway.SticksAfter).Within(0.03f));
        Assert.That(lowest, Is.InRange(0.7f, 0.95f), "it rattles, and stays turned");
        Assert.That(door.Rattles, Is.EqualTo(5));
        Assert.That(harder, Is.EqualTo(new[] { 1, 2, 3, 4 }), "each rattle's the next one up, and the shoulder isn't one of them");
        Assert.That(shoulders, Is.EquivalentTo(new[] { 3 }));
        Assert.That(door.Now, Is.EqualTo(Doorway.Is.Open));
    }

    [Test]
    public void ANoSpringsBackAndSaysWhy()
    {
        foreach (float answered in new[] { 0, 0.2f, 1.4f })
        {
            var door = new Doorway();
            Go(door, answered, false, "They're home");
            Assert.That((door.Now, door.Why), Is.EqualTo((Doorway.Is.Refused, "They're home")));
            Assert.That(door.Since, Is.GreaterThanOrEqualTo(Doorway.TurnTakes), "they've tried it first");
            float was = door.Handle;
            Assert.That(was, Is.GreaterThan(0.7f));
            for (float t = 0; t < Doorway.SpringsBack + 0.05f; t += Dt)
            {
                door.Run(Dt, Near);
                Assert.That(door.Handle, Is.LessThanOrEqualTo(was));
                was = door.Handle;
            }
            Assert.That(was, Is.Zero);
        }
    }

    [Test]
    public void WalkingOffCallsItOff()
    {
        foreach (float left in new[] { 0.1f, 0.4f, 2 })
        {
            var door = new Doorway();
            while (door.Since < left) door.Run(Dt, Near);
            door.Run(Dt, Doorway.LetsGo + 0.1f);
            Assert.That(door.Now, Is.EqualTo(Doorway.Is.CalledOff));
            Assert.That(door.Answer(true), Is.False, "whoever asked has to call it off");
            for (int i = 0; i < 60; i++) door.Run(Dt, Near);
            Assert.That((door.Now, door.Handle), Is.EqualTo((Doorway.Is.CalledOff, 0f)), "coming back is another go at it");
        }
    }

    /// <summary>The answer comes, and they're gone before the handle's done turning.</summary>
    [Test]
    public void LeavingCountsEvenAfterAYes()
    {
        var door = new Doorway();
        Assert.That(door.Answer(true));
        door.Run(Dt, Near);
        Assert.That(door.Run(Dt, Doorway.LetsGo + 0.1f), Is.EqualTo(Doorway.Is.CalledOff));
    }

    [Test]
    public void OnlyTheFirstAnswerCounts()
    {
        var door = new Doorway();
        Assert.That(door.Answer(false, "It's locked"));
        Assert.That(door.Answer(true), Is.False);
        Go(door, float.MaxValue);
        Assert.That((door.Now, door.Why), Is.EqualTo((Doorway.Is.Refused, "It's locked")));
    }

    /// <summary>A long hitch, which building a house can be, mustn't make it stick for a door that's ready.</summary>
    [Test]
    public void AHitchDoesntMakeItStick()
    {
        var door = new Doorway();
        door.Run(Dt, Near);
        door.Answer(true);
        Assert.That(door.Run(0.9f, Near), Is.EqualTo(Doorway.Is.Open));
        Assert.That(door.Rattles, Is.Zero);
    }
}
