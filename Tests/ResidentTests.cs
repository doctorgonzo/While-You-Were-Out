using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Whoever lives in the houses that aren't a player's, and what they do about a burglar.</summary>
public sealed class ResidentTests
{
    const float Dt = 0.05f;
    static readonly int[] Lots = Enumerable.Range(0, 60).Where(l => Business.On(l) == null).ToArray();

    static BreakIn Job(HouseLayout house, float hour, Temper temper)
    {
        var job = new BreakIn(house) { StartHour = hour, PoliceTake = 100 };
        job.MoveIn(temper);
        Assert.That(job.HasResident);
        return job;
    }

    /// <summary>Stands there, or walks, for this long, or until something happens. They're put back every step, so nothing trips them up.</summary>
    internal static bool Run(BreakIn job, Vector3 at, float seconds, Func<bool> until = null, float speed = 0, RobberFlags flags = 0)
    {
        job.States[job.Me.Id].Position = at;
        for (float t = 0; t < seconds && !job.Over; t += Dt)
        {
            if (until?.Invoke() == true) return true;
            var to = at + new Vector3((int)(t / Dt) % 2 * speed * Dt, 0, 0);
            job.MoveRobber(to, 0, 0, flags, Dt);
        }
        return until?.Invoke() == true;
    }

    static readonly Vector3 Curb = new(8, 0, -6);

    [Test]
    public void MostAreInAtNightAndAFewInTheDaytime()
    {
        int In(float hour, int day = 9) => Enumerable.Range(0, 2000).Count(l => Residents.IsHome(l, day, hour));
        Assert.That(In(22), Is.InRange(840, 1240));
        // One in five haven't gone anywhere for the day. Some of those are only out front, or at the shop. (Errands)
        Assert.That(Enumerable.Range(0, 2000).Count(l => Lives.OutNow(l, Lives.Clock(9, 12)) is null or { What: not Errand.None }), Is.InRange(320, 520));
        Assert.That(In(12), Is.InRange(260, 520));
        foreach (int lot in Lots) Assert.That(Residents.IsHome(lot, 9, 23.9999f), Is.EqualTo(Residents.IsHome(lot, 10, 0)), "a day ending doesn't move anybody");
        Assert.That(Enumerable.Range(0, 30).Select(d => Residents.IsHome(3, d, 22)).Distinct().Count(), Is.EqualTo(2), "it's not the same every night");
        var tempers = Enumerable.Range(0, 1000).GroupBy(Residents.TemperOf).ToDictionary(g => g.Key, g => g.Count());
        Assert.That(tempers[Temper.Calls], Is.InRange(540, 660));
        Assert.That(tempers[Temper.Fights], Is.InRange(140, 260));
    }

    [Test]
    public void TheyKeepToTheFloorInEveryHouseOfOurs()
    {
        foreach (int lot in Lots)
        {
            var house = StandIns.For(lot);
            var home = AtHome.Of(house);
            Assert.That(home, Is.Not.Null, $"lot {lot}");
            var before = home.At(8);
            for (float s = 0; s < home.Around; s += 0.5f)
            {
                var now = home.At(8 + s / TownClock.DaySeconds * 24);
                Assert.That(house.IsInside(now.Position + Vector3.UnitY * 0.1f), $"lot {lot} at {now.Position}");
                Assert.That(house.Pits.Concat(house.Trapdoors).Any(p => p.Contains(now.Position) && Math.Abs(p.Center.Y - now.Position.Y) < 0.1f), Is.False, $"lot {lot} walks over a hole at {now.Position}");
            }
            Assert.That(BreakIn.IsAsleep(home.At(2)), Is.EqualTo(house.Furniture.Any(f => f.Id == "bed")));
            Assert.That(BreakIn.IsAsleep(before), Is.False);
        }
    }

    static HouseLayout WithABed() => StandIns.For(Lots.First(l => StandIns.For(l) is var h && h.Furniture.Any(f => f.Id == "bed") && h.Stairs.Count == 0));

    [Test]
    public void NobodyWakesForSomebodyCreepingButARacketWakesThem()
    {
        var house = WithABed();
        var quiet = Job(house, 2, Temper.Calls);
        Assert.That(quiet.ResidentAsleep);
        var near = quiet.Other.Position + new Vector3(1.6f, -0.5f, 0);
        Run(quiet, near, 10, () => !quiet.ResidentAsleep, 1, RobberFlags.Crouched);
        Assert.That((quiet.ResidentAsleep, quiet.Spotted), Is.EqualTo((true, false)));

        var loud = Job(house, 2, Temper.Calls);
        Assert.That(Run(loud, loud.Other.Position + new Vector3(1.6f, -0.5f, 0), 3, () => !loud.ResidentAsleep, 5), "running past the bed");
        Assert.That(loud.IsOtherDown, Is.False, "and they get up");
    }

    [Test]
    public void ItsAllClearAndTheyGoBackToBed()
    {
        var job = Job(WithABed(), 2, Temper.Calls);
        Assert.That(job.ResidentPhone(), Is.False, "it's ringing");
        Assert.That(job.ResidentAsleep, Is.False);
        Assert.That(Run(job, Curb, 60, () => job.ResidentAsleep), "they never went back");
    }

    [Test]
    public void TheyGoToTheRingingPhoneAndAwayAgain()
    {
        int tried = 0;
        foreach (int lot in Lots.Take(14))
        {
            var job = Job(StandIns.For(lot), 12, Temper.Calls);
            bool there = Run(job, Curb, Phones.RingsFor, () => job.ResidentPhone() == true);
            Assert.That(there, $"lot {lot} never got to the phone");
            Run(job, Curb, 3);
            Assert.That(job.ResidentPhone(), Is.Not.Null);
            tried++;
        }
        Assert.That(tried, Is.EqualTo(14));
    }

    [Test]
    public void TheyDontMindTheDogBarkingAtThePhone()
    {
        var house = WithABed();
        Catalog.Find(Dogs.House).Place(house, new Vector3(-1, 0, -1), 0);
        house.Settle();
        var job = Job(house, 2, Temper.Calls);
        Run(job, Curb, 0.1f);
        bool barked = false;
        Run(job, new Vector3(-60, 0, -60), 12, () =>
        {
            job.PhoneRings();
            barked |= job.DogIs == DogMode.Barking;
            return false;
        });
        Assert.That((barked, job.ResidentAsleep, job.ResidentKnows), Is.EqualTo((true, true, false)), "it's the phone that wakes them, not the dog");
    }

    /// <summary>Right in front of them, with the lights on.</summary>
    static void GetSeen(BreakIn job)
    {
        for (int i = 0; i < 400 && !job.ResidentKnows; i++) Run(job, job.Other.Position + HouseLayout.Facing(job.Other.Yaw) * 0.6f, Dt * 2);
        Assert.That(job.ResidentKnows, "they never noticed");
    }

    [Test]
    public void MostOfThemCall()
    {
        foreach (int lot in Lots.Take(14))
        {
            var job = Job(StandIns.For(lot), 12, Temper.Calls);
            GetSeen(job);
            Assert.That(job.Spotted);
            Assert.That(Run(job, Curb, 25, () => job.HasCalled), $"lot {lot} never called");
            Assert.That(job.PoliceAt - job.Time, Is.InRange(95, 100));
        }
    }

    [Test]
    public void WithNoPhoneTheyRunNextDoorWhichTakesLonger()
    {
        foreach (int lot in Lots.Take(14))
        {
            var house = StandIns.For(lot);
            house.Loot.RemoveAll(l => Catalog.IsPhone(l.Id));
            var job = Job(house, 12, Temper.Calls);
            GetSeen(job);
            Assert.That(Run(job, Curb, 30, () => !job.OtherIn), $"lot {lot} never got out");
            Assert.That(job.HasCalled, Is.False);
            Assert.That(Run(job, Curb, 14, () => job.HasCalled), "the neighbor never called");
        }
    }

    [Test]
    public void APhoneTheyCannotGetToIsNoPhone()
    {
        foreach (int lot in Lots.Where(l => StandIns.For(l).Stairs.Count == 0).Take(8))
        {
            var house = StandIns.For(lot);
            foreach (var phone in house.Loot.Where(l => Catalog.IsPhone(l.Id))) phone.Position += Vector3.UnitY * HouseLayout.StoryHeight; // there's no way up
            var job = Job(house, 12, Temper.Calls);
            GetSeen(job);
            Assert.That(Run(job, Curb, 40, () => !job.OtherIn), $"lot {lot} never got out");
            Assert.That(job.HasCalled, Is.False, $"lot {lot} called from the floor below");
        }
    }

    [Test]
    public void SomeHideAndNobodyHearsAboutIt()
    {
        var job = Job(StandIns.For(Lots[0]), 12, Temper.Hides);
        GetSeen(job);
        Run(job, Curb, 60);
        Assert.That((job.HasCalled, job.OtherIn), Is.EqualTo((false, true)));
        Assert.That(((RobberFlags)job.Other.State & RobberFlags.Crouched) != 0, "keeping down");
    }

    [Test]
    public void AFewGrabYouUntilYouShoveThemAndThenTheyCall()
    {
        var job = Job(StandIns.For(Lots[0]), 12, Temper.Fights);
        GetSeen(job);
        var at = job.States[job.Me.Id].Position;
        Assert.That(Run(job, at, 10, () => job.Grabbed), "they never grabbed anybody");
        Assert.That(Run(job, at, 4, () => job.CanShove));
        Assert.That(job.TryShove());
        Assert.That((job.Grabbed, job.IsOtherDown), Is.EqualTo((false, true)));
        Assert.That(Run(job, Curb, 40, () => job.HasCalled), "once is enough, so they call");
        Assert.That(job.Grabbed, Is.False);
    }

    [Test]
    public void TheBurglarsGameHearsAboutThemLikeAnyOwner()
    {
        var referee = new Referee(StandIns.For(Lots[0]), false, 12, policeTake: 100);
        referee.Job.MoveIn(Temper.Calls);
        string told = "";
        for (int i = 0; i < 20; i++) told += referee.Hear(FormattableString.Invariant($"move 0.05 {referee.Job.States[0].Position.X} 0 {referee.Job.States[0].Position.Z} 0 0 0"), 0.05f);
        Assert.That(told, Does.Contain("owner "));
        Assert.That(told, Does.Not.Contain("owner gone"));
    }

    [Test]
    public void TheyDropEverythingInYourHandsWhenTheyGrabYou()
    {
        static int Small(HouseLayout h) => h.Loot.FindIndex(l => l.Size == LootSize.Small && !l.InVault && l.Inside == null && !Catalog.IsPhone(l.Id));
        var house = Lots.Select(StandIns.For).First(h => Small(h) >= 0);
        var referee = new Referee(house, false, 12, policeTake: 100);
        var job = referee.Job;
        job.MoveIn(Temper.Fights);
        int loot = Small(job.House);
        job.States[job.Id(EntityKind.Loot, loot)].State = LootState.Pocketed;
        GetSeen(job);
        var at = job.States[job.Me.Id].Position;
        Assert.That(Run(job, at, 10, () => job.Grabbed));
        string told = referee.Hear(FormattableString.Invariant($"move 0.05 {at.X} {at.Y} {at.Z} 0 0 0"), 1);
        Assert.That(told, Does.Contain("grabbed 1").And.Contain("held -1").And.Contain($"their {(int)EntityKind.Loot} {loot} "), told);
        Assert.That(job.StateOf(EntityKind.Loot, loot), Is.EqualTo(LootState.Loose));
    }

    [Test]
    public void WhoeverFollowedYouOutGoesBackInOnceYouveGone([Values] bool policeComing)
    {
        int came = 0;
        float longest = 0;
        foreach (int lot in Lots)
        {
            var house = StandIns.For(lot);
            var job = Job(house, 14, Temper.Calls);
            Assert.That(job.ResidentOut, Is.False);
            if (!house.TryGetFrontDoor(out var door, out var outward)) continue;
            // Running up and down out front is enough to bring them out for a look.
            if (!Run(job, door.Center + outward * 2.2f, 30, () => job.ResidentOut && !job.ResidentKnows, speed: 6)) continue;
            came++;
            if (policeComing) job.HearAlarm(0, 400);
            job.Leave(0);
            Assert.That(job.StillGoing, $"lot {lot} stopped with them out in the yard");
            bool called = job.HasCalled;
            float took = 0;
            for (var was = job.Other.Position; job.ResidentOut && took < 60; took += 0.1f)
            {
                job.Idle(0.1f);
                Assert.That(Vector3.Distance(job.Other.Position, was), Is.LessThan(0.5f), "no jumps");
                was = job.Other.Position;
            }
            Assert.That((job.ResidentOut, job.OtherIn), Is.EqualTo((false, true)), $"lot {lot} never got back in from {job.Other.Position}");
            Assert.That((job.HasCalled, job.StillGoing), Is.EqualTo((called, policeComing)), "and nobody's called about it");
            longest = Math.Max(longest, took);
        }
        TestContext.Out.WriteLine($"{came} came out, and the longest took {longest:0.0} s to go back in");
        Assert.That(came, Is.GreaterThan(20));
    }

    [Test]
    public void TheyGetBackInFromAnywhereInTheYard()
    {
        var stuck = new List<string>();
        int tried = 0;
        float longest = 0;
        foreach (int lot in Lots)
            foreach (var from in new[] { new Vector3(-1.5f, 0, 8), new Vector3(17.5f, 0, 8), new Vector3(8, 0, 17.5f), new Vector3(8, 0, -2) })
            {
                var job = Job(StandIns.For(lot), 14, Temper.Fights);
                job.States[job.OtherId] = new EntityState { Position = from };
                if (!job.ResidentOut) continue;
                tried++;
                job.Leave(0);
                float took = 0;
                for (; job.ResidentOut && took < 60; took += 0.1f) job.Idle(0.1f);
                if (job.ResidentOut) stuck.Add($"lot {lot} from {from}, got to {job.Other.Position}");
                else longest = Math.Max(longest, took);
            }
        TestContext.Out.WriteLine($"{tried} tried, and the longest took {longest:0.0} s");
        Assert.That(tried, Is.GreaterThan(150));
        Assert.That(stuck, Is.Empty, string.Join("\n", stuck));
    }

    static bool HasPhone(int lot) => StandIns.For(lot).Loot.Any(l => Catalog.IsPhone(l.Id));

    [Test]
    public void TheyGetToThePhoneBeforeItStopsRinging()
    {
        float longest = 0;
        int phones = 0;
        foreach (int lot in Lots.Where(HasPhone))
        {
            phones++;
            var home = AtHome.Of(StandIns.For(lot));
            for (float hour = 0; hour < 24; hour += 0.13f)
            {
                Assert.That(home.Answers(hour), Is.Not.Null, $"lot {lot} can't get to the phone");
                longest = Math.Max(longest, home.Answers(hour).Value);
            }
        }
        TestContext.Out.WriteLine($"{phones} houses with a phone, {longest:0.0} s for the longest walk to one");
        Assert.That(phones, Is.GreaterThan(10));
        Assert.That(longest, Is.LessThan(Rules.Phones.RingsFor - 1));
    }

    [Test]
    public void FromTheStreetTheyWalkOverStayOnItAndGoBackToWhatTheyWereDoing()
    {
        foreach (int lot in Lots.Where(HasPhone).Take(16))
            foreach (float start in new[] { 2, 7.5f, 12.2f, 20.7f })
            {
                var home = AtHome.Of(StandIns.For(lot));
                var phone = new ResidentOnCall(home);
                float Hour(float t) => start + t / TownClock.DaySeconds * 24;
                var last = phone.Run(start, false, false, Dt);
                EntityState Step(float t, bool ringing, bool onIt)
                {
                    var now = phone.Run(Hour(t), ringing, onIt, Dt);
                    // Getting in and out of bed is one step.
                    if (BreakIn.IsAsleep(now) == BreakIn.IsAsleep(last)) Assert.That((now.Position - last.Position).Length(), Is.LessThan(1.8f * Dt + 0.11f), $"lot {lot} at {start} jumped, {t:0.0} s in");
                    return last = now;
                }
                float should = home.Answers(start).Value, at = 0;
                Vector3? before = null;
                for (; at < should + 0.3f; at += Dt)
                {
                    Step(at, true, false);
                    Assert.That(phone.Talking, Is.False, "nobody's put them through");
                    if (at < Rules.Phones.Notices - 0.1f) before ??= last.Position;
                    if (at < Rules.Phones.Notices - 0.1f) Assert.That(last.Position, Is.EqualTo(before), "it takes them a moment");
                }
                var spot = last.Position;
                Assert.That(StandIns.For(lot).Loot.Where(l => Catalog.IsPhone(l.Id)).Min(l => new Vector2(l.Position.X - spot.X, l.Position.Z - spot.Z).Length()), Is.LessThan(1.5f), $"lot {lot} at {start}: they aren't at it when the server says they've picked up");
                for (float end = at + 10; at < end; at += Dt) Assert.That((Step(at, false, true).Position, phone.Talking), Is.EqualTo((spot, true)), "they stay on it");
                Assert.That(((RobberFlags)last.State & RobberFlags.Light) != 0, Is.EqualTo(Residents.IsBedtime(start)), "they put a headlamp on at night");
                bool back = false;
                for (float end = at + 90; at < end && !back; at += Dt) back = Step(at, false, false).Position == home.At(Hour(at)).Position && last.State == home.At(Hour(at)).State;
                Assert.That((back, phone.Talking), Is.EqualTo((true, false)), $"lot {lot} at {start} never got back to it");

                // Somebody who turns up while they're on it finds them there.
                var late = new ResidentOnCall(home);
                Assert.That((late.Run(start, false, true, Dt).Position, late.Talking), Is.EqualTo((spot, true)));
            }
    }

    [Test]
    public void SomebodyBreakingInMidCallFindsThemOnIt()
    {
        int lot = Lots.First(HasPhone);
        var referee = new Referee(StandIns.For(lot), false, 2, policeTake: 100);
        var job = referee.Job;
        job.MoveIn(Temper.Calls);
        Assert.That((job.ResidentAsleep, job.ResidentIsOnPhone), Is.EqualTo((true, false)));
        job.ResidentWasOnPhone();
        Assert.That((job.ResidentAsleep, job.ResidentIsOnPhone), Is.EqualTo((false, true)));
        var spot = job.Other.Position;
        Run(job, Curb, 8, () => { Assert.That(job.ResidentPhone(), Is.True); return false; });
        Assert.That((job.Other.Position - spot).Length(), Is.LessThan(0.01f), "they stay on it");

        // A burglar who can see them sees that, and only while they can.
        string Told() => referee.Hear(FormattableString.Invariant($"move 0.05 {Curb.X} {Curb.Y} {Curb.Z} 0 0 0"), 1);
        job.ResidentPhone();
        Assert.That(Told(), Does.Not.Contain("onphone"), "not from out by the road");
        var by = Enumerable.Range(0, 16).Select(i => spot + new Vector3(MathF.Cos(i * MathF.PI / 8), 0, MathF.Sin(i * MathF.PI / 8)) * 2).First(p => job.House.IsInside(p) && !job.House.Furniture.Any(f => (f.Position - p).Length() < 0.6f) && Look(p).Contains("onphone 1"));
        Assert.That(by, Is.Not.EqualTo(default(Vector3)));
        string Look(Vector3 from)
        {
            job.ResidentPhone();
            job.States[job.Me.Id].Position = from;
            return referee.Hear(FormattableString.Invariant($"move 0.05 {from.X} {from.Y} {from.Z} {HouseLayout.YawOf(spot - from)} 0 0"), 1);
        }
        var game = new BreakIn(StandIns.For(lot));
        game.HearResidentPhone(true);
        Assert.That(game.ResidentIsOnPhone);
    }

    [Test]
    public void ACallKeepsThemOnThePhoneWhileSomebodyElseGoesIn()
    {
        using var server = new TestServer(null, "--testHour", "20", "--testResidents", "true");
        var (burglar, caller) = (server.Join("Burglar"), server.Join("Caller"));
        server.Sql("UPDATE houses SET lot = 90 WHERE account = $0", server.Join("Far away").Id);
        int home = Lots.First(l => l != burglar.Lot && l != caller.Lot && Residents.IsHome(l, (int)(DateTime.Now.Date - DateTime.UnixEpoch).TotalDays, 20));
        var job = burglar.Need("POST", $"/street/{home}/rob");
        string id = job.GetProperty("id").GetString();
        var start = StandIns.For(home).Start;
        caller.MoveIn(PhoneTests.House);
        PhoneTests.Home(caller);
        Assert.That(PhoneTests.Dial(caller, home), Is.EqualTo("ringing"));
        int number = 0;
        string heard = "";
        for (var until = DateTime.UtcNow.AddSeconds(20); DateTime.UtcNow < until && !heard.Contains("resident_hello"); System.Threading.Thread.Sleep(200))
        {
            string step = FormattableString.Invariant($"move 0.1 {start.X} {start.Y} {start.Z} 0 0 0");
            burglar.Need("POST", "/robbery/" + id, new { number = ++number, text = step + "\n" + step });
            heard = string.Join(" ", PhoneTests.Said(PhoneTests.Phone(caller)));
        }
        Assert.That(heard, Does.Contain("resident_hello"), "whoever lives there never got to the phone");
    }

    [Test]
    public void AServerPutsThemWhereTheStreetSays()
    {
        using var server = new TestServer(null, "--testHour", "20", "--testResidents", "true");
        var burglar = server.Join("Burglar");
        server.Sql("UPDATE houses SET lot = 90 WHERE account = $0", server.Join("Far away").Id);
        int home = Lots.First(l => l != burglar.Lot && Residents.IsHome(l, (int)(DateTime.Now.Date - DateTime.UnixEpoch).TotalDays, 20));
        var job = burglar.Need("POST", $"/street/{home}/rob");
        Assert.That(job.GetProperty("resident").GetString(), Is.EqualTo(Outfits.Resident(home)));
        var start = StandIns.For(home).Start;
        string id = job.GetProperty("id").GetString();
        string told = burglar.Need("POST", "/robbery/" + id, new { number = 1, text = FormattableString.Invariant($"move 0.05 {start.X} {start.Y} {start.Z} 0 0 0") }).GetProperty("reply").GetString();
        Assert.That(told, Does.Contain("owner "));
    }
}
