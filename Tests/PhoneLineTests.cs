using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;
using WhileYouWereOut.Server;

namespace WhileYouWereOut.Tests;

/// <summary>Cutting a house's phone line: where the box is, who hears about it, and what stops working. (0.8.11)</summary>
public sealed class PhoneLineTests
{
    static readonly int[] Lots = Enumerable.Range(0, 60).Where(l => Business.On(l) == null).ToArray();

    static Vector3 Feet(HouseLayout house, float off = 0.6f)
    {
        var (at, yaw) = house.PhoneBox()!.Value;
        return new Vector3(at.X, 0, at.Z) + HouseLayout.Facing(yaw) * off;
    }

    /// <summary>Somebody standing at the box with a pair of cutters.</summary>
    static BreakIn AtTheBox(HouseLayout house, float luck, float take = 60)
    {
        var job = new BreakIn(house) { StartHour = 2, PoliceTake = take, LineLuck = () => luck };
        job.Tools[Toolbelt.Cutters] = 1;
        Stand(job, Feet(house), 0.1f);
        return job;
    }

    static void Stand(BreakIn job, Vector3 at, float seconds)
    {
        job.States[job.Me.Id].Position = at;
        for (float t = 0; t < seconds && !job.Over; t += 0.05f) job.MoveRobber(at, 0, 0, RobberFlags.Cutters, 0.05f);
    }

    [Test]
    public void EveryHouseHasABoxYouCanGetToAndItsInTheSamePlaceFromTheStreet()
    {
        var houses = Lots.Select(l => ($"lot {l}", StandIns.For(l))).Concat(StandIns.Starters.Select(s => (s.Item1, s.Item3)));
        foreach (var (name, house) in houses)
        {
            Assert.That(house.PhoneBox(), Is.Not.Null, name);
            Assert.That(Outside.Of(house).PhoneBox(), Is.EqualTo(house.PhoneBox()), $"{name} from outside");
            Assert.That(HouseFile.Read(HouseFile.Write(house)).PhoneBox(), Is.EqualTo(house.PhoneBox()), $"{name} from its file");
            var job = AtTheBox(house, 1);
            Assert.That(house.IsInside(Feet(house)), Is.False, $"{name}'s is indoors");
            Assert.That(job.CanCut(EntityKind.PhoneLine, 0), $"can't get at {name}'s");
        }
        for (int lot = 0; lot < 60; lot++)
            if (Business.On(lot) is { } shop) Assert.That(shop.Layout().PhoneBox(), Is.Null, shop.Name);
    }

    [Test]
    public void ItTakesAPairOfCuttersAndNothingElseGoesOff()
    {
        var house = StandIns.For(Lots[0]);
        var job = AtTheBox(house, 1);
        job.Tools.Clear();
        Assert.That(job.TryCut(EntityKind.PhoneLine, 0), Is.False, "with what?");
        job.Tools[Toolbelt.Cutters] = 1;
        Assert.That(job.TryCut(EntityKind.PhoneLine, 0));
        Assert.That((job.LineCut, Toolbelt.Count(job.Tools, Toolbelt.Cutters)), Is.EqualTo((true, 0)));
        Assert.That((job.AlarmAt, job.PoliceAt, job.HasCalled), Is.EqualTo((-1f, float.MaxValue, false)), "nobody noticed");
        job.Tools[Toolbelt.Cutters] = 1;
        Assert.That(job.CanCut(EntityKind.PhoneLine, 0), Is.False, "once is enough");
    }

    [Test]
    public void OneTimeInThreeTheyComeQuietlyAndTakeTwiceAsLong()
    {
        var house = StandIns.For(Lots[0]);
        var job = AtTheBox(house, 0.3f);
        job.TryCut(EntityKind.PhoneLine, 0);
        Assert.That(job.PoliceAt - job.Time, Is.EqualTo(120).Within(0.1f));
        Assert.That((job.QuietPolice, job.AlarmAt), Is.EqualTo((true, -1f)));

        job.HearAlarm(job.Time, job.Time + 50); // and then something in there goes off
        Assert.That(job.QuietPolice, Is.False, "these ones come with a siren");

        var dice = new Random(4);
        int came = Enumerable.Range(0, 300).Count(_ =>
        {
            var j = AtTheBox(house, (float)dice.NextDouble());
            j.TryCut(EntityKind.PhoneLine, 0);
            return j.QuietPolice;
        });
        Assert.That(came, Is.InRange(75, 125));

        var late = AtTheBox(house, 0);
        late.HearAlarm(late.Time, late.Time + 30);
        late.TryCut(EntityKind.PhoneLine, 0);
        Assert.That((late.PoliceAt - late.Time, late.QuietPolice), Is.EqualTo((30f, false)), "it doesn't hold up the ones already coming");
    }

    static string Move(Vector3 at, float dt) => FormattableString.Invariant($"move {dt} {at.X} {at.Y} {at.Z} 0 0 {(int)RobberFlags.Cutters}\n");

    /// <summary>A server's copy of somebody already at the box. They've cased the place, so they'd know how long the police take.</summary>
    static Referee Watched(HouseLayout house, float luck)
    {
        var referee = new Referee(house, false, 2, "wire_cutters 1", 60, true);
        referee.Job.LineLuck = () => luck;
        referee.StartAt(Feet(house), 0);
        return referee;
    }

    [Test]
    public void ItTakesFiveSecondsHoweverFastTheirGameSaysItWas()
    {
        var house = StandIns.For(Lots[0]);
        var referee = Watched(house, 1);
        var at = Feet(house);
        string cut = $"cut {(int)EntityKind.PhoneLine} 0\n";
        for (int i = 0; i < 10; i++) referee.Hear(Move(at, 0.1f), 0.1f);
        referee.Hear(cut, 0);
        Assert.That(referee.Job.LineCut, Is.False, "after a second");
        for (int i = 0; i < 42; i++) referee.Hear(Move(at, 0.1f), 0.1f);
        referee.Hear(cut, 0);
        Assert.That(referee.Job.LineCut, "after five");
    }

    [Test]
    public void NobodysToldThePoliceAreComingTillTheyreNearlyThere()
    {
        var house = StandIns.For(Lots[0]);
        string Told(float luck, out string late)
        {
            var referee = Watched(house, luck);
            var at = Feet(house);
            string early = "";
            late = "";
            for (int i = 0; i < 51; i++) early += referee.Hear(Move(at, 0.1f), 0.1f);
            early += referee.Hear($"cut {(int)EntityKind.PhoneLine} 0\n", 0);
            Assert.That(referee.Job.LineCut);
            while (referee.Job.Time < 5.1f + 120 - Police.SirensFor - 1) early += referee.Hear(Move(at, 0.1f), 0.1f);
            for (int i = 0; i < 30; i++) late += referee.Hear(Move(at, 0.1f), 0.1f);
            return string.Join("\n", early.Split('\n').Where(l => l.StartsWith("alarm")));
        }
        string lucky = Told(1, out string after), not = Told(0, out string then);
        Assert.That(not, Is.EqualTo(lucky), "it gave away how it went");
        Assert.That(after, Does.Not.Contain("alarm"));
        Assert.That(then.Split('\n').Single(l => l.StartsWith("alarm")), Does.StartWith("alarm -1 ").And.EndsWith(" quiet"));
    }

    [Test]
    public void ACopWhoSeesYouAtTheBoxWithCuttersKnowsWhatThatIs()
    {
        var house = StandIns.For(Lots[0]);
        var job = AtTheBox(house, 1);
        Assert.That(IsCrime(job), "right at it");
        Stand(job, Feet(house, 4), 0.1f);
        Assert.That(IsCrime(job), "nobody's got a good reason to walk around with those out (docs/plan-cops.md)");
        job.MoveRobber(Feet(house, 4), 0, 0, 0, 0.1f);
        Assert.That(IsCrime(job), Is.False, "put away, it's just somebody in the yard");
    }

    static bool IsCrime(BreakIn job)
    {
        foreach (var m in typeof(BreakIn).GetMembers(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public))
            if (m.Name == "IsCrime") return m is System.Reflection.PropertyInfo p ? (bool)p.GetValue(job)! : (bool)((System.Reflection.MethodInfo)m).Invoke(job, null)!;
        throw new InvalidOperationException("no IsCrime");
    }

    [Test]
    public void WhoeverLivesThereFindsItDeadAndRunsNextDoor()
    {
        foreach (int lot in Lots.Where(l => StandIns.For(l).Loot.Any(t => Catalog.IsPhone(t.Id))).Take(8))
        {
            var job = new BreakIn(StandIns.For(lot)) { StartHour = 12, PoliceTake = 100 };
            job.MoveIn(Temper.Calls);
            job.States[job.Id(EntityKind.PhoneLine, 0)].State = FloorState.Cut;
            for (int i = 0; i < 400 && !job.ResidentKnows; i++) Stand(job, job.Other.Position + HouseLayout.Facing(job.Other.Yaw) * 0.6f, 0.1f);
            Assert.That(job.ResidentKnows, $"lot {lot} never noticed");
            var curb = new Vector3(8, 0, -6);
            for (int i = 0; i < 50 && job.OtherIn; i++) { Stand(job, curb, 1); Assert.That(job.HasCalled, Is.False, $"lot {lot} called on a dead phone"); }
            Assert.That(job.OtherIn, Is.False, $"lot {lot} never got out");
            Assert.That(job.Log.Any(l => l.Text == "The owner's phone was dead"), $"lot {lot} never tried it");
            Stand(job, curb, 14);
            Assert.That(job.HasCalled, $"lot {lot}'s neighbor never called");
        }
    }

    [Test]
    public void ItStaysCutTillTheOwnerFixesIt()
    {
        var job = AtTheBox(StandIns.For(Lots[0]), 1);
        var start = (EntityState[])job.States.Clone();
        job.TryCut(EntityKind.PhoneLine, 0);
        var left = Leftovers.Take(job, start);
        string key = left.Keys.Single(k => Leftovers.KindOf(k) == EntityKind.PhoneLine);
        Assert.That(Leftovers.RepairCost(EntityKind.PhoneLine), Is.EqualTo(30));
        var next = new BreakIn(StandIns.For(Lots[0]));
        Leftovers.Put(next, left);
        Assert.That(next.LineCut, "it's still cut for the next one in");
        Assert.That(key, Is.EqualTo(Leftovers.KeyOf(EntityKind.PhoneLine, new EntityState { Position = job.House.PhoneBox()!.Value.at })));
    }

    [Test]
    public void CuttingItDropsTheCallAndNothingInThereRingsOrCallsOut()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (one, two, burglar) = (server.Join("Caller"), server.Join("Called"), server.Join("Burglar"));
        var house = DemoHouse.Create();
        house.Proved = true;
        Catalog.Find("phone_wall").Place(house, house.Start + new Vector3(1, 0, 0), 0);
        house.Settle();
        foreach (var p in new[] { one, two })
        {
            p.MoveIn(HouseFile.Write(house));
            p.Need("POST", "/home", new { home = true });
        }
        two.Need("POST", "/home", new { home = false });
        two.IsAt("foot");
        var third = server.Join("Third");
        third.MoveIn(HouseFile.Write(house));
        third.Need("POST", "/home", new { home = true });
        server.Sql("UPDATE money SET belt = 'wire_cutters 1', insured_until = 0 WHERE account = $0", burglar.Id);
        var body = burglar.Rob(two);
        var at = Feet(house);
        Assert.That(body.Walk(at.X, -4.5f) && body.Walk(at.X, at.Z), $"couldn't get to the box at {at}");
        Assert.That(PhoneTests.Dial(one, two.Lot), Is.EqualTo("ringing"));
        body.Stay(7); // it takes 5, and a slow server makes them slower
        body.Send($"cut {(int)EntityKind.PhoneLine} 0");
        var call = PhoneTests.Phone(one).GetProperty("call");
        Assert.That((call.GetProperty("state").GetString(), call.GetProperty("why").GetString()), Is.EqualTo(("over", "dead")), "it stops the moment it's cut");
        Assert.That(PhoneTests.Dial(third, two.Lot), Is.EqualTo("dead"), "and nobody else gets through");

        burglar.Need("DELETE", body.Path);
        two.Need("POST", "/home", new { home = true });
        Assert.That(two.Ask("POST", "/phone/call", new { to = one.Lot }).text, Does.Contain("The line's dead"));
        string key = Leftovers.KeyOf(EntityKind.PhoneLine, new EntityState { Position = house.PhoneBox()!.Value.at });
        Assert.That(two.Need("POST", "/home", new { home = true }).GetProperty("damage").GetString(), Does.Contain(key), "their game's told");

        // The box is out in the yard, so that's where they fix it from, and not from down the road.
        two.Need("POST", "/home", new { home = false });
        var (yard, _) = Road.Lot(two.Lot);
        PhoneTests.Phone(two, "foot", yard.X + 200, yard.Y);
        Assert.That(two.Ask("POST", "/repair", new { key }).status, Is.EqualTo(400), "from down the road");
        PhoneTests.Phone(two, "foot", yard.X, yard.Y);
        Assert.That(two.Need("POST", "/repair", new { key }).GetProperty("cost").GetInt32(), Is.EqualTo(30));
        two.Need("POST", "/home", new { home = true });
        Assert.That(PhoneTests.Dial(two, one.Lot), Is.EqualTo("ringing"), "it's fixed");
    }

    [Test]
    public void ThePhoneCompanyFixesOneOfOursBeforeTheNextJob()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (caller, burglar) = (server.Join("Caller"), server.Join("Burglar"));
        caller.MoveIn(ServerTests.House);
        // Somewhere with a phone, a box on a side wall, and nothing in the way of it.
        int lot = Lots.First(l => l > burglar.Lot && StandIns.For(l) is var h && h.Loot.Any(t => Catalog.IsPhone(t.Id)) && Math.Abs(HouseLayout.Facing(h.PhoneBox()!.Value.yaw).X) > 0.9f);
        server.Sql("UPDATE money SET belt = 'wire_cutters 1', insured_until = 0 WHERE account = $0", burglar.Id);
        var job = burglar.Need("POST", $"/street/{lot}/rob");
        var body = new Body(burglar, "/robbery/" + job.GetProperty("id").GetString(), new Vector3(7, 0, -4.5f));
        var at = Feet(StandIns.For(lot));
        Assert.That(body.Walk(at.X, -4.5f) && body.Walk(at.X, at.Z), $"couldn't get to lot {lot}'s box at {at}");
        body.Stay(7);
        Assert.That(body.Send($"cut {(int)EntityKind.PhoneLine} 0"), Has.None.StartsWith("their "));
        PhoneTests.Phone(caller, "foot", Rules.Phones.BoothAt.X, Rules.Phones.BoothAt.Y);
        Assert.That(PhoneTests.Dial(caller, lot), Is.EqualTo("dead"), "it's cut");
        burglar.Need("DELETE", body.Path);
        Assert.That(PhoneTests.Dial(caller, lot), Is.EqualTo("ringing"), "and then it isn't");
    }
}
