using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// A leader who drives off while there's somebody still on the job, and gets arrested on the road. What was in the van is split as cash between
/// whoever was on that job and hasn't been arrested, once it's over. (The user's rule)
/// </summary>
public sealed partial class Money
{
    /// <summary>Filled in by Robberies: whether that break-in's still going, for the crew that had this one in it.</summary>
    public Func<string, long, bool> IsStillOn = (_, _) => false;

    bool _cutsReady;
    volatile bool _owes;

    // Every row is one thing that was in the van. It's ready once whoever was driving has been arrested, and not only the van taken.
    void CutsTables()
    {
        if (_cutsReady) return;
        CrewHaulTable();
        database.Run("""
            CREATE TABLE IF NOT EXISTS crew_owed (id INTEGER PRIMARY KEY, incident TEXT NOT NULL, leader INTEGER NOT NULL, worth INTEGER NOT NULL, shares TEXT NOT NULL, ready INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS crew_arrested (incident TEXT NOT NULL, account INTEGER NOT NULL, PRIMARY KEY (incident, account));
            DELETE FROM crew_owed WHERE ready = 0;
            DELETE FROM crew_arrested WHERE incident NOT IN (SELECT incident FROM crew_owed);
            """, c => c.ExecuteNonQuery()); // a chase doesn't outlast the server, so nobody's going to be arrested for those
        _cutsReady = true;
    }

    /// <summary>Whether anybody might have something coming, so nobody has to ask the database all the time.</summary>
    public bool OwesCrews
    {
        get
        {
            if (_cutsReady) return _owes;
            lock (database.Changing)
            {
                CutsTables(); // there can be some from before a restart
                return _owes = database.Run("SELECT COUNT(*) FROM crew_owed", c => (long)c.ExecuteScalar()!) > 0;
            }
        }
    }

    /// <summary>What's in the van goes down as owed, if there's still somebody on the job it came from. Called with the money held, before the van's emptied.</summary>
    void PutAsideForCrew(long leader)
    {
        _ = OwesCrews;
        var from = database.Run("SELECT DISTINCT incident FROM crew_haul WHERE leader = $leader AND incident <> ''", c =>
        {
            using var row = c.ExecuteReader();
            var all = new List<string>();
            while (row.Read()) all.Add(row.GetString(0));
            return all;
        }, ("$leader", leader));
        foreach (string incident in from.Where(i => IsStillOn(i, leader)))
        {
            database.Run("INSERT INTO crew_owed (incident, leader, worth, shares, ready) SELECT incident, leader, worth, shares, 0 FROM crew_haul WHERE leader = $leader AND incident = $incident",
                c => c.ExecuteNonQuery(), ("$leader", leader), ("$incident", incident));
            _owes = true;
        }
    }

    /// <summary>Whoever was driving has been arrested, so the rest of them get theirs. Or they got away without the van, and the police keep it all.</summary>
    public void DriverStopped(long leader, bool arrested)
    {
        if (!OwesCrews) return;
        lock (database.Changing)
            database.Run(arrested ? "UPDATE crew_owed SET ready = 1 WHERE leader = $leader" : "DELETE FROM crew_owed WHERE leader = $leader AND ready = 0", c => c.ExecuteNonQuery(), ("$leader", leader));
    }

    /// <summary>They've been arrested on a job, so they've no cut of it if it comes to that.</summary>
    public void ArrestedOn(string incident, long who)
    {
        lock (database.Changing)
        {
            CutsTables();
            database.Run("INSERT OR IGNORE INTO crew_arrested VALUES ($incident, $who)", c => c.ExecuteNonQuery(), ("$incident", incident), ("$who", who));
        }
    }

    /// <summary>However else they were arrested, it costs them whatever they had coming. Called with the money held.</summary>
    void LosesCuts(long who)
    {
        if (OwesCrews) database.Run("INSERT OR IGNORE INTO crew_arrested SELECT DISTINCT incident, $who FROM crew_owed", c => c.ExecuteNonQuery(), ("$who", who));
    }

    /// <summary>Everybody who's got something coming from a job that's over gets it. It's off the books before it's paid, so nobody gets it twice.</summary>
    public void PayCrews()
    {
        if (!OwesCrews) return;
        lock (database.Changing)
        {
            var rows = database.Run("SELECT incident, leader, SUM(worth), shares FROM crew_owed WHERE ready = 1 GROUP BY incident, leader, shares", c =>
            {
                using var row = c.ExecuteReader();
                var all = new List<(string incident, long leader, int worth, long[] shares)>();
                while (row.Read()) all.Add((row.GetString(0), row.GetInt64(1), (int)row.GetInt64(2), [.. row.GetString(3).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(long.Parse)]));
                return all;
            });
            foreach (var (incident, leader, worth, shares) in rows)
            {
                if (IsStillOn(incident, leader)) continue;
                var free = shares.Where(m => m != leader && accounts.NameOf(m) != null
                    && database.Run("SELECT COUNT(*) FROM crew_arrested WHERE incident = $incident AND account = $who", c => (long)c.ExecuteScalar()!, ("$incident", incident), ("$who", m)) == 0).ToList();
                database.Run("DELETE FROM crew_owed WHERE ready = 1 AND incident = $incident AND leader = $leader AND shares = $shares", c => c.ExecuteNonQuery(),
                    ("$incident", incident), ("$leader", leader), ("$shares", string.Join(",", shares)));
                int each = free.Count == 0 ? 0 : worth / free.Count; // what doesn't divide stays with the police
                foreach (long who in each > 0 ? free : [])
                {
                    var w = Load(who);
                    w.Purse.Earn(each);
                    w.Tell($"The police got {accounts.NameOf(leader) ?? "your driver"}. Your cut: ${each:n0}.");
                    Save(who, w);
                    _paid.AddOrUpdate(who, 1, (_, n) => n + 1);
                }
                Terminal.Say("CASH", $"{accounts.Logged(leader)} was arrested on the road: ${worth:n0} from the van, split {free.Count} ways");
            }
            _owes = database.Run("SELECT COUNT(*) FROM crew_owed", c => (long)c.ExecuteScalar()!) > 0;
        }
    }
}
