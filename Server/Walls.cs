using System.Collections.Concurrent;
using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// What's been sprayed on every wall, who's spraying one now, and the police who saw them. It stays on a player's place until they scrub it
/// off, and anywhere else for a day. Nobody's ever told who did it, unless a camera got their face. (0.8.10)
/// </summary>
public sealed partial class Walls
{
    public sealed record Asked(int Lot, int Piece, float X, float Y, float Z, float Yaw);
    public sealed record Which(long Id);

    sealed class Kept
    {
        public required Tag Tag;
        public long Account, At;
        public long? Owner; // null anywhere nobody owns
    }

    /// <summary>Somebody with the can going.</summary>
    sealed class Going
    {
        public required Tag Tag;
        public required float Takes;
        public required bool Job; // on a job there, and not just walking past
        public readonly DateTime Started = DateTime.UtcNow;
        public float For => (float)(DateTime.UtcNow - Started).TotalSeconds;
    }

    const float Early = 0.6f, LeftBehind = 20; // seconds: how much sooner a game can say it's done, and how long it can go without saying so
    const float Seen = 60, CameraSees = 14;

    readonly Database _database;
    readonly Accounts _accounts;
    readonly Houses _houses;
    readonly Walkers _walkers;
    readonly Money _money;
    readonly Hideouts _hideouts;
    readonly Cards _cards;
    readonly Robberies _robberies;
    readonly Evidence _evidence;

    /// <summary>Whoever's got out of a cell, whether anybody's noticed, and whether they're out of the building. What happens when they're caught, and when they aren't. Filled in by Lockup.</summary>
    public Func<IEnumerable<(long account, bool noticed, bool outside, bool clean)>> Runaways = () => [];

    /// <summary>Shuts the cell of anybody who's quit on their way out. Filled in by Lockup.</summary>
    public Action Quitters = () => { };

    /// <summary>In a uniform that nobody's seen through. Filled in by Lockup.</summary>
    public Func<long, bool> IsDisguised = _ => false;

    /// <summary>What they run after when something blows up, which isn't anybody.</summary>
    const long Blast = -1;
    DateTime _blown;
    readonly Dictionary<long, DateTime> _lit = []; // whoever's in a searchlight, since when. Only with the chases held

    /// <summary>The searchlights are on, and one of them's on this spot.</summary>
    bool IsLit(Vector2 at) => Patrols.IsDark(Town.Hour) && !_evidence.IsDark && Breakout.IsLit(at, Town.Now);
    public Action<long> Retake = _ => { }, GotAway = _ => { };
    readonly Dictionary<long, DateTime> _after = []; // when they were first sent after each of those. Only with the chases held

    readonly ConcurrentQueue<(long who, bool anywhere)> _rung = new();

    /// <summary>Somebody's just opened a cell from the hall, and the bell's going. The one there comes straight for them.</summary>
    public void Ring(long account) => Ring(account, false);
    void Ring(long account, bool anywhere) => _rung.Enqueue((account, anywhere)); // the towers have radios, so it doesn't matter who heard

    /// <summary>Whether the laundry's driver would see somebody there. Filled in by Laundry.</summary>
    public Func<Vector2, bool> IsNoticed = _ => false;

    /// <summary>He's seen this one and said so. Filled in by Lockup.</summary>
    public Action<long> Spotted = _ => { };
    readonly ConcurrentDictionary<long, DateTime> _spotted = new();
    static readonly TimeSpan ShoutsEvery = TimeSpan.FromSeconds(4);

    /// <summary>There's a cop running after them right now.</summary>
    public bool IsHunted(long account) => Array.IndexOf(_hunted, account) >= 0;
    volatile long[] _hunted = [];

    /// <summary>One of the cops after them has their eyes on this spot.</summary>
    public bool IsWatched(long account, Vector2 at)
    {
        lock (_chases) return _chases.Now.Any(c => c.After == account && !c.GoingBack && !StreetChases.Hidden(c.At, at, Jail.Building.BlocksSight));
    }

    /// <summary>The ones on duty at the jail, except any with something better to do.</summary>
    public IEnumerable<Officer> JailCops => _evidence.Cops.Where(c => Array.IndexOf(_chasing, c.Id) < 0);

    readonly HashSet<long> _trespassing = []; // whoever's been seen in the back of the jail. Only with the chases held

    readonly ConcurrentDictionary<long, DateTime> _dumps = new(); // whoever's just emptied a trash can on somebody
    readonly HashSet<long> _trashed = []; // and the ones who are still in trouble for it. Only with the chases held
    const float DumpSeenFor = 4; // seconds, for anybody who turns around to look

    readonly Lock _painting = new(); // over _tags. Nothing's asked of a job, a purse, or a house while it's held
    readonly Dictionary<long, Kept> _tags = [];
    readonly ConcurrentDictionary<long, Going> _going = new();
    readonly ConcurrentDictionary<int, (DateTime asked, string? text, HouseLayout? house)> _layouts = new();
    readonly ConcurrentDictionary<long, int> _fined = new();
    readonly StreetChases _chases = new();
    Patrols? _patrols;
    volatile int[] _chasing = []; // officers off their round. Never changed, only swapped for another
    int _side;
    DateTime _sideAsked, _parkedAsked, _ran;
    int[] _parkedAt = []; // the lots there's a car across from
    readonly ConcurrentDictionary<long, int> _heat = new(); // how the police feel about them: 1 is watching, 2 is coming along behind, and 3 is after them
    readonly ConcurrentDictionary<long, (DateTime asked, float record, int? lot)> _known = new();
    readonly ConcurrentDictionary<int, (DateTime asked, bool house, bool robbed)> _places = new();
    int _version = (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1_700_000_000); // never one from before a restart
    long _swept;

    public Walls(Database database, Accounts accounts, Houses houses, Walkers walkers, Money money, Hideouts hideouts, Cards cards, Robberies robberies, Evidence evidence)
    {
        (_database, _accounts, _houses, _walkers, _money, _hideouts, _cards, _robberies, _evidence) = (database, accounts, houses, walkers, money, hideouts, cards, robberies, evidence);
        evidence.Late = LateBy;
        walkers.LayoutOn = LayoutOf;
        evidence.Loud = account => Ring(account, anywhere: true);
        database.Run("SELECT id, lot, piece, x, y, z, yaw, scale, inside, account, owner, at FROM graffiti WHERE NOT gone", c =>
        {
            using var row = c.ExecuteReader();
            while (row.Read())
            {
                var tag = new Tag
                {
                    Id = row.GetInt64(0), Lot = row.GetInt32(1), Piece = row.GetInt32(2), At = new Vector3(row.GetFloat(3), row.GetFloat(4), row.GetFloat(5)),
                    Yaw = row.GetFloat(6), Scale = row.GetFloat(7), Inside = row.GetBoolean(8),
                };
                if (tag.Piece >= 0 && tag.Piece < Graffiti.Pieces.Length)
                    _tags[tag.Id] = new Kept { Tag = tag, Account = row.GetInt64(9), Owner = row.IsDBNull(10) ? null : row.GetInt64(10), At = row.GetInt64(11) };
            }
            return 0;
        });
        money.PaintOn = CountOn;
        walkers.Paint = new Walkers.Painting(() => _version, Near, Police, account => _fined.GetValueOrDefault(account), account => _heat.GetValueOrDefault(account), () => _parkedAt, robberies.LookingOutNow, () => robberies.Called, Bad, ExtrasNow);
        robberies.IsOnStreetChase = officer => Array.IndexOf(_chasing, officer) >= 0;
        robberies.IsFollowed = account => _heat.GetValueOrDefault(account) == Followed;
        walkers.Trashed = account => _dumps[account] = DateTime.UtcNow;
        walkers.Moved = Tick;
        robberies.Every = Tick; // or the last one out there could get away by closing the game
    }

    /// <summary>How far behind an officer is on their round.</summary>
    public float LateBy(int officer)
    {
        lock (_chases) return HowLate(officer);
    }

    // Filled in by Traffic: how long what's in the road has held a police car up, and where that's put it. (Issue 22)
    public Func<int, float> LateInTraffic = _ => 0;
    public Func<int, (Vector2 at, float yaw)?> InTraffic = _ => null;

    float HowLate(int officer) => _chases.LateBy(officer) + LateInTraffic(officer);

    /// <summary>Everybody on a round, where their round has them, and whether they're off it after somebody. More is how much later the traffic's made them, for whoever's working that out.</summary>
    public List<(Officer officer, bool busy)> Round(Func<int, float>? more = null)
    {
        if (Town.TestHour != null) return Town.TestCop is { } still ? [(still, false)] : [];
        lock (_chases)
        {
            if (_patrols == null) _robberies.Brief(_patrols = new Patrols(_side = _houses.PerSide()));
            more ??= LateInTraffic;
            return [.. _patrols.At(Town.Now, id => _chases.LateBy(id) + more(id)).Select(o => (o, _chases.Now.Any(c => c.Officer == o.Id) || _robberies.IsAtBreakIn(o.Id)))];
        }
    }

    public List<(int Officer, PatrolKind Kind, Vector2 At, Vector2 Left, float Heading, bool Riding, bool Calm)> ChasesNow()
    {
        lock (_chases) return [.. _chases.Now.Where(c => !JailRound.IsOne(c.Officer)).Select(c => (c.Officer, c.Kind, c.At, c.Left, c.Heading, c.Riding, c.Calm))];
    }

    /// <summary>The police cars at break-ins, and on the way to them, on the map.</summary>
    public List<(int lot, Vector2 at, float yaw, bool comes, bool siren)> Answering()
    {
        var cars = new List<(int, Vector2, float, bool, bool)>();
        foreach (var p in _walkers.Police())
        {
            bool comes = p.sirens > 0;
            if (!comes && p.cops.Length <= (p.round != 0 ? 1 : 0)) continue;
            if (!comes && (p.taken & 2) == 0 && p.who.Any(w => w is >= BreakIn.Responders and < BreakIn.Beat))
            {
                var second = WhileYouWereOut.Rules.Police.Coming(p.lot, new HouseLayout().Van, 0, false, out float turned, p.spots[1]);
                cars.Add((p.lot, Road.OutOfLot(p.lot, second.X, second.Z), (turned + Road.Lot(p.lot).yaw) % 360, false, false));
            }
            if ((p.taken & 1) != 0) continue; // it's on its way to the jail
            var at = WhileYouWereOut.Rules.Police.Coming(p.lot, new HouseLayout().Van, comes ? p.sirens * WhileYouWereOut.Rules.Police.Speed : 0, p.otherWay, out float yaw, p.spots[0]);
            cars.Add((p.lot, Road.OutOfLot(p.lot, at.X, at.Z), (yaw + Road.Lot(p.lot).yaw) % 360, comes, comes && !p.quiet));
        }
        return cars;
    }

    /// <summary>The streets that keep getting robbed, a line for each shift, for everybody's rounds to come out the same.</summary>
    string[] Bad()
    {
        lock (_chases)
        {
            _patrols ??= new Patrols(_side = _houses.PerSide());
            return [.. _robberies.TroubleFor(_patrols).Select(t => $"{t.shift} {t.streets}")];
        }
    }

    public void Map(WebApplication app)
    {
        app.MapGet("/graffiti", List);
        app.MapPost("/graffiti/start", Start);
        app.MapPost("/graffiti/stop", Stop);
        app.MapPost("/graffiti/done", Done);
        app.MapPost("/graffiti/clean", Clean);
    }

    // Where things are

    /// <summary>The house burglars see there, or null if there isn't one, or it's the storage lot.</summary>
    HouseLayout? LayoutOf(int lot)
    {
        if (lot < 0 || lot >= _houses.PerSide() * 2) return null;
        if (_layouts.TryGetValue(lot, out var known) && DateTime.UtcNow - known.asked < TimeSpan.FromSeconds(3)) return known.house;
        string? text = _houses.OnLot(lot) is { } row ? row.Live ?? "" : _hideouts.On(lot)?.Live;
        var house = known.asked != default && known.text == text ? known.house : text == null ? StandIns.For(lot) : text == "" ? null : HouseFile.Read(text);
        _layouts[lot] = (DateTime.UtcNow, text, house);
        return house;
    }

    /// <summary>Where they're standing on the map, how high up, and which lot's job they're on. Null if they're driving, or nowhere.</summary>
    (Vector2 at, float y, int? job)? Body(long account)
    {
        if (_robberies.Inside(account) is { } inside) return (Road.OutOfLot(inside.Lot, inside.X, inside.Z), inside.Y, inside.Lot);
        return _walkers.BodyOf(account) is { } body ? (body.at, body.y, null) : null;
    }

    static bool InReach((Vector2 at, float y, int? job) body, Tag tag) =>
        Vector2.Distance(body.at, Graffiti.OnMap(tag.Lot, tag.At)) < tag.Width / 2 + Graffiti.Reach + 1 && Math.Abs(tag.At.Y - 1.4f - body.y) < 2 && (body.job == null || body.job == tag.Lot);

    /// <summary>Whether there's a building on this spot of the map.</summary>
    public bool IsSolid(Vector2 at)
    {
        var (along, left) = Road.From(at.X, at.Y);
        if (StorageLot.Contains(at.X, at.Y)) return StorageLot.IsRow(at);
        foreach (var building in Building.All) if (building.Contains(at)) return building.IsSolid(at) && !(building.GateAt(at) is >= 0 and var gate && Jail.IsOpen(gate, _evidence.CellsOpen(), _evidence.Gates));
        int house = Road.HouseAt(along);
        if (house < 0 || Math.Abs(left) < Road.ToLot) return false;
        int lot = house * 2 + (left > 0 ? 0 : 1);
        var p = Road.InLot(lot, at.X, at.Y);
        return LayoutOf(lot)?.IsInside(new Vector3(p.X, 0.5f, p.Y)) == true;
    }

    /// <summary>Whether there's a fence between two spots near each other that's too high to hop.</summary>
    public bool IsFenced(Vector2 a, Vector2 b) => Fence.IsInTheWay(a, b, LayoutOf);

    // What the games hear

    IResult List(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        int? within = _robberies.Inside(who.Id)?.Lot ?? _walkers.HomeLot(who.Id);
        List<Kept> all;
        int version;
        lock (_painting) (all, version) = ([.. _tags.Values], _version);
        // Nobody's told about the ones they'd have to break in to see.
        var tags = all.Where(k => (!k.Tag.Inside || k.Tag.Lot == within) && Graffiti.Stands(LayoutOf(k.Tag.Lot), k.Tag)).OrderBy(k => k.Tag.Id);
        return Results.Ok(new { version, tags = tags.Select(k => Told(k.Tag)) });
    }

    static object Told(Tag t) => new { t.Id, t.Lot, t.Piece, t.At.X, t.At.Y, t.At.Z, t.Yaw, t.Scale, t.Inside };

    /// <summary>Everybody else near here with a can going, and how far along they are.</summary>
    object Near(long account, Vector2 here) => _going.Where(g => g.Key != account && (g.Value.Tag.Inside ? _robberies.Inside(account)?.Lot ?? _walkers.HomeLot(account) : g.Value.Tag.Lot) == g.Value.Tag.Lot &&
        Vector2.Distance(Graffiti.OnMap(g.Value.Tag.Lot, g.Value.Tag.At), here) < Seen)
        .Select(g => new { key = _walkers.KeyOf(g.Key), tag = Told(g.Value.Tag), so = MathF.Round(g.Value.For, 2), takes = g.Value.Takes }).ToArray();

    object Police()
    {
        lock (_chases)
        {
            if (_chases.IsQuiet) return Array.Empty<object>();
            var watched = _chases.Watched.ToDictionary(w => w.officer, w => w.at);
            return _chases.Late.Keys.Union(watched.Keys).Select(id => (id, late: _chases.LateBy(id), chase: _chases.Now.FirstOrDefault(c => c.Officer == id), look: watched.TryGetValue(id, out var at) ? at : (Vector2?)null)).Select(o => (object)new
            {
                id = o.id, late = MathF.Round(o.late, 2), watching = o.look != null, lookX = o.look?.X ?? 0, lookZ = o.look?.Y ?? 0, calm = o.chase?.Calm == true, chasing = o.chase != null, x = o.chase?.At.X ?? 0, z = o.chase?.At.Y ?? 0, y = o.chase?.Y ?? 0, yaw = o.chase?.Yaw ?? 0, speed = o.chase?.Speed ?? 0,
                leftX = o.chase?.Left.X ?? 0, leftZ = o.chase?.Left.Y ?? 0, heading = o.chase?.Heading ?? 0, caught = o.chase?.Caught == true, after = o.chase is { GoingBack: false, Following: false } c ? _walkers.KeyOf(c.After) : 0,
            }).ToArray();
        }
    }

    // Painting

    IResult Start(HttpRequest request, Asked given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (Body(who.Id) is not { } body) return Results.BadRequest("You're not there.");
        var house = LayoutOf(given.Lot);
        if (house == null && !(Graffiti.IsStorage(given.Lot) && Graffiti.Storage - given.Lot < Road.SquaresFor(_houses.PerSide()))) return Results.BadRequest("There's nothing there to paint.");
        if (Graffiti.Place(house, given.Lot, new Vector3(given.X, given.Y, given.Z), given.Yaw, given.Piece) is not { } tag) return Results.BadRequest("That won't fit there.");
        if (!InReach(body, tag)) return Results.BadRequest("You're too far away.");
        if (tag.Inside && body.job != tag.Lot && !_walkers.IsHomeOn(who.Id, tag.Lot)) return Results.BadRequest("That's inside, and you aren't.");
        if (!HasCan(who.Id, body.job)) return Results.BadRequest("You're out of spray paint.");
        List<Tag> covers;
        lock (_painting)
        {
            var here = OnPlace(given.Lot, house);
            covers = Graffiti.Covers(tag, here);
            if (here.Count - covers.Count >= Graffiti.MostOnPlace) return Results.BadRequest("There's no room left here. Go over something.");
        }
        var going = _going[who.Id] = new Going { Tag = tag, Takes = Graffiti.Seconds(tag, covers.Count > 0), Job = body.job != null };
        Terminal.Say("PAINT", $"{Where(tag.Lot)}  {Terminal.Name(who)} started on \"{Graffiti.Pieces[tag.Piece].Name}\"{(covers.Count > 0 ? ", over somebody else's" : "")}");
        return Results.Ok(new { takes = going.Takes, tag = Told(tag) });
    }

    List<Tag> OnPlace(int lot, HouseLayout? house) => [.. _tags.Values.Where(k => k.Tag.Lot == lot && Graffiti.Stands(house, k.Tag)).Select(k => k.Tag)];

    IResult Stop(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        _going.TryRemove(who.Id, out _);
        return Results.NoContent();
    }

    readonly Lock _finishing = new(); // so two at once can't both take the last bit of room

    IResult Done(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!_going.TryRemove(who.Id, out var going)) return Results.BadRequest("You stopped.");
        if (going.For < going.Takes - Early) return Results.BadRequest("You're not done yet.");
        var tag = going.Tag;
        var house = LayoutOf(tag.Lot);
        if (Body(who.Id) is not { } body || !InReach(body, tag) || !Graffiti.Stands(house, tag)) return Results.BadRequest("You're not there.");
        var row = tag.Lot < 0 ? null : _houses.OnLot(tag.Lot);
        bool theirs = row != null && row.Account == who.Id;
        // On a job, their tapes have it already.
        bool taped = row != null && !theirs && !going.Job && house!.Cameras.Any(c => Films(house, c, Road.InLot(tag.Lot, body.at.X, body.at.Y)));
        bool face = taped && !_money.Has(who.Id, Toolbelt.SkiMask);
        List<Tag> covered;
        lock (_finishing)
        {
            lock (_painting)
            {
                var here = OnPlace(tag.Lot, house);
                if (here.Count - Graffiti.Covers(tag, here).Count >= Graffiti.MostOnPlace) return Results.BadRequest("There's no room left here. Go over something.");
            }
            if (!TakeCan(who, body.job)) return Results.BadRequest("You're out of spray paint.");
            covered = Finish(tag, house, who, row?.Account, face);
        }
        if (taped)
        {
            string name = Graffiti.Pieces[tag.Piece].Name;
            if (face) _cards.For(row!.Account, who.Id);
            _money.Tell(row!.Account, face ? $"A camera got the face of whoever painted \"{name}\" on your place. Their house is marked on the street."
                : $"A camera saw somebody in a ski mask paint \"{name}\" on your place.");
        }
        Terminal.Say("PAINT", $"{Where(tag.Lot)}  {Terminal.Name(who)} finished \"{Graffiti.Pieces[tag.Piece].Name}\"{(taped ? face ? ", and a camera got their face" : ", and a camera saw a mask" : "")}", Shade.Loud);
        return Results.Ok(new { tag = Told(tag), covered = covered.Select(t => t.Id) });
    }

    /// <summary>Puts it on the wall, over whatever was there. Returns what it covered.</summary>
    List<Tag> Finish(Tag tag, HouseLayout? house, Account who, long? owner, bool face)
    {
        lock (_painting)
        {
            var covered = Graffiti.Covers(tag, OnPlace(tag.Lot, house));
            long now = Database.Now;
            tag.Id = _database.Run("""
                INSERT INTO graffiti (lot, piece, x, y, z, yaw, scale, inside, account, owner, at, face) VALUES ($lot, $piece, $x, $y, $z, $yaw, $scale, $inside, $account, $owner, $at, $face);
                SELECT last_insert_rowid();
                """, c => (long)c.ExecuteScalar()!, ("$lot", tag.Lot), ("$piece", tag.Piece), ("$x", tag.At.X), ("$y", tag.At.Y), ("$z", tag.At.Z), ("$yaw", tag.Yaw), ("$scale", tag.Scale),
                ("$inside", tag.Inside), ("$account", who.Id), ("$owner", (object?)owner ?? DBNull.Value), ("$at", now), ("$face", face));
            _tags[tag.Id] = new Kept { Tag = tag, Account = who.Id, Owner = owner, At = now };
            foreach (var old in covered) Remove(old.Id);
            _version++;
            return covered;
        }
    }

    /// <summary>The owner scrubs one off, by hand.</summary>
    IResult Clean(HttpRequest request, Which given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        Kept? kept;
        lock (_painting) _tags.TryGetValue(given.Id, out kept);
        if (kept == null) return Results.NoContent(); // it's gone, and that's what they wanted
        if (kept.Tag.Lot < 0 || _houses.OnLot(kept.Tag.Lot)?.Account != who.Id) return Results.BadRequest("It's not your wall.");
        if (Body(who.Id) is not { } body || !InReach(body, kept.Tag)) return Results.BadRequest("You're too far away.");
        lock (_painting)
        {
            Remove(given.Id);
            _version++;
        }
        Terminal.Say("PAINT", $"{Where(kept.Tag.Lot)}  {Terminal.Name(who)} scrubbed off \"{Graffiti.Pieces[kept.Tag.Piece].Name}\"");
        return Results.NoContent();
    }

    /// <summary>Kept in the database, for the news and for whose face was on camera.</summary>
    void Remove(long id)
    {
        _tags.Remove(id);
        _database.Run("UPDATE graffiti SET gone = 1 WHERE id = $id", c => c.ExecuteNonQuery(), ("$id", id));
    }

    /// <summary>Their account's gone, and so is everything they painted, and everything painted on their place.</summary>
    public void Forget(long account)
    {
        lock (_painting)
        {
            foreach (long id in _tags.Where(t => t.Value.Account == account || t.Value.Owner == account).Select(t => t.Key).ToList()) _tags.Remove(id);
            _version++;
        }
        _going.TryRemove(account, out _);
        _fined.TryRemove(account, out _);
        _heat.TryRemove(account, out _);
        _known.TryRemove(account, out _);
        _reported.TryRemove(account, out _);
    }

    static string Where(int lot) => lot < 0 ? "storage" : $"lot {lot}";

    bool HasCan(long account, int? job) => job != null ? _robberies.HasTool(account, Toolbelt.Can) : _money.Has(account, Toolbelt.Can);
    bool TakeCan(Account who, int? job) => job != null ? _robberies.UseTool(who.Id, Toolbelt.Can) : _money.UseTool(who.Id, Toolbelt.Can);

    static bool Films(HouseLayout house, CameraDef camera, Vector2 at)
    {
        var chest = new Vector3(at.X, 1.2f, at.Y);
        var off = chest - camera.Position;
        float far = off.Length();
        if (far > CameraSees || far < 0.1f) return false;
        float turn = MathF.Acos(Math.Clamp(Vector3.Dot(off / far, Vector3.Normalize(camera.LookAt - camera.Position)), -1, 1)) * 180 / MathF.PI;
        if (turn > camera.FieldOfView * 0.62f) return false;
        for (float t = 0.3f; t < far; t += 0.3f)
            if (house.IsInside(camera.Position + off / far * t)) return false;
        return true;
    }

    // What it does to people

    /// <summary>How many of other people's pieces show on this one's house and shops.</summary>
    int CountOn(long owner)
    {
        List<Tag> theirs;
        lock (_painting) theirs = [.. _tags.Values.Where(k => k.Owner == owner && k.Account != owner && !k.Tag.Inside).Select(k => k.Tag)];
        return theirs.Count(t => Graffiti.Stands(LayoutOf(t.Lot), t)); // not with the lock held, since looking up a house can wait for the database
    }

    /// <summary>Everybody's game says where it is several times a second, and that's what keeps the police moving.</summary>
    void Tick()
    {
        long now = Database.Now;
        if (now - Interlocked.Read(ref _swept) >= 30)
        {
            Interlocked.Exchange(ref _swept, now);
            lock (_painting)
            {
                var faded = _tags.Values.Where(k => k.Owner == null && now - k.At > Graffiti.FadesAfter).ToList();
                foreach (var old in faded) Remove(old.Tag.Id);
                if (faded.Count > 0) _version++;
            }
        }
        foreach (var (account, going) in _going)
            if (going.For > going.Takes + LeftBehind || Body(account) is not { } body || !InReach(body, going.Tag)) _going.TryRemove(account, out _);
        ExtrasGoHome();
        var behind = _walkers.OnFootNow().Where(p => Jail.IsRestricted(p.at) && _robberies.Inside(p.account) == null && !IsDisguised(p.account)).Select(p => (p.account, p.at)).ToList();
        foreach (var (account, at) in behind)
            if (IsNoticed(at) && (!_spotted.TryGetValue(account, out var before) || DateTime.UtcNow - before > ShoutsEvery))
            {
                _spotted[account] = DateTime.UtcNow;
                Spotted(account);
                Ring(account);
            }
        Quitters();
        var runaways = Runaways().ToList();
        if (Town.TestHour != null && Town.TestCop == null && _extras.IsEmpty && behind.Count == 0 && runaways.Count == 0 && !_evidence.IsLit && !_chasing.Any(JailRound.IsOne))
        {
            _heat.Clear();
            return; // nobody's on patrol
        }
        Park();
        var painting = _going.Where(g => !g.Value.Job && !g.Value.Tag.Inside).Select(g => (g.Key, Body(g.Key)?.at)).Where(g => g.at != null).Select(g => (g.Key, g.at!.Value)).ToList();
        painting.AddRange(behind); // being in there's as bad as a can of paint
        foreach (var (account, noticed, _, clean) in runaways)
            if (noticed && !clean && _walkers.FeetOnStreet(account) is { } feet && !behind.Any(b => b.account == account)) painting.Add((account, feet)); // anybody who sees them knows
        foreach (var (account, when) in _dumps)
            if ((DateTime.UtcNow - when).TotalSeconds > DumpSeenFor) _dumps.TryRemove(account, out _);
            else if (_robberies.Inside(account) == null && _walkers.FeetOnStreet(account) is { } feet) painting.Add((account, feet));
        List<long>? caught = null, littered = null, busted = null, retaken = null, away = null;
        var cops = _evidence.Cops;
        var facts = new Dictionary<long, (float along, float left, RobberFlags flags, bool phone)>();
        var walking = new List<(long, Vector2)>();
        foreach (var (account, at, along, left, flags, phone) in _walkers.OnFootNow())
        {
            if (_robberies.Inside(account) != null) continue;
            walking.Add((account, at));
            facts[account] = (along, left, flags, phone);
        }
        lock (_chases)
        {
            while (_robberies.HeldUp.TryDequeue(out var held)) _chases.HoldUp(held.officer, held.late);
            var utc = DateTime.UtcNow;
            if (walking.Count == 0 && painting.Count == 0 && runaways.Count == 0 && !_evidence.IsLit && _chases.IsQuiet) return;
            if ((utc - _ran).TotalSeconds < 0.05) return; // everybody's game asks, and it doesn't take that many
            _ran = utc;
            if (utc - _sideAsked > TimeSpan.FromSeconds(10)) (_side, _sideAsked) = (_houses.PerSide(), utc);
            if (_patrols?.PerSide != _side) _patrols = new Patrols(_side);
            _robberies.Brief(_patrols);
            List<Officer> officers = Town.TestHour == null ? [.. _patrols.At(Town.Now, HowLate).Select(InRoad)] : Town.TestCop is { } still ? [still, .. _robberies.Extras] : [.. _robberies.Extras];
            officers.RemoveAll(o => _robberies.IsAtBreakIn(o.Id) && !_chases.Now.Any(c => c.Officer == o.Id)); // nobody's in two places
            officers.AddRange(cops);
            foreach (var (account, _) in behind) _trespassing.Add(account);
            // The light on somebody for half a second is as good as a cop. Inside it brings one, and on the other side of the wall there's a rifle that goes with it.
            var seeable = behind.Concat(runaways.Where(r => r.outside && !r.clean).Select(r => (r.account, at: _walkers.FeetOnStreet(r.account) ?? default))).ToList();
            foreach (long out_ in _lit.Keys.Where(k => !seeable.Any(s => s.account == k && IsLit(s.at))).ToList()) _lit.Remove(out_);
            foreach (var (account, at) in seeable)
            {
                if (!IsLit(at) || _lit.TryAdd(account, utc) || (utc - _lit[account]).TotalSeconds < Breakout.LitFor) continue;
                _lit[account] = utc + ShoutsEvery;
                if (runaways.Any(r => r.account == account && r.outside)) (retaken ??= []).Add(account);
                else
                {
                    Spotted(account);
                    Ring(account, anywhere: true);
                }
            }
            if (_evidence.JustBlew())
            {
                _blown = utc;
                _evidence.OpenDoor(Jail.Dock);
                foreach (var cop in cops) _chases.Send(cop, Blast);
            }
            // Whoever they come across on the way there is more interesting than a hole.
            foreach (var chase in _chases.Now.Where(c => c.After == Blast && !c.GoingBack && !c.Caught))
                foreach (var (account, at) in behind)
                    if (Vector2.Distance(chase.At, at) < 16 && !StreetChases.Hidden(chase.At, at, Jail.Building.BlocksSight)) chase.After = account;
            foreach (long account in _dumps.Keys) _trashed.Add(account);
            while (_rung.TryDequeue(out var call))
            {
                long rang = call.who;
                _trespassing.Add(rang);
                if (_chases.Now.Any(c => c.After == rang && !c.GoingBack)) continue;
                SendNearest(rang, call.anywhere); // the other one goes after whoever was let out
            }
            foreach (long gone in _after.Keys.Where(a => !runaways.Any(r => r.account == a)).ToList()) _after.Remove(gone);
            foreach (var (account, noticed, outside, clean) in runaways)
            {
                // Outside they get one go at it. Nobody loses them inside, so there they're sent as often as it takes.
                if (!noticed || !_after.TryAdd(account, utc) && outside || _chases.Now.Any(c => c.After == account && !c.GoingBack)) continue;
                if (!clean) SendNearest(account);
            }
            void SendNearest(long who, bool anywhere = false)
            {
                if (_walkers.FeetOnStreet(who) is not { } feet || cops.Where(c => (anywhere || JailRound.Hears(c, feet)) && !_chases.Now.Any(n => n.Officer == c.Id)).OrderBy(c => Vector2.Distance(new(c.X, c.Z), feet)).FirstOrDefault() is not { Id: not 0 } free) return;
                _evidence.OpenDoor(Jail.SideDoors); // before they work out which way to go
                _evidence.OpenGate();
                if (Jail.IsInside(feet) && Jail.IsOutdoors(feet)) _evidence.OpenDoor(Jail.Dock);
                _chases.Send(free, who);
            }
            _chases.IsFenced = IsFenced;
            _chases.IsKept = _walkers.IsKept;
            _chases.HeightOf = account => account == Blast ? 0 : _walkers.HeightOf(account);
            _chases.Run(utc, Patrols.IsDark(Town.Hour), officers, painting,
                account => account == Blast ? (utc - _blown).TotalSeconds < Breakout.LooksIntoIt ? Breakout.Hole : null : _robberies.Inside(account) != null ? null : _walkers.FeetOnStreet(account), IsSolid,
                account =>
                {
                    if (account == Blast) return; // they've found the hole
                    if (runaways.Any(r => r.account == account))
                    {
                        _trespassing.Remove(account);
                        (retaken ??= []).Add(account);
                    }
                    // Being caught by one who was sent after them costs nothing.
                    else if (_chases.Now.Any(c => c.After == account && c.Caught && Extra.Is(c.Officer))) _fined.AddOrUpdate(account, 1, (_, n) => n + 1);
                    else if (_trespassing.Remove(account)) (busted ??= []).Add(account);
                    else if (_trashed.Remove(account)) (littered ??= []).Add(account);
                    else (caught ??= []).Add(account);
                }, walking, account => LooksOf(account, facts[account]), account => _robberies.Inside(account) != null ? null : _walkers.WentQuiet(account));
            _chasing = [.. _chases.Now.Select(c => c.Officer)];
            _hunted = [.. _chases.Now.Where(c => !c.GoingBack && !c.Following && !c.Caught).Select(c => c.After)];
            if (_chasing.Any(JailRound.IsOne))
            {
                // It's no trouble for them.
                _evidence.OpenDoor(Jail.SideDoors);
                _evidence.OpenGate();
                if (_chases.Now.Any(c => JailRound.IsOne(c.Officer) && (Jail.IsInside(c.At) && Jail.IsOutdoors(c.At) || !c.GoingBack && _walkers.FeetOnStreet(c.After) is { } to && Jail.IsInside(to) && Jail.IsOutdoors(to)))) _evidence.OpenDoor(Jail.Dock);
            }
            foreach (var (account, _, outside, _) in runaways)
                if (outside && _after.TryGetValue(account, out var since) && (utc - since).TotalSeconds > 1 && !_chases.Now.Any(c => c.After == account && !c.GoingBack) && retaken?.Contains(account) != true) (away ??= []).Add(account);
            // Nobody saw, or they've been lost.
            _trespassing.RemoveWhere(t => !behind.Any(b => b.account == t) && !_chases.Now.Any(c => c.After == t && !c.GoingBack && !c.Following));
            _trashed.RemoveWhere(t => !_dumps.ContainsKey(t) && !_chases.Now.Any(c => c.After == t && !c.GoingBack && !c.Following));
            var heat = _chases.Watched.Select(w => (w.who, much: 1)).Concat(_chases.Now.Where(c => !c.GoingBack && c.After != Blast).Select(c => (who: c.After, much: c.Following ? Followed : 3)))
                .GroupBy(h => h.who).ToDictionary(g => g.Key, g => g.Max(h => h.much));
            foreach (long cold in _heat.Keys.Where(k => !heat.ContainsKey(k)).ToList()) _heat.TryRemove(cold, out _);
            foreach (var (who, much) in heat)
            {
                if (much == Followed && _heat.GetValueOrDefault(who) != Followed) Terminal.Say("WALK", $"a cop is following {_accounts.NameOf(who) ?? "somebody"}");
                _heat[who] = much;
            }
        }
        foreach (long account in away ?? []) GotAway(account);
        foreach (long account in retaken ?? [])
        {
            Retake(account);
            _fined.AddOrUpdate(account, 1, (_, n) => n + 1);
        }
        foreach (long account in busted ?? [])
        {
            _going.TryRemove(account, out _);
            _money.BustOnRoad(account, _accounts.Logged(account), 0, _robberies.Records?.Of(account).Busted == 0);
            _robberies.Records?.WasBusted(account);
            _fined.AddOrUpdate(account, 1, (_, n) => n + 1);
            Terminal.Say("HEIST", $"{_accounts.Logged(account)} was caught in the back of the jail", Shade.Loud);
        }
        foreach (long account in littered ?? []) Fine(account, "dumping trash on people");
        foreach (long account in caught ?? []) Fine(account, "graffiti");
    }

    void Fine(long account, string what)
    {
        _going.TryRemove(account, out _);
        _dumps.TryRemove(account, out _); // or they'd be after them again for the same one
        _money.FineFor(account, what);
        _fined.AddOrUpdate(account, 1, (_, n) => n + 1);
    }

    const int Followed = 2;

    /// <summary>A police car that's had to go around something isn't quite where its round has it.</summary>
    Officer InRoad(Officer officer)
    {
        if (officer.Kind == PatrolKind.OnFoot || InTraffic(officer.Id) is not { } car) return officer;
        (officer.X, officer.Z, officer.Yaw, officer.Heading) = (car.at.X, car.at.Y, car.yaw, car.yaw);
        return officer;
    }

    /// <summary>What there is to see about somebody out walking. Everything here's kept for a few seconds, since it's asked for many times in each.</summary>
    Looks LooksOf(long account, (float along, float left, RobberFlags flags, bool phone) them)
    {
        var looks = new Looks { Crouched = (them.flags & RobberFlags.Crouched) != 0, Filming = (them.flags & RobberFlags.Filming) != 0, Petting = (them.flags & RobberFlags.Petting) != 0, Late = Suspicion.IsLate(Town.Hour), Record = Known(account).record };
        looks.Reported = _reported.TryGetValue(account, out var until) && DateTime.UtcNow < until;
        int house = Road.HouseAt(them.along);
        if (house < 0 || Math.Abs(them.left) is < 2 or > Road.Back) return looks;
        int lot = house * 2 + (them.left > 0 ? 0 : 1);
        if (Known(account).lot == lot || _walkers.MatesOf(account).Any(m => Known(m).lot == lot)) return looks;
        if (!_places.TryGetValue(lot, out var place) || DateTime.UtcNow - place.asked > TimeSpan.FromSeconds(5))
            _places[lot] = place = (DateTime.UtcNow, (_houses.OnLot(lot) is { } row ? row.Shop : Business.On(lot)) == null && LayoutOf(lot) != null, _robberies.WasJustRobbed(lot));
        looks.JustRobbed = place.robbed;
        looks.ByHouse = place.house && !them.phone;
        looks.InYard = place.house && Math.Abs(them.left) > Road.Edge + 0.4f;
        return looks;
    }

    static readonly TimeSpan ReportedFor = TimeSpan.FromMinutes(5);
    readonly ConcurrentDictionary<long, DateTime> _reported = new(); // whoever one of the neighbors has called about, and until when it counts

    /// <summary>One of the neighbors knows them, and doesn't like them being there. Whichever cop goes by next will be following them. (docs/plan-people.md)</summary>
    public void Report(long account) => _reported[account] = DateTime.UtcNow + ReportedFor;

    /// <summary>There's a ski mask on their belt, so nobody can tell who they are.</summary>
    public bool IsMasked(long account)
    {
        var belt = new Dictionary<string, int>();
        Toolbelt.Read(_money.BeltOf(account), belt);
        return Toolbelt.Count(belt, Toolbelt.SkiMask) > 0;
    }

    /// <summary>Whether somebody on foot's in a yard that isn't theirs, or a friend's, or a shop's.</summary>
    public bool IsTrespassing(long account, float along, float left, RobberFlags flags)
    {
        lock (_chases) return LooksOf(account, (along, left, flags, false)).InYard;
    }

    (DateTime asked, float record, int? lot) Known(long account) =>
        _known.TryGetValue(account, out var known) && DateTime.UtcNow - known.asked < TimeSpan.FromSeconds(10) ? known : _known[account] = (DateTime.UtcNow, _money.RecordOf(account), _walkers.OwnLot(account));

    /// <summary>It's changed, so it's looked up again.</summary>
    public void ForgetRecord(long account) => _known.TryRemove(account, out _);

    /// <summary>With a bad enough record, there's a car across from their house now and then. Only while they're playing.</summary>
    void Park()
    {
        var utc = DateTime.UtcNow;
        if (utc - _parkedAsked < TimeSpan.FromSeconds(5)) return;
        _parkedAsked = utc;
        var lots = new List<int>();
        foreach (long account in _walkers.Playing())
            if (Known(account) is { lot: { } lot } known && Suspicion.IsParked(account, known.record, Database.Now)) lots.Add(lot);
        lots.Sort();
        if (lots.SequenceEqual(_parkedAt)) return;
        _robberies.Parked = [.. lots.Select(Suspicion.Across)];
        _parkedAt = [.. lots];
    }

    /// <summary>The latest pieces anybody could see from the street, as the news would put it, and which one it was.</summary>
    public List<(long at, string line, int piece)> News(int most) => _database.Run("SELECT at, piece, lot FROM graffiti WHERE at > $since AND NOT inside ORDER BY id DESC LIMIT $most", c =>
    {
        using var row = c.ExecuteReader();
        var found = new List<(long, string, int)>();
        while (row.Read())
        {
            int piece = row.GetInt32(1), lot = row.GetInt32(2);
            if (piece < 0 || piece >= Graffiti.Pieces.Length) continue;
            // A shop somebody opened is theirs, and whose it is stays out of the news.
            string? shop = lot < 0 ? "the storage lot" : Business.On(lot)?.Name;
            found.Add((row.GetInt64(0), Newsroom.Painted((Database.Now - row.GetInt64(0)) / 3600f, Graffiti.Pieces[piece].Name, shop ?? Road.NameOf(Road.StreetOfHouse(lot / 2)), shop != null), piece));
        }
        return found;
    }, ("$since", Database.Now - Newsroom.OldNews), ("$most", most));
}
