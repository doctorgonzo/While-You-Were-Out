using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// The evidence room at the police station: what the police took off everybody they've busted, which is kept for a day, and how anybody gets
/// in there after it. Everybody only ever sees and takes their own. (docs/plan-station.md, step 2)
/// </summary>
public sealed class Evidence
{
    public const int KeptFor = 24 * 60 * 60;
    static readonly TimeSpan DoorStaysOpen = TimeSpan.FromSeconds(30), WindowFixedAfter = TimeSpan.FromMinutes(5);
    const float Reach = 2.5f, Near = 90;

    readonly Database _database;
    readonly Accounts _accounts;
    readonly Money _money;
    readonly Walkers _walkers;
    readonly Lock _gate = new();
    DateTime _doorShuts, _gateShuts, _windowFixed;
    StationRound.Noise _noise;

    /// <summary>How far behind the cop there is. Filled in by Walls, which runs all of them.</summary>
    public Func<float> Late = () => 0;

    /// <summary>Which cells somebody's got open. Filled in by Lockup.</summary>
    public Func<int> CellsOpen = () => 0;

    /// <summary>Which cells have crewmates of theirs in them. Filled in by Lockup.</summary>
    public Func<long, int> MatesIn = _ => 0;

    /// <summary>Every gate in the bars that's open. (PoliceStation.GateAt)</summary>
    public int Gates
    {
        get
        {
            int cells = CellsOpen();
            lock (_gate) return cells | (DateTime.UtcNow < _gateShuts ? PoliceStation.LobbyGate : 0);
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

    public bool DoorIsOpen
    {
        get { lock (_gate) return DateTime.UtcNow < _doorShuts; }
    }

    bool WindowIsBroken
    {
        get { lock (_gate) return DateTime.UtcNow < _windowFixed; }
    }

    /// <summary>Somebody's going through it, or it was just opened.</summary>
    public void OpenDoor()
    {
        lock (_gate) _doorShuts = DateTime.UtcNow + DoorStaysOpen;
    }

    public Officer Cop
    {
        get
        {
            float late = Late();
            lock (_gate) return StationRound.At(Town.Now, late, _noise);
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
        if (Vector2.Distance(here, new Vector2(PoliceStation.Middle, PoliceStation.Front)) > Near) return null;
        var boxes = BoxesOf(account);
        bool window = WindowIsBroken;
        int gates = Gates, mates = MatesIn(account);
        lock (_gate)
            return new { on = true, door = DateTime.UtcNow < _doorShuts, window, gates, mates, noise = _noise.At, from = _noise.From, box = boxes.Count > 0, hours = boxes.Count == 0 ? 0 : (int)Math.Ceiling((boxes[0].until - Database.Now) / 3600.0) };
    }

    sealed record Way(string? What);

    /// <summary>The side door, which takes picks from outside and nothing from inside, or the window, which takes nothing but makes a noise.</summary>
    IResult Open(HttpRequest request, Way given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (_walkers.FeetOnStreet(who.Id) is not { } feet) return Results.BadRequest("You're not there.");
        if (given.What == "window")
        {
            if (Vector2.Distance(feet, PoliceStation.OutsideWindow) > Reach && Vector2.Distance(feet, PoliceStation.InsideWindow) > Reach) return Results.BadRequest("You're too far away.");
            float late = Late();
            lock (_gate)
            {
                if (DateTime.UtcNow < _windowFixed) return Results.NoContent();
                _windowFixed = DateTime.UtcNow + WindowFixedAfter;
                _noise = new StationRound.Noise(StationRound.Ms(Town.Now) - (long)(late * 1000), StationRound.At(Town.Now, late, _noise).X);
            }
            Terminal.Say("HEIST", $"{Terminal.Name(who)} broke the window at the police station", Shade.Loud);
            return Results.NoContent();
        }
        if (given.What == "gate")
        {
            if (Vector2.Distance(feet, new Vector2(PoliceStation.LobbyGateX, PoliceStation.HallAt)) > Reach) return Results.BadRequest("You're too far away.");
            if (!PoliceStation.IsRestricted(feet)) return Results.BadRequest("It only opens from the other side.");
            OpenGate();
            return Results.NoContent();
        }
        if (given.What != "door") return Results.BadRequest("There's nothing like that.");
        if (Vector2.Distance(feet, PoliceStation.SideDoor) > Reach) return Results.BadRequest("You're too far away.");
        if (DoorIsOpen) return Results.NoContent();
        bool inside = PoliceStation.IsInside(feet.X, feet.Y);
        if (!inside && !_money.UseTool(who.Id, Toolbelt.Picks)) return Results.BadRequest("It's locked. You need lock picks.");
        OpenDoor();
        if (!inside) Terminal.Say("HEIST", $"{Terminal.Name(who)} picked the side door at the police station", Shade.Loud);
        return Results.NoContent();
    }

    /// <summary>As much of their own as there's room for. The rest stays.</summary>
    IResult Take(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (_walkers.FeetOnStreet(who.Id) is not { } feet || !PoliceStation.IsRestricted(feet) || Vector2.Distance(feet, PoliceStation.Box) > Reach) return Results.BadRequest("You're too far away.");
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
        Terminal.Say("HEIST", $"{Terminal.Name(who)} took back {Toolbelt.Describe(took)} from the police station", Shade.Loud);
        return Results.Ok(new { took = Toolbelt.Describe(took), more });
    }
}
