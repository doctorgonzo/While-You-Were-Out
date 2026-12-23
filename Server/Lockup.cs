using System.Collections.Concurrent;
using System.Numerics;
using System.Text.RegularExpressions;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Who's locked up at the police station, what they owe, and how much longer they've got. They can pay the whole fine and leave, or sit it
/// out and pay half. It's written down, so neither quitting nor a restart gets anybody out, and the time only counts while they're playing.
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
    }

    const double MostAtOnce = 2; // seconds that count between one thing heard from their game and the next
    static readonly TimeSpan SavedEvery = TimeSpan.FromSeconds(10);

    readonly ConcurrentDictionary<long, Prisoner> _in = new();
    readonly Database _database;
    readonly Accounts _accounts;
    readonly Money _money;
    readonly Walkers _walkers;
    readonly Crews _crews;
    int _count;

    public Lockup(Database database, Accounts accounts, Money money, Walkers walkers, Crews crews)
    {
        (_database, _accounts, _money, _walkers, _crews) = (database, accounts, money, walkers, crews);
        database.Run("""
            CREATE TABLE IF NOT EXISTS lockup (account INTEGER PRIMARY KEY REFERENCES accounts (id) ON DELETE CASCADE,
                fine INTEGER NOT NULL, first INTEGER NOT NULL, cell INTEGER NOT NULL, spot INTEGER NOT NULL, seconds REAL NOT NULL)
            """, c => c.ExecuteNonQuery());
        database.Run("SELECT account, fine, first, cell, spot, seconds FROM lockup", c =>
        {
            using var row = c.ExecuteReader();
            while (row.Read())
                _in[row.GetInt64(0)] = new Prisoner { Fine = (int)row.GetInt64(1), First = row.GetInt64(2) != 0, Cell = (int)row.GetInt64(3), Spot = (int)row.GetInt64(4), Left = row.GetDouble(5), N = ++_count };
            return 0;
        });
        money.Arrest = Arrest;
        walkers.CellOf = Step;
        walkers.IsLockedUp = IsIn;
    }

    public void Map(WebApplication app) => app.MapPost("/station/pay", Pay);

    public bool IsIn(long account) => _in.ContainsKey(account);

    /// <summary>Takes them in. Called with the money held, by whatever's just busted them. Somebody who's in already owes both.</summary>
    void Arrest(long account, int fine, bool first)
    {
        lock (_database.Changing)
        {
            if (_in.TryGetValue(account, out var was)) (fine, first) = (fine + was.Fine, false);
            // The emptiest cell, and a spot in it nobody else has.
            int cell = was?.Cell ?? Enumerable.Range(0, PoliceStation.Cells).MinBy(c => _in.Values.Count(p => p.Cell == c));
            int spot = was?.Spot ?? Enumerable.Range(0, 100).First(s => !_in.Values.Any(p => p.Cell == cell && p.Spot == s));
            var now = new Prisoner { Fine = fine, First = first, Cell = cell, Spot = spot, Left = first ? PoliceStation.FirstSentence : PoliceStation.Sentence, N = Interlocked.Increment(ref _count) };
            _in[account] = now;
            Save(account, now);
        }
        Terminal.Say("HEIST", $"{_accounts.Logged(account)} is locked up, in cell {_in[account].Cell + 1}, over ${fine:n0}", Shade.Loud);
    }

    void Save(long account, Prisoner p)
    {
        p.Saved = DateTime.UtcNow;
        _database.Run("INSERT OR REPLACE INTO lockup (account, fine, first, cell, spot, seconds) VALUES ($account, $fine, $first, $cell, $spot, $seconds)", c => c.ExecuteNonQuery(),
            ("$account", account), ("$fine", p.Fine), ("$first", p.First ? 1 : 0), ("$cell", p.Cell), ("$spot", p.Spot), ("$seconds", p.Left));
    }

    /// <summary>Their game's just been heard from. Lets them out once their time's up. Null if they aren't in, or aren't any more.</summary>
    Walkers.Locked? Step(long account)
    {
        if (!_in.TryGetValue(account, out var p)) return null;
        bool save, bring, over;
        double left;
        lock (p)
        {
            var now = DateTime.UtcNow;
            p.Left -= Math.Clamp((now - p.Heard).TotalSeconds, 0, MostAtOnce);
            p.Heard = now;
            (left, over) = (p.Left, p.Left <= 0);
            bring = !p.VanBrought;
            p.VanBrought = true;
            save = now - p.Saved > SavedEvery;
        }
        if (over)
        {
            LetGo(account, p, PoliceStation.AfterWaiting(p.Fine, p.First));
            return null;
        }
        if (bring)
        {
            _crews.GetOut(account);
            // A crew's van stays with the crew. Anybody else's is out front when they get out.
            if (_walkers.MatesOf(account).Count == 0) _walkers.MoveVan(account, PoliceStation.VanAlong, PoliceStation.VanLeft, PoliceStation.VanYaw);
        }
        if (save)
            lock (_database.Changing)
                if (_in.TryGetValue(account, out var still) && still == p) Save(account, p); // not somebody who's paid since
        return new Walkers.Locked(p.Cell, PoliceStation.InCell(p.Cell, p.Spot), p.Spot, (int)Math.Ceiling(left), p.Fine, PoliceStation.AfterWaiting(p.Fine, p.First), p.First, p.N);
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
        Terminal.Say("HEIST", $"{_accounts.Logged(account)} is out of the station", Shade.Loud);
        return true;
    }

    IResult Pay(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (_in.TryGetValue(who.Id, out var p)) LetGo(who.Id, p, p.Fine);
        return Results.NoContent(); // out already is as good as paid
    }

    /// <summary>For an operator trying it out: in if they're out, and out for nothing if they're in.</summary>
    public string Try(long account, bool first)
    {
        if (_in.TryGetValue(account, out var p)) return LetGo(account, p, null) ? "You're out" : "";
        if (_money.IsOnJob(account)) return "Not in the middle of a job.";
        Arrest(account, Shop.Fine, first);
        return "You're locked up";
    }

    /// <summary>Everything that starts something somewhere else. Their game doesn't offer it from a cell, so this is for one that's been told to.</summary>
    [GeneratedRegex("^/(street/-?[0-9]+/(rob|photo)|walkin|work/start|money|shops/.*|graffiti/(start|done|clean)|phone/call|crew/ride|prove|repair|home/tools|front|hospital)/?$", RegexOptions.IgnoreCase)]
    private static partial Regex Elsewhere();

    public Task Watch(HttpContext context, Func<Task> next)
    {
        if (_in.IsEmpty || !HttpMethods.IsPost(context.Request.Method) || !Elsewhere().IsMatch(context.Request.Path.Value ?? "") || _accounts.WhoIs(context.Request) is not { } who || !IsIn(who.Id)) return next();
        return Results.BadRequest("You're locked up.").ExecuteAsync(context);
    }
}
