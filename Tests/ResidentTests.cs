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
    static bool Run(BreakIn job, Vector3 at, float seconds, Func<bool> until = null, float speed = 0, RobberFlags flags = 0)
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
    public void TwoInFiveAreInAtNightAndOneInFiveInTheDaytime()
    {
        int In(float hour, int day = 9) => Enumerable.Range(0, 2000).Count(l => Residents.IsHome(l, day, hour));
        Assert.That(In(22), Is.InRange(720, 880));
        Assert.That(In(12), Is.InRange(320, 480));
        foreach (int lot in Lots) Assert.That(Residents.IsHome(lot, 9, 23.9f), Is.EqualTo(Residents.IsHome(lot, 10, 0.1f)), "nobody comes or goes at midnight");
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
