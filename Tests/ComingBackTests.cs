using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Somebody whose game went quiet is back just as they'd have set off without them. (docs/plan-seamless.md)</summary>
public sealed class ComingBackTests
{
    const int People = 30;
    const float GetsIn = 2.5f, Left = 2.95f;

    sealed class Quitter(Player who, Vector2 stands, (Vector2 at, float yaw) van, string how)
    {
        public readonly Player Who = who;
        public Vector2 Stands = stands;
        public (Vector2 at, float yaw) Van = van;
        public readonly string How = how;
        public int Key, Moves;
        public float Away; // seconds
        public double Back = double.MaxValue; // when the server had answered them again
        public JsonElement Says() => Here(Who, Stands, Van, How, Moves);

        /// <summary>If there was a van there already, theirs is in the nearest free spot, and so are they.</summary>
        public void Parks()
        {
            if (Says().GetProperty("put") is not { ValueKind: JsonValueKind.Object } put) return;
            var spot = Road.At(put.GetProperty("x").GetSingle(), put.GetProperty("z").GetSingle());
            (Stands, Van, Moves) = (Stands + spot - Van.at, (spot, put.GetProperty("yaw").GetSingle()), put.GetProperty("moves").GetInt32());
            Says();
        }
    }

    static JsonElement Here(Player p, Vector2 stands, (Vector2 at, float yaw) van, string how, int moves = 0)
    {
        var (x, z) = Road.From(stands.X, stands.Y);
        var (vanX, vanZ) = Road.From(van.at.X, van.at.Y);
        return p.Need("POST", "/street/here", new { how, time = Environment.TickCount64 / 1000.0, x, y = 0, z, yaw = 0, pitch = 0, flags = 0, vanX, vanZ, vanYaw = van.yaw, moves });
    }

    /// <summary>A street full of them, back a tenth of a second apart: a third at the wheel, a third on their way over to it, and a third who've only just got in.</summary>
    [Test]
    public void WhoeversBackIsNeverDrivenOffOrMissing()
    {
        using var server = new TestServer();
        var spots = Enumerable.Range(0, 60).Select(i => (along: 4 + i / 2 * 8f, left: i % 2 == 0 ? Left : -Left)).Where(s => Road.SideAt(s.along) == null).Take(People).ToList();
        Assert.That(spots, Has.Count.EqualTo(People));
        float middle = (spots[0].along + spots[^1].along) / 2;
        var quitters = new List<Quitter>();
        for (int i = 0; i < People; i++)
        {
            if (i % 12 == 11) // only so many can move in at once
            {
                server.Stop();
                server.Start();
            }
            var (along, left) = spots[i];
            var van = (at: Road.At(along, left), yaw: Road.Turned(along, left > 0 ? 270 : 90));
            bool drives = i % 3 == 0;
            var stands = drives ? van.at : Road.At(along, left > 0 ? 5.5f : -5.5f);
            float turn = (i / 3 - 3) * 0.1f, over = Departure.ToVan(stands, van.at, van.yaw).Takes;
            quitters.Add(new Quitter(server.Join($"P{i}"), stands, van, drives ? "van" : "foot") { Away = Departure.Stands + turn + (i % 3 == 2 ? over + GetsIn + 0.2f : 0) });
        }
        var watcher = server.Join("Watcher");
        var eyes = Road.At(middle, 0);
        var mine = (at: Road.At(spots[^1].along + 12, Left), yaw: Road.Turned(spots[^1].along + 12, 270));
        foreach (var q in quitters) q.Parks();
        JsonElement[] Others() => [.. Here(watcher, eyes, mine, "foot").GetProperty("others").EnumerateArray()];
        static Vector2 VanOf(JsonElement o) => Road.At(o.GetProperty("vanX").GetSingle(), o.GetProperty("vanZ").GetSingle());
        var first = Others();
        foreach (var q in quitters)
            Assert.That(first.Count(o => Vector2.Distance(VanOf(o), q.Van.at) < 0.5f), Is.EqualTo(1), $"{q.How} at {q.Van.at}. The watcher sees {first.Length}: {string.Join(" ", first.Select(o => $"{o.GetProperty("how").GetString()}{VanOf(o)}"))}");
        foreach (var q in quitters) q.Key = first.Single(o => Vector2.Distance(VanOf(o), q.Van.at) < 0.5f).GetProperty("key").GetInt32();

        var clock = Stopwatch.StartNew();
        double ends = quitters.Max(q => q.Away) + 8;
        var trouble = new ConcurrentQueue<string>();
        var threads = quitters.Select(q => new Thread(() =>
        {
            try
            {
                for (int i = 0; i < 5; i++, Thread.Sleep(100)) q.Says();
                q.Says();
                double went = clock.Elapsed.TotalSeconds;
                Thread.Sleep(TimeSpan.FromSeconds(Math.Max(0, went + q.Away - clock.Elapsed.TotalSeconds)));
                q.Says();
                Volatile.Write(ref q.Back, clock.Elapsed.TotalSeconds);
                for (; clock.Elapsed.TotalSeconds < ends; Thread.Sleep(100)) q.Says();
            }
            catch (Exception e)
            {
                trouble.Enqueue(e.Message);
            }
        })).ToList();
        threads.ForEach(t => t.Start());
        var wrong = new List<string>();
        var moved = new HashSet<int>();
        int looks = 0;
        for (; clock.Elapsed.TotalSeconds < ends; Thread.Sleep(40), looks++)
        {
            double asked = clock.Elapsed.TotalSeconds;
            var seen = Others();
            foreach (var q in quitters)
            {
                var them = seen.Where(o => o.GetProperty("key").GetInt32() == q.Key).ToArray();
                string who = $"{q.How}, away {q.Away:0.0} s, seen at {asked:0.00}, back at {(q.Back < 1e9 ? q.Back : -1):0.00}";
                if (them.Length != 1 || them[0].GetProperty("how").GetString() == "in")
                {
                    wrong.Add($"there {them.Length} times: {who}");
                    continue;
                }
                bool isAsTheyLeftIt = Vector2.Distance(VanOf(them[0]), q.Van.at) < 0.05f && them[0].GetProperty("how").GetString() == q.How;
                if (!isAsTheyLeftIt) moved.Add(q.Key);
                if (asked > Volatile.Read(ref q.Back) && (!isAsTheyLeftIt || them[0].GetProperty("away").GetBoolean())) wrong.Add($"still going: {who}, now {them[0].GetProperty("how").GetString()}, {Vector2.Distance(VanOf(them[0]), q.Van.at):0.00} m off");
            }
        }
        threads.ForEach(t => t.Join());
        TestContext.Out.WriteLine($"{looks} looks. {moved.Count} of {People} had set off, or were at the wheel, before they were back.");
        Assert.That(trouble, Is.Empty);
        Assert.That(wrong, Is.Empty, string.Join("\n", wrong.Take(12)));
        Assert.That(moved, Has.Count.InRange(5, People - 5), "none of them were near enough to setting off to prove anything");
    }
}
