using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The police after a van (docs/plan-cops.md, step 6). The van here drives the way the game's does.</summary>
public sealed class CarChaseTests
{
    const float Dt = 0.05f;

    static readonly HouseLayout[] Houses = [.. Enumerable.Range(0, 64).Select(l => StandIns.For(l))];

    static bool IsSolid(Vector2 at)
    {
        var (along, left) = Road.From(at.X, at.Y);
        int house = Road.HouseAt(along);
        if (house < 0 || house >= 32 || Math.Abs(left) < Road.ToLot) return false;
        int lot = house * 2 + (left > 0 ? 0 : 1);
        var p = Road.InLot(lot, at.X, at.Y);
        return Houses[lot]?.IsInside(new Vector3(p.X, 0.5f, p.Y)) == true;
    }

    /// <summary>Speeds up, brakes, turns, and scrapes along the curb like StreetPlayer's.</summary>
    sealed class Van
    {
        public Vector2 At;
        public float Yaw, Speed, Gas = 1, Top = 10;
        public int Way = 1, Scrapes;
        public float Along => Road.From(At.X, At.Y).along;
        public float Line; // how far it cuts in at the bends
        public bool Dodges = true;
        public float? To; // where it's off to, by the shortest way, side roads and all

        /// <summary>Slows down for a corner, or it'd never get round it.</summary>
        void Follow(float to)
        {
            var (then, way) = ShortWay.On(Along, to, 12);
            float bend = Math.Abs(((Road.Turned(then, way > 0 ? 90 : 270) - Yaw) % 360 + 540) % 360 - 180);
            if (bend > 40 && Speed > 4.5f) Speed -= 0.6f;
        }

        public Van(float along, int way = 1) => (At, Way, Yaw) = (Road.At(along, -way), way, Road.Turned(along, way > 0 ? 90 : 270));

        public void Drive(float dt, CarChase chase)
        {
            float ahead = Along + Way * (4 + Speed * 0.55f);
            bool blocked = Dodges && chase.Cars.Any(c => c.Blocks && Vector2.Distance(c.At, At) < 45 && Vector2.Dot(c.At - At, Road.At(ahead, 0) - At) > 0);
            if (To is { } goal)
            {
                ahead = ShortWay.On(Along, goal, 3 + Speed * 0.4f).along;
                Follow(goal);
                if (ShortWay.Far(Along, goal) < 3) Gas = 0;
            }
            float half = Road.HalfAt(ahead) - 0.4f;
            var to = Road.At(ahead, blocked ? half * (Line > 0 ? 1 : -1) : Line) - At;
            float off = ((MathF.Atan2(to.X, to.Y) * 180 / MathF.PI - Yaw) % 360 + 540) % 360 - 180;
            float wheel = Math.Clamp(off / 20, -1, 1);
            Speed = Gas > 0 ? Math.Min(Top, Speed + 5 * dt) : Math.Max(0, Speed - 12 * dt);
            float yaw = Yaw + wheel * Speed / 4.2f * 180 / MathF.PI * (1 - Speed / 22) * dt;
            var at = At + new Vector2(MathF.Sin(yaw * MathF.PI / 180), MathF.Cos(yaw * MathF.PI / 180)) * Speed * dt;
            if (chase.Cars.Any(c => Parking.Overlap(at, yaw, c.At, c.Yaw) && !Parking.Overlap(At, Yaw, c.At, c.Yaw)))
            {
                Speed = 0;
                return;
            }
            var (along, left) = Road.From(at.X, at.Y);
            if (!Road.IsTarmac(at, -0.3f))
            {
                Scrapes++;
                Speed = Math.Max(0, Speed - 12 * dt);
                at = Road.At(along, Math.Sign(left) * (Road.HalfAt(along) - 0.3f));
            }
            (At, Yaw) = (at, yaw);
        }
    }

    static CarChase.Quarry Driving(Van van) => new() { Driving = true, Van = van.At, VanYaw = van.Yaw };

    /// <summary>One car by the van, whose driver has to run back to it first.</summary>
    static (CarChase chase, Van van) Start(float along = 30, int way = 1, float wait = 3)
    {
        var van = new Van(along, way);
        var chase = new CarChase();
        var behind = new Van(along - way * 6.5f, way);
        chase.Join(1, behind.At, behind.Yaw, wait);
        return (chase, van);
    }

    [Test, Explicit("Prints how it goes, for tuning")]
    public void Watch()
    {
        foreach (var (name, top, line) in new[] { ("well", 10f, -1.5f), ("ok", 10f, 0f), ("wide", 10f, 1.5f), ("9.3", 9.3f, -1f), ("slow", 8.5f, -1f) })
        {
            var ends = new List<string>();
            foreach (int way in new[] { 1, -1 })
                foreach (int house in Enumerable.Range(0, 32).Where(h => h % 3 == 0))
                {
                    var (chase, van) = Start(Road.PlotStart(house) + 11, way);
                    (van.Top, van.Line) = (top, line);
                    float t = 0;
                    for (; t < 240 && !chase.Over; t += Dt)
                    {
                        if (way < 0 && van.Along < Road.WestEnd + 8) van.Gas = 0;
                        van.Drive(Dt, chase);
                        chase.Run(Dt, false, Driving(van), IsSolid, (v, w) => (2, Road.At(van.Along + w * 160, w), Road.Turned(van.Along + w * 160, w > 0 ? 270 : 90)));
                    }
                    ends.Add($"{(chase.End == CarChase.Ending.Lost ? "lost" : chase.Over ? "got" : "-")}{t:0}");
                }
            TestContext.Out.WriteLine($"Behind {name}: lost {ends.Count(e => e[0] == 'l')} got {ends.Count(e => e[0] == 'g')}: {string.Join(" ", ends)}");
        }
        foreach (var (name, top, line, backup) in new[] { ("well", 10f, -1.5f, false), ("ok", 10f, 0f, false), ("wide", 10f, 1.5f, false), ("9.3", 9.3f, -1f, false), ("slow", 8.5f, -1f, false), ("well, 2 cars", 10f, -1.5f, true) })
        {
            var (chase, van) = Start();
            (van.Top, van.Line) = (top, line);
            var line_ = new System.Text.StringBuilder();
            float t = 0;
            for (; t < 240 && !chase.Over; t += Dt)
            {
                van.Drive(Dt, chase);
                chase.Run(Dt, false, Driving(van), IsSolid, true ? (v, way) => (2, Road.At(van.Along + way * 160, way), Road.Turned(van.Along + way * 160, way > 0 ? 270 : 90)) : null);
                if ((int)(t / 5) != (int)((t + Dt) / 5)) line_.Append($" {Vector2.Distance(van.At, chase.Cars[0].At):0}{(chase.Sees ? "" : "*")}");
            }
            TestContext.Out.WriteLine($"{name}: {chase.End} after {t:0} s, {van.Along - 30:0} m, {van.Scrapes} scrapes. Behind:{line_}");
        }
    }

    static CarChase.Quarry OnFoot(Van van, Vector2? feet) => new() { Van = van.At, VanYaw = van.Yaw, Feet = feet };

    /// <summary>Drives until it's over, or for this long.</summary>
    static float Go(CarChase chase, Van van, float most, Action<float> each = null)
    {
        float t = 0;
        for (; t < most && !chase.Over; t += Dt)
        {
            van.Drive(Dt, chase);
            chase.Run(Dt, false, Driving(van), IsSolid);
            each?.Invoke(t);
        }
        return t;
    }

    [Test]
    public void TheShortWayTurnsOffWhereTheRoadCrossesItself()
    {
        // Straight over the crossing, instead of all the way round the square.
        float before = Road.CrossingIn(0) - 10, after = Road.CrossingOut(0) + 15;
        Assert.That(ShortWay.Far(before, after), Is.EqualTo(25).Within(0.1f));
        Assert.That(ShortWay.Far(after, before), Is.EqualTo(25).Within(0.1f));
        // Just inside the square on the way out is nearer backward than forward.
        Assert.That(ShortWay.On(before, Road.CrossingOut(0) - 20, 15), Is.EqualTo((Road.CrossingOut(0) - 5, -1)));
        for (float a = -30; a < 900; a += 61)
            for (float b = -30; b < 900; b += 47)
            {
                var way = ShortWay.Between(a, b);
                Assert.That(ShortWay.Far(a, b), Is.LessThanOrEqualTo(Math.Abs(a - b) + 0.01f));
                Assert.That((way[0].from, way[^1].to), Is.EqualTo((a, b)));
                for (int i = 1; i < way.Count; i++)
                {
                    var (off, on) = (way[i - 1].to, way[i].from);
                    if (Road.Junctions.Any(j => (j.A, j.B) == (off, on) || (j.B, j.A) == (off, on))) continue; // some are a few meters over
                    Assert.That(Vector2.Distance(Road.At(off, 0), Road.At(on, 0)), Is.LessThan(0.1f), $"{a} to {b} jumps");
                }
            }
    }

    // Side roads

    static Road.Side Named(string name) => Road.SideRoads.First(s => s.Name == name);

    static float Joins(float along) => Road.Junctions.First(j => j.B == along).A;

    [TestCase("Shortcut Alley")]
    [TestCase("Back Door Drive")]
    public void AVanThatTurnsDownASideRoadIsFollowedDownIt(string name)
    {
        var side = Named(name);
        var (chase, van) = Start(Joins(side.Starts) - 45);
        (van.Top, van.To) = (6.5f, side.Starts + side.Length * 0.6f);
        bool turned = false;
        Go(chase, van, 60, _ =>
        {
            Assert.That(Road.IsTarmac(chase.Cars[0].At, 1.2f));
            turned |= Road.SideAt(Road.From(chase.Cars[0].At.X, chase.Cars[0].At.Y).along) == side;
        });
        Assert.That(turned, "the car went down it too");
        Assert.That(chase.End, Is.EqualTo(CarChase.Ending.InVan));
    }

    [TestCase("Wrong Turn")]
    [TestCase("Gas Can Court")]
    public void ADeadEndIsTheEndOfIt(string name)
    {
        var side = Named(name);
        var (chase, van) = Start(Joins(side.Starts) - 50);
        van.To = side.Ends;
        Go(chase, van, 90);
        Assert.That(chase.End, Is.EqualTo(CarChase.Ending.InVan));
    }

    [Test]
    public void ACarThatCanGetThereFirstByAnotherRoadCutsThemOff()
    {
        // The van's going the long way round the square, and the second car's at the top of the alley.
        var alley = Named("Shortcut Alley");
        float bottom = Joins(alley.Ends);
        var (chase, van) = Start(20);
        van.Top = 8;
        var at = Road.At(alley.Starts + 60, -1);
        chase.Join(2, at, Road.Turned(alley.Starts + 60, 90), backup: true);
        bool wentDown = false, inFront = false;
        Go(chase, van, 40, _ =>
        {
            float along = Road.From(chase.Cars[1].At.X, chase.Cars[1].At.Y).along;
            wentDown |= Road.SideAt(along) == alley && along > alley.Starts + 100;
            inFront |= Road.IsMain(along) && along > van.Along + 10 && along < bottom + 30;
        });
        Assert.That((wentDown, inFront), Is.EqualTo((true, true)));
    }

    static IEnumerable<TestCaseData> OutThere() => Road.SideRoads.Where(s => s.Index > 4).Select(s => (s.Name, s.Starts, s.Length)).Concat(Road.WestStreets.Skip(1).Select(w => (w.name, w.from, w.to - w.from)))
        .Select(r => new TestCaseData(r.Item2 + r.Item3 / 2).SetArgDisplayNames(r.Item1));

    /// <summary>They run for town with one behind them, and another's sent from up ahead or behind, the way the server does it. It drives there by road.</summary>
    [TestCaseSource(nameof(OutThere))]
    public void HelpComesFromTheRightWay(float along)
    {
        var (chase, van) = Start(along, ShortWay.On(along, 0, 5).way, wait: 2);
        (van.Top, van.To) = (8.5f, 0);
        int sent = 0;
        bool blocked = false;
        float apart = 0;
        (int, Vector2, float)? More(Vector2 at, int way)
        {
            foreach (int side in new[] { way, -way })
                for (float off = 150; off <= 330; off += 30)
                    if (Road.Step(Road.From(at.X, at.Y).along, side, off) is { } there && !(Road.IsMain(there.along) && there.along < Road.WestEnd + 5))
                        return (2 + sent++, Road.At(there.along, there.way), Road.Turned(there.along, there.way > 0 ? 270 : 90));
            return null;
        }
        var were = new Dictionary<int, Vector2>();
        var near = new Dictionary<int, float>();
        for (float t = 0; t < 110 && !chase.Over; t += Dt)
        {
            van.Drive(Dt, chase);
            chase.Run(Dt, false, Driving(van), IsSolid, More);
            foreach (var car in chase.Cars)
            {
                if (were.TryGetValue(car.Id, out var was)) Assert.That(Vector2.Distance(was, car.At), Is.LessThan(1.2f), "it drives, and doesn't jump");
                Assert.That(Road.IsTarmac(car.At, 1.2f), $"on the road, {t:0} seconds in, at {car.At}");
                were[car.Id] = car.At;
                if (car.Id == 2 && apart == 0) apart = Vector2.Distance(car.At, van.At);
                blocked |= car.Id > 1 && car.Blocks;
                near[car.Id] = Math.Min(near.GetValueOrDefault(car.Id, float.MaxValue), Vector2.Distance(car.At, van.At));
            }
        }
        Assert.That(sent, Is.GreaterThan(0), "another one was sent");
        // Or the first one had them before it could, with this one most of the way there.
        bool closing = chase.End == CarChase.Ending.InVan && were.ContainsKey(2) && Vector2.Distance(were[2], van.At) < 0.6f * apart;
        Assert.That(closing || blocked || near.Any(n => n.Key > 1 && n.Value < 25), $"and it got there, or shut the road ahead of them: {string.Join(", ", near)}");
    }

    [Test]
    public void ACarOnASideRoadLeavesByTheMainOne()
    {
        foreach (var side in Road.SideRoads)
        {
            var chase = new CarChase();
            var from = side.Starts + side.Length / 2;
            var car = chase.Join(1, Road.At(from, -1), Road.Turned(from, 90));
            chase.CallOff();
            float t = 0;
            for (; t < 85 && !Road.IsMain(Road.From(car.At.X, car.At.Y).along); t += Dt) chase.Run(Dt, false, default, IsSolid, null, _ => true);
            Assert.That(t, Is.LessThan(80), side.Name);
        }
    }

    [Test, Explicit("Prints a few that use side roads, for tuning")]
    public void WatchSideRoads()
    {
        var alley = Named("Shortcut Alley");
        foreach (var (name, start, to, top, backup) in new[] { ("alley", Joins(alley.Starts) - 45, alley.Starts + alley.Length * 0.6f, 9.5f, false), ("back", Joins(Named("Back Door Drive").Starts) - 45, Named("Back Door Drive").Starts + 120, 9.5f, false), ("cut off", 20f, 0f, 8f, true) })
        {
            var (chase, van) = Start(start);
            van.Top = top;
            if (to != 0) van.To = to;
            if (backup) chase.Join(2, Road.At(alley.Starts + 60, -1), Road.Turned(alley.Starts + 60, 90), backup: true);
            Go(chase, van, 50, t =>
            {
                if ((int)t == (int)(t + Dt)) return;
                string Where(Vector2 at) => Road.From(at.X, at.Y) is var (along, left) ? $"{Road.NameAt(along)} {along - (Road.SideAt(along)?.Starts ?? 0):0}/{left:0.0}" : "";
                TestContext.Out.WriteLine($"{name} T {t:0} van {Where(van.At)} v {van.Speed:0.0} scrapes {van.Scrapes} | {string.Join(" | ", chase.Cars.Select(c => $"{Where(c.At)} v {c.Speed:0.0} {c.Cop}{(c.Blocks ? " blocks" : "")}"))}{(chase.Sees ? "" : " blind")}");
            });
            TestContext.Out.WriteLine($"{name}: {chase.End}");
        }
    }

    [Test, Explicit("Prints one up close, for tuning")]
    public void WatchClose()
    {
        var (chase, van) = Start();
        van.Top = 7;
        Go(chase, van, 60, t =>
        {
            if (t < 25 || (int)(t / 0.4f) == (int)((t + Dt) / 0.4f)) return;
            var c = chase.Cars[0];
            float turn = van.Yaw * MathF.PI / 180;
            var ahead = new Vector2(MathF.Sin(turn), MathF.Cos(turn));
            var to = c.At - van.At;
            TestContext.Out.WriteLine($"T {t:0.0} van {van.Along:0} left {Road.From(van.At.X, van.At.Y).left:0.0} v {van.Speed:0.0}/{chase.VanSpeed:0.0} | car ahead {Vector2.Dot(to, ahead):0.0} right {to.X * ahead.Y - to.Y * ahead.X:0.0} v {c.Speed:0.0} turned {((c.Yaw - van.Yaw) % 360 + 540) % 360 - 180:0} {c.Cop}");
        });
    }

    [Test]
    public void DrivingWellLosesThemAndDawdlingDoesNot()
    {
        var (chase, van) = Start();
        van.Line = -1.5f;
        float took = Go(chase, van, 240);
        Assert.That((chase.End, took), Is.EqualTo((CarChase.Ending.Lost, took)));
        Assert.That(took, Is.InRange(15, 200));

        (chase, van) = Start();
        van.Top = 7;
        Go(chase, van, 240);
        Assert.That(chase.End, Is.EqualTo(CarChase.Ending.InVan), "slower than that, and they're round in front");
    }

    [Test]
    public void AStoppedVanGetsItsDoorOpenedButNotAtOnce()
    {
        var (chase, van) = Start();
        van.Gas = 0;
        float took = Go(chase, van, 30);
        Assert.That(chase.End, Is.EqualTo(CarChase.Ending.InVan));
        Assert.That(took, Is.InRange(3 + CarChase.Drags, 10));
        Assert.That(chase.Cars[0].Holds && chase.Cars[0].Cop == CarChase.CopIs.Out);
    }

    [Test]
    public void PullingAwayWithACopAtTheDoorLeavesThemStanding()
    {
        var (chase, van) = Start();
        van.Gas = 0;
        for (float t = 0; t < 30 && !chase.Cars[0].Holds; t += Dt) Go(chase, van, Dt / 2);
        Assert.That(chase.Cars[0].Holds && !chase.Over);
        van.Gas = 1;
        bool back = false;
        Go(chase, van, 6, _ => back |= chase.Cars[0].Cop == CarChase.CopIs.GoingBack);
        Assert.That((back, chase.End), Is.EqualTo((true, CarChase.Ending.Going)));
        Go(chase, van, 6);
        Assert.That(chase.Cars[0].Speed, Is.GreaterThan(3), "and then they're after it again");
    }

    [Test]
    public void BailingOutCostsTheVanAndTheyRunForYou()
    {
        var (chase, van) = Start();
        Go(chase, van, 6);
        van.Gas = 0;
        Go(chase, van, 1);
        // Out, and off down the sidewalk.
        var (along, left) = Road.From(van.At.X, van.At.Y);
        float ran = 0;
        for (float t = 0; t < 40 && !chase.Over; t += Dt)
        {
            if (chase.HasVan) ran += 3 * Dt; // not fast enough
            chase.Run(Dt, false, OnFoot(van, Road.At(along + 3 + ran, 5)), IsSolid);
        }
        Assert.That((chase.HasVan, chase.End), Is.EqualTo((true, CarChase.Ending.OnFoot)));
    }

    [Test]
    public void GoingIndoorsOnlySavesYouAndNotTheVan()
    {
        var (chase, van) = Start();
        Go(chase, van, 6);
        for (float t = 0; t < 40 && !chase.Over; t += Dt) chase.Run(Dt, false, OnFoot(van, null), IsSolid);
        Assert.That((chase.HasVan, chase.End), Is.EqualTo((true, CarChase.Ending.Lost)));
    }

    [Test]
    public void TurningTheGameOffIsNoWayOut()
    {
        var (chase, van) = Start();
        Go(chase, van, 6);
        chase.Run(Dt, false, new CarChase.Quarry { Driving = true, Van = van.At, Gone = true }, IsSolid);
        Assert.That(chase.End, Is.EqualTo(CarChase.Ending.InVan));
    }

    [Test]
    public void NobodyChasesAVanThatNeverLeft()
    {
        var (chase, van) = Start();
        for (float t = 0; t < 25; t += Dt) chase.Run(Dt, false, OnFoot(van, null), IsSolid);
        Assert.That((chase.Started, chase.HasVan, chase.End), Is.EqualTo((false, false, CarChase.Ending.Lost)));
    }

    [Test]
    public void TheyNeverJumpOrLeaveTheRoadAndTheyAllGoHomeAfter()
    {
        foreach (int way in new[] { 1, -1 })
            foreach (int house in new[] { 5, 9, 15, 20 })
            {
                var (chase, van) = Start(Road.PlotStart(house) + 11, way);
                (van.Line, van.Top) = (house % 2 == 0 ? 1 : -1, 9.5f);
                var was = new Dictionary<int, Vector2>();
                bool blocked = false;
                void Check()
                {
                    foreach (var car in chase.Cars)
                    {
                        if (was.TryGetValue(car.Id, out var before)) Assert.That(Vector2.Distance(before, car.At), Is.LessThan(1.2f), $"house {house}, way {way}");
                        was[car.Id] = car.At;
                        Assert.That(Math.Abs(Road.From(car.At.X, car.At.Y).left), Is.LessThan(Road.Edge));
                        blocked |= car.Blocks;
                    }
                }
                for (float t = 0; t < 90 && !chase.Over; t += Dt)
                {
                    if (way < 0 && van.Along < Road.WestEnd + 8) van.Gas = 0;
                    van.Drive(Dt, chase);
                    chase.Run(Dt, false, Driving(van), IsSolid, (_, w) => van.Along + w * 160 < Road.WestEnd ? null : (2, Road.At(van.Along + w * 160, w), Road.Turned(van.Along + w * 160, w > 0 ? 270 : 90)));
                    Check();
                }
                if (!chase.Over) chase.Run(Dt, false, new CarChase.Quarry { Gone = true, Van = van.At }, IsSolid);
                for (float t = 0; t < 100 && !chase.Done; t += Dt)
                {
                    chase.Run(Dt, false, default, IsSolid, null, _ => true); // with somebody watching the whole time
                    Check();
                }
                Assert.That(chase.Done, "they leave");
            }
    }

    // Leaving the house

    static BreakIn WithPolice(out Vector3 van, float take = 5)
    {
        var job = new BreakIn(StandIns.For(5)) { StartHour = 21, PoliceTake = take };
        van = job.House.Van + new Vector3(0, 0, 1.6f);
        job.MoveRobber(van, 0, 0, 0, Dt);
        return job;
    }

    [Test]
    public void DrivingOffInFrontOfThemStartsItAndTheirCarGoes()
    {
        var job = WithPolice(out var van);
        job.HearAlarm(0, 5);
        while (!job.PoliceHere && !job.Over) job.MoveRobber(van, 0, 0, 0, Dt);
        Assert.That(job.TryDriveOff());
        Assert.That(job.Pursued);
        job.Leave(0);
        var car = job.CarAfterThem();
        Assert.That(car, Is.Not.Null);
        Assert.That(Vector3.Distance(car.Value.at, job.House.Van), Is.EqualTo(Police.StopsShort).Within(0.1f));
        Assert.That(car.Value.wait, Is.InRange(0.5f, 7));
        job.AllGoAfterThem();
        Assert.That(job.StillGoing, Is.False, "there's nobody left in there");
    }

    [Test]
    public void LeavingBeforeTheyGetThereIsStillACleanGetaway()
    {
        var job = WithPolice(out var van);
        job.HearAlarm(0, 60);
        for (float t = 0; t < 3; t += Dt) job.MoveRobber(van, 0, 0, 0, Dt);
        Assert.That(job.TryDriveOff());
        Assert.That((job.Pursued, job.CarAfterThem()), Is.EqualTo((false, ((Vector3, float, float, int)?)null)));
    }

    // On the server

    static JsonElement Here(Player p, string how, Vector2 van, float yaw)
    {
        var (along, left) = Road.From(van.X, van.Y);
        return p.Need("POST", "/street/here", new { how, time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = yaw, moves = 0 });
    }

    [Test]
    public void DroppingYourGuardAtTheWheelCostsYouTheLot()
    {
        using var server = new TestServer(null, "--rules:policePercent", "25");
        var (owner, robber, neighbor) = (server.Join("Owner"), server.Join("Robber"), server.Join("Neighbor"));
        var house = DemoHouse.Create();
        house.Proved = true;
        owner.MoveIn(HouseFile.Write(house));
        var body = robber.Rob(owner);
        ServerTests.WalkIn(body);
        ServerTests.StealJewelry(body);
        foreach (var (x, z) in new[] { (9.4f, 5.5f), (9.4f, 4f), (8.5f, 2.2f), (8.5f, 1.2f), (8.5f, -4.5f), (5f, -4.5f), (5f, -3.5f) })
            for (int tries = 0; tries < 3 && !body.Walk(x, z); tries++) { }
        var (at, yaw) = Parking.Outside(owner.Lot);
        bool Arrived() => Here(neighbor, "foot", at, yaw).GetProperty("police").EnumerateArray().Any(p => p.GetProperty("lot").GetInt32() == owner.Lot && p.GetProperty("cops").GetArrayLength() > 0);
        for (var waited = System.Diagnostics.Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 60 && !Arrived();) body.Stay(0.1f);
        Here(robber, "van", at, yaw); // or they've never been heard from, and count as gone
        Assert.That(body.Send("drive"), Has.Some.StartsWith("over Escaped"));
        int cash = robber.Need("GET", "/money").GetProperty("vault").GetInt32();
        Assert.That(robber.Need("GET", "/money").GetProperty("van").GetString(), Is.Not.Empty);

        int bounty = (int)(long)server.Sql("SELECT bounty FROM money WHERE account = $0", robber.Id)[0][0];
        Assert.That(bounty, Is.EqualTo(house.Loot[ServerTests.Jewelry].Value * Shop.BountyPercent / 100));

        // At the wheel, and going nowhere.
        var mine = Here(robber, "van", at, yaw);
        Assert.That((mine.GetProperty("chase").GetProperty("on").GetBoolean(), mine.GetProperty("heat").GetInt32()), Is.EqualTo((true, 3)));
        var car = Here(neighbor, "foot", at, yaw).GetProperty("cars").EnumerateArray().Single();
        Assert.That((car.GetProperty("lot").GetInt32(), car.GetProperty("after").GetInt32() != 0), Is.EqualTo((owner.Lot, true)), "everybody sees it");
        Assert.That(robber.Ask("POST", "/money", new { what = "unload", amount = 1 }).status, Is.EqualTo(400));
        // Or, now and then, saying they're way up the road, which gets them nowhere.
        int said = 0;
        for (var waited = System.Diagnostics.Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 25 && mine.GetProperty("chase").GetProperty("on").GetBoolean(); Thread.Sleep(100)) mine = Here(robber, "van", said++ % 4 == 3 ? at + new Vector2(150, 0) : at, yaw);
        Assert.That((mine.GetProperty("chase").GetProperty("on").GetBoolean(), mine.GetProperty("chase").GetProperty("how").GetString()), Is.EqualTo((false, "busted")));
        Assert.That(cash - robber.Need("GET", "/money").GetProperty("vault").GetInt32(), Is.EqualTo(bounty), "that's settled there and then, and they pay the fine on the way out");
        Assert.That(server.Sql("SELECT bounty FROM money WHERE account = $0", robber.Id)[0][0], Is.EqualTo(0L));
        Assert.That(Here(robber, "foot", at, yaw).GetProperty("cell").GetProperty("on").GetBoolean());
        robber.Need("POST", "/station/pay");
        var after = robber.Need("GET", "/money");
        Assert.That((after.GetProperty("van").GetString(), cash - after.GetProperty("vault").GetInt32()), Is.EqualTo(("", bounty + Shop.Fine)), "their first, so it's the plain fine");
    }
}
