using System.Collections.Concurrent;
using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// What's been sprayed on every wall, who's spraying one now, and the police who saw them. It stays on a player's place until they scrub it
/// off, and anywhere else for a day. Nobody's ever told who did it, unless a camera got their face. (0.8.10)
/// </summary>
public sealed class Walls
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

    readonly Lock _painting = new(); // over _tags. Nothing's asked of a job, a purse, or a house while it's held
    readonly Dictionary<long, Kept> _tags = [];
    readonly ConcurrentDictionary<long, Going> _going = new();
    readonly ConcurrentDictionary<int, (DateTime asked, string? text, HouseLayout? house)> _layouts = new();
    readonly ConcurrentDictionary<long, int> _fined = new();
    readonly StreetChases _chases = new();
    Patrols? _patrols;
    int _version = (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1_700_000_000); // never one from before a restart
    long _swept;

    public Walls(Database database, Accounts accounts, Houses houses, Walkers walkers, Money money, Hideouts hideouts, Cards cards, Robberies robberies)
    {
        (_database, _accounts, _houses, _walkers, _money, _hideouts, _cards, _robberies) = (database, accounts, houses, walkers, money, hideouts, cards, robberies);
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
        walkers.Paint = new Walkers.Painting(() => _version, Near, Police, account => _fined.GetValueOrDefault(account));
        walkers.Moved = Tick;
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

    bool IsSolid(Vector2 at)
    {
        var (along, left) = Road.From(at.X, at.Y);
        if (StorageLot.Contains(at.X, at.Y)) return Math.Abs(at.X + StorageLot.Length / 2) < StorageLot.RowHalf && at.Y > StorageLot.FrontAt && at.Y < StorageLot.FrontAt + StorageLot.RowDepth;
        int house = Road.HouseAt(along);
        if (house < 0 || Math.Abs(left) < Road.ToLot) return false;
        int lot = house * 2 + (left > 0 ? 0 : 1);
        var p = Road.InLot(lot, at.X, at.Y);
        return LayoutOf(lot)?.IsInside(new Vector3(p.X, 0.5f, p.Y)) == true;
    }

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
            return _chases.IsQuiet ? Array.Empty<object>() : _chases.Late.Select(l => (l, chase: _chases.Now.FirstOrDefault(c => c.Officer == l.Key))).Select(o => (object)new
            {
                id = o.l.Key, late = MathF.Round(o.l.Value, 2), chasing = o.chase != null, x = o.chase?.At.X ?? 0, z = o.chase?.At.Y ?? 0, yaw = o.chase?.Yaw ?? 0, speed = o.chase?.Speed ?? 0,
                leftX = o.chase?.Left.X ?? 0, leftZ = o.chase?.Left.Y ?? 0, heading = o.chase?.Heading ?? 0, caught = o.chase?.Caught == true, after = o.chase is { GoingBack: false } c ? _walkers.KeyOf(c.After) : 0,
            }).ToArray();
    }

    // Painting

    IResult Start(HttpRequest request, Asked given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (Body(who.Id) is not { } body) return Results.BadRequest("You're not there.");
        var house = LayoutOf(given.Lot);
        if (given.Lot != Graffiti.Storage && house == null) return Results.BadRequest("There's nothing there to paint.");
        if (Graffiti.Place(house, given.Lot, new Vector3(given.X, given.Y, given.Z), given.Yaw, given.Piece) is not { } tag) return Results.BadRequest("That won't fit there.");
        if (!InReach(body, tag)) return Results.BadRequest("You're too far away.");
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

    IResult Done(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!_going.TryRemove(who.Id, out var going)) return Results.BadRequest("You stopped.");
        if (going.For < going.Takes - Early) return Results.BadRequest("You're not done yet.");
        var tag = going.Tag;
        var house = LayoutOf(tag.Lot);
        if (Body(who.Id) is not { } body || !InReach(body, tag) || !Graffiti.Stands(house, tag)) return Results.BadRequest("You're not there.");
        var row = tag.Lot < 0 ? null : _houses.OnLot(tag.Lot);
        if (!TakeCan(who, body.job)) return Results.BadRequest("You're out of spray paint.");
        bool theirs = row != null && row.Account == who.Id;
        // On a job, their tapes have it already.
        bool taped = row != null && !theirs && !going.Job && house!.Cameras.Any(c => Films(house, c, Road.InLot(tag.Lot, body.at.X, body.at.Y)));
        bool face = taped && !_money.Has(who.Id, Toolbelt.SkiMask);
        List<Tag> covered;
        lock (_painting)
        {
            covered = Graffiti.Covers(tag, OnPlace(tag.Lot, house));
            long now = Database.Now;
            tag.Id = _database.Run("""
                INSERT INTO graffiti (lot, piece, x, y, z, yaw, scale, inside, account, owner, at, face) VALUES ($lot, $piece, $x, $y, $z, $yaw, $scale, $inside, $account, $owner, $at, $face);
                SELECT last_insert_rowid();
                """, c => (long)c.ExecuteScalar()!, ("$lot", tag.Lot), ("$piece", tag.Piece), ("$x", tag.At.X), ("$y", tag.At.Y), ("$z", tag.At.Z), ("$yaw", tag.Yaw), ("$scale", tag.Scale),
                ("$inside", tag.Inside), ("$account", who.Id), ("$owner", (object?)row?.Account ?? DBNull.Value), ("$at", now), ("$face", face));
            _tags[tag.Id] = new Kept { Tag = tag, Account = who.Id, Owner = row?.Account, At = now };
            foreach (var old in covered) Remove(old.Id);
            _version++;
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
        if (Town.TestHour != null) return; // nobody's on patrol
        var painting = _going.Where(g => !g.Value.Job && !g.Value.Tag.Inside).Select(g => (g.Key, Body(g.Key)?.at)).Where(g => g.at != null).Select(g => (g.Key, g.at!.Value)).ToList();
        List<long>? caught = null;
        lock (_chases)
        {
            if (painting.Count == 0 && _chases.IsQuiet) return;
            int side = _houses.PerSide();
            if (_patrols?.PerSide != side) _patrols = new Patrols(side);
            var utc = DateTime.UtcNow;
            _chases.Run(utc, Patrols.IsDark(Town.Hour), painting.Count == 0 ? [] : _patrols.At(utc, _chases.LateBy), painting, account => _robberies.Inside(account) != null ? null : _walkers.FeetOnStreet(account), IsSolid,
                account => (caught ??= []).Add(account));
        }
        if (caught == null) return;
        foreach (long account in caught)
        {
            _going.TryRemove(account, out _);
            _money.FineFor(account, "graffiti");
            _fined.AddOrUpdate(account, 1, (_, n) => n + 1);
        }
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
