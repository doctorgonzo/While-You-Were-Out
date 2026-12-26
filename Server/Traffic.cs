using System.Collections.Concurrent;
using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// The neighbors, driving and on foot, and everybody else who drives through, wherever there's a player to see them. Each has a timetable that
/// every game knows. This is what holds them up, and everybody's told about it, so they all see the same thing. (Issue 22)
/// </summary>
public sealed class Traffic
{
    // The first is for whoever's on foot. Cars are drawn from 170 away, and nobody should see one drive through another.
    const float Seen = 130, CarsSeen = 180, HitsWithin = 8, Rams = 4, Knocks = 2.5f; // meters, and meters a second
    const float SeesByDay = 32, SeesInDark = 18, CrashLasts = 6;

    public const int HitPatrol = 1, HitMotorist = 2, HitTruck = 3, HitPerson = 4, Shoves = 5;
    const float ShovesWithin = 3.5f, StandsAround = 8, Budges = 3, SeenLasts = 12, StillThere = 150; // meters and seconds

    readonly Lock _gate = new(); // over everything below that isn't concurrent. Nothing's asked of a job or a purse while it's held
    readonly Motoring _motoring = new();
    readonly Bystanders _bystanders = new();
    readonly ConcurrentDictionary<int, (float late, Vector2 at, float yaw, bool here)> _patrolling = new(); // police cars. Walls asks with its own lock held, so this needs none
    readonly Dictionary<long, (Vector2 at, DateTime when, Vector2 going, Vector2 top, DateTime topAt)> _vans = [];
    readonly Dictionary<long, long> _incidents = []; // who's being chased, and the number their chase goes by
    readonly List<(Commotion what, DateTime until)> _crashes = [];
    readonly Walkers _walkers;
    readonly Walls _walls;
    readonly Houses _houses;
    readonly Pursuits _pursuits;
    readonly Robberies _robberies;
    readonly Hideouts _hideouts;
    readonly Faces _faces;
    HashSet<int> _ours = []; // the lots with one of our own people on them
    HashSet<int> _shops = []; // the ones that nobody's bought
    readonly Dictionary<int, double> _keptIn = []; // the ones who'd be out if there weren't a burglar in there, and until when on the town's clock
    readonly ConcurrentDictionary<int, float> _heldUp = new(); // by lot. Robberies asks with a job's lock held, so this needs none
    readonly ConcurrentDictionary<int, bool> _ranHome = new(); // the ones of those who saw something and went back in. Robberies asks this too
    readonly List<(Spectacle what, long account, DateTime until)> _hitAndRuns = [];
    readonly Dictionary<long, (int lot, long account, Vector2 at)> _cases = []; // what each crime's number was about, for when somebody gets to a phone
    readonly Dictionary<long, (Vector2 at, DateTime since)> _standing = []; // whoever's on foot, and how long they've been about where they are
    readonly bool _on;
    Motorists? _motorists;
    Townsfolk? _folk;
    Kids? _kids;
    List<(ParkedCar car, InTheRoad box)> _parked = [];
    DateTime _sideAsked, _talked; // and when they were last asked who's stopped to talk
    readonly long _began = DateTime.UtcNow.Ticks;
    long _ran = DateTime.UtcNow.Ticks, _drove = DateTime.UtcNow.Ticks; // when it was last asked to, and when everybody's where they are
    int _side;
    long _numbers;

    public Traffic(Walkers walkers, Walls walls, Houses houses, Pursuits pursuits, Robberies robberies, Hideouts hideouts, Faces faces, IConfiguration settings)
    {
        (_walkers, _walls, _houses, _pursuits, _robberies, _hideouts, _faces) = (walkers, walls, houses, pursuits, robberies, hideouts, faces);
        _on = Town.TestHour == null || settings["testTraffic"] == "true";
        if (!_on) return;
        var moved = walkers.Moved;
        walkers.Moved = () =>
        {
            moved();
            Tick();
        };
        walls.LateInTraffic = officer => _patrolling.TryGetValue(officer, out var car) ? car.late : 0;
        walls.InTraffic = officer => _patrolling.TryGetValue(officer, out var car) && car.here ? (car.at, car.yaw) : null;
        _bystanders.Nosy = (int.TryParse(settings["rules:nosyPercent"], out int nosy) ? Math.Clamp(nosy, 0, 100) : 100) / 100f;
        robberies.RanHome = _ranHome.ContainsKey;
        robberies.ResidentLate = lot => _heldUp.GetValueOrDefault(lot);
        walkers.Traffic = new Walkers.OnTheRoad(Near, Hit, Dump);
    }

    /// <summary>Everybody's game says where it is several times a second, and that's what keeps this moving.</summary>
    void Tick()
    {
        var now = DateTime.UtcNow;
        long ran = Interlocked.Read(ref _ran);
        float dt = (float)TimeSpan.FromTicks(now.Ticks - ran).TotalSeconds;
        if (dt < 0.09f || Interlocked.CompareExchange(ref _ran, now.Ticks, ran) != ran) return; // everybody's game asks, and it doesn't take that many
        var talked = _talked;
        var answering = _walls.Answering(); // which waits for the break-ins, so nothing's held while it does
        var caught = _robberies.CaughtInside();
        var sights = _robberies.SeenFromStreet();
        var outside = sights.Where(s => !s.Inside).Select(s => s.At).ToList();
        AddOdd(sights, now);
        List<(int who, long player)> faces;
        List<(int one, int other)> talks = [];
        List<(int who, long what, bool fromHome)> calls;
        List<(int lot, Vector2 at)> shouts;
        lock (_gate)
        {
            if (now - _sideAsked > TimeSpan.FromSeconds(10))
            {
                _sideAsked = now;
                int side = _houses.PerSide();
                _ours = [.. Enumerable.Range(0, Town.Residents ? side * 2 : 0).Where(l => Business.On(l) == null && _houses.OnLot(l) == null && _hideouts.On(l) == null)];
                _shops = [.. Enumerable.Range(0, side * 2).Where(l => Business.On(l) != null && _houses.OnLot(l) == null)];
                if (side != _side || _motorists == null)
                {
                    (_side, _motorists, _folk, _kids) = (side, new Motorists(side), new Townsfolk(side) { LivesThere = IsOurs, CarLate = LateHome, IsThere = l => _ours.Contains(l) || _shops.Contains(l) }, new Kids(side));
                    _parked = [.. ParkedCars.On(side).Select(c => (c, new InTheRoad { At = Road.At(c.Along, c.Left), Yaw = Road.Turned(c.Along, c.Yaw), HalfWide = c.HalfWide, HalfLong = c.HalfLong }))];
                }
            }
            var town = Town.Now;
            // Somebody who was in when a burglar came stays till they'd have been back anyway.
            foreach (int over in _keptIn.Where(k => Town.Clock >= k.Value).Select(k => k.Key).ToList())
            {
                _keptIn.Remove(over);
                _ranHome.TryRemove(over, out _);
            }
            foreach (int lot in caught)
                if (Lives.OutNow(lot, Town.Clock) is { } trip) _keptIn[lot] = trip.Back;
            bool IsNear(Vector2 at) => _walkers.IsAnybodyNear(at, CarsSeen);
            bool IsWalkedNear(Vector2 at) => _walkers.IsAnybodyNear(at, Seen);

            var others = new List<InTheRoad>(_parked.Where(p => IsNear(p.box.At) && IsAtCurb(p.car, town)).Select(p => p.box));
            var things = new List<Commotion>();
            var driving = new HashSet<long>();
            foreach (var (account, at, yaw, drives) in _walkers.VansNow())
            {
                driving.Add(account);
                var going = Vector2.Zero;
                if (_vans.TryGetValue(account, out var was))
                {
                    float since = (float)(now - was.when).TotalSeconds;
                    float far = Vector2.Distance(was.at, at);
                    // Their game says where it is a few times a second, and this can ask more often than that.
                    if (far < 0.01f && since < 0.4f) going = was.going;
                    else
                    {
                        going = since > 0 && far < 25 * since + 1 ? (at - was.at) / since : Vector2.Zero;
                        // The fastest it's been in the last second or so, since one that's just hit something has stopped.
                        bool tops = going.Length() >= was.top.Length() || (now - was.topAt).TotalSeconds > 1.2;
                        was = (at, now, going, tops ? going : was.top, tops ? now : was.topAt);
                        _vans[account] = was;
                    }
                }
                else _vans[account] = (at, now, going, going, now);
                others.Add(new InTheRoad { At = at, Yaw = yaw, Going = drives ? going : Vector2.Zero, HalfWide = Parking.HalfWide, HalfLong = Parking.HalfLong });
            }
            foreach (long gone in _vans.Keys.Where(k => !driving.Contains(k)).ToList()) _vans.Remove(gone);

            var chased = new HashSet<long>();
            foreach (var (who, at, yaw, speed, siren) in _pursuits.CarsNow())
            {
                float turn = yaw * MathF.PI / 180;
                others.Add(new InTheRoad { At = at, Yaw = yaw, Going = new Vector2(MathF.Sin(turn), MathF.Cos(turn)) * speed, HalfWide = 1, HalfLong = 2.5f, Siren = siren });
                chased.Add(who);
                if (!_incidents.TryGetValue(who, out long number)) _incidents[who] = number = ++_numbers;
                things.Add(new Commotion { Id = number, At = at, Scary = speed > 3 });
            }
            foreach (long over in _incidents.Keys.Where(k => k >= 0 && !chased.Contains(k)).ToList()) _incidents.Remove(over);
            foreach (var (lot, at, yaw, comes, siren) in answering)
            {
                // The police at a break-in, and on the way to one.
                float turn = yaw * MathF.PI / 180;
                others.Add(new InTheRoad { At = at, Yaw = yaw, Going = comes ? new Vector2(MathF.Sin(turn), MathF.Cos(turn)) * Police.Speed : Vector2.Zero, HalfWide = 1, HalfLong = 2.5f, Siren = siren });
                if (!things.Any(t => t.Id == -1 - lot)) things.Add(new Commotion { Id = -1 - lot, At = at });
            }

            // The jail's laundry truck, which stops for nobody.
            var (_, into) = LaundryRun.Now(town);
            LaundryRun.Scene laundry = LaundryRun.At(into, 0, -1), soon = LaundryRun.At(Math.Min(into + 0.2f, LaundryRun.Every - 0.01f), 0, -1);
            if (IsNear(laundry.Truck)) others.Add(new InTheRoad { At = laundry.Truck, Yaw = laundry.TruckYaw, Going = (soon.Truck - laundry.Truck) / 0.2f, HalfWide = LaundryRun.HalfWide, HalfLong = LaundryRun.HalfLong });

            var people = new List<(Vector2, Vector2)>();
            foreach (var (account, at, _, _, _, _) in _walkers.OnFootNow()) people.Add((at, Vector2.Zero));
            foreach (var chase in _walls.ChasesNow())
            {
                if (chase.Riding || chase.Kind != PatrolKind.OnFoot) others.Add(new InTheRoad { At = chase.Riding ? chase.At : chase.Left, Yaw = chase.Heading, HalfWide = 1, HalfLong = 2.5f });
                if (!chase.Riding) people.Add((chase.At, Vector2.Zero));
                if (!chase.Calm) things.Add(new Commotion { Id = (1L << 40) + chase.Officer, At = chase.At });
            }
            Vector2 Going(float yaw, float speed) => new Vector2(MathF.Sin(yaw * MathF.PI / 180), MathF.Cos(yaw * MathF.PI / 180)) * speed;
            var round = _walls.Round();
            foreach (var (officer, busy) in round)
            {
                var at = new Vector2(officer.X, officer.Z);
                if (busy || !IsNear(at)) continue;
                if (officer.Kind == PatrolKind.OnFoot) people.Add((at, Going(officer.Yaw, officer.Speed)));
                else if (IsStill(officer)) others.Add(new InTheRoad { At = at, Yaw = officer.Heading, HalfWide = 1, HalfLong = 2.5f });
            }
            foreach (var kid in _kids!.At(town)) people.Add((new Vector2(kid.X, kid.Z), Going(kid.Yaw, kid.Speed)));

            _crashes.RemoveAll(c => c.until < now);
            foreach (var (what, _) in _crashes) things.Add(what);
            _hitAndRuns.RemoveAll(h => h.until < now);
            foreach (var (what, account, _) in _hitAndRuns)
            {
                sights.Add(what);
                _cases[what.Id] = (-1, account, what.At);
            }
            foreach (var s in sights) if (s.Lot >= 0 || s.Who != 0 && !s.Passing) _cases[s.Id] = (s.Lot, s.Who, s.At);
            if (_cases.Count > 200) foreach (long old in _cases.Keys.Order().Take(100).ToList()) _cases.Remove(old);
            var around = new Surroundings
            {
                Sights = sights, InTheWay = [.. _walkers.OnFootNow().Select(p => p.at), .. outside], IsDark = Patrols.IsDark(Town.Hour), IsHidden = (from, to) => Surroundings.Hidden(from, to, _walls.IsSolid, _walls.IsFenced), IsSolid = _walls.IsSolid, IsFenced = _walls.IsFenced,
                Remembers = (id, player) => _faces.Of(Memories.LotOf(id), player), Home = id => WayHome(id, town), Booth = Road.At(WhileYouWereOut.Rules.Phones.BoothAt.X, WhileYouWereOut.Rules.Phones.BoothAt.Y), Phone = Road.At(WhileYouWereOut.Rules.Phones.BoothAt.X, WhileYouWereOut.Rules.Phones.BoothAt.Y + 0.9f),
            };
            _bystanders.Run(dt, late => _folk!.At(town, late), things, IsWalkedNear, around);
            (calls, shouts, faces) = (_bystanders.TakeCalls(), _bystanders.TakeShouts(), _bystanders.TakeFaces());
            if (now - _talked > TimeSpan.FromSeconds(10))
            {
                _talked = now;
                talks.AddRange(_ours.Select(lot => (lot, trip: Lives.OutNow(lot, Lives.Clock(town)))).Where(t => t.trip is { What: Errand.Talk } trip && t.lot < trip.Other && IsOurs(t.lot) && IsOurs(trip.Other)
                    && Lives.Clock(town) - trip.Meets is var into && into >= 0 && into < trip.Talks).Select(t => (t.lot, t.trip!.Other)));
            }
            foreach (int id in _bystanders.TakeWentHome())
            {
                // They stay in till they'd have been back, and by then it doesn't matter how late any of this made them.
                int lot = -1 - id;
                _heldUp.TryRemove(lot, out _);
                _motoring.Forgive(TripKind.Motorist, OwnersCars.ComingId(lot));
                if (Lives.OutNow(lot, Lives.Clock(town)) is not { } trip) continue;
                (_keptIn[lot], _ranHome[lot]) = (trip.Back, true);
            }
            foreach (var person in _bystanders.People) if (person.Here) people.Add((person.At, Going(person.Yaw, person.Speed)));
            foreach (int lot in _ours)
            {
                // Or everybody who's ever stopped to stare would be that much later for the rest of their lives.
                if (_heldUp.TryGetValue(lot, out float was) && Lives.IsSettled(lot, Lives.Clock(town), was))
                {
                    _bystanders.Forgive(Lives.IdOf(lot));
                    _motoring.Forgive(TripKind.Motorist, OwnersCars.ComingId(lot));
                }
                if (_bystanders.LateBy(Lives.IdOf(lot)) + LateHome(lot) is var late && late != 0) _heldUp[lot] = late;
                else _heldUp.TryRemove(lot, out _);
            }

            _motoring.Run(dt, late => Trips(town, late), others, people, IsNear);
            // Everybody's pulled over for these, and they still have to get by.
            _walkers.DriveRides([.. others, .. _motoring.Cars.Where(c => c.Shown).Select(c => c.Box)], [.. people.Select(p => p.Item1)]);
            _drove = now.Ticks;
            foreach (var car in _motoring.Cars)
                if (car.Kind == TripKind.Patrol) _patrolling[car.Id] = (car.Late, car.Where, car.Facing, car.Shown);
            foreach (int gone in _patrolling.Keys.Where(id => _motoring.Find(TripKind.Patrol, id) == null).ToList()) _patrolling.TryRemove(gone, out _);
        }
        // A break-in has a lock of its own, so all of this waits until nothing's held.
        foreach (var (who, player) in faces)
            if (Memories.LotOf(who) is >= 0 and var home) _robberies.RememberFace(home, player, robbed: false);
        foreach (var (one, other) in talks) _faces.Talk(one, other);
        if (talked != _talked) _faces.Fade();
        foreach (var (lot, at) in shouts) _robberies.ShoutAt(lot, at);
        foreach (var (who, what, fromHome) in calls) CallIn(who, what, fromHome);
    }

    /// <summary>One of the neighbors has got to a phone, and this is what they say when somebody picks up. (docs/plan-people.md)</summary>
    void CallIn(int who, long what, bool fromHome)
    {
        (int lot, long account, Vector2 at) about;
        lock (_gate)
            if (!_cases.TryGetValue(what, out about)) return;
        if (fromHome && _robberies.IsLineCut(-1 - who))
        {
            lock (_gate) _bystanders.NobodyAnswered(what); // the line's dead
            return;
        }
        if (about.lot >= 0) _robberies.CallFromStreet(about.lot, what);
        else if (what < 0)
        {
            // Only somebody who knows them calls about that.
            Terminal.Say("WALK", $"somebody who knows {_walkers.LoggedName(about.account)}'s face called the police about them", Shade.Loud);
            _walls.Report(about.account);
        }
        else if (_walkers.IsAtTheWheel(about.account) && _walkers.QuarryOf(about.account) is { } them && Vector2.Distance(them.Van, about.at) < StillThere)
        {
            Terminal.Say("WALK", $"somebody called the police on {_walkers.LoggedName(about.account)} for running somebody over", Shade.Loud);
            _pursuits.Crime(about.account, null);
        }
    }

    /// <summary>Whoever's been standing around in somebody else's yard, which is only ever something to stare at. And whoever the neighbors would know, wherever they are.</summary>
    void AddOdd(List<Spectacle> sights, DateTime now)
    {
        lock (_standing)
        {
            var here = new HashSet<long>();
            foreach (var (account, at, along, left, flags, _) in _walkers.OnFootNow())
            {
                here.Add(account);
                if (!_standing.TryGetValue(account, out var was) || Vector2.Distance(was.at, at) > Budges) _standing[account] = was = (at, now);
                long who = _faces.IsKnown(account) && !_walls.IsMasked(account) ? account : 0;
                // A new number every few minutes, so that it's worth another look by then.
                long number = -(account * 1000003 + now.Ticks / TimeSpan.TicksPerMinute / 5);
                if (who != 0) sights.Add(new Spectacle { Id = number - (1L << 44), At = at, Lot = -1, Who = who, Passing = true });
                if ((now - was.since).TotalSeconds < StandsAround || !_walls.IsTrespassing(account, along, left, flags)) continue;
                sights.Add(new Spectacle { Id = number - (1L << 43), At = at, Lot = -1, Who = who });
            }
            foreach (long gone in _standing.Keys.Where(k => !here.Contains(k)).ToList()) _standing.Remove(gone);
        }
    }

    /// <summary>How long it'd take somebody to get back to their own front door the way they came, and going on. Null for anybody who isn't from here, or is off on a trip.</summary>
    (float back, float on)? WayHome(int id, DateTime town)
    {
        int lot = -1 - id;
        if (id >= 0 || !_ours.Contains(lot)) return null;
        double then = Lives.Clock(town) - _bystanders.LateBy(id) - LateHome(lot);
        return Lives.OutNow(lot, then) is { Away: false } trip ? ((float)(then - trip.Leaves), (float)(trip.Back - then)) : null;
    }

    /// <summary>One of our own lives there, and a burglar isn't keeping them in.</summary>
    bool IsOurs(int lot) => _ours.Contains(lot) && !_keptIn.ContainsKey(lot);

    float LateHome(int lot) => _motoring.LateBy(TripKind.Motorist, OwnersCars.ComingId(lot));

    /// <summary>Where somebody's own car is. One that couldn't get into its spot stands in the road next to it. (OwnersCars)</summary>
    CarIs WhereIs(in ParkedCar car, DateTime town, Func<int, float> late, out Motorist going)
    {
        going = default;
        if (car.Owner is not { } lot || !IsOurs(lot)) return CarIs.Parked;
        var where = OwnersCars.At(car, _side, Lives.Clock(town), _bystanders.LateBy(Lives.IdOf(lot)), late, out going);
        if (where != CarIs.Parked || !_motoring.IsBeside(TripKind.Motorist, OwnersCars.ComingId(lot))) return where;
        going = OwnersCars.Standing(car, lot);
        return CarIs.Driving;
    }

    /// <summary>In its spot, for everybody else to go around. While it's on the road, it's one of the traffic.</summary>
    bool IsAtCurb(in ParkedCar car, DateTime town)
    {
        if (WhereIs(car, town, id => _motoring.LateBy(TripKind.Motorist, id), out _) != CarIs.Parked) return false;
        // It might have only just stopped, and it's not in its own way.
        return car.Owner is not { } lot || _motoring.Find(TripKind.Motorist, OwnersCars.ComingId(lot)) is not { Shown: true };
    }

    /// <summary>One that isn't on a round: it's sitting outside somebody's house, or an operator put it there.</summary>
    static bool IsStill(Officer officer) => officer.Id < 0 || Extra.Is(officer.Id);

    IEnumerable<Trip> Trips(DateTime town, Func<TripKind, int, float> late)
    {
        foreach (var (o, busy) in _walls.Round(id => late(TripKind.Patrol, id)))
            if (o.Kind != PatrolKind.OnFoot && !IsStill(o) && !busy)
                yield return new Trip { Kind = TripKind.Patrol, Id = o.Id, Along = o.Along, Left = o.Left, Speed = o.Speed, Way = o.Left > 0 ? -1 : 1, HalfWide = 0.97f, HalfLong = 2.5f };
        foreach (var m in _motorists!.At(town, id => late(TripKind.Motorist, id)))
        {
            var (wide, @long, _) = ParkedCars.SizeOf(m.Model);
            yield return new Trip { Kind = TripKind.Motorist, Id = m.Id, Along = m.Along, Left = m.Left, Speed = m.Speed, Way = m.Way, HalfWide = wide, HalfLong = @long };
        }
        foreach (var (car, _) in _parked)
            if (WhereIs(car, town, id => late(TripKind.Motorist, id), out var going) == CarIs.Driving)
                yield return new Trip { Kind = TripKind.Motorist, Id = going.Id, Along = going.Along, Left = going.Left, Speed = going.Speed, Way = going.Way, HalfWide = car.HalfWide, HalfLong = car.HalfLong };
        foreach (var truck in CrewTruck.For(WhileYouWereOut.Rules.Crews.At(town, Math.Max(1, _side / 4), id => late(TripKind.Truck, id)), _side))
        {
            var (along, left) = truck.At(truck.Away(truck.Visit.Into));
            var (before, behind, beside) = truck.Cones(truck.Visit.Into);
            yield return new Trip { Kind = TripKind.Truck, Id = truck.Visit.Id, Along = along, Left = left, Speed = truck.SpeedAt(truck.Visit.Into), Way = truck.Way, HalfWide = truck.Side, HalfLong = truck.Half, Before = before, Behind = behind, Beside = beside };
        }
    }

    // What the games hear

    /// <summary>In seconds, since the server started, which is short enough for a game to do sums with.</summary>
    double Clock(long ticks) => TimeSpan.FromTicks(ticks - _began).TotalSeconds;

    static float Cm(float meters) => MathF.Round(meters, 2);

    object Near(Vector2 here)
    {
        lock (_gate)
            return new
            {
                time = Math.Round(Clock(_drove), 3),
                cars = _motoring.Cars.Where(c => (c.Shown || c.Held || c.Gone) && Vector2.Distance(c.Where, here) < CarsSeen + 10).Select(c => new
                {
                    kind = (int)c.Kind + 1, id = c.Id, late = Cm(c.Late), x = Cm(c.Where.X), z = Cm(c.Where.Y), yaw = MathF.Round(c.Facing, 1), speed = MathF.Round(c.Speed, 1), honks = c.Honks, bumps = c.Bumps,
                }).ToArray(),
                people = _bystanders.People.Where(p => p.Here && Vector2.Distance(p.At, here) < Seen).Select(p => new
                {
                    id = p.Id, late = Cm(p.Late), x = Cm(p.At.X), z = Cm(p.At.Y), yaw = MathF.Round(p.Yaw, 1), speed = MathF.Round(p.Speed, 1), doing = (int)p.Doing, yells = p.Yells,
                }).Concat(_keptIn.Keys.Select(lot => (lot, Road.Lot(lot).at)).Where(k => Vector2.Distance(k.at, here) < CarsSeen + 10).Select(k => new
                {
                    id = Lives.IdOf(k.lot), late = 0f, x = Cm(k.at.X), z = Cm(k.at.Y), yaw = 0f, speed = 0f, doing = (int)Bystanders.Does.Indoors, yells = 0,
                })).ToArray(),
            };
    }

    // What somebody's van runs into. Their game says so, since it's what knows first, and it's only believed if they were there and going fast enough

    void Hit(long account, int what, int id)
    {
        if (what == Shoves)
        {
            Shove(account, id);
            return;
        }
        bool wanted = false;
        (Vector2 at, float yaw, int officer)? comes = null;
        lock (_gate)
        {
            if (!_walkers.IsAtTheWheel(account) || !_vans.TryGetValue(account, out var van)) return;
            var going = van.top;
            float fast = going.Length();
            if (what == HitPerson)
            {
                if (fast < Knocks || _bystanders.Find(id) is not { } person || Vector2.Distance(person.At, van.at) > HitsWithin || !_bystanders.Knock(id, van.at, going)) return;
                Crash(person.At);
                if (_hitAndRuns.Count < 20) _hitAndRuns.Add((new Spectacle { Id = (1L << 41) + ++_numbers, At = person.At, Lot = -1, Crime = true, Plain = true }, account, DateTime.UtcNow.AddSeconds(SeenLasts)));
                (wanted, comes) = Witness(person.At);
                Terminal.Say("WALK", $"{_walkers.LoggedName(account)} ran somebody over{(wanted ? ", and a cop saw it" : "")}", Shade.Loud);
            }
            else if (what is HitPatrol or HitMotorist or HitTruck)
            {
                var kind = (TripKind)(what - 1);
                if (fast < 1.5f || _motoring.Find(kind, id) is not { } car || Vector2.Distance(car.Where, van.at) > HitsWithin) return;
                if (!_motoring.Bump(kind, id, van.at, going) || fast < Rams) return;
                Crash(car.Where);
                if (kind != TripKind.Patrol) return;
                (wanted, comes) = (true, (car.Where, car.Facing, id));
                Terminal.Say("WALK", $"{_walkers.LoggedName(account)} rammed a police car", Shade.Loud);
            }
        }
        if (wanted) _pursuits.Crime(account, comes);
    }

    /// <summary>Whoever's on their way to call the police, or in the way, is on the ground instead. From the yard they're robbing, or on the street.</summary>
    void Shove(long account, int id)
    {
        Vector2? from = _robberies.Inside(account) is { } job ? Road.OutOfLot(job.Lot, job.X, job.Z) : _walkers.FeetOnStreet(account);
        if (from is not { } at) return;
        lock (_gate)
        {
            if (_bystanders.Find(id) is not { } person || Vector2.Distance(person.At, at) > ShovesWithin || !_bystanders.Shove(id, at)) return;
            _crashes.Add((new Commotion { Id = (1L << 41) + ++_numbers, At = person.At }, DateTime.UtcNow.AddSeconds(CrashLasts)));
        }
        Terminal.Say("WALK", $"{_walkers.LoggedName(account)} shoved somebody who'd seen too much", Shade.Loud);
    }

    /// <summary>Somebody standing there's emptied a trash can over one of the neighbors. Where they are, or null if it didn't get them. (Issue 59)</summary>
    Vector2? Dump(int id, Vector2 from)
    {
        lock (_gate)
        {
            if (_bystanders.Find(id) is not { } person || Vector2.Distance(person.At, from) > TrashCan.Throws || !_bystanders.Soak(id, from)) return null;
            // Everybody else has a good look.
            _crashes.Add((new Commotion { Id = (1L << 41) + ++_numbers, At = person.At }, DateTime.UtcNow.AddSeconds(CrashLasts)));
            return person.At;
        }
    }

    void Crash(Vector2 at) => _crashes.Add((new Commotion { Id = (1L << 41) + ++_numbers, At = at, Scary = true }, DateTime.UtcNow.AddSeconds(CrashLasts)));

    /// <summary>Whether an officer saw that, and which car they're in, if they're in one. One on foot calls it in.</summary>
    (bool, (Vector2, float, int)?) Witness(Vector2 at)
    {
        float reach = Patrols.IsDark(Town.Hour) ? SeesInDark : SeesByDay;
        (bool, (Vector2, float, int)?) saw = (false, null);
        float nearest = reach;
        foreach (var (officer, busy) in _walls.Round())
        {
            var from = _patrolling.TryGetValue(officer.Id, out var car) && car.here ? car.at : new Vector2(officer.X, officer.Z);
            float far = Vector2.Distance(from, at);
            if (busy || JailRound.IsOne(officer.Id) || far >= nearest || StreetChases.Hidden(from, at, _walls.IsSolid)) continue;
            nearest = far;
            saw = (true, officer.Kind == PatrolKind.Car && !IsStill(officer) ? (from, car.here ? car.yaw : officer.Heading, officer.Id) : null);
        }
        return saw;
    }
}
