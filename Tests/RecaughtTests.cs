using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Somebody who got out of the jail and is caught too far away to be walked back goes back in a police car.</summary>
public sealed class RecaughtTests
{
    static readonly Vector2 Far = Road.At(Jail.VanAlong - 125, 4.75f);

    static JsonElement Here(Player p, Vector2 at, bool busy = false, string how = "foot", Vector2? van = null, float yaw = 90)
    {
        var (along, left) = Road.From(at.X, at.Y);
        var (vanX, vanZ) = van is { } its ? Road.From(its.X, its.Y) : (40, -3);
        return p.Need("POST", "/street/here", new { how, time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw, pitch = 0, flags = busy ? (int)RobberFlags.Swinging : 0, vanX, vanZ, vanYaw = yaw, moves = 0 });
    }

    static JsonElement? Get(JsonElement here, string what) => here.GetProperty(what) is { ValueKind: JsonValueKind.Object } it ? it : null;
    static int Int(JsonElement o, string what) => o.GetProperty(what).GetInt32();

    static void Wait(Func<bool> until, double most, string why)
    {
        for (var began = Stopwatch.StartNew(); !until(); Thread.Sleep(100)) Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(most), why);
    }

    /// <summary>Everybody's locked up in B11, over $150, and somebody free pulls the lever.</summary>
    static Player[] Opened(TestServer server, int many)
    {
        var all = Enumerable.Range(0, many).Select(i => server.Join($"Runs it {i}")).ToArray();
        var free = server.Join("Out there");
        server.Stop();
        File.WriteAllLines(Path.Combine(server.Folder, "operators.txt"), server.Sql("SELECT provider, subject FROM accounts").Select(r => $"{r[0]}:{r[1]}"));
        for (int i = 0; i < many; i++) server.Sql("INSERT INTO lockup VALUES ($0, 150, 0, 22, $1, 100)", all[i].Id, i);
        server.Start();
        foreach (var p in all) Here(p, Vector2.Zero);
        var lever = JailRuns.On(0.55f, -9);
        void Look()
        {
            foreach (var p in all) Here(p, Jail.InCell(22, 0));
        }
        Wait(() =>
        {
            Look();
            return !JailRuns.Notices(DateTime.UtcNow, lever) && !JailRuns.Notices(DateTime.UtcNow.AddSeconds(0.7), lever);
        }, 60, "never quiet");
        Here(free, lever);
        Assert.That(free.Ask("POST", "/station/open", new { what = "lever" }).status, Is.EqualTo(204));
        Here(free, Road.At(400, 4));
        // Nobody's near the way out.
        Wait(() =>
        {
            Look();
            return JailRuns.Cops(DateTime.UtcNow, null).All(c => Vector2.Distance(new(c.X, c.Z), Jail.LobbyGateAt) > 24);
        }, 40, "the officer never went away");
        return all;
    }

    /// <summary>Out of the front, with a cop on each of them, and then off down the road, where they stand and wait.</summary>
    static JsonElement[] Caught(Player[] all)
    {
        Vector2 By(int i, Vector2 at) => at + new Vector2(2 * i, 0);
        foreach (var p in all) Here(p, Jail.OutsideCell(22));
        foreach (var p in all) Here(p, JailRuns.InLobby);
        foreach (var p in all) Here(p, JailRuns.OutFront);
        for (int i = 0; i < all.Length; i++) Here(all[i], By(i, Far));
        foreach (var p in all) p.Need("POST", "/operator/test", new { what = "cop", kind = "foot", n = 0, on = true });
        var last = new JsonElement[all.Length];
        Wait(() =>
        {
            for (int i = 0; i < all.Length; i++) last[i] = Here(all[i], By(i, Far));
            return last.All(h => Get(h, "cell") is { } cell && !cell.GetProperty("open").GetBoolean());
        }, 40, "never caught");
        return last;
    }

    static void IsOwed(JsonElement here)
    {
        var cell = Get(here, "cell").Value;
        Assert.That((Int(cell, "fine"), Int(cell, "tries")), Is.EqualTo((150 + 75, Jail.PickTries - 1)));
        Assert.That(Int(cell, "seconds"), Is.InRange(Jail.Sentence - 3, Jail.Sentence), "all of it, from the start");
    }

    [Test]
    public void SomebodyCaughtDownTheRoadRidesBack()
    {
        using var server = new TestServer(null, "--jailRide", "true");
        var boss = Opened(server, 1);
        var here = Caught(boss)[0];
        IsOwed(here);
        Assert.That(Get(here, "ride"), Is.Not.Null, "they're in the cell already");
        int id = Int(Get(here, "ride").Value, "id");
        var sent = Get(here, "ride").Value;
        Assert.That(sent.GetProperty("comes").GetSingle(), Is.GreaterThan(2), "it was there all of a sudden");
        Assert.That(Vector2.Distance(new(sent.GetProperty("x").GetSingle(), sent.GetProperty("z").GetSingle()), Far), Is.LessThan(3), "they wait right there");
        var first = here.GetProperty("cars").EnumerateArray().Single(c => Int(c, "id") == id);
        Assert.That(Vector2.Distance(new(first.GetProperty("x").GetSingle(), first.GetProperty("z").GetSingle()), Far), Is.GreaterThan(40));
        bool waited = false, rode = false;
        Assert.That(boss[0].Ask("POST", "/station/pay").text, Does.Contain("Not until you get there"));
        Assert.That(boss[0].Ask("POST", "/station/open", new { what = "lever" }).text, Does.Contain("locked up"));
        bool half = false;
        Wait(() =>
        {
            here = Here(boss[0], Far, how: half ? "foot" : "van"); // whatever their game says
            half = !half;
            if (Get(here, "ride") is not { } ride) return true;
            Assert.That(Int(ride, "id"), Is.EqualTo(id));
            if (ride.GetProperty("comes").GetSingle() > 0)
            {
                waited = true;
                Assert.That(rode, Is.False);
                // Whoever caught them is still standing there.
                Assert.That(here.GetProperty("cops").EnumerateArray().Any(c => c.GetProperty("caught").GetBoolean() && Vector2.Distance(new(c.GetProperty("x").GetSingle(), c.GetProperty("z").GetSingle()), Far) < 4), "left there alone");
            }
            else rode = true;
            IsOwed(here);
            return false;
        }, 60, "never got there");
        Assert.That(waited && rode);
        IsOwed(here);
        boss[0].Need("POST", "/station/pay");
        Assert.That(server.Said, Does.Not.Contain("got away"));
    }

    [Test]
    public void TwoCaughtTogetherShareAndQuittingInTheCarEndsInTheCell()
    {
        using var server = new TestServer(null, "--jailRide", "true");
        var all = Opened(server, 2);
        var here = Caught(all);
        foreach (var h in here) IsOwed(h);
        Assert.That(here.Select(h => Int(Get(h, "ride").Value, "id")).Distinct().Count(), Is.EqualTo(1), "one car");
        // One of them turns the game off.
        for (int i = 0; i < 11; i++, Thread.Sleep(1000)) Here(all[0], Far);
        var back = Here(all[1], Far);
        Assert.That(Get(back, "ride"), Is.Null);
        IsOwed(back);
        Assert.That(Get(back, "cell").Value.GetProperty("open").GetBoolean(), Is.False);
    }

    [Test]
    public void WithoutRidesTheyreStraightBackInTheCell()
    {
        using var server = new TestServer();
        var here = Caught(Opened(server, 1))[0];
        IsOwed(here);
        Assert.That(here.GetProperty("ride").ValueKind, Is.EqualTo(JsonValueKind.Null));
    }

    [Test]
    public void TheCarThatChasedThemTakesThem()
    {
        using var server = new TestServer(null, "--jailRide", "true");
        var boss = server.Join("Runs it");
        var van = Road.At(200, -3);
        float yaw = Road.Turned(200, 90);
        JsonElement Sits() => Here(boss, van, how: "van", van: van, yaw: yaw);
        Sits();
        Sits();
        boss.Need("POST", "/operator/test", new { what = "cop", kind = "car", n = 0, on = true });
        var were = new Dictionary<int, Vector2>();
        JsonElement here = default;
        Wait(() =>
        {
            here = Sits();
            if (Get(here, "ride") != null) return true;
            foreach (var c in here.GetProperty("cars").EnumerateArray()) were[Int(c, "id")] = new(c.GetProperty("x").GetSingle(), c.GetProperty("z").GetSingle());
            return false;
        }, 60, "never caught");
        var cars = here.GetProperty("cars").EnumerateArray().ToList();
        var car = cars.Single(c => c.GetProperty("siren").GetBoolean() && Int(c, "id") == Int(Get(here, "ride").Value, "id"));
        int was = Int(car, "was");
        Assert.That(were.Keys, Does.Contain(was), "a different car came for them");
        Assert.That(Vector2.Distance(were[was], new(car.GetProperty("fromX").GetSingle(), car.GetProperty("fromZ").GetSingle())), Is.LessThan(1), "and it hasn't moved");
        Assert.That(car.GetProperty("isParked").GetBoolean());
        Thread.Sleep(200);
        Assert.That(Sits().GetProperty("cars").EnumerateArray().Any(c => Int(c, "id") == was), Is.False, "it's in two places");
    }

    [Test]
    public void ItPullsAwayFromWhereverTheChaseEnded()
    {
        int all = 0, clean = 0;
        for (float along = Road.WestEnd + 20; along < Road.NorthEnd(32) - 20; along += 14)
            foreach (float left in new[] { -3f, -1.5f, 0, 1.5f, 3 })
                foreach (float turned in new[] { -30f, 0, 180, 210 })
                {
                    var from = Road.At(along, left);
                    if (!JailRide.Needed(from)) continue;
                    var ride = new JailRide(from, Road.Turned(along, 90) + turned);
                    all++;
                    if (!ride.PullsAwayCleanly()) continue; // another one comes for them
                    clean++;
                    var was = ride.At(0);
                    string start = $"{along} along, {left} left, turned {turned}";
                    Assert.That(Vector2.Distance(was.at, from), Is.LessThan(0.1f), start);
                    for (float s = 0.05f; s < 15; s += 0.05f)
                    {
                        var now = ride.At(s);
                        float far = Vector2.Distance(was.at, now.at);
                        if (far > JailRide.Speed * 0.05f + 0.06f || !Road.IsTarmac(now.at, 1)) Assert.Fail($"{start}, {s:0.00} s, {far:0.00} m on, at {now.at}");
                        was = now;
                    }
                }
        Assert.That(clean, Is.GreaterThan(all * 0.97f), $"of {all}");
    }

    [Test]
    public void TheyreFarEnoughOff()
    {
        Assert.That(JailRide.Needed(Far), $"{Jail.FarFrom(Far)} m");
        // Somebody under the laundry's near enough to be walked back the whole way, so nobody's ever caught in the truck and needs a ride.
        for (float s = 0; s < LaundryRun.StopsAt + 1; s += 0.1f) Assert.That(JailRide.Needed(LaundryRun.At(s, -1, -1).Truck), Is.False, $"{s:0.0} s, {Jail.FarFrom(LaundryRun.At(s, -1, -1).Truck)} m");
    }

    [Test]
    public void OneThatsSentForDrivesUpToThem()
    {
        int far = 0, all = 0;
        var wrong = new List<string>();
        for (float along = Road.WestEnd + 20; along < Road.NorthEnd(32) - 20; along += 9)
            foreach (float left in new[] { -9f, -2, 2, 9 })
            {
                var from = Road.At(along, left);
                if (!JailRide.Needed(from)) continue;
                var ride = new JailRide(from, null, true);
                string start = $"{along} along, {left} left";
                all++;
                if (Vector2.Distance(ride.At(0).at, from) > 50) far++;
                var stops = ride.At(ride.Arrives + 0.1f);
                Assert.That(stops.speed, Is.Zero, start);
                // Some spots by a corner count as being on the road around it, and that's where one's always been waiting for them.
                Assert.That(Vector2.Distance(stops.at, from), Is.InRange(1.7f, Math.Max(16, Vector2.Distance(new JailRide(from).At(0).at, from) + 6)), start);
                Assert.That(ride.At(ride.Arrives + JailRide.Loads - 0.1f).at, Is.EqualTo(stops.at), "it waits for them to get in");
                Assert.That(Vector2.Distance(ride.At(ride.Takes).at, Jail.DoorOut), Is.LessThan(25), start);
                var was = ride.At(0);
                for (float s = 0.05f; s < ride.Arrives + 14; s += 0.05f)
                {
                    var now = ride.At(s);
                    float turned = Math.Abs(((now.yaw - was.yaw) % 360 + 540) % 360 - 180), went = Vector2.Distance(was.at, now.at);
                    if (went > JailRide.Speed * 0.05f + 0.06f || turned > 22 || !Road.IsTarmac(now.at, 1))
                    {
                        wrong.Add($"{start}, {s:0.00} of {ride.Arrives:0.0} s, {went:0.00} m on, turned {turned:0}, at {now.at}");
                        break;
                    }
                    was = now;
                }
            }
        Assert.That(wrong, Is.Empty, $"{wrong.Count} of {all}");
        Assert.That(far, Is.GreaterThan(all * 0.9f), $"of {all}");
    }
}
