using System.Diagnostics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>How hard the server works with a street full of people. It proves nothing by itself, so it only runs when it's asked for by name.</summary>
[Explicit]
public sealed class LoadTests
{
    const int People = 20, Seconds = 8, WarmUp = 8, Tags = 60;

    [Test]
    public void AStreetFullOfPeople()
    {
        using var server = new TestServer(null, "--testTraffic", "true");
        var players = Enumerable.Range(0, People).Select(i => server.Join($"Walker {i}")).ToList();
        foreach (var p in players) p.MoveIn(HouseFile.Write(StandIns.For(p.Lot)));
        for (int i = 0; i < Tags; i++)
            server.Sql("INSERT INTO graffiti (lot, piece, x, y, z, yaw, scale, inside, account, at) VALUES ($0, 0, 4, 1.4, 0, 0, 1, 0, $1, $2)", players[i % People].Lot, players[0].Id, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        server.Stop();
        server.Start(); // it only reads what's on the walls as it starts

        void Walk(Player p, int i, int n)
        {
            var at = Road.Lot(p.Lot).at;
            var (along, left) = Road.From(at.X, at.Y);
            p.Need("POST", "/street/here", new { how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = along + n % 40 * 0.1f, y = 0, z = left < 0 ? -4.5f : 4.5f, yaw = 0, pitch = 0, flags = 0, vanX = along + i * 0.01f, vanZ = left < 0 ? -3 : 3, vanYaw = 90 });
        }
        for (int i = 0; i < People; i++) Walk(players[i], i, 0);

        double before = 0;
        var took = new System.Collections.Concurrent.ConcurrentBag<double>();
        var began = Stopwatch.StartNew();
        var walking = players.Select((p, i) => new Thread(() =>
        {
            for (int n = 0; began.Elapsed.TotalSeconds < WarmUp + Seconds; n++)
            {
                var one = Stopwatch.StartNew();
                Walk(p, i, n);
                if (began.Elapsed.TotalSeconds > WarmUp) took.Add(one.Elapsed.TotalMilliseconds);
                Thread.Sleep(Math.Max(0, 100 - (int)one.Elapsed.TotalMilliseconds));
            }
        })).ToList();
        walking.ForEach(t => t.Start());
        Thread.Sleep(WarmUp * 1000); // it compiles itself as it goes, and that is not what this is about
        before = server.CpuSeconds;
        walking.ForEach(t => t.Join());
        double cpu = server.CpuSeconds - before;
        var sorted = took.Order().ToList();
        TestContext.Out.WriteLine($"/street/here: {sorted.Count} in {Seconds} s, {cpu:0.00} s of processor, {cpu / sorted.Count * 1000:0.00} ms each. Middle {sorted[sorted.Count / 2]:0.0} ms, slowest 1% {sorted[sorted.Count * 99 / 100]:0.0} ms");


        foreach (var (path, times) in new[] { ("/graffiti", 20), ("/street", 20), ("/me", 100) })
        {
            before = server.CpuSeconds;
            var one = Stopwatch.StartNew();
            int bytes = 0;
            for (int i = 0; i < times; i++) bytes = players[i % People].Ask("GET", path).text.Length;
            TestContext.Out.WriteLine($"{path}: {one.Elapsed.TotalMilliseconds / times:0.0} ms, {(server.CpuSeconds - before) / times * 1000:0.0} ms of processor, {bytes / 1024} KB");
        }
    }
}
