using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The evidence room at the jail: getting tools back, and the cop who comes to see what the noise was. (docs/plan-station.md, step 2)</summary>
public sealed class EvidenceTests
{
    static readonly DateTime Noon = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    static readonly Vector2 Hall = Jail.EvidenceDoor + new Vector2(0, 2.4f), InHall = Jail.EastSideDoor - new Vector2(1.1f, 0), OutHall = Jail.EastSideDoor + new Vector2(1.2f, 0), Shelf = Jail.AtBox;

    [Test]
    public void TheirRoundsNeverJumpOrGoThroughAWall()
    {
        for (int heard = 0; heard < 60; heard++)
            foreach (int id in new[] { JailRound.Block, JailRound.Hall })
            {
                var noise = default(JailRound.Noise);
                var last = JailRound.At(id, Noon, 0, noise);
                for (int i = 1; i < 2500; i++)
                {
                    var now = Noon.AddSeconds(i * 0.1);
                    if (i == 100 + heard * 17) noise = JailRound.Noise.Now(now, 0);
                    var cop = JailRound.At(id, now, 0, noise);
                    Assert.That(Vector2.Distance(new(cop.X, cop.Z), new(last.X, last.Z)), Is.LessThan(0.55f), $"{id} {heard} {i}");
                    Assert.That(Jail.Building.IsSolid(new(cop.X, cop.Z)), Is.False, $"{id} {heard} {i}");
                    last = cop;
                }
            }
    }

    /// <summary>In to the boxes, a while there, and out again the same way, at a run. True if they got out of there.</summary>
    static bool Raid(DateTime from, JailRound.Noise noise, bool window, float holds, float speed = 4)
    {
        var chases = new StreetChases();
        bool caught = false;
        Vector2 outside = window ? Jail.OutsideWindow : OutHall, away = JailRuns.On(window ? 34 : 55, -45);
        // Through the window's one move, and the rest is on foot.
        List<Vector2> goes = JailRuns.Path(window ? Jail.InsideWindow : OutHall, Shelf), comes = JailRuns.Path(Shelf, window ? Jail.InsideWindow : OutHall);
        float starts = window ? 0.4f : 0, there = starts + JailRuns.Long(goes) / speed, leaves = there + holds, back = leaves + JailRuns.Long(comes) / speed, gone = back + (window ? 0.2f : 0);
        for (var now = from; !caught && (now - from).TotalSeconds < 90; now = now.AddSeconds(0.1))
        {
            float so = (float)(now - from).TotalSeconds;
            if (so > gone && chases.Now.All(c => c.GoingBack)) return true;
            var at = so < starts ? outside : so < leaves ? JailRuns.Along(goes, (so - starts) * speed, out _) : so < gone ? JailRuns.Along(comes, (so - leaves) * speed, out _)
                : Vector2.Lerp(outside, away, Math.Min(1, (so - gone) * speed / Vector2.Distance(outside, away)));
            chases.Run(now, false, JailRuns.Cops(now, chases, noise), Jail.IsRestricted(at) ? [(1L, at)] : [], _ => at, p => Jail.IsSolid(p, 0, window && chases.Now.Count == 0 ? 0 : -1), _ => caught = true, [(1L, at)], _ => new Looks());
        }
        return !caught;
    }

    [Test]
    public void TheWindowsAGambleThatPaysOffMoreOftenThanNot()
    {
        int out_ = 0, slow = 0;
        const int tries = 200;
        for (int i = 0; i < tries; i++)
        {
            var now = Noon.AddSeconds(i * 0.61);
            var noise = JailRound.Noise.Now(now, 0);
            if (Raid(now, noise, true, 2.5f)) out_++;
            if (Raid(now, noise, true, 9)) slow++;
        }
        TestContext.Progress.WriteLine($"the window: {out_} of {tries} got out, and {slow} of the slow ones");
        Assert.That(out_, Is.InRange(tries * 0.63, tries * 0.74), "it was 137 of 200 at the old station");
        Assert.That(slow, Is.LessThan(tries * 0.2), "it's no good hanging about");
    }

    [Test]
    public void ThePicksAreSafeForSomebodyWhoWatchesFirst()
    {
        int blind = 0, best = 0, run = 0;
        const int tries = 400;
        const float apart = 0.31f;
        for (int i = 0; i < tries; i++)
        {
            bool out_ = Raid(Noon.AddSeconds(i * apart), default, false, 2.5f);
            if (out_) blind++;
            best = Math.Max(best, run = out_ ? run + 1 : 0);
        }
        TestContext.Progress.WriteLine($"the east door: {blind} of {tries} got out, with {best * apart:0.0} seconds in a row to start in");
        Assert.That(blind, Is.InRange(tries * 0.15, tries * 0.5));
        Assert.That(best * apart, Is.GreaterThan(3), "there's a moment to wait for");
    }

    [Test]
    public void TheyComeAfterSomebodyThroughBothDoors()
    {
        // Whoever's in the room and doesn't move is caught in there, and somebody who only just gets out has them coming out after.
        Assert.That(Raid(Noon, default, false, 100), Is.False);
        var chases = new StreetChases();
        var at = Shelf;
        bool caught = false, outside = false;
        for (var now = Noon; !caught && now < Noon.AddSeconds(60); now = now.AddSeconds(0.1))
        {
            var cop = new Officer { Id = JailRound.Hall, Kind = PatrolKind.OnFoot, X = Hall.X, Z = Hall.Y, Yaw = 180 };
            chases.Run(now, false, [cop], [(1L, at)], _ => at, p => Jail.IsSolid(p, 0, Jail.SideDoors), _ => caught = true, [], _ => new Looks());
            if (chases.Now.Count > 0) at = OutHall + new Vector2(0.5f, 2.2f);
            outside |= chases.Now.Any(c => c.At.X > Jail.EastSideDoor.X + 0.5f);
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

        Here(boss, Jail.OutsideWindow);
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
        Assert.That(Station(OutHall).GetProperty("gates").GetInt32() & ~(Jail.TruckGate | Jail.Dock), Is.EqualTo(Jail.EastDoor), "only that one, whatever the laundry truck's opened");
        Assert.That(No(boss, "/station/open", new { what = "window" }), Does.Contain("too far"));
        Station(Jail.OutsideWindow);
        boss.Need("POST", "/station/open", new { what = "window" });
        var after = Station(Jail.OutsideWindow);
        long noise = after.GetProperty("noise").GetInt64();
        Assert.That(after.GetProperty("window").GetBoolean() && noise > 0);
        boss.Need("POST", "/station/open", new { what = "window" });
        Assert.That(Station(Jail.OutsideWindow).GetProperty("noise").GetInt64(), Is.EqualTo(noise), "it's broken already");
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
        for (var began = Stopwatch.StartNew(); began.Elapsed.TotalSeconds < 3; Thread.Sleep(150)) Assert.That(Here(boss, Jail.WayOut).GetProperty("heat").GetInt32(), Is.LessThan(3));
        int most = 0;
        for (var began = Stopwatch.StartNew(); began.Elapsed.TotalSeconds < JailRound.Whole(JailRound.Hall) + 15; Thread.Sleep(150)) // they come by once a round
        {
            here = Here(boss, JailRuns.On(20, -18.5f));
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
