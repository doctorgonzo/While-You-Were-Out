using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Copies of the database, in a backups folder beside it: one a day, and one before a new version of the server first
/// opens it. A copy only counts once all of it has been read back. Starting the server with
/// --restore puts one back.
/// </summary>
public sealed partial class Backups(Database database, string path, string? alsoTo) : BackgroundService
{
    const int Days = 14, Months = 12, Upgrades = 10;

    static string FolderFor(string path) => Path.Combine(Path.GetDirectoryName(path)!, "backups");

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
        {
            var next = TimeSpan.FromMinutes(5);
            string name = $"daily-{DateTime.Now:yyyy-MM-dd}.db";
            if (!File.Exists(Path.Combine(FolderFor(path), name)) || alsoTo != null && !File.Exists(Path.Combine(alsoTo, name)))
            {
                try
                {
                    await Task.Run(() => Daily(name), stopping);
                }
                catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
                {
                    Terminal.Say("ERROR", $"backups     today's didn't work: {e.Message} It'll try again in an hour", Shade.Fail);
                    Reports.Own("A backup didn't work", e);
                    next = TimeSpan.FromHours(1);
                }
            }
            try
            {
                await Task.Delay(next, stopping);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    void Daily(string name)
    {
        string folder = FolderFor(path), file = Path.Combine(folder, name);
        if (!File.Exists(file))
        {
            Directory.CreateDirectory(folder);
            string part = file + ".part";
            File.Delete(part);
            database.Run("VACUUM INTO $copy", c => c.ExecuteNonQuery(), ("$copy", part));
            string holds = Check(part);
            File.Move(part, file);
            Terminal.Say("SYS", $"backups     today's is done and checked: {holds}, {Terminal.Size(new FileInfo(file).Length)}");
        }
        Prune(folder);
        if (alsoTo == null) return;
        Directory.CreateDirectory(alsoTo);
        string there = Path.Combine(alsoTo, name);
        File.Copy(file, there + ".part", true);
        Check(there + ".part");
        File.Move(there + ".part", there, true);
        Prune(alsoTo);
        Terminal.Say("SYS", "backups     and there's a second copy in the backupTo folder");
    }

    /// <summary>Before a server that isn't the one from last time changes anything about how the database is laid out.</summary>
    public static void BeforeUpgrade(string path)
    {
        string folder = FolderFor(path), stamp = Path.Combine(folder, "last-server.txt"), mine = typeof(Backups).Assembly.ManifestModule.ModuleVersionId.ToString();
        if (File.Exists(stamp) && File.ReadAllText(stamp).Trim() == mine) return;
        Directory.CreateDirectory(folder);
        if (File.Exists(path))
        {
            string file = Path.Combine(folder, $"before-update-{DateTime.Now:yyyy-MM-dd-HHmmss}.db");
            Copy(path, file + ".part");
            string holds = Check(file + ".part");
            File.Move(file + ".part", file, true);
            Terminal.Say("SYS", $"backups     this server is new here, so it kept a copy first: {holds}");
            Prune(folder);
        }
        File.WriteAllText(stamp, mine);
    }

    static void Copy(string from, string to)
    {
        File.Delete(to);
        using var connection = Open(from, SqliteOpenMode.ReadWrite);
        Ask(connection, "VACUUM INTO $copy", c => c.ExecuteNonQuery(), ("$copy", to));
    }

    static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    static T Ask<T>(SqliteConnection connection, string sql, Func<SqliteCommand, T> use, params (string, object)[] values)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value);
        return use(command);
    }

    /// <summary>
    /// Reads all of a copy, the way the server would. Says what's in it, or throws if it's damaged. One bad house isn't
    /// damage: a copy of everybody else's is worth keeping, so that's only said, and reported.
    /// </summary>
    static string Check(string file)
    {
        using var copy = Open(file, SqliteOpenMode.ReadOnly);
        if (Ask(copy, "PRAGMA integrity_check", c => c.ExecuteScalar() as string) is not "ok") throw new InvalidDataException("The copy is damaged.");
        int houses = 0, bad = 0;
        foreach (string table in new[] { "houses", "shops" })
        {
            if (Ask(copy, $"SELECT COUNT(*) FROM sqlite_master WHERE name = '{table}'", c => (long)c.ExecuteScalar()!) == 0) continue;
            using var command = copy.CreateCommand();
            command.CommandText = $"SELECT house, live FROM {table}";
            using var row = command.ExecuteReader();
            while (row.Read())
            {
                for (int i = 0; i < 2; i++)
                {
                    if (row.IsDBNull(i)) continue;
                    try
                    {
                        HouseFile.Read(row.GetString(i));
                    }
                    catch (Exception e) when (e is FormatException or OverflowException or ArgumentException)
                    {
                        bad++;
                        Reports.Own("A house in a backup couldn't be read", e);
                    }
                }
                if (!row.IsDBNull(0)) houses++;
            }
        }
        return $"{Ask(copy, "SELECT COUNT(*) FROM accounts", c => (long)c.ExecuteScalar()!)} accounts, {houses} houses and shops{(bad > 0 ? $", AND {bad} HOUSE FILES IN IT CAN'T BE READ" : "")}";
    }

    [GeneratedRegex(@"\Adaily-(\d{4}-\d{2})-\d{2}\.db\z")]
    private static partial Regex IsDaily();

    [GeneratedRegex(@"\Abefore-update-\d{4}-\d{2}-\d{2}-\d{6}\.db\z")]
    private static partial Regex IsUpgrade();

    /// <summary>Keeps two weeks of days, the first of each month for a year, and the last few from before an update. It only touches its own files.</summary>
    static void Prune(string folder)
    {
        var all = Directory.GetFiles(folder, "*.db").Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal).ToList();
        var daily = all.Where(f => IsDaily().IsMatch(f)).ToList();
        var keep = daily.TakeLast(Days).Concat(daily.GroupBy(f => IsDaily().Match(f).Groups[1].Value).Select(m => m.First()).TakeLast(Months)).ToHashSet();
        foreach (string file in daily.Where(f => !keep.Contains(f)).Concat(all.Where(f => IsUpgrade().IsMatch(f)).SkipLast(Upgrades))) File.Delete(Path.Combine(folder, file));
    }

    /// <summary>One line about the newest one, for when the server starts.</summary>
    public static string Newest(string path)
    {
        string folder = FolderFor(path);
        var newest = Directory.Exists(folder) ? new DirectoryInfo(folder).GetFiles("*.db").MaxBy(f => f.LastWriteTime) : null;
        return newest == null ? "none yet. The first one's about to be made" : $"one a day in {folder}, the newest from {newest.LastWriteTime:yyyy-MM-dd HH:mm}";
    }

    /// <summary>Puts a backup back in place of the database, which is kept beside the others. Returns what to say, and whether it worked.</summary>
    public static (string said, bool ok) Restore(string path, string which)
    {
        string folder = FolderFor(path);
        var all = Directory.Exists(folder) ? new DirectoryInfo(folder).GetFiles("*.db").OrderBy(f => f.LastWriteTime).ToList() : [];
        string list = all.Count == 0 ? $"There are no backups in {folder}."
            : $"These are the ones there are, in {folder}:\n" + string.Join("\n", all.Select(f => $"  {f.Name,-38} {f.LastWriteTime:yyyy-MM-dd HH:mm}  {Terminal.Size(f.Length)}"));
        if (which == "list") return (list + "\nTo put one back, use its name, or \"newest\", in place of \"list\".", true);
        // Not counting what was replaced last time, or asking twice would undo it.
        string? from = which == "newest" ? all.AsEnumerable().Reverse().FirstOrDefault(f => !f.Name.StartsWith("replaced-") && IsGood(f.FullName))?.FullName : all.FirstOrDefault(f => f.Name == which || f.Name == which + ".db")?.FullName;
        if (from == null) return ((which == "newest" ? "" : $"There's no backup called {which}. ") + list, false);
        try
        {
            // Held until it's back, so a server can't start halfway through.
            using var claim = Claim(path, TimeSpan.Zero);
            if (claim == null || IsOpen(path)) return ("The server's still running. Stop it first, then try again. Nothing was changed.", false);
            string holds = Check(from), kept = "";
            if (File.Exists(path))
            {
                string aside = Path.Combine(folder, $"replaced-{DateTime.Now:yyyy-MM-dd-HHmmss}.db");
                try
                {
                    Copy(path, aside);
                }
                catch (SqliteException)
                {
                    File.Copy(path, aside, true); // too damaged to copy properly, which is probably why they're here
                }
                kept = $" What was there before is now {Path.GetFileName(aside)}, in the same folder.";
            }
            string fresh = path + ".new";
            File.Copy(from, fresh, true);
            using (var copy = Open(fresh, SqliteOpenMode.ReadWrite))
                foreach (string table in new[] { "houses", "shops" })
                    // Counting it as a robbery is what makes games that are still open look again, and not save over it.
                    if (Ask(copy, $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = 'robbed'", c => (long)c.ExecuteScalar()!) > 0)
                        Ask(copy, $"UPDATE {table} SET robbed = robbed + 1", c => c.ExecuteNonQuery());
            File.Delete(path + "-wal"); // they'd be played back over it
            File.Delete(path + "-shm");
            File.Move(fresh, path, true);
            return ($"Put {Path.GetFileName(from)} back: {holds}.{kept}\nStart the server as usual.", true);
        }
        catch (Exception e) when (e is IOException or SqliteException or UnauthorizedAccessException or InvalidDataException)
        {
            return ($"That didn't work: {e.Message}", false);
        }
    }

    static bool IsGood(string file)
    {
        try
        {
            Check(file);
            return true;
        }
        catch (Exception e) when (e is SqliteException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Takes the database for one program, until this is disposed or the program ends, however it ends. Null if another has it.
    /// It's a file of its own because the database's can't answer that: SQLite lets go of it when nobody's playing, and on a Mac
    /// or Linux it can be opened no matter who else has it. The file stays behind afterwards, and means nothing by itself.
    /// </summary>
    public static FileStream? Claim(string path, TimeSpan patience)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        for (var began = DateTime.UtcNow; ; Thread.Sleep(200))
        {
            try
            {
                return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                if (DateTime.UtcNow - began >= patience) return null;
            }
        }
    }

    /// <summary>For a server from before there was a claim. Only Windows can tell.</summary>
    static bool IsOpen(string path)
    {
        if (!File.Exists(path)) return false;
        try
        {
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return false;
        }
        catch (IOException)
        {
            return true;
        }
    }
}
