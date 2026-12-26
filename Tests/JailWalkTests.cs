using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>A cop walking somebody to their cell, and back out when they're let go. (docs/plan-seamless.md, step 4)</summary>
public sealed class JailWalkTests
{
    static bool IsFine(Vector2 at) => !Jail.Building.IsSolid(at) || Jail.Building.GateAt(at) >= 0;

    static void Check(JailWalk walk, string what, float ends)
    {
        var (was, cop) = (walk.At(0).at, walk.CopAt(0).at);
        for (float s = 0; s < walk.Over; s += 0.05f)
        {
            var (at, copAt) = (walk.At(s).at, walk.CopAt(s).at);
            string when = $"{what}, {s:0.0} of {walk.Takes:0.0} seconds, at {at - Jail.Building.Middle}, cop at {copAt - Jail.Building.Middle}";
            Assert.That(Vector2.Distance(was, at), Is.LessThan(JailWalk.Speed * 0.05f + 0.02f), when);
            Assert.That(Vector2.Distance(cop, copAt), Is.LessThan(JailWalk.Speed * 0.05f + 0.05f), when);
            // Getting up off the bunk is the only time they're anywhere there isn't room to stand.
            if (s > 2 && s < walk.Takes - ends) Assert.That(IsFine(at), when);
            Assert.That(IsFine(copAt), when);
            if (Jail.Building.GateAt(at) is >= 0 and var gate && s < walk.Takes - 0.1f) Assert.That(walk.Opens(gate, s), when + ", through " + Jail.Building.Doors.First(d => d.Gate == gate).Name);
            if (Jail.Building.GateAt(copAt) is >= 0 and var through) Assert.That(walk.Opens(through, s), when + ", the cop, through " + Jail.Building.Doors.First(d => d.Gate == through).Name);
            if (s > 0.5f && s < walk.Takes - 1.5f && !(walk.IsOut && s < JailWalk.Comes + 2)) Assert.That(Vector2.Distance(at, copAt), Is.InRange(0.5f, 3f), when);
            (was, cop) = (at, copAt);
        }
        for (int gate = 0; gate < Jail.Cells + 3; gate++) Assert.That(walk.Opens(gate, walk.Over + 1), Is.False, what);
    }

    [Test]
    public void EveryWalkGetsThere()
    {
        var car = JailWalk.FromCar(new JailRide(Road.Lot(63).at));
        foreach (int cell in Enumerable.Range(0, Jail.Cells + 1))
            for (int spot = 0; spot < 3; spot++)
            {
                var (walkIn, walkOut) = (new JailWalk(car, cell, spot, false), new JailWalk(Jail.InCell(cell, spot), cell, spot, true));
                Assert.That(Vector2.Distance(walkIn.At(walkIn.Takes).at, Jail.InCell(cell, spot)), Is.LessThan(0.001f));
                Assert.That(Vector2.Distance(walkOut.At(walkOut.Takes).at, Jail.WayOut), Is.LessThan(0.001f));
                Check(walkIn, $"in to {Jail.NameOf(cell)}", 0.3f);
                Check(walkOut, $"out of {Jail.NameOf(cell)}", 0);
                if (cell == Jail.Solitary) continue;
                Assert.That(walkIn.Takes, Is.InRange(12, 32), Jail.NameOf(cell));
                Assert.That(walkOut.Takes, Is.InRange(8, 32), Jail.NameOf(cell));
                Assert.That(Vector2.Distance(walkIn.CopAt(walkIn.Takes).at, Jail.InCell(cell, spot)), Is.GreaterThan(1), "they aren't locked in with them");
                Assert.That(Jail.IsInCell(cell, walkIn.CopAt(walkIn.Takes).at), Is.False);
            }
    }

    // On the server

    static readonly string[] On = ["--jailWalk", "true"], Both = ["--jailWalk", "true", "--jailRide", "true"];
    static readonly Vector2 AtTheDoor = Jail.DoorOut - new Vector2(0, 3);
    static readonly Vector2 OutFront = Jail.WayOut - new Vector2(0, 8); // a friend who came any further in would be arrested too, whenever a cop looked

    static JsonElement Here(Player p, Vector2 at)
    {
        var (along, left) = Road.From(at.X, at.Y);
        return p.Need("POST", "/street/here", new { how = "foot", time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw = 90, pitch = 0, flags = 0, vanX = 40, vanZ = -3, vanYaw = 90, moves = 0 });
    }

    static JsonElement? Get(JsonElement here, string what) => here.GetProperty(what) is { ValueKind: JsonValueKind.Object } it ? it : null;
    static JsonElement? Seen(JsonElement here, int key) => here.GetProperty("others").EnumerateArray().Where(o => o.GetProperty("key").GetInt32() == key).Select(o => (JsonElement?)o).SingleOrDefault();
    static JsonElement? Mine(JsonElement here) => here.GetProperty("walks").EnumerateArray().Where(w => w.GetProperty("mine").GetBoolean()).Select(w => (JsonElement?)w).SingleOrDefault();
    static Vector2 At(JsonElement o) => Road.At(o.GetProperty("x").GetSingle(), o.GetProperty("z").GetSingle());
    static int Seconds(JsonElement here) => Get(here, "cell").Value.GetProperty("seconds").GetInt32();
    static void Arrest(Player p, bool first = false) => p.Need("POST", "/operator/test", new { what = "station", kind = (string)null, n = 0, on = first });

    static JailWalk Way(JsonElement w) => new(new(w.GetProperty("fromX").GetSingle(), w.GetProperty("fromZ").GetSingle()), w.GetProperty("cell").GetInt32(), w.GetProperty("spot").GetInt32(), w.GetProperty("isOut").GetBoolean());

    static void EverybodyRunsIt(TestServer server)
    {
        server.Stop();
        File.WriteAllLines(Path.Combine(server.Folder, "operators.txt"), server.Sql("SELECT provider, subject FROM accounts").Select(r => $"{r[0]}:{r[1]}"));
        server.Start();
    }

    /// <summary>Goes along with them till they're there, with a friend watching the whole way.</summary>
    static void Follow(Player boss, Player friend, int key, Vector2 says, bool isOut)
    {
        var began = Stopwatch.StartNew();
        int looks = 0;
        for (Vector2? was = null; ; Thread.Sleep(100))
        {
            Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(45), "never got there");
            if (Mine(Here(boss, says)) is not { } mine) break;
            Assert.That(mine.GetProperty("isOut").GetBoolean(), Is.EqualTo(isOut));
            var walk = Way(mine);
            float so = mine.GetProperty("so").GetSingle();
            if (looks == 5)
            {
                Assert.That(boss.Ask("POST", "/station/pay").status, Is.EqualTo(isOut ? 204 : 400));
                Assert.That(boss.Ask("POST", $"/street/{friend.Lot}/rob", new { kind = 0 }).text, Does.Contain("locked up"));
            }
            var at = walk.At(so).at;
            var theirs = Here(friend, OutFront);
            if (so > walk.Takes - 1) continue; // it could get there between one look and the next
            var them = Seen(theirs, key);
            Assert.That(them, Is.Not.Null, $"out of sight after {so:0.0} seconds");
            Assert.That(them.Value.GetProperty("how").GetString(), Is.EqualTo("foot"));
            Assert.That(Vector2.Distance(At(them.Value), at), Is.LessThan(2), $"{so:0.0} seconds");
            Assert.That(theirs.GetProperty("walks").EnumerateArray().Any(w => w.GetProperty("key").GetInt32() == key && !w.GetProperty("mine").GetBoolean()));
            if (was is { } before) Assert.That(Vector2.Distance(before, At(them.Value)), Is.LessThan(3), "a jump");
            was = At(them.Value);
            looks++;
        }
        Assert.That(looks, Is.GreaterThan(30));
    }

    [Test]
    public void AFriendSeesThemWalkedInAndOut()
    {
        using var server = new TestServer(null, On);
        var (boss, friend) = (server.Join("Runs it"), server.Join("Friend"));
        Here(boss, AtTheDoor);
        int key = Here(friend, AtTheDoor).GetProperty("others")[0].GetProperty("key").GetInt32();
        Arrest(boss, first: true);
        Assert.That(Seconds(Here(boss, AtTheDoor)), Is.InRange(Jail.FirstSentence - 2, Jail.FirstSentence));
        Follow(boss, friend, key, AtTheDoor, false);
        // The first time's so short that it's about over by now, and there's still a bit of it to do.
        var here = Here(boss, AtTheDoor);
        int cell = Get(here, "cell").Value.GetProperty("cell").GetInt32();
        Assert.That(Seconds(here), Is.InRange(2, 10));
        Assert.That(Jail.IsInCell(cell, At(Seen(Here(friend, OutFront), key).Value)));
        Assert.That(Here(friend, OutFront).GetProperty("walks").GetArrayLength(), Is.EqualTo(1), "the cop's still on the way back");
        // Then they come for them, without anybody pressing anything.
        var spot = Jail.InCell(cell, 0);
        for (var began = Stopwatch.StartNew(); Mine(Here(boss, spot)) == null; Thread.Sleep(100)) Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(12), "nobody came");
        Follow(boss, friend, key, spot, true);
        Assert.That(Get(Here(boss, Jail.WayOut), "cell"), Is.Null);
        Assert.That(Vector2.Distance(At(Seen(Here(friend, OutFront), key).Value), Jail.WayOut), Is.LessThan(0.1f));
        Assert.That(server.Said, Does.Not.Contain("jumped from"), "being walked out isn't cheating");
    }

    [Test]
    public void ItCarriesOnFromTheRide()
    {
        using var server = new TestServer(null, Both);
        var (boss, friend) = (server.Join("Runs it"), server.Join("Friend"));
        EverybodyRunsIt(server);
        var near = Road.Lot(63).at;
        Here(boss, near);
        Here(friend, near + new Vector2(3, 0));
        Arrest(boss);
        Arrest(friend);
        var began = Stopwatch.StartNew();
        JsonElement here = default;
        for (; Get(here = Here(boss, near), "ride") != null; Thread.Sleep(100)) { Here(friend, near); Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(40)); }
        Assert.That(Mine(here), Is.Not.Null, "a gap between the car and the walk");
        var walk = Way(Mine(here).Value);
        Assert.That(Vector2.Distance(walk.At(0).at, Jail.DoorOut), Is.LessThan(25));
        var second = Mine(Here(friend, near));
        Assert.That(second, Is.Not.Null);
        Assert.That(Math.Abs(second.Value.GetProperty("so").GetSingle() - Mine(Here(boss, near)).Value.GetProperty("so").GetSingle()), Is.InRange(1, 2.5), "they'd be on top of each other");
        Assert.That(boss.Ask("POST", "/station/pay"), Is.EqualTo((400, "\"Not until you get there.\"")));

        // Quitting on the way in is no way out: they're in the cell when they're back, and there's nobody with them.
        Thread.Sleep(11000);
        here = Here(boss, near);
        Assert.That(Mine(here), Is.Null);
        Assert.That(Get(here, "cell"), Is.Not.Null);
        boss.Need("POST", "/station/pay");
        // On the way out, they're out.
        Assert.That(Mine(Here(boss, near)), Is.Not.Null);
        Thread.Sleep(11000);
        here = Here(boss, near);
        Assert.That(Mine(here), Is.Null);
        Assert.That(Get(here, "cell"), Is.Null);
    }

    [Test]
    public void ItsOffUntilTheGameCanShowIt()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        Here(boss, AtTheDoor);
        Arrest(boss);
        var here = Here(boss, AtTheDoor);
        Assert.That(here.GetProperty("walks").GetArrayLength(), Is.Zero);
        Assert.That(Get(here, "cell"), Is.Not.Null);
        boss.Need("POST", "/station/pay");
        Assert.That(Get(Here(boss, AtTheDoor), "cell"), Is.Null);
    }
}
