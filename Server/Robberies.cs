using System.Collections.Concurrent;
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
        public long? Owner;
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
    readonly ILogger<Robberies> _log;
    readonly ConcurrentDictionary<string, Job> _jobs = new();
    readonly ConcurrentDictionary<long, DateTime> _home = new();
    readonly Lock _starting = new();

    public Robberies(Database database, Accounts accounts, Houses houses, ILogger<Robberies> log)
    {
        (_database, _accounts, _houses, _log) = (database, accounts, houses, log);
        houses.IsBeingRobbed = IsBeingRobbed;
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
            bool burglar = IsBeingRobbed(who.Id);
            if (given.Home && !burglar) _home[who.Id] = DateTime.UtcNow;
            else _home.TryRemove(who.Id, out _);
            return Results.Ok(new { burglar, robbed = _houses.Find(who).Robbed });
        }
    }

    IResult Rob(HttpRequest request, int lot)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (lot is < 0 or > 10_000) return Results.BadRequest("There's nothing there to rob.");
        Drop(who.Id);
        lock (_starting)
        {
            _home.TryRemove(who.Id, out _); // nobody's in two places at once
            var row = _houses.OnLot(lot);
            if (row?.Account == who.Id) return Results.BadRequest("That's your own house.");
            if (row is { Live: null }) return Results.BadRequest("There's nothing there to rob.");
            if (row != null && IsHome(row.Account)) return Results.BadRequest("Someone's home.");
            if (row != null && IsBeingRobbed(row.Account)) return Results.BadRequest("Someone else is already in there.");
            return Begin(who.Id, row?.Account, lot, row?.Live ?? HouseFile.Write(StandIns.For(lot)), false);
        }
    }

    IResult Prove(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        Drop(who.Id);
        if (_houses.Find(who) is not { House: { } text } row) return Results.BadRequest("You don't have a house yet.");
        if (HouseRules.Problems(HouseFile.Read(text)) is { Count: > 0 } problems) return Results.BadRequest(problems[0]);
        return Begin(who.Id, null, row.Lot, text, true);
    }

    IResult Begin(long robber, long? owner, int lot, string house, bool proving)
    {
        float hour = TownClock.HourAt(DateTime.UtcNow);
        var job = new Job { Id = Accounts.NewSecret(), Robber = robber, Owner = owner, Lot = lot, House = house, Hour = hour, Referee = new Referee(HouseFile.Read(house), proving, hour) };
        _jobs[job.Id] = job;
        if (!proving) _log.LogInformation("Account {Robber} is robbing lot {Lot}", robber, lot);
        return Results.Ok(new { job.Id, hour, house = job.Referee.HouseForBurglar() });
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
            job.Reply = job.Referee.Hear(text, left);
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

    void Abandon(Job job)
    {
        lock (job)
        {
            if (job.Ended) return;
            job.Referee.Abandon();
            End(job);
        }
    }

    void End(Job job)
    {
        job.Ended = true;
        var result = job.Referee.Job;
        if (job.Referee.Refusals > 0) _log.LogWarning("Account {Robber} reported {Count} impossible things on lot {Lot}", job.Robber, job.Referee.Refusals, job.Lot);
        if (result.Proving)
        {
            if (result.Outcome == Outcome.Proved) _houses.GoLive(job.Robber, job.House);
            return;
        }
        var stolen = result.Stolen.Where(l => l.Id != Catalog.EmptySlot).ToList();
        _log.LogInformation("Account {Robber} {Outcome} on lot {Lot} with ${Value}", job.Robber, result.Outcome, job.Lot, stolen.Sum(l => l.Value));
        if (job.Owner is not { } owner) return;

        _houses.Lose(owner, stolen);
        // The reports are the complete recording: run them past a Referee again and the same thing happens.
        _database.Run("""
            INSERT INTO robberies (owner, robber, at, hour, outcome, house, log, stolen, tapes, reports)
            VALUES ($owner, $robber, $at, $hour, $outcome, $house, $log, $stolen, $tapes, $reports)
            """, c => c.ExecuteNonQuery(),
            ("$owner", owner), ("$robber", job.Robber), ("$at", new DateTimeOffset(job.Started).ToUnixTimeSeconds()), ("$hour", job.Hour),
            ("$outcome", result.Outcome.ToString()), ("$house", job.House),
            ("$log", string.Join("\n", result.Log.Select(l => FormattableString.Invariant($"{l.Time:0.##} {l.Text}")))),
            ("$stolen", string.Join("\n", stolen.Select(l => $"{l.Value} {l.Name}"))), ("$tapes", Squeeze(Tape.Write(job.Referee.Tapes))), ("$reports", Squeeze(job.Reports.ToString())));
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
            while (await timer.WaitForNextTickAsync(stopping))
                foreach (var job in _jobs.Values)
                {
                    if (DateTime.UtcNow - job.Heard > GoneQuiet || DateTime.UtcNow - job.Started > Longest) Abandon(job);
                    // Kept a little after it's over, in case the last answer got lost.
                    if (job.Ended && DateTime.UtcNow - job.Heard > GoneQuiet) _jobs.TryRemove(job.Id, out _);
                }
        }
        catch (OperationCanceledException)
        {
            foreach (var job in _jobs.Values) Abandon(job);
        }
    }
}
