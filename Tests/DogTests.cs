using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The dogs in people's yards, for somebody out on the street with no job on. (0.8.12)</summary>
public class DogTests
{
    const float Dt = 1 / 30f;

    /// <summary>Everybody's dog that's out in the yard and awake at some hour, as somebody on the street sees it, at a second when it is.</summary>
    static IEnumerable<(int lot, DogRound round, float at)> Awake(int most = 12)
    {
        int found = 0;
        for (int lot = 0; lot < 240 && found < most; lot++)
        {
            var house = StandIns.For(lot);
            if (house.DogHome?.Id != Dogs.House) continue;
            var round = BreakIn.RoundOf(house);
            for (float at = 0; at < round.Around; at += 1)
            {
                if ((DogMode)round.At(at).state.State is DogMode.Asleep || (DogMode)round.At(at + 20).state.State is DogMode.Asleep) continue;
                found++;
                yield return (lot, round, at);
                break;
            }
        }
    }

    [Test]
    public void ItDoesntJumpAheadWhenItsHousePutsUpAgain()
    {
        // Issue 92: it had stopped to be petted, so it was behind, and then all at once it wasn't.
        foreach (var (lot, round, at) in Awake())
        {
            var dog = new DogOutside(round);
            float time = at;
            var last = dog.Run(time, true, 0.05f).Position;
            void Go(float seconds, bool pets)
            {
                for (float t = 0; t < seconds; t += 0.05f)
                {
                    if (pets) dog.TryPet(dog.State.Position);
                    var now = dog.Run(time += 0.05f, true, 0.05f).Position;
                    Assert.That((now - last).Length(), Is.LessThan(0.2f), $"lot {lot} jumped");
                    last = now;
                }
            }
            Go(12, true);
            var again = BreakIn.RoundOf(StandIns.For(lot));
            dog = dog.On(again);
            Assert.That(dog.Round, Is.SameAs(again));
            Go(60, false);
            Go(round.Around - 3, true); // nearly all the way around
            Go(10, false);
        }
    }

    [Test]
    public void ItsTheSameDogWhenYouGoInAndComeBackOut()
    {
        int dogs = 0;
        foreach (var (lot, round, at) in Awake(8))
        {
            dogs++;
            var plan = StandIns.For(lot);
            var out_ = new DogOutside(round);
            float t = at, most = 0;
            out_.Run(t, true, Dt);
            void Step(string where, Vector3 from, Vector3 to)
            {
                most = Math.Max(most, (to - from).Length());
                Assert.That((to - from).Length(), Is.LessThan(0.13f), $"lot {lot}: it jumped {where}");
            }

            // In at the front door, where it comes to see them.
            var home = new BreakIn(plan, living: true) { StartHour = 12 };
            home.DogComesFrom(out_.State);
            Assert.That(home.Dog, Is.EqualTo(out_.State), $"lot {lot}");
            Assert.That(plan.TryGetFrontDoor(out var door, out var outward));
            var step = door.Center + outward * 1.2f;
            var last = home.Dog.Position;
            for (float s = 0; s < 8; s += Dt)
            {
                home.MoveRobber(step, 0, 0, 0, Dt);
                Step("indoors", last, home.Dog.Position);
                last = home.Dog.Position;
            }
            t += 8;

            // And out again, where it goes back to its day.
            var now = new DogOutside(round, plan, home.Dog);
            Assert.That((now.State, now.IsHere), Is.EqualTo((home.Dog, true)));
            bool back = false;
            for (float end = t + 90; t < end && !back; t += Dt)
            {
                now.Run(t, true, Dt);
                Assert.That(now.IsHere, $"lot {lot}: it went");
                Step("outdoors", last, now.State.Position);
                last = now.State.Position;
                back = now.State.Equals(round.At(t).state);
            }
            Assert.That(back, $"lot {lot}: it never got back to its day");
        }
        Assert.That(dogs, Is.GreaterThan(4));
    }

    [Test]
    public void WithNobodyLookingItsAlreadyBack()
    {
        var (lot, round, at) = Awake(1).First();
        var from = round.At(at + round.Around / 2).state;
        var dog = new DogOutside(round, StandIns.For(lot), from);
        dog.Run(at, false, Dt);
        Assert.That(dog.Run(at + Dt, true, Dt), Is.EqualTo(round.At(at + Dt).state));
    }

    [Test]
    public void ItFollowsWhoeversGameHasItAndThenGoesBack()
    {
        foreach (var (lot, round, at) in Awake(4))
        {
            var plan = StandIns.For(lot);
            // Theirs has just come out of the house, and ours only hears about it.
            var from = round.At(at + 25).state;
            var (theirs, ours) = (new DogOutside(round, plan, from), new DogOutside(round));
            var last = ours.Run(at, true, Dt).Position;
            float t = at, word = 0;
            bool back = false;
            for (; t < at + 90 && !back; t += Dt)
            {
                theirs.Run(t, true, Dt);
                if ((word -= Dt) <= 0)
                {
                    word = 0.1f;
                    if (theirs.IsOff)
                    {
                        Assert.That(BreakIn.TryReadDog(theirs.Text, out _, out _, out var told));
                        ours.Follow(told, false);
                    }
                    else ours.LetGo(plan);
                }
                ours.Run(t, true, Dt);
                Assert.That(ours.IsHere);
                Assert.That(ours.IsOff && theirs.IsOff, Is.False, "only one game says so");
                if (t > at + 1) Assert.That((ours.State.Position - last).Length(), Is.LessThan(0.2f), $"lot {lot}: it jumped");
                if (t > at + 1) Assert.That((ours.State.Position - theirs.State.Position).Length(), Is.LessThan(0.8f), $"lot {lot}: it's in two places");
                last = ours.State.Position;
                back = !theirs.IsOff && ours.State.Equals(round.At(t).state);
            }
            Assert.That(back, $"lot {lot}");
            ours.Follow(default, true);
            ours.Run(t, true, Dt);
            Assert.That(ours.IsHere, Is.False, "it's gone in, where nobody out here can see");
        }
    }

    static bool Clear() => true;
    static bool IsOnProperty(Vector3 p) => Math.Min(p.X, p.Z) > -HouseLayout.Yard && Math.Max(p.X, p.Z) < HouseLayout.LotSize + HouseLayout.Yard;
    static Vector3 Front(DogOutside dog, float far) => dog.State.Position + HouseLayout.Facing(dog.State.Yaw) * far;

    [Test]
    public void LeftAloneTheyGoAboutTheirDay()
    {
        int dogs = 0;
        foreach (var (lot, round, at) in Awake())
        {
            dogs++;
            var dog = new DogOutside(round);
            for (float t = at; t < at + round.Around; t += 0.7f) Assert.That(dog.Run(t, true, 0.7f), Is.EqualTo(round.At(t).state), $"lot {lot}");
        }
        Assert.That(dogs, Is.GreaterThan(5));
    }

    [Test]
    public void ACalmDogSitsForItAndThenCatchesUp()
    {
        foreach (var (lot, round, at) in Awake())
        {
            var dog = new DogOutside(round);
            float t = at;
            dog.Run(t, true, Dt);
            var me = Front(dog, 1.5f);
            Assert.That(dog.TryPet(Front(dog, 3)), Is.False, "too far off");
            Assert.That(dog.TryPet(me), Is.True, $"lot {lot}");
            var (spot, last) = (dog.State.Position, dog.State.Position);
            for (; t < at + 3.4f; t += Dt)
            {
                Assert.That(dog.Run(t, true, Dt).Position, Is.EqualTo(spot), "it stays put");
                Assert.That((DogMode)dog.State.State, Is.EqualTo(DogMode.Sitting));
                Assert.That(dog.Notices(me, false, false, Clear, Dt), Is.False, "it doesn't mind who they are until they stop");
            }
            bool caughtUp = false;
            for (float end = t + 20; t < end && !caughtUp; t += Dt)
            {
                dog.Run(t, true, Dt);
                Assert.That((dog.State.Position - last).Length(), Is.LessThan(1.1f * 2 * Dt + 0.02f), $"lot {lot}: it jumped");
                last = dog.State.Position;
                caughtUp = !dog.Petted && last == round.At(t).state.Position;
            }
            Assert.That(caughtUp, $"lot {lot}: it never got back to its day");
        }
    }

    [Test]
    public void OneWalkedUpToIsPatientAndOneRunPastIsnt()
    {
        foreach (var (_, round, at) in Awake())
        {
            float Until(bool friendly, float far)
            {
                var dog = new DogOutside(round);
                dog.Run(at, true, Dt);
                var me = Front(dog, far);
                if (!IsOnProperty(me)) return -1;
                for (float t = 0; t < 20; t += Dt)
                    if (dog.Notices(me, false, friendly, Clear, Dt)) return t;
                return 20;
            }
            if (Until(false, 5) is >= 0 and var past) Assert.That(past, Is.EqualTo(0.5f / 1.3f).Within(0.1f), "as fast as on a job");
            if (Until(false, 2) is >= 0 and var close) Assert.That(close, Is.EqualTo(0.5f / 3).Within(0.1f));
            if (Until(true, 2) is >= 0 and var hello) Assert.That(hello, Is.EqualTo(DogOutside.Patience + 0.5f / 3).Within(0.15f), "long enough to walk up and pet it, and no longer");
        }
    }

    [Test]
    public void NobodyIsNoticedFromOffThePropertyOrBehindSomethingOrByOneThatsAsleep()
    {
        var (_, round, at) = Awake(1).First();
        var dog = new DogOutside(round);
        dog.Run(at, true, Dt);
        bool Ever(Vector3 me, Func<bool> clear)
        {
            for (float t = 0; t < 10; t += Dt) if (dog.Notices(me, false, false, clear, Dt)) return true;
            return false;
        }
        Assert.That(Ever(new Vector3(dog.State.Position.X, 0, -HouseLayout.Yard - 0.5f), Clear), Is.False, "on the sidewalk");
        Assert.That(Ever(Front(dog, 1), () => false), Is.False, "through a wall");

        int asleep = 0;
        for (int lot = 0; lot < 240 && asleep < 5; lot++)
        {
            if (StandIns.For(lot).DogHome?.Id != Dogs.House) continue;
            round = BreakIn.RoundOf(StandIns.For(lot));
            float nap = -1;
            for (float t = 0; t < round.Around && nap < 0; t++) if ((DogMode)round.At(t).state.State == DogMode.Asleep && (DogMode)round.At(t + 10).state.State == DogMode.Asleep) nap = t;
            if (nap < 0) continue;
            asleep++;
            dog = new DogOutside(round);
            dog.Run(nap, true, Dt);
            var me = Front(dog, 1.2f);
            Assert.That(Ever(me, Clear), Is.False);
            Assert.That(dog.TryPet(me));
            for (float t = nap; t < nap + 4; t += Dt) Assert.That((DogMode)dog.Run(t, true, Dt).State, Is.EqualTo(DogMode.Asleep), "let it sleep");
        }
        Assert.That(asleep, Is.GreaterThan(0));
    }

    [Test]
    public void ItBarksUntilTheyveGoneAndNobodyPetsItMeanwhile()
    {
        foreach (var (lot, round, at) in Awake())
        {
            var dog = new DogOutside(round);
            float t = at;
            dog.Run(t, true, Dt);
            var me = Front(dog, 1.5f);
            if (!IsOnProperty(me)) continue;
            dog.Bark(me);
            var spot = dog.State.Position;
            for (; t < at + 8; t += Dt)
            {
                Assert.That(dog.Notices(me, false, true, Clear, Dt), Is.True);
                Assert.That(((DogMode)dog.Run(t, true, Dt).State, dog.State.Position), Is.EqualTo((DogMode.Barking, spot)), $"lot {lot}");
                Assert.That(dog.TryPet(me), Is.False, "only calm dogs");
            }
            for (float end = t + 3.2f; t < end; t += Dt) dog.Run(t, true, Dt); // nobody asks once they're out on the road
            Assert.That(dog.Barks, Is.False, "they've gone");
        }
    }
}
