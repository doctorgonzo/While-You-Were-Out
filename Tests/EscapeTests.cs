using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Picking the lock of a cell at the jail, and getting away. (docs/plan-station.md, step 3)</summary>
public sealed class EscapeTests
{
    static readonly DateTime Noon = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    static Vector2 AtLock(int cell) => Jail.AtLock(cell);
    static float WholeFor(int cell) => JailRound.Whole(cell < Jail.Cells / 2 ? JailRound.Block : JailRound.Hall);

    [Test]
    public void EveryCellGetsAMomentButNotForLong()
    {
        for (int cell = 0; cell < Jail.Cells; cell++)
        {
            Assert.That(Jail.IsInCell(cell, AtLock(cell)) && !Jail.Building.IsSolid(AtLock(cell)));
            float safe = 0, best = 0, run = 0, whole = WholeFor(cell);
            for (float t = 0; t < 2 * whole; t += 0.1f)
            {
                run = JailRuns.Notices(Noon.AddSeconds(t), AtLock(cell)) ? 0 : run + 0.1f;
                best = Math.Max(best, run);
                if (run > 0 && t < whole) safe += 0.1f;
            }
            TestContext.Progress.WriteLine($"cell {Jail.NameOf(cell)}: {safe:0.0} seconds of {whole:0.0} nobody's looking, {best:0.0} at once");
            // Block B only has the one who's got the hall as well, and it only fills up once block A has.
            Assert.That(safe, Is.InRange(Jail.PickTakes, whole * (cell < Jail.Cells / 2 ? 0.85f : 0.95f)), Jail.NameOf(cell));
            Assert.That(best, Is.GreaterThan(4));
        }
    }

    /// <summary>From an open cell to the van, at a run, with whichever cop's nearer after them if they've been seen.</summary>
    static bool Run(DateTime from, int cell, bool lobby, float speed)
    {
        var chases = new StreetChases();
        bool caught = false, noticed = false;
        var path = JailRuns.Path([AtLock(cell), .. lobby ? JailRuns.ByLobby : JailRuns.BySide(cell)]);
        float far = 0;
        for (var now = from; !caught && (now - from).TotalSeconds < 60; now = now.AddSeconds(0.05))
        {
            var at = JailRuns.Along(path, far += speed * 0.05f, out bool done);
            if (done) return true;
            var cops = JailRuns.Cops(now, chases);
            if (!Jail.IsRestricted(at) && !noticed)
            {
                noticed = true;
                if (chases.Now.Count == 0) JailRuns.Send(chases, cops, at, 1);
            }
            chases.Run(now, false, cops, [(1L, at)], _ => at, p => Jail.IsSolid(p, 1 << cell, Jail.LobbyGate | Jail.SideDoors), _ => caught = true, [(1L, at)], _ => new Looks());
        }
        return false;
    }

    [Test]
    public void ThereIsAWayOutOfEveryCellForSomebodyWhoWaits()
    {
        const int tries = 90;
        var all = new int[Jail.Cells];
        Parallel.For(0, Jail.Cells, new ParallelOptions { MaxDegreeOfParallelism = 4 }, cell =>
        {
            var good = new int[2];
            int unseen = 0;
            for (int i = 0; i < tries; i++)
            {
                var now = Noon.AddSeconds(i * 4.37); // so both cops are somewhere else every time
                bool front = Run(now, cell, true, 5.5f), side = Run(now, cell, false, 5.5f);
                if (front) good[0]++;
                if (side) good[1]++;
                if (front || side) all[cell]++;
                if (!JailRuns.Notices(now, AtLock(cell)) && (front || side)) unseen++;
            }
            TestContext.Progress.WriteLine($"cell {Jail.NameOf(cell)}: {100 * good[0] / tries}% through the lobby, {100 * good[1] / tries}% by the side door, {100 * all[cell] / tries}% by the better one, and {100 * unseen / tries}% of the round right after the lock");
        });
        // The old station's cells were 54, 92, 92, and 97, and it's still about that hard.
        var sorted = all.Select(n => 100f * n / tries).Order().ToList();
        Assert.That(sorted[0], Is.InRange(49, 59), "the worst");
        Assert.That(sorted[^1], Is.InRange(92, 100), "the best");
        Assert.That(sorted[Jail.Cells / 2], Is.InRange(60, 92), "and the middle one");
    }

    [Test]
    public void OnlyAnOpenGateIsAWayThrough()
    {
        for (int cell = 0; cell < Jail.Cells; cell++)
        {
            var gate = Jail.CellGate(cell);
            Assert.That(Jail.IsSolid(gate, 0, -1) && Jail.IsSolid(gate, ~(1 << cell), -1), Jail.NameOf(cell));
            Assert.That(Jail.IsSolid(gate, 1 << cell, 0), Is.False, Jail.NameOf(cell));
        }
        foreach (var (at, bit) in new[] { (Jail.LobbyGateAt, Jail.LobbyGate), (Jail.WestSideDoor, Jail.WestDoor), (Jail.EastSideDoor, Jail.EastDoor), (JailRuns.On(32, 16), Jail.Dock), (JailRuns.On(44, 22), Jail.TruckGate),
            (JailRuns.On(-12, 16), Jail.YardGate), (JailRuns.On(-30, 12), Jail.NorthGateA), (JailRuns.On(30, 12), Jail.NorthGateB), (JailRuns.On(12, 33), Jail.WeakWall), (JailRuns.On(12, 29.5f), Jail.CutFence) })
        {
            Assert.That(Jail.IsSolid(at, -1, ~bit));
            Assert.That(Jail.IsSolid(at, 0, bit), Is.False);
        }
        // Nobody has the key to the rest of them.
        foreach (string shut in new[] { "staff door", "booking gate", "solitary 2" })
            Assert.That(Jail.IsSolid(Jail.Building.Middle + Jail.Building.Doors.Single(d => d.Name == shut).At, -1, -1), shut);
        // The holding cell has a doorway with no gate drawn in it, so nothing may stop anybody there.
        Assert.That(Jail.IsSolid(Jail.Building.Middle + Jail.Building.Doors.Single(d => d.Name == "holding cell").At, 0, 0), Is.False);
    }

    /// <summary>There's a gate across the bottom of them. (Issue 126)</summary>
    [Test]
    public void NobodyWalksThroughTheStairs()
    {
        foreach (float x in new[] { -35.29f, -24.71f, 24.71f, 35.29f })
        {
            for (float z = -9; z <= -5.8f; z += 0.1f) Assert.That(Jail.IsSolid(JailRuns.On(x, z), -1, -1), $"{x}, {z}");
            Assert.That(Jail.Building.BlocksSight(JailRuns.On(x, -7)), Is.False, "you can see between the steps");
            // Everybody still gets by, on the way to the cells.
            float cells = x + (MathF.Abs(x) > 30 ? 1.4f : -1.4f) * MathF.Sign(x);
            for (float z = -10; z <= -4; z += 0.1f) Assert.That(Jail.IsSolid(JailRuns.On(cells, z), 0, 0), Is.False, $"{cells}, {z}");
        }
    }

    [Test]
    public void EveryGateHasItsOwnNumber()
    {
        var gates = Jail.Building.Doors.Where(d => d.Gate >= 0).ToList();
        Assert.That(gates.Select(d => d.Gate), Is.Unique);
        Assert.That(gates, Has.Count.EqualTo(Jail.Cells + 14));
        for (int cell = 0; cell < Jail.Cells; cell++) Assert.That(gates.Single(d => d.Gate == cell).Name, Is.EqualTo("cell " + Jail.NameOf(cell)));
    }

    // The server

    static JsonElement Here(Player p, Vector2 at, bool picking = false, string how = "foot")
    {
        var (along, left) = Road.From(at.X, at.Y);
        return p.Need("POST", "/street/here", new { how, time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw = 90, pitch = 0, flags = picking ? (int)RobberFlags.Swinging : 0, vanX = 40, vanZ = -3, vanYaw = 90, moves = 0 });
    }

    static JsonElement? Cell(JsonElement here) => here.GetProperty("cell") is { ValueKind: JsonValueKind.Object } cell ? cell : null;
    static void Station(Player boss) => boss.Need("POST", "/operator/test", new { what = "station", kind = (string)null, n = 0, on = false });
    static int Worth(Player p) => p.Need("GET", "/money") is var m ? m.GetProperty("vault").GetInt32() + m.GetProperty("bank").GetInt32() : 0;

    /// <summary>Picks while nobody's looking, the way somebody watching through the bars would.</summary>
    static int PickOut(Player p)
    {
        int cell = Cell(Here(p, Vector2.Zero)).Value.GetProperty("cell").GetInt32();
        for (var began = Stopwatch.StartNew(); ; Thread.Sleep(100))
        {
            Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(80), "never got it open");
            bool safe = !JailRuns.Notices(DateTime.UtcNow, AtLock(cell)) && !JailRuns.Notices(DateTime.UtcNow.AddSeconds(0.6), AtLock(cell));
            var told = Cell(Here(p, AtLock(cell), safe)).Value;
            Assert.That(told.GetProperty("tries").GetInt32(), Is.EqualTo(Jail.PickTries), "nobody saw");
            if (told.GetProperty("open").GetBoolean()) return cell;
        }
    }

    [Test]
    public void SomebodyWhoPicksTheLockAndGetsAwayPaysNothing()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        Here(boss, Vector2.Zero);
        int had = Worth(boss);
        Station(boss);
        int cell = PickOut(boss);
        // Home's no way out of a cell, and neither is being across town all of a sudden.
        Assert.That(Cell(Here(boss, AtLock(cell), how: "home")).Value.GetProperty("open").GetBoolean());
        Assert.That(Cell(Here(boss, Road.At(300, -4.75f))).Value.GetProperty("open").GetBoolean());
        Assert.That(boss.Ask("POST", "/station/pay").status, Is.EqualTo(400));
        Assert.That(boss.Ask("POST", "/work/start", new { kind = 0 }).text, Does.Contain("after you"));
        // Not while the officer's walking past the gate, or they're caught right there.
        for (var began = Stopwatch.StartNew(); JailRuns.Cops(DateTime.UtcNow, null).Any(c => Vector2.Distance(new(c.X, c.Z), Jail.LobbyGateAt) < 24); Thread.Sleep(100))
        {
            Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(40), "the officer never went away");
            Here(boss, AtLock(cell));
        }
        Here(boss, JailRuns.InLobby);
        Assert.That(boss.Ask("POST", "/station/open", new { what = "gate" }).text, Does.Contain("other side"));
        var here = Here(boss, JailRuns.On(0, -19.8f));
        Assert.That(here.GetProperty("station").GetProperty("cells").GetInt32() & 1 << cell, Is.Not.Zero, "everybody sees it's open");
        boss.Need("POST", "/station/open", new { what = "gate" });
        // Out, and far enough that they give it up.
        var far = Road.At(Jail.VanAlong - 60, 4.75f);
        Here(boss, JailRuns.OutFront);
        bool chased = false;
        for (var began = Stopwatch.StartNew(); Cell(here = Here(boss, far)) != null; Thread.Sleep(100))
        {
            chased |= here.GetProperty("heat").GetInt32() == 3;
            Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(20), "they never dropped it");
        }
        Assert.That(Worth(boss), Is.EqualTo(had));
        Assert.That(server.Sql("SELECT * FROM lockup"), Is.Empty);
        Assert.That(server.Said, Does.Contain("got away"));
    }

    [Test]
    public void TheyGetToTheLobbyFromAnywhereOnTheirRounds()
    {
        var at = Jail.WayOut + new Vector2(0, 2);
        foreach (int id in JailRound.Both)
            for (float s = 0; s < JailRound.Whole(id); s += 0.5f)
            {
                var start = Noon.AddSeconds(s);
                var chases = new StreetChases();
                var cop = JailRuns.Cops(start, null).First(c => c.Id == id);
                chases.Send(cop, 1);
                bool caught = false;
                var now = start;
                for (; !caught && now < start.AddSeconds(30) && chases.Now.Any(c => !c.GoingBack); now = now.AddSeconds(0.05))
                    chases.Run(now, false, JailRuns.Cops(now, chases), [], who => who == 1 ? at : null, p => Jail.IsSolid(p, 0, Jail.LobbyGate | Jail.SideDoors), _ => caught = true, [(1, at)], _ => new Looks());
                Assert.That(caught, $"the one from {new Vector2(cop.X, cop.Z) - Jail.Building.Middle} was at {string.Join(" ", chases.Now.Select(c => c.At - Jail.Building.Middle))} after {(now - start).TotalSeconds:0} seconds");
            }
    }

    [Test]
    public void SomebodyCaughtOnTheWayOutIsBackInOverMore()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        Here(boss, Vector2.Zero);
        int had = Worth(boss);
        Station(boss);
        PickOut(boss);
        // Standing about in the lobby, where the desk can't miss them.
        JsonElement cell = default;
        bool chased = false;
        for (var began = Stopwatch.StartNew(); ; Thread.Sleep(100))
        {
            Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(JailRound.Whole(JailRound.Hall) + 15), "nobody came"); // it might be a whole round before one's near enough to hear
            var here = Here(boss, Jail.WayOut + new Vector2(0, 2));
            chased |= here.GetProperty("heat").GetInt32() == 3;
            cell = Cell(here).Value;
            if (!cell.GetProperty("open").GetBoolean()) break;
        }
        Assert.That(chased);
        Assert.That((cell.GetProperty("fine").GetInt32(), cell.GetProperty("tries").GetInt32()), Is.EqualTo((Shop.Fine + Shop.Fine / 2, Jail.PickTries - 1)));
        Assert.That(cell.GetProperty("seconds").GetInt32(), Is.GreaterThan(Jail.Sentence - 5));
        boss.Need("POST", "/station/pay");
        Assert.That(Worth(boss), Is.EqualTo(had - Shop.Fine - Shop.Fine / 2));
    }

    [Test]
    public void BeingCaughtAtTheLockCostsMoreUntilTheyreWatched()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        Here(boss, Vector2.Zero);
        Station(boss);
        int cell = Cell(Here(boss, Vector2.Zero)).Value.GetProperty("cell").GetInt32();
        JsonElement told = default;
        void PickUntil(Func<bool> done)
        {
            for (var began = Stopwatch.StartNew(); !done(); Thread.Sleep(100))
            {
                Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(100), "nobody noticed");
                // Only while they're looking, so it's never open first.
                told = Cell(Here(boss, AtLock(cell), JailRuns.Notices(DateTime.UtcNow, AtLock(cell)))).Value;
            }
        }
        PickUntil(() => told.ValueKind == JsonValueKind.Object && told.GetProperty("tries").GetInt32() == 0);
        Assert.That(told.GetProperty("fine").GetInt32(), Is.EqualTo(Shop.Fine + Jail.PickTries * (Shop.Fine / 2)));
        Assert.That(told.GetProperty("open").GetBoolean(), Is.False);
        for (int i = 0; i < 20; i++, Thread.Sleep(100)) told = Cell(Here(boss, AtLock(cell), true)).Value;
        Assert.That(told.GetProperty("picked").GetSingle(), Is.Zero, "that's it for this time");
        Assert.That(server.Sql("SELECT fine FROM lockup")[0][0], Is.EqualTo((long)told.GetProperty("fine").GetInt32()), "a restart doesn't let them off");
    }
}
