using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Letting a crewmate out of a cell at the police station. (docs/plan-station.md, step 4)</summary>
public sealed class JailbreakTests
{
    static readonly DateTime Noon = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    const float Mid = (PoliceStation.HallAt + PoliceStation.CellsAt) / 2, Whole = 35.8f;
    static readonly Vector2 Van = Road.At(PoliceStation.VanAlong, PoliceStation.VanLeft) + new Vector2(0, 1.6f), InSide = PoliceStation.SideDoor - new Vector2(0.8f, 0), OutSide = PoliceStation.SideDoor + new Vector2(1.1f, 0),
        Corner = new(PoliceStation.SideDoor.X + 1.1f, 5.6f), Lobby = new(PoliceStation.LobbyGateX, PoliceStation.HallAt - 0.8f), Door = new(PoliceStation.DoorX, PoliceStation.Front - 0.8f);

    static Vector2 AtLock(int cell) => PoliceStation.CellGate(cell) + new Vector2(0, 0.7f);
    static Vector2 InHall(int cell) => new(PoliceStation.CellGate(cell).X, Mid);

    sealed class Runner(long id, Vector2 at, params (Vector2 at, float waits)[] way)
    {
        public readonly long Id = id;
        public Vector2 At = at;
        public bool Caught;
        public float Speed = 5.5f;
        int _next;
        float _waited;

        public int Next => _next;
        public bool Done => _next == way.Length;
        public void Go(float dt)
        {
            if (Done) return;
            if (Vector2.Distance(At, way[_next].at) > 0.05f) At += Vector2.Normalize(way[_next].at - At) * Math.Min(Speed * dt, Vector2.Distance(At, way[_next].at));
            else if ((_waited += dt) >= way[_next].waits) (_next, _waited) = (_next + 1, 0);
        }
    }

    /// <summary>
    /// In by the side door, a while at the lock, and both of them run for the van. How many make it, and whether the prisoner's one. Either
    /// they just go, or they've broken the window first, and wait by the open door until the cop's gone in to look.
    /// </summary>
    static (int made, bool prisoner) Break(DateTime from, int cell, bool split, bool noisy, Random luck)
    {
        var chases = new StreetChases();
        (Vector2, float)[] side = [(InHall(cell), 0), (InSide, 0), (OutSide, 0), (Corner, 0), (Van, 0)], front = [(InHall(cell), 0), (new(PoliceStation.LobbyGateX, Mid), 0), (Lobby, 0), (Door, 0), (new(PoliceStation.DoorX + 1, 5.6f), 0), (Van, 0)];
        bool west = cell < 2;
        // Nobody's perfect: it takes a moment to see the way's clear, and to get moving once it's open.
        float Slow(float least, float most) => least + (float)luck.NextDouble() * (most - least);
        float hesitates = Slow(0.3f, 2.5f), startled = Slow(0.3f, 1.8f);
        var friend = new Runner(1, OutSide, [(InSide, 0), (InHall(cell), PoliceStation.FreeTakes + Slow(0, 1.2f)), .. west != split ? front : side]);
        var prisoner = new Runner(2, AtLock(cell), west ? front : side) { Speed = Slow(4.2f, 5.8f) };
        friend.Speed = Slow(4.2f, 5.8f);
        var noise = noisy ? new StationRound.Noise(StationRound.Ms(from), StationRound.At(from, 0, default).X) : default;
        bool open = false, sent = false, going = !noisy;
        float so = 0;
        for (var now = from; so < 50; now = now.AddSeconds(0.05), so += 0.05f)
        {
            var cop = StationRound.At(now, chases.LateBy(StationRound.Id), noise);
            going |= cop.Z < PoliceStation.HallAt - 1;
            if (going && (hesitates -= 0.05f) < 0 && !friend.Caught) friend.Go(0.05f);
            if (!open && friend.Next > 1)
            {
                // Done at the lock, and there goes the bell.
                open = true;
                chases.Send(cop, 1);
            }
            if (open && (startled -= 0.05f) < 0 && !prisoner.Caught) prisoner.Go(0.05f);
            Runner[] all = [friend, prisoner];
            var about = all.Where(r => !r.Caught && !r.Done).ToList();
            if (about.Count == 0) break;
            var seen = about.Where(r => PoliceStation.IsRestricted(r.At) && (r == friend || !PoliceStation.IsInCell(cell, r.At))).Select(r => (r.Id, r.At)).ToList();
            if (open && !sent && !PoliceStation.IsRestricted(prisoner.At))
            {
                sent = true;
                chases.Send(cop, 2);
            }
            chases.Run(now, false, [cop], seen, id => about.Find(r => r.Id == id)?.At, p => PoliceStation.IsSolid(p) && PoliceStation.GateAt(p) != PoliceStation.LobbyGate && !(open && PoliceStation.GateAt(p) == 1 << cell),
                id => all.First(r => r.Id == id).Caught = true, about.Select(r => (r.Id, r.At)).ToList(), _ => new Looks());
        }
        return ((friend is { Done: true, Caught: false } ? 1 : 0) + (prisoner is { Done: true, Caught: false } ? 1 : 0), prisoner is { Done: true, Caught: false });
    }

    [Test]
    public void ItsAGambleFromEveryCell()
    {
        const int tries = 100;
        for (int cell = 0; cell < PoliceStation.Cells; cell++)
        {
            int best = 0;
            var luck = new Random(7);
            foreach (bool noisy in new[] { false, true })
                foreach (bool split in new[] { false, true })
                {
                    int both = 0, prisoner = 0, nobody = 0;
                    for (int i = 0; i < tries; i++)
                    {
                        var (made, out_) = Break(Noon.AddSeconds(i * Whole / tries), cell, split, noisy, luck);
                        if (made == 2) both++;
                        if (out_) prisoner++;
                        if (made == 0) nobody++;
                    }
                    best = Math.Max(best, prisoner);
                    TestContext.Progress.WriteLine($"cell {cell + 1}, {(noisy ? "window first" : "straight in")}, {(split ? "splitting up" : "together")}: both {both}%, the prisoner {prisoner}%, nobody {nobody}%");
                }
            Assert.That(best, Is.InRange(20, 60), $"cell {cell + 1}: there's a way to do it, and it's no sure thing");
        }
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
        var far = Road.At(PoliceStation.VanAlong - 60, 4.75f);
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
        for (var began = Stopwatch.StartNew(); IsOpen(here = Here(mate, AtLock(3))); Thread.Sleep(250)) Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(PoliceStation.NoticedAfter + 5), "it's shut again after a while");
        var cell = Cell(here).Value;
        Assert.That((cell.GetProperty("fine").GetInt32(), cell.GetProperty("tries").GetInt32()), Is.EqualTo((150, PoliceStation.PickTries)));
        mate.Need("POST", "/station/pay");
        Assert.That(Cell(Here(mate, PoliceStation.WayOut)), Is.Null);
    }
}
