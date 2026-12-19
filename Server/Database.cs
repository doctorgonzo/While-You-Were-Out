using Microsoft.Data.Sqlite;

namespace WhileYouWereOut.Server;

public sealed class Database
{
    readonly string _connection;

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
            """, c => c.ExecuteNonQuery());

        // Added after the first houses were saved.
        if (Run("SELECT COUNT(*) FROM pragma_table_info('houses') WHERE name = 'robbed'", c => (long)c.ExecuteScalar()!) == 0)
            Run("ALTER TABLE houses ADD COLUMN robbed INTEGER NOT NULL DEFAULT 0", c => c.ExecuteNonQuery());
    }

    public static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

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
