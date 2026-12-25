using NUnit.Framework;
using WhileYouWereOut.Server;

/// <summary>What's left to read after the server's gone. (Issue 117)</summary>
public class ServerLogTests
{
    string _folder = "";

    [SetUp] public void Fresh() => _folder = Path.Combine(Path.GetTempPath(), "wywo-log-" + Guid.NewGuid().ToString("N"));

    [TearDown]
    public void Clean()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    static readonly DateTime Now = DateTime.Now;

    [Test]
    public void OneThatClosedProperlyHasNothingToExplain()
    {
        using (var log = ServerLog.Open(_folder, Now.AddMinutes(-2), out string? first)!)
        {
            Assert.That(first, Is.Null);
            log.Write("up");
        }
        using var next = ServerLog.Open(_folder, Now, out string? before);
        Assert.That(before, Is.Null);
    }

    [Test]
    public void OneThatWasKilledIsNoticedByTheNext()
    {
        string path = Path.Combine(_folder, "2026-12-25 00.06.00.000.log");
        Directory.CreateDirectory(_folder);
        File.WriteAllText(path, "12:06 | SYS | up\n");
        File.SetLastWriteTime(path, Now.AddHours(-1));
        using var next = ServerLog.Open(_folder, Now, out string? before);
        Assert.That(before, Does.Contain($"{Now.AddHours(-1):yyyy-MM-dd HH:mm}").And.Contain(path));
    }

    [Test]
    public void ItCanBeReadWhileTheServerIsUp()
    {
        using var log = ServerLog.Open(_folder, Now, out _)!;
        log.Write("one");
        log.Write("two");
        using var reader = new StreamReader(new FileStream(Directory.GetFiles(_folder).Single(), FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        Assert.That(reader.ReadToEnd(), Is.EqualTo("one\ntwo\n"));
    }

    [Test]
    public void OldOnesAreClearedOut()
    {
        Directory.CreateDirectory(_folder);
        for (int i = 0; i < 40; i++)
        {
            string path = Path.Combine(_folder, $"{Now.AddHours(-i):yyyy-MM-dd HH.mm.ss.fff}.log");
            File.WriteAllText(path, "closed properly\n");
            File.SetLastWriteTime(path, i == 5 ? Now.AddDays(-31) : Now.AddHours(-i));
        }
        using var log = ServerLog.Open(_folder, Now.AddMinutes(1), out _);
        Assert.That(Directory.GetFiles(_folder), Has.Length.EqualTo(29), "28 of the 29 newest, and this one");
    }

    [Test]
    public void NothingIsWrittenAfterItCloses()
    {
        var log = ServerLog.Open(_folder, Now, out _)!;
        log.Dispose();
        log.Write("late");
        log.Dispose();
        Assert.That(File.ReadAllLines(Directory.GetFiles(_folder).Single()).Single(), Does.EndWith("closed properly"));
    }
}
