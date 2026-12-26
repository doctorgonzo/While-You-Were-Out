using System;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;
using WhileYouWereOut.Server;

namespace WhileYouWereOut.Tests;

/// <summary>Cutting the alarm's wire: where its box is, how the gamble goes, and what the dearer alarm does about it. (0.8.11)</summary>
public sealed class AlarmWireTests
{
    static readonly HouseLayout[] Alarmed = Enumerable.Range(0, 60).Where(l => Business.On(l) == null).Select(l => StandIns.For(l)).Where(h => h.HasAlarmPanel).ToArray();

    static readonly string Cut = $"cut {(int)EntityKind.AlarmWire} 0";

    static HouseLayout House(bool monitored = false)
    {
        var house = DemoHouse.Create();
        (house.Proved, house.AlarmWatched) = (true, monitored);
        return house;
    }

    static Vector3 Feet(HouseLayout house, float off = 0.6f)
    {
        var (at, yaw) = house.AlarmBox()!.Value;
        return new Vector3(at.X, 0, at.Z) + HouseLayout.Facing(yaw) * off;
    }

    static BreakIn AtTheBox(HouseLayout house, float luck, float take = 60)
    {
        var job = new BreakIn(house) { StartHour = 2, PoliceTake = take, WireLuck = () => luck };
        job.Tools[Toolbelt.Cutters] = 1;
        Stand(job, Feet(house), 0.1f);
        return job;
    }

    static void Stand(BreakIn job, Vector3 at, float seconds)
    {
        job.States[job.Me.Id].Position = at;
        for (float t = 0; t < seconds && !job.Over; t += 0.05f) job.MoveRobber(at, 0, 0, RobberFlags.Cutters, 0.05f);
    }

    static void SetOffTheAlarm(BreakIn job) =>
        typeof(BreakIn).GetMethod("Trip", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(job, null);

    [Test]
    public void OnlyAHouseWithAnAlarmHasTheBoxAndItsAwayFromThePhones()
    {
        Assert.That(Alarmed, Is.Not.Empty);
        foreach (var house in Alarmed.Append(House()))
        {
            var box = house.AlarmBox();
            Assert.That(box, Is.Not.Null);
            Assert.That(Outside.Of(house).AlarmBox(), Is.EqualTo(box), "from outside");
            Assert.That(HouseFile.Read(HouseFile.Write(Outside.Of(house))).AlarmBox(), Is.EqualTo(box), "from what everybody's game is sent");
            Assert.That((box!.Value.at - house.PhoneBox()!.Value.at).Length(), Is.GreaterThan(1.2f));
            Assert.That(house.IsInside(Feet(house)), Is.False);
            var job = AtTheBox(house, 1);
            Assert.That(job.CanCut(EntityKind.AlarmWire, 0), "can't get at it");
            Assert.That(job.Entities[^(1 + BreakIn.MostPeople - BreakIn.MostRobbers)].Kind, Is.EqualTo(EntityKind.AlarmWire), "it goes last but for the customers, so old tapes keep their numbers");
            var phones = house.PhoneBox();
            house.HasAlarmPanel = false;
            Assert.That((house.AlarmBox(), house.PhoneBox()), Is.EqualTo((((Vector3, float)?)null, phones)));
            house.HasAlarmPanel = true;
        }
    }

    /// <summary>A patrol car picked to beat the alarm's police goes by whoever did call, once the alarm's been stopped in time.</summary>
    [Test]
    public void StoppingTheAlarmPicksThePatrolCarAgain()
    {
        var began = new DateTime(2026, 1, 5, 3, 0, 0, DateTimeKind.Utc);
        const float take = 100;
        int again = 0;
        for (int ago = 0; ago < 200; ago += 10)
        {
            var house = House();
            var job = new BreakIn(house) { StartHour = 2, PoliceTake = take, WireLuck = () => 1, StartedAt = began };
            job.PutOnBeat(5, new Patrols(Road.PerSquare) { Fixed = (PatrolKind.Car, began.AddSeconds(-ago)) });
            job.Tools[Toolbelt.Cutters] = 1;
            var gone = new System.Collections.Generic.List<float>();
            job.PulledOff = _ => gone.Add(job.Time);
            Stand(job, Feet(house), 0.1f);
            SetOffTheAlarm(job);
            Stand(job, Feet(house), 3);
            job.OtherCalled(1);
            float called = job.Time;
            Stand(job, Feet(house), 2);
            if (job.HasCalled || job.Answering is not { } first) continue;
            Assert.That(job.TryCut(EntityKind.AlarmWire, 0));
            float cut = job.Time;
            Stand(job, Feet(house), 0.1f);
            if (job.Answering is { } second)
            {
                again++;
                Assert.That(second.Leaves, Is.EqualTo(cut + BreakIn.Reacts).Within(0.2f), "they're told where to go again");
                Assert.That(job.PoliceAt, Is.LessThan(called + take));
            }
            else Assert.That(job.PoliceAt, Is.EqualTo(called + take).Within(0.1f), "the station's");
            Stand(job, Feet(house), BreakIn.Reacts + 1);
            Assert.That(gone.Count, Is.EqualTo(job.Answering == null ? 0 : 1), "nobody leaves their round for nothing");
        }
        Assert.That(again, Is.GreaterThan(0));
    }

    [Test]
    public void AfterThatTheAlarmCantCallAnybody()
    {
        var job = AtTheBox(House(), 1);
        Assert.That(job.TryCut(EntityKind.AlarmWire, 0));
        Assert.That((job.WireCut, job.LineCut, job.Powered), Is.EqualTo((true, false, true)), "only the alarm");
        SetOffTheAlarm(job);
        Assert.That((job.AlarmAt, job.PoliceAt), Is.EqualTo((-1f, float.MaxValue)));
        var whole = AtTheBox(House(), 1);
        SetOffTheAlarm(whole);
        Assert.That(whole.AlarmAt, Is.GreaterThanOrEqualTo(0), "it works till then");
    }

    [Test]
    public void ItsACoinFlipAndTheyComeQuietly()
    {
        var job = AtTheBox(House(), 0.49f);
        job.TryCut(EntityKind.AlarmWire, 0);
        Assert.That((job.PoliceAt - job.Time, job.QuietPolice), Is.EqualTo((60f, true)));
        var lucky = AtTheBox(House(), 0.5f);
        lucky.TryCut(EntityKind.AlarmWire, 0);
        Assert.That(lucky.PoliceAt, Is.EqualTo(float.MaxValue));
    }

    [Test]
    public void AMonitoredOneAlwaysCalls()
    {
        var job = AtTheBox(House(monitored: true), 1);
        job.TryCut(EntityKind.AlarmWire, 0);
        Assert.That((job.PoliceAt - job.Time, job.QuietPolice), Is.EqualTo((60f, true)));
    }

    [Test]
    public void CuttingItRightAfterTheAlarmStopsThatCallButNotALateOne()
    {
        var job = AtTheBox(House(), 1);
        SetOffTheAlarm(job);
        job.TryCut(EntityKind.AlarmWire, 0);
        Assert.That((job.AlarmAt, job.PoliceAt), Is.EqualTo((-1f, float.MaxValue)), "it hadn't called yet");

        var late = AtTheBox(House(), 1);
        SetOffTheAlarm(late);
        float at = late.PoliceAt;
        Stand(late, Feet(late.House), Police.CallDelay + 1);
        late.TryCut(EntityKind.AlarmWire, 0);
        Assert.That((late.PoliceAt, late.QuietPolice), Is.EqualTo((at, false)), "they're on their way, siren and all");
    }

    static string Move(Vector3 at, float dt) => FormattableString.Invariant($"move {dt} {at.X} {at.Y} {at.Z} 0 0 {(int)RobberFlags.Cutters}\n");

    static Referee Watching(HouseLayout house, float luck)
    {
        var referee = new Referee(house, false, 2, "wire_cutters 1", 60, true); // they've cased it
        referee.Job.WireLuck = () => luck;
        referee.StartAt(Feet(house), 0);
        return referee;
    }

    [Test]
    public void ItTakesFifteenSecondsHoweverFastTheirGameSaysItWas()
    {
        var referee = Watching(House(), 1);
        var at = Feet(referee.Job.House);
        for (int i = 0; i < 100; i++) referee.Hear(Move(at, 0.1f), 0.1f);
        referee.Hear(Cut + "\n", 0);
        Assert.That(referee.Job.WireCut, Is.False, "after ten");
        for (int i = 0; i < 52; i++) referee.Hear(Move(at, 0.1f), 0.1f);
        referee.Hear(Cut + "\n", 0);
        Assert.That(referee.Job.WireCut, "after fifteen");
    }

    [Test]
    public void NothingTheirGameHearsSaysHowItWentTillTheyreNearlyThere()
    {
        string Told(float luck, out string late)
        {
            var referee = Watching(House(), luck);
            var at = Feet(referee.Job.House);
            string early = "";
            late = "";
            for (int i = 0; i < 152; i++) early += referee.Hear(Move(at, 0.1f), 0.1f);
            early += referee.Hear(Cut + "\n", 0);
            Assert.That(referee.Job.WireCut);
            while (referee.Job.Time < 15.2f + 60 - Police.SirensFor - 1) early += referee.Hear(Move(at, 0.1f), 0.1f);
            for (int i = 0; i < 30; i++) late += referee.Hear(Move(at, 0.1f), 0.1f);
            return early;
        }
        string lucky = Told(1, out string after), not = Told(0, out string then);
        Assert.That(not, Is.EqualTo(lucky), "it gave away how it went");
        Assert.That(after, Does.Not.Contain("alarm"));
        Assert.That(then, Does.Contain("alarm -1 ").And.Contain(" quiet"));
    }

    [Test]
    public void YouCanTellAMonitoredOneFromOutsideAndItCostsThreeHundredMore()
    {
        var (plain, dear) = (House(), House(monitored: true));
        Assert.That((Outside.Of(plain).IsMonitored, Outside.Of(dear).IsMonitored), Is.EqualTo((false, true)));
        Assert.That(new Casing(plain).Subjects.Any(s => s.Name == "alarm box"));
        Assert.That(new Casing(dear).Subjects.Any(s => s.Name == "monitored alarm box"));
        int Cost(HouseLayout h) => Shop.Count(h).Sum(c => c.Value * Shop.PriceOf(c.Key));
        Assert.That(Cost(dear) - Cost(plain), Is.EqualTo(300));
        Assert.That(HouseFile.Read(HouseFile.Write(dear)).IsMonitored);

        dear.HasAlarmPanel = false;
        dear.AlarmBoxSeen = true; // what a made-up house might say
        HouseRules.Tidy(dear);
        Assert.That((dear.IsMonitored, dear.AlarmBox()), Is.EqualTo((false, ((Vector3, float)?)null)));
    }

    [Test]
    public void ItStaysDeadTillTheOwnerFixesItFromTheYard()
    {
        using var server = new TestServer();
        var (owner, burglar) = (server.Join("Owner"), server.Join("Burglar"));
        var house = House();
        owner.MoveIn(HouseFile.Write(house));
        server.Sql("UPDATE money SET belt = 'wire_cutters 1', insured_until = 0 WHERE account = $0", burglar.Id);
        var body = burglar.Rob(owner);
        var at = Feet(house);
        Assert.That(body.Walk(at.X, -4.5f) && body.Walk(at.X, at.Z), $"couldn't get to the box at {at}");
        body.Stay(17);
        body.Send(Cut);
        burglar.Need("DELETE", body.Path);

        string key = Leftovers.KeyOf(EntityKind.AlarmWire, new EntityState { Position = house.AlarmBox()!.Value.at });
        string Damage() => owner.Need("POST", "/home", new { home = true }).GetProperty("damage").GetString()!;
        Assert.That(Damage(), Does.Contain(key));
        owner.Need("POST", "/home", new { home = false });
        var (yard, _) = Road.Lot(owner.Lot);
        PhoneTests.Phone(owner, "foot", yard.X, yard.Y);
        Assert.That(owner.Need("POST", "/repair", new { key }).GetProperty("cost").GetInt32(), Is.EqualTo(30));
        Assert.That(Damage(), Does.Not.Contain(key));
    }
}
