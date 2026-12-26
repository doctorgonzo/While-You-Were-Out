using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>How the police search a house: clues, hiding places, daylight, traps, shoving, and how many come. (docs/plan-cops.md, step 3)</summary>
public class CopSearchTests
{
    const float Step = 0.05f;

    /// <summary>Two rooms, one behind the other, with a doorway between them, and the front door in the front one.</summary>
    static HouseLayout TwoRooms(Action<HouseLayout> add = null)
    {
        var house = new HouseLayout { Proved = true };
        for (int x = 3; x < 11; x++)
            for (int z = 3; z < 15; z++) house.Floors.Add(new Tile(x, z));
        for (int i = 3; i < 11; i++)
        {
            house.Edges.Add(new Edge(i, 3, true, i == 7 ? EdgeKind.FrontDoor : EdgeKind.Wall));
            house.Edges.Add(new Edge(i, 9, true, i == 7 ? EdgeKind.Doorway : EdgeKind.Wall));
            house.Edges.Add(new Edge(i, 15, true, EdgeKind.Wall));
        }
        for (int i = 3; i < 15; i++)
        {
            house.Edges.Add(new Edge(3, i, false, EdgeKind.Wall));
            house.Edges.Add(new Edge(11, i, false, EdgeKind.Wall));
        }
        add?.Invoke(house);
        house.Settle();
        return house;
    }

    static BreakIn Called(HouseLayout house, float hour = 2, int seed = 1)
    {
        var job = new BreakIn(house) { StartHour = hour, PoliceTake = 300, CopLuck = new Random(seed) };
        job.HearAlarm(0, 3);
        return job;
    }

    static void Stay(BreakIn job, Vector3 at, float seconds, RobberFlags flags = 0, Func<bool> until = null)
    {
        for (float t = 0; t < seconds && !job.Over && until?.Invoke() != true; t += Step) job.MoveRobber(at, 0, 0, flags, Step);
    }

    static readonly Vector3 Elsewhere = new Vector3(3.4f, 0, 60);

    [Test]
    public void HidingIsAGamble()
    {
        int caught = 0, not = 0;
        for (int seed = 0; seed < 12; seed++)
        {
            // Crouched in the dark, at the back.
            var job = Called(TwoRooms(), seed: seed);
            Stay(job, new Vector3(3.5f, 0, 14.5f), 150, RobberFlags.Crouched, () => job.PoliceGaveUp);
            if (job.Outcome == Outcome.Busted) caught++;
            else if (job.PoliceGaveUp) not++;
        }
        TestContext.Out.WriteLine($"{caught} caught, {not} not");
        Assert.That(caught, Is.GreaterThan(0), "they look in corners");
        Assert.That(caught + not, Is.EqualTo(12), "and it always ends");
    }

    /// <summary>0 is the first house there ever was, and the rest are the neighbors'. They went through the mailbox in two of these, and the streetlight in the other.</summary>
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void NobodyWalksThroughTheMailbox(int which)
    {
        var house = which == 0 ? DemoHouse.Create() : StandIns.For(which);
        Assert.That(house.TryGetFrontDoor(out var door, out _) && FrontYard.Mailbox(house) == new Vector2(door.X + 1.4f, -2.7f), Is.True, "beside the walk");
        var posts = FrontYard.Posts(house).ToList();
        bool gotIn = false;
        for (int seed = 0; seed < 4; seed++)
        {
            var job = Called(house, seed: seed);
            // In there first, and then off down the lawn past everything with them behind.
            for (float t = 0; t < 40 && !job.Over; t += Step)
            {
                job.MoveRobber(t < 8 ? new Vector3(6.5f, 0, 5.6f) : Elsewhere, 0, 0, 0, Step);
                for (int c = 0; c < job.CopsSent; c++)
                {
                    if (!job.IsCopOut(c)) continue;
                    var at = job.Cops[c].Position;
                    gotIn |= house.IsInside(at);
                    foreach (var (post, half) in posts)
                        Assert.That(Math.Max(Math.Abs(at.X - post.X), Math.Abs(at.Z - post.Y)), Is.GreaterThan(half + 0.2f), $"cop {c} at {at}, {t:0.0} s in, with something at {post}");
                }
            }
        }
        Assert.That(gotIn, Is.True, "and they still get in");
    }

    /// <summary>Branches used to go through the wall of a house that filled its lot, and into the upstairs hallway. (Issue 122)</summary>
    [Test]
    public void NoTreeReachesTheHouse()
    {
        var trees = FrontYard.Trees(new HouseLayout()).ToList();
        Assert.That(trees, Has.Count.EqualTo(3));
        foreach (var (at, _) in trees)
        {
            var wall = Vector2.Clamp(at, Vector2.Zero, new Vector2(HouseLayout.LotSize));
            Assert.That(Vector2.Distance(at, wall), Is.GreaterThan(FrontYard.Branches + 0.15f), $"the one at {at}");
            Assert.That(InYard(at), Is.True, $"the one at {at} is in the yard");
        }
        static bool InYard(Vector2 at) => Math.Min(at.X, at.Y) > -HouseLayout.Yard + 0.3f && Math.Max(at.X, at.Y) < HouseLayout.LotSize + HouseLayout.Yard - 0.3f;
    }

    /// <summary>They used to walk halfway into a shut door, and stand in it until it opened.</summary>
    [Test]
    public void NobodyStandsInAShutDoor()
    {
        int opened = 0;
        for (int seed = 0; seed < 4; seed++)
            foreach (var house in new[] { TwoRooms(), DemoHouse.Create(), StandIns.For(1), StandIns.For(2) })
            {
                var job = Called(house, seed: seed);
                var shut = Enumerable.Range(0, job.Doors.Count).Where(d => !job.IsOpen(d)).ToHashSet();
                for (float t = 0; t < 40 && !job.Over; t += Step)
                {
                    job.MoveRobber(Elsewhere, 0, 0, 0, Step);
                    opened += shut.RemoveWhere(job.IsOpen);
                    for (int c = 0; c < job.CopsSent; c++)
                    {
                        if (!job.IsCopOut(c)) continue;
                        var at = job.Cops[c].Position;
                        foreach (int d in shut)
                        {
                            var off = at - job.Doors[d].Center;
                            var (across, through) = job.Doors[d].AlongX ? (off.X, off.Z) : (off.Z, off.X);
                            if (Math.Abs(off.Y) < 1 && Math.Abs(across) < 0.4f) Assert.That(Math.Abs(through), Is.GreaterThan(0.15f), $"cop {c} at {at}, {t:0.0} s in, in the door at {job.Doors[d].Center}");
                        }
                    }
                }
            }
        Assert.That(opened, Is.GreaterThan(8), "and they still open them");
    }

    [Test]
    public void SomebodyWellHiddenIsGivenUpOn()
    {
        // The other side of a big house, somewhere they don't happen to look.
        int not = 0;
        for (int seed = 0; seed < 8 && not == 0; seed++)
        {
            var house = StandIns.Biggest();
            house.Settle();
            house.Dog = null;
            var job = Called(house, seed: seed);
            var at = house.Floors.Where(t => house.IsInside(t.Center) && job.IsInShadow(t.Center)).OrderByDescending(t => (t.Center - house.Start).LengthSquared()).First().Center;
            Stay(job, at, 200, RobberFlags.Crouched, () => job.PoliceGaveUp);
            if (!job.Over && job.PoliceGaveUp) not++;
        }
        Assert.That(not, Is.GreaterThan(0));
    }

    [Test]
    public void TheySeeFurtherByDay()
    {
        float From(float hour)
        {
            var job = Called(TwoRooms(), hour);
            var lawn = new Vector3(-1, 0, 1);
            Stay(job, lawn, 30, 0, () => job.CopsOnTo);
            Assert.That(job.CopsOnTo, $"at {hour}");
            return Enumerable.Range(0, job.CopsSent).Min(c => (job.Cops[c].Position - lawn).Length());
        }
        Assert.That(From(12), Is.GreaterThan(From(2) + 2));
    }

    [Test]
    public void SomebodyOnTheSidewalkIsNobody()
    {
        var job = Called(TwoRooms(), 12);
        Stay(job, new Vector3(-4, 0, -4.2f), 12);
        Assert.That(job.CopsOnTo, Is.False);
    }

    [Test]
    public void AGapWhereTheTvWasSendsThemThatWay()
    {
        var at = new Vector3(5, 0, 13);
        var job = Called(TwoRooms(h => Catalog.Find("tv_crt").Place(h, at, 180)));
        int tv = job.House.Loot.FindIndex(l => l.Size != LootSize.Small);
        Assert.That(tv, Is.GreaterThanOrEqualTo(0));
        job.States[job.Id(EntityKind.Loot, tv)].State = LootState.InVan;
        Assert.That(job.CluesAt(at), Is.Zero);
        Stay(job, Elsewhere, 60, 0, () => job.CluesAt(at) > 0);
        Assert.That(job.CluesAt(at), Is.GreaterThan(0));
        Assert.That(job.TimesSaid, Is.GreaterThan(0), "and they talk about it");
    }

    static readonly Tile InTheWay = new Tile(7, 9);

    [TestCase("plate")]
    [TestCase("snare")]
    [TestCase("floor")]
    public void TheyMakeATrapSafeAndItsReadyAgainOnceTheyveGone(string trap)
    {
        var job = Called(TwoRooms(h =>
        {
            if (trap == "plate") h.Plates.Add(InTheWay);
            else if (trap == "snare") h.Snares.Add(InTheWay);
            else h.ElectricFloors.Add(InTheWay);
        }));
        var kind = trap == "plate" ? EntityKind.Plate : trap == "snare" ? EntityKind.Snare : EntityKind.ElectricFloor;
        int was = job.StateOf(kind, 0), id = job.Id(kind, 0);
        bool safe = false;
        for (float t = 0; t < 200 && !job.PoliceGaveUp; t += Step)
        {
            job.MoveRobber(Elsewhere, 0, 0, 0, Step);
            safe |= job.IsMadeSafe(id);
        }
        Assert.That(safe, "it was in their way");
        Assert.That(job.PoliceGaveUp);
        Assert.That(job.StateOf(kind, 0), Is.EqualTo(was), "ready again");
        Assert.That(job.Log.Any(l => l.Text.Contains(" safe")), "and it's in the log");
        Assert.That(job.Over, Is.False);
    }

    [Test]
    public void WhatTheBurglarSetOffStaysSetOff()
    {
        var job = Called(TwoRooms(h => h.Snares.Add(InTheWay)));
        job.States[job.Id(EntityKind.Snare, 0)].State = FloorState.Spent;
        Stay(job, Elsewhere, 200, 0, () => job.PoliceGaveUp);
        Assert.That(job.PoliceGaveUp);
        Assert.That(job.StateOf(EntityKind.Snare, 0), Is.EqualTo(FloorState.Spent));
    }

    [TestCase(1, 2)]
    [TestCase(2, 3)]
    [TestCase(3, 4)]
    [TestCase(4, 4)]
    public void MoreOfThemComeForMoreOfYou(int burglars, int cops)
    {
        var job = Called(TwoRooms());
        for (int i = 1; i < burglars; i++) job.Join(Elsewhere, 0);
        // Everybody inside, so they count.
        for (float t = 0; t < 3.5f; t += Step)
            for (int r = 0; r < burglars; r++)
            {
                job.Acting = r;
                job.MoveRobber(new Vector3(4 + r * 2, 0, 13), 0, 0, RobberFlags.Crouched, Step);
            }
        Assert.That(job.PoliceHere);
        Assert.That(job.CopsSent, Is.EqualTo(cops));
    }

    [Test]
    public void TheySplitUpOverACrew()
    {
        var job = Called(TwoRooms(), 12);
        int other = job.Join(new Vector3(18, 0, 12), 0);
        var spots = new[] { new Vector3(-1, 0, 1), new Vector3(16, 0, 1) };
        bool both = false;
        for (float t = 0; t < 40 && !both && job.Robbers.All(r => r.Outcome == Outcome.InProgress); t += Step)
        {
            both = true;
            for (int r = 0; r < 2; r++)
            {
                job.Acting = r == 0 ? 0 : other;
                job.MoveRobber(spots[r], 0, 0, 0, Step);
                both &= job.Chasing;
            }
        }
        Assert.That(both, "somebody's after each of them");
    }

    /// <summary>Somebody in the open with a cop's hand on them.</summary>
    static BreakIn Held()
    {
        var job = Called(TwoRooms());
        Stay(job, new Vector3(7, 0, 6), 60, 0, () => job.CopHasHold);
        Assert.That((job.CopHasHold, job.Over), Is.EqualTo((true, false)), "there's a moment before the cuffs");
        return job;
    }

    [Test]
    public void ShovingACopPutsThemDownForACoupleOfSecondsAndBringsMore()
    {
        var job = Held();
        int cop = job.CopInReach;
        Assert.That(cop, Is.GreaterThanOrEqualTo(0));
        Assert.That(job.TryShoveCop());
        Assert.That(job.Cops[cop].State, Is.EqualTo((int)CopMode.Down));
        Assert.That(job.TryShoveCop(), Is.False, "not twice in a row");
        Assert.That((job.Me.ShovedCops, job.SomebodyGotHurt), Is.EqualTo((1, true)));
        var from = job.Cops[cop].Position;
        Stay(job, Elsewhere, BreakIn.CopDownFor - 0.3f);
        Assert.That(job.Cops[cop].Position, Is.EqualTo(from), "still on the floor");
        Stay(job, Elsewhere, 0.6f);
        Assert.That(job.CopThinks[cop], Is.Not.EqualTo(BreakIn.CopMind.Down), "and up again");
        Assert.That(job.CopsSent, Is.EqualTo(2));
        Stay(job, Elsewhere, 22);
        Assert.That(job.CopsSent, Is.EqualTo(4), "another car");
        Assert.That(job.Over, Is.False);
    }

    [Test]
    public void WithoutAShoveItsTheCuffs()
    {
        var job = Held();
        Stay(job, new Vector3(7, 0, 6), 2);
        Assert.That((job.Outcome, job.CauseOfDeath), Is.EqualTo((Outcome.Busted, BreakIn.Cuffed)));
    }

    [Test]
    public void OneWhoWasLookingAtTheVanTakesAsLongToCuffSomebodyAsTheRest()
    {
        int held = 0;
        foreach (int side in new[] { 0, 90, 180, 270 })
        {
            var job = Called(TwoRooms(), 12);
            Stay(job, Elsewhere, 60, until: () => job.CopThinks[1] == BreakIn.CopMind.Van && job.Cops[1].State == (int)CopMode.Looking);
            Assert.That(job.CopThinks[1], Is.EqualTo(BreakIn.CopMind.Van));
            Stay(job, Elsewhere, 0.5f);
            job.Me.CopsKnow = true; // or they're only somebody on the sidewalk
            var beside = job.Cops[1].Position + HouseLayout.Facing(side) * 0.6f; // the van's on one of these
            Stay(job, beside, 4, until: () => job.Cops[1].State == (int)CopMode.Cuffing);
            if (job.Cops[1].State != (int)CopMode.Cuffing) continue;
            held++;
            Assert.That(job.Over, Is.False, "there's a moment to shove them off");
            Stay(job, beside, 0.4f);
            Assert.That(job.Over, Is.False, "and it's a moment long");
        }
        Assert.That(held, Is.GreaterThan(0));
    }

    [Test]
    public void APaintCanHitsWhoeverItSwingsInto()
    {
        var job = new BreakIn(TwoRooms(h => h.Hangings.Add(new Hanging(HangingKind.Cans, new Tile(5, 5), 0)))) { StartHour = 2 };
        Assert.That(job.House.Hangings, Has.Count.EqualTo(1));
        int second = job.Join(new Tile(5, 5).Center, 0);
        job.States[job.Id(EntityKind.Hanging, 0)].State = 1;
        // The first of them is nowhere near it.
        for (float t = 0; t < 4; t += Step)
        {
            job.Acting = 0;
            job.MoveRobber(Elsewhere, 0, 0, 0, Step);
            job.Acting = second;
            job.MoveRobber(new Tile(5, 5).Center, 0, 0, 0, Step * 2);
            if (job.IsDown) break;
        }
        Assert.That(job.IsDown, "it went right through them");
        job.Acting = 0;
        Assert.That(job.IsDown, Is.False);
    }

    /// <summary>The model used to shove people out from under it, which is Unity's side of this. Here, whoever stays under it is dead.</summary>
    [TestCase(0, true), TestCase(0.4f, true), TestCase(0.7f, false)]
    public void APianoKillsWhoeverIsStillUnderIt(float off, bool dies)
    {
        var tile = new Tile(5, 5);
        var job = new BreakIn(TwoRooms(h => h.Hangings.Add(new Hanging(HangingKind.Piano, tile, 0)))) { StartHour = 2 };
        job.States[job.Id(EntityKind.Hanging, 0)].State = 1;
        for (float t = 0; t < 2 && !job.Over; t += Step) job.MoveRobber(tile.Center + new Vector3(0, 0, off), 0, 0, 0, Step);
        Assert.That(job.StateOf(EntityKind.Hanging, 0), Is.EqualTo(2));
        Assert.That(job.CauseOfDeath, dies ? Is.EqualTo("Hit by a piano") : Is.Null.Or.Empty);
    }

    [Test]
    public void APianoPressesWhoeverIsUnderItFlat()
    {
        var tile = new Tile(5, 5);
        var job = new BreakIn(TwoRooms(h => h.Hangings.Add(new Hanging(HangingKind.Piano, tile, 0)))) { StartHour = 2 };
        float Left() => job.LeftOf(job.States[job.Me.Id], job.States);
        job.MoveRobber(tile.Center, 0, 0, 0, Step);
        Assert.That(Left(), Is.EqualTo(1), "it's still up there");
        job.States[job.Id(EntityKind.Hanging, 0)].State = 1;
        float last = 1;
        for (float t = 0; t < 2 && !job.Over; t += Step)
        {
            job.MoveRobber(tile.Center, 0, 0, 0, Step);
            if (job.Over) break;
            Assert.That(Left(), Is.LessThanOrEqualTo(last));
            last = Left();
        }
        Assert.That(job.CauseOfDeath, Is.EqualTo("Hit by a piano"));
        Assert.That(last, Is.LessThan(0.15f));
    }

    [TestCase(0, 0.9f), TestCase(8192, 0.1f)] // on their feet a bit away from it, and flat on the floor under it with room to spare
    public void APianoOnlyPressesWhatItReaches(int flags, float off)
    {
        var tile = new Tile(5, 5);
        var job = new BreakIn(TwoRooms(h => h.Hangings.Add(new Hanging(HangingKind.Piano, tile, 0)))) { StartHour = 2 };
        int piano = job.Id(EntityKind.Hanging, 0);
        (job.States[piano].State, job.States[piano].Pitch) = (1, 0.7f);
        var who = new EntityState { Position = tile.Center + new Vector3(0, 0, off), State = flags };
        Assert.That(job.LeftOf(who, job.States), Is.EqualTo(1));
        who = new EntityState { Position = tile.Center };
        Assert.That(job.LeftOf(who, job.States), Is.LessThan(0.8f));
        Assert.That(job.LeftOf(who, job.States, _ => 0.9f), Is.LessThan(job.LeftOf(who, job.States)), "a game that's further along");
    }

    [Test]
    public void ADogFinishesOneTreatBeforeTheNext()
    {
        var job = new BreakIn(TwoRooms(h => Catalog.Find(Dogs.Bed).Place(h, new Vector3(5, 0, 12), 0))) { StartHour = 12, PoliceTake = 300 };
        Assert.That(job.HasDog);
        Toolbelt.Read($"food_chips_bag 1,{Toolbelt.Steak} 1", job.Tools);
        var at = new Vector3(7, 0, 11);
        Stay(job, at, 0.2f);
        Assert.That(job.TryThrowSteak(new Vector3(6, 0, 11.5f), "food_chips_bag"));
        Stay(job, Elsewhere, 20, until: () => job.DogThinks == BreakIn.DogMind.Eat);
        Assert.That(job.DogThinks, Is.EqualTo(BreakIn.DogMind.Eat));
        Stay(job, at, 0.05f);
        Assert.That(job.TryThrowSteak(new Vector3(6, 0, 11.5f)), Is.False);
        Assert.That(Toolbelt.Count(job.Tools, Toolbelt.Steak), Is.EqualTo(1), "and it isn't wasted");
        Stay(job, Elsewhere, 60, until: () => job.DogThinks != BreakIn.DogMind.Eat);
        Assert.That(job.DogThinks, Is.Not.EqualTo(BreakIn.DogMind.Drugged), "chips don't");
    }

    [Test]
    public void TheBurglarsGameHearsAboutAllFour()
    {
        var theirs = new BreakIn(TwoRooms()) { StartHour = 2 };
        theirs.HearAlarm(0, 3);
        for (int i = 0; i < BreakIn.MostCalled; i++) theirs.HearCop(i, BreakIn.CopMind.Search, new EntityState { Position = new Vector3(5 + i, 0, 5), State = (int)CopMode.Walking }, new Vector3(7, 0, 12));
        Assert.That(theirs.CopsSent, Is.EqualTo(BreakIn.MostCalled));
        for (float t = 0; t < 2; t += Step) theirs.MoveRobber(Elsewhere, 0, 0, 0, Step);
        Assert.That(theirs.CopGoal.Take(BreakIn.MostCalled).All(g => g == new Vector3(7, 0, 12)), "they go where the server says");
        theirs.HearSaid(1, CopLine.Van);
        Assert.That(theirs.Said.line, Is.EqualTo(CopLine.Van));
        for (int i = 0; i < BreakIn.MostCalled; i++) theirs.HearCop(i, BreakIn.CopMind.Gone, theirs.Cops[i], default);
        Assert.That(theirs.PoliceGaveUp);
    }

    [Test]
    public void TheServerSaysWhatTheySayAndTakesAShove()
    {
        var referee = new Referee(TwoRooms(), false, 2, "", 300);
        var job = referee.Job;
        job.HearAlarm(0, 3);
        var said = new List<string>();
        var at = new Vector3(7.5f, 0, 0); // on their front lawn
        referee.StartAt(at, 0);
        void Send(string line) => said.AddRange(referee.Hear(line, 5).Split('\n'));
        for (float t = 0; t < 60 && !job.CopHasHold && !job.Over; t += Step)
            Send(FormattableString.Invariant($"move {Step} {at.X} {at.Y} {at.Z} 0 0 {(int)RobberFlags.Light}"));
        Assert.That(said.Any(l => l.StartsWith("cop 1 ")));
        Assert.That(job.CopHasHold, "they're out front with a light on");
        Send("shovecop");
        Assert.That(job.Me.ShovedCops, Is.EqualTo(1));
        Send(FormattableString.Invariant($"move {Step} {at.X} {at.Y} {at.Z} 0 0 0"));
        Assert.That(said.Any(l => l.StartsWith("csay ")));
    }

    /// <summary>A house of two rooms with this in the doorway between them, and that much more behind it.</summary>
    static HouseLayout Behind(params Tile[] pits) => TwoRooms(h =>
    {
        foreach (var pit in pits)
        {
            h.Floors.Remove(pit);
            h.Pits.Add(pit);
        }
    });

    [Test]
    public void APitInADoorwayDoesntKeepThemOut()
    {
        var job = Called(Behind(InTheWay));
        Stay(job, new Vector3(4.5f, 0, 13.5f), 200, RobberFlags.Light);
        Assert.That((job.Outcome, job.CauseOfDeath), Is.EqualTo((Outcome.Busted, BreakIn.Cuffed)), "one tile's a jump");
    }

    [Test]
    public void TwoPitsInARowDoAndTheyStandStillInsteadOfDithering()
    {
        var job = Called(Behind(InTheWay, new Tile(7, 10), new Tile(6, 9), new Tile(8, 9)));
        var at = new Vector3(7.5f, 0, 13);
        Stay(job, at, 60, RobberFlags.Light);
        Assert.That(job.Over, Is.False, "nobody jumps two");
        int changes = 0;
        var was = job.CopThinks.ToArray();
        for (float t = 0; t < 10; t += Step)
        {
            job.MoveRobber(at, 0, 0, RobberFlags.Light, Step);
            changes += Enumerable.Range(0, job.CopsSent).Count(c => job.CopThinks[c] != was[c]);
            was = job.CopThinks.ToArray();
        }
        Assert.That(job.CopsOnTo, "they can see them over there");
        Assert.That(changes, Is.LessThan(5));
    }

    /// <summary>Everywhere in every house that the burglar could stand has to be somewhere the police could get to, or it's a place nobody's ever caught.</summary>
    [Test]
    public void TheyCanGetToEveryRoomOfEveryHouse()
    {
        foreach (var make in StandIns.All)
        {
            var house = make();
            house.Settle();
            house.Dog = null;
            var job = Called(house, seed: 3);
            var inside = house.Floors.Where(t => house.IsInside(t.Center)).ToList();
            var been = new HashSet<int>();
            for (float t = 0; t < 240 && !job.PoliceGaveUp; t += Step)
            {
                job.MoveRobber(Elsewhere, 0, 0, 0, Step);
                for (int c = 0; c < job.CopsSent; c++)
                    if (job.IsCopOut(c) && house.IsInside(job.Cops[c].Position)) been.Add(HouseLayout.StoryOf(job.Cops[c].Position.Y));
            }
            Assert.That(job.PoliceGaveUp, make.Method.Name);
            if (inside.Max(t => t.Y) == 1) Assert.That(been, Does.Contain(1), make.Method.Name + " upstairs");
        }
    }

    [Test]
    public void TwoOfThemAfterOneBurglarArentOnTheSameSpot()
    {
        var job = Called(TwoRooms(), 12);
        float both = 0, same = 0;
        // Back and forth in the big room, too quick to get a hand on for long.
        for (float t = 0; t < 60 && !job.Over; t += Step)
        {
            float x = MathF.Abs(t * 5 % 12 - 6) + 4;
            job.MoveRobber(new Vector3(x, 0, 13.5f), 0, 0, 0, Step);
            if (job.CopThinks.Take(2).Any(m => m != BreakIn.CopMind.Chase) || !House(job, 0) || !House(job, 1)) continue;
            both += Step;
            if ((job.Cops[0].Position - job.Cops[1].Position).Length() < 0.2f) same += Step;
        }
        TestContext.Out.WriteLine($"{both} s both after them, {same} s in one place");
        Assert.That(both, Is.GreaterThan(1));
        Assert.That(same, Is.LessThan(both * 0.15f));

        static bool House(BreakIn job, int cop) => job.House.IsInside(job.Cops[cop].Position);
    }

    [Test]
    public void ShovingACopCostsMore()
    {
        Assert.That(Shop.BustFine(1000, 1, 0, false, true), Is.EqualTo(Shop.BustFine(1000, 1, 0, false) + Shop.ShoveFine));
        Assert.That(Shop.BustFine(0, 0, 0, true, true), Is.EqualTo(Shop.Fine + Shop.ShoveFine), "the first time, too");
    }
}
