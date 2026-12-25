using Microsoft.Data.Sqlite;
using NUnit.Framework;
using WhileYouWereOut.Server;

namespace WhileYouWereOut.Tests;

/// <summary>Nobody's in a copy of the database for more than a year, and nothing else gets thrown out on the way.</summary>
public sealed class WipingTests
{
    static readonly DateTime Now = new(2028, 3, 1, 12, 0, 0);

    readonly string _folder = Path.Combine(Path.GetTempPath(), "wywo-tests", Guid.NewGuid().ToString("N"));
    string Database => Path.Combine(_folder, "game.db");
    string Backups => Path.Combine(_folder, "backups");

    [SetUp]
    public void SetUp() => Directory.CreateDirectory(Backups);

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    static void Copy(string file, DateTime written, params string[] tables)
    {
        using (var made = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString()))
        {
            made.Open();
            foreach (string table in tables)
            {
                using var command = made.CreateCommand();
                command.CommandText = $"CREATE TABLE {table} (id INTEGER)";
                command.ExecuteNonQuery();
            }
        }
        File.SetLastWriteTime(file, written);
    }

    static void Put(string folder, params string[] names)
    {
        foreach (string name in names) File.WriteAllText(Path.Combine(folder, name), "");
    }

    static void PutDays(string folder, int days)
    {
        for (int i = 0; i < days; i++) Put(folder, $"daily-{Now.AddDays(-i):yyyy-MM-dd}.db");
    }

    static string[] In(string folder) => [.. Directory.GetFiles(folder).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal)];

    [Test]
    public void ACopyGoesTheDayItsAYearOld()
    {
        PutDays(Backups, Wiping.Newer);
        string old = $"{Now.AddDays(-Wiping.Year):yyyy-MM-dd}", young = $"{Now.AddDays(1 - Wiping.Year):yyyy-MM-dd}";
        Put(Backups, $"daily-{old}.db", $"daily-{young}.db", $"before-update-{old}-235959.db", $"before-update-{young}-000000.db", $"replaced-{old}-120000.db", $"replaced-{young}-120000.db", $"daily-{old}.db.part");
        Assert.That(Wiping.OldCopies(Database, null, Now), Is.EquivalentTo(new[] { $"daily-{old}.db", $"before-update-{old}-235959.db", $"replaced-{old}-120000.db", $"daily-{old}.db.part" }));
        Assert.That(In(Backups), Has.Length.EqualTo(Wiping.Newer + 3).And.None.Contains(old), "and the rest are still there");
        Assert.That(Wiping.OldCopies(Database, null, Now), Is.Empty, "once is enough");
    }

    [Test]
    public void OnesMadeByHandGoTooAndSoDoesWhatCameWithThem()
    {
        PutDays(Backups, Wiping.Newer);
        DateTime old = Now.AddDays(-Wiping.Year - 3), young = Now.AddDays(-20);
        Copy(Path.Combine(_folder, "before-0.6.0.db"), old, "accounts", "houses");
        Put(_folder, "before-0.6.0.db-wal", "before-0.6.0.db-shm");
        Copy(Path.Combine(_folder, "game.before-money-2026-12-19-082656.db"), old, "accounts", "houses", "money");
        Copy(Path.Combine(Backups, "before-the-big-one.db"), old, "accounts", "houses");
        Copy(Path.Combine(_folder, "before-0.7.0.db"), young, "accounts", "houses");
        Assert.That(Wiping.OldCopies(Database, null, Now), Has.Count.EqualTo(3));
        Assert.That(In(_folder), Is.EqualTo(new[] { "before-0.7.0.db" }));
        Assert.That(In(Backups), Has.Length.EqualTo(Wiping.Newer));
    }

    [Test]
    public void NothingElseIsTouched([Values("game.db", "before-now.db")] string live)
    {
        PutDays(Backups, Wiping.Newer);
        DateTime old = Now.AddYears(-3);
        Copy(Path.Combine(_folder, live), old, "accounts", "houses");
        Copy(Path.Combine(_folder, "before-my-taxes.db"), old, "receipts");
        Copy(Path.Combine(_folder, "keep-this.db"), old, "accounts", "houses");
        File.WriteAllText(Path.Combine(_folder, "before-lunch.db"), "not a database at all, whatever it's called");
        Put(_folder, "operators.txt", "before-notes.txt");
        Put(Backups, "last-server.txt", "daily-2020-01-01.txt", "daily-2020-99-99.db", "my daily-2020-01-01.db");
        foreach (string file in Directory.GetFiles(_folder).Concat(Directory.GetFiles(Backups, "*2020*"))) File.SetLastWriteTime(file, old);
        var (beside, within) = (In(_folder), In(Backups));
        Assert.That(Wiping.OldCopies(Path.Combine(_folder, live), null, Now), Is.Empty);
        Assert.That((In(_folder), In(Backups)), Is.EqualTo((beside, within)).Using<(string[], string[])>((a, b) => a.Item1.SequenceEqual(b.Item1) && a.Item2.SequenceEqual(b.Item2)));
    }

    /// <summary>A PC that thinks it's years from now, or a server that's been off that long.</summary>
    [Test]
    public void NothingGoesUntilThereAreEnoughNewerOnes()
    {
        Put(Backups, "daily-2026-12-20.db", "before-update-2026-12-24-160015.db");
        Copy(Path.Combine(_folder, "before-0.6.0.db"), Now.AddYears(-2), "accounts", "houses");
        PutDays(Backups, Wiping.Newer - 1);
        Put(Backups, $"daily-{Now.AddDays(3):yyyy-MM-dd}.db"); // from when the clock was wrong
        Assert.That(Wiping.OldCopies(Database, null, Now), Is.Empty);
        PutDays(Backups, Wiping.Newer);
        Assert.That(Wiping.OldCopies(Database, null, Now), Has.Count.EqualTo(3));
    }

    /// <summary>It's a folder somebody picked, so there could be anything in it.</summary>
    [Test]
    public void TheSecondCopiesGoTooButNothingOfTheirsDoes()
    {
        string also = Path.Combine(_folder, "elsewhere");
        Directory.CreateDirectory(also);
        PutDays(Backups, Wiping.Newer);
        Put(also, "daily-2026-12-20.db");
        Copy(Path.Combine(also, "before-0.6.0.db"), Now.AddYears(-2), "accounts", "houses");
        Assert.That(Wiping.OldCopies(Database, also, Now), Is.Empty, "it goes by the newer ones that are in there");
        PutDays(also, Wiping.Newer);
        Assert.That(Wiping.OldCopies(Database, also, Now), Is.EqualTo(new[] { "daily-2026-12-20.db" }));
        Assert.That(File.Exists(Path.Combine(also, "before-0.6.0.db")));
        Assert.That(Wiping.OldCopies(Database, Path.Combine(_folder, "nowhere"), Now), Is.Empty, "a drive that isn't plugged in");
    }

    [Test]
    public void ARunningServerDoesItByItself()
    {
        string stale = $"replaced-{DateTime.Now.AddDays(-400):yyyy-MM-dd}-120000.db", fresh = $"replaced-{DateTime.Now.AddDays(-40):yyyy-MM-dd}-120000.db";
        using var server = new TestServer(database =>
        {
            string backups = Path.Combine(Path.GetDirectoryName(database)!, "backups");
            Directory.CreateDirectory(backups);
            for (int i = 1; i <= Wiping.Newer; i++) Put(backups, $"daily-{DateTime.Now.AddDays(-i):yyyy-MM-dd}.db");
            Put(backups, stale, fresh);
        });
        string there = Path.Combine(server.Folder, "backups");
        for (int i = 0; i < 100 && File.Exists(Path.Combine(there, stale)); i++) Thread.Sleep(100);
        Assert.That((File.Exists(Path.Combine(there, stale)), File.Exists(Path.Combine(there, fresh))), Is.EqualTo((false, true)));

        var (one, two) = (server.Join("One"), server.Join("Two"));
        two.MoveIn(ServerTests.House);
        one.Need("POST", "/complain", new { why = "house", lot = two.Lot });
        server.Stop();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach (var (ago, done) in new[] { (100, 1), (80, 1), (100, 0) })
            server.Sql("INSERT INTO complaints (at, why, place, called, done) VALUES ($0, 'name', '', '', $1)", now - ago * 86_400L, done);
        server.Start();
        long Left() => (long)server.Sql("SELECT COUNT(*) FROM complaints")[0][0];
        for (int i = 0; i < 100 && Left() > 3; i++) Thread.Sleep(100);
        Assert.That(Left(), Is.EqualTo(3), "only the old one that was dealt with, with nobody sending another");
        Assert.That((long)server.Sql("SELECT COUNT(*) FROM complaints WHERE done AND at < $0", now - 90 * 86_400L)[0][0], Is.EqualTo(0));
    }
}
