using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Crews: up to four players who rob together (docs/plan-crews.md). Someone invites someone, and when they say yes the
/// inviter leads. An invite lasts a minute, and each person has one out at a time. A crew lasts the session: whoever stops
/// playing drops out of it a couple of minutes later. They're saved, so a restart doesn't break them up.
/// </summary>
public sealed partial class Crews(Database database, Accounts accounts, Doors doors, Walkers walkers, Money money)
{
    public const int Most = 4, Colors = 8, LongestName = 24;
    static readonly TimeSpan InviteLasts = TimeSpan.FromSeconds(60), GoneAfter = TimeSpan.FromMinutes(2);
    const string CodeLetters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // nothing that reads as something else

    public sealed class Crew
    {
        public required long Id;
        public required string Name;
        public int Color;
        public required string Code; // for inviting somebody who isn't on the street with you: send them this, on Discord or anywhere
        public readonly List<long> Members = []; // in the order they joined. The first one leads
        public long Leader => Members[0];
    }

    sealed record Invite(long From, long To, DateTime Until, string How, bool Joining); // joining is the other way around: they want into this one's crew

    readonly Lock _gate = new();
    readonly Dictionary<long, Crew> _crews = [];
    readonly Dictionary<long, long> _crewOf = [];
    readonly Dictionary<long, Invite> _invites = []; // by who it's to
    static readonly TimeSpan NoLasts = TimeSpan.FromSeconds(15);
    readonly Dictionary<(long from, long to), DateTime> _saidNo = []; // and until when they're not to be asked again
    readonly Dictionary<long, DateTime> _lastOn = [];
    readonly Dictionary<long, string> _ownCodes = []; // for somebody who isn't in a crew yet: whoever types it starts one with them
    readonly DateTime _started = DateTime.UtcNow;
    DateTime _tidied;
    bool _loaded;

    /// <summary>Filled in by Robberies: whether the crew's in the middle of a job, which is no time to kick somebody.</summary>
    public Func<IEnumerable<long>, bool> IsOnJob = _ => false;
    public Func<int, bool> HasJob = _ => false; // by the crew's number

    public void Map(WebApplication app)
    {
        app.MapGet("/crew", Show);
        app.MapPost("/crew/invite", SendInvite);
        app.MapPost("/crew/answer", Answer);
        app.MapPost("/crew/join", JoinByCode);
        app.MapPost("/crew/leave", Leave);
        app.MapPost("/crew/kick", Kick);
        app.MapPost("/crew/name", Rename);
        app.MapPost("/crew/color", Recolor);
        MapBoard(app);
        MapPings(app);
        MapVan(app);
    }

    // What everything else asks

    /// <summary>The crew they're in, if they're in one.</summary>
    public Crew? Of(long account)
    {
        lock (_gate)
        {
            Load();
            return _crewOf.TryGetValue(account, out long id) ? _crews[id] : null;
        }
    }

    /// <summary>Whether two people are in the same crew.</summary>
    public bool Together(long a, long b)
    {
        lock (_gate) return a != b && Of(a) is { } crew && crew.Members.Contains(b);
    }

    /// <summary>Whoever leads the crew they're in, if they're in one.</summary>
    public long? LeaderOf(long account)
    {
        lock (_gate) return Of(account)?.Leader;
    }

    /// <summary>Everybody else in their crew.</summary>
    public IReadOnlyList<long> MatesOf(long account)
    {
        lock (_gate) return Of(account) is { } crew ? crew.Members.Where(m => m != account).ToList() : [];
    }

    /// <summary>The invite waiting for them, for /street/here to pass on: who it's from and how many seconds are left.</summary>
    public (string from, string? crew, int seconds, bool joining)? InviteFor(long account)
    {
        KeepPromises();
        lock (_gate)
        {
            Tidy();
            return Waiting(account);
        }
    }

    (string from, string? crew, int seconds, bool joining)? Waiting(long account)
    {
        if (!_invites.TryGetValue(account, out var invite)) return null;
        string? crew = !invite.Joining && _crewOf.TryGetValue(invite.From, out long id) ? _crews[id].Name : null;
        return (accounts.NameOf(invite.From) ?? "Somebody", crew, Math.Max(1, (int)Math.Ceiling((invite.Until - DateTime.UtcNow).TotalSeconds)), invite.Joining);
    }

    // Asked by games

    IResult Show(HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        KeepPromises();
        var (yes, soon) = PromisesOf(who.Id);
        bool job = HasJob((int)(Of(who.Id)?.Id ?? 0));
        lock (_gate)
        {
            Tidy();
            var invite = Waiting(who.Id);
            if (!_crewOf.TryGetValue(who.Id, out long id)) return Results.Ok(new { crew = (object?)null, code = CodeOf(who.Id), invite = Said(invite), yes, soon });
            var crew = _crews[id];
            return Results.Ok(new
            {
                crew = new
                {
                    crew.Name, crew.Color, crew.Code, most = Most, leading = crew.Leader == who.Id, job,
                    members = crew.Members.Select(m => new { name = accounts.NameOf(m) ?? "?", you = m == who.Id, leader = m == crew.Leader, on = doors.IsOn(m), key = walkers.KeyOf(m) }),
                },
                code = crew.Code,
                invite = Said(invite), yes, soon,
            });
        }
    }

    static object? Said((string from, string? crew, int seconds, bool joining)? invite) => invite is { } i ? new { i.from, i.crew, i.seconds, i.joining } : null;

    public sealed record InviteIn(int Key);

    /// <summary>Walking up to somebody on the street. The game only knows them by the key /street/here gave it.</summary>
    IResult SendInvite(HttpRequest request, InviteIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (walkers.WhoHasKey(given.Key) is not { } them || them == who.Id) return Results.BadRequest("There's nobody there.");
        if (Busy(who.Id) is { } busy) return Results.BadRequest(busy);
        lock (_gate)
        {
            Tidy();
            if (_crewOf.TryGetValue(them, out long theirs) && (!_crewOf.TryGetValue(who.Id, out long mine) || mine != theirs)) return Results.BadRequest("They're already in a crew.");
            if (_crewOf.TryGetValue(who.Id, out long id) && _crews[id] is var crew)
            {
                if (crew.Members.Contains(them)) return Results.BadRequest("They're already in your crew.");
                if (crew.Members.Count >= Most) return Results.BadRequest("Your crew's full.");
            }
            if (Ask(who.Id, them, "walk-up", false) is { } why) return Results.BadRequest(why);
        }
        Terminal.Say("CREW", $"{Terminal.Name(who)} asked {accounts.Logged(them)} to join their crew");
        return Results.NoContent();
    }

    /// <summary>
    /// The same, on the phone with them. If they've got a crew and whoever's asking hasn't, it's to be let into theirs. Null if it's been
    /// asked, or why it can't be.
    /// </summary>
    public string? AskByPhone(Account who, long them)
    {
        if (Busy(who.Id) is { } busy) return busy;
        lock (_gate)
        {
            Tidy();
            bool joining = _crewOf.TryGetValue(them, out long theirs) && !_crewOf.ContainsKey(who.Id);
            if (_crewOf.TryGetValue(who.Id, out long mine) && theirs != 0) return mine == theirs ? "They're already in your crew." : "They're already in a crew.";
            if (joining && _crews[theirs].Members.Count >= Most) return "Their crew's full.";
            if (Ask(who.Id, them, "phone", joining) is { } why) return why;
        }
        Terminal.Say("CREW", $"{Terminal.Name(who)} asked {accounts.Logged(them)} to crew up, on the phone");
        return null;
    }

    /// <summary>Puts the question to them, or says why it can't. Called with the gate held.</summary>
    string? Ask(long from, long to, string how, bool joining)
    {
        if (_crewOf.TryGetValue(from, out long id) && _crews[id].Members.Count >= Most) return "Your crew's full.";
        var now = DateTime.UtcNow;
        if (_saidNo.TryGetValue((from, to), out var until) && now < until) return "They said no. Give it a bit.";
        if (_invites.TryGetValue(to, out var waiting) && waiting.From != from) return "Somebody else just asked them. Give it a minute.";
        // Asking again doesn't give them any longer to answer, or it'd never leave their screen.
        var ends = waiting != null && waiting.Until > now ? waiting.Until : now + InviteLasts;
        // One out at a time, so nobody can pester the whole street.
        foreach (var old in _invites.Values.Where(i => i.From == from).ToList()) _invites.Remove(old.To);
        _invites[to] = new Invite(from, to, ends, how, joining);
        return null;
    }

    public sealed record AnswerIn(bool Yes);

    IResult Answer(HttpRequest request, AnswerIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        Invite? invite;
        lock (_gate)
        {
            Tidy();
            if (!_invites.Remove(who.Id, out invite))
                return !given.Yes && _promises.Remove(who.Id) ? Results.NoContent() : Results.BadRequest("That invite's gone."); // no, after all
            if (!given.Yes) _saidNo[(invite.From, who.Id)] = DateTime.UtcNow + NoLasts;
        }
        if (!given.Yes)
        {
            Terminal.Say("CREW", $"{Terminal.Name(who)} said no to {accounts.Logged(invite.From)}");
            return Results.NoContent();
        }
        var (joins, leads) = invite.Joining ? (invite.From, who.Id) : (who.Id, invite.From);
        if (Busy(who.Id) is not null || Busy(invite.From) is not null)
        {
            lock (_gate) _promises[who.Id] = new Promise(joins, leads, _crewOf.GetValueOrDefault(leads), invite.How);
            Terminal.Say("CREW", $"{Terminal.Name(who)} said yes to {accounts.Logged(invite.From)}, for once they're both done");
            return Results.NoContent();
        }
        return Join(joins, leads, invite.How, out string? why) ? Results.NoContent() : Results.BadRequest(why);
    }

    // A yes from somebody on a job, or with a van to unload, or to somebody who is. It waits until they're both done. By who said it.
    sealed record Promise(long Joins, long Leads, long Crew, string How);
    readonly Dictionary<long, Promise> _promises = [];
    DateTime _kept;

    /// <summary>Who they said yes to, and who's said yes to them, while that's waiting on somebody.</summary>
    public (string? yes, string? soon) PromisesOf(long account)
    {
        lock (_gate)
        {
            long to = _promises.TryGetValue(account, out var mine) ? mine.Joins == account ? mine.Leads : mine.Joins : 0;
            long by = _promises.FirstOrDefault(p => p.Key != account && (p.Value.Joins == account || p.Value.Leads == account)).Key;
            return (to == 0 ? null : accounts.NameOf(to) ?? "Somebody", by == 0 ? null : accounts.NameOf(by) ?? "Somebody");
        }
    }

    /// <summary>Crews up whoever said yes and is free now. Whether they're free isn't asked with the gate held.</summary>
    void KeepPromises()
    {
        List<KeyValuePair<long, Promise>> waiting;
        lock (_gate)
        {
            var now = DateTime.UtcNow;
            if (_promises.Count == 0 || now - _kept < TimeSpan.FromSeconds(1)) return;
            _kept = now;
            waiting = [.. _promises];
        }
        foreach (var (by, promise) in waiting)
        {
            bool gone = !doors.IsOn(promise.Joins) || !doors.IsOn(promise.Leads);
            if (!gone && (Busy(promise.Joins) is not null || Busy(promise.Leads) is not null)) continue;
            lock (_gate)
            {
                if (!_promises.TryGetValue(by, out var still) || still != promise) continue; // they changed their mind
                _promises.Remove(by);
                // Not into some other crew the leader's gone and joined since.
                if (_crewOf.TryGetValue(promise.Leads, out long id) && id != promise.Crew && _crews[id].Leader != promise.Leads) continue;
            }
            if (!gone) Join(promise.Joins, promise.Leads, promise.How, out _);
        }
    }

    public sealed record CodeIn(string? Code);

    /// <summary>The way in for a friend who isn't nearby: they're sent the crew's code, or the code of somebody who hasn't got a crew yet.</summary>
    IResult JoinByCode(HttpRequest request, CodeIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        string code = (given.Code ?? "").Trim().ToUpperInvariant();
        long leader;
        bool fresh = false;
        lock (_gate)
        {
            Tidy();
            if (_crews.Values.FirstOrDefault(c => c.Code == code) is { } crew) leader = crew.Leader;
            else if (_ownCodes.FirstOrDefault(c => c.Value == code) is { Value: not null } own) (leader, fresh) = (own.Key, true);
            else return Results.BadRequest("There's no crew with that code.");
        }
        if (leader == who.Id) return Results.BadRequest("That's your own code.");
        if (Busy(who.Id) is { } busy) return Results.BadRequest(busy);
        if (fresh && !doors.IsOn(leader)) return Results.BadRequest("They're not playing right now.");
        if (fresh && Busy(leader) is not null) return Results.BadRequest("They're in the middle of something. Try again in a bit.");
        return Join(who.Id, leader, "code", out string? why, code) ? Results.NoContent() : Results.BadRequest(why);
    }

    IResult Leave(HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        lock (_gate)
        {
            if (!_crewOf.ContainsKey(who.Id)) return Results.BadRequest("You're not in a crew.");
            Drop(who.Id, "left");
        }
        return Results.NoContent();
    }

    public sealed record KickIn(int Slot, string? Name = null); // where they are in the list /crew gives, counting from 0, and who that was when they looked

    IResult Kick(HttpRequest request, KickIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        lock (_gate)
        {
            if (!_crewOf.TryGetValue(who.Id, out long id) || _crews[id] is not { } crew || crew.Leader != who.Id) return Results.BadRequest("Only the leader can do that.");
            if (given.Slot < 1 || given.Slot >= crew.Members.Count) return Results.BadRequest("They're not in your crew.");
            long them = crew.Members[given.Slot];
            if (given.Name != null && given.Name != (accounts.NameOf(them) ?? "?")) return Results.BadRequest("Your crew's changed. Have another look.");
            if (IsOnJob(crew.Members)) return Results.BadRequest("Not in the middle of a job.");
            Drop(them, $"was kicked out by {Terminal.Name(who)}");
            if (!_crews.ContainsKey(id)) return Results.NoContent();
            crew.Code = NewCode(); // they know the old one
            Save(crew);
        }
        return Results.NoContent();
    }

    public sealed record NameIn(string? Name);

    IResult Rename(HttpRequest request, NameIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (Town.Clean(given.Name, LongestName) is not { } name || BadWords.In(name)) return Results.BadRequest("That name won't work. Try another.");
        lock (_gate)
        {
            if (!_crewOf.TryGetValue(who.Id, out long id) || _crews[id] is not { } crew || crew.Leader != who.Id) return Results.BadRequest("Only the leader can do that.");
            crew.Name = name;
            Save(crew);
        }
        Terminal.Say("CREW", $"{Terminal.Name(who)} named their crew {(Terminal.Full ? $"\"{name}\"" : "something")}");
        return Results.NoContent();
    }

    public sealed record ColorIn(int Color);

    IResult Recolor(HttpRequest request, ColorIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (given.Color is < 0 or >= Colors) return Results.BadRequest("There's no such color.");
        lock (_gate)
        {
            if (!_crewOf.TryGetValue(who.Id, out long id) || _crews[id] is not { } crew || crew.Leader != who.Id) return Results.BadRequest("Only the leader can do that.");
            crew.Color = given.Color;
            Save(crew);
        }
        return Results.NoContent();
    }

    // The workings

    /// <summary>Why they can't join or start a crew right now, if they can't: nobody brings loot from a job of their own into one.</summary>
    string? Busy(long account)
    {
        if (money.IsOnJob(account)) return "Not in the middle of a job.";
        if (money.Load(account).Purse.InVan > 0) return "Unload your van at storage first.";
        return null;
    }

    public Metrics? Metrics;

    /// <summary>Told about every two people who've stopped being crewmates.</summary>
    public Action<long, long> Parted = (_, _) => { };

    /// <summary>Takes somebody out of their crew, as if they'd left. Only for testing.</summary>
    public void LeaveForTesting(long account)
    {
        lock (_gate)
            if (_crewOf.ContainsKey(account)) Drop(account, "left");
    }

    /// <summary>Puts somebody straight into this one's crew, no invite. Only for testing, from the PC running the server.</summary>
    public string? PairForTesting(long leader, long other)
    {
        if (Together(other, leader)) return null;
        return Join(other, leader, "test", out string? why) ? null : why;
    }

    /// <param name="code">What they typed, if that's how. Whoever it belonged to a moment ago might have left that crew since.</param>
    bool Join(long account, long leader, string how, out string? why, string? code = null)
    {
        lock (_gate)
        {
            if (code != null)
            {
                if (_crews.Values.FirstOrDefault(c => c.Code == code) is { } theirs) leader = theirs.Leader;
                else if (CodeOf(leader) != code || _crewOf.ContainsKey(leader)) return Fail("There's no crew with that code.", out why);
            }
            if (_crewOf.ContainsKey(account)) return Fail("Leave your crew first.", out why);
            if (!_crewOf.TryGetValue(leader, out long id))
            {
                // Saying yes to somebody who isn't in a crew yet starts one, with them leading.
                var fresh = new Crew { Id = NewId(), Name = $"{accounts.NameOf(leader) ?? "Somebody"}'s crew", Code = CodeOf(leader) };
                _ownCodes.Remove(leader);
                fresh.Members.Add(leader);
                _crews[fresh.Id] = fresh;
                _crewOf[leader] = fresh.Id;
                id = fresh.Id;
                Terminal.Say("CREW", $"{accounts.Logged(leader)} started a crew");
                Metrics?.Note("formed");
                _posted.Remove(leader); // they were posted as somebody alone
            }
            var crew = _crews[id];
            if (crew.Members.Count >= Most) return Fail("That crew's full.", out why);
            crew.Members.Add(account);
            _crewOf[account] = id;
            _ownCodes.Remove(account);
            _invites.Remove(account);
            _posted.Remove(account);
            if (crew.Members.Count >= Most) _posted.Remove(crew.Leader);
            _lastOn[account] = DateTime.UtcNow;
            SendVanHome(account, () => LeaderOf(account) is { } leads && leads != account);
            Save(crew);
            Terminal.Say("CREW", $"{accounts.Logged(account)} joined {Named(crew)} ({crew.Members.Count} of {Most})");
            Metrics?.Note("joined", how, people: crew.Members.Count);
        }
        why = null;
        return true;
    }

    /// <summary>A crew, for the window. Players typed the name, so it's only shown when the window shows names.</summary>
    static string Named(Crew crew) => Terminal.Full ? $"\"{crew.Name}\"" : "a crew";

    static bool Fail(string reason, out string? why)
    {
        why = reason;
        return false;
    }

    /// <summary>Takes them out. The next one who joined leads if they did, and a crew of one is no crew.</summary>
    void Drop(long account, string how)
    {
        if (!_crewOf.Remove(account, out long id)) return;
        var crew = _crews[id];
        bool led = crew.Leader == account;
        crew.Members.Remove(account);
        foreach (long left in crew.Members) Parted(account, left);
        _posted.Remove(account);
        _seats.Remove(account);
        Terminal.Say("CREW", $"{accounts.Logged(account)} {how} {Named(crew)}");
        if (crew.Members.Count <= 1)
        {
            foreach (long last in crew.Members)
            {
                _crewOf.Remove(last);
                _seats.Remove(last);
                if (led && !doors.IsOn(account)) HandOver(account, last); // they stopped playing, and somebody has to unload it
                _posted.Remove(last); // that card was the crew's
            }
            _crews.Remove(id);
            database.Run("DELETE FROM crews WHERE id = $id", c => c.ExecuteNonQuery(), ("$id", id));
            Terminal.Say("CREW", $"{Named(crew)} broke up");
            return;
        }
        if (led)
        {
            Terminal.Say("CREW", $"{accounts.Logged(crew.Leader)} leads {Named(crew)} now");
            HandOver(account, crew.Leader);
        }
        Save(crew);
    }

    /// <summary>Lets invites run out, and drops whoever's stopped playing. Called with the gate held, at most every few seconds.</summary>
    void Tidy()
    {
        Load();
        var now = DateTime.UtcNow;
        if (now - _tidied < TimeSpan.FromSeconds(3)) return;
        _tidied = now;
        MindTheWheel();
        foreach (var gone in _invites.Values.Where(i => i.Until < now).ToList()) _invites.Remove(gone.To);
        foreach (var asked in _saidNo.Where(n => n.Value < now).Select(n => n.Key).ToList()) _saidNo.Remove(asked);
        foreach (long account in _crewOf.Keys.Union(_posted.Keys).ToList())
        {
            if (doors.IsOn(account)) _lastOn[account] = now;
            // After a restart nobody's sat down yet, so everybody gets the same couple of minutes to come back.
            var last = _lastOn.TryGetValue(account, out var seen) && seen > _started ? seen : _started;
            if (now - last <= GoneAfter) continue;
            Drop(account, "stopped playing, and dropped out of");
            _posted.Remove(account);
        }
    }

    long _lastId;

    /// <summary>Never one that's been used since the server started: a job that's still going knows its crew by it.</summary>
    long NewId() => ++_lastId;

    string NewCode()
    {
        while (true)
        {
            string code = string.Concat(Enumerable.Range(0, 6).Select(_ => CodeLetters[Random.Shared.Next(CodeLetters.Length)]));
            if (_crews.Values.All(c => c.Code != code) && !_ownCodes.ContainsValue(code)) return code;
        }
    }

    /// <summary>The code of somebody with no crew. It becomes the crew's when somebody uses it. Called with the gate held.</summary>
    string CodeOf(long account) => _ownCodes.TryGetValue(account, out var code) ? code : _ownCodes[account] = NewCode();

    /// <summary>The color of the crew they're in, or 0.</summary>
    public int ColorOf(long account) => Of(account)?.Color ?? 0;

    void Save(Crew crew) => database.Run("INSERT OR REPLACE INTO crews (id, name, color, code, members) VALUES ($id, $name, $color, $code, $members)", c => c.ExecuteNonQuery(),
        ("$id", crew.Id), ("$name", crew.Name), ("$color", crew.Color), ("$code", crew.Code), ("$members", string.Join(",", crew.Members)));

    /// <summary>Their account's going, so they're out of their crew, off the board, and nobody's asking them anything.</summary>
    public void Forget(long account)
    {
        lock (_gate)
        {
            Load();
            Drop(account, "left");
            _posted.Remove(account);
            _ownCodes.Remove(account);
            _lastOn.Remove(account);
            _seats.Remove(account);
            foreach (long to in _invites.Values.Where(i => i.From == account || i.To == account).Select(i => i.To).ToList()) _invites.Remove(to);
        }
    }

    void Load()
    {
        if (_loaded) return;
        _loaded = true;
        database.Run("CREATE TABLE IF NOT EXISTS crews (id INTEGER PRIMARY KEY, name TEXT NOT NULL, color INTEGER NOT NULL, code TEXT NOT NULL, members TEXT NOT NULL)", c => c.ExecuteNonQuery());
        var rows = database.Run("SELECT id, name, color, code, members FROM crews", c =>
        {
            var list = new List<Crew>();
            using var row = c.ExecuteReader();
            while (row.Read())
            {
                var crew = new Crew { Id = row.GetInt64(0), Name = row.GetString(1), Color = (int)row.GetInt64(2), Code = row.GetString(3) };
                crew.Members.AddRange(row.GetString(4).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(long.Parse));
                list.Add(crew);
            }
            return list;
        });
        foreach (var crew in rows)
        {
            _lastId = Math.Max(_lastId, crew.Id);
            if (crew.Members.Count < 2) continue;
            _crews[crew.Id] = crew;
            foreach (long m in crew.Members) _crewOf[m] = crew.Id;
        }
        if (_crews.Count > 0) Terminal.Say("CREW", $"{_crews.Count} {(_crews.Count == 1 ? "crew" : "crews")} back from before the restart");
    }
}
