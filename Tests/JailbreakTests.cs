using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Letting a crewmate out of a cell at the jail. (docs/plan-station.md, step 4)</summary>
public sealed class JailbreakTests
{
    static readonly DateTime Noon = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    static readonly Vector2 InSide = Jail.WestSideDoor + new Vector2(1.1f, 0), OutSide = Jail.WestSideDoor - new Vector2(1.2f, 0);

    static Vector2 AtLock(int cell) => Jail.AtLock(cell);
    static Vector2 InHall(int cell) => Jail.OutsideCell(cell);

    /// <summary>
    /// In by the side door, a while at the lock, and both of them run for the van. How many make it, and whether the prisoner's one. Either
    /// they just go, or they wait until the one in block A's in the showers, or they've broken the window first, and wait by the open door until the one in the hall's gone in to look.
    /// </summary>
    static (int made, bool prisoner) Break(DateTime from, int cell, bool split, bool noisy, bool waits, Random luck)
    {
        var chases = new StreetChases();
        // Nobody's perfect: it takes a moment to see the way's clear, and to get moving once it's open.
        float Slow(float least, float most) => least + (float)luck.NextDouble() * (most - least);
        float hesitates = Slow(0.3f, 2.5f), startled = Slow(0.3f, 1.8f), fast = Slow(4.2f, 5.8f), theirs = Slow(4.2f, 5.8f), works = Jail.FreeTakes + Slow(0, 1.2f);
        var side = JailRuns.BySide(cell);
        List<Vector2> comes = JailRuns.Path(side[1], side[0], InHall(cell)), goes = JailRuns.Path([InHall(cell), .. split ? side : JailRuns.ByLobby]), leaves = JailRuns.Path([AtLock(cell), .. JailRuns.ByLobby]);
        var noise = noisy ? JailRound.Noise.Now(from, 0) : default;
        bool going = !noisy && !waits, open = false, caught = false, taken = false, made = false, out_ = false;
        float into = 0, worked = 0, away = 0, run = 0;
        for (var now = from; now < from.AddSeconds(80); now = now.AddSeconds(0.05))
        {
            var cops = JailRuns.Cops(now, chases, noise);
            going |= noisy && cops[1].Z < Jail.EvidenceDoor.Y - 1 || waits && JailRound.IsInShowers(cops[0]);
            Vector2 friend, prisoner = JailRuns.Along(leaves, run, out _);
            if (!open)
            {
                friend = JailRuns.Along(comes, into, out bool there);
                if (going && (hesitates -= 0.05f) < 0 && !caught) (into, worked) = there ? (into, worked + 0.05f) : (into + fast * 0.05f, worked);
                if (worked >= works)
                {
                    // Done at the lock, and there goes the bell.
                    open = true;
                    JailRuns.Send(chases, cops, friend, 1);
                }
                if (caught) break;
            }
            else
            {
                friend = JailRuns.Along(goes, away, out made);
                if (!caught && !made) away += fast * 0.05f;
                if ((startled -= 0.05f) < 0 && !taken && !out_) prisoner = JailRuns.Along(leaves, run += theirs * 0.05f, out out_);
            }
            var about = new List<(long who, Vector2 at)>();
            if (!caught && !made) about.Add((1, friend));
            bool loose = open && !taken && !out_ && !Jail.IsInCell(cell, prisoner);
            if (loose) about.Add((2, prisoner));
            if (open && (caught || made) && (taken || out_)) break;
            if (loose && !chases.Now.Any(c => c.After == 2 && !c.GoingBack)) JailRuns.Send(chases, cops, prisoner, 2); // the other one, as soon as they hear
            chases.Run(now, false, cops, about.Where(a => Jail.IsRestricted(a.at)).ToList(), id => about.Where(a => a.who == id).Select(a => (Vector2?)a.at).FirstOrDefault(), p => Jail.IsSolid(p, open ? 1 << cell : 0, -1),
                id => _ = id == 1 ? caught = true : taken = true, about, _ => new Looks());
        }
        return ((made && !caught ? 1 : 0) + (out_ && !taken ? 1 : 0), out_ && !taken);
    }

    [Test]
    public void ItsAGambleFromEveryCell()
    {
        const int tries = 60;
        int[] best = new int[Jail.Cells], watched = new int[Jail.Cells];
        Parallel.For(0, Jail.Cells, new ParallelOptions { MaxDegreeOfParallelism = 4 }, cell =>
        {
            var luck = new Random(7);
            // For block A, whoever watches waits for the one in there to look in at the showers.
            foreach (var (noisy, waits) in cell < Jail.Cells / 2 ? new[] { (false, false), (true, false), (false, true) } : [(false, false), (true, false)])
                foreach (bool split in new[] { false, true })
                {
                    int both = 0, prisoner = 0, nobody = 0;
                    for (int i = 0; i < tries; i++)
                    {
                        var (made, out_) = Break(Noon.AddSeconds(i * 4.37), cell, split, noisy, waits, luck);
                        if (made == 2) both++;
                        if (out_) prisoner++;
                        if (made == 0) nobody++;
                    }
                    var most = waits ? watched : best;
                    most[cell] = Math.Max(most[cell], 100 * prisoner / tries);
                    TestContext.Progress.WriteLine($"cell {Jail.NameOf(cell)}, {(noisy ? "window first" : waits ? "once they're in the showers" : "straight in")}, {(split ? "splitting up" : "together")}: both {100 * both / tries}%, the prisoner {100 * prisoner / tries}%, nobody {100 * nobody / tries}%");
                }
        });
        for (int cell = 0; cell < Jail.Cells; cell++) Assert.That(best[cell], Is.InRange(20, 60), $"cell {Jail.NameOf(cell)}: there's a way to do it, and it's no sure thing");
        // Somebody who's watched for a while and picks their moment has it better, near the way out, and still not for certain.
        Assert.That(watched.Max(), Is.LessThan(97));
    }

    // The server

    static JsonElement Here(Player p, Vector2 at)
    {
        var (along, left) = Road.From(at.X, at.Y);
        return p.Need("POST", "/street/here", new { how = "foot", time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw = 90, pitch = 0, flags = 0, vanX = 40, vanZ = -3, vanYaw = 90, moves = 0 });
    }

    static JsonElement? Cell(JsonElement here) => here.GetProperty("cell") is { ValueKind: JsonValueKind.Object } cell ? cell : null;
    static bool IsOpen(JsonElement here) => Cell(here)?.GetProperty("open").GetBoolean() == true;
    static int Mates(JsonElement here) => here.GetProperty("station").GetProperty("mates").GetInt32();

    /// <summary>Boss is the friend, and the other two are in the same cell. Only the first of them is in the crew.</summary>
    static (Player boss, Player mate, Player stranger) Arrested(TestServer server)
    {
        var (boss, mate, stranger) = (server.Join("Runs it"), server.Join("Mate"), server.Join("Stranger"));
        mate.Need("POST", "/crew/join", new { code = boss.Need("GET", "/crew").GetProperty("code").GetString() });
        server.Stop();
        foreach (var (p, spot) in new[] { (mate, 0), (stranger, 1) }) server.Sql("INSERT INTO lockup VALUES ($0, 150, 0, 3, $1, 100)", p.Id, spot);
        server.Start();
        foreach (var p in new[] { mate, stranger }) Assert.That(Cell(Here(p, Vector2.Zero)).HasValue);
        return (boss, mate, stranger);
    }

    [Test]
    public void AFriendOpensItForTheirOwnCrewOnly()
    {
        using var server = new TestServer();
        var (boss, mate, stranger) = Arrested(server);
        var body = new { cell = 3 };
        Assert.That(Mates(Here(boss, OutSide)), Is.EqualTo(1 << 3));
        Assert.That(Here(boss, OutSide).GetProperty("crew")[0].GetProperty("locked").GetBoolean());
        Assert.That(boss.Ask("POST", "/station/free", body).text, Does.Contain("too far"), "not through the wall");
        Assert.That(mate.Ask("POST", "/station/free", body).text, Does.Contain("locked up"), "nor from inside");
        Here(boss, InHall(3));
        Assert.That(boss.Ask("POST", "/station/free", new { cell = 9 }).status, Is.EqualTo(400));
        boss.Need("POST", "/station/free", body);
        Assert.That(boss.Ask("POST", "/station/free", body).text, Does.Contain("nobody of yours")); // now, before the bell brings anybody
        var told = Cell(Here(mate, AtLock(3))).Value;
        Assert.That((told.GetProperty("open").GetBoolean(), told.GetProperty("by").GetString()), Is.EqualTo((true, "Runs it")));
        Assert.That(IsOpen(Here(stranger, AtLock(3))), Is.False);
        Assert.That(Mates(Here(boss, OutSide)), Is.Zero);

        // The bell brings the cop, wherever they were.
        for (var began = Stopwatch.StartNew(); Here(boss, InHall(3)).GetProperty("heat").GetInt32() < 3; Thread.Sleep(50)) Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(2), "nobody heard the bell");
        // The stranger's still in there, wherever their game says they've walked to, and the mate's out.
        Here(stranger, OutSide);
        Here(mate, InHall(3));
        Here(mate, OutSide);
        var far = Road.At(Jail.VanAlong - 60, 4.75f);
        for (var began = Stopwatch.StartNew(); Cell(Here(mate, far)) != null; Thread.Sleep(100)) Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(20), "they never dropped it");
        Assert.That(Cell(Here(stranger, OutSide)).HasValue);
        // And whoever opened it, and stood about there, has a cell of their own.
        for (var began = Stopwatch.StartNew(); Cell(Here(boss, InHall(3))) == null; Thread.Sleep(100)) Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(20), "nobody came for them");
        Assert.That(server.Sql("SELECT account FROM lockup").Select(r => (long)r[0]), Is.EquivalentTo(new[] { (long)stranger.Id, (long)boss.Id }));
    }

    [Test]
    public void SomebodyWhoNeverLeavesTheirOpenCellOwesNoMore()
    {
        using var server = new TestServer();
        var (boss, mate, _) = Arrested(server);
        Here(boss, InHall(3));
        boss.Need("POST", "/station/free", new { cell = 3 });
        Here(boss, Road.At(200, -4.75f));
        // Away from their keyboard, with the cop walking right past the open gate.
        Assert.That(IsOpen(Here(mate, AtLock(3))));
        JsonElement here = default;
        for (var began = Stopwatch.StartNew(); IsOpen(here = Here(mate, AtLock(3))); Thread.Sleep(250)) Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(Jail.NoticedAfter + 5), "it's shut again after a while");
        var cell = Cell(here).Value;
        Assert.That((cell.GetProperty("fine").GetInt32(), cell.GetProperty("tries").GetInt32()), Is.EqualTo((150, Jail.PickTries)));
        mate.Need("POST", "/station/pay");
        Assert.That(Cell(Here(mate, Jail.WayOut)), Is.Null);
    }
}
