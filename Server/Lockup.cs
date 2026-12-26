using System.Collections.Concurrent;
using System.Numerics;
using System.Text.RegularExpressions;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Who's locked up at the jail, what they owe, and how much longer they've got. They can pay the whole fine and leave, or sit it
/// out and pay half. Or they can pick the lock while nobody's looking, and it costs nothing if they get away. It's written down, so neither quitting nor a restart gets anybody out, and the time only counts while they're playing.
/// (docs/plan-station.md)
/// </summary>
public sealed partial class Lockup
{
    sealed class Prisoner
    {
        public int Fine, Cell, Spot, N;
        public bool First, VanBrought;
        public double Left;
        public Ride? Ride; // on the way there. Until it's over, they aren't in the cell
        public bool IsRiding => Ride is { HasThem: true };
        public bool IsWaiting => Ride is { IsHere: false };
        public (Vector2 at, float y) Stands; // while they wait for the car
        public Walk? Walk; // and from the car to it
        public bool Walks; // there's one to come, once the ride's over
        public bool IsComing => IsRiding || Walk is { HasThem: true } || Walks && Ride?.Now < Ride?.Car.Takes + QuitAfter.TotalSeconds;
        public DateTime Heard = DateTime.UtcNow, Saved = DateTime.UtcNow;

        // Getting out without paying. None of it's written down, so after a restart they're back in there with the lock as it was.
        public int More, Tries = Jail.PickTries; // what being caught at it adds
        public double Picked, Seen;
        public DateTime? Opened;
        public bool Stepped, Outside; // out of the cell, and out of the building. Until the first, nobody's done anything
        public string? By; // the friend who opened it

        // The way behind the poster: seconds of digging, how far along it they've crawled, whether that's how they got out, and whether somebody's seen them since
        public double Dug;
        public float Far;
        public bool Vent, Spotted;

        // Out of the building: changing clothes, tying the sheets, how far up the wall they are, and whether they've been over it
        public double Changed, Tied, Climbed;
        public bool Uniform, Known, Rope, Over, Clean; // Known is a cop having worked it out, and clean is having walked out with nobody after them
        public Vector2 Was;
        public Vector2? Last; // where they last were on their way out, as far as anybody believes
        public int Gates; // and what was open then
        public double WasAt;
        public float Pace;
        public bool IsDisguised => Uniform && !Known;
        public bool IsBehind => Opened == null && Vents.IsBehind(Far);
    }

    const double MostAtOnce = 2; // seconds that count between one thing heard from their game and the next
    const double SeenFor = 0.5; // seconds of being looked at, at the lock
    const float StillThere = 20; // meters outside the jail's walls, for somebody who's only just out of their cell
    const float BunkReach = 1.6f; // meters from their bunk, for the sheets
    const float FreeReach = 2.5f; // meters from a cell's gate, for a friend out in the hall
    static readonly TimeSpan QuitAfter = TimeSpan.FromSeconds(10);
    static readonly TimeSpan SavedEvery = TimeSpan.FromSeconds(10);

    readonly ConcurrentDictionary<long, Prisoner> _in = new();
    readonly Database _database;
    readonly Accounts _accounts;
    readonly Money _money;
    readonly Walkers _walkers;
    readonly Crews _crews;
    readonly Walls _walls;
    readonly Laundry _laundry;
    readonly Evidence _evidence;
    int _count;

    public Lockup(Database database, Accounts accounts, Money money, Walkers walkers, Crews crews, Walls walls, Evidence evidence, Laundry laundry, IConfiguration settings)
    {
        (_database, _accounts, _money, _walkers, _crews, _walls, _laundry) = (database, accounts, money, walkers, crews, walls, laundry);
        (_ridesOn, _walksOn) = (Town.IsOn(settings, "jailRide"), Town.IsOn(settings, "jailWalk"));
        walkers.WalksNear = WalksNear;
        (walkers.Rides, walkers.DriveRides, walkers.IsKept) = (RidesNow, DriveRides, IsKept);
        walkers.TakenIn = account => _in.TryGetValue(account, out var p) && p is { IsRiding: true, IsWaiting: false, Ride: { } ride } ? ride.Id : SeenRiding(account)?.id ?? 0;
        walkers.SeenRiding = SeenRiding;
        database.Run("""
            CREATE TABLE IF NOT EXISTS lockup (account INTEGER PRIMARY KEY REFERENCES accounts (id) ON DELETE CASCADE,
                fine INTEGER NOT NULL, first INTEGER NOT NULL, cell INTEGER NOT NULL, spot INTEGER NOT NULL, seconds REAL NOT NULL)
            """, c => c.ExecuteNonQuery());
        database.Run("SELECT account, fine, first, cell, spot, seconds FROM lockup", c =>
        {
            using var row = c.ExecuteReader();
            while (row.Read())
                _in[row.GetInt64(0)] = new Prisoner { Fine = (int)row.GetInt64(1), First = row.GetInt64(2) != 0, Cell = (int)row.GetInt64(3), Spot = (int)row.GetInt64(4), Left = row.GetDouble(5), More = (int)row.GetInt64(1) / 2, N = ++_count, Tries = row.GetInt64(3) == Jail.Solitary ? 0 : Jail.PickTries };
            return 0;
        });
        money.Arrest = Arrest;
        walkers.CellOf = Step;
        walls.Quitters = ShutOnQuitters;
        walkers.IsLockedUp = account => IsWalkedOut(account) || _in.TryGetValue(account, out var p) && (p.Opened == null || !p.Stepped);
        evidence.MatesIn = MatesIn;
        walkers.IsWaiting = IsWaiting;
        walkers.IsInCell = account => _in.TryGetValue(account, out var p) && p.Opened == null && !p.IsComing;
        _evidence = evidence;
        evidence.CellsOpen = () => evidence.AllOpen ? (1 << Jail.Cells) - 1 : _in.IsEmpty ? 0 : _in.Values.Where(p => p.Opened != null && !p.Outside && !p.Vent).Aggregate(0, (all, p) => all | 1 << p.Cell);
        evidence.Breakouts = () => _in.IsEmpty ? (0, evidence.AllOpen) : (_in.Values.Where(p => p.Vent || p.Dug >= Vents.Takes(p.Cell)).Aggregate(0, (all, p) => all | 1 << p.Cell), evidence.AllOpen || _in.Any(i => i.Value is { Opened: not null, Stepped: true, Clean: false } && IsMissed(i.Key, i.Value) && walkers.HidingIn(i.Key) is not { Truck: true }));
        walkers.Dressed = (account, own) => !_in.TryGetValue(account, out var p) || p.Clean || p.IsComing ? own : p.Uniform ? Outfits.Stolen(own) : Outfits.Inmate(own);
        walls.IsDisguised = account => _in.TryGetValue(account, out var p) && p.IsDisguised;
        evidence.TakeRope = TakeRope;
        evidence.EverybodyOut = EverybodyOut;
        walls.Spotted = account =>
        {
            if (_in.TryGetValue(account, out var p) && p.Opened != null) p.Spotted = true;
        };
        walls.Runaways = Runaways;
        walls.Retake = Retake;
        walls.GotAway = GotAway;
    }

    public void Map(WebApplication app)
    {
        app.MapPost("/station/pay", Pay);
        app.MapPost("/station/free", Free);
    }

    public bool IsIn(long account) => _in.ContainsKey(account);

    /// <summary>Their account's gone, and the cell's empty.</summary>
    public void Forget(long account)
    {
        _in.TryRemove(account, out _);
        _goingOut.TryRemove(account, out _);
    }

    /// <summary>Takes them in. Called with the money held, by whatever's just busted them. Somebody who's in already owes both.</summary>
    void Arrest(long account, int fine, bool first)
    {
        _laundry.Drop(account);
        lock (_database.Changing)
        {
            if (_in.TryGetValue(account, out var was)) (fine, first) = (fine + was.Fine, false);
            // The emptiest cell, one with a poster if they can, and a spot in it nobody else has.
            int cell = was?.Cell ?? Vents.Order.MinBy(c => _in.Values.Count(p => p.Cell == c));
            int spot = was?.Spot ?? Enumerable.Range(0, 100).First(s => !_in.Values.Any(p => p.Cell == cell && p.Spot == s));
            var now = new Prisoner { Fine = fine, First = first, Cell = cell, Spot = spot, Left = first ? Jail.FirstSentence : Jail.Sentence, More = fine / 2, N = Interlocked.Increment(ref _count) };
            bool isOut = was == null || was.Opened != null && was.Stepped; // somebody who'd got out goes back like anybody else
            now.Ride = isOut ? TakeAway(account) : was!.Ride;
            (now.Walk, now.Walks) = isOut ? (now.Ride == null ? WalkFromHere(account, cell, spot) : null, _walksOn && now.Ride != null) : (was!.Walk, was.Walks);
            _goingOut.TryRemove(account, out _);
            PutInCar(account, now);
            _in[account] = now;
            Save(account, now);
        }
        Terminal.Say("HEIST", $"{_accounts.Logged(account)} is {(_in[account].IsComing ? "on the way to being " : "")}locked up, in cell {Jail.NameOf(_in[account].Cell)}, over ${fine:n0}", Shade.Loud);
    }

    void PutInCar(long account, Prisoner p)
    {
        if (p.IsWaiting) p.Stands = _walkers.WaitsAt(account) ?? (p.Ride!.Caught, 0);
        else if (p is { IsRiding: true, Ride: { } ride } && ride.Where is var car) _walkers.PutInCar(account, car.at, car.yaw);
    }

    void Save(long account, Prisoner p)
    {
        p.Saved = DateTime.UtcNow;
        _database.Run("INSERT OR REPLACE INTO lockup (account, fine, first, cell, spot, seconds) VALUES ($account, $fine, $first, $cell, $spot, $seconds)", c => c.ExecuteNonQuery(),
            ("$account", account), ("$fine", p.Fine), ("$first", p.First ? 1 : 0), ("$cell", p.Cell), ("$spot", p.Spot), ("$seconds", p.Left));
    }

    /// <summary>Their game's just been heard from. Lets them out once their time's up. Null if they aren't in, or aren't any more.</summary>
    Walkers.Locked? Step(long account, Walkers.Spot given)
    {
        if (!_in.TryGetValue(account, out var p)) return WalkedOut(account);
        if (p.IsRiding) _crews.GetOut(account); // out of the van, and into the back of the car
        bool save, bring, over;
        double left;
        bool caught = false, opened = false, dug, crawled = false, changed = false, known = false;
        lock (p)
        {
            var now = DateTime.UtcNow;
            if (OnTheWay(p, now) is { } riding) return riding;
            if (WalkedIn(account, p, now) is { } walking) return walking;
            double dt = Math.Clamp((now - p.Heard).TotalSeconds, 0, MostAtOnce);
            // Closing the game halfway out is no way out.
            double silent = (now - p.Heard).TotalSeconds;
            bool quit = now - p.Heard > QuitAfter;
            if (quit) p.Far = 0;
            if (quit && p.Opened != null) Shut(p);
            // Their connection dropped while they ran for it, and they've come back further off than anybody goes between one look and the next.
            bool ran = p.Opened != null && !p.Outside && given.How == Walkers.OnFoot && Jail.FarFrom(given.At) > StillThere && MadeIt(account, p, given.At, silent);
            dug = p.Dug >= Vents.Takes(p.Cell);
            // Somebody who's never set foot outside it hasn't escaped, whoever opened it. It's only shut again.
            if (p.Opened is { } since && !p.Stepped)
            {
                if (ran || given.How == Walkers.OnFoot && Jail.FarFrom(given.At) < StillThere && !Jail.IsInCell(p.Cell, given.At)) p.Stepped = true;
                else if ((now - since).TotalSeconds > Jail.NoticedAfter) Shut(p);
            }
            if (p.Opened == null) crawled = Crawl(p, given, dt);
            if (p.Opened == null && !p.IsBehind)
            {
                p.Left -= dt;
                Pick(account, p, given, Math.Min(dt, 0.5), out caught, out opened);
            }
            else if (p.Opened != null && p.Stepped && !p.Outside && given.How == Walkers.OnFoot) Sneak(account, p, given, Math.Min(dt, 0.5), out changed, out known);
            if (ran) GetOut(p);
            dug = !dug && p.Dug >= Vents.Takes(p.Cell);
            p.Heard = now;
            (left, over) = (p.Left, p.Left <= 0);
            bring = !p.VanBrought;
            p.VanBrought = true;
            save = now - p.Saved > SavedEvery;
        }
        if (opened) Terminal.Say("HEIST", $"{_accounts.Logged(account)} picked the lock of cell {Jail.NameOf(p.Cell)}", Shade.Loud);
        if (dug) Terminal.Say("HEIST", $"{_accounts.Logged(account)} dug through the wall of cell {Jail.NameOf(p.Cell)}", Shade.Loud);
        if (crawled) Terminal.Say("HEIST", $"{_accounts.Logged(account)} crawled out from behind cell {Jail.NameOf(p.Cell)}", Shade.Loud);
        if (caught) Terminal.Say("HEIST", $"{_accounts.Logged(account)} was caught trying to get out of cell {Jail.NameOf(p.Cell)}", Shade.Loud);
        if (changed) Terminal.Say("HEIST", $"{_accounts.Logged(account)} got into a uniform at the jail", Shade.Loud);
        if (known) Terminal.Say("HEIST", $"a cop saw through {_accounts.Logged(account)}'s uniform", Shade.Loud);
        save |= caught;
        if (over)
        {
            WalkOut(account, p, Jail.AfterWaiting(p.Fine, p.First));
            return WalkedOut(account);
        }
        if (bring)
        {
            _crews.GetOut(account);
            // A crew's van stays with the crew. Anybody else's is out front when they get out.
            if (_walkers.MatesOf(account).Count == 0) _walkers.MoveVanUnseen(account, Jail.VanAlong, Jail.VanLeft, Jail.VanYaw, () => _walkers.IsInCell(account));
        }
        if (save)
            lock (_database.Changing)
                if (_in.TryGetValue(account, out var still) && still == p) Save(account, p); // not somebody who's paid since
        bool held;
        lock (p)
        {
            // On foot, and somewhere they could have got to from there. Anything else, and they never left.
            held = p.Opened == null || !p.Outside && (given.How != Walkers.OnFoot || Jail.FarFrom(given.At) > StillThere);
            // Nobody's behind the back wall who hasn't been over it, under it, or through it.
            if (!held && !p.Outside && !Jail.IsInside(given.At) && (p.Over || p.Vent && p.Cell == Jail.Solitary || !Breakout.IsBehindTheWall(given.At) || (_evidence.Gates & Jail.WeakWall) != 0))
                GetOut(p);
            (p.Last, p.Gates) = (p.Opened == null ? Jail.InCell(p.Cell, p.Spot) : held ? null : given.At, _evidence.Gates);
        }
        return new Walkers.Locked(p.Cell, p.IsBehind ? Vents.At(p.Cell, p.Far).at : Jail.InCell(p.Cell, p.Spot), p.Spot, (int)Math.Ceiling(left), p.Fine, Jail.AfterWaiting(p.Fine, p.First), p.First, p.N)
        {
            Open = p.Opened != null, Held = held, Picked = (float)Math.Min(1, p.Picked / Jail.PickTakes), Tries = p.Tries, By = p.By, Dug = (float)Math.Min(1, p.Dug / Vents.Takes(p.Cell)), InVent = p.IsBehind, Vent = p.Vent,
            Under = p.IsBehind ? Vents.Floor(p.Cell, p.Far) : 0, Changed = p.Uniform ? 1 : (float)Math.Min(0.99, p.Changed / Breakout.ChangeTakes), Tied = (float)Math.Min(1, p.Tied / Breakout.TieTakes), Rope = p.Rope, Known = p.Known,
        };
    }

    /// <summary>Out of the building, and in their own clothes again.</summary>
    static void GetOut(Prisoner p) => (p.Outside, p.Clean, p.Uniform) = (true, p.IsDisguised, false);

    /// <summary>Whether somebody who's gone quiet for a few seconds could really have got as far as they say, through what was open. Called with them held.</summary>
    bool MadeIt(long account, Prisoner p, Vector2 at, double silent)
    {
        if (_walkers.HidingIn(account) is { Truck: true }) return true; // the driver's doing the running
        if (p.Last is not { } from) return false;
        if (p.Over) from = Breakout.RopeEnds;
        return JailReach.CouldHave(from, at, silent, _evidence.CellsOpen(), p.Gates | _evidence.Gates);
    }

    bool IsPlaying(Prisoner p) => DateTime.UtcNow - p.Heard <= QuitAfter;

    /// <summary>
    /// The jail goes on without anybody who's quit halfway out: they're back in the cell, it's shut, and nobody's looking for them. Unless
    /// there's a cop right behind them, who gets to catch them first.
    /// </summary>
    void ShutOnQuitters()
    {
        foreach (var (account, p) in _in)
        {
            if (p.Opened == null || IsPlaying(p) || _walls.IsHunted(account)) continue;
            lock (p)
                if (p.Opened != null && !IsPlaying(p)) Shut(p);
        }
    }

    static void Shut(Prisoner p)
    {
        (p.Opened, p.Stepped, p.Outside, p.Picked, p.By, p.Dug, p.Far, p.Vent, p.Spotted) = (null, false, false, 0, null, 0, 0, false, false);
        (p.Changed, p.Climbed, p.Uniform, p.Known, p.Over, p.Clean, p.WasAt, p.Pace, p.Last) = (0, 0, false, false, false, false, 0, 0, null);
    }

    /// <summary>On their way out of the building: getting changed, tying sheets together, and up the wall. All of it's counted here, however their game says it's going. Called with them held.</summary>
    void Sneak(long account, Prisoner p, Walkers.Spot given, double dt, out bool changed, out bool known)
    {
        changed = known = false;
        var flags = (RobberFlags)given.Flags;
        var feet = given.At;
        bool busy = (flags & RobberFlags.Swinging) != 0;
        if (given.Time - p.WasAt is var so && so > 0.3)
        {
            p.Pace = so < 2 ? Vector2.Distance(p.Was, feet) / (float)so : 0;
            (p.Was, p.WasAt) = (feet, given.Time);
        }
        bool hunted = _walls.IsHunted(account);
        if (!p.Uniform && busy && !hunted && Vector2.Distance(feet, Breakout.Lockers) < Breakout.LockersReach + 0.3f)
        {
            p.Changed += dt;
            if (p.Changed >= Breakout.ChangeTakes) changed = p.Uniform = true;
        }
        else if (!p.Rope && busy && Vector2.Distance(feet, Breakout.Pile) < Breakout.PileReach + 0.3f) Tie(p, dt);
        else if (p.IsDisguised)
        {
            bool wrong = busy || (flags & RobberFlags.Crouched) != 0 || p.Pace > Breakout.Hurrying;
            // The desk sees everything in the lobby.
            known = p.Known = hunted || wrong && Jail.IsInside(feet) && !Jail.IsRestricted(feet) || _walls.JailCops.Any(cop => Breakout.SeesThrough(cop, feet, wrong));
        }
        float up = _evidence.HasRope || p.Climbed > 0 ? Breakout.SoFar(feet, given.Y) : -1;
        p.Climbed = up < 0 ? 0 : Math.Min(up, p.Climbed + dt * 1.3 + 0.3);
        p.Over |= p.Climbed >= Breakout.ClimbUp - 0.3f;
    }

    static void Tie(Prisoner p, double dt)
    {
        if ((p.Tied += dt) >= Breakout.TieTakes) p.Rope = true;
    }

    bool TakeRope(long account)
    {
        if (!_in.TryGetValue(account, out var p)) return false;
        lock (p)
        {
            bool had = p.Rope;
            (p.Rope, p.Tied) = (false, 0);
            return had;
        }
    }

    /// <summary>Somebody's pulled the lever. It's for everybody, strangers too, but not for solitary.</summary>
    int EverybodyOut(long by)
    {
        int freed = 0;
        foreach (var (_, p) in _in)
            lock (p)
            {
                if (p.Opened != null || p.IsBehind || p.IsComing || p.Cell == Jail.Solitary || !IsPlaying(p)) continue;
                Shut(p);
                (p.Opened, p.By) = (DateTime.UtcNow, _accounts.NameOf(by));
                freed++;
            }
        return freed;
    }

    /// <summary>The first free spot in there, for somebody they're moving.</summary>
    int SpotIn(int cell, long but) => Enumerable.Range(0, 100).First(s => !_in.Any(i => i.Key != but && i.Value.Cell == cell && i.Value.Spot == s));

    /// <summary>Along the back of the cells, no faster than anybody can crawl. True once they're out of the other end. Called with them held.</summary>
    static bool Crawl(Prisoner p, Walkers.Spot given, double dt)
    {
        const float slack = 0.3f, off = 0.5f;
        if (p.Dug < Vents.Takes(p.Cell) || given.How != Walkers.OnFoot) return false;
        var (far, away) = Vents.Nearest(p.Cell, given.At);
        if (!Vents.IsBehind(far) && Jail.IsInCell(p.Cell, given.At)) p.Far = 0;
        else if (away < off) p.Far = Math.Min(far, p.Far + Vents.Crawls * 1.4f * (float)dt + slack);
        if (p.Far < Vents.Long(p.Cell) - 0.2f) return false;
        // Their gate's still shut, and nobody's any the wiser.
        (p.Opened, p.Stepped, p.Vent, p.Far) = (DateTime.UtcNow, true, true, 0);
        return true;
    }

    /// <summary>At the lock, or behind the poster with a spoon, for as long as nobody's looking. What's done stays done until somebody is. Called with them held.</summary>
    void Pick(long account, Prisoner p, Walkers.Spot given, double dt, out bool caught, out bool opened)
    {
        caught = opened = false;
        bool busy = (p.Tries > 0 || p.Cell == Jail.Solitary) && given.How == Walkers.OnFoot && ((RobberFlags)given.Flags & RobberFlags.Swinging) != 0 && Jail.IsInCell(p.Cell, given.At);
        bool digs = busy && Vents.Has(p.Cell) && p.Dug < Vents.Takes(p.Cell) && Vector2.Distance(given.At, Vents.Hole(p.Cell)) < Vents.Reach + 0.2f;
        // On their feet by the bunk. Nearer the gate than that, they're picking the lock.
        bool ties = busy && !digs && !p.Rope && p.Cell != Jail.Solitary && Vector2.Distance(given.At, Jail.Seat(p.Cell, p.Spot)) < BunkReach && Vector2.Distance(given.At, Jail.CellGate(p.Cell)) >= Jail.PickReach;
        bool at = digs || ties || busy && p.Cell != Jail.Solitary && Vector2.Distance(given.At, Jail.CellGate(p.Cell)) < Jail.PickReach;
        if (!at)
        {
            p.Seen = 0;
            return;
        }
        bool noticed = p.Cell == Jail.Solitary ? Vents.UntilHatch(Town.Now) <= 0 : _walls.JailCops.Any(cop => JailRound.Notices(cop, given.At) || digs && Vents.Hears(cop, p.Cell));
        p.Seen = noticed ? p.Seen + dt : 0;
        if (p.Seen > SeenFor)
        {
            caught = true;
            (p.Picked, p.Dug, p.Tied, p.Rope, p.Seen, p.Left) = (0, 0, 0, false, 0, p.First ? Jail.FirstSentence : Jail.Sentence);
            if (p.Cell == Jail.Solitary) return; // they fill it in, and there's nowhere worse to put anybody
            p.Tries--;
            p.Fine += p.More;
            if (p.Tries <= 0) (p.Cell, p.Spot, p.N) = (Jail.Solitary, SpotIn(Jail.Solitary, account), Interlocked.Increment(ref _count));
        }
        else if (digs) p.Dug += dt;
        else if (ties) Tie(p, dt);
        else if ((p.Picked += dt) >= Jail.PickTakes) (opened, p.Opened) = (true, DateTime.UtcNow);
    }

    /// <summary>Whoever's out of their cell and hasn't lost the police yet, and whether anybody would know. The desk sees everything in the lobby, and the bell rings when a friend opens a cell.</summary>
    IEnumerable<(long account, bool noticed, bool outside, bool clean)> Runaways()
    {
        foreach (var (account, p) in _in)
            if (p.Opened != null && p.Stepped) yield return (account, p.Outside || !p.IsDisguised && IsMissed(account, p), p.Outside, p.Clean);
    }

    /// <summary>They know somebody's out, whether or not they'd know them if they saw them.</summary>
    bool IsMissed(long account, Prisoner p) => p.Outside || p.By != null || p.Spotted || p.Known || (DateTime.UtcNow - p.Opened!.Value).TotalSeconds > (p.Vent ? Vents.NoticedAfter : Jail.NoticedAfter) ||
        !p.IsDisguised && _walkers.FeetOnStreet(account) is { } feet && Jail.IsInside(feet) && !Jail.IsRestricted(feet);

    /// <summary>Back in, with a bigger fine, and anything they picked up on the way out goes back where it was.</summary>
    void Retake(long account)
    {
        _laundry.Drop(account);
        lock (_database.Changing)
        {
            if (!_in.TryGetValue(account, out var was) || was.Opened == null) return;
            _money.KeepBelt(account);
            // Three times, and they've had enough of them.
            int tries = Math.Max(0, was.Tries - 1), cell = tries == 0 ? Jail.Solitary : was.Cell;
            var now = new Prisoner { Fine = was.Cell == Jail.Solitary ? was.Fine : was.Fine + was.More, More = was.More, Tries = tries, First = was.First, Cell = cell, Spot = cell == was.Cell ? was.Spot : SpotIn(cell, account), VanBrought = was.VanBrought,
                Left = was.First ? Jail.FirstSentence : Jail.Sentence, N = Interlocked.Increment(ref _count) };
            now.Ride = TakeAway(account);
            (now.Walk, now.Walks) = (now.Ride == null ? WalkFromHere(account, cell, now.Spot) : null, _walksOn && now.Ride != null);
            PutInCar(account, now);
            _in[account] = now;
            Save(account, now);
        }
        Terminal.Say("HEIST", $"{_accounts.Logged(account)} {(IsComingIn(account) ? "is on the way" : "was brought")} back to the jail", Shade.Loud);
    }

    bool IsComingIn(long account) => _in.TryGetValue(account, out var p) && p.IsComing;

    /// <summary>Nobody's after them any more, and nobody's getting paid.</summary>
    void GotAway(long account)
    {
        if (_in.TryGetValue(account, out var p) && p.Opened != null && LetGo(account, p, null)) Terminal.Say("HEIST", $"{_accounts.Logged(account)} got away", Shade.Loud);
    }

    /// <summary>False if somebody got there first, so nobody pays twice.</summary>
    bool LetGo(long account, Prisoner p, int? pays)
    {
        lock (_database.Changing)
        {
            if (!_in.TryRemove(KeyValuePair.Create(account, p))) return false;
            _database.Run("DELETE FROM lockup WHERE account = $account", c => c.ExecuteNonQuery(), ("$account", account));
            if (pays is { } fine) _money.PayBustFine(account, fine);
        }
        Terminal.Say("HEIST", $"{_accounts.Logged(account)} is out of jail", Shade.Loud);
        return true;
    }

    IResult Pay(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (_in.TryGetValue(who.Id, out var p))
        {
            if (p.Opened != null) return Results.BadRequest("It's too late for that.");
            if (p.IsComing) return Results.BadRequest("Not until you get there.");
            WalkOut(who.Id, p, p.Fine);
        }
        return Results.NoContent(); // out already is as good as paid
    }

    // A friend letting them out (step 4)

    /// <summary>Which cells have somebody from their crew behind a shut gate.</summary>
    int MatesIn(long account) => _in.IsEmpty ? 0 : _in.Where(i => i.Value.Opened == null && !i.Value.IsBehind && !i.Value.IsComing && IsPlaying(i.Value) && i.Value.Cell != Jail.Solitary && i.Key != account && _crews.Together(account, i.Key)).Aggregate(0, (all, i) => all | 1 << i.Value.Cell);

    public sealed record FreeIn(int Cell);

    /// <summary>Opens a cell from the hall, for everybody in it from their own crew. Anybody else in there stays put.</summary>
    IResult Free(HttpRequest request, FreeIn given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (given.Cell is < 0 or >= Jail.Cells) return Results.BadRequest("There's nothing like that.");
        if (_walkers.FeetOnStreet(who.Id) is not { } feet || !Jail.IsRestricted(feet) || Jail.IsInCell(given.Cell, feet) || Vector2.Distance(feet, Jail.CellGate(given.Cell)) > FreeReach) return Results.BadRequest("You're too far away.");
        int freed = 0;
        foreach (var (account, p) in _in)
        {
            if (p.Cell != given.Cell || account == who.Id || !_crews.Together(who.Id, account)) continue;
            lock (p)
            {
                if (p.Opened != null || p.IsBehind || p.IsComing || !IsPlaying(p)) continue;
                Shut(p);
                (p.Opened, p.By) = (DateTime.UtcNow, _accounts.NameOf(who.Id));
            }
            freed++;
            Terminal.Say("HEIST", $"{Terminal.Name(who)} opened cell {Jail.NameOf(p.Cell)} for {_accounts.Logged(account)}", Shade.Loud);
        }
        if (freed == 0) return Results.BadRequest("There's nobody of yours in there.");
        _walls.Ring(who.Id);
        return Results.NoContent();
    }

    /// <summary>For an operator trying it out: in if they're out, and out for nothing if they're in.</summary>
    public string Try(long account, bool first)
    {
        if (_in.TryGetValue(account, out var p)) return LetGo(account, p, null) ? "You're out" : "";
        if (_money.IsOnJob(account)) return "Not in the middle of a job.";
        _money.KeepBelt(account);
        Arrest(account, Shop.Fine, first);
        return "You're locked up";
    }

    /// <summary>Everything that starts something somewhere else. Their game doesn't offer it from a cell, so this is for one that's been told to.</summary>
    [GeneratedRegex("^/(street/-?[0-9]+/(rob|photo)|walkin|visit|work/start|money|shops/.*|graffiti/(start|done|clean)|phone/call|crew/ride|prove|repair|home/tools|front|hospital|station/(open|take|free|hide))/?$", RegexOptions.IgnoreCase)]
    private static partial Regex Elsewhere();

    /// <summary>What somebody who's on their way out of there can do about it.</summary>
    [GeneratedRegex("^/(crew/ride|station/(open|take|free|hide))/?$", RegexOptions.IgnoreCase)]
    private static partial Regex OnTheWayOut();

    public Task Watch(HttpContext context, Func<Task> next)
    {
        if (_in.IsEmpty && _goingOut.IsEmpty || !HttpMethods.IsPost(context.Request.Method) || !Elsewhere().IsMatch(context.Request.Path.Value ?? "") || _accounts.WhoIs(context.Request) is not { } who || !IsIn(who.Id) && !IsWalkedOut(who.Id)) return next();
        bool out_ = _in.TryGetValue(who.Id, out var p) && p.Opened != null;
        if (out_ && OnTheWayOut().IsMatch(context.Request.Path.Value ?? "")) return next();
        return Results.BadRequest(out_ ? "Not while the police are after you." : "You're locked up.").ExecuteAsync(context);
    }
}
