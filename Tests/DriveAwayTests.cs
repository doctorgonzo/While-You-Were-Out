using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Leaving a job by getting in the van and driving it off the lot, with the job going on until then. (docs/plan-seamless.md, step 4)</summary>
public sealed class DriveAwayTests
{
    const float Dt = 1 / 15f;

    static readonly string[] On = ["--driveAway", "true"];

    static BreakIn ByTheVan(out Vector3 feet, float take = 5, int lot = 5)
    {
        var job = new BreakIn(StandIns.For(lot)) { StartHour = 21, PoliceTake = take };
        job.Me.DrivesAway = true;
        feet = job.House.Van + new Vector3(0, 0, 1.6f);
        job.MoveRobber(feet, 0, 0, 0, Dt);
        return job;
    }

    /// <summary>Straight ahead, with a foot down, until it's over or it's been this long. Returns how long it took.</summary>
    static float Floor(BreakIn job, float longest = 10, float top = JobVan.TopSpeed)
    {
        float took = 0;
        for (; took < longest && !job.Over; took += Dt)
        {
            var van = job.VanOf(job.Me);
            float speed = Math.Min(top, van.Speed + JobVan.Pull * Dt);
            Assert.That(job.TryRoll(van.At + HouseLayout.Facing(van.Yaw) * speed * Dt, van.Yaw, Dt), $"at {van.At}, doing {van.Speed}");
        }
        return took;
    }

    [Test]
    public void DrivingOffEndsItPastTheLot()
    {
        var job = ByTheVan(out _);
        Assert.That(job.TryDriveOff(), Is.False, "that's the old way");
        Assert.That(job.TryGetIn(0));
        Assert.That((job.Over, job.Me.Seat), Is.EqualTo((false, 0)), "getting in isn't getting away");
        float before = job.Time, took = 0, last = 0;
        while (!job.Over && took < 10)
        {
            last = job.VanOf(job.Me).At.X;
            took += Floor(job, Dt);
        }
        Assert.That(job.Outcome, Is.EqualTo(Outcome.Escaped));
        Assert.That((took, job.Time - before), Is.EqualTo((took, took)).Within(0.1f), "the job goes on the whole way");
        Assert.That(took, Is.InRange(1.5f, 2.5f));
        Assert.That(last, Is.GreaterThan(-HouseLayout.Yard - Parking.HalfLong - 0.01f), "not until the back of it's past the yard");
        Assert.That(job.Pursued, Is.False);
    }

    [Test]
    public void AVanLeftNearTheEdgeCanStillBeLoaded()
    {
        var job = ByTheVan(out _);
        var beside = new Vector3(-4.5f, 0, -4.2f);
        Assert.That(job.OffTheLot(beside), "that's off the side of it, with the van in the usual spot");
        var stays = BreakIn.CanStay(new Vector3(-3.5f, 0, -5.5f), 270);
        Assert.That(stays, Is.Not.Null);
        job.HearVanAt(stays);
        Assert.That((job.VanOf(job.Me).At, job.VanOf(job.Me).Yaw), Is.EqualTo((new Vector3(-3.5f, 0, -5.5f), 270f)));
        Assert.That(job.OffTheLot(beside), Is.False, "they're only at the van");
        Assert.That(job.OffTheLot(new Vector3(-9, 0, -4.2f)), "and that's leaving");
        Assert.That(job.OffTheLot(new Vector3(20, 0, -4.2f)));
    }

    [TestCase(4, -5.5f, 270, true, TestName = "InTheUsualSpot")]
    [TestCase(12, -5.5f, 90, true, TestName = "FurtherAlongAndTheOtherWayRound")]
    [TestCase(-7, -5.5f, 270, false, TestName = "OutsideNextDoor")]
    [TestCase(8, 2, 0, false, TestName = "UpOnTheGrass")]
    [TestCase(8, -30, 0, false, TestName = "WayOverTheRoad")]
    public void AVanStaysWhereItWasLeft(float x, float z, float yaw, bool stays)
    {
        Assert.That(BreakIn.CanStay(new Vector3(x, 0, z), yaw) != null, Is.EqualTo(stays));
        if (stays) Assert.That(BreakIn.CanRoll(BreakIn.CanStay(new Vector3(x, 0, z), yaw), new Vector3(x, 0, z), yaw, 0.1f), "or it could never leave");
    }

    [Test]
    public void StoppingAtTheCurbIsntGettingAway()
    {
        var job = ByTheVan(out _);
        Assert.That(job.TryGetIn(0));
        Floor(job, 0.6f);
        Assert.That(job.TryGetOut(), Is.False, "not while it's moving");
        var van = job.VanOf(job.Me);
        Assert.That(job.TryRoll(van.At, van.Yaw, Dt));
        for (float t = 0; t < 3; t += Dt) Assert.That(job.TrySit(Dt));
        Assert.That(job.Over, Is.False);
        Assert.That(job.TryGetOut());
        var at = job.States[job.Me.Id].Position;
        Assert.That((job.Over, job.Me.Seat), Is.EqualTo((false, -1)));
        Assert.That(at.Z, Is.GreaterThan(van.At.Z), "on the house's side");
        Assert.That(job.NearVan, "wherever it's been left");
        Assert.That(job.TryGetIn(0), "and in again");
        Floor(job);
        Assert.That(job.Outcome, Is.EqualTo(Outcome.Escaped));
    }

    [Test]
    public void TheVanOnlyGoesWhereAVanCould()
    {
        var from = new JobVan(new Vector3(4, 0, -5.5f), 270, 0);
        Assert.That(BreakIn.CanRoll(from, new Vector3(-9, 0, -5.5f), 270, 0.1f), Is.False, "all the way at once");
        Assert.That(BreakIn.CanRoll(from, new Vector3(3.5f, 0, -5.5f), 270, 0.1f), Is.False, "flat out from a standstill");
        Assert.That(BreakIn.CanRoll(from, new Vector3(3.96f, 0, -5.5f), 270, 0.1f));
        Assert.That(BreakIn.CanRoll(from, from.At, 90, 0.1f), Is.False, "spinning on the spot");
        Assert.That(BreakIn.CanRoll(from, new Vector3(float.NaN, 0, -5.5f), 270, 0.1f) || BreakIn.CanRoll(from, from.At, float.NaN, 0.1f) || BreakIn.CanRoll(from, from.At, 270, float.NaN), Is.False);
        var moving = new JobVan(from.At, 270, 5);
        Assert.That(BreakIn.CanRoll(moving, new Vector3(3.5f, 0, -5.5f), 270, 0.1f));
        Assert.That(BreakIn.CanRoll(new JobVan(new Vector3(4, 0, -4.6f), 0, 5), new Vector3(4, 0, -4.1f), 0, 0.1f), Is.False, "up the front lawn");
        var job = ByTheVan(out _);
        Assert.That(job.TryRoll(new Vector3(3.96f, 0, -5.5f), 270, 0.1f), Is.False, "nobody's at the wheel");
    }

    [Test]
    public void TurningAroundInTheRoadIsntGettingAway()
    {
        var job = ByTheVan(out _);
        Assert.That(job.TryGetIn(0));
        for (int i = 0; i < 60 && job.VanOf(job.Me) is { Yaw: > 91 } van; i++)
        {
            float speed = Math.Min(4, van.Speed + JobVan.Pull * Dt), yaw = Math.Max(90, van.Yaw - speed * Dt / JobVan.TurningCircle * 180 / MathF.PI);
            if (!job.TryRoll(van.At + HouseLayout.Facing((yaw + van.Yaw) / 2) * speed * Dt, yaw, Dt)) break;
            Assert.That(job.Over, Is.False, $"at {job.VanOf(job.Me).At}");
        }
        Assert.That(job.VanOf(job.Me).Yaw, Is.LessThan(180), "it did turn");
    }

    [Test]
    public void ThePoliceCanStillCatchYouPullingAway()
    {
        // Sat there, they're dragged out of it.
        var job = ByTheVan(out var feet, take: 3);
        job.HearAlarm(0, 3);
        Assert.That(job.TryGetIn(0));
        for (float t = 0; t < 90 && !job.Over; t += Dt) Assert.That(job.TrySit(Dt));
        Assert.That(job.Outcome, Is.EqualTo(Outcome.Busted));
        Assert.That(job.VanOf(job.Me).Speed, Is.Zero);
    }

    [Test]
    public void FloorItInTimeAndTheyComeAfterYou()
    {
        var job = ByTheVan(out _, take: 3);
        job.HearAlarm(0, 3);
        Assert.That(job.TryGetIn(0));
        for (float t = 0; t < 30 && !job.PoliceHere; t += Dt) Assert.That(job.TrySit(Dt));
        Assert.That((job.PoliceHere, job.Over), Is.EqualTo((true, false)));
        Floor(job);
        Assert.That((job.Outcome, job.Pursued), Is.EqualTo((Outcome.Escaped, true)));
        job.Leave(0);
        Assert.That(job.CarAfterThem(), Is.Not.Null);
    }

    [Test]
    public void TheServerBelievesHoweverUnevenlyAGameRuns([Values(1, 2, 3, 4, 5, 6)] int seed)
    {
        var random = new Random(seed);
        var who = new Referee(HouseFile.Read(ServerTests.House), false, 2, "", 600);
        who.Job.Me.DrivesAway = true;
        Near(who, 5, -3.5f);
        // Their own game's copy of it, driven the way YourVan is, with frames of any length and some of them stuck.
        var game = new BreakIn(HouseFile.Read(ServerTests.House)) { StartHour = who.Job.StartHour };
        game.Me.DrivesAway = true;
        game.MoveRobber(who.Job.States[who.Job.Me.Id].Position, 0, 0, 0, Dt);
        Assert.That(game.TryGetIn(0));
        Assert.That(who.Hear("getin 0\n", 10), Does.Not.Contain("back "));
        var steps = new VanSteps();
        steps.Start(game.VanOf(game.Me));
        float since = 0, claimed = 0, real = 0, speed = 0;
        string said = "";
        for (int frame = 0; frame < 5000 && !game.Over; frame++)
        {
            float dt = random.Next(12) == 0 ? 0.1f : 0.004f + 0.03f * random.NextSingle();
            // On and off the gas, and the brakes now and then.
            speed = random.Next(6) == 0 ? Math.Max(0, speed - 12 * dt) : Math.Min(JobVan.TopSpeed, speed + JobVan.Pull * dt);
            var van = game.VanOf(game.Me);
            Assert.That(game.TryRoll(van.At + HouseLayout.Facing(van.Yaw) * speed * dt, van.Yaw, dt), $"frame {frame}");
            (since, real) = (since + dt, real + dt);
            if (since < 1 / 15f && !game.Over && random.Next(9) != 0) continue;
            string line = steps.Step(game.VanOf(game.Me), ref since);
            claimed += float.Parse(line.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
            said += who.Hear(line, 10);
        }
        Assert.That((game.Outcome, who.Refusals, who.Job.Outcome), Is.EqualTo((Outcome.Escaped, 0, Outcome.Escaped)));
        Assert.That(said, Does.Contain("over Escaped").And.Not.Contain("back "));
        Assert.That(claimed + since, Is.EqualTo(real).Within(0.001f), "it knows how much time it's borrowed");
        Assert.That(since, Is.GreaterThan(-VanSteps.Longest), "and that's never more than a step");
    }

    [Test]
    public void AGameHearsWhereTheCrewsVanIsAndWhoseSeatsAreTaken()
    {
        var game = ByTheVan(out _);
        Assert.That((game.SeatFrom(true), game.SeatFrom(false)), Is.EqualTo((0, 0)), "it's theirs to drive");
        game.Me.RidesAlong = true;
        game.Mates.Add(1);
        game.Mates.Add(2);
        Assert.That((game.SeatFrom(true), game.SeatFrom(false)), Is.EqualTo((2, 1)));
        game.HearSeat(1, 2);
        game.HearSeat(2, 1);
        Assert.That((game.SeatFrom(true), game.SeatFrom(false)), Is.EqualTo((3, 3)));
        game.HearSeat(1, -1);
        Assert.That(game.SeatFrom(true), Is.EqualTo(2));
        Assert.That(game.TryGetIn(2));
        game.HearVanAt(new JobVan(new Vector3(1, 0, -5.5f), 270, 6));
        Assert.That(game.States[game.Me.Id].Position, Is.EqualTo(new Vector3(1, 0, -5.5f)), "and they go with it");
        Assert.That((game.TryGetOut(), BreakIn.IsAway(game.VanOf(game.Me))), Is.EqualTo((false, false)));
        game.HearVanAt(new JobVan(new Vector3(-20, 0, -5.5f), 270, 6));
        Assert.That(BreakIn.IsAway(game.VanOf(game.Me)));
        game.End(Outcome.Escaped, null);
        Assert.That(game.DroveOff);
        game.HearSeat(0, -1);
        Assert.That(game.DroveOff, Is.False, "somebody who wasn't in it hasn't");
    }

    [Test]
    public void DrivingAwayWithoutTouchingAnythingLeavesItAlone()
    {
        var who = new Referee(HouseFile.Read(ServerTests.House), false, 2, "", 600);
        who.Job.Me.DrivesAway = true;
        Near(who, 5, -3.5f);
        who.Hear("getin 0\nsit 0.1\ngetout\ngetin 0\nroll 0.1 3.96 -5.5 270\n", 10);
        Assert.That((who.Refusals, who.Job.Me.Seat, who.Job.Me.Touched), Is.EqualTo((0, 0, false)));
    }

    static Referee WithTwo(out Referee second)
    {
        var first = new Referee(HouseFile.Read(ServerTests.House), false, 2, "", 600);
        second = new Referee(first, "", first.Job.House.Start, 0);
        foreach (var r in first.Job.Robbers) (r.Crew, r.DrivesAway) = (7, true);
        first.Job.Robbers[second.Robber].RidesAlong = true;
        return first;
    }

    /// <summary>One that a cop going by let go can't get at anybody through the side of a van. It waits, though.</summary>
    [Test]
    public void APoliceDogDoesntBiteSomebodyInTheVan()
    {
        var who = new Referee(HouseFile.Read(ServerTests.House), false, 2, "", 600);
        who.Use();
        who.Job.Me.DrivesAway = true;
        Near(who, 5, -3.5f);
        Assert.That(who.Hear("getin 0\n", 10), Does.Not.Contain("back "));
        typeof(BreakIn).GetMethod("LetGo", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(who.Job, [new Officer()]);
        who.Job.LooseDog.Position = new Vector3(10, 0, -4);
        for (int i = 0; i < 100; i++) who.Hear("sit 0.1\n", 10);
        Assert.That(who.Job.Over, Is.False);
        Assert.That(Vector3.Distance(who.Job.LooseDog.Position, who.Job.States[who.Job.Me.Id].Position), Is.LessThan(3), "it never came");
        Assert.That(who.Hear("getout\n", 10), Does.Not.Contain("back "));
        var out_ = who.Job.States[who.Job.Me.Id].Position;
        for (int i = 0; i < 100 && !who.Job.Over; i++) who.Hear(FormattableString.Invariant($"move 0.1 {out_.X} {out_.Y} {out_.Z} 0 0 0\n"), 10);
        Assert.That(who.Job.CauseOfDeath, Is.EqualTo(BreakIn.CaughtByDog));
    }

    internal static string Near(Referee who, float x, float z)
    {
        string said = "";
        for (int i = 0; i < 40; i++)
        {
            who.Use();
            var at = who.Job.States[who.Job.Me.Id].Position;
            var way = new Vector3(x - at.X, 0, z - at.Z);
            if (way.Length() < 0.01f) break;
            at += way * Math.Min(1, 0.3f / way.Length());
            said += who.Hear(FormattableString.Invariant($"move 0.1 {at.X} 0 {at.Z} 0 0 0\n"), 10);
        }
        return said;
    }

    [Test]
    public void ACrewmateRidesAndEverybodysToldWhereItIs()
    {
        var driver = WithTwo(out var rider);
        Near(driver, 5, -3.5f);
        Near(rider, 5.5f, -3.5f);
        Assert.That(rider.Hear("getin 0\n", 10), Does.Contain("back "), "it's not theirs to drive");
        Assert.That(rider.Hear("getin 1\n", 10), Does.Not.Contain("back "));
        Assert.That(driver.Hear("getin 1\n", 10), Does.Contain("back "), "and whoever has it drives");
        string said = driver.Hear("getin 0\n", 10);
        Assert.That(said, Does.Not.Contain("back "));
        Assert.That(driver.Hear("use 0\n", 10), Does.Contain("back ").And.Contain("van ").And.Contain("seat 0 0"), "nothing else is done from in there");
        Assert.That(driver.Hear("roll 0.1 3.96 -5.5 270\n", 10), Does.Not.Contain("back ").And.Not.Contain("van "), "it's the one that said so");
        Assert.That(rider.Hear("sit 0.1\n", 10), Does.Contain("van 3.96 -5.5 270 0.4\n").And.Contain("seat 1 0\n"));
        Assert.That(rider.Hear("sit 0.1\n", 10), Does.Not.Contain("van ").And.Not.Contain("seat "), "once is enough");
        Assert.That(rider.Hear("roll 0.1 3.9 -5.5 270\n", 10), Does.Contain("back "), "a passenger has no wheel");
    }

    // On the server

    internal static JsonElement Here(Player p, string how, Vector2 van, float yaw)
    {
        var (along, left) = Road.From(van.X, van.Y);
        return p.Need("POST", "/street/here", new { how, time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = yaw, moves = 0 });
    }

    internal static (float x, float speed) Roll(Body body, (float x, float speed) van, List<string> said, float far = 0.8f)
    {
        var lines = new string[2];
        for (int i = 0; i < 2; i++)
        {
            van.speed = Math.Min(JobVan.TopSpeed, van.speed + JobVan.Pull * 0.066f * far);
            van.x -= van.speed * 0.066f;
            lines[i] = FormattableString.Invariant($"roll 0.066 {van.x:0.####} -5.5 270");
        }
        Thread.Sleep(135);
        said.AddRange(body.Send(lines));
        return van;
    }

    internal static List<string> DriveOff(Body body, Action<float> meanwhile = null)
    {
        var said = new List<string>();
        var van = (x: 4f, speed: 0f);
        for (int i = 0; i < 60 && !said.Exists(l => l.StartsWith("over ") || l.StartsWith("back ")); i++)
        {
            van = Roll(body, van, said);
            if (!said.Exists(l => l.StartsWith("over "))) meanwhile?.Invoke(van.x);
        }
        return said;
    }

    internal static void ToTheVan(Body body) => Assert.That(body.Walk(5, -4.5f) && body.Walk(5, -3.5f));

    internal static void WithJewelry(Body body)
    {
        ServerTests.WalkIn(body);
        ServerTests.StealJewelry(body);
        foreach (var (x, z) in new[] { (10.7f, 5.5f), (9.4f, 5.5f), (9.4f, 4f), (8.5f, 2.2f), (8.5f, 1.2f), (8.5f, -4.5f) })
            for (int tries = 0; tries < 3 && !body.Walk(x, z); tries++) { }
        ToTheVan(body);
    }

    [Test]
    public void ItsOffUnlessTheServerSays()
    {
        using var server = new TestServer();
        var (owner, robber) = (server.Join("Owner"), server.Join("Robber"));
        owner.MoveIn(ServerTests.House);
        var body = robber.Rob(owner);
        ToTheVan(body);
        Assert.That(body.Send("getin 0"), Has.Some.StartsWith("back "));
        Assert.That(body.Send("drive"), Has.Some.StartsWith("over Escaped"));
    }

    [Test]
    public void EverybodySeesItGoAndTheHaulsTheSame()
    {
        int Haul(bool drives, out List<object[]> van)
        {
            using var server = new TestServer(null, drives ? On : []);
            var (owner, robber, neighbor) = (server.Join("Owner"), server.Join("Robber"), server.Join("Neighbor"));
            owner.MoveIn(ServerTests.House);
            var body = robber.Rob(owner);
            var (at, yaw) = Parking.Outside(owner.Lot);
            Here(robber, "in", at, yaw);
            WithJewelry(body);
            if (drives)
            {
                Assert.That(body.Send("drive"), Has.Some.StartsWith("back "), "that's the old way");
                Assert.That(body.Send("getin 0"), Has.None.StartsWith("back "));
                bool seen = false;
                var said = DriveOff(body, x =>
                {
                    Here(robber, "in", at, yaw); // their game can say what it likes
                    var them = Here(neighbor, "foot", at, yaw).GetProperty("others").EnumerateArray().Single(o => o.GetProperty("job").GetInt32() == owner.Lot + 1);
                    var map = Road.At(them.GetProperty("vanX").GetSingle(), them.GetProperty("vanZ").GetSingle());
                    Assert.That((them.GetProperty("how").GetString(), Vector2.Distance(map, Road.OutOfLot(owner.Lot, x, -5.5f))), Is.EqualTo(("van", 0f)).Within(0.05f));
                    seen = true;
                });
                Assert.That(seen);
                Assert.That(said, Has.Some.StartsWith("over Escaped").And.None.StartsWith("back "));
                var gone = Road.OutOfLot(owner.Lot, -6, -5.5f);
                Here(robber, "van", gone, yaw);
                var after = Here(neighbor, "foot", at, yaw).GetProperty("others").EnumerateArray().Single(o => o.GetProperty("how").GetString() == "van");
                Assert.That(Vector2.Distance(Road.At(after.GetProperty("vanX").GetSingle(), after.GetProperty("vanZ").GetSingle()), gone), Is.LessThan(0.05f), "and it carries on from there");
            }
            else Assert.That(body.Send("drive"), Has.Some.StartsWith("over Escaped"));
            van = server.Sql("SELECT van, bounty FROM money WHERE account = $0", robber.Id);
            return robber.Need("GET", "/money").GetProperty("vault").GetInt32();
        }
        int driving = Haul(true, out var drove), before = Haul(false, out var left);
        Assert.That(driving, Is.EqualTo(before));
        Assert.That(drove[0], Is.EqualTo(left[0]));
        Assert.That((string)drove[0][0], Is.Not.Empty);
    }

    /// <summary>A house where whoever drives off is right beside a car at the curb when the job ends.</summary>
    static int LotByAParkedCar()
    {
        // Where the van is each time DriveOff says, up to the last one before it's away.
        var (x, speed, last) = (4f, 0f, 4f);
        while (!BreakIn.IsAway(new JobVan(new Vector3(x, 0, -5.5f), 270, 0)))
        {
            last = x;
            for (int i = 0; i < 2; i++) x -= (speed = Math.Min(JobVan.TopSpeed, speed + JobVan.Pull * 0.066f * 0.8f)) * 0.066f;
        }
        return Enumerable.Range(4, 56).First(l => Business.On(l) == null && ParkedCars.IsInTheWay(Road.OutOfLot(l, last, -5.5f), (Road.Lot(l).yaw + 270) % 360));
    }

    static (Player robber, Player watcher, Body body, Vector2 at, float yaw) ByAParkedCar(TestServer server)
    {
        server.Join("Runs it");
        var (robber, watcher) = (server.Join("Robber"), server.Join("Watcher"));
        int lot = LotByAParkedCar();
        var (at, yaw) = Parking.Outside(lot);
        Here(robber, "foot", at, yaw);
        var said = robber.Need("POST", $"/street/{lot}/rob");
        var body = new Body(robber, "/robbery/" + said.GetProperty("id").GetString(), new Vector3(said.GetProperty("startX").GetSingle(), 0, said.GetProperty("startZ").GetSingle()));
        Here(robber, "in", at, yaw);
        ToTheVan(body);
        Assert.That(body.Send("getin 0"), Has.None.StartsWith("back "));
        return (robber, watcher, body, at, yaw);
    }

    /// <summary>The street and the break-in both know who's who, so only one of them draws somebody getting in. (Climbing)</summary>
    [Test]
    public void TheStreetKnowsWhichBurglarIsWhose()
    {
        using var server = new TestServer(null, On);
        var (owner, amy, friend) = (server.Join("Owner"), server.Join("Amy"), server.Join("Friend"));
        owner.MoveIn(ServerTests.House);
        var (at, yaw) = Parking.Outside(owner.Lot);
        Here(amy, "foot", at, yaw);
        var amys = amy.Rob(owner);
        Here(amy, "in", at, yaw);
        (string how, int job) Look()
        {
            var here = Here(friend, "foot", at, yaw);
            var them = here.GetProperty("others").EnumerateArray().Single(o => o.GetProperty("job").GetInt32() == owner.Lot + 1);
            var burglar = here.GetProperty("police").EnumerateArray().Single(p => p.GetProperty("lot").GetInt32() == owner.Lot).GetProperty("burglars").EnumerateArray().Single();
            Assert.That(burglar.GetProperty("key").GetInt32(), Is.EqualTo(them.GetProperty("key").GetInt32()).And.Not.Zero);
            return (them.GetProperty("how").GetString(), them.GetProperty("job").GetInt32());
        }
        ToTheVan(amys);
        Assert.That(Look().how, Is.EqualTo("home"));
        Assert.That(amys.Send("getin 0"), Has.None.StartsWith("back "));
        Assert.That(Look().how, Is.EqualTo("van"));
        Assert.That(amys.Send("getout"), Has.None.StartsWith("back "));
        Assert.That(Look().how, Is.EqualTo("home"));
    }

    static string Seen(Player watcher, Vector2 at, float yaw) => Here(watcher, "foot", at, yaw).GetProperty("others").EnumerateArray().Single().GetProperty("how").GetString();

    /// <summary>A cop comes after whoever's sat at the wheel, with or without somebody next to them.</summary>
    [Test]
    public void ACopGetsWhoeversSittingInTheVan([Values] bool company, [Values(6, 12)] float away)
    {
        var driver = WithTwo(out var rider);
        foreach (var r in new[] { driver, rider })
        {
            r.Use();
            r.Job.PoliceTake = 60;
        }
        Near(driver, 5, -3.5f);
        driver.Hear("getin 0\n", 10);
        if (company)
        {
            Near(rider, 5.5f, -3.5f);
            Assert.That(rider.Hear("getin 1\n", 10), Does.Not.Contain("back "));
        }
        driver.Use();
        var job = driver.Job;
        var by = Road.OutOfLot(0, 4 + away, -5.5f);
        Assert.That(job.SendAfter(new Officer { Id = 7, Kind = PatrolKind.OnFoot, Skin = "male_police_officer_1", X = by.X, Z = by.Y, Yaw = 270, Heading = 270 }));
        for (int i = 0; i < 600; i++)
        {
            string said = driver.Hear("sit 0.1\n", 10);
            if (i % 20 == 0)
            {
                driver.Use();
                TestContext.Out.WriteLine(FormattableString.Invariant($"{i / 10f:0} s: ") + string.Join(" | ", job.Cops.Select((c, n) => $"{job.CopThinks[n]} {c.Position.X:0.0},{c.Position.Z:0.0}")));
            }
            if (said.Contains("over ")) break;
            if (company) rider.Hear("sit 0.1\n", 10);
        }
        driver.Use();
        TestContext.Out.WriteLine(string.Join("\n", job.Log.Select(l => $"{l.Time:0.0} {l.Text}")));
        Assert.That(job.Me.Outcome, Is.EqualTo(Outcome.Busted));
    }

    [Test]
    public void TheVanKeepsGoingPastAParkedCarAsTheJobEnds()
    {
        using var server = new TestServer(null, On);
        var (robber, watcher, body, at, yaw) = ByAParkedCar(server);
        Assert.That(DriveOff(body, _ => Here(robber, "in", at, yaw)), Has.Some.StartsWith("over Escaped"));
        for (int i = 0; i < 3; i++, Thread.Sleep(200)) // their game's a moment behind
        {
            Assert.That(Here(robber, "in", at, yaw).GetProperty("put").ValueKind, Is.EqualTo(JsonValueKind.Null), "it isn't parked there");
            Assert.That(Seen(watcher, at, yaw), Is.EqualTo("van"));
        }
    }

    [Test]
    public void NobodyWhosGivenUpIsStillDriving()
    {
        using var server = new TestServer(null, On);
        var (robber, watcher, body, at, yaw) = ByAParkedCar(server);
        var (van, said) = ((x: 4f, speed: 0f), new List<string>());
        for (int i = 0; i < 3; i++)
        {
            van = Roll(body, van, said);
            Here(robber, "in", at, yaw);
        }
        Assert.That(Seen(watcher, at, yaw), Is.EqualTo("van"));
        robber.Need("DELETE", body.Path);
        Here(robber, "in", at, yaw);
        Assert.That(Seen(watcher, at, yaw), Is.EqualTo("in"));
    }

    [Test]
    public void LosingTheConnectionInTheVan()
    {
        string Lose(bool inTheVan)
        {
            using var server = new TestServer(null, On);
            var (owner, robber) = (server.Join("Owner"), server.Join("Robber"));
            owner.MoveIn(ServerTests.House);
            var body = robber.Rob(owner);
            WithJewelry(body);
            if (inTheVan) Assert.That(body.Send("getin 0"), Has.None.StartsWith("back "));
            for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 240 && (long)server.Sql("SELECT COUNT(*) FROM robberies")[0][0] == 0; Thread.Sleep(1000)) { }
            Assert.That(server.Sql("SELECT COUNT(*) FROM robberies")[0][0], Is.EqualTo(1L), "it ends");
            return string.Join("|", server.Sql("SELECT van, bounty, vault FROM money WHERE account = $0", robber.Id)[0]);
        }
        Assert.That(Lose(true), Is.EqualTo(Lose(false)), "the same as anywhere else on a job");
    }

    internal static Player[] CrewOf(TestServer server, params string[] names)
    {
        var all = names.Select(server.Join).ToArray();
        string code = all[0].Need("GET", "/crew").GetProperty("code").GetString();
        foreach (var p in all) p.IsAt("foot");
        foreach (var p in all.Skip(1)) p.Need("POST", "/crew/join", new { code });
        return all;
    }

    internal static int SeatOf(Player p, Vector2 at, float yaw) => Here(p, "foot", at, yaw).GetProperty("seat").GetInt32();

    [Test]
    public void WhoeversInTheVanGetsAwayAndWhoeverIsntDoesnt()
    {
        using var server = new TestServer(null, On);
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        var crew = CrewOf(server, "Amy", "Ben", "Cal");
        var (amy, ben, cal) = (crew[0], crew[1], crew[2]);
        var (at, yaw) = Parking.Outside(owner.Lot);
        var (amys, bens, cals) = (amy.Rob(owner), ben.Rob(owner), cal.Rob(owner));
        Here(amy, "in", at, yaw);
        ToTheVan(amys);
        ToTheVan(bens);
        Assert.That(bens.Send("getin 0"), Has.Some.StartsWith("back "), "only their leader drives");
        Assert.That(bens.Send("getin 1"), Has.None.StartsWith("back "));
        Assert.That(amys.Send("getin 0"), Has.None.StartsWith("back "));
        Assert.That(DriveOff(amys), Has.Some.StartsWith("over Escaped"));
        Assert.That(bens.Send("sit 0.066"), Has.Some.StartsWith("over Escaped"), "Ben was in it");
        Assert.That(cals.Send("move 0.066 7 0 -4.5 0 0 0"), Has.None.StartsWith("over"), "and Cal wasn't");
        var gone = Road.OutOfLot(owner.Lot, -6, -5.5f);
        Here(amy, "van", gone, yaw);
        Assert.That(SeatOf(ben, gone, yaw), Is.EqualTo(1), "still sat up front");
        Assert.That(amy.Need("GET", "/crew").GetProperty("crew").GetProperty("job").GetBoolean(), "it's still on, with Cal in there");
    }

    /// <summary>Off the lot, back again, and parked outside: it's there for whoever was left in the house, whether or not their leader goes back in.</summary>
    [Test]
    public void ALeaderWhoComesBackBringsTheVan([Values] bool goesIn)
    {
        using var server = new TestServer(null, On);
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        var crew = CrewOf(server, "Amy", "Cal");
        var (amy, cal) = (crew[0], crew[1]);
        var (at, yaw) = Parking.Outside(owner.Lot);
        var (amys, cals) = (amy.Rob(owner), cal.Rob(owner));
        Here(amy, "in", at, yaw);
        ToTheVan(amys);
        ToTheVan(cals);
        Assert.That(amys.Send("getin 0"), Has.None.StartsWith("back "));
        Assert.That(DriveOff(amys), Has.Some.StartsWith("over Escaped"));
        const string still = "move 0.066 5 0 -3.5 0 0 0";
        cals.Send(still);
        Here(amy, "van", Road.OutOfLot(owner.Lot, -6, -5.5f), yaw);
        Assert.That(cals.Send("getin 1"), Has.Some.StartsWith("back "), "it's gone");

        // A bit further along than it was, so it's not only being put back where it started.
        const float parked = 5.5f;
        var spot = Road.OutOfLot(owner.Lot, parked, -5.5f);
        Here(amy, "van", spot, yaw);
        Assert.That(cals.Send("getin 1"), Has.Some.StartsWith("back "), "not while it's still being driven");
        Here(amy, "foot", spot, yaw);
        Body again = goesIn ? amy.Rob(owner) : null;
        var said = cals.Send(still);
        Assert.That(said, Has.Some.StartsWith("van 5.5 -5.5 270 0").And.None.StartsWith("back "));
        Assert.That(cals.Send("getin 1"), Has.None.StartsWith("back "));
        if (!goesIn) return;
        Here(amy, "in", spot, yaw);
        var leads = Here(cal, "foot", spot, yaw).GetProperty("crew").EnumerateArray().Single(c => c.GetProperty("leads").GetBoolean());
        Assert.That(Vector2.Distance(Road.At(leads.GetProperty("vanX").GetSingle(), leads.GetProperty("vanZ").GetSingle()), spot), Is.LessThan(0.05f), "and the street agrees");
        Assert.That(again.Send("move 0.066 7 0 -4.5 0 0 0"), Has.Some.StartsWith("van 5.5 -5.5 270 0"), "their game thinks it's where it always starts");
        ToTheVan(again);
        Assert.That(again.Send("getin 0"), Has.None.StartsWith("back "));
        var off = new List<string>();
        for (var van = (x: parked, speed: 0f); van.x > -20 && !off.Exists(l => l.StartsWith("over ") || l.StartsWith("back "));) van = Roll(again, van, off);
        Assert.That(off, Has.Some.StartsWith("over Escaped"));
        Assert.That(cals.Send("sit 0.066"), Has.Some.StartsWith("over Escaped"), "and this time Cal's in it");
    }

    [Test]
    public void ALeaderWhoWalksBackToTheJobStillHasAVanThere()
    {
        using var server = new TestServer(null, On);
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        var crew = CrewOf(server, "Amy", "Cal");
        var (at, yaw) = Parking.Outside(owner.Lot);
        var (amys, cals) = (crew[0].Rob(owner), crew[1].Rob(owner));
        Here(crew[0], "in", at, yaw);
        ToTheVan(amys);
        ToTheVan(cals);
        Assert.That(amys.Send("getin 0"), Has.None.StartsWith("back "));
        Assert.That(DriveOff(amys), Has.Some.StartsWith("over Escaped"));
        Here(crew[0], "van", Road.OutOfLot(owner.Lot, -6, -5.5f), yaw);
        Here(crew[0], "foot", Road.OutOfLot(owner.Lot, -60, -5.5f), yaw);
        Assert.That(cals.Send("getin 1"), Has.Some.StartsWith("back "), "it's down the road");
        var again = crew[0].Rob(owner);
        ToTheVan(again);
        Assert.That(again.Send("getin 0"), Has.None.StartsWith("back "));
        Assert.That(cals.Send("getin 1"), Has.None.StartsWith("back "));
    }

    [Test]
    public void GettingOutAgainGivesTheSeatBack()
    {
        using var server = new TestServer(null, On);
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        var crew = CrewOf(server, "Amy", "Ben");
        var (at, yaw) = Parking.Outside(owner.Lot);
        var bens = crew[1].Rob(owner);
        var amys = crew[0].Rob(owner);
        Here(crew[0], "in", at, yaw);
        ToTheVan(bens);
        Assert.That(bens.Send("getin 2"), Has.None.StartsWith("back "));
        Assert.That(SeatOf(crew[1], at, yaw), Is.EqualTo(2));
        Assert.That(bens.Send("getout"), Has.None.StartsWith("back "));
        Assert.That(SeatOf(crew[1], at, yaw), Is.Zero);
        Assert.That(amys.Send("move 0.066 7 0 -4.5 0 0 0"), Has.None.StartsWith("over"));
    }
}
