using Microsoft.Data.Sqlite;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

public sealed class Database
{
    readonly string _connection;

    /// <summary>Held by anything that changes somebody's house or money, because the two go together.</summary>
    public readonly Lock Changing = new();

    public Database(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _connection = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true }.ToString();
        Run("""
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS accounts (
                id INTEGER PRIMARY KEY AUTOINCREMENT, provider TEXT NOT NULL, subject TEXT NOT NULL,
                name TEXT NOT NULL, created INTEGER NOT NULL, UNIQUE (provider, subject));
            CREATE TABLE IF NOT EXISTS sessions (
                token TEXT PRIMARY KEY, account INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, expires INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS houses (
                account INTEGER PRIMARY KEY REFERENCES accounts (id) ON DELETE CASCADE, lot INTEGER NOT NULL UNIQUE, house TEXT, live TEXT);
            CREATE TABLE IF NOT EXISTS robberies (
                id INTEGER PRIMARY KEY AUTOINCREMENT, owner INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, robber INTEGER NOT NULL,
                at INTEGER NOT NULL, hour REAL NOT NULL, outcome TEXT NOT NULL, house TEXT NOT NULL, log TEXT NOT NULL, stolen TEXT NOT NULL,
                tapes BLOB NOT NULL, reports BLOB NOT NULL, seen INTEGER NOT NULL DEFAULT 0);
            CREATE INDEX IF NOT EXISTS robberies_by_owner ON robberies (owner, id);
            -- What's painted on every wall. Lot -1 is the storage lot, and owner is null anywhere nobody owns. (0.8.10)
            CREATE TABLE IF NOT EXISTS graffiti (
                id INTEGER PRIMARY KEY AUTOINCREMENT, lot INTEGER NOT NULL, piece INTEGER NOT NULL, x REAL NOT NULL, y REAL NOT NULL, z REAL NOT NULL, yaw REAL NOT NULL, scale REAL NOT NULL,
                inside INTEGER NOT NULL, account INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, owner INTEGER REFERENCES accounts (id) ON DELETE CASCADE,
                at INTEGER NOT NULL, face INTEGER NOT NULL DEFAULT 0, gone INTEGER NOT NULL DEFAULT 0);
            """, c => c.ExecuteNonQuery());

        // Added after the first houses were saved.
        if (Run("SELECT COUNT(*) FROM pragma_table_info('houses') WHERE name = 'robbed'", c => (long)c.ExecuteScalar()!) == 0)
            Run("ALTER TABLE houses ADD COLUMN robbed INTEGER NOT NULL DEFAULT 0", c => c.ExecuteNonQuery());
        // Google doesn't say what to call anybody, so they're given a name until they pick one.
        if (Run("SELECT COUNT(*) FROM pragma_table_info('accounts') WHERE name = 'unnamed'", c => (long)c.ExecuteScalar()!) == 0)
            Run("""
                ALTER TABLE accounts ADD COLUMN unnamed INTEGER NOT NULL DEFAULT 0;
                UPDATE accounts SET unnamed = 1 WHERE provider = 'google' AND name GLOB 'Neighbor [0-9][0-9][0-9][0-9]';
                """, c => c.ExecuteNonQuery());
        // The crew's name, when it was a crew's job, for the news. (Crews)
        if (Run("SELECT COUNT(*) FROM pragma_table_info('robberies') WHERE name = 'crew'", c => (long)c.ExecuteScalar()!) == 0)
            Run("ALTER TABLE robberies ADD COLUMN crew TEXT NOT NULL DEFAULT ''", c => c.ExecuteNonQuery());
        // What they wear, or empty until they pick.
        foreach (string column in new[] { "home_outfit", "job_outfit", "van", "voice" })
            if (Run($"SELECT COUNT(*) FROM pragma_table_info('accounts') WHERE name = '{column}'", c => (long)c.ExecuteScalar()!) == 0)
                Run($"ALTER TABLE accounts ADD COLUMN {column} TEXT NOT NULL DEFAULT ''", c => c.ExecuteNonQuery());
        // Banned by whoever runs the place, or given premium by them. Buying it is something else, so taking a gift back can't undo that.
        foreach (string column in new[] { "banned", "gifted" })
            if (Run($"SELECT COUNT(*) FROM pragma_table_info('accounts') WHERE name = '{column}'", c => (long)c.ExecuteScalar()!) == 0)
                Run($"ALTER TABLE accounts ADD COLUMN {column} INTEGER NOT NULL DEFAULT 0", c => c.ExecuteNonQuery());
        // The itch.io account that bought premium for this one, or empty.
        if (Run("SELECT COUNT(*) FROM pragma_table_info('accounts') WHERE name = 'itch'", c => (long)c.ExecuteScalar()!) == 0)
            Run("ALTER TABLE accounts ADD COLUMN itch TEXT NOT NULL DEFAULT ''", c => c.ExecuteNonQuery());
        // Whether the alarm panel was left on home.
        if (Run("SELECT COUNT(*) FROM pragma_table_info('houses') WHERE name = 'disarmed'", c => (long)c.ExecuteScalar()!) == 0)
            Run("ALTER TABLE houses ADD COLUMN disarmed INTEGER NOT NULL DEFAULT 0", c => c.ExecuteNonQuery());
        if (Run("SELECT COUNT(*) FROM sqlite_master WHERE name = 'money'", c => (long)c.ExecuteScalar()!) == 0) StartOver(path);

        // The day a house last started going without a robbery, or 0 if it never went live.
        if (Run("SELECT COUNT(*) FROM pragma_table_info('money') WHERE name = 'clean_day'", c => (long)c.ExecuteScalar()!) == 0)
            Run("""
                ALTER TABLE money ADD COLUMN clean_day INTEGER NOT NULL DEFAULT 0;
                UPDATE money SET clean_day = $today WHERE account IN (SELECT account FROM houses WHERE live IS NOT NULL);
                """, c => c.ExecuteNonQuery(), ("$today", Today));

        // Stolen goods that haven't been unloaded yet.
        if (Run("SELECT COUNT(*) FROM pragma_table_info('money') WHERE name = 'van'", c => (long)c.ExecuteScalar()!) == 0)
            Run("ALTER TABLE money ADD COLUMN van TEXT NOT NULL DEFAULT ''", c => c.ExecuteNonQuery());

        // Tools, at the storage unit and on the way to a job.
        foreach (string column in new[] { "bench", "belt" })
            if (Run($"SELECT COUNT(*) FROM pragma_table_info('money') WHERE name = '{column}'", c => (long)c.ExecuteScalar()!) == 0)
                Run($"ALTER TABLE money ADD COLUMN {column} TEXT NOT NULL DEFAULT ''", c => c.ExecuteNonQuery());

        // Which of their valuables were paid for. Nobody knows about the ones from before this.
        if (Run("SELECT COUNT(*) FROM pragma_table_info('money') WHERE name = 'bought'", c => (long)c.ExecuteScalar()!) == 0)
            Run("ALTER TABLE money ADD COLUMN bought TEXT NOT NULL DEFAULT '?'", c => c.ExecuteNonQuery());

        // How long a new player is insured for, and how much of their starting cash is left. Nobody from before this is.
        // Whether they've had what they took on the practice job. Whether they own a drone, a uniform, pearl paint, and a tool rack, the price on a burglar's head, and how a house's last bad night is going: what it was worth before, what's gone, and since when.
        foreach (string column in new[] { "bounty", "hit_worth", "hit_lost", "hit_at", "taped_until", "drone", "disguise", "insured_until", "fresh", "change", "police_deaf", "busts", "bust_days", "insured_warned", "pearl", "rack", "first_haul" })
            if (Run($"SELECT COUNT(*) FROM pragma_table_info('money') WHERE name = '{column}'", c => (long)c.ExecuteScalar()!) == 0)
                Run($"ALTER TABLE money ADD COLUMN {column} INTEGER NOT NULL DEFAULT 0", c => c.ExecuteNonQuery());
        // Who's on which card at whose house, and what each break-in gave away. A card of 0 is nobody knows, and -1 hasn't been worked out yet.
        Run("""
            CREATE TABLE IF NOT EXISTS cards (
                owner INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, number INTEGER NOT NULL, robber INTEGER NOT NULL,
                name TEXT NOT NULL DEFAULT '', PRIMARY KEY (owner, number), UNIQUE (owner, robber));
            CREATE TABLE IF NOT EXISTS marks (
                id INTEGER PRIMARY KEY AUTOINCREMENT, item TEXT NOT NULL, victim INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
                holder INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE);
            CREATE INDEX IF NOT EXISTS marks_by_holder ON marks (holder);
            """, c => c.ExecuteNonQuery());
        foreach (string column in new[] { "card INTEGER NOT NULL DEFAULT -1", "met INTEGER NOT NULL DEFAULT 0", "tools TEXT NOT NULL DEFAULT ''", "entry TEXT NOT NULL DEFAULT ''", "label TEXT NOT NULL DEFAULT ''", "binned INTEGER NOT NULL DEFAULT 0", "outfit TEXT NOT NULL DEFAULT ''", "kept INTEGER NOT NULL DEFAULT 0", "incident INTEGER NOT NULL DEFAULT 0", "face INTEGER NOT NULL DEFAULT 0" })
            if (Run($"SELECT COUNT(*) FROM pragma_table_info('robberies') WHERE name = '{column.Split(' ')[0]}'", c => (long)c.ExecuteScalar()!) == 0)
                Run($"ALTER TABLE robberies ADD COLUMN {column}", c => c.ExecuteNonQuery());
        // Getting even: when the owner last did. Only a face seen since then marks the burglar's house again. (0.8)
        if (Run("SELECT COUNT(*) FROM pragma_table_info('cards') WHERE name = 'evened'", c => (long)c.ExecuteScalar()!) == 0)
            Run("ALTER TABLE cards ADD COLUMN evened INTEGER NOT NULL DEFAULT 0", c => c.ExecuteNonQuery());
        // Everyone starts with a phone. Whoever was here before that gets theirs now, once.
        if (Run("PRAGMA user_version", c => (long)c.ExecuteScalar()!) < 1)
            Run($"""
                BEGIN;
                UPDATE money SET storage = storage || CASE WHEN storage = '' THEN '' ELSE ',' END || '{Catalog.Phone} 1',
                    news = news || CASE WHEN news = '' THEN '' ELSE '    ' END || 'There''s a free phone in your storage unit. Hang it up in build mode.'
                    WHERE storage NOT LIKE '%{Catalog.Phone} %' AND account NOT IN (SELECT account FROM houses WHERE house LIKE '%item {Catalog.Phone} %');
                PRAGMA user_version = 1;
                COMMIT;
                """, c => c.ExecuteNonQuery());
        Run("CREATE TABLE IF NOT EXISTS locked_out (account INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, lot INTEGER NOT NULL, day INTEGER NOT NULL, PRIMARY KEY (account, lot))",
            c => c.ExecuteNonQuery());
        // The time as well as the day, since our own houses open again sooner.
        foreach (string table in new[] { "locked_out", "cleaned_out" })
            if (Run($"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = 'at'", c => (long)c.ExecuteScalar()!) == 0)
                Run($"ALTER TABLE {table} ADD COLUMN at INTEGER NOT NULL DEFAULT 0", c => c.ExecuteNonQuery());
        // What they dropped, and whether they've had their one trip back for it.
        foreach (string column in new[] { "tools TEXT NOT NULL DEFAULT ''", "back INTEGER NOT NULL DEFAULT 0" })
            if (Run($"SELECT COUNT(*) FROM pragma_table_info('locked_out') WHERE name = '{column.Split(' ')[0]}'", c => (long)c.ExecuteScalar()!) == 0)
                Run($"ALTER TABLE locked_out ADD COLUMN {column}", c => c.ExecuteNonQuery());

        // Our own burglars: when each house is next due a visit, how many there have been since anybody was home, and what they've got.
        Run("""
            CREATE TABLE IF NOT EXISTS visits (account INTEGER PRIMARY KEY REFERENCES accounts (id) ON DELETE CASCADE, next INTEGER NOT NULL, waiting INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS hoards (
                id INTEGER PRIMARY KEY AUTOINCREMENT, crook INTEGER NOT NULL, item TEXT NOT NULL, victim INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, at INTEGER NOT NULL);
            """, c => c.ExecuteNonQuery());
        Run("CREATE TABLE IF NOT EXISTS hideouts (crook INTEGER PRIMARY KEY, lot INTEGER NOT NULL UNIQUE)", c => c.ExecuteNonQuery());
        // The last few shop robberies, for the news. Nothing on them says who it was.
        Run("CREATE TABLE IF NOT EXISTS news_tapes (id INTEGER PRIMARY KEY, at INTEGER NOT NULL, hour REAL NOT NULL, shop TEXT NOT NULL, outcome TEXT NOT NULL, house TEXT NOT NULL, tapes BLOB NOT NULL, outfit TEXT NOT NULL)",
            c => c.ExecuteNonQuery());
        // Which traps each of them knows about, in each house.
        Run("CREATE TABLE IF NOT EXISTS lessons (account INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, crook INTEGER NOT NULL, x INTEGER NOT NULL, z INTEGER NOT NULL, y INTEGER NOT NULL, PRIMARY KEY (account, crook, x, z, y))",
            c => c.ExecuteNonQuery());

        // Shops that belong to somebody. Takings is what was in there when it was last counted, in seconds since 1970.
        Run("""
            CREATE TABLE IF NOT EXISTS shops (
                lot INTEGER PRIMARY KEY, account INTEGER NOT NULL UNIQUE REFERENCES accounts (id) ON DELETE CASCADE, house TEXT NOT NULL, live TEXT NOT NULL,
                takings REAL NOT NULL DEFAULT 0, counted INTEGER NOT NULL);
            """, c => c.ExecuteNonQuery());
        // Then people could open their own as well as buying one. Kind is what sort it is, or nothing if it's the one the bank had on that lot.
        if (Run("SELECT COUNT(*) FROM pragma_table_info('shops') WHERE name = 'kind'", c => (long)c.ExecuteScalar()!) == 0)
            Run("""
                BEGIN;
                ALTER TABLE shops RENAME TO shops_before;
                CREATE TABLE shops (
                    lot INTEGER PRIMARY KEY, account INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, house TEXT NOT NULL, live TEXT,
                    takings REAL NOT NULL DEFAULT 0, counted INTEGER NOT NULL, kind TEXT NOT NULL DEFAULT '', robbed INTEGER NOT NULL DEFAULT 0);
                INSERT INTO shops (lot, account, house, live, takings, counted) SELECT lot, account, house, live, takings, counted FROM shops_before;
                DROP TABLE shops_before;
                CREATE UNIQUE INDEX shops_each ON shops (account, kind = '');
                COMMIT;
                """, c => c.ExecuteNonQuery());
        // How often the owner's saved it, and which copy of the game did last, so an old copy on another PC can't be saved over a newer one.
        foreach (string table in new[] { "houses", "shops" })
            if (Run($"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = 'version'", c => (long)c.ExecuteScalar()!) == 0)
                Run($"BEGIN; ALTER TABLE {table} ADD COLUMN version INTEGER NOT NULL DEFAULT 0; ALTER TABLE {table} ADD COLUMN writer TEXT NOT NULL DEFAULT ''; COMMIT;", c => c.ExecuteNonQuery());
    }

    /// <summary>
    /// The day money came in, everyone started again from an empty lot. The houses from before are in a copy
    /// beside the database. Counting it as a robbery is what makes games that are still open look again.
    /// </summary>
    void StartOver(string path)
    {
        if (Run("SELECT COUNT(*) FROM houses WHERE house IS NOT NULL", c => (long)c.ExecuteScalar()!) > 0)
            Run("VACUUM INTO $copy", c => c.ExecuteNonQuery(), ("$copy", Path.ChangeExtension(Path.GetFullPath(path), $"before-money-{DateTime.Now:yyyy-MM-dd-HHmmss}.db")));
        Run("""
            BEGIN;
            UPDATE houses SET house = NULL, live = NULL, robbed = robbed + 1;
            CREATE TABLE money (
                account INTEGER PRIMARY KEY REFERENCES accounts (id) ON DELETE CASCADE, vault INTEGER NOT NULL, bank INTEGER NOT NULL,
                debt INTEGER NOT NULL, debt_day INTEGER NOT NULL, pay_day INTEGER NOT NULL, shift_day INTEGER NOT NULL, shifts INTEGER NOT NULL,
                storage TEXT NOT NULL, news TEXT NOT NULL);
            CREATE TABLE cleaned_out (account INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, lot INTEGER NOT NULL, day INTEGER NOT NULL, PRIMARY KEY (account, lot));
            COMMIT;
            """, c => c.ExecuteNonQuery());
    }

    /// <summary>Which day it is here, for anything that happens once a day.</summary>
    public static int Today => (int)(DateTime.Now.Date - DateTime.UnixEpoch).TotalDays;

    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    // What's been asked since the last time anything was written. SQLite says when that was, whoever wrote it, so nobody has to remember to say.
    readonly Lock _remembering = new();
    SqliteCommand? _version;
    long _asOf = -1;
    Dictionary<object, object?> _remembered = [];
    const int MostRemembered = 20_000; // or made-up sign-ins could fill it

    /// <summary>
    /// The answer from last time, if nothing in the database has changed since, and otherwise a new one. Whoever gets it mustn't change it,
    /// and it can't depend on anything that isn't in the database, like the time.
    /// </summary>
    public T Remember<T>(object question, Func<T> ask)
    {
        Dictionary<object, object?> now;
        lock (_remembering)
        {
            if (_version == null)
            {
                var watching = new SqliteConnection(_connection);
                watching.Open();
                _version = watching.CreateCommand();
                _version.CommandText = "PRAGMA data_version"; // goes up when any other connection writes, and this one never does
            }
            long version = (long)_version.ExecuteScalar()!;
            if (version != _asOf || _remembered.Count > MostRemembered) (_asOf, _remembered) = (version, []);
            now = _remembered;
            if (now.TryGetValue(question, out object? known)) return (T)known!;
        }
        // Read after the version was, so at worst it's newer than it says and gets asked again.
        var answer = ask();
        lock (_remembering) now[question] = answer;
        return answer;
    }

    public T Run<T>(string sql, Func<SqliteCommand, T> use, params (string, object)[] values)
    {
        using var connection = new SqliteConnection(_connection);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value);
        return use(command);
    }
}
