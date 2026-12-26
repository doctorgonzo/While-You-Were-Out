using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;
using WhileYouWereOut.Server;
using Does = WhileYouWereOut.Rules.Bystanders.Does;

namespace WhileYouWereOut.Tests;

/// <summary>What people on the sidewalk do when they see a burglar (docs/plan-people.md, step 3).</summary>
public sealed class WitnessTests
{
    const float Dt = 0.1f, Pace = 1.2f, Walks = 4.75f;
    static readonly float Mid = Road.PlotStart(6);

    static int Somebody(Temper temper) => Enumerable.Range(20, 400).First(l => Residents.TemperOf(l) == temper);
    static int Stranger(Temper temper) => Enumerable.Range(1000, 400).First(i => Bystanders.TemperOf(i) == temper);

    /// <summary>One person, who left home a while ago and is walking east along the sidewalk, with whatever's going on around them.</summary>
    sealed class Street
    {
        public readonly Bystanders All = new();
        public readonly Surroundings Around = new();
        public readonly List<Spectacle> Sights = [];
        public readonly List<Commotion> Things = [];
        public readonly List<Vector2> InTheWay = [];
        public readonly List<(int who, long what, bool fromHome)> Calls = [];
        public readonly List<int> WentHome = [];
        public readonly List<(int lot, Vector2 at)> Shouts = [];
        readonly int[] _ids;
        readonly HashSet<int> _in = [];
        readonly float _left;
        public float T;

        /// <summary>Seconds since they set out.</summary>
        public Street(float left, params int[] ids)
        {
            (_left, _ids) = (left, ids);
            (Around.Sights, Around.InTheWay) = (Sights, InTheWay);
            Around.Home = id => id < 0 ? (Into(id, All.LateBy(id)), 600 - Into(id, All.LateBy(id))) : null;
            Run(Dt);
        }

        float Into(int id, float late) => _left + T - late;

        IEnumerable<Townsperson> Folk(Func<int, float> late)
        {
            for (int i = 0; i < _ids.Length; i++)
            {
                float into = Into(_ids[i], late(_ids[i]));
                if (into < 0 || into > 600 || _in.Contains(_ids[i])) continue;
                var at = Road.At(Mid - _left * Pace + into * Pace - i * 1.5f, Walks);
                yield return new Townsperson { Id = _ids[i], X = at.X, Z = at.Y, Yaw = Road.Turned(Mid, 90), Speed = Pace, Pace = Pace, Way = 1 };
            }
        }

        public Bystanders.Person Who(int i = 0) => All.Find(_ids[i])!;

        public void Run(float seconds, Func<bool> until = null)
        {
            for (float t = 0; t < seconds - Dt / 2 && until?.Invoke() != true; t += Dt)
            {
                T += Dt;
                All.Run(Dt, Folk, Things, _ => true, Around);
                Calls.AddRange(All.TakeCalls());
                Shouts.AddRange(All.TakeShouts());
                foreach (int id in All.TakeWentHome())
                {
                    WentHome.Add(id);
                    _in.Add(id);
                }
            }
        }

        public bool Sees(Does doing, float seconds)
        {
            Run(seconds, () => Who().Doing == doing);
            return Who().Doing == doing;
        }
    }

    /// <summary>A burglar in a yard, this far along from where they are.</summary>
    static Spectacle Burglar(float ahead = 12, bool crime = true) => new() { Id = 77, At = Road.At(Mid + ahead, 9), Lot = 6, Crime = crime };

    static Street With(int id, Spectacle? what = null, float left = 20)
    {
        var street = new Street(left, id);
        street.Sights.Add(what ?? Burglar());
        return street;
    }

    // One for each line of the list, from the top

    [Test]
    public void FirstTheyGetUpThenGetAwayThenDealWithIt([Values] Temper temper)
    {
        var street = With(Lives.IdOf(Somebody(temper)));
        street.Things.Add(new Commotion { Id = 5, At = Road.At(Mid + 5, 0), Scary = true });
        street.All.Knock(street.Who().Id, Road.At(Mid - 3, 4), new Vector2(5, 0));
        street.Run(2);
        Assert.That(street.Who().Doing, Is.EqualTo(Does.Down), "they're on the ground, whatever else is going on");
        Assert.That(street.Sees(Does.Flee, 9), "then there's something to get away from");
        street.Run(1);
        Assert.That(street.Who().Doing, Is.EqualTo(Does.Flee), "before anything about a burglar");
        street.Run(12);
        Assert.That(street.Who().Doing, Is.EqualTo(Does.Walk).Or.GreaterThan(Does.Indoors).Or.EqualTo(Does.Stare));
    }

    [Test]
    public void ACrimeComesBeforeSomethingOdd()
    {
        var street = With(Lives.IdOf(Somebody(Temper.Calls)), Burglar(crime: false) with { Id = 3 });
        Assert.That(street.Sees(Does.Stare, 1), "somebody in a yard");
        street.Sights.Add(Burglar());
        Assert.That(street.Sees(Does.ToPhone, 4), "and then they're breaking in");
    }

    [Test]
    public void OtherwiseTheyGetOnWithTheirDay()
    {
        var street = new Street(20, Lives.IdOf(Somebody(Temper.Calls)));
        street.Run(20);
        Assert.That((street.Who().Doing, street.Who().Late, street.Calls.Count), Is.EqualTo((Does.Walk, 0f, 0)));
    }

    // Somebody they've seen before (Memories)

    const long Them = 9;

    static Street Known(int id, Knowing how, Spectacle what)
    {
        var street = new Street(20, id);
        street.Around.Remembers = (who, player) => who == id && player == Them ? how : Knowing.Nothing;
        street.Sights.Add(what with { Who = Them });
        return street;
    }

    static Spectacle InYard => Burglar(crime: false) with { Lot = -1 };
    static Spectacle GoingBy => InYard with { Passing = true };

    [Test]
    public void TheyKnowAFaceOnceTheyreSureAndSayItOnce()
    {
        int id = Lives.IdOf(Somebody(Temper.Calls));
        var street = With(id, Burglar() with { Who = Them });
        street.Run(2);
        Assert.That(street.All.TakeFaces(), Is.Empty, "not sure yet");
        street.Run(2.5f);
        Assert.That(street.All.TakeFaces(), Is.EqualTo(new[] { (id, Them) }));
        street.Run(3);
        Assert.That(street.All.TakeFaces(), Is.Empty);
        street = With(id, Burglar());
        street.Run(6);
        Assert.That(street.All.TakeFaces(), Is.Empty, "a mask gives them nothing");
        street = With(id, Burglar(crime: false) with { Who = Them });
        street.Run(6);
        Assert.That(street.All.TakeFaces(), Is.Empty, "nor does somebody who's only being odd");
    }

    [Test]
    public void OddIsEnoughForWhoeverSawThemLastTimeAndNeverForWhoeverWasTold([Values] Knowing how)
    {
        var street = Known(Lives.IdOf(Somebody(Temper.Calls)), how, InYard);
        street.Run(40);
        Assert.That(street.Calls.Count, Is.EqualTo(how == Knowing.Saw ? 1 : 0));
    }

    [Test]
    public void GoingByOnlyGetsALookFromSomebodyWhoKnowsThem([Values] Temper temper, [Values] Knowing how)
    {
        var street = Known(Lives.IdOf(Somebody(temper)), how, GoingBy);
        street.Run(1);
        Assert.That(street.Who().Doing, Is.EqualTo(how == Knowing.Nothing ? Does.Walk : how == Knowing.Saw && temper == Temper.Hides ? Does.Flee : Does.Stare));
        street.Run(40);
        Assert.That((street.Calls.Count, street.Who().Yells, street.All.TakeFaces().Count), Is.EqualTo((0, 0, 0)), "they haven't done anything");
    }

    // What each kind does

    [Test]
    public void SomebodyWhoCallsRunsHomeAndDoes()
    {
        int id = Lives.IdOf(Somebody(Temper.Calls));
        var street = With(id);
        street.Run(2.5f);
        Assert.That(street.Who().Doing, Is.EqualTo(Does.Stare), "not sure yet");
        Assert.That(street.Sees(Does.ToPhone, 1.5f));
        float was = Road.From(street.Who().At.X, street.Who().At.Y).along;
        street.Run(2);
        Assert.That(Road.From(street.Who().At.X, street.Who().At.Y).along, Is.LessThan(was - 6), "back the way they came, and fast");
        street.Run(10, () => street.WentHome.Count > 0);
        Assert.That(street.WentHome, Is.EqualTo(new[] { id }));
        street.Run(Bystanders.Dials - 1);
        Assert.That(street.Calls, Is.Empty, "it takes a moment to get through");
        street.Run(2);
        Assert.That(street.Calls, Is.EqualTo(new[] { (id, 77L, true) }));
        street.Run(30);
        Assert.That(street.Calls, Has.Count.EqualTo(1), "once");
    }

    [Test]
    public void AStrangerUsesThePayphoneAndThenGoesOnTheirWay()
    {
        int id = Stranger(Temper.Calls);
        var street = With(id);
        street.Around.Phone = Road.At(Mid - 15, 6);
        Assert.That(street.Sees(Does.Calls, 12));
        Assert.That(Vector2.Distance(street.Who().At, street.Around.Phone.Value), Is.LessThan(1));
        street.Run(Bystanders.Dials + 1);
        Assert.That(street.Calls, Is.EqualTo(new[] { (id, 77L, false) }));
        Assert.That(street.Sees(Does.Walk, 25), "and back to where they were");
        Assert.That(Road.From(street.Who().At.X, street.Who().At.Y).left, Is.EqualTo(Walks).Within(0.7f));
    }

    [Test]
    public void SomebodyWithNoPhoneOnlyStares()
    {
        var street = With(Stranger(Temper.Calls));
        street.Run(60);
        Assert.That((street.Calls.Count, street.Who().Doing), Is.EqualTo((0, Does.Walk)));
    }

    [Test]
    public void SomebodyWhoHidesGoesInAndNeverCalls()
    {
        int id = Lives.IdOf(Somebody(Temper.Hides));
        var street = With(id);
        Assert.That(street.Sees(Does.ToHide, 5));
        street.Run(60);
        Assert.That((street.WentHome.Count, street.Calls.Count), Is.EqualTo((1, 0)));
    }

    [Test]
    public void SomebodyWhoFightsGetsInTheirWayAndShouts()
    {
        var street = With(Lives.IdOf(Somebody(Temper.Fights)));
        Assert.That(street.Sees(Does.Confronts, 5));
        street.Run(12);
        Assert.That(Vector2.Distance(street.Who().At, Burglar().At), Is.LessThan(1.8f), "right in front of them");
        Assert.That(street.Shouts.Count, Is.InRange(2, 4));
        street.Sights.Clear();
        Assert.That(street.Sees(Does.Returns, 10), "they've gone in, so there's nobody to shout at");
        Assert.That(street.Sees(Does.Walk, 20));
        Assert.That(street.Calls, Is.Empty);
    }

    [Test]
    public void NobodyArguesWithACrowbar()
    {
        var street = With(Lives.IdOf(Somebody(Temper.Fights)));
        Assert.That(street.Sees(Does.Confronts, 5));
        street.Run(6);
        street.Sights[0] = Burglar() with { Armed = true };
        street.Run(0.3f);
        Assert.That(street.Who().Doing, Is.EqualTo(Does.Returns));
        Assert.That(street.Who().Speed, Is.GreaterThan(4), "running");
        street.Run(40);
        Assert.That(street.Who().Doing, Is.EqualTo(Does.Walk), "and they don't come back for more");
    }

    // Stopping them

    [Test]
    public void AShoveStopsTheCall()
    {
        var street = With(Lives.IdOf(Somebody(Temper.Calls)));
        Assert.That(street.All.Shove(street.Who().Id, street.Who().At), Is.False, "nobody's shoved for only being there");
        Assert.That(street.Sees(Does.ToPhone, 5));
        Assert.That(street.All.Shove(street.Who().Id, street.Who().At + Vector2.UnitX));
        Assert.That(street.Who().Doing, Is.EqualTo(Does.Down));
        street.Run(90);
        Assert.That((street.Calls.Count, street.WentHome.Count, street.Who().Doing), Is.EqualTo((0, 0, Does.Walk)));
    }

    [Test]
    public void SoDoesStandingInTheirWay()
    {
        var street = With(Lives.IdOf(Somebody(Temper.Calls)));
        Assert.That(street.Sees(Does.ToPhone, 5));
        for (int i = 0; i < 40 && street.Who().Doing == Does.ToPhone; i++)
        {
            street.InTheWay.Clear();
            street.InTheWay.Add(street.Who().At - Vector2.Normalize(Road.At(Mid + 1, 0) - Road.At(Mid, 0)));
            street.Run(Dt);
        }
        Assert.That(street.Who().Doing, Is.EqualTo(Does.Flee), "they've lost their nerve");
        street.InTheWay.Clear();
        street.Run(60);
        Assert.That(street.Calls, Is.Empty);
    }

    [Test]
    public void OnlyOneOfThemCallsAndIfTheyreStoppedItsSomebodyElses()
    {
        var two = Enumerable.Range(20, 400).Where(l => Residents.TemperOf(l) == Temper.Calls).Take(2).Select(Lives.IdOf).ToArray();
        var street = new Street(20, two);
        street.Sights.Add(Burglar());
        street.Run(4);
        Assert.That(new[] { street.Who(0).Doing, street.Who(1).Doing }, Is.EquivalentTo(new[] { Does.ToPhone, Does.Stare }));
        var goes = street.Who(0).Doing == Does.ToPhone ? street.Who(0) : street.Who(1);
        street.All.Shove(goes.Id, goes.At + Vector2.UnitX);
        street.Run(40);
        Assert.That(street.Calls.Select(c => c.who), Is.EqualTo(two.Where(i => i != goes.Id)));
    }

    [Test]
    public void NobodyCallsWhenThePoliceKnow()
    {
        var street = With(Lives.IdOf(Somebody(Temper.Calls)), Burglar() with { Told = true });
        street.Run(60);
        Assert.That((street.Calls.Count, street.WentHome.Count), Is.EqualTo((0, 0)));
    }

    [Test]
    public void ItCanBeTurnedOff([Values] Temper temper)
    {
        var street = With(Lives.IdOf(Somebody(temper)));
        street.All.Nosy = 0;
        street.Run(60, () => street.Who().Doing is not (Does.Walk or Does.Stare));
        Assert.That(street.Who().Doing, Is.EqualTo(Does.Walk));
    }

    // What they can see

    static bool Notices(Action<Street> change, float ahead = 12)
    {
        var street = new Street(20, Lives.IdOf(Somebody(Temper.Calls)));
        street.Sights.Add(Burglar(ahead));
        change(street);
        street.Run(5);
        return street.Who().Doing != Does.Walk;
    }

    [Test]
    public void TheyHaveToReallySeeIt()
    {
        Assert.That(Notices(_ => { }));
        Assert.That(Notices(s => s.Around.IsHidden = (_, _) => true), Is.False, "through a wall");
        Assert.That(Notices(_ => { }, -12), Is.False, "behind them");
        Assert.That(Notices(_ => { }, 45), Is.False, "too far off");
        Assert.That(Notices(s => s.Around.IsDark = true, 20), Is.False, "in the dark");
        Assert.That(Notices(s => (s.Around.IsDark, s.Sights[0]) = (true, Burglar(20) with { Lit = true })), "in the dark, with a flashlight");
        Assert.That(Notices(s => s.Sights[0] = Burglar() with { Lot = -1 - s.Who().Id }), Is.False, "their own house is for them to walk in on");
    }

    [Test]
    public void NobodyCallsAboutSomebodyWhosOnlyThere([Values] Temper temper, [Values(3, 8, 14)] float ahead, [Values(true, false)] bool dark)
    {
        var street = With(Lives.IdOf(Somebody(temper)), Burglar(ahead, crime: false));
        street.Around.IsDark = dark;
        bool did = false;
        street.Run(90, () => did |= street.Who().Doing is not (Does.Walk or Does.Stare));
        Assert.That(did, Is.False);
        Assert.That(street.Calls, Is.Empty);
        Assert.That(street.Who().Late, Is.LessThan(8), "one look's enough");
    }

    [Test]
    public void ABreakInOnlyShowsWhatThereIsToSee()
    {
        var house = StandIns.For(5);
        BreakIn At(Vector3 at, RobberFlags flags, float? police = 100)
        {
            var job = new BreakIn(house) { StartHour = 12, PoliceTake = police, Disarmed = true };
            job.MoveRobber(at, 0, 0, flags, 0.05f);
            return job;
        }
        Vector3 yard = new(7, 0, -4.5f), inside = house.Edges.First(e => e.Kind == EdgeKind.FrontDoor).Center + Vector3.UnitZ * 1.5f;
        Assert.That(At(yard, 0).InPlainSight().Single().crime, Is.False, "standing in the yard");
        Assert.That(At(yard, RobberFlags.Swinging).InPlainSight().Single() is { crime: true, armed: true });
        Assert.That(At(inside, RobberFlags.Swinging).InPlainSight(), Is.Empty, "nobody sees in");
        Assert.That(At(yard, RobberFlags.Swinging, null).InPlainSight(), Is.Empty, "it's only practice");
        var job = At(yard, RobberFlags.Swinging);
        Assert.That(job.PhonedIn());
        Assert.That((job.HasCalled, job.QuietPolice, job.PoliceKnow, job.PoliceAt), Is.EqualTo((true, true, true, job.Time + 100 * BreakIn.NeighborSlower)));
        Assert.That(job.PhonedIn(), Is.False, "they've heard");
    }

    [Test]
    public void SomebodyRunOverCallsAboutItThemselves()
    {
        var street = new Street(20, Lives.IdOf(Somebody(Temper.Calls)));
        var at = street.Who().At;
        street.All.Knock(street.Who().Id, at - Vector2.UnitX, new Vector2(9, 0));
        street.Sights.Add(new Spectacle { Id = 9, At = at, Lot = -1, Crime = true, Plain = true });
        Assert.That(street.Sees(Does.ToPhone, 10), "once they're up, and they don't need to think about it");
        street.Run(40);
        Assert.That(street.Calls.Single().what, Is.EqualTo(9));
    }

    [Test]
    public void CustomersRunHomeFromAHoldupThatNobodySeesFromOutside([Values(Temper.Calls, Temper.Hides)] Temper temper)
    {
        int shop = Enumerable.Range(0, 64).First(l => Business.On(l) != null);
        bool IsSolid(Vector2 at) => Road.InLot(shop, at.X, at.Y) is var p && Road.LotAround(at) == shop && StandIns.For(shop).IsInside(new Vector3(p.X, 0.5f, p.Y));
        bool Hidden(Vector2 a, Vector2 b) => Surroundings.Hidden(a, b, IsSolid, (_, _) => false);
        Vector2 aisle = Road.OutOfLot(shop, 7, 4), counter = Road.OutOfLot(shop, 7, 8), sidewalk = Road.OutOfLot(shop, 7, -7);
        Assert.That((IsSolid(aisle), IsSolid(counter), IsSolid(sidewalk)), Is.EqualTo((true, true, false)));
        Assert.That((Hidden(aisle, counter), Hidden(sidewalk, counter)), Is.EqualTo((false, true)));

        // The clerk's called already, and they still don't stay.
        var street = With(Lives.IdOf(Somebody(temper)), Burglar(6) with { Inside = true, Told = true });
        Assert.That(street.Sees(Does.ToHide, 5));
        street.Run(60);
        Assert.That((street.WentHome.Count, street.Calls.Count), Is.EqualTo((1, 0)));
    }

    // A real server

    [Test]
    public void SomebodyWalkingByCallsThePoliceForReal()
    {
        const int StaysFor = 15; // seconds they'd be out there for anyway, so there's time to see it
        int perSide = Patrols.SideOf(2);
        var from = DateTime.UtcNow;
        var folk = new Townsfolk(perSide) { LivesThere = _ => true, IsThere = _ => true };
        var patrols = new Patrols(perSide);
        bool IsTheirs(int lot) => lot / 2 < perSide && Business.On(lot) == null;
        // The street goes by the town's clock, but who's in when a house is robbed goes by the hour the test's server is stopped at. Somebody
        // looking out of a window there calls first, and then nobody on the sidewalk has to.
        double stopped = Lives.Clock(Database.Today, 12);
        var booth = Road.At(Rules.Phones.BoothAt.X, Rules.Phones.BoothAt.Y);
        (int who, int lot, DateTime then) Find()
        {
            for (int s = 30; s < 12 * TownClock.DaySeconds; s += 5)
            {
                var then = from.AddSeconds(s);
                if (Patrols.IsDark(TownClock.HourAt(then))) continue;
                foreach (var one in folk.At(then))
                {
                    int home = -1 - one.Id;
                    if (one.Id >= 0 || one.Speed <= 0 || Residents.TemperOf(home) != Temper.Calls || Lives.OutNow(home, Lives.Clock(then)) is not { Away: false } trip) continue;
                    double back = Lives.Clock(then) - trip.Leaves;
                    if (back is < 10 or > 45 || trip.Back - Lives.Clock(then) < 60) continue;
                    if (!folk.At(then.AddSeconds(StaysFor)).Any(o => o.Id == one.Id)) continue; // about to get in their car, or go in somewhere
                    var at = new Vector2(one.X, one.Z);
                    float turn = one.Yaw * MathF.PI / 180;
                    foreach (int lot in Enumerable.Range(0, perSide * 2).Where(l => l != home && Business.On(l) == null))
                    {
                        var way = Road.OutOfLot(lot, 7, -4.5f) - at;
                        if (way.Length() is < 10 or > 18 || Vector2.Dot(Vector2.Normalize(way), new(MathF.Sin(turn), MathF.Cos(turn))) < 0.75f) continue;
                        // It's to be the one on the sidewalk who calls, and from home.
                        if (BreakIn.LotsBy(lot).Append(lot).Any(l => IsTheirs(l) && (Lives.IsHome(l, Lives.Clock(then)) || Lives.IsHome(l, stopped)))) continue;
                        if (Vector2.Distance(booth, at) < back * one.Pace) continue;
                        // With nothing in the way, and nobody else about who'd see it first.
                        if (Enumerable.Range(0, 20).Any(i => Vector2.Lerp(at, at + way, i / 20f) is var p && MathF.Abs(Road.From(p.X, p.Y).left) > Road.Edge)) continue;
                        if (new[] { 0, 4, 8 }.Any(t => folk.At(then.AddSeconds(t)).Any(o => o.Id != one.Id && Vector2.Distance(new(o.X, o.Z), at + way) < Bystanders.SeesByDay))) continue;
                        if (Enumerable.Range(0, 6).Any(i => patrols.At(then.AddSeconds(i * 7 - 7)).Any(o => Vector2.Distance(new(o.X, o.Z), at) < 80))) continue;
                        return (home, lot, then);
                    }
                }
            }
            throw new InvalidOperationException("nobody's ever about");
        }
        var (who, lot, then) = Find();
        // The server's up well before they come by, and the burglar waits for them. However long it takes to start, they're where they should be.
        TestServer server = null!;
        Player burglar = null!;
        for (int early = 10; ; early *= 2)
        {
            int shift = (int)(then - DateTime.UtcNow).TotalSeconds - early;
            server = new TestServer(null, "--testTraffic", "true", "--testResidents", "true", "--rules:burglarHours", "0", "--testShift", $"{shift}");
            burglar = server.Join("Burglar");
            var wait = then.AddSeconds(-shift) - DateTime.UtcNow;
            if (wait > TimeSpan.Zero)
            {
                Thread.Sleep(wait);
                break;
            }
            server.Dispose();
            Assert.That(early, Is.LessThan(40), "the server takes forever to start");
        }
        using var closes = server;
        var (along, left) = Road.From(Road.Lot(lot).at.X, Road.Lot(lot).at.Y);
        JsonElement Here() => burglar.Need("POST", "/street/here", new { how = "in", time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = along, vanZ = MathF.Sign(left) * 3, vanYaw = 90, moves = 0 });
        TrafficTests.Here(burglar, "foot", along, MathF.Sign(left) * 4.75f, 0);
        string id = burglar.Need("POST", $"/street/{lot}/rob").GetProperty("id").GetString()!;
        int number = 0;
        var did = new List<Does>();
        var clock = Stopwatch.StartNew();
        for (double told = 0; clock.Elapsed.TotalSeconds < 50 && !server.Said.Contains("called the police"); Thread.Sleep(100))
        {
            float step = (float)Math.Min(0.1, clock.Elapsed.TotalSeconds - told);
            told += step;
            burglar.Need("POST", "/robbery/" + id, new { number = ++number, text = FormattableString.Invariant($"move {step:0.000} 7 0 -4.5 0 0 {(int)RobberFlags.Swinging}") });
            foreach (var one in Here().GetProperty("traffic").GetProperty("people").EnumerateArray())
                if (one.GetProperty("id").GetInt32() == Lives.IdOf(who) && (Does)one.GetProperty("doing").GetInt32() is var doing && (did.Count == 0 || did[^1] != doing)) did.Add(doing);
        }
        TestContext.Out.WriteLine($"lot {who} saw lot {lot}, {clock.Elapsed.TotalSeconds:0} s: {string.Join(", ", did)}");
        Assert.That(server.Said, NUnit.Framework.Does.Contain($"lot {lot}  somebody on the sidewalk saw it, and called the police"));
        Assert.That(did, Is.SupersetOf(new[] { Does.ToPhone, Does.Indoors }), "they ran home, and they're still in");
    }
}
