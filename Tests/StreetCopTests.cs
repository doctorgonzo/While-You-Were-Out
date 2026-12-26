using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Police on the street taking an interest in people who haven't done anything (docs/plan-cops.md, step 4).</summary>
public sealed class StreetCopTests
{
    const long You = 1;

    /// <summary>One cop who'd stand still, and somebody in front of them.</summary>
    sealed class Street
    {
        public readonly StreetChases Chases = new();
        public Officer Cop;
        public Vector2 At;
        public Looks Looks;
        public bool Dark, Painting;
        public Func<Vector2, bool> Solid = _ => false;
        public int Caught;
        DateTime _now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        public Street(PatrolKind kind = PatrolKind.OnFoot, float ahead = 15)
        {
            var (from, to) = (Road.At(40, -1), Road.At(40 + ahead, -4.75f));
            At = to;
            Cop = new Officer { Id = 7, Kind = kind, X = from.X, Z = from.Y, Yaw = 90, Heading = 90 };
        }

        public Chase Off => Chases.Now.FirstOrDefault() is { } c ? new Chase(c) : null;
        public sealed record Chase(StreetChases.Chase Now);

        public void Run(float seconds, float speed = 0)
        {
            for (float t = 0; t < seconds; t += 0.1f)
            {
                At += new Vector2(speed * 0.1f, 0);
                Chases.Run(_now = _now.AddSeconds(0.1), Dark, [Cop], Painting ? [(You, At)] : [], _ => At, Solid, _ => (Caught, Painting) = (Caught + 1, false), [(You, At)], _ => Looks);
            }
        }

        /// <summary>0 is nothing, 1 is being watched, 2 is followed, and 3 is chased.</summary>
        public int Heat => Chases.Now.FirstOrDefault(c => !c.GoingBack) is { } c ? c.Following ? 2 : 3 : Chases.Watched.Any() ? 1 : 0;
    }

    [Test]
    public void AHouseInTheWayIsSomethingToGoAround()
    {
        var street = new Street { Painting = true };
        street.Run(0.6f);
        Assert.That(street.Heat, Is.EqualTo(3));
        // Three walls of a building, open toward the cop, with whoever they're after behind it. Running straight at them goes nowhere.
        Vector2 cop = new(street.Cop.X, street.Cop.Z), middle = (cop + street.At) / 2;
        street.Solid = p => p.X > middle.X && p.X < middle.X + 2 && Math.Abs(p.Y - cop.Y) < 5 || p.X > middle.X - 4 && p.X < middle.X + 2 && Math.Abs(p.Y - cop.Y) is > 4 and < 5;
        street.Run(6);
        Assert.That(street.Caught, Is.EqualTo(1));
    }

    /// <summary>Somebody painting in the back corner of a yard, and a cop on the sidewalk who's seen them. Returns how it went.</summary>
    static (bool caught, bool through, float moved) Hide(HouseLayout house, int lot, Vector2 spot, Vector2 from)
    {
        HouseLayout At(int l) => l == lot ? house : null;
        var street = new Street { Painting = true, At = Road.OutOfLot(lot, spot.X, spot.Y) };
        var start = Road.OutOfLot(lot, from.X, from.Y);
        var way = street.At - start;
        (street.Cop.X, street.Cop.Z) = (start.X, start.Y);
        street.Cop.Yaw = street.Cop.Heading = MathF.Atan2(way.X, way.Y) * 180 / MathF.PI;
        street.Chases.IsFenced = (a, b) => Fence.IsInTheWay(a, b, At);
        street.Run(1);
        Assert.That(street.Heat, Is.EqualTo(3));
        bool through = false;
        float moved = 0;
        for (int i = 0; i < 200 && street.Caught == 0; i++)
        {
            var was = street.Off.Now.At;
            street.Run(0.05f);
            if (street.Off is not { } chase) break;
            through |= Fence.IsInTheWay(was, chase.Now.At, At);
            moved = i < 150 ? 0 : moved + Vector2.Distance(was, chase.Now.At);
        }
        return (street.Caught > 0, through, moved);
    }

    static HouseLayout Yard(FenceStyle style, FenceStyle? front = null, FenceStyle? gate = null)
    {
        var house = new HouseLayout();
        for (int z = -1; z < 18; z++) foreach (int x in new[] { -2, 18 }) house.Fences.Add(new Fence(new Edge(x, z, false, EdgeKind.Wall), style));
        for (int x = -2; x < 18; x++) house.Fences.Add(new Fence(new Edge(x, 18, true, EdgeKind.Wall), style));
        if (front is { } f) for (int x = -2; x < 18; x++) house.Fences.Add(new Fence(new Edge(x, -1, true, EdgeKind.Wall), x == 14 && gate is { } g ? g : f));
        return house;
    }

    [Test]
    public void TheyGoAroundAFence([Values(0, 1, 6, 17, 30, 45)] int lot, [Values(FenceStyle.Wood, FenceStyle.Chain, FenceStyle.Hedge)] FenceStyle style)
    {
        var (caught, through, _) = Hide(Yard(style), lot, new(16.5f, 4.5f), new(20.3f, 2.2f));
        Assert.That((caught, through), Is.EqualTo((true, false)));
    }

    [Test]
    public void TheyComeInByTheGate([Values(0, 1, 6, 17, 30, 45)] int lot)
    {
        var (caught, through, _) = Hide(Yard(FenceStyle.Wood, FenceStyle.Wood, FenceStyle.Gate), lot, new(4.3f, 6.4f), new(4.1f, -3.2f));
        Assert.That((caught, through), Is.EqualTo((true, false)));
    }

    [Test]
    public void AYardWithNoWayInKeepsThemOutAndTheyStandThere([Values(0, 1, 6, 17)] int lot)
    {
        var (caught, through, moved) = Hide(Yard(FenceStyle.Wood, FenceStyle.Wood), lot, new(4.3f, 6.4f), new(4.1f, -3.2f));
        Assert.That((caught, through), Is.EqualTo((false, false)));
        Assert.That(moved, Is.LessThan(0.5f), "pacing up and down");
    }

    [Test]
    public void TheyHopAPicketFence()
    {
        var yard = Yard(FenceStyle.Picket, FenceStyle.Picket);
        Assert.That(Hide(yard, 0, new(4.3f, 6.4f), new(4.1f, -3.2f)).caught);
        Assert.That(Fence.HopAt(yard, new(4.3f, -1), new(0, 1)), Is.GreaterThan(0.7f));
        Assert.That(Fence.HopAt(yard, new(4.3f, -1), new(1, 0)), Is.Zero, "running along beside it");
        Assert.That(Fence.HopAt(yard, new(4.3f, -1), new()), Is.Zero, "standing at it");
    }

    [Test]
    public void SomebodyJustWalkingByInTheDaytimeIsNobody()
    {
        var street = new Street();
        street.Run(30);
        street.Looks.ByHouse = false;
        street.Run(4, 3.2f);
        Assert.That((street.Heat, street.Chases.IsQuiet), Is.EqualTo((0, true)));
    }

    [Test]
    public void OneReasonGetsALookAndTwoGetThemFollowed()
    {
        foreach (var looks in new[] { new Looks { Late = true }, new Looks { InYard = true }, new Looks { Crouched = true }, new Looks { Filming = true, ByHouse = true }, new Looks { JustRobbed = true }, new Looks { Record = 5 } })
        {
            var street = new Street { Looks = looks };
            street.Run(20);
            Assert.That(street.Heat, Is.EqualTo(1));
            street.Looks.Late = street.Looks.InYard = true;
            street.Run(20);
            Assert.That(street.Heat, Is.EqualTo(2));
            Assert.That(street.Caught, Is.Zero, "they never touch anybody over it");
        }
    }

    /// <summary>One pat's fine, and then they've had enough of it. (Issue 78)</summary>
    [Test]
    public void TheyLetYouPetTheirDogOnceAndNotForLong([Values(90, 270)] float yaw)
    {
        var street = new Street(ahead: 1);
        street.At = Road.At(41, -1.8f);
        (street.Cop.HasDog, street.Cop.Yaw) = (true, yaw);
        street.Run(1); // the first step's a long one
        street.Looks.Petting = true;
        street.Run(2.4f);
        Assert.That(street.Heat, Is.EqualTo(1), "they're watching, wherever they were looking");
        Assert.That(street.Chases.LateBy(7), Is.EqualTo(2.4f).Within(0.3f), "and they've stopped for it");
        Assert.That(street.Chases.InterestIn(7, You), Is.LessThan(Suspicion.Watches));
        street.Looks = default;
        street.Run(6);
        Assert.That(street.Heat, Is.Zero, "nothing came of it");

        street.Looks.Petting = true;
        street.Run(6);
        Assert.That(street.Chases.InterestIn(7, You), Is.GreaterThan(Suspicion.Watches));
        Assert.That(street.Heat, Is.EqualTo(1));
        street.Run(8);
        Assert.That(street.Heat, Is.EqualTo(2), "that's too much");
        Assert.That(street.Caught, Is.Zero, "but it's no crime");
    }

    [Test]
    public void AnybodyElsesDogIsNoneOfTheirBusiness([Values] bool theirs)
    {
        var street = new Street(ahead: theirs ? 10 : 1) { Looks = new Looks { Petting = true } };
        street.Cop.HasDog = theirs; // too far off to be theirs, or they haven't got one
        street.Run(20);
        Assert.That(street.Heat, Is.Zero);
        Assert.That(street.Chases.LateBy(7), Is.Zero);
    }

    [Test]
    public void HangingAroundByAHouseAndRunningAreReasons()
    {
        var street = new Street { Looks = new Looks { ByHouse = true } };
        street.Run(20);
        Assert.That(street.Heat, Is.Zero);
        street.Run(15);
        Assert.That(street.Heat, Is.EqualTo(1));

        Assert.That(Suspicion.Of(default, false, true, false), Is.LessThan(Suspicion.Watches), "running for a bus");
        Assert.That(Suspicion.Of(new Looks { Reported = true }, false, false, false), Is.AtLeast(Suspicion.Follows), "a neighbor called about them");
        Assert.That(Suspicion.Of(new Looks { Late = true }, false, true, true), Is.GreaterThan(Suspicion.Follows), "running from somebody who's looking right at you");
    }

    [Test]
    public void InterestWearsOff()
    {
        var street = new Street { Looks = new Looks { Late = true } };
        street.Run(10);
        Assert.That(street.Heat, Is.EqualTo(1));
        Assert.That(street.Chases.LateBy(7), Is.GreaterThan(0), "they've slowed down");
        street.Solid = p => p.X > street.Cop.X + 3;
        street.Run(15);
        Assert.That(street.Heat, Is.Zero, "out of sight");
        street.Run(30);
        Assert.That(street.Chases.IsQuiet);
    }

    [TestCase(false, 1)]
    [TestCase(true, 0)]
    public void TheySeeFurtherByDay(bool dark, int heat)
    {
        var street = new Street(ahead: 20) { Looks = new Looks { Crouched = true }, Dark = dark };
        street.Run(10);
        Assert.That(street.Heat, Is.EqualTo(heat));
    }

    [Test]
    public void ARecordGetsThemNoticedSoonerAndFromFurtherOff()
    {
        float Takes(float record)
        {
            var street = new Street { Looks = new Looks { Late = true, InYard = true, Record = record } };
            for (float t = 0; t < 30; t += 0.1f)
            {
                if (street.Heat == 2) return t;
                street.Run(0.05f);
            }
            return 99;
        }
        Assert.That(Takes(0), Is.InRange(3, 7));
        Assert.That(Takes(2), Is.LessThan(Takes(0) * 0.8f));

        foreach (var (record, heat) in new[] { (0f, 0), (2f, 2) })
        {
            var street = new Street(ahead: 30) { Looks = new Looks { Late = true, InYard = true, Record = record } };
            street.Run(8);
            Assert.That(street.Heat, Is.EqualTo(heat), $"with {record} on their record");
        }
    }

    [TestCase(PatrolKind.OnFoot, 4)]
    [TestCase(PatrolKind.Car, 5)]
    [TestCase(PatrolKind.Unmarked, 5)]
    public void TheyComeAlongBehindAndThenGiveItUp(PatrolKind kind, float nearest)
    {
        var street = new Street(kind) { Looks = new Looks { Late = true, InYard = true } };
        street.Run(6);
        Assert.That(street.Heat, Is.EqualTo(2));
        Assert.That(street.Off.Now.Riding, Is.EqualTo(kind != PatrolKind.OnFoot));
        float began = street.Off.Now.At.X;
        for (int i = 0; i < 25; i++)
        {
            street.Run(1, 1.8f);
            Assert.That(Vector2.Distance(street.Off.Now.At, street.At), Is.InRange(nearest, 20), $"after {i} seconds");
        }
        Assert.That(street.Off.Now.At.X - began, Is.GreaterThan(30));
        street.Run(20);
        Assert.That(street.Heat, Is.Zero, "nothing to see");
        street.Run(60);
        Assert.That(street.Chases.Now, Is.Empty, "back on their round");
        Assert.That(street.Caught, Is.Zero);
        Assert.That(street.Heat, Is.LessThan(2), "and they leave them alone for a while");
        street.At = Road.At(55, -4.75f);
        street.Run(90);
        Assert.That(street.Heat, Is.EqualTo(2), "but not for good");
    }

    [TestCase(PatrolKind.OnFoot)]
    [TestCase(PatrolKind.Car)]
    public void OneWhoIsFollowingSeesACrime(PatrolKind kind)
    {
        var street = new Street(kind) { Looks = new Looks { Late = true, InYard = true } };
        street.Run(6);
        street.Run(15, 1.8f);
        Assert.That(street.Heat, Is.EqualTo(2));
        var car = street.Off.Now.At;
        street.Painting = true;
        street.Run(0.6f);
        Assert.That(street.Heat, Is.EqualTo(3));
        if (kind == PatrolKind.Car) Assert.That(Vector2.Distance(street.Off.Now.Left, car), Is.LessThan(2), "they left the car where it was by then");
        street.Run(8);
        Assert.That(street.Caught, Is.EqualTo(1));
        street.Looks = default;
        street.Run(90);
        Assert.That(street.Chases.Now, Is.Empty, "back in the car, and back on their round");
        Assert.That(street.Caught, Is.EqualTo(1));
    }

    [Test]
    public void TheCarAcrossFromYourHouse()
    {
        Assert.That(Enumerable.Range(0, 5000).Any(i => Suspicion.IsParked(4, 1.9f, i * 60)), Is.False, "not for a little record");
        double part = Enumerable.Range(0, 20000).Count(i => Suspicion.IsParked(4, 2, i * 60L)) / 20000.0;
        Assert.That(part, Is.InRange(0.08, 0.18), "now and then");
        for (int lot = 0; lot < 64; lot++)
        {
            var car = Suspicion.Across(lot);
            var at = new Vector2(car.X, car.Z);
            Assert.That(Math.Abs(Road.From(car.X, car.Z).left), Is.LessThan(Road.Half), $"lot {lot}: on the road");
            Assert.That(Math.Sign(Road.From(car.X, car.Z).left), Is.EqualTo(lot % 2 == 0 ? -1 : 1), $"lot {lot}: over the road");
            for (int other = 0; other < 64; other++)
            {
                var (van, yaw) = Parking.Outside(other);
                Assert.That(Parking.Overlap(at, car.Heading, van, yaw, 0.5f), Is.False, $"lot {lot}'s, and the van outside {other}");
            }
            // They can see the front of it.
            var front = Road.OutOfLot(lot, 8, 0) - at;
            float turn = car.Yaw * MathF.PI / 180;
            Assert.That(Vector2.Dot(front / front.Length(), new Vector2(MathF.Sin(turn), MathF.Cos(turn))), Is.GreaterThan(0.99f));
        }
        var chases = new StreetChases();
        var cop = Suspicion.Across(0);
        var you = Road.OutOfLot(0, 8, 0);
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        for (int i = 0; i < 300; i++) chases.Run(now = now.AddSeconds(0.1), false, [cop], [], _ => you, _ => false, _ => Assert.Fail(), [(You, you)], _ => new Looks { Late = true, Record = 3, Crouched = true });
        Assert.That(chases.Watched.Count(), Is.EqualTo(1));
        Assert.That(chases.Now, Is.Empty, "they only watch");
    }

    [Test]
    public void ABurglarsToolInHandIsACrimeOutside()
    {
        var job = new BreakIn(StandIns.For(0));
        bool Crime(string tool, Vector3 at, RobberFlags more = 0)
        {
            if (tool != Toolbelt.Crowbar) job.Tools[tool] = 1;
            job.MoveRobber(at, 0, 0, (Toolbelt.Find(tool)?.Flag ?? 0) | more, 0.05f);
            return job.IsCrime;
        }
        var walk = new Vector3(7, 0, -4.5f);
        foreach (string tool in new[] { Toolbelt.Saw, Toolbelt.Cutters, Toolbelt.Picks, Toolbelt.Sledge, Toolbelt.Torch }) Assert.That(Crime(tool, walk), tool);
        foreach (string tool in new[] { Toolbelt.Crowbar, Toolbelt.Brick, Toolbelt.Steak, Toolbelt.Doorstop, Toolbelt.Can }) Assert.That(Crime(tool, walk), Is.False, tool);
        Assert.That(Crime(Toolbelt.Crowbar, walk, RobberFlags.Swinging));
    }

    /// <summary>A break-in keeps them as long as it does, and then they make it up on the street like anything else that's kept them.</summary>
    [Test]
    public void ABreakInHoldsThemUpAndThenTheyCatchUp()
    {
        var street = new Street { At = new Vector2(500, 500) };
        street.Chases.HoldUp(7, 20);
        street.Chases.HoldUp(7, 5);
        Assert.That((street.Chases.LateBy(7), street.Chases.IsQuiet), Is.EqualTo((20, false)), "it's the longest they've been kept, not all of it added up");
        street.Run(10);
        Assert.That(street.Chases.LateBy(7), Is.InRange(15, 18));
        street.Run(60);
        Assert.That((street.Chases.LateBy(7), street.Chases.IsQuiet), Is.EqualTo((0, true)));
    }

    // On the server

    static JsonElement Stand(Player p, float along, float left, int flags = 0) =>
        p.Need("POST", "/street/here", new { how = "foot", time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags, vanX = along, vanZ = -3, vanYaw = 90, moves = 0 });

    [Test]
    public void NobodyStartsAJobWithACopBehindThem()
    {
        // Late at night, by a house nobody lives in, and crouching in the yard.
        float along = Road.PlotStart(3) + 11;
        using var server = new TestServer(null, "--testHour", "23", "--testCop", FormattableString.Invariant($"{along},-1,0"));
        var amy = server.Join("Amy");
        int lot = 6;
        Assert.That(amy.Lot, Is.Not.EqualTo(lot));
        JsonElement here = default;
        int Wait(int flags, int until)
        {
            int heat = 0;
            for (int i = 0; i < 120 && heat != until; i++)
            {
                heat = (here = Stand(amy, along, 7, flags)).GetProperty("heat").GetInt32();
                Thread.Sleep(100);
            }
            return heat;
        }
        Assert.That(Wait((int)RobberFlags.Crouched, 1), Is.EqualTo(1));
        var cop = here.GetProperty("cops").EnumerateArray().Single();
        Assert.That((cop.GetProperty("watching").GetBoolean(), cop.GetProperty("chasing").GetBoolean()), Is.EqualTo((true, false)));
        Assert.That(cop.GetProperty("lookZ").GetSingle(), Is.EqualTo(Road.At(along, 7).Y).Within(0.1f));
        Assert.That(Wait((int)RobberFlags.Crouched, 2), Is.EqualTo(2));
        cop = Stand(amy, along, 7).GetProperty("cops").EnumerateArray().Single();
        Assert.That((cop.GetProperty("chasing").GetBoolean(), cop.GetProperty("calm").GetBoolean(), cop.GetProperty("after").GetInt32()), Is.EqualTo((true, true, 0)));
        Assert.That(amy.Ask("POST", $"/street/{lot}/rob").text, Does.Contain("cop behind you"));
    }
}
