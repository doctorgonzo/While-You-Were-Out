using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;
using WhileYouWereOut.Server;

namespace WhileYouWereOut.Tests;

/// <summary>Neighbors who notice, police who come quietly, the nearest patrol car answering, and more of them where the crime is (docs/plan-cops.md, step 5).</summary>
public sealed class WhoComesTests
{
    const int Lot = 5, Across = 4, NextDoor = 7;
    const float Take = 100, Dt = 0.05f;

    static BreakIn Job(float hour, bool asleep = false, int by = Across, string tools = "crowbar")
    {
        var job = new BreakIn(StandIns.For(Lot)) { StartHour = hour, PoliceTake = Take, Disarmed = true };
        job.Tools.Clear();
        foreach (string tool in tools.Split(',')) job.Tools[tool] = 1;
        if (by >= 0) job.LivesNear(Lot, by, StandIns.For(by), asleep);
        return job;
    }

    static void Stand(BreakIn job, Vector3 at, float seconds, RobberFlags flags = 0, Func<bool> until = null)
    {
        for (float t = 0; t < seconds && !job.Over && until?.Invoke() != true; t += Dt) job.MoveRobber(at, 0, 0, flags, Dt);
    }

    /// <summary>Breaks a front window, as often as anybody likes, and then hides round the side for a moment.</summary>
    static void Smash(BreakIn job)
    {
        int window = Enumerable.Range(0, job.Windows.Count).First(i => job.Windows[i].Y == 0 && job.Windows[i].AlongX && job.Windows[i].Center.Z < 6);
        job.States[job.Id(EntityKind.Window, window)].State = 0;
        Stand(job, job.Windows[window].Center - Vector3.UnitZ * 0.7f, Dt);
        Assert.That(job.TrySmashWindow(window));
        Stand(job, Hidden, 6);
    }

    static readonly Vector3 Hidden = new(-0.5f, 0, 10);

    [Test]
    public void OnlyTheHousesNextDoorAndStraightAcross()
    {
        for (int lot = 0; lot < 64; lot++)
        {
            var by = BreakIn.LotsBy(lot).ToList();
            Assert.That(by, Has.Member(lot ^ 1));
            Assert.That(by.Count, Is.InRange(2, 3));
            foreach (int other in by)
            {
                Assert.That(BreakIn.LotsBy(other), Has.Member(lot));
                Assert.That(Vector2.Distance(Road.OutOfLot(lot, 8, 8), Road.OutOfLot(other, 8, 8)), Is.LessThan(34), $"{lot} and {other}");
            }
        }
    }

    [Test]
    public void OneSmashGetsThemToTheWindowAndASecondGetsThePolice([Values(Across, NextDoor)] int by)
    {
        var job = Job(21, by: by);
        Smash(job);
        Assert.That((job.LookingOut.SingleOrDefault(-1), job.PoliceAt), Is.EqualTo((by, float.MaxValue)));
        Smash(job);
        Stand(job, Hidden, 10, until: () => job.HasCalled);
        Assert.That((job.HasCalled, job.QuietPolice, job.AlarmAt), Is.EqualTo((true, true, -1f)));
        Assert.That(job.PoliceAt - job.Time, Is.EqualTo(Take * BreakIn.NeighborSlower).Within(0.1f), "slower than an alarm");
        Assert.That(job.Log.Count(l => l.Text == "A neighbor called 911"), Is.EqualTo(1));
    }

    [TestCase(2, true, 3)]
    [TestCase(21, false, 2)]
    [TestCase(12, false, 4)]
    public void ItTakesMoreNoiseToWakeSomebodyAndMoreAgainByDay(float hour, bool asleep, int smashes)
    {
        var job = Job(hour, asleep);
        int took = 0;
        while (took < 9 && !job.HasCalled)
        {
            Smash(job);
            took++;
            if (took == smashes) Stand(job, Hidden, 10, until: () => job.HasCalled);
        }
        Assert.That(took, Is.EqualTo(smashes));
    }

    [Test]
    public void AnEmptyStreetHearsNothing()
    {
        var job = Job(21, by: -1);
        for (int i = 0; i < 6; i++) Smash(job);
        Assert.That((job.HasCalled, job.LookingOut.Any()), Is.EqualTo((false, false)));
    }

    /// <summary>How long somebody can stand there like that, with a neighbor already at the window, before there's a call.</summary>
    static bool Reported(float hour, Vector3 at, RobberFlags flags, int by = Across, string tools = "crowbar")
    {
        var job = Job(hour, by: by, tools: tools);
        Smash(job);
        Stand(job, at, 14, flags);
        return job.HasCalled;
    }

    [Test]
    public void TheySeeWhatHappensOutFrontAndNothingElse()
    {
        var porch = PorchOf(StandIns.For(Lot));
        Assert.That(Reported(12, porch, RobberFlags.Swinging), "at the front door, by day");
        Assert.That(Reported(12, porch, 0), Is.False, "that's only somebody at the door");
        Assert.That(Reported(12, porch, 0, tools: "crowbar,ski_mask"), "in a mask");
        Assert.That(Reported(12, new Vector3(8, 0, 15), RobberFlags.Swinging), Is.False, "round the back");
        Assert.That(Reported(12, new Vector3(8, 0, 6), RobberFlags.Swinging), Is.False, "indoors");
        var lawn = new Vector3(14, 0, -2);
        Assert.That(Reported(12, lawn, RobberFlags.Swinging), "on the lawn, by day");
        Assert.That(Reported(2, lawn, RobberFlags.Swinging), Is.False, "on the lawn, in the dark");
        Assert.That(Reported(2, lawn, RobberFlags.Swinging | RobberFlags.Light), "with a flashlight on");
        Assert.That(Reported(2, porch, RobberFlags.Swinging), "under the porch light");
    }

    static Vector3 PorchOf(HouseLayout house)
    {
        Assert.That(house.TryGetFrontDoor(out var door, out var outward));
        var at = door.Center + outward * 0.8f;
        return new Vector3(at.X, 0, at.Z);
    }

    [Test]
    public void EveryoneOfOursHasSomewhereToStandAndLookOut()
    {
        foreach (int lot in Enumerable.Range(0, 60).Where(l => Business.On(l) == null))
        {
            var house = StandIns.For(lot);
            Assert.That(house.IsInside(BreakIn.LookoutOf(house) + Vector3.UnitY * 0.1f), $"lot {lot}");
        }
    }

    [Test]
    public void AlarmsComeWithSirensAndCallsDont()
    {
        var alarm = Job(2, by: -1);
        alarm.Disarmed = false;
        Smash(alarm);
        Assert.That(alarm.AlarmAt, Is.GreaterThanOrEqualTo(0));
        Assert.That(alarm.QuietPolice, Is.False);
        var called = Job(2, by: -1);
        Stand(called, Hidden, 1);
        called.OtherCalled(0.6f);
        Assert.That((called.QuietPolice, called.HasCalled), Is.EqualTo((true, true)));
        // Both, and the call gets them here first: there's an alarm going, so there's no being quiet about it.
        alarm.OtherCalled(0.1f);
        Assert.That(alarm.QuietPolice, Is.False);
    }

    [Test]
    public void TheNearestPatrolCarAnswersIfItWouldBeatTheStation()
    {
        var began = new DateTime(2026, 1, 5, 3, 0, 0, DateTimeKind.Utc);
        int sooner = 0;
        for (int ago = 0; ago < 200; ago += 10)
        {
            var job = new BreakIn(StandIns.For(Lot)) { StartHour = 2, PoliceTake = Take, StartedAt = began };
            var patrols = new Patrols(Road.PerSquare) { Fixed = (PatrolKind.Car, began.AddSeconds(-ago)) };
            job.PutOnBeat(Lot, patrols);
            var gone = new List<int>();
            job.PulledOff = gone.Add;
            Stand(job, new Vector3(8, 0, 15), 1);
            job.OtherCalled(1);
            float asked = job.Time;
            Stand(job, new Vector3(8, 0, 15), 0.1f);
            Assert.That(job.QuietPolice);
            if (job.Answering is not { } answer)
            {
                Assert.That(job.PoliceAt, Is.EqualTo(asked + Take).Within(0.1f));
                continue;
            }
            sooner++;
            Assert.That(job.PoliceAt - asked, Is.InRange(BreakIn.Reacts, Take));
            Assert.That(job.PoliceAt - job.CarDrives, Is.LessThanOrEqualTo(answer.Leaves + 0.01f));
            Assert.That(gone, Is.Empty);
            // Where it leaves its round is where the car that's coming starts from.
            var on = patrols.At(began.AddSeconds(answer.Leaves)).Single();
            var from = Police.Coming(Lot, job.House.Van, (job.PoliceAt - answer.Leaves) * Police.Speed, answer.OtherWay, out _);
            Assert.That(Vector2.Distance(Road.OutOfLot(Lot, from.X, from.Z), new Vector2(on.X, on.Z)), Is.LessThan(3.5f), $"{ago}");
            Stand(job, new Vector3(8, 0, 15), BreakIn.Reacts + 0.2f);
            Assert.That(gone, Is.EqualTo(new[] { answer.Id }));
            Assert.That(job.Officers, Is.Empty, "it's not on its round and here as well");
        }
        Assert.That(sooner, Is.InRange(3, 20));
    }

    [Test]
    public void ACarThatsAfterSomebodyDoesntDropThemToAnswer()
    {
        var began = new DateTime(2026, 1, 5, 3, 0, 0, DateTimeKind.Utc);
        bool Answers(int ago, bool busy)
        {
            var job = new BreakIn(StandIns.For(Lot)) { StartHour = 2, PoliceTake = Take, StartedAt = began };
            job.PutOnBeat(Lot, new Patrols(Road.PerSquare) { Fixed = (PatrolKind.Car, began.AddSeconds(-ago)), IsBusy = _ => busy });
            job.OtherCalled(1);
            Stand(job, Hidden, 0.1f);
            return job.Answering != null;
        }
        Assert.That(Enumerable.Range(0, 20).Any(i => Answers(i * 10, false)));
        Assert.That(Enumerable.Range(0, 20).Any(i => Answers(i * 10, true)), Is.False);
    }

    [Test]
    public void ACarThatFindsThemBeforeItLeavesToAnswerStaysOnThem()
    {
        var began = new DateTime(2026, 1, 5, 3, 0, 0, DateTimeKind.Utc);
        int tried = 0;
        for (int ago = 0; ago < 200; ago += 10)
        {
            var job = new BreakIn(StandIns.For(Lot)) { StartHour = 2, PoliceTake = Take, StartedAt = began };
            job.PutOnBeat(Lot, new Patrols(Road.PerSquare) { Fixed = (PatrolKind.Car, began.AddSeconds(-ago)) });
            var gone = new List<int>();
            job.PulledOff = gone.Add;
            Stand(job, Hidden, 1);
            job.OtherCalled(1);
            Stand(job, Hidden, 0.1f);
            if (job.Answering is not { } answer || job.Officers.Count != 1) continue;
            tried++;
            Assert.That(job.SendAfter(job.Officers[0]));
            while (job.Time < answer.Leaves + 0.3f && !job.Over)
            {
                job.MoveRobber(new Vector3(-0.5f, 0, 200), 0, 0, 0, Dt); // nobody's catching them there
                Assert.That(job.Officers.Select(o => o.Id), Is.EqualTo(new[] { answer.Id }), "still there to be seen");
            }
            Assert.That((gone.Count, job.Answering == null), Is.EqualTo((0, true)));
        }
        Assert.That(tried, Is.GreaterThan(0));
    }

    [Test]
    public void TheCarKeepsToTheRoadAllTheWayIn([Values(0, 1, 5, 9, 30)] int lot, [Values] bool otherWay)
    {
        var van = StandIns.For(lot == 30 ? 31 : lot).Van;
        var last = Police.Coming(lot, van, 0, otherWay, out _);
        Assert.That((last - van - new Vector3(Police.StopsShort, 0, 0)).Length(), Is.LessThan(0.01f));
        for (float left = 0.25f; left < 300; left += 0.25f)
        {
            var at = Police.Coming(lot, van, left, otherWay, out _);
            Assert.That((at - last).Length(), Is.LessThan(0.8f), $"jumps {left} m out");
            Assert.That(Math.Abs(Road.From(Road.OutOfLot(lot, at.X, at.Z).X, Road.OutOfLot(lot, at.X, at.Z).Y).left), Is.LessThan(Road.Half));
            last = at;
        }
    }

    [Test]
    public void TheCarSteersInAndDoesntSlideOver([Values(0, 1, 5, 9)] int lot, [Values] bool otherWay)
    {
        // Issue 48: it was across the road in a third of a second, pointing straight ahead the whole way.
        const float dt = 1 / 60f;
        var van = StandIns.For(lot).Van;
        var last = Police.Coming(lot, van, 30, otherWay, out float yawWas); // any further out, and the bends change how fast it goes
        float crossing = 0, speedWas = Police.Speed;
        for (float left = 30 - Police.Speed * dt; left > 0; left -= Police.Speed * dt)
        {
            var at = Police.Coming(lot, van, left, otherWay, out float yaw);
            var went = at - last;
            float turned = Math.Abs(MathF.IEEERemainder(yaw - yawWas, 360)), speed = went.Length() / dt;
            if (went.Length() > 0.01f)
                Assert.That(Math.Abs(MathF.IEEERemainder(MathF.Atan2(went.X, went.Z) * 180 / MathF.PI - yaw, 360)), Is.LessThan(6), $"goes sideways {left} m out");
            Assert.That(turned, Is.LessThan(5), $"spins {left} m out");
            Assert.That(speed, Is.LessThan(Police.Speed * 1.6f));
            Assert.That(speed - speedWas, Is.LessThan(1.5f), "no leaps");
            if (Math.Abs(MathF.IEEERemainder(yaw - (otherWay ? 90 : 270), 360)) > 1) crossing += dt;
            Assert.That(Parking.Overlap(new Vector2(at.X, at.Z), yaw, new Vector2(van.X, van.Z), 90), Is.False, $"through the van {left} m out");
            (last, yawWas, speedWas) = (at, yaw, speed);
        }
        Assert.That(speedWas, Is.LessThan(1.5f), "and it's slowed down by the time it stops");
        Assert.That(crossing, Is.GreaterThan(0.7f));
    }

    [Test]
    public void StreetsThatKeepGettingRobbedFillUpAndQuietOnesDont()
    {
        const int side = Road.PerSquare;
        var began = new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);
        Patrols Town(char bad)
        {
            var patrols = new Patrols(side);
            if (bad != '0') patrols.HearTrouble(Enumerable.Range(-9, 120).Select(s => (Patrols.ShiftAt(began) + s, $"0{bad}")));
            return patrols;
        }
        float[] Seen(Patrols patrols)
        {
            var seen = new float[Road.Sides];
            var were = new Dictionary<int, Vector2>();
            for (int t = 0; t < 12 * 3600; t += 5)
            {
                var now = patrols.At(began.AddSeconds(t)).ToList();
                Assert.That(now.Select(o => o.Id), Is.Unique);
                foreach (var o in now)
                    if (o.Kind != PatrolKind.OnFoot && Road.StreetOfHouse(Road.HouseAt(Road.From(o.X, o.Z).along)) is >= 0 and var street) seen[street] += 5;
                var here = now.ToDictionary(o => o.Id, o => new Vector2(o.X, o.Z));
                foreach (var (id, at) in here)
                    if (were.TryGetValue(id, out var was)) Assert.That(Vector2.Distance(at, was), Is.LessThan(26));
                    else if (t > 0) Assert.That(Road.From(at.X, at.Y).along, Is.Not.InRange(now.First(o => o.Id == id).Kind == PatrolKind.OnFoot ? Road.FootWest + 10 : Road.WestEnd, Road.NorthEnd(side)), "nobody turns up out of thin air");
                were = here;
            }
            return seen;
        }
        float[] quiet = Seen(Town('0')), some = Seen(Town('1')), worst = Seen(Town('3'));
        TestContext.Out.WriteLine($"minutes of police cars on each street in 12 hours: {string.Join(" ", quiet.Select(s => s / 60))} | {string.Join(" ", some.Select(s => s / 60))} | {string.Join(" ", worst.Select(s => s / 60))}");
        Assert.That(some[1], Is.GreaterThan(quiet[1] * 1.3f));
        Assert.That(worst[1], Is.GreaterThan(some[1] * 1.5f));
        Assert.That(worst[1], Is.GreaterThan(worst[2] * 2));
        // Everybody works out the same ones.
        var (one, other) = (Town('3'), Town('3'));
        for (int t = 0; t < 7200; t += 60) Assert.That(one.At(began.AddSeconds(t)).Select(o => (o.Id, o.X, o.Z)), Is.EqualTo(other.At(began.AddSeconds(t)).Select(o => (o.Id, o.X, o.Z))));
    }

    [Test]
    public void TheServerCountsBreakInsAgainstTheirStreet()
    {
        string path = Path.Combine(Path.GetTempPath(), $"trouble-{Guid.NewGuid():N}.db");
        var database = new Database(path);
        _ = new Trouble(database);
        long before = Patrols.StartOf(Patrols.ShiftAt(DateTime.UtcNow)) - 600;
        void Robbed(int lot, long at) => database.Run("INSERT INTO street_crimes (at, lot) VALUES ($at, $lot)", c => c.ExecuteNonQuery(), ("$at", at), ("$lot", lot));
        for (int i = 0; i < 4; i++) Robbed(9, before);
        Robbed(0, before);
        for (int i = 0; i < 9; i++) Robbed(17, before - 5 * Trouble.Remembered);
        var patrols = new Patrols(Road.PerSquare);
        var now = new Trouble(database).For(patrols).Single(t => t.shift == Patrols.ShiftAt(DateTime.UtcNow));
        Assert.That(now.streets, Is.EqualTo("02"), "one's nothing, four's bad, and yesterday's forgotten");
        // The same house twice in a few minutes is one break-in.
        var trouble = new Trouble(database);
        trouble.Add(20);
        trouble.Add(20);
        Assert.That(database.Run("SELECT COUNT(*) FROM street_crimes WHERE lot = 20", c => (long)c.ExecuteScalar()!), Is.EqualTo(1));
    }

    [Test]
    public void TheBurglarsGameIsToldWhichCarIsComingOnceItTurnsAround()
    {
        var began = new DateTime(2026, 1, 5, 3, 0, 0, DateTimeKind.Utc);
        for (int ago = 0; ago < 200; ago += 10)
        {
            var referee = new Referee(StandIns.For(Lot), false, 2, "", Take);
            referee.Job.StartedAt = began;
            referee.Job.PutOnBeat(Lot, new Patrols(Road.PerSquare) { Fixed = (PatrolKind.Car, began.AddSeconds(-ago)) });
            var at = referee.Job.House.Start;
            string Wait(float seconds) => string.Concat(Enumerable.Range(0, (int)(seconds * 10)).Select(_ => referee.Hear(FormattableString.Invariant($"move 0.1 {at.X} {at.Y} {at.Z} 0 0 0"), 1)));
            Wait(1);
            referee.Job.OtherCalled(1);
            Assert.That(Wait(BreakIn.Reacts - 1), Does.Not.Contain("answer").And.Not.Contain("alarm -1 9"), "nobody knows yet");
            if (referee.Job.Answering is not { } answer || referee.Job.PoliceAt - answer.Leaves < 3) continue;
            string then = Wait(2);
            Assert.That(then.Split('\n').Count(l => l.StartsWith($"answer {answer.Id} ")), Is.EqualTo(1));
            Assert.That(then.Split('\n').Single(l => l.StartsWith("alarm")), Does.EndWith(" quiet"));
            return;
        }
        Assert.Fail("no car ever answered");
    }

    [Test]
    public void EverybodyOnTheStreetSeesTheNeighborAtTheWindow()
    {
        using var server = new TestServer(null, "--testHour", "20", "--testResidents", "true");
        var (burglar, other) = (server.Join("Burglar"), server.Join("Other"));
        server.Sql("UPDATE houses SET lot = 90 WHERE account = $0", server.Join("Far away").Id);
        int today = (int)(DateTime.Now.Date - DateTime.UnixEpoch).TotalDays;
        bool Free(int l) => l != burglar.Lot && l != other.Lot && l != 90 && Business.On(l) == null;
        bool Hears(int l) => Free(l) && Residents.IsHome(l, today, 20);
        int home = Enumerable.Range(0, 60).First(l => Free(l) && !Residents.IsHome(l, today, 20) && BreakIn.LotsBy(l).Any(Hears));
        string id = burglar.Need("POST", $"/street/{home}/rob").GetProperty("id").GetString();
        var plan = new BreakIn(StandIns.For(home));
        int window = Enumerable.Range(0, plan.Windows.Count).First(i => plan.Windows[i].Y == 0 && plan.Windows[i].AlongX && plan.Windows[i].Center.Z < 6);
        var (from, to) = (StandIns.For(home).Start, plan.Windows[window].Center - Vector3.UnitZ * 0.7f);
        to.Y = 0;
        int steps = (int)((to - from).Length() / 0.3f) + 1, number = 0;
        for (int i = 1; i <= steps; i++)
        {
            var at = Vector3.Lerp(from, to, i / (float)steps);
            string told = burglar.Need("POST", "/robbery/" + id, new { number = ++number, text = FormattableString.Invariant($"move 0.1 {at.X} {at.Y} {at.Z} 0 0 0") + (i == steps ? $"\nwindow {window}" : "") }).GetProperty("reply").GetString();
            Assert.That(told, Does.Not.Contain("back "), $"refused at step {i} of {steps}");
            System.Threading.Thread.Sleep(100); // nobody walks faster than the clock
        }
        var here = other.Need("POST", "/street/here", new { how = "foot", time = 1.0, x = 20, y = 0, z = 0, yaw = 0, pitch = 0, flags = 0, vanX = 20, vanZ = 0, vanYaw = 0 });
        var looking = here.GetProperty("looking").EnumerateArray().Select(l => l.GetInt32()).ToList();
        Assert.That(looking, Is.Not.Empty);
        Assert.That(looking, Is.SubsetOf(BreakIn.LotsBy(home).Where(Hears).ToList()));
        Assert.That((here.GetProperty("called").ValueKind, here.GetProperty("trouble").ValueKind), Is.EqualTo((JsonValueKind.Array, JsonValueKind.Array)));
    }
    [Test]
    public void TheSecondCarAndTheWagonKeepToTheRoadToo([Values(BreakIn.SecondCar, 7, BreakIn.SecondCar + 7)] float behind)
    {
        // Issues 22 and 48: they came in on a straight line from the van, which on a corner lot is through people's yards.
        for (int lot = 0; lot < 40; lot++)
        {
            var van = new HouseLayout().Van;
            var last = Police.Coming(lot, van, 0, false, out float yawWas, behind);
            Vector2 On(Vector3 at) => Road.OutOfLot(lot, at.X, at.Z);
            var first = On(Police.Coming(lot, van, 0, false, out _));
            Assert.That(Vector2.Distance(On(last), first), Is.InRange(behind * 0.7f, behind * 1.5f), $"lot {lot}");
            for (float left = 0.1f; left < 90; left += 0.1f)
            {
                var at = Police.Coming(lot, van, left, false, out float yaw, behind);
                var (_, side) = Road.From(On(at).X, On(at).Y);
                Assert.That(Math.Abs(side), Is.LessThan(Road.Half - 0.9f), $"lot {lot}, off the road {left} m out");
                Assert.That((at - last).Length(), Is.LessThan(0.4f), $"lot {lot} jumps {left} m out");
                Assert.That(Math.Abs(MathF.IEEERemainder(yaw - yawWas, 360)), Is.LessThan(5), $"lot {lot} spins {left} m out");
                (last, yawWas) = (at, yaw);
            }
        }
    }

    [Test]
    public void OneOfOursComesRoundWhileTheVansAtHomeAndTheOwnerIsnt()
    {
        // Issue 70: a van parked outside counted as somebody being there to see it.
        using var server = new TestServer(null, "--testBurglars", "true", "--testBurglar", "1");
        var owner = server.Join("Owner");
        owner.MoveIn(HouseFile.Write(StandIns.For(1)));
        var (van, yaw) = Parking.Outside(owner.Lot);
        var (along, left) = Road.From(van.X, van.Y);
        var far = Enumerable.Range(0, 24).Select(l => Road.Lot(l).at).OrderByDescending(at => Vector2.Distance(at, Road.Lot(owner.Lot).at)).First();
        void Stand(Vector2 at) => owner.Need("POST", "/street/here", new { how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = Road.From(at.X, at.Y).along, y = 0, z = Road.From(at.X, at.Y).left, yaw = 0, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = yaw });
        long Tapes() => (long)server.Sql("SELECT COUNT(*) FROM robberies WHERE owner = $0 AND robber < 0", owner.Id)[0][0];
        Stand(van);
        owner.Need("POST", "/home", new { home = false });
        for (int i = 0; i < 48; i++, Thread.Sleep(250)) Stand(van);
        Assert.That(Tapes(), Is.Zero, "not while they're right outside");
        for (int i = 0; i < 80 && Tapes() == 0; i++, Thread.Sleep(250)) Stand(far);
        Assert.That(Tapes(), Is.EqualTo(1));
    }
}
