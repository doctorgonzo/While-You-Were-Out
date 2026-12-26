using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The police car that came for somebody is the one that takes them to the jail. (docs/plan-seamless.md, step 4)</summary>
public sealed class SameCarTests
{
    static readonly string[] On = ["--driveAway", "true", "--jailRide", "true"];

    /// <summary>An empty house with the police there and looking around it.</summary>
    static BreakIn Swarmed(int come)
    {
        var job = new BreakIn(StandIns.For(5)) { StartHour = 2, PoliceTake = 5, StartedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
        job.PutOnBeat(5, new Patrols(Road.PerSquare));
        job.HearAlarm(0, 3);
        job.MoveRobber(job.House.Start, 0, 0, 0, 0.05f);
        job.Leave(0);
        for (int i = 0; i < 600 && !job.IsCopOut(0); i++) job.Idle(0.1f);
        Assert.That(job.IsCopOut(0));
        if (come > 2) job.HearCop(come - 1, BreakIn.CopMind.Search, job.Cops[0], default);
        job.Idle(3);
        return job;
    }

    [Test]
    public void TheOneBehindGoesFirst()
    {
        var job = Swarmed(4);
        Assert.That(job.CarLeft is { isSecond: true });
        float first = job.House.Van.X + Police.StopsShort;
        Assert.That(job.CarLeft!.Value.at.X, Is.EqualTo(first + BreakIn.SecondCar).Within(0.5f));
        job.TakeCar(true);
        Assert.That(job.CarLeft is { isSecond: false });
        Assert.That(job.CarLeft!.Value.at.X, Is.EqualTo(first).Within(0.01f));
        job.TakeCar(false);
        Assert.That(job.CarLeft, Is.Null);
    }

    [Test]
    public void OfficersWithNoCarLeftWalkOffDownTheRoad([Values(5, 4, 63)] int lot)
    {
        var job = new BreakIn(StandIns.For(lot)) { StartHour = 2, PoliceTake = 5, StartedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
        job.PutOnBeat(lot, new Patrols(Road.PerSquare));
        job.HearAlarm(0, 3);
        job.MoveRobber(job.House.Start, 0, 0, 0, 0.05f);
        job.Leave(0);
        for (int i = 0; i < 600 && !job.IsCopOut(0); i++) job.Idle(0.1f);
        job.TakeCar(false);
        var was = job.Cops.Select(c => c.Position).ToArray();
        for (int i = 0; i < 9000 && !job.PoliceGaveUp; i++)
        {
            var wasOut = Enumerable.Range(0, 2).Select(job.IsCopOut).ToArray();
            job.Idle(0.1f);
            for (int c = 0; c < 2; c++)
            {
                var at = job.Cops[c].Position;
                if (wasOut[c]) Assert.That(Vector3.Distance(was[c], at), Is.LessThan(1), $"officer {c} jumped at {job.Time}");
                if (wasOut[c] && !job.IsCopOut(c)) Assert.That(Vector3.Distance(at, job.House.Van), Is.GreaterThan(55), $"officer {c} was gone right by the house");
                was[c] = at;
            }
        }
        Assert.That(job.PoliceGaveUp, "they never left");
    }

    [Test]
    public void SentOffTheyAllWalkBackToACar([Values(2, 4)] int officers)
    {
        var job = Swarmed(officers);
        for (int i = 0; i < 600 && Enumerable.Range(0, officers).Any(c => !job.IsCopOut(c)); i++) job.Idle(0.1f);
        Assert.That(Enumerable.Range(0, officers).Count(job.IsCopOut), Is.EqualTo(officers));
        job.Idle(2);
        var cars = new[] { 0, BreakIn.SecondCar }.Select(behind => new Vector2(job.House.Van.X + Police.StopsShort + behind, job.House.Van.Z)).ToArray();
        float began = job.Time;
        while (job.SendCopsOff())
        {
            Assert.That(job.Time - began, Is.LessThan(75), "they never got back");
            var was = Enumerable.Range(0, officers).Select(i => (isOut: job.IsCopOut(i), at: job.Cops[i].Position)).ToArray();
            job.Idle(0.1f);
            for (int i = 0; i < officers; i++)
            {
                if (!was[i].isOut) continue;
                Assert.That(Vector3.Distance(was[i].at, job.Cops[i].Position), Is.LessThan(1), $"officer {i} jumped");
                if (!job.IsCopOut(i)) Assert.That(Vector2.Distance(new(was[i].at.X, was[i].at.Z), cars[i / 2]), Is.LessThan(3), $"officer {i} was gone before they got to their car");
            }
        }
    }

    [Test]
    public void AnArrestOnAJobLeavesInTheCarThatCame()
    {
        using var server = new TestServer(null, On);
        var (owner, friend, at, yaw) = Caught(server);
        var here = DriveAwayTests.Here(friend, "foot", at, yaw);
        var car = here.GetProperty("cars").EnumerateArray().Single(c => c.GetProperty("lot").GetInt32() == -1);
        Assert.That(car.GetProperty("isParked").GetBoolean());
        Assert.That(car.GetProperty("parkedAt").GetInt32(), Is.EqualTo(owner.Lot));
        var police = here.GetProperty("police").EnumerateArray().Single(p => p.GetProperty("lot").GetInt32() == owner.Lot);
        Assert.That(police.GetProperty("taken").GetInt32(), Is.EqualTo(car.GetProperty("isSecond").GetBoolean() ? 2 : 1), "and it's gone from the curb");
        // Where every game has the parked one, and where this one says it began, are the same place.
        var van = HouseFile.Read(ServerTests.House).Van;
        var spot = Police.Coming(owner.Lot, van, 0, police.GetProperty("otherWay").GetBoolean(), out float faces);
        var from = new Vector2(car.GetProperty("fromX").GetSingle(), car.GetProperty("fromZ").GetSingle());
        Assert.That(Vector2.Distance(from, Road.OutOfLot(owner.Lot, spot.X, spot.Z)), Is.LessThan(0.02f));
        Assert.That(car.GetProperty("facing").GetSingle(), Is.EqualTo((faces + Road.Lot(owner.Lot).yaw + 360) % 360).Within(0.1f));
        var drawn = new JailRide(from, car.GetProperty("facing").GetSingle()).At(car.GetProperty("so").GetSingle());
        Assert.That(Vector2.Distance(drawn.at, new(car.GetProperty("x").GetSingle(), car.GetProperty("z").GetSingle())), Is.LessThan(0.1f));
    }

    /// <summary>Amy's just been arrested in the owner's house, and the friend's outside.</summary>
    static (Player owner, Player friend, Vector2 at, float yaw) Caught(TestServer server)
    {
        var (owner, amy, friend) = (server.Join("Owner"), server.Join("Amy"), server.Join("Friend"));
        owner.MoveIn(ServerTests.House);
        var (at, yaw) = Parking.Outside(owner.Lot);
        server.Stop();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        server.Sql("INSERT OR REPLACE INTO lot_scenes (lot, gone, alarm, police, taped) VALUES ($0, '', $1, $2, 0)", owner.Lot, now, now + 15);
        server.Start();
        DriveAwayTests.Here(amy, "foot", at, yaw);
        var amys = amy.Rob(owner);
        DriveAwayTests.Here(amy, "in", at, yaw);
        ServerTests.WalkIn(amys);
        for (int i = 0; i < 900 && !amys.Heard.Exists(l => l.StartsWith("over")); i++)
        {
            amys.Stay(0.1f);
            if (i % 5 == 0) DriveAwayTests.Here(amy, "in", at, yaw);
        }
        Assert.That(amys.Heard, Has.Some.StartsWith("over Busted"));
        return (owner, friend, at, yaw);
    }

    [Test]
    public void ThePoliceWalkBackToTheirCarWhenTheOwnersHome()
    {
        using var server = new TestServer(null, ["--driveAway", "true"]);
        var (owner, friend, at, yaw) = Caught(server);
        (Vector2 at, int who)[] Cops() => DriveAwayTests.Here(friend, "foot", at, yaw).GetProperty("police").EnumerateArray().Where(p => p.GetProperty("lot").GetInt32() == owner.Lot)
            .SelectMany(p => p.GetProperty("cops").EnumerateArray().Zip(p.GetProperty("who").EnumerateArray()))
            .Select(c => (new Vector2(c.First.GetProperty("x").GetSingle(), c.First.GetProperty("z").GetSingle()), c.Second.GetInt32())).ToArray();
        Assert.That(Cops(), Is.Not.Empty, "they're still in there");
        owner.Need("POST", "/home", new { home = true });
        Assert.That(server.Said, Does.Contain("the police had a word and left"));
        var was = Cops();
        Assert.That(was, Is.Not.Empty, "gone where they stood");
        var car = HouseFile.Read(ServerTests.House).Van;
        var by = new Vector2(car.X + Police.StopsShort, car.Z);
        for (var waited = Stopwatch.StartNew(); was.Length > 0; Thread.Sleep(100))
        {
            Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(60), "they never left");
            var now = Cops();
            foreach (var (stood, who) in was)
                if (Array.FindIndex(now, c => c.who == who) is >= 0 and var i) Assert.That(Vector2.Distance(stood, now[i].at), Is.LessThan(2), $"officer {who} jumped");
                else Assert.That(Vector2.Distance(stood, by), Is.LessThan(3), $"officer {who} was gone before they got to the car");
            was = now;
        }
    }
}
