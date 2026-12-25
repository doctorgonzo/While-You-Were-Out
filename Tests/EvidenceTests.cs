using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The evidence room at the police station: getting tools back, and the cop who walks up and down there. (docs/plan-station.md, step 2)</summary>
public sealed class EvidenceTests
{
    static readonly DateTime Noon = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    static readonly Vector2 Hall = new(PoliceStation.RoomDoorX, PoliceStation.SideDoorZ), InHall = PoliceStation.SideDoor - new Vector2(0.8f, 0), OutHall = PoliceStation.SideDoor + new Vector2(0.9f, 0),
        InRoom = new(PoliceStation.RoomDoorX, PoliceStation.HallAt - 0.9f);

    [Test]
    public void TheirRoundNeverJumpsOrGoesThroughAWall()
    {
        for (int heard = 0; heard < 60; heard++)
        {
            var noise = default(StationRound.Noise);
            var last = StationRound.At(Noon, 0, noise);
            for (int i = 1; i < 1500; i++)
            {
                var now = Noon.AddSeconds(i * 0.1);
                if (i == 100 + heard * 7) noise = new StationRound.Noise(StationRound.Ms(now), StationRound.At(now, 0, noise).X);
                var cop = StationRound.At(now, 0, noise);
                Assert.That(Vector2.Distance(new(cop.X, cop.Z), new(last.X, last.Z)), Is.LessThan(0.3f), $"{heard} {i}");
                Assert.That(PoliceStation.IsSolid(new(cop.X, cop.Z)), Is.False, $"{heard} {i}");
                last = cop;
            }
        }
    }

    /// <summary>Goes along these at a run, and waits at each for this long. True if they got out of there.</summary>
    static bool Raid(DateTime from, StationRound.Noise noise, bool door, (Vector2 at, float waits)[] way, float speed = 4, bool climbs = false)
    {
        var chases = new StreetChases();
        bool caught = false;
        var at = way[0].at;
        int next = 0;
        float waited = 0;
        bool Solid(Vector2 p) => PoliceStation.IsSolid(p) || PoliceStation.IsInSideDoor(p) && !door && chases.Now.Count == 0;
        for (var now = from; !caught && (now - from).TotalSeconds < 60; now = now.AddSeconds(0.1))
        {
            if (next == way.Length) { if (chases.Now.All(c => c.GoingBack)) return true; }
            else if (Vector2.Distance(at, way[next].at) < 0.05f) { if ((waited += 0.1f) >= way[next].waits) (next, waited) = (next + 1, 0); }
            // Through the window's one move, and the rest is on foot.
            else if (climbs && at.X > PoliceStation.SideDoor.X != way[next].at.X > PoliceStation.SideDoor.X) at = way[next].at;
            else at += Vector2.Normalize(way[next].at - at) * Math.Min(speed * 0.1f, Vector2.Distance(at, way[next].at));
            var cop = StationRound.At(now, chases.LateBy(StationRound.Id), noise);
            chases.Run(now, false, [cop], PoliceStation.IsRestricted(at) ? [(1L, at)] : [], _ => at, Solid, _ => caught = true, [(1L, at)], _ => new Looks());
        }
        return !caught;
    }

    static readonly Vector2 Shelf = PoliceStation.Box + new Vector2(0, 0.9f), Away = PoliceStation.OutsideWindow + new Vector2(1, -25);

    [Test]
    public void TheWindowsAGambleThatPaysOffMoreOftenThanNot()
    {
        int out_ = 0, slow = 0;
        const int tries = 200;
        for (int i = 0; i < tries; i++)
        {
            var now = Noon.AddSeconds(i * 0.41);
            var noise = new StationRound.Noise(StationRound.Ms(now), StationRound.At(now, 0, default).X);
            (Vector2, float)[] Way(float holds) => [(PoliceStation.OutsideWindow, 0.4f), (PoliceStation.InsideWindow, 0.2f), (Shelf, holds), (PoliceStation.InsideWindow, 0.2f), (PoliceStation.OutsideWindow, 0), (Away, 0)];
            if (Raid(now, noise, false, Way(2.5f), climbs: true)) out_++;
            if (Raid(now, noise, false, Way(9), climbs: true)) slow++;
        }
        TestContext.Progress.WriteLine($"the window: {out_} of {tries} got out, and {slow} of the slow ones");
        Assert.That(out_, Is.InRange(tries * 0.55, tries * 0.95));
        Assert.That(slow, Is.LessThan(tries * 0.2), "it's no good hanging about");
    }

    [Test]
    public void ThePicksAreSafeForSomebodyWhoWatchesFirst()
    {
        int blind = 0, best = 0;
        const int tries = 200;
        var good = new List<int>();
        for (int i = 0; i < tries; i++)
        {
            var now = Noon.AddSeconds(i * 0.21);
            (Vector2, float)[] way = [(OutHall, 0), (InHall, 0), (Hall, 0), (InRoom, 0), (Shelf, 2.5f), (InRoom, 0), (Hall, 0), (InHall, 0), (OutHall, 0), (Away, 0)];
            if (Raid(now, default, true, way)) { blind++; good.Add(i); }
        }
        for (int i = 0, run = 0; i < tries; i++) best = Math.Max(best, run = good.Contains(i) ? run + 1 : 0);
        TestContext.Progress.WriteLine($"the door: {blind} of {tries} got out, with {best * 0.21f:0.0} seconds in a row to start in");
        Assert.That(blind, Is.InRange(tries * 0.15, tries * 0.7));
        Assert.That(best * 0.21f, Is.GreaterThan(3), "there's a moment to wait for");
    }

    [Test]
    public void TheyComeAfterSomebodyThroughBothDoors()
    {
        // Whoever's in the room and doesn't move is caught in there, and somebody who only just gets out has them coming out after.
        Assert.That(Raid(Noon, default, false, [(Shelf, 100)]), Is.False);
        var chases = new StreetChases();
        var at = Shelf;
        bool caught = false;
        var outside = false;
        for (var now = Noon; !caught && now < Noon.AddSeconds(40); now = now.AddSeconds(0.1))
        {
            var cop = new Officer { Id = StationRound.Id, Kind = PatrolKind.OnFoot, X = Hall.X, Z = Hall.Y, Yaw = 180 };
            chases.Run(now, false, [cop], [(1L, at)], _ => at, PoliceStation.IsSolid, _ => caught = true, [], _ => new Looks());
            if (chases.Now.Count > 0) at = PoliceStation.OutsideWindow + new Vector2(0.5f, 2.2f);
            outside |= chases.Now.Any(c => c.At.X > PoliceStation.SideDoor.X + 0.5f);
        }
        Assert.That(outside && caught, "out by the side door");
    }

    // The server

    static JsonElement Here(Player p, Vector2 at)
    {
        var (along, left) = Road.From(at.X, at.Y);
        return p.Need("POST", "/street/here", new { how = "foot", time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw = 90, pitch = 0, flags = 0, vanX = 40, vanZ = -3, vanYaw = 90, moves = 0 });
    }

    static JsonElement Try(Player boss, string what, string kind = null, bool on = false) => boss.Need("POST", "/operator/test", new { what, kind, n = 1, on });
    static string Belt(Player p) => p.Need("GET", "/money").GetProperty("belt").GetString();
    static bool HasBox(Player p) => Here(p, OutHall).GetProperty("station").GetProperty("box").GetBoolean();
    static string No(Player p, string path, object body = null) => p.Ask("POST", path, body) is var (status, text) && status == 400 ? text : throw new AssertionException($"{path} worked");

    [Test]
    public void ToolsGoInABoxAndComeBackOnce()
    {
        using var server = new TestServer();
        var (boss, friend) = (server.Join("Runs it"), server.Join("Friend"));
        Here(boss, OutHall);
        foreach (string tool in new[] { Toolbelt.Saw, Toolbelt.Brick, Toolbelt.Brick }) Try(boss, "tool", tool);
        Assert.That(Belt(boss), Is.EqualTo("brick 2,saw 1"));
        Assert.That(HasBox(boss), Is.False);
        Try(boss, "station");
        Assert.That(Belt(boss), Is.Empty);
        Assert.That(No(boss, "/station/take"), Does.Contain("locked up"));
        boss.Need("POST", "/station/pay");
        Assert.That(HasBox(boss) && !HasBox(friend));
        Assert.That(server.Sql("SELECT tools FROM evidence"), Has.Count.EqualTo(1));

        Here(boss, PoliceStation.OutsideWindow);
        Assert.That(No(boss, "/station/take"), Does.Contain("too far"), "not through the wall");
        Here(friend, Shelf);
        Assert.That(No(friend, "/station/take"), Does.Contain("nothing of yours"));
        // There's only room for some of it.
        foreach (string tool in new[] { Toolbelt.Plank, Toolbelt.Cutters }) Try(boss, "tool", tool);
        Here(boss, Shelf);
        boss.Need("POST", "/station/take");
        int Tools() { var all = new Dictionary<string, int>(); Toolbelt.Read(Belt(boss), all); return all.Values.Sum(); }
        Assert.That(Tools(), Is.EqualTo(4), Belt(boss));
        Assert.That(No(boss, "/station/take"), Does.Contain("no room"));
        Try(boss, "clear");
        boss.Need("POST", "/operator/test", new { what = "tool", kind = Toolbelt.Plank, n = -1, on = false });
        Here(boss, Shelf);
        boss.Need("POST", "/station/take");
        Assert.That(Belt(boss), Is.EqualTo("brick 2,saw 1,wire_cutters 1"));
        Assert.That(No(boss, "/station/take"), Does.Contain("nothing of yours"));
        Assert.That(server.Sql("SELECT * FROM evidence"), Is.Empty);
    }

    [Test]
    public void ABoxLastsADayAndThroughARestart()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        Here(boss, OutHall);
        Try(boss, "tool", Toolbelt.Saw);
        Try(boss, "station");
        boss.Need("POST", "/station/pay");
        server.Stop();
        server.Start();
        Assert.That(Here(boss, OutHall).GetProperty("station").GetProperty("hours").GetInt32(), Is.EqualTo(24));
        server.Stop();
        server.Sql("UPDATE evidence SET until = $0", DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1);
        server.Start();
        Assert.That(HasBox(boss), Is.False);
        Here(boss, Shelf);
        Assert.That(No(boss, "/station/take"), Does.Contain("nothing of yours"));
    }

    [Test]
    public void TheDoorTakesPicksAndTheWindowMakesANoise()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        JsonElement Station(Vector2 at) => Here(boss, at).GetProperty("station");
        Assert.That(Here(boss, Road.At(200, -4.75f)).GetProperty("station").ValueKind, Is.EqualTo(JsonValueKind.Null), "nobody's told from across town");
        Assert.That(No(boss, "/station/open", new { what = "door" }), Does.Contain("too far"));
        Station(OutHall);
        Assert.That(No(boss, "/station/open", new { what = "door" }), Does.Contain("lock picks"));
        Try(boss, "tool", Toolbelt.Picks);
        boss.Need("POST", "/station/open", new { what = "door" });
        Assert.That(Belt(boss), Is.Empty, "that's one set used up, as on a job");
        Assert.That(Station(OutHall).GetProperty("door").GetBoolean());
        Assert.That(No(boss, "/station/open", new { what = "window" }), Does.Contain("too far"));
        Station(PoliceStation.OutsideWindow);
        boss.Need("POST", "/station/open", new { what = "window" });
        var after = Station(PoliceStation.OutsideWindow);
        long noise = after.GetProperty("noise").GetInt64();
        Assert.That(after.GetProperty("window").GetBoolean() && noise > 0);
        boss.Need("POST", "/station/open", new { what = "window" });
        Assert.That(Station(PoliceStation.OutsideWindow).GetProperty("noise").GetInt64(), Is.EqualTo(noise), "it's broken already");
    }

    [Test]
    public void SomebodySeenBackThereIsBustedAndTheirBoxStays()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        Here(boss, OutHall);
        Try(boss, "tool", Toolbelt.Saw);
        Try(boss, "station");
        boss.Need("POST", "/station/pay");
        Try(boss, "tool", Toolbelt.Brick);
        server.Sql("UPDATE money SET bounty = 70 WHERE account = $0", boss.Id);
        JsonElement here = default;
        // In the lobby it's nobody's business.
        for (var began = Stopwatch.StartNew(); began.Elapsed.TotalSeconds < 3; Thread.Sleep(150)) Assert.That(Here(boss, PoliceStation.WayOut).GetProperty("heat").GetInt32(), Is.LessThan(3));
        int most = 0;
        for (var began = Stopwatch.StartNew(); began.Elapsed.TotalSeconds < 45; Thread.Sleep(150))
        {
            here = Here(boss, Hall - new Vector2(2, 0));
            most = Math.Max(most, here.GetProperty("heat").GetInt32());
            if (here.GetProperty("cell").ValueKind == JsonValueKind.Object) break;
        }
        Assert.That(here.GetProperty("cell").ValueKind, Is.EqualTo(JsonValueKind.Object), "locked up again");
        Assert.That(server.Sql("SELECT busts FROM money WHERE account = $0", boss.Id)[0][0], Is.EqualTo(1L));
        Assert.That(server.Sql("SELECT tools FROM evidence ORDER BY id").Select(r => (string)r[0]), Is.EqualTo(new[] { "saw 1", "brick 1" }));
        Assert.That(server.Sql("SELECT bounty FROM money WHERE account = $0", boss.Id)[0][0], Is.EqualTo(0L), "any arrest settles a bounty");
        Assert.That(boss.Need("GET", "/money").GetProperty("news").GetString(), Does.Contain("The police got the $70 on your head"));
    }
}
