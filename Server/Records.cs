namespace WhileYouWereOut.Server;

/// <summary>How each burglar's done, for their card on the crew board: jobs they got away from with something, how many of those were alone, and times they were busted.</summary>
public sealed class Records(Database database)
{
    bool _ready;
    readonly Dictionary<long, int> _solo = []; // the street asks this all the time

    void Table()
    {
        if (_ready) return;
        bool isNew = database.Run("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'records'", c => (long)c.ExecuteScalar()!) == 0;
        if (isNew)
        {
            // Robbing the town's own houses wasn't written down before this, so older players start with only what's on somebody's tapes.
            database.Run("""
                CREATE TABLE records (account INTEGER PRIMARY KEY REFERENCES accounts (id) ON DELETE CASCADE, jobs INTEGER NOT NULL, solo INTEGER NOT NULL, busted INTEGER NOT NULL);
                INSERT INTO records SELECT robber, SUM(outcome = 'Escaped' AND stolen <> ''), SUM(outcome = 'Escaped' AND stolen <> '' AND crew = ''), SUM(outcome = 'Busted')
                    FROM robberies WHERE robber IN (SELECT id FROM accounts) GROUP BY robber;
                """, c => c.ExecuteNonQuery());
        }
        _ready = true;
    }

    public void GotAway(long account, bool alone) => Add(account, 1, alone ? 1 : 0, 0);
    public void WasBusted(long account) => Add(account, 0, 0, 1);

    /// <summary>They'd got away, until the police caught up with the van.</summary>
    public void DidNotGetAway(long account, bool alone) => Add(account, -1, alone ? -1 : 0, 0);

    void Add(long account, int jobs, int solo, int busted)
    {
        lock (database.Changing)
        {
            Table();
            database.Run("""
                INSERT INTO records (account, jobs, solo, busted) VALUES ($account, $jobs, $solo, $busted)
                ON CONFLICT (account) DO UPDATE SET jobs = jobs + $jobs, solo = solo + $solo, busted = busted + $busted
                """, c => c.ExecuteNonQuery(), ("$account", account), ("$jobs", jobs), ("$solo", solo), ("$busted", busted));
            _solo.Remove(account);
        }
    }

    /// <summary>How many jobs they've got away with alone.</summary>
    public int Solo(long account)
    {
        lock (database.Changing)
        {
            if (!_solo.TryGetValue(account, out int solo)) _solo[account] = solo = Of(account).Solo;
            return solo;
        }
    }

    public (int Jobs, int Solo, int Busted) Of(long account)
    {
        lock (database.Changing)
        {
            Table();
            return database.Run("SELECT jobs, solo, busted FROM records WHERE account = $account", c =>
            {
                using var row = c.ExecuteReader();
                return row.Read() ? ((int)row.GetInt64(0), (int)row.GetInt64(1), (int)row.GetInt64(2)) : default;
            }, ("$account", account));
        }
    }
}
