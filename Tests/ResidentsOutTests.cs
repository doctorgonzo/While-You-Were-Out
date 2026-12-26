using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>What people on the street are told about whoever lives in a house that's being robbed. (docs/plan-seamless.md, step 4)</summary>
public sealed class ResidentsOutTests
{
    static JsonElement[] SeenFrom(Player p, Vector2 at)
    {
        var (along, left) = Road.From(at.X, at.Y);
        return p.Need("POST", "/street/here", new { how = "foot", time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = 0, moves = 0 })
            .GetProperty("residents").EnumerateArray().ToArray();
    }

    [Test]
    public void WhoeverCameOutToLookIsStillThereWhenTheBurglarsGone()
    {
        using var server = new TestServer(null, "--testHour", "14");
        var burglar = server.Join("Runs it"); // whose word goes for who's home
        var watcher = server.Join("Watcher");
        int lot = Enumerable.Range(10, 20).First(l => Business.On(l) == null && StandIns.For(l).TryGetFrontDoor(out var d, out _) && d.Center.Z < 5);
        var house = StandIns.For(lot);
        house.TryGetFrontDoor(out var door, out var outward);
        var (across, far) = (Road.OutOfLot(lot, 8, -9), Road.OutOfLot(lot, 8, -400));
        burglar.Need("POST", "/operator/test", new { what = "nexthome", kind = (string)null, n = 0, on = true });
        var said = burglar.Need("POST", $"/street/{lot}/rob");
        var body = new Body(burglar, "/robbery/" + said.GetProperty("id").GetString(), new Vector3(said.GetProperty("startX").GetSingle(), 0, said.GetProperty("startZ").GetSingle()));

        JsonElement[] Look()
        {
            var seen = SeenFrom(watcher, across);
            foreach (var one in seen)
            {
                var at = new Vector3(one.GetProperty("x").GetSingle(), one.GetProperty("y").GetSingle(), one.GetProperty("z").GetSingle());
                Assert.That((one.GetProperty("lot").GetInt32(), one.GetProperty("skin").GetString()), Is.EqualTo((lot, Outfits.Resident(lot))));
                Assert.That(house.IsInside(at), Is.False, $"given away indoors, at {at}");
            }
            return seen;
        }
        body.Stay(1);
        Assert.That(Look(), Is.Empty, "they're in, and that's nobody's business");
        var front = door.Center + outward * 2.2f;
        body.Walk(front.X, -4.5f);
        for (var waited = Stopwatch.StartNew(); Look().Length == 0;)
        {
            Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(40), "they never came out");
            body.Walk(front.X + 1.5f, front.Z, 5);
            body.Walk(front.X - 1.5f, front.Z, 5);
        }
        Assert.That(SeenFrom(server.Join("Elsewhere"), far), Is.Empty, "too far off to see them");
        body.Walk(front.X, -8.3f, 5);
        Assert.That(body.Send("walk"), Has.Some.StartsWith("over Escaped"));
        Assert.That(Look(), Has.Length.EqualTo(1), "they blinked out");
        var since = Stopwatch.StartNew();
        for (; Look().Length > 0; Thread.Sleep(200)) Assert.That(since.Elapsed.TotalSeconds, Is.LessThan(65), "they never went back in");
        Assert.That(since.Elapsed.TotalSeconds, Is.GreaterThan(0.5), "it takes them a moment to walk back");
        Thread.Sleep(500);
        Assert.That(Look(), Is.Empty);
    }
}
