using System.Collections.Concurrent;
using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// The police after somebody's van, from when they drive off with them there until they're lost or caught. Everybody on the street is told
/// about the same cars. (docs/plan-cops.md)
/// </summary>
public sealed class Pursuits
{
    sealed class Pursuit
    {
        public required CarChase Chase;
        public required long Who; // whoever has the van, which a crew can hand over
        public required int Lot, Cash; // where it started, and what they took of it in cash
        public required (bool counts, bool alone) Job; // whether it went down as one they'd got away with
        public int Haul; // what the police have had off them
        public int Among = 1; // how many of them were in the van when it was taken, which is how many pay for it
        public bool Settled;
        public DateTime Ran = DateTime.UtcNow;
        public Quarry Last;
        public volatile long[] Caught = [];
    }

    public readonly record struct Quarry(bool Driving, bool Gone, Vector2 Van, float VanYaw, Vector2? Feet, float Height = 0);

    const float Seen = 150, SeenLeaving = 90; // meters
    const float PatrolWithin = 300, NotOnTop = 60, NobodyWithin = 75; // of the van, and of anybody at all

    readonly Lock _gate = new(); // over _going. Nothing's asked of a job or a purse while it's held
    readonly List<Pursuit> _going = [];
    readonly ConcurrentQueue<Pursuit> _new = new();
    readonly ConcurrentDictionary<long, (int n, string how)> _told = new();
    readonly ConcurrentDictionary<long, bool> _wanted = new(); // whoever has a van they're after. Money asks with its own lock held, so this one needs none
    readonly Walkers _walkers;
    readonly Walls _walls;
    readonly Money _money;
    readonly Accounts _accounts;
    readonly Houses _houses;
    readonly Robberies _robberies;
    int _ids;

    public Pursuits(Walkers walkers, Walls walls, Money money, Accounts accounts, Houses houses, Robberies robberies)
    {
        (_walkers, _walls, _money, _accounts, _houses, _robberies) = (walkers, walls, money, accounts, houses, robberies);
        robberies.DroveOff = Begin;
        var every = robberies.Every;
        robberies.Every = () =>
        {
            every();
            Tick();
        }; // or nobody'd be left to notice that the last one's gone
        money.IsWanted = _wanted.ContainsKey;
        var followed = robberies.IsFollowed;
        robberies.IsFollowed = account => followed(account) || IsWanted(account); // no hiding in somebody's house, and calling it a job
        var moved = walkers.Moved;
        walkers.Moved = () =>
        {
            moved();
            Tick();
        };
        walkers.TakeChaseCar = who =>
        {
            if (!_offered.TryGetValue(who, out var car)) return null;
            car.IsTaken = true;
            return (car.Id, car.At, car.Yaw);
        };
        walkers.Pursuit = new Walkers.Chasing(here => (object[])[.. (object[])CarsNear(here), .. RidesNear(here)], Told, IsWanted);
    }

    void Begin(long who, int lot, (Vector2 at, float yaw, float wait, int officer)? car, int cash, (bool, bool) job)
    {
        var chase = new CarChase(1 + _walkers.RidingWith(who).Count) { IsFenced = _walls.IsFenced };
        if (car is { } first)
        {
            if (first.officer != 0) _robberies.CallAway(first.officer);
            chase.Join(NextId(), first.at, first.yaw, first.wait);
        }
        _wanted[who] = true;
        _new.Enqueue(new Pursuit { Chase = chase, Who = who, Lot = lot, Cash = cash, Job = job });
        Terminal.Say("HEIST", $"lot {lot}  the police are after {_accounts.Logged(who)}'s van", Shade.Loud);
    }

    /// <summary>One comes up behind somebody's van, for an operator trying it out. False if they're after it already, or it isn't being driven.</summary>
    public bool Chase(long who)
    {
        const float behind = 25;
        if (IsWanted(who) || _robberies.IsOnJob(who) || !_walkers.IsAtTheWheel(who) || _walkers.QuarryOf(who) is not { } them) return false;
        var (along, left) = Road.From(them.Van.X, them.Van.Y);
        float turn = (them.VanYaw - Road.YawAt(along)) * MathF.PI / 180, way = MathF.Cos(turn) < 0 ? -1 : 1;
        var side = Road.SideAt(along);
        float from = Math.Clamp(along - way * behind, side?.Starts ?? Road.WestEnd + 5, side?.Ends ?? Road.NorthEnd(_houses.PerSide()) - 5);
        Begin(who, -1, (Road.At(from, -way), Road.Turned(from, way > 0 ? 90 : 270), 0, 0), 0, (false, false));
        return true;
    }

    /// <summary>They've run somebody over in front of a cop, or rammed one. Car is the one that comes after them, if there's one right there. (Issue 22)</summary>
    public void Crime(long who, (Vector2 at, float yaw, int officer)? car)
    {
        if (IsWanted(who) || _robberies.IsOnJob(who) || !_walkers.IsAtTheWheel(who)) return; // the police at a job know their own business
        Begin(who, -1, car is { } c ? (c.at, c.yaw, Startled, c.officer) : null, 0, (false, false));
    }

    const float Startled = 1.2f; // seconds until they've put it in gear

    /// <summary>Every car that's after somebody, for the rest of the traffic to get out of the way of.</summary>
    public List<(long who, Vector2 at, float yaw, float speed, bool siren)> CarsNow()
    {
        lock (_gate) return [.. _going.SelectMany(p => p.Chase.Cars.Select(c => (p.Who, c.At, c.Yaw, c.Speed, !p.Chase.Over && p.Chase.Started && c.Cop == CarChase.CopIs.InCar))), .. _walkers.Rides().Select(r => (r.Who, r.At, r.Yaw, r.Speed, r.On))];
    }

    /// <summary>Whoever's after them leaves it.</summary>
    public void CallOff(long who)
    {
        lock (_gate)
            foreach (var p in _going)
                if (IsIn(p, who)) p.Chase.CallOff();
    }

    int NextId() => Interlocked.Increment(ref _ids);

    bool IsIn(Pursuit p, long account) => p.Who == account || _walkers.SeatOf(account) > 0 && _walkers.LeaderOf(account) == p.Who;

    /// <summary>The police are after them, or the van they're in.</summary>
    public bool IsWanted(long account) => _wanted.ContainsKey(account) || _walkers.SeatOf(account) > 0 && _walkers.LeaderOf(account) is { } driver && _wanted.ContainsKey(driver);

    /// <summary>Everybody's game says where it is several times a second, and that's what keeps this moving.</summary>
    void Tick()
    {
        if (_new.IsEmpty && _going.Count == 0) return;
        List<Action>? after = null;
        lock (_gate)
        {
            while (_new.TryDequeue(out var added))
            {
                foreach (var old in _going.Where(p => p.Who == added.Who && !p.Chase.Over)) added.Chase.Take(old.Chase); // two jobs in one night, and the same cars
                _going.RemoveAll(p => p.Chase.Done || p.Who == added.Who && !p.Chase.Over);
                _going.Add(added);
            }
            var now = DateTime.UtcNow;
            foreach (var p in _going.ToList())
            {
                float dt = (float)(now - p.Ran).TotalSeconds;
                if (dt < 0.045f) continue; // everybody's game asks, and it doesn't take that many
                p.Ran = now;
                if (!p.Chase.Over && _walkers.LeaderOf(p.Who) is { } leads && leads != p.Who && _walkers.SeatOf(p.Who) > 0)
                {
                    _wanted.TryRemove(p.Who, out _);
                    _wanted[p.Who = leads] = true;
                }
                bool had = p.Chase.HasVan;
                if (_walkers.QuarryOf(p.Who) is { } q) p.Last = q;
                else p.Last = p.Last with { Gone = true };
                p.Chase.Stays = () => Array.Exists(p.Caught, who => _walkers.IsKept(who));
                var them = new CarChase.Quarry { Driving = p.Last.Driving, Gone = p.Last.Gone, Van = p.Last.Van, VanYaw = p.Last.VanYaw, Feet = p.Last.Feet, Height = p.Last.Height };
                // A short step at a time, or a car would go through things.
                for (float left = Math.Min(dt, 0.5f); left > 0.001f; left -= 0.1f)
                    p.Chase.Run(Math.Min(left, 0.1f), Patrols.IsDark(Town.Hour), them, _walls.IsSolid, More, at => _walkers.IsAnybodyNear(at, SeenLeaving));
                if (p.Chase.HasVan && !had && !p.Chase.Over) (after ??= []).Add(() => TakeVan(p));
                if (p.Chase.Over && !p.Settled)
                {
                    p.Settled = true;
                    (after ??= []).Add(() => Settle(p));
                }
                if (p.Chase.Done) _going.Remove(p);
            }
        }
        if (after == null) return;
        foreach (var what in after) what(); // only once it's settled can they unload
    }

    /// <summary>The nearest patrol car, or if there isn't one, somebody from the station: up ahead, where nobody can see it turn up.</summary>
    (int, Vector2, float)? More(Vector2 van, int way)
    {
        int perSide = _houses.PerSide();
        float along = Road.From(van.X, van.Y).along;
        if (Town.TestHour == null)
        {
            var patrols = new Patrols(perSide);
            _robberies.Brief(patrols);
            var near = patrols.At(Town.Now, _walls.LateBy).Where(o => o.Kind == PatrolKind.Car && o.Id >= 0 && !Extra.Is(o.Id) && !_robberies.IsBusy(o.Id))
                .Select(o => (o, far: ShortWay.Far(Road.From(o.X, o.Z).along, along))).Where(o => o.far is > NotOnTop and < PatrolWithin).OrderBy(o => o.far).ToList();
            if (near.Count > 0)
            {
                var (officer, _) = near[0];
                _robberies.CallAway(officer.Id);
                return (NextId(), new Vector2(officer.X, officer.Z), officer.Heading);
            }
        }
        foreach (int side in new[] { way, -way })
            for (float off = 150; off <= 330; off += 30)
            {
                if (Road.Step(along, side, off) is not { } there) break;
                var (from, goes) = there;
                if (Road.IsMain(from) && (from < Road.WestEnd + 5 || from > Road.NorthEnd(perSide) - 5)) break;
                var at = Road.At(from, goes); // on the right, coming this way
                if (!_walkers.IsAnybodyNear(at, NobodyWithin)) return (NextId(), at, Road.Turned(from, goes > 0 ? 270 : 90));
            }
        return null;
    }

    void Say(long who, string how) => _told.AddOrUpdate(who, _ => (1, how), (_, was) => (was.n + 1, how));

    /// <summary>They got to it with nobody at the wheel. Anybody who'd stayed in it is caught.</summary>
    void TakeVan(Pursuit p)
    {
        p.Haul += _money.SeizeVan(p.Who, p.Cash);
        p.Cash = 0;
        Say(p.Who, "van");
        var riders = _walkers.RidingWith(p.Who);
        p.Among = riders.Count + 1;
        foreach (long rider in riders) Bust(p, rider, p.Among);
    }

    void Settle(Pursuit p)
    {
        try
        {
            Reckon(p);
        }
        finally
        {
            _wanted.TryRemove(p.Who, out _);
        }
    }

    /// <summary>What it cost them, if they were caught.</summary>
    void Reckon(Pursuit p)
    {
        string name = _accounts.Logged(p.Who);
        if (p.Chase.End == CarChase.Ending.Lost)
        {
            Say(p.Who, "lost");
            foreach (long rider in _walkers.RidingWith(p.Who)) Say(rider, "lost");
            _money.DriverStopped(p.Who, arrested: false);
            Terminal.Say("HEIST", $"lot {p.Lot}  {name} lost the police{(p.Chase.HasVan ? ", but not the van" : "")}", Shade.Loud);
            return;
        }
        var riders = _walkers.RidingWith(p.Who);
        bool had = p.Chase.HasVan;
        if (!had) p.Haul += _money.SeizeVan(p.Who, p.Cash);
        List<long> all = had ? [p.Who] : [p.Who, .. riders];
        foreach (long who in all) Bust(p, who, had ? p.Among : all.Count);
        _money.DriverStopped(p.Who, arrested: true);
        _money.PayCrews();
        Terminal.Say("HEIST", $"lot {p.Lot}  {name} {(p.Chase.End == CarChase.Ending.InVan ? "was dragged out of the van" : "was caught on foot")}", Shade.Loud);
    }

    sealed class Offer(int id, Vector2 at, float yaw)
    {
        public readonly int Id = id;
        public readonly Vector2 At = at;
        public readonly float Yaw = yaw;
        public volatile bool IsTaken;
    }

    // The car that could take somebody to the jail, while they're being arrested. The jail asks with locks of its own held, so this one needs none.
    readonly ConcurrentDictionary<long, Offer> _offered = new();
    const float BackToIt = 12; // meters, for a cop who got out of it

    /// <summary>The nearest one that's stopped on the road, facing along it, with its driver near enough to get back in. Null while it's still after somebody.</summary>
    Offer? CarFor(Pursuit p)
    {
        lock (_gate)
        {
            if (!p.Chase.Over) return null;
            var them = p.Last.Feet ?? p.Last.Van;
            return p.Chase.Cars.Where(c => c.Speed < 1 && Vector2.Distance(c.At, them) < BackToIt && Vector2.Distance(c.Eyes, c.At) < BackToIt && JailRide.Needed(c.At) && IsAlongTheRoad(c.At, c.Yaw) && new JailRide(c.At, c.Yaw).PullsAwayCleanly())
                .OrderBy(c => c.Holds ? 0 : 1).ThenBy(c => Vector2.Distance(c.At, them)).Select(c => new Offer(c.Id, c.At, c.Yaw)).FirstOrDefault();
        }
    }

    static bool IsAlongTheRoad(Vector2 at, float yaw)
    {
        var (along, left) = Road.From(at.X, at.Y);
        return Math.Abs(left) < Road.Half && Math.Abs(MathF.Cos((yaw - Road.Turned(along, 90)) * MathF.PI / 180)) > 0.8f;
    }

    void Bust(Pursuit p, long who, int among)
    {
        _robberies.ArrestedOnRoad(who);
        p.Caught = [.. p.Caught, who];
        if (CarFor(p) is { } car) _offered[who] = car;
        try
        {
            _money.BustOnRoad(who, _accounts.Logged(who), p.Haul / among, _robberies.Records?.Of(who).Busted == 0);
        }
        finally
        {
            if (_offered.TryRemove(who, out var offer) && offer.IsTaken)
                lock (_gate) p.Chase.Drop(offer.Id);
        }
        _robberies.Records?.WasBusted(who);
        if (p.Job.counts && who == p.Who) _robberies.Records?.DidNotGetAway(who, p.Job.alone);
        Say(who, "busted");
    }

    // What the games hear

    object CarsNear(Vector2 here)
    {
        lock (_gate)
            return _going.SelectMany(p => p.Chase.Cars.Where(c => Vector2.Distance(c.At, here) < Seen).Select(c => new
            {
                id = c.Id, lot = p.Lot, x = MathF.Round(c.At.X, 2), z = MathF.Round(c.At.Y, 2), yaw = MathF.Round(c.Yaw, 1), speed = MathF.Round(c.Speed, 1), after = p.Chase.Over ? 0 : _walkers.KeyOf(p.Who),
                siren = !p.Chase.Over && p.Chase.Started, isOut = c.Cop != CarChase.CopIs.InCar, copX = MathF.Round(c.CopAt.X, 2), copZ = MathF.Round(c.CopAt.Y, 2), copY = MathF.Round(c.CopY, 2), copYaw = MathF.Round(c.CopYaw, 1), copSpeed = MathF.Round(c.CopSpeed, 1), holds = c.Holds,
            })).ToArray();
    }

    /// <summary>The ones taking somebody to the jail look the same as any others, with nobody out of them.</summary>
    IEnumerable<object> RidesNear(Vector2 here) => _walkers.Rides().Where(r => Vector2.Distance(r.At, here) < Seen).Select(r => new
    {
        id = r.Id, lot = -1, x = MathF.Round(r.At.X, 2), z = MathF.Round(r.At.Y, 2), yaw = MathF.Round(r.Yaw, 1), speed = MathF.Round(r.Speed, 1), after = r.On ? _walkers.KeyOf(r.Who) : 0, siren = r.On,
        isOut = false, copX = 0f, copZ = 0f, copY = 0f, copYaw = 0f, copSpeed = 0f, holds = false, fromX = r.From.X, fromZ = r.From.Y, so = r.So, rate = MathF.Round(r.Rate, 3), side = MathF.Round(r.Side, 2), leans = MathF.Round(r.Leans, 1),
        isParked = r.IsParked, comes = r.Comes, was = r.Was, parkedAt = r.ParkedAt, facing = r.Facing, isSecond = r.IsSecond,
    });

    /// <summary>Whether they're after this one, whether they can see them, and the last thing that came of it, with a number that's new each time.</summary>
    object? Told(long account)
    {
        var (n, how) = _told.GetValueOrDefault(account);
        lock (_gate)
        {
            var on = _going.Find(p => !p.Chase.Over && IsIn(p, account));
            return on == null && n == 0 ? null : new { on = on != null, seen = on?.Chase.IsBlind == false, n, how = how ?? "" };
        }
    }
}
