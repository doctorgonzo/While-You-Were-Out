using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// The evidence room at the jail: what the police took off everybody they've busted, which is kept for a day, and how anybody gets
/// in there after it. Everybody only ever sees and takes their own. (docs/plan-station.md, step 2)
/// </summary>
public sealed class Evidence
{
    public const int KeptFor = 24 * 60 * 60;
    static readonly TimeSpan DoorStaysOpen = TimeSpan.FromSeconds(30), WindowFixedAfter = TimeSpan.FromMinutes(5);
    const float Reach = 2.5f, Near = 80; // the second's from its walls

    readonly Database _database;
    readonly Accounts _accounts;
    readonly Money _money;
    readonly Walkers _walkers;
    readonly Lock _gate = new();
    DateTime _westShuts, _eastShuts, _gateShuts, _windowFixed;
    JailRound.Noise _noise;

    /// <summary>How far behind either of the cops there is. Filled in by Walls, which runs all of them.</summary>
    public Func<int, float> Late = _ => 0;

    /// <summary>Which cells somebody's got open. Filled in by Lockup.</summary>
    public Func<int> CellsOpen = () => 0;

    /// <summary>Which cart the laundry took last, which it's taking next, and which of its two doors are open. Filled in by Laundry.</summary>
    public Func<(long trip, int last, int next, int gates)> Laundry = () => (0, 0, -1, 0);

    /// <summary>Which cells have a hole behind the poster, and whether they know somebody's out. Filled in by Lockup.</summary>
    public Func<(int holes, bool alarm)> Breakouts = () => (0, false);

    /// <summary>Which cells have crewmates of theirs in them. Filled in by Lockup.</summary>
    public Func<long, int> MatesIn = _ => 0;

    /// <summary>Which of the lobby's gate, the two side doors, and the laundry's two are open. (Jail.LobbyGate)</summary>
    public int Gates
    {
        get
        {
            int laundry = Laundry().gates;
            lock (_gate)
            {
                var now = DateTime.UtcNow;
                return laundry | (now < _gateShuts ? Jail.LobbyGate : 0) | (now < _westShuts ? Jail.WestDoor : 0) | (now < _eastShuts ? Jail.EastDoor : 0);
            }
        }
    }

    public void OpenGate()
    {
        lock (_gate) _gateShuts = DateTime.UtcNow + DoorStaysOpen;
    }

    public Evidence(Database database, Accounts accounts, Money money, Walkers walkers)
    {
        (_database, _accounts, _money, _walkers) = (database, accounts, money, walkers);
        database.Run("""
            CREATE TABLE IF NOT EXISTS evidence (id INTEGER PRIMARY KEY AUTOINCREMENT, account INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, tools TEXT NOT NULL, until INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS evidence_by_account ON evidence (account);
            """, c => c.ExecuteNonQuery());
        money.Kept = Keep;
        walkers.StationFor = Told;
    }

    public void Map(WebApplication app)
    {
        app.MapPost("/station/open", Open);
        app.MapPost("/station/take", Take);
    }

    bool WindowIsBroken
    {
        get { lock (_gate) return DateTime.UtcNow < _windowFixed; }
    }

    /// <summary>Somebody's going through one of them, or it was just opened.</summary>
    public void OpenDoor(int which)
    {
        var shuts = DateTime.UtcNow + DoorStaysOpen;
        lock (_gate)
        {
            if ((which & Jail.WestDoor) != 0) _westShuts = shuts;
            if ((which & Jail.EastDoor) != 0) _eastShuts = shuts;
        }
    }

    /// <summary>The two on duty in there, where their rounds have them.</summary>
    public Officer[] Cops
    {
        get
        {
            float block = Late(JailRound.Block), hall = Late(JailRound.Hall);
            var now = Town.Now;
            lock (_gate) return [JailRound.At(JailRound.Block, now, block, _noise), JailRound.At(JailRound.Hall, now, hall, _noise)];
        }
    }

    // The boxes

    /// <summary>Into their box. Called with the money held.</summary>
    void Keep(long account, Dictionary<string, int> tools) => _database.Run("DELETE FROM evidence WHERE until <= $now; INSERT INTO evidence (account, tools, until) VALUES ($account, $tools, $until)", c => c.ExecuteNonQuery(),
        ("$now", Database.Now), ("$account", account), ("$tools", Toolbelt.Write(tools)), ("$until", Database.Now + KeptFor));

    /// <summary>Everything of theirs that's still there, soonest gone first.</summary>
    List<(long id, Dictionary<string, int> tools, long until)> BoxesOf(long account) => _database.Run("SELECT id, tools, until FROM evidence WHERE account = $account AND until > $now ORDER BY until, id", c =>
    {
        using var row = c.ExecuteReader();
        var found = new List<(long, Dictionary<string, int>, long)>();
        while (row.Read())
        {
            var tools = new Dictionary<string, int>();
            Toolbelt.Read(row.GetString(1), tools);
            found.Add((row.GetInt64(0), tools, row.GetInt64(2)));
        }
        return found;
    }, ("$account", account), ("$now", Database.Now));

    // What the games hear

    object? Told(long account, Vector2 here)
    {
        if (Jail.FarFrom(here) > Near) return null;
        var boxes = BoxesOf(account);
        bool window = WindowIsBroken;
        int gates = Gates, cells = CellsOpen(), mates = MatesIn(account);
        var (trip, last, next, _) = Laundry();
        var (holes, alarm) = Breakouts();
        lock (_gate)
            return new { on = true, window, gates, cells, mates, holes, alarm, trip, last, next, noise = _noise.At, fromX = _noise.From.X, fromZ = _noise.From.Y, box = boxes.Count > 0, hours = boxes.Count == 0 ? 0 : (int)Math.Ceiling((boxes[0].until - Database.Now) / 3600.0) };
    }

    sealed record Way(string? What);

    /// <summary>A side door, which takes picks from outside and nothing from inside, or the window, which takes nothing but makes a noise.</summary>
    IResult Open(HttpRequest request, Way given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (_walkers.FeetOnStreet(who.Id) is not { } feet) return Results.BadRequest("You're not there.");
        if (given.What == "window")
        {
            if (Vector2.Distance(feet, Jail.OutsideWindow) > Reach && Vector2.Distance(feet, Jail.InsideWindow) > Reach) return Results.BadRequest("You're too far away.");
            float late = Late(JailRound.Hall);
            lock (_gate)
            {
                if (DateTime.UtcNow < _windowFixed) return Results.NoContent();
                _windowFixed = DateTime.UtcNow + WindowFixedAfter;
                _noise = JailRound.Noise.Now(Town.Now, late, _noise);
            }
            Terminal.Say("HEIST", $"{Terminal.Name(who)} broke the window at the jail", Shade.Loud);
            return Results.NoContent();
        }
        if (given.What == "gate")
        {
            if (Vector2.Distance(feet, Jail.LobbyGateAt) > Reach) return Results.BadRequest("You're too far away.");
            if (!Jail.IsRestricted(feet)) return Results.BadRequest("It only opens from the other side.");
            OpenGate();
            return Results.NoContent();
        }
        if (given.What != "door") return Results.BadRequest("There's nothing like that.");
        var (door, at) = Jail.NearestSideDoor(feet);
        if (Vector2.Distance(feet, at) > Reach) return Results.BadRequest("You're too far away.");
        if ((Gates & door) != 0) return Results.NoContent();
        bool inside = Jail.IsInside(feet);
        if (!inside && !_money.UseTool(who.Id, Toolbelt.Picks)) return Results.BadRequest("It's locked. You need lock picks.");
        OpenDoor(door);
        if (!inside) Terminal.Say("HEIST", $"{Terminal.Name(who)} picked a side door at the jail", Shade.Loud);
        return Results.NoContent();
    }

    /// <summary>As much of their own as there's room for. The rest stays.</summary>
    IResult Take(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (_walkers.FeetOnStreet(who.Id) is not { } feet || !Jail.IsRestricted(feet) || Vector2.Distance(feet, Jail.Box) > Reach) return Results.BadRequest("You're too far away.");
        var took = new Dictionary<string, int>();
        bool more = false;
        lock (_database.Changing)
        {
            var boxes = BoxesOf(who.Id);
            if (boxes.Count == 0) return Results.BadRequest("There's nothing of yours here.");
            var all = new Dictionary<string, int>();
            foreach (var (_, tools, _) in boxes)
                foreach (var tool in tools) Toolbelt.Add(all, tool.Key, tool.Value);
            took = _money.TakeBack(who.Id, all);
            if (took.Count == 0) return Results.BadRequest("There's no room on your belt.");
            // Out of the ones that go soonest, first.
            var left = new Dictionary<string, int>(took);
            foreach (var (id, tools, _) in boxes)
            {
                foreach (string tool in tools.Keys.ToList())
                {
                    int out_ = Math.Min(tools[tool], left.GetValueOrDefault(tool));
                    if (out_ == 0) continue;
                    Toolbelt.Add(tools, tool, -out_);
                    left[tool] -= out_;
                }
                bool empty = tools.Values.Sum() <= 0;
                more |= !empty;
                _database.Run(empty ? "DELETE FROM evidence WHERE id = $id" : "UPDATE evidence SET tools = $tools WHERE id = $id", c => c.ExecuteNonQuery(), ("$id", id), ("$tools", Toolbelt.Write(tools)));
            }
        }
        Terminal.Say("HEIST", $"{Terminal.Name(who)} took back {Toolbelt.Describe(took)} from the jail", Shade.Loud);
        return Results.Ok(new { took = Toolbelt.Describe(took), more });
    }
}
