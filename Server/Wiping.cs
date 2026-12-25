using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace WhileYouWereOut.Server;

/// <summary>
/// Throws out what the privacy policy says doesn't stay: copies of the database more than a year old, and reports about players that were
/// dealt with a while ago. Somebody who's deleted their account is still in the copies from before that, so none of those can be forever.
/// </summary>
public sealed partial class Wiping(Complaints complaints, string path, string? alsoTo) : BackgroundService
{
    /// <summary>Days a copy can be kept, and how many newer daily ones there have to be before an old one goes. The second is for a PC that has the wrong date.</summary>
    public const int Year = 365, Newer = 7;

    [GeneratedRegex(@"\A(?:daily-(\d{4}-\d{2}-\d{2})|(?:before-update|replaced)-(\d{4}-\d{2}-\d{2})-\d{6})\.db(?:\.part)?\z")]
    private static partial Regex IsOurs();

    /// <summary>One somebody made themselves, beside the database: before-0.7.0.db, or game.before-money.db.</summary>
    [GeneratedRegex(@"\A(?:.+\.)?before-.+\.db\z")]
    private static partial Regex IsByHand();

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                await Task.Run(() =>
                {
                    complaints.Tidy();
                    var gone = OldCopies(path, alsoTo, DateTime.Now);
                    if (gone.Count > 0) Terminal.Say("SYS", $"backups     threw out {gone.Count} from more than a year ago: {string.Join(", ", gone)}");
                }, stopping);
            }
            catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException)
            {
                Terminal.Say("WARN", $"backups     couldn't throw out the old ones: {e.Message} It'll try again in an hour", Shade.Warn);
            }
            try
            {
                await Task.Delay(TimeSpan.FromHours(1), stopping);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>Deletes every copy that's more than a year old, and returns their names. Nothing goes without a week of newer ones, and never the database itself.</summary>
    public static List<string> OldCopies(string path, string? alsoTo, DateTime now)
    {
        path = Path.GetFullPath(path);
        string beside = Path.GetDirectoryName(path)!, backups = Path.Combine(beside, "backups");
        var gone = new List<string>();
        foreach (string folder in new[] { backups, alsoTo }.OfType<string>().Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(folder) || !HasNewer(folder, now)) continue;
            foreach (string file in Directory.GetFiles(folder))
                if (!IsIt(file, path) && MadeOn(file) is { } made && IsOld(made, now)) Delete(file, gone);
        }
        // The name doesn't say when somebody made one by hand, so that's when it was last written to. It has to be a copy of ours inside, too.
        if (Directory.Exists(backups) && HasNewer(backups, now))
            foreach (string file in new[] { beside, backups }.SelectMany(Directory.GetFiles))
                if (!IsIt(file, path) && MadeOn(file) == null && IsByHand().IsMatch(Path.GetFileName(file)) && IsOld(File.GetLastWriteTime(file), now) && IsACopy(file)) Delete(file, gone);
        return gone;
    }

    static bool IsIt(string file, string path) => string.Equals(Path.GetFullPath(file), path, StringComparison.OrdinalIgnoreCase);

    static bool IsOld(DateTime made, DateTime now) => (now.Date - made.Date).TotalDays >= Year;

    static bool HasNewer(string folder, DateTime now) =>
        Directory.GetFiles(folder, "daily-*.db").Count(f => f.EndsWith(".db", StringComparison.Ordinal) && MadeOn(f) is { } made && !IsOld(made, now) && made.Date <= now.Date) >= Newer;

    /// <summary>The day in the name of one the server made, or null if it's not one of those.</summary>
    static DateTime? MadeOn(string file) => IsOurs().Match(Path.GetFileName(file)) is { Success: true } m
        && DateTime.TryParseExact(m.Groups[1].Value + m.Groups[2].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    /// <summary>Whether there are accounts and houses in it. Looking leaves nothing behind.</summary>
    static bool IsACopy(string file)
    {
        try
        {
            using var copy = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = new Uri(file).AbsoluteUri + "?immutable=1", Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            copy.Open();
            using var command = copy.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('accounts', 'houses')";
            return (long)command.ExecuteScalar()! == 2;
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    static void Delete(string file, List<string> gone)
    {
        File.Delete(file);
        foreach (string with in new[] { "-wal", "-shm", "-journal" }) File.Delete(file + with); // it can have rows of its own in it
        gone.Add(Path.GetFileName(file));
    }
}
