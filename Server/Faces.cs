using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>Who the neighbors would know if they saw them again, written down so a restart doesn't make them forget. (docs/plan-people.md, step 4)</summary>
public sealed class Faces
{
    readonly Lock _gate = new(); // over the one thing below. Nothing else is ever asked for while it's held, so it can be asked from anywhere
    readonly Memories _memories = new();
    readonly Database _database;

    public Faces(Database database, IConfiguration settings)
    {
        _database = database;
        if (int.TryParse(settings["rules:memoryPercent"], out int percent)) _memories.Scale = Math.Clamp(percent, 0, 100) / 100f;
        database.Run("CREATE TABLE IF NOT EXISTS faces (lot INTEGER NOT NULL, account INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, saw INTEGER NOT NULL, until INTEGER NOT NULL, PRIMARY KEY (lot, account))", c => c.ExecuteNonQuery());
        ForgetOld();
        database.Run("SELECT lot, account, saw, until FROM faces", c =>
        {
            using var row = c.ExecuteReader();
            while (row.Read()) _memories.Put(row.GetInt32(0), row.GetInt64(1), row.GetBoolean(2), row.GetInt64(3));
            return 0;
        });
    }

    public Knowing Of(int lot, long account)
    {
        lock (_gate) return _memories.Of(lot, account, Database.Now);
    }

    public bool IsKnown(long account)
    {
        lock (_gate) return _memories.IsKnown(account, Database.Now);
    }

    /// <summary>Somebody who lives on a lot got a good look at them. Robbed is if it was their own house. False if they'd have known them anyway.</summary>
    public bool Saw(int lot, long account, bool robbed)
    {
        lock (_gate)
            if (!_memories.See(lot, account, robbed, Database.Now)) return false;
        Write(lot, account);
        return true;
    }

    /// <summary>Two of them have stopped to talk.</summary>
    public int Talk(int one, int other)
    {
        List<(int lot, long account)> news;
        lock (_gate) news = _memories.Talk(one, other, Database.Now);
        foreach (var (lot, account) in news) Write(lot, account);
        return news.Count;
    }

    public void Fade()
    {
        lock (_gate)
            if (!_memories.Fade(Database.Now)) return;
        ForgetOld();
    }

    /// <summary>Their account's gone, and what was written down went with it.</summary>
    public void Forget(long account)
    {
        lock (_gate) _memories.Forget(account);
    }

    void ForgetOld() => _database.Run("DELETE FROM faces WHERE until <= $now", c => c.ExecuteNonQuery(), ("$now", Database.Now));

    void Write(int lot, long account)
    {
        (bool saw, long until) kept;
        lock (_gate) kept = _memories[lot, account];
        // Not for somebody who's deleted their account since.
        _database.Run("INSERT OR REPLACE INTO faces (lot, account, saw, until) SELECT $lot, id, $saw, $until FROM accounts WHERE id = $account", c => c.ExecuteNonQuery(),
            ("$lot", lot), ("$account", account), ("$saw", kept.saw), ("$until", kept.until));
    }
}
