using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Numerics;
using System.Text;
using System.Text.Json;
using WhileYouWereOut.Rules;
using LootStates = WhileYouWereOut.Rules.LootState;

namespace WhileYouWereOut.Bots;

/// <summary>What the window can tell a bot to do.</summary>
public enum Order { Follow, Stay, Freeze, Unplugged }

/// <summary>
/// One test player: a real account on the server, signed in with a key from this PC. Out on the street it walks your trail a few
/// meters back, drives behind you when you drive, and when you start a robbery it joins in, follows your path round inside,
/// picks up what's near it, and leaves when you do. The window gives it orders on top of that.
/// </summary>
public sealed class Bot(string name, string key, string[] kit, float behind, string server, Action<string> log)
{
    public string Name { get; } = name;
    public string[] Kit { get; } = kit;
    public volatile Order Order = Order.Follow;
    public volatile bool JoinRobberies = true, GrabLoot = true, SayYes = true;
    public long? Leader; // the account they follow; null follows nobody
    public string? LeaderName;
    public int? Home; // the lot whoever they follow lives on, to wait outside
    public string Status { get; private set; } = "offline";

    /// <summary>What they wear around the neighborhood and on a job, and their van. Without one they wear what they're given.</summary>
    public (string home, string job, string van)? Clothes { get; init; }

    readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
    readonly Stopwatch _clock = Stopwatch.StartNew();
    string? _token;
    CancellationTokenSource? _running;

    // On the street, in the street's own measure: x along the road, z across it.
    Vector2 _at, _van;
    float _yaw, _vanYaw;
    int _moves; // the last time the server moved the van
    bool _driving;
    readonly List<Vector2> _trail = [], _vanTrail = [];
    int _trailAt, _vanTrailAt;

    // Inside: the house's own space.
    string? _job;
    int _number;
    Vector3 _in;
    float _inYaw;
    readonly List<Vector3> _inTrail = [], _myPath = [];
    int _inTrailAt;
    HouseLayout? _house;
    readonly HashSet<int> _tried = [];
    volatile bool _leaveNow;

    // Leaving in the van, where the server has that on. A crew's leader drives and everybody else rides, so a bot mostly rides. (DriveAway)
    const float KeepsDriving = 40; // meters down the street after getting away. A leash starts at 60, with somebody left behind
    bool _drives, _leads, _walks, _theyreIn = true;
    int _lot, _seat = -1, _asksFor = -1, _refused;
    JobVan _vanIn = new(default, 270, 0);
    readonly Dictionary<int, int> _seats = [];
    float _onward, _heads; // how much further it's driving now it's away, and which way along the road

    public bool Online => _running != null;

    void Say(string what) => log($"{Name}: {what}");

    async Task<(int status, string text)> Ask(HttpMethod method, string path, object? body = null, bool admin = false)
    {
        using var request = new HttpRequestMessage(method, server + path);
        request.Headers.Add("X-WYWO-Version", "99.0"); // never too old. They're built with the server
        if (_token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        if (admin) request.Headers.Add("X-WYWO-Admin", "1");
        if (body != null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var reply = await _http.SendAsync(request);
        return ((int)reply.StatusCode, await reply.Content.ReadAsStringAsync());
    }

    async Task<JsonElement> Need(HttpMethod method, string path, object? body = null, bool admin = false)
    {
        var (status, text) = await Ask(method, path, body, admin);
        if (status is < 200 or > 299) throw new InvalidOperationException($"{method} {path}: {status} {text.Trim('"')}");
        return text.Length == 0 ? default : JsonDocument.Parse(text).RootElement;
    }

    public async Task Start()
    {
        if (_running != null) return;
        _token = (await Need(HttpMethod.Post, "/session/key", new { key, name = Name })).GetProperty("token").GetString();
        // What a game does on the way in, so the server has them as a player with a house and a wallet.
        await Need(HttpMethod.Get, "/street");
        await Need(HttpMethod.Get, "/house");
        await Need(HttpMethod.Get, "/money");
        if (Clothes is var (home, job, van)) await Need(HttpMethod.Post, "/admin/bot/dress", new { home, job, van }, admin: true);
        Loiter();
        _running = new CancellationTokenSource();
        Status = "on the street";
        Say("signed in");
        _ = Task.Run(() => Live(_running.Token));
    }

    public void Stop()
    {
        _running?.Cancel();
        _running = null;
        Status = "offline";
        Say("signed off");
    }

    public async Task CrewUp()
    {
        if (Leader is not { } leader) { Say("pick somebody to follow first"); return; }
        await Need(HttpMethod.Post, "/admin/bot/crew", new { leader }, admin: true);
        Say($"joined {LeaderName}'s crew");
    }

    public async Task LeaveCrew()
    {
        await Need(HttpMethod.Post, "/admin/bot/leave", admin: true);
        Say("left the crew");
    }

    public async Task ArmUp()
    {
        var belt = await Need(HttpMethod.Post, "/admin/bot/arm", new { tools = Kit }, admin: true);
        Say($"armed: {belt.GetProperty("belt").GetString()}");
    }

    public void LeaveNow() => _leaveNow = true;

    async Task Live(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                if (Order == Order.Unplugged) { Status = "unplugged"; await Task.Delay(250, stop); continue; }
                if (_job != null) await Robbing(stop);
                else await Street(stop);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                Say(e.Message);
                await Task.Delay(1000, CancellationToken.None);
            }
        }
    }

    // On the street

    int? _waitsAt;

    /// <summary>
    /// Until somebody asks them along, they hang around on the sidewalk outside your house, with their vans across the road. If you've
    /// no house, it's at the storage place, under the flag.
    /// </summary>
    void Loiter()
    {
        float place = (behind - 3.5f) / 1.5f, middle = -StorageLot.Length / 2; // each of the three keeps back a different way, so none are in the same spot
        _waitsAt = Home;
        if (Home is { } lot)
        {
            float side = lot % 2 == 0 ? 1 : -1, front = Road.PlotStart(lot / 2) + Road.Plot / 2;
            (_at, _yaw, _van, _vanYaw, _driving) = (new(front + place * 2, side * (Road.Half + 0.7f)), side > 0 ? 180 : 0, new(front + place * 7, -side * 2.8f), 90, false);
        }
        else (_at, _yaw, _van, _vanYaw, _driving) = (new(middle - 10 + place * 2, 7.5f), 180, new(middle + 3 + place * 3, 10), 180, false);
        _trail.Clear();
        _vanTrail.Clear();
        (_trailAt, _vanTrailAt) = (0, 0);
    }

    string? _askedBy;
    double _answerAt;

    /// <summary>Somebody's asked them into a crew. They think it over for a few seconds, like anybody would, and then they're in and following.</summary>
    async Task Consider(JsonElement reply)
    {
        string? from = reply.TryGetProperty("invite", out var invite) && invite.ValueKind == JsonValueKind.Object ? invite.GetProperty("from").GetString() : null;
        if (from == null || !SayYes) { _askedBy = null; return; }
        if (from != _askedBy)
        {
            (_askedBy, _answerAt) = (from, _clock.Elapsed.TotalSeconds + 2 + Random.Shared.NextDouble() * 3);
            Say($"{from} asked me to crew up. Thinking about it");
        }
        if (_clock.Elapsed.TotalSeconds < _answerAt) return;
        _askedBy = null;
        var (status, text) = await Ask(HttpMethod.Post, "/crew/answer", new { yes = true });
        if (status is < 200 or > 299) { Say($"couldn't join {from}: {text.Trim('"')}"); return; }
        if (from != LeaderName) (Leader, LeaderName) = (null, from); // whoever asks is who they follow
        _trail.Clear();
        _vanTrail.Clear();
        (_trailAt, _vanTrailAt) = (0, 0);
        Say($"said yes to {from}");
    }

    async Task Street(CancellationToken stop)
    {
        await Task.Delay(200, stop);
        if (_onward > 0)
        {
            float far = Math.Min(_onward, 8 * 0.2f);
            (_van.X, _onward) = (_van.X + _heads * far, _onward - far);
            _at = _van;
        }
        var reply = await Need(HttpMethod.Post, "/street/here", Spot(_driving ? "van" : "foot"));
        if (reply.TryGetProperty("put", out var put) && put.ValueKind == JsonValueKind.Object)
        {
            // Somebody's parked there already, so the server's put it somewhere else.
            _moves = put.GetProperty("moves").GetInt32();
            (_van, _vanYaw) = (new(put.GetProperty("x").GetSingle(), put.GetProperty("z").GetSingle()), put.GetProperty("yaw").GetSingle());
        }
        await Consider(reply);
        JsonElement? leader = null, driver = null;
        if (reply.TryGetProperty("crew", out var crew))
            foreach (var mate in crew.EnumerateArray())
            {
                if (mate.GetProperty("name").GetString() == LeaderName) leader = mate;
                if (mate.GetProperty("leads").GetBoolean()) driver = mate;
            }
        _leads = leader != null && driver == null;
        if (_onward > 0) { Status = "driving away"; return; }
        if (reply.GetProperty("seat").GetInt32() > 0)
        {
            // Still in the crew's van, from the job. It's where they are until whoever's driving gets out of it.
            if (driver is { } at)
            {
                _at = new(at.GetProperty("vanX").GetSingle(), at.GetProperty("vanZ").GetSingle());
                if (at.GetProperty("how").GetString() == "van") { Status = "riding in the crew's van"; return; }
            }
            await Need(HttpMethod.Post, "/crew/ride", new { seat = 0 });
            _trail.Clear();
            _trailAt = 0;
            Say("got out of the van");
            return;
        }
        if (leader == null && _waitsAt != Home) Loiter(); // somebody else was picked
        if (leader is not { } him) { Status = _askedBy != null ? $"thinking about {_askedBy}'s invite" : LeaderName == null ? "on the street, following nobody" : $"on the street, not crewed with {LeaderName}"; return; }

        string? how = him.GetProperty("how").GetString();
        var feet = new Vector2(him.GetProperty("x").GetSingle(), him.GetProperty("z").GetSingle());
        var van = new Vector2(him.GetProperty("vanX").GetSingle(), him.GetProperty("vanZ").GetSingle());
        if (_trail.Count == 0)
        {
            // First sight of them: turn up nearby, the way someone arriving on the street would, van and all.
            // Unless they're close enough to walk over.
            if (Vector2.Distance(_at, feet) > 20) _at = feet - new Vector2(behind, 0);
            if (Vector2.Distance(_van, van) > 60) _van = van - new Vector2(behind * 2.5f + 4, 0);
            (_trailAt, _vanTrailAt) = (0, 0);
            Say($"found {LeaderName}");
        }
        Remember(_trail, feet, 0.3f);
        Remember(_vanTrail, van, 0.5f);

        if (him.TryGetProperty("robbing", out var lot) && lot.ValueKind == JsonValueKind.Number && JoinRobberies && Order == Order.Follow)
        {
            await JoinIn(lot.GetInt32());
            return;
        }
        if (Order != Order.Follow) { Status = $"waiting ({Order})"; return; }

        if (how == "van")
        {
            // They drove off: into our own van, and after theirs.
            if (!_driving) (_driving, _vanTrailAt) = (true, Math.Max(0, _vanTrail.Count - 1));
            Chase(_vanTrail, ref _vanTrailAt, ref _van, ref _vanYaw, behind * 2.5f + 4, 20, 0.2f);
            _at = _van;
            Status = $"driving after {LeaderName}";
        }
        else
        {
            if (_driving) (_driving, _trailAt, _at) = (false, Math.Max(0, _trail.Count - 1), _van);
            Chase(_trail, ref _trailAt, ref _at, ref _yaw, behind, 6, 0.2f);
            Status = $"following {LeaderName} on foot";
        }
    }

    /// <summary>Walks a trail, point by point, so it never cuts a corner, until it's this far behind its end.</summary>
    static void Chase<T>(List<T> trail, ref int next, ref T at, ref float yaw, float keepBack, float speed, float dt) where T : struct
    {
        if (trail.Count == 0) return;
        float left = speed * dt;
        while (left > 0 && next < trail.Count)
        {
            if (Behind(trail, next, at) <= keepBack) break;
            var to = trail[next];
            var way = Minus(to, at);
            float far = Length(way);
            if (far <= left)
            {
                (at, left) = (to, left - far);
                next++;
            }
            else
            {
                at = Plus(at, Scale(way, left / far));
                left = 0;
            }
            if (far > 0.01f) yaw = MathF.Atan2(X(way), Z(way)) * 180 / MathF.PI;
        }
    }

    /// <summary>How far it is to the end of the trail, going along it.</summary>
    static float Behind<T>(List<T> trail, int next, T at) where T : struct
    {
        if (next >= trail.Count) return 0;
        float far = Length(Minus(trail[next], at));
        for (int i = next; i < trail.Count - 1; i++) far += Length(Minus(trail[i + 1], trail[i]));
        return far;
    }

    static void Remember<T>(List<T> trail, T point, float apart) where T : struct
    {
        if (trail.Count == 0 || Length(Minus(point, trail[^1])) >= apart) trail.Add(point);
        if (trail.Count > 4000) trail.RemoveRange(0, 1000);
    }

    // Two kinds of point, one set of sums.
    static T Minus<T>(T a, T b) => a switch { Vector2 v => (T)(object)(v - (Vector2)(object)b!), Vector3 v => (T)(object)(v - (Vector3)(object)b!), _ => a };
    static T Plus<T>(T a, T b) => a switch { Vector2 v => (T)(object)(v + (Vector2)(object)b!), Vector3 v => (T)(object)(v + (Vector3)(object)b!), _ => a };
    static T Scale<T>(T a, float k) => a switch { Vector2 v => (T)(object)(v * k), Vector3 v => (T)(object)(v * k), _ => a };
    static float Length<T>(T a) => a switch { Vector2 v => v.Length(), Vector3 v => new Vector2(v.X, v.Z).Length() + MathF.Abs(v.Y) * 0.5f, _ => 0 };
    static float X<T>(T a) => a switch { Vector2 v => v.X, Vector3 v => v.X, _ => 0 };
    static float Z<T>(T a) => a switch { Vector2 v => v.Y, Vector3 v => v.Z, _ => 0 };

    object Spot(string how) => new
    {
        how, time = _clock.Elapsed.TotalSeconds, x = _at.X, y = 0f, z = _at.Y, yaw = _yaw, pitch = 0f, flags = 0,
        vanX = _van.X, vanZ = _van.Y, vanYaw = _vanYaw, moves = _moves,
    };

    // Inside: a little brain. It keeps its own copy of the house as the server tells it, finds its way with the same
    // pathfinder the amateurs use, and goes after loot, helps a downed crewmate up, and gets out when it should.

    enum Doing { Following, Fetching, Loading, Helping, Leaving }

    // What every bot in this window has its eye on, so two don't go for the same thing.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<(string job, int loot), string> Claimed = new();

    BreakIn? _model;
    Doing _doing;
    List<Vector3>? _route;
    int _routeAt, _want = -1, _helpSlot = -1, _took = -1;
    Vector3 _routeTo;
    double _routedAt, _helpingSince = -1, _stuckSince = -1;
    readonly HashSet<int> _mine = [], _mates = [], _doorsTried = [];
    readonly Dictionary<int, EntityState> _rivals = [];
    readonly List<Vector3> _cops = [];
    Vector3? _dog;
    double _fetchSince;
    string? _why;
    string _jobKey = "";

    async Task JoinIn(int lot)
    {
        var (status, text) = await Ask(HttpMethod.Post, $"/street/{lot}/rob");
        if (status != 200)
        {
            Status = $"couldn't get in: {text.Trim('"')}";
            await Task.Delay(2000);
            return;
        }
        var job = JsonDocument.Parse(text).RootElement;
        _job = job.GetProperty("id").GetString();
        _jobKey = $"{lot}";
        _house = HouseFile.Read(job.GetProperty("house").GetString()!);
        _model = new BreakIn(_house);
        (_drives, _lot, _walks, _theyreIn, _seat, _asksFor, _refused) = (job.TryGetProperty("drives", out var drives) && drives.GetBoolean(), lot, false, true, -1, -1, 0);
        _vanIn = new JobVan(_house.Van, 270, 0);
        _seats.Clear();
        if (job.TryGetProperty("scene", out var scene) && scene.GetString() is { } told)
            foreach (string line in told.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] w = line.Split(' ');
                if (w.Length > 3) Change((EntityKind)int.Parse(w[0]), int.Parse(w[1]), StateText.Read(w, 2));
            }
        (_number, _in, _inYaw, _inTrailAt, _leaveNow, _doing, _route, _want, _helpSlot, _helpingSince, _why) = (0, _house.Start, 0, 0, false, Doing.Following, null, -1, -1, -1, null);
        foreach (var list in new System.Collections.IList[] { _inTrail, _myPath, _cops }) list.Clear();
        foreach (var set in new[] { _mine, _mates, _doorsTried, _tried }) set.Clear();
        _rivals.Clear();
        (_took, _stuckSince) = (-1, -1);
        _dog = null;
        _myPath.Add(_in);
        Say($"went in after {LeaderName}, lot {lot}");
    }

    void Change(EntityKind kind, int index, EntityState state)
    {
        try { _model!.HearChange(kind, index, state); }
        catch (Exception) { } // something this copy of the house doesn't have; it doesn't matter to a bot
    }

    /// <summary>What's not safe to stand on right now: a plate or a wire that'd go off, a hole, a floor that's live.</summary>
    HashSet<Tile> Traps()
    {
        var traps = new HashSet<Tile>();
        void Add(EntityKind kind, IReadOnlyList<Tile> tiles, Func<int, bool> bad)
        {
            for (int i = 0; i < tiles.Count; i++) if (bad(_model!.StateOf(kind, i))) traps.Add(tiles[i]);
        }
        Add(EntityKind.Pit, _house!.Pits, s => (s & FloorState.Planked) == 0);
        Add(EntityKind.Trapdoor, _house.Trapdoors, s => (s & FloorState.Planked) == 0);
        Add(EntityKind.Plate, _house.Plates, s => (s & FloorState.Cut) == 0);
        Add(EntityKind.Tripwire, _house.Tripwires.Select(t => t.Tile).ToList(), s => s == 0);
        Add(EntityKind.Snare, _house.Snares, s => s == 0);
        Add(EntityKind.ElectricFloor, _house.ElectricFloors, s => s == FloorState.On);
        return traps;
    }

    List<Vector3>? Way(Vector3 goal, bool careful = true) =>
        Amateur.Route(_house!, _in, goal, d => _model!.IsLocked(d), careful ? Traps() : null);

    /// <summary>The server only says what everybody else did, so what this one did goes in its own copy here.</summary>
    void IDid(int loot, int state)
    {
        var now = _model!.States[_model.Id(EntityKind.Loot, loot)];
        now.State = state;
        _model.Correct(EntityKind.Loot, loot, now);
    }

    bool HandsFull => _mine.Any(i => LootState(i) == LootStates.Held);

    void Load(List<string> lines)
    {
        if (!HandsFull) return;
        lines.Add("load");
        foreach (int i in _mine.Where(i => LootState(i) == LootStates.Held).ToList()) IDid(i, LootStates.InVan);
    }

    /// <summary>Once the server's answered: did the last grab really happen?</summary>
    void Grabbed()
    {
        if (_took < 0) return;
        string what = _house!.Loot[_took].Name.ToLowerInvariant();
        bool got = _mine.Contains(_took) && LootState(_took) is LootStates.Held or LootStates.Pocketed;
        if (!got) _mine.Remove(_took);
        Say(got ? $"grabbed the {what}" : $"couldn't take the {what}");
        _took = -1;
    }

    DateTime? _heldSince; // when somebody who lives there grabbed them

    int LootState(int i) => _model!.StateOf(EntityKind.Loot, i);

    async Task Robbing(CancellationToken stop)
    {
        var lines = new List<string>();
        int ticks = 0;
        while (_job != null && !stop.IsCancellationRequested)
        {
            if (Order == Order.Unplugged) { Status = "unplugged, inside (the server should bail them after a minute)"; await Task.Delay(250, stop); continue; }
            await Task.Delay(130, stop);
            lines.Clear();
            if (_seat >= 0) InTheVan(lines);
            else OnFoot(lines);

            var (status, text) = await Ask(HttpMethod.Post, "/robbery/" + _job, new { number = ++_number, text = string.Join("\n", lines) });
            if (status != 200) { Say($"the server stopped hearing them: {text.Trim('"')}"); Done(); break; }
            foreach (string line in JsonDocument.Parse(text).RootElement.GetProperty("reply").GetString()!.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                if (Hear(line)) break;
            if (_job == null) break;
            if (_asksFor >= 0)
            {
                (_seat, _asksFor) = (_asksFor, -1); // nobody said no
                Say(_seat == 0 ? "got in to drive" : "got in the van");
            }
            Grabbed();

            // Now and then, the street: is the one we follow still in there? Tells the street where we are, too.
            // At the wheel it's as often as out there, or everybody would see the van jump.
            if (++ticks % (_seat == 0 ? 2 : 8) == 0)
            {
                var street = await Need(HttpMethod.Post, "/street/here", Spot("in"));
                var mates = street.TryGetProperty("crew", out var crew) ? crew.EnumerateArray().ToList() : [];
                _leads = mates.Count > 0 && !mates.Any(m => m.GetProperty("leads").GetBoolean());
                _theyreIn = mates.Any(m => m.GetProperty("name").GetString() == LeaderName && m.TryGetProperty("robbing", out var r) && r.ValueKind == JsonValueKind.Number);
                if (!_theyreIn) Leave($"{LeaderName}'s out, so out they go");
            }
            Status = Order == Order.Freeze ? "frozen inside (let the cops have them)" : _seat == 0 ? "driving off" : _seat > 0 ? "in the van, ready to go" : _doing switch
            {
                Doing.Fetching => $"going for the {_house!.Loot[_want].Name.ToLowerInvariant()}",
                Doing.Loading => "taking it to the van",
                Doing.Helping => "helping a crewmate up",
                Doing.Leaving => $"getting out: {_why}",
                _ => $"sticking with {LeaderName}",
            };
        }
    }

    void OnFoot(List<string> lines)
    {
        Think(lines);
        if (_heldSince is { } held && (DateTime.UtcNow - held).TotalSeconds > 1.6)
        {
            lines.Add("shove"); // whoever lives there, who won't let go otherwise
            _heldSince = DateTime.UtcNow.AddSeconds(5);
        }
        float speed = _heldSince != null ? 0 : _doing is Doing.Leaving or Doing.Helping || _cops.Count > 0 ? 5f : 3f;
        if (speed > 0 && (_model!.HasBothHandsFull || HandsFull)) speed = 2.4f; // the server allows 2.6 with something big
        for (int i = 0; i < 2; i++)
        {
            if (Order != Order.Freeze && _doing != Doing.Helping || _doing == Doing.Helping && _helpingSince < 0) Step(speed);
            lines.Add(FormattableString.Invariant($"move 0.066 {_in.X:0.###} {_in.Y:0.###} {_in.Z:0.###} {_inYaw:0.#} 0 0"));
        }
        Remember(_myPath, _in, 0.3f);
        Doors(lines);
        if (_asksFor >= 0) lines.Add($"getin {_asksFor}"); // from where they've just walked to
        else if (_walks && _number % 6 == 0 && _model!.OffTheLot(_in)) lines.Add("walk");
    }

    /// <summary>Somebody drove it away without them.</summary>
    bool VanGone => _vanIn.At.X < -HouseLayout.Yard || _vanIn.At.X > HouseLayout.LotSize + HouseLayout.Yard;

    /// <summary>At the wheel, it's straight ahead till they're off the lot. In any other seat, they wait for whoever's driving.</summary>
    void InTheVan(List<string> lines)
    {
        if (_seat == 0 ? _refused > 4 : !_theyreIn)
        {
            // It's not going anywhere, so they're on foot from here.
            if (_seat == 0) lines.Add(FormattableString.Invariant($"roll 0.066 {_vanIn.At.X:0.####} {_vanIn.At.Z:0.####} {_vanIn.Yaw:0.#}"));
            lines.Add("getout");
            var ahead = HouseLayout.Facing(_vanIn.Yaw);
            var side = new Vector3(ahead.Z, 0, -ahead.X) * (Parking.HalfWide + 0.5f);
            _in = side.Z >= 0 ? _vanIn.At + side : _vanIn.At - side;
            (_seat, _walks) = (-1, true);
            Leave("the van isn't going"); // which forgets the way they were going too
            return;
        }
        for (int i = 0; i < 2; i++)
        {
            if (_seat > 0 || Order == Order.Freeze && _vanIn.Speed == 0) { lines.Add("sit 0.066"); continue; }
            float speed = Math.Min(JobVan.TopSpeed, _vanIn.Speed + JobVan.Pull * 0.066f) * 0.95f;
            _vanIn = new JobVan(_vanIn.At + HouseLayout.Facing(_vanIn.Yaw) * speed * 0.066f, _vanIn.Yaw, speed);
            lines.Add(FormattableString.Invariant($"roll 0.066 {_vanIn.At.X:0.####} {_vanIn.At.Z:0.####} {_vanIn.Yaw:0.#}"));
        }
    }

    /// <summary>To the van and into it, or away on foot if it's gone or nobody's going to drive it.</summary>
    void GetAway(List<string> lines)
    {
        if (_walks)
        {
            // Around the end of it and over the road, which is as far as they have to get.
            var van = _house!.Van;
            if (_route == null && !_model!.OffTheLot(_in)) (_route, _routeAt) = ([new(van.X + 4, 0, van.Z + 1.2f), new(van.X + 4, 0, van.Z - BreakIn.WalkOffPastVan - 0.5f)], 0);
            return;
        }
        if (!GoTo(VanGone ? _house!.Van : _vanIn.At, 1.6f)) return;
        if (!VanGone) Load(lines);
        if (VanGone || !_leads && !_theyreIn)
        {
            _walks = true;
            Say(VanGone ? "the van's gone, so on foot it is" : "nobody's left to drive, so on foot it is");
        }
        else if (_number % 6 == 0) _asksFor = _leads ? 0 : 1 + _number / 6 % MostRiders; // whichever's free
    }

    const int MostRiders = BreakIn.MostSeats;

    void Leave(string why)
    {
        if (_doing == Doing.Leaving) return;
        (_doing, _why, _route) = (Doing.Leaving, why, null);
        Say($"getting out: {why}");
    }

    /// <summary>Decides what to do next, and says anything that needs saying to the house this time.</summary>
    void Think(List<string> lines)
    {
        if (_leaveNow) Leave("told to");
        // They're in the van and ready to go: whoever's driving, or whoever this one's driving for.
        if (_drives && _seats.Any(s => _mates.Contains(s.Key) && (_leads ? s.Key == 1 && s.Value > 0 : s.Value == 0))) Leave("everybody's getting in the van");
        // Cops in sight, or the dog right on them: whatever's in hand, and out.
        if (_cops.Any(c => Vector3.Distance(c, _in) < 9)) Leave("the cops are here");
        if (_dog is { } dog && Vector3.Distance(dog, _in) < 2.2f) Leave("the dog");

        // A crewmate down nearby comes first.
        if (_doing is not (Doing.Leaving or Doing.Helping))
            foreach (var (slot, them) in _rivals)
                if (_mates.Contains(slot) && (them.State & (int)RobberFlags.Down) != 0 && Vector3.Distance(them.Position, _in) < 10)
                {
                    (_doing, _helpSlot, _helpingSince, _route) = (Doing.Helping, slot, -1, null);
                    Say("going to help a crewmate up");
                    break;
                }

        switch (_doing)
        {
            case Doing.Helping:
                if (!_rivals.TryGetValue(_helpSlot, out var down) || (down.State & (int)RobberFlags.Down) == 0) { (_doing, _helpingSince) = (Doing.Following, -1); break; }
                if (Vector3.Distance(down.Position, _in) > 1.3f) { _helpingSince = -1; GoTo(down.Position, 1.1f); break; }
                if (_helpingSince < 0)
                {
                    (_helpingSince, _route) = (_clock.Elapsed.TotalSeconds, null);
                    lines.Add($"helping {_helpSlot}");
                }
                else if (_clock.Elapsed.TotalSeconds - _helpingSince > BreakIn.HelpTakes + 0.2f)
                {
                    lines.Add($"help {_helpSlot}");
                    Say("helped them up");
                    (_doing, _helpingSince) = (Doing.Following, -1);
                }
                break;

            case Doing.Leaving when _drives:
                GetAway(lines);
                break;

            case Doing.Leaving:
                if (GoTo(_house!.Van, 1.2f))
                {
                    Load(lines);
                    lines.Add(_number % 6 < 3 ? "drive" : "walk");
                }
                break;

            case Doing.Loading:
                if (GoTo(_house!.Van, 1.2f))
                {
                    Load(lines);
                    _doing = Doing.Following;
                }
                break;

            case Doing.Fetching:
                if (_want < 0 || LootState(_want) != LootStates.Loose) { Carrying(); break; }
                if (GoTo(_house!.Loot[_want].Position, 1.6f) && _tried.Add(_want))
                {
                    lines.Add($"take {_want}");
                    _mine.Add(_want);
                    _took = _want;
                    IDid(_want, _house.Loot[_want].Size == LootSize.Small ? LootStates.Pocketed : LootStates.Held);
                }
                else if (_clock.Elapsed.TotalSeconds - _fetchSince > 12)
                {
                    Say($"gave up on the {_house.Loot[_want].Name.ToLowerInvariant()}");
                    _tried.Add(_want);
                    Claimed.TryRemove((_jobKey, _want), out _);
                    (_want, _doing, _route) = (-1, Doing.Following, null);
                }
                else if (_tried.Contains(_want) && _route == null) { Claimed.TryRemove((_jobKey, _want), out _); _want = -1; _doing = Doing.Following; }
                break;

            default:
                if (GrabLoot && Order == Order.Follow && PickLoot()) break;
                // Nothing to do: stay near them, a couple of meters off.
                if (Order == Order.Follow && _rivals.TryGetValue(1, out var him))
                {
                    if (HouseLayout.StoryOf(him.Position.Y) != 0 || HouseLayout.StoryOf(_in.Y) != 0) { _route = null; return; } // upstairs: the old way, their trail
                    if (Vector3.Distance(him.Position, _in) > behind * 0.5f + 1.5f) GoTo(him.Position, behind * 0.5f + 1f);
                    else _route = null;
                }
                break;
        }
    }

    /// <summary>After a grab: anything that takes the hands goes to the van, and pockets can take another.</summary>
    void Carrying()
    {
        Claimed.TryRemove((_jobKey, _want), out _);
        (_doing, _want, _route) = (HandsFull ? Doing.Loading : Doing.Following, -1, null);
    }

    /// <summary>The best thing left that they could carry, that no other bot's after, and that there's a way to.</summary>
    bool PickLoot()
    {
        if (HandsFull) { _doing = Doing.Loading; return true; }
        var choices = Enumerable.Range(0, _house!.Loot.Count)
            .Where(i => !_tried.Contains(i) && LootState(i) == LootStates.Loose)
            .Select(i => (i, loot: _house.Loot[i]))
            .Where(c => !c.loot.InVault && c.loot.Inside == null && HouseLayout.StoryOf(c.loot.Position.Y) == 0 && !Catalog.IsPhone(c.loot.Id))
            .OrderByDescending(c => c.loot.Value / (1 + Vector3.Distance(c.loot.Position, _in) / 6));
        foreach (var (i, loot) in choices.Take(4))
        {
            if (!Claimed.TryAdd((_jobKey, i), Name)) continue;
            if (Way(loot.Position) is { } way)
            {
                (_doing, _want, _route, _routeAt, _routeTo, _routedAt, _fetchSince) = (Doing.Fetching, i, way, 0, loot.Position, _clock.Elapsed.TotalSeconds, _clock.Elapsed.TotalSeconds);
                return true;
            }
            Claimed.TryRemove((_jobKey, i), out _);
            _tried.Add(i); // no way there from here
            Say($"no safe way to the {loot.Name.ToLowerInvariant()}");
        }
        return false;
    }

    /// <summary>Heads somewhere by a proper path. True once they're there.</summary>
    bool GoTo(Vector3 goal, float near)
    {
        var flat = new Vector2(goal.X - _in.X, goal.Z - _in.Z);
        if (flat.Length() <= near) { _route = null; return true; }
        // A new way when the goal's moved, the old one's run out, or it's been a while (doors change).
        if (_route == null || Vector3.Distance(goal, _routeTo) > 1 || _routeAt >= _route.Count || _clock.Elapsed.TotalSeconds - _routedAt > 3)
        {
            double now = _clock.Elapsed.TotalSeconds;
            if (_stuckSince >= 0 && now - _routedAt < 0.5) return false; // no safe way a moment ago: give it a moment
            List<Vector3>? way = [goal];
            if (HouseLayout.StoryOf(_in.Y) == 0 && (way = Way(goal)) == null)
            {
                // No safe way. A live floor goes off again, so wait it out. Only someone getting out risks it in the end.
                if (_stuckSince < 0) _stuckSince = now;
                way = _doing == Doing.Leaving && now - _stuckSince > 8 ? Way(goal, careful: false) ?? [goal] : [];
            }
            else _stuckSince = -1;
            (_route, _routeAt, _routeTo, _routedAt) = (way, 0, goal, now);
        }
        return false;
    }

    void Step(float speed)
    {
        if (_route == null)
        {
            // No plan: walking their trail, as before (upstairs, or just following).
            if (_doing == Doing.Following && Order == Order.Follow) Chase(_inTrail, ref _inTrailAt, ref _in, ref _inYaw, behind * 0.5f + 0.8f, speed, 0.066f);
            return;
        }
        float left = speed * 0.066f;
        while (left > 0 && _routeAt < _route.Count)
        {
            var to = _route[_routeAt] with { Y = _in.Y };
            var way = to - _in;
            float far = way.Length();
            if (far <= left) { (_in, left) = (to, left - far); _routeAt++; }
            else { _in += way / far * left; left = 0; }
            if (far > 0.01f) _inYaw = MathF.Atan2(way.X, way.Z) * 180 / MathF.PI;
        }
    }

    /// <summary>A shut door right in front of them on the way: they open it. Each one once, unless it's shut again.</summary>
    void Doors(List<string> lines)
    {
        for (int d = 0; d < _model!.Doors.Count; d++)
        {
            int state = _model.StateOf(EntityKind.Door, d);
            if (state != DoorState.Shut) { _doorsTried.Remove(d); continue; }
            var c = _model.Doors[d].Center;
            if (_doorsTried.Contains(d) || new Vector2(c.X - _in.X, c.Z - _in.Z).Length() > 0.9f || MathF.Abs(c.Y - _in.Y) > 1) continue;
            _doorsTried.Add(d);
            lines.Add($"door {d}");
        }
    }

    void Done()
    {
        foreach (var key in Claimed.Keys.Where(k => k.job == _jobKey && Claimed[k] == Name).ToList()) Claimed.TryRemove(key, out _);
        (_job, _driving, _model, _heldSince) = (null, false, null, null);
        _trail.Clear();
        _trailAt = 0;
    }

    /// <summary>One line back from the server. True when the job's over for them.</summary>
    bool Hear(string line)
    {
        string[] words = line.Split(' ');
        int Whole(int i) => int.Parse(words[i]);
        switch (words[0])
        {
            case "back":
                (_in, _route, _asksFor) = (new Vector3(Num(words[1]), Num(words[2]), Num(words[3])), null, -1);
                if (_seat == 0) _refused++;
                break;
            case "grabbed" when words.Length > 1:
                _heldSince = words[1] == "1" ? DateTime.UtcNow : null;
                if (_heldSince != null) Say("somebody's got hold of them");
                break;
            case "up":
                Say("back on their feet");
                break;
            case "mate" when words.Length > 1:
                _mates.Add(Whole(1));
                break;
            case "rival" when words.Length > 2:
                var them = StateText.Read(words, 2);
                _rivals[Whole(1)] = them;
                if (Whole(1) == 1) Remember(_inTrail, them.Position, 0.3f); // the first in, whose job it is: the one they follow
                break;
            case "their" when words.Length > 3:
                Change((EntityKind)Whole(1), Whole(2), StateText.Read(words, 3));
                if ((EntityKind)Whole(1) == EntityKind.Loot) _mine.Remove(Whole(2)); // somebody else has had it since
                if ((EntityKind)Whole(1) is EntityKind.ElectricFloor or EntityKind.Trapdoor) _route = null; // the way might not be safe now
                break;
            case "is" when words.Length > 3:
                // The server refused something, and this is how it all really is.
                if (_model!.Has((EntityKind)Whole(1), Whole(2))) _model.Correct((EntityKind)Whole(1), Whole(2), StateText.Read(words, 3));
                break;
            case "beat" when words.Length > 6:
                // One who was only going by. They come after the ones who were called.
                var beat = (BreakIn.CopMind)Whole(2) == BreakIn.CopMind.Gone ? new Vector3(0, -1000, 0) : StateText.Read(words, 6).Position;
                while (_cops.Count <= BreakIn.Beat) _cops.Add(new Vector3(0, -1000, 0));
                _cops[BreakIn.Beat] = beat;
                break;
            case "cop" when words.Length > 6:
                // Where each one is now. Only how many and where matters to a bot.
                var cop = StateText.Read(words, 6).Position;
                int n = Whole(1);
                while (_cops.Count <= n) _cops.Add(cop);
                _cops[n] = cop;
                break;
            case "dog" when words.Length > 5:
                _dog = StateText.Read(words, 5).Position;
                break;
            case "van" when words.Length > 4:
                _vanIn = new JobVan(new Vector3(Num(words[1]), 0, Num(words[2])), Num(words[3]), Num(words[4]));
                break;
            case "seat" when words.Length > 2:
                if (Whole(1) == 0) _seat = Whole(2);
                else _seats[Whole(1)] = Whole(2);
                break;
            case "over":
                Say($"done: {line[5..]}");
                bool drove = _seat == 0 && words[1] == nameof(Outcome.Escaped);
                Done();
                if (drove) CarryOn();
                return true;
        }
        return false;
    }

    /// <summary>Off the lot at the wheel, so they're on the street, right where they'd got to and still going.</summary>
    void CarryOn()
    {
        (float along, float left) Street(Vector3 at)
        {
            var map = Road.OutOfLot(_lot, at.X, at.Z);
            return Road.From(map.X, map.Y);
        }
        var (now, next) = (Street(_vanIn.At), Street(_vanIn.At + HouseLayout.Facing(_vanIn.Yaw)));
        (_van, _vanYaw) = (new(now.along, now.left), (_vanIn.Yaw + Road.Lot(_lot).yaw) % 360);
        (_at, _yaw, _driving, _heads, _onward) = (_van, _vanYaw, true, next.along >= now.along ? 1 : -1, KeepsDriving);
    }

    static float Num(string word) => float.Parse(word, CultureInfo.InvariantCulture);
}
