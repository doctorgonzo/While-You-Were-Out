using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Break-ins as they happen. The burglar's game sends what they do, and a Referee here decides what comes
/// of it. An owner proving their own house goes through the same thing.
/// </summary>
public sealed class Robberies : BackgroundService
{
    static readonly TimeSpan Longest = TimeSpan.FromMinutes(20), GoneQuiet = TimeSpan.FromSeconds(45), HomeLasts = TimeSpan.FromSeconds(50);
    const int LongestReport = 100_000;
    const float ConnectionSlack = 1.5f;

    sealed class Job
    {
        public required string Id;
        public required long Robber;
        public required string RobberName;
        public long? Owner;
        public string? OwnerName;
        public int Shown, Refused; // how much of it the window has been told
        public required int Lot;
        public required Referee Referee;
        public required string House;
        public required float Hour;
        public readonly DateTime Started = DateTime.UtcNow;
        public DateTime Heard = DateTime.UtcNow;
        public readonly StringBuilder Reports = new();
        public int Number;
        public string Reply = "";
        public bool Ended;
    }

    public sealed record Report(int Number, string? Text);
    public sealed record AtHome(bool Home);

    readonly Database _database;
    readonly Accounts _accounts;
    readonly Houses _houses;
    readonly Walkers _walkers;
    readonly Money _money;
    readonly ConcurrentDictionary<string, Job> _jobs = new();
    readonly ConcurrentDictionary<long, DateTime> _home = new();
    readonly Lock _starting = new();

    public Robberies(Database database, Accounts accounts, Houses houses, Walkers walkers, Money money)
    {
        (_database, _accounts, _houses, _walkers, _money) = (database, accounts, houses, walkers, money);
        walkers.IsBusy = account => IsHome(account) || _jobs.Values.Any(j => j.Robber == account && !j.Ended);
        walkers.BeltOf = money.BeltOf;
        houses.IsBeingRobbed = IsBeingRobbed;
        (money.IsAtStorage, money.IsVanAtStorage) = (walkers.IsAtStorage, walkers.IsVanAtStorage);
        money.IsOnJob = account => _jobs.Values.Any(j => j.Robber == account && !j.Ended);
        houses.IsHome = IsHome;
    }

    public void Map(WebApplication app)
    {
        app.MapPost("/home", Home);
        app.MapPost("/street/{lot:int}/rob", Rob);
        app.MapPost("/prove", Prove);
        app.MapPost("/robbery/{id}", Hear);
        app.MapDelete("/robbery/{id}", Leave);
        app.MapGet("/tapes", List);
        app.MapGet("/tapes/{id:long}", Tapes);
    }

    bool IsBeingRobbed(long account) => _jobs.Values.Any(j => j.Owner == account && !j.Ended);
    bool IsHome(long account) => _home.TryGetValue(account, out var at) && DateTime.UtcNow - at < HomeLasts;

    /// <summary>The game says this every so often while its player is building. Nobody can be home while they're being robbed.</summary>
    IResult Home(HttpRequest request, AtHome given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        lock (_starting)
        {
            bool burglar = IsBeingRobbed(who.Id), was = IsHome(who.Id);
            if (given.Home && !burglar)
            {
                _home[who.Id] = DateTime.UtcNow;
                _walkers.WentIn(who.Id);
                if (!was) _money.TakeTapeDown(who.Id);
            }
            else _home.TryRemove(who.Id, out _);
            if (was != IsHome(who.Id)) Terminal.Say("HOUSE", $"{Terminal.Name(who)} {(was ? "went out" : "is home")}");
            return Results.Ok(new { burglar, robbed = _houses.Find(who).Robbed });
        }
    }

    IResult Rob(HttpRequest request, int lot)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (lot is < 0 or > 10_000) return Results.BadRequest("There's nothing there to rob.");
        IResult No(string why)
        {
            Terminal.Say("HEIST", $"lot {lot}  {Terminal.Name(who)} pulled up, but: {why}", Shade.Warn);
            return Results.BadRequest(why);
        }
        Drop(who.Id);
        lock (_starting)
        {
            _home.TryRemove(who.Id, out _); // nobody's in two places at once
            var row = _houses.OnLot(lot);
            if (row?.Account == who.Id) return No("That's your own house.");
            if (row is { Live: null }) return No("There's nothing there to rob.");
            if (row != null && IsHome(row.Account)) return No("Someone's home.");
            if (row != null && IsBeingRobbed(row.Account)) return No("Someone else is already in there.");
            if (row is { IsTaped: true }) return No("The police have it taped off. Too much went missing.");
            if (_money.IsLockedOut(who.Id, lot)) return No("You died in there today. They'll be watching for you until tomorrow.");
            if (row == null && _money.IsCleanedOut(who.Id, lot)) return No("You cleaned this place out. Give them until tomorrow.");
            return Begin(who, row, lot, row?.Live ?? HouseFile.Write(StandIns.For(lot)), false);
        }
    }

    IResult Prove(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        Drop(who.Id);
        if (_houses.Find(who) is not { House: { } text } row) return Results.BadRequest("You don't have a house yet.");
        if (HouseRules.Problems(HouseFile.Read(text)) is { Count: > 0 } problems) return Results.BadRequest(problems[0]);
        return Begin(who, null, row.Lot, text, true);
    }

    IResult Begin(Account who, Houses.Row? owner, int lot, string house, bool proving)
    {
        float hour = TownClock.HourAt(DateTime.UtcNow);
        var layout = HouseFile.Read(house);
        layout.VaultCash = owner != null ? _money.VaultOf(owner.Account) : Shop.StandInCash;
        layout.Settle();
        string tools = proving ? "" : _money.BeltOf(who.Id);
        var job = new Job
        {
            Id = Accounts.NewSecret(), Robber = who.Id, RobberName = Terminal.Name(who), Owner = owner?.Account, OwnerName = owner == null ? null : $"{owner.Name}#{owner.Account}",
            Lot = lot, House = house, Hour = hour, Referee = new Referee(layout, proving, hour, tools),
        };
        _jobs[job.Id] = job;
        Terminal.Say("HEIST", proving ? $"lot {lot} ► {job.RobberName} is proving their own house"
            : $"lot {lot} ► {job.RobberName} is breaking into {(job.OwnerName == null ? "the house we keep there" : job.OwnerName + "'s house")}. Town clock {TownClock.Show(hour)}", Shade.Loud);
        return Results.Ok(new { job.Id, hour, tools, house = job.Referee.HouseForBurglar() });
    }

    /// <summary>What the burglar has done since last time. Sending the same number again gets the same answer, in case it was lost.</summary>
    IResult Hear(HttpRequest request, string id, Report given)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!_jobs.TryGetValue(id, out var job) || job.Robber != who.Id) return Results.BadRequest("That's over.");
        if (given.Text is not { Length: < LongestReport } text) return Results.BadRequest("That's too much at once.");
        lock (job)
        {
            if (given.Number == job.Number) return Results.Ok(new { reply = job.Reply });
            if (given.Number != job.Number + 1 || job.Ended) return Results.BadRequest("That's over.");
            job.Number = given.Number;
            job.Heard = DateTime.UtcNow;
            job.Reports.Append(text).Append('\n');
            float left = (float)(job.Heard - job.Started).TotalSeconds + ConnectionSlack - job.Referee.Job.Time;
            long began = Stopwatch.GetTimestamp();
            job.Reply = job.Referee.Hear(text, left);
            // Every report gets a line of its own here, in place of the usual one for a request.
            Terminal.NoRequestLine(request.HttpContext);
            Terminal.Say("HEIST", $"lot {job.Lot}  #{given.Number,-5} {job.Referee.Job.Time,7:0.00}s  {Stopwatch.GetElapsedTime(began).TotalMilliseconds,6:0.00} ms  {Terminal.Short(text.TrimEnd('\n').Replace("\n", " | "), 90)}", Shade.Chatter);
            Tell(job);
            if (job.Referee.Job.Over) End(job);
            return Results.Ok(new { reply = job.Reply });
        }
    }

    IResult Leave(HttpRequest request, string id)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (_jobs.TryGetValue(id, out var job) && job.Robber == who.Id) Abandon(job);
        return Results.NoContent();
    }

    /// <summary>Ends whatever this account was in the middle of.</summary>
    void Drop(long account)
    {
        foreach (var job in _jobs.Values.Where(j => j.Robber == account)) Abandon(job);
    }

    /// <summary>Walking out counts as dying, unless it was the server that stopped.</summary>
    void Abandon(Job job, bool theirDoing = true)
    {
        lock (job)
        {
            if (job.Ended) return;
            job.Referee.Abandon();
            End(job, theirDoing);
        }
    }

    /// <summary>Says in the window what's happened in there since last time.</summary>
    static void Tell(Job job)
    {
        var log = job.Referee.Job.Log;
        for (; job.Shown < log.Count; job.Shown++) Terminal.Say("HEIST", $"lot {job.Lot}         {log[job.Shown].Time,7:0.00}s  ► {log[job.Shown].Text}");
        if (job.Referee.Refusals == job.Refused) return;
        job.Refused = job.Referee.Refusals;
        Terminal.Say("HEIST", $"lot {job.Lot}  {job.RobberName}'s game claimed something that can't happen, and was put back. That's {job.Refused} so far", Shade.Warn);
    }

    void End(Job job, bool theirDoing = true)
    {
        job.Ended = true;
        var result = job.Referee.Job;
        Tell(job);
        string took = $"{result.Time:0.0}s inside, put back {job.Referee.Refusals} times";
        if (result.Proving)
        {
            if (result.Outcome == Outcome.Proved) _houses.GoLive(job.Robber, job.House);
            Terminal.Say("HEIST", result.Outcome == Outcome.Proved ? $"lot {job.Lot} ◄ {job.RobberName} PROVED IT. The house is open to burglars ({took})"
                : $"lot {job.Lot} ◄ {job.RobberName} didn't prove it: {result.CauseOfDeath} ({took})", Shade.Loud);
            return;
        }
        var stolen = result.Stolen.Where(l => l.Id != Catalog.EmptySlot).ToList();
        Terminal.Say("HEIST", result.Outcome != Outcome.Escaped ? $"lot {job.Lot} ◄ {job.RobberName} DIED: {result.CauseOfDeath}. Everything goes back ({took})"
            : stolen.Count == 0 ? $"lot {job.Lot} ◄ {job.RobberName} GOT AWAY with nothing ({took})"
            : $"lot {job.Lot} ◄ {job.RobberName} GOT AWAY with ${stolen.Sum(l => l.Value)}: {Terminal.Short(string.Join(", ", stolen.Select(l => l.Name)), 80)} ({took})", Shade.Loud);
        if (result.Outcome == Outcome.Escaped) _money.Gain(job.Robber, stolen);
        else if (theirDoing) _money.ChargeForDying(job.Robber, job.RobberName);
        if (result.Outcome == Outcome.Escaped) _money.ComeBack(job.Robber, result.Tools);
        else if (theirDoing) _money.Caught(job.Robber, job.Owner, job.Lot, result.Tools);
        if (job.Owner is not { } owner)
        {
            if (stolen.Count > 0) _money.CleanOut(job.Robber, job.Lot);
            return;
        }

        if (stolen.Count > 0) _money.RaiseBounty(job.Robber, job.Lot, stolen.Sum(l => l.Value));
        _houses.Lose(owner, stolen);
        byte[] tapes = Squeeze(Tape.Write(job.Referee.Tapes)), reports = Squeeze(job.Reports.ToString());
        Terminal.Say("TAPE", $"lot {job.Lot}  a tape is waiting for {job.OwnerName}: {Terminal.Size(tapes.Length)} of what the cameras saw, {Terminal.Size(reports.Length)} of everything");
        // The reports are the complete recording: run them past a Referee again and the same thing happens.
        _database.Run("""
            INSERT INTO robberies (owner, robber, at, hour, outcome, house, log, stolen, tapes, reports)
            VALUES ($owner, $robber, $at, $hour, $outcome, $house, $log, $stolen, $tapes, $reports)
            """, c => c.ExecuteNonQuery(),
            ("$owner", owner), ("$robber", job.Robber), ("$at", new DateTimeOffset(job.Started).ToUnixTimeSeconds()), ("$hour", job.Hour),
            ("$outcome", result.Outcome.ToString()), ("$house", job.House),
            ("$log", string.Join("\n", result.Log.Select(l => FormattableString.Invariant($"{l.Time:0.##} {l.Text}")))),
            ("$stolen", string.Join("\n", stolen.Select(l => $"{l.Value} {l.Name}"))), ("$tapes", tapes), ("$reports", reports));
    }

    IResult List(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        var tapes = _database.Run("SELECT id, at, seen FROM robberies WHERE owner = $owner ORDER BY id DESC LIMIT 20", command =>
        {
            using var row = command.ExecuteReader();
            var found = new List<object>();
            while (row.Read()) found.Add(new { id = row.GetInt64(0), at = row.GetInt64(1), seen = row.GetBoolean(2) });
            return found;
        }, ("$owner", who.Id));
        return Results.Ok(new { tapes });
    }

    /// <summary>One break-in, as the owner gets to see it. It never says who it was.</summary>
    IResult Tapes(HttpRequest request, long id)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        var found = _database.Run("UPDATE robberies SET seen = 1 WHERE id = $id AND owner = $owner RETURNING hour, outcome, house, log, stolen, tapes", command =>
        {
            using var row = command.ExecuteReader();
            return !row.Read() ? null : new
            {
                hour = row.GetFloat(0), outcome = row.GetString(1), house = row.GetString(2), log = row.GetString(3), stolen = row.GetString(4), tapes = Unsqueeze((byte[])row.GetValue(5)),
            };
        }, ("$id", id), ("$owner", who.Id));
        if (found != null) Terminal.Say("TAPE", $"{Terminal.Name(who)} is watching tape {id}");
        return found == null ? Results.BadRequest("There's no such tape.") : Results.Ok(found);
    }

    static byte[] Squeeze(string text)
    {
        using var bytes = new MemoryStream();
        using (var zip = new GZipStream(bytes, CompressionLevel.Optimal)) zip.Write(Encoding.UTF8.GetBytes(text));
        return bytes.ToArray();
    }

    static string Unsqueeze(byte[] bytes)
    {
        using var zip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        return new StreamReader(zip, Encoding.UTF8).ReadToEnd();
    }

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            for (int tick = 1; await timer.WaitForNextTickAsync(stopping); tick++)
            {
                _walkers.Tidy();
                // Once a minute, so a quiet window still shows it's alive.
                if (tick % 12 == 0)
                    Terminal.Say("SYS", $"pulse  up {Terminal.Uptime:d\\.hh\\:mm\\:ss}  at home {_home.Keys.Count(IsHome)}  on the street {_walkers.CountOut}  break-ins {_jobs.Values.Count(j => !j.Ended)}  " +
                        $"memory {GC.GetTotalMemory(false) / 1_000_000} MB  town clock {TownClock.Show(TownClock.HourAt(DateTime.UtcNow))}", Shade.Chatter);
                foreach (var job in _jobs.Values)
                {
                    if (!job.Ended && DateTime.UtcNow - job.Heard > GoneQuiet) Terminal.Say("HEIST", $"lot {job.Lot}  {job.RobberName}'s game went quiet", Shade.Warn);
                    if (DateTime.UtcNow - job.Heard > GoneQuiet || DateTime.UtcNow - job.Started > Longest) Abandon(job);
                    // Kept a little after it's over, in case the last answer got lost.
                    if (job.Ended && DateTime.UtcNow - job.Heard > GoneQuiet) _jobs.TryRemove(job.Id, out _);
                }
            }
        }
        catch (OperationCanceledException)
        {
            foreach (var job in _jobs.Values) Abandon(job, theirDoing: false);
        }
    }
}
