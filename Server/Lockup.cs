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
        public bool IsBehind => Opened == null && Vents.IsBehind(Far);
    }

    const double MostAtOnce = 2; // seconds that count between one thing heard from their game and the next
    const double SeenFor = 0.5; // seconds of being looked at, at the lock
    const float StillThere = 20; // meters outside the jail's walls, for somebody who's only just out of their cell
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
    int _count;

    public Lockup(Database database, Accounts accounts, Money money, Walkers walkers, Crews crews, Walls walls, Evidence evidence, Laundry laundry)
    {
        (_database, _accounts, _money, _walkers, _crews, _walls, _laundry) = (database, accounts, money, walkers, crews, walls, laundry);
        database.Run("""
            CREATE TABLE IF NOT EXISTS lockup (account INTEGER PRIMARY KEY REFERENCES accounts (id) ON DELETE CASCADE,
                fine INTEGER NOT NULL, first INTEGER NOT NULL, cell INTEGER NOT NULL, spot INTEGER NOT NULL, seconds REAL NOT NULL)
            """, c => c.ExecuteNonQuery());
        database.Run("SELECT account, fine, first, cell, spot, seconds FROM lockup", c =>
        {
            using var row = c.ExecuteReader();
            while (row.Read())
                _in[row.GetInt64(0)] = new Prisoner { Fine = (int)row.GetInt64(1), First = row.GetInt64(2) != 0, Cell = (int)row.GetInt64(3), Spot = (int)row.GetInt64(4), Left = row.GetDouble(5), More = (int)row.GetInt64(1) / 2, N = ++_count };
            return 0;
        });
        money.Arrest = Arrest;
        walkers.CellOf = Step;
        walkers.IsLockedUp = account => _in.TryGetValue(account, out var p) && (p.Opened == null || !p.Stepped);
        evidence.MatesIn = MatesIn;
        walkers.IsInCell = account => _in.TryGetValue(account, out var p) && p.Opened == null;
        evidence.CellsOpen = () => _in.IsEmpty ? 0 : _in.Values.Where(p => p.Opened != null && !p.Outside && !p.Vent).Aggregate(0, (all, p) => all | 1 << p.Cell);
        evidence.Breakouts = () => _in.IsEmpty ? (0, false) : (_in.Values.Where(p => p.Vent || p.Dug >= Vents.DigTakes).Aggregate(0, (all, p) => all | 1 << p.Cell), Runaways().Any(r => r.noticed && walkers.HidingIn(r.account) is not { Truck: true }));
        walkers.IsInmate = IsIn;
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
    public void Forget(long account) => _in.TryRemove(account, out _);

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
            _in[account] = now;
            Save(account, now);
        }
        Terminal.Say("HEIST", $"{_accounts.Logged(account)} is locked up, in cell {Jail.NameOf(_in[account].Cell)}, over ${fine:n0}", Shade.Loud);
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
        if (!_in.TryGetValue(account, out var p)) return null;
        bool save, bring, over;
        double left;
        bool caught = false, opened = false, dug, crawled = false;
        lock (p)
        {
            var now = DateTime.UtcNow;
            double dt = Math.Clamp((now - p.Heard).TotalSeconds, 0, MostAtOnce);
            // Closing the game halfway out is no way out.
            bool quit = now - p.Heard > QuitAfter;
            if (quit) p.Far = 0;
            if (quit && p.Opened != null) Shut(p);
            dug = p.Dug >= Vents.DigTakes;
            // Somebody who's never set foot outside it hasn't escaped, whoever opened it. It's only shut again.
            if (p.Opened is { } since && !p.Stepped)
            {
                if (given.How == Walkers.OnFoot && Jail.FarFrom(given.At) < StillThere && !Jail.IsInCell(p.Cell, given.At)) p.Stepped = true;
                else if ((now - since).TotalSeconds > Jail.NoticedAfter) Shut(p);
            }
            if (p.Opened == null) crawled = Crawl(p, given, dt);
            if (p.Opened == null && !p.IsBehind)
            {
                p.Left -= dt;
                Pick(p, given, Math.Min(dt, 0.5), out caught, out opened);
            }
            dug = !dug && p.Dug >= Vents.DigTakes;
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
        save |= caught;
        if (over)
        {
            LetGo(account, p, Jail.AfterWaiting(p.Fine, p.First));
            return null;
        }
        if (bring)
        {
            _crews.GetOut(account);
            // A crew's van stays with the crew. Anybody else's is out front when they get out.
            if (_walkers.MatesOf(account).Count == 0) _walkers.MoveVan(account, Jail.VanAlong, Jail.VanLeft, Jail.VanYaw);
        }
        if (save)
            lock (_database.Changing)
                if (_in.TryGetValue(account, out var still) && still == p) Save(account, p); // not somebody who's paid since
        bool held;
        lock (p)
        {
            // On foot, and somewhere they could have got to from there. Anything else, and they never left.
            held = p.Opened == null || !p.Outside && (given.How != Walkers.OnFoot || Jail.FarFrom(given.At) > StillThere);
            if (!held && !Jail.IsInside(given.At)) p.Outside = true;
        }
        return new Walkers.Locked(p.Cell, p.IsBehind ? Vents.At(p.Cell, p.Far).at : Jail.InCell(p.Cell, p.Spot), p.Spot, (int)Math.Ceiling(left), p.Fine, Jail.AfterWaiting(p.Fine, p.First), p.First, p.N)
        {
            Open = p.Opened != null, Held = held, Picked = (float)Math.Min(1, p.Picked / Jail.PickTakes), Tries = p.Tries, By = p.By, Dug = (float)Math.Min(1, p.Dug / Vents.DigTakes), InVent = p.IsBehind, Vent = p.Vent,
        };
    }

    static void Shut(Prisoner p) => (p.Opened, p.Stepped, p.Outside, p.Picked, p.By, p.Dug, p.Far, p.Vent, p.Spotted) = (null, false, false, 0, null, 0, 0, false, false);

    /// <summary>Along the back of the cells, no faster than anybody can crawl. True once they're out of the other end. Called with them held.</summary>
    static bool Crawl(Prisoner p, Walkers.Spot given, double dt)
    {
        const float slack = 0.3f, off = 0.5f;
        if (p.Dug < Vents.DigTakes || given.How != Walkers.OnFoot) return false;
        var (far, away) = Vents.Nearest(p.Cell, given.At);
        if (!Vents.IsBehind(far) && Jail.IsInCell(p.Cell, given.At)) p.Far = 0;
        else if (away < off) p.Far = Math.Min(far, p.Far + Vents.Crawls * 1.4f * (float)dt + slack);
        if (p.Far < Vents.Long(p.Cell) - 0.2f) return false;
        // Their gate's still shut, and nobody's any the wiser.
        (p.Opened, p.Stepped, p.Vent, p.Far) = (DateTime.UtcNow, true, true, 0);
        return true;
    }

    /// <summary>At the lock, or behind the poster with a spoon, for as long as nobody's looking. What's done stays done until somebody is. Called with them held.</summary>
    void Pick(Prisoner p, Walkers.Spot given, double dt, out bool caught, out bool opened)
    {
        caught = opened = false;
        bool busy = p.Tries > 0 && given.How == Walkers.OnFoot && ((RobberFlags)given.Flags & RobberFlags.Swinging) != 0 && Jail.IsInCell(p.Cell, given.At);
        bool digs = busy && Vents.Has(p.Cell) && p.Dug < Vents.DigTakes && Vector2.Distance(given.At, Vents.Hole(p.Cell)) < Vents.Reach + 0.2f;
        bool at = digs || busy && Vector2.Distance(given.At, Jail.CellGate(p.Cell)) < Jail.PickReach;
        if (!at)
        {
            p.Seen = 0;
            return;
        }
        p.Seen = _walls.JailCops.Any(cop => JailRound.Notices(cop, given.At) || digs && Vents.Hears(cop, p.Cell)) ? p.Seen + dt : 0;
        if (p.Seen > SeenFor)
        {
            caught = true;
            p.Tries--;
            p.Fine += p.More;
            (p.Picked, p.Dug, p.Seen, p.Left) = (0, 0, 0, p.First ? Jail.FirstSentence : Jail.Sentence);
        }
        else if (digs) p.Dug += dt;
        else if ((p.Picked += dt) >= Jail.PickTakes) (opened, p.Opened) = (true, DateTime.UtcNow);
    }

    /// <summary>Whoever's out of their cell and hasn't lost the police yet, and whether anybody would know. The desk sees everything in the lobby, and the bell rings when a friend opens a cell.</summary>
    IEnumerable<(long account, bool noticed, bool outside)> Runaways()
    {
        foreach (var (account, p) in _in)
            if (p.Opened is { } at && p.Stepped)
                yield return (account, p.Outside || p.By != null || p.Spotted || (DateTime.UtcNow - at).TotalSeconds > (p.Vent ? Vents.NoticedAfter : Jail.NoticedAfter) || _walkers.FeetOnStreet(account) is { } feet && Jail.IsInside(feet) && !Jail.IsRestricted(feet), p.Outside);
    }

    /// <summary>Back in, with a bigger fine, and anything they picked up on the way out goes back where it was.</summary>
    void Retake(long account)
    {
        _laundry.Drop(account);
        lock (_database.Changing)
        {
            if (!_in.TryGetValue(account, out var was) || was.Opened == null) return;
            _money.KeepBelt(account);
            var now = new Prisoner { Fine = was.Fine + was.More, More = was.More, Tries = Math.Max(0, was.Tries - 1), First = was.First, Cell = was.Cell, Spot = was.Spot, VanBrought = was.VanBrought,
                Left = was.First ? Jail.FirstSentence : Jail.Sentence, N = Interlocked.Increment(ref _count) };
            _in[account] = now;
            Save(account, now);
        }
        Terminal.Say("HEIST", $"{_accounts.Logged(account)} was brought back to the jail", Shade.Loud);
    }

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
            LetGo(who.Id, p, p.Fine);
        }
        return Results.NoContent(); // out already is as good as paid
    }

    // A friend letting them out (step 4)

    /// <summary>Which cells have somebody from their crew behind a shut gate.</summary>
    int MatesIn(long account) => _in.IsEmpty ? 0 : _in.Where(i => i.Value.Opened == null && !i.Value.IsBehind && i.Key != account && _crews.Together(account, i.Key)).Aggregate(0, (all, i) => all | 1 << i.Value.Cell);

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
                if (p.Opened != null || p.IsBehind) continue;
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
        if (_in.IsEmpty || !HttpMethods.IsPost(context.Request.Method) || !Elsewhere().IsMatch(context.Request.Path.Value ?? "") || _accounts.WhoIs(context.Request) is not { } who || !IsIn(who.Id)) return next();
        bool out_ = _in.TryGetValue(who.Id, out var p) && p.Opened != null;
        if (out_ && OnTheWayOut().IsMatch(context.Request.Path.Value ?? "")) return next();
        return Results.BadRequest(out_ ? "Not while the police are after you." : "You're locked up.").ExecuteAsync(context);
    }
}
