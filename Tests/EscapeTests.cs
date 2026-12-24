using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Picking the lock of a cell at the police station, and getting away. (docs/plan-station.md, step 3)</summary>
public sealed class EscapeTests
{
    static readonly DateTime Noon = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    const float Mid = (PoliceStation.HallAt + PoliceStation.CellsAt) / 2, Whole = 35.8f;

    static Vector2 AtLock(int cell) => PoliceStation.CellGate(cell) + new Vector2(0, 0.7f);
    static readonly Vector2 Van = Road.At(PoliceStation.VanAlong, PoliceStation.VanLeft);

    [Test]
    public void EveryCellGetsAMomentButNotForLong()
    {
        for (int cell = 0; cell < PoliceStation.Cells; cell++)
        {
            Assert.That(PoliceStation.IsInCell(cell, AtLock(cell)) && !PoliceStation.IsSolid(AtLock(cell)));
            float safe = 0, best = 0, run = 0;
            for (float t = 0; t < 2 * Whole; t += 0.1f)
            {
                run = StationRound.Notices(StationRound.At(Noon.AddSeconds(t), 0, default), AtLock(cell)) ? 0 : run + 0.1f;
                best = Math.Max(best, run);
                if (run > 0 && t < Whole) safe += 0.1f;
            }
            TestContext.Progress.WriteLine($"cell {cell + 1}: {safe:0.0} seconds of {Whole} nobody's looking, {best:0.0} at once");
            Assert.That(safe, Is.InRange(PoliceStation.PickTakes, Whole * 0.85f), "cell 4's the good one");
            Assert.That(best, Is.GreaterThan(4));
        }
    }

    /// <summary>From an open cell to the van, at a run, with the desk and the cop in the hall both after them if they've been seen.</summary>
    static bool Run(DateTime from, int cell, bool lobby, float speed)
    {
        var chases = new StreetChases();
        bool caught = false, noticed = false;
        var at = AtLock(cell);
        Vector2[] way = lobby
            ? [new(at.X, Mid), new(PoliceStation.LobbyGateX, Mid), new(PoliceStation.LobbyGateX, PoliceStation.HallAt - 0.8f), new(PoliceStation.DoorX, PoliceStation.Front - 0.8f), new(PoliceStation.DoorX + 1, 5.6f), Van + new Vector2(0, 1.6f)]
            : [new(at.X, Mid), PoliceStation.SideDoor - new Vector2(0.8f, 0), PoliceStation.SideDoor + new Vector2(1.1f, 0), new(PoliceStation.SideDoor.X + 1.1f, 5.6f), Van + new Vector2(0, 1.6f)];
        int next = 0;
        bool Solid(Vector2 p) => PoliceStation.IsSolid(p) && PoliceStation.GateAt(p) is not (PoliceStation.LobbyGate) and var gate && gate != 1 << cell;
        for (var now = from; !caught && (now - from).TotalSeconds < 40; now = now.AddSeconds(0.05))
        {
            if (Vector2.Distance(at, way[next]) < 0.05f && ++next == way.Length) return true;
            at += Vector2.Normalize(way[next] - at) * Math.Min(speed * 0.05f, Vector2.Distance(at, way[next]));
            var cop = StationRound.At(now, chases.LateBy(StationRound.Id), default);
            if (!PoliceStation.IsRestricted(at) && !noticed)
            {
                noticed = true;
                if (chases.Now.Count == 0) chases.Send(cop, 1);
            }
            chases.Run(now, false, [cop], [(1L, at)], _ => at, Solid, _ => caught = true, [(1L, at)], _ => new Looks());
        }
        return false;
    }

    [Test]
    public void ThereIsAWayOutOfEveryCellForSomebodyWhoWaits()
    {
        const int tries = 180;
        for (int cell = 0; cell < PoliceStation.Cells; cell++)
        {
            var good = new int[2];
            int either = 0, unseen = 0;
            for (int i = 0; i < tries; i++)
            {
                var now = Noon.AddSeconds(i * Whole / tries);
                bool front = Run(now, cell, true, 5.5f), side = Run(now, cell, false, 5.5f);
                if (front) good[0]++;
                if (side) good[1]++;
                if (front || side) either++;
                if (!StationRound.Notices(StationRound.At(now, 0, default), AtLock(cell)) && (front || side)) unseen++;
            }
            TestContext.Progress.WriteLine($"cell {cell + 1}: {100 * good[0] / tries}% through the lobby, {100 * good[1] / tries}% by the side door, {100 * either / tries}% by the better one, and {100 * unseen / tries}% of the round right after the lock");
            Assert.That(either, Is.GreaterThan(tries * 0.4), $"cell {cell + 1}");
            Assert.That(good.Min(), Is.LessThan(tries * 0.6), $"cell {cell + 1}: it matters which way they go");
        }
    }

    [Test]
    public void OnlyAnOpenGateIsAWayThrough()
    {
        for (int cell = 0; cell < PoliceStation.Cells; cell++) Assert.That(PoliceStation.GateAt(PoliceStation.CellGate(cell)), Is.EqualTo(1 << cell));
        Assert.That(PoliceStation.GateAt(new(PoliceStation.LobbyGateX, PoliceStation.HallAt)), Is.EqualTo(PoliceStation.LobbyGate));
        Assert.That(PoliceStation.GateAt(new(PoliceStation.Middle, PoliceStation.HallAt)), Is.Zero);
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
            bool safe = !StationRound.Notices(StationRound.At(DateTime.UtcNow, 0, default), AtLock(cell)) && !StationRound.Notices(StationRound.At(DateTime.UtcNow.AddSeconds(0.6), 0, default), AtLock(cell));
            var told = Cell(Here(p, AtLock(cell), safe)).Value;
            Assert.That(told.GetProperty("tries").GetInt32(), Is.EqualTo(PoliceStation.PickTries), "nobody saw");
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
        for (var began = Stopwatch.StartNew(); Math.Abs(StationRound.At(DateTime.UtcNow, 0, default).X - PoliceStation.LobbyGateX) < 6; Thread.Sleep(100))
        {
            Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(40), "the officer never went away");
            Here(boss, AtLock(cell));
        }
        Here(boss, new(PoliceStation.LobbyGateX, PoliceStation.HallAt - 0.8f));
        Assert.That(boss.Ask("POST", "/station/open", new { what = "gate" }).text, Does.Contain("other side"));
        var here = Here(boss, new(PoliceStation.LobbyGateX, Mid));
        Assert.That(here.GetProperty("station").GetProperty("gates").GetInt32() & 1 << cell, Is.Not.Zero, "everybody sees it's open");
        boss.Need("POST", "/station/open", new { what = "gate" });
        // Out, and far enough that they give it up.
        var far = Road.At(PoliceStation.VanAlong - 60, 4.75f);
        Here(boss, PoliceStation.OutsideWindow);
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
            Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(40), "nobody came");
            var here = Here(boss, PoliceStation.WayOut + new Vector2(0, 2));
            chased |= here.GetProperty("heat").GetInt32() == 3;
            cell = Cell(here).Value;
            if (!cell.GetProperty("open").GetBoolean()) break;
        }
        Assert.That(chased);
        Assert.That((cell.GetProperty("fine").GetInt32(), cell.GetProperty("tries").GetInt32()), Is.EqualTo((Shop.Fine + Shop.Fine / 2, PoliceStation.PickTries - 1)));
        Assert.That(cell.GetProperty("seconds").GetInt32(), Is.GreaterThan(PoliceStation.Sentence - 5));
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
                told = Cell(Here(boss, AtLock(cell), StationRound.Notices(StationRound.At(DateTime.UtcNow, 0, default), AtLock(cell)))).Value;
            }
        }
        PickUntil(() => told.ValueKind == JsonValueKind.Object && told.GetProperty("tries").GetInt32() == 0);
        Assert.That(told.GetProperty("fine").GetInt32(), Is.EqualTo(Shop.Fine + PoliceStation.PickTries * (Shop.Fine / 2)));
        Assert.That(told.GetProperty("open").GetBoolean(), Is.False);
        for (int i = 0; i < 20; i++, Thread.Sleep(100)) told = Cell(Here(boss, AtLock(cell), true)).Value;
        Assert.That(told.GetProperty("picked").GetSingle(), Is.Zero, "that's it for this time");
        Assert.That(server.Sql("SELECT fine FROM lockup")[0][0], Is.EqualTo((long)told.GetProperty("fine").GetInt32()), "a restart doesn't let them off");
    }
}
