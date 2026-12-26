using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Straight from one house to the one beside it, with the van left where it was parked. (docs/plan-seamless.md, step 4)</summary>
public sealed class NextDoorTests
{
    static readonly string[] On = ["--driveAway", "true"];

    static JsonElement Here(Player p, string how, Vector2 van, float yaw, Vector2? stands = null)
    {
        var (along, left) = Road.From(van.X, van.Y);
        var (x, z) = stands is { } spot ? Road.From(spot.X, spot.Y) : (along, left);
        return p.Need("POST", "/street/here", new { how, time = Environment.TickCount64 / 1000.0, x, y = 0, z, yaw, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = yaw, moves = 0 });
    }

    static (Vector2 at, float yaw) VanOf(Player watcher, int lot)
    {
        var (at, yaw) = Parking.Outside(lot);
        var it = Here(watcher, "foot", at, yaw).GetProperty("others").EnumerateArray().Single(o => o.GetProperty("job").GetInt32() == lot + 1);
        return (Road.At(it.GetProperty("vanX").GetSingle(), it.GetProperty("vanZ").GetSingle()), it.GetProperty("vanYaw").GetSingle());
    }

    static JobVan InLot(int lot, Vector2 at, float yaw)
    {
        var spot = Road.InLot(lot, at.X, at.Y);
        return new JobVan(new Vector3(spot.X, 0, spot.Y), (yaw - Road.Lot(lot).yaw + 720) % 360, 0);
    }

    static bool CanStay(int lot, Vector2 at, float yaw) => InLot(lot, at, yaw) is var van && BreakIn.CanStay(van.At, van.Yaw) != null;

    static float Turned(float a, float b) => Math.Abs((a - b + 900) % 360 - 180);

    static (JsonElement said, Body body) Rob(Player p, int lot)
    {
        var said = p.Need("POST", $"/street/{lot}/rob");
        return (said, new Body(p, "/robbery/" + said.GetProperty("id").GetString(), new Vector3(said.GetProperty("startX").GetSingle(), 0, said.GetProperty("startZ").GetSingle())));
    }

    static bool IsAt(JsonElement said, JobVan van) => said.GetProperty("vanAt") is { ValueKind: JsonValueKind.Object } at &&
        Vector2.Distance(new(at.GetProperty("x").GetSingle(), at.GetProperty("z").GetSingle()), new(van.At.X, van.At.Z)) < 0.05f && Turned(at.GetProperty("yaw").GetSingle(), van.Yaw) < 0.5f;

    /// <summary>Two houses side by side that nobody in these tests lives in, on a straight bit of road or either side of a bend.</summary>
    static IEnumerable<(int first, int second)> Pairs(bool bend) =>
        from a in Enumerable.Range(10, 40)
        let b = a + 2
        where Business.On(a) == null && Business.On(b) == null && Turned(Road.Lot(a).yaw, Road.Lot(b).yaw) > 1 == bend
        select (a, b);

    /// <summary>Somewhere to park that's outside both of them, or null.</summary>
    static (Vector2 at, float yaw)? Between(int a, int b)
    {
        for (float z = -5.5f; z >= -9; z -= 0.5f)
            for (float x = -HouseLayout.Yard - 5; x <= HouseLayout.LotSize + HouseLayout.Yard + 5; x += 0.5f)
            {
                var (at, yaw) = (Road.OutOfLot(a, x, z), (Road.Lot(a).yaw + 270) % 360);
                if (CanStay(a, at, yaw) && CanStay(b, at, yaw)) return (at, yaw);
            }
        return null;
    }

    static void WalkOff(Body body)
    {
        Assert.That(body.Walk(8.5f, -4.5f) && body.Walk(8.5f, -8.3f));
        Assert.That(body.Send("walk"), Has.Some.StartsWith("over Escaped"));
    }

    [Test]
    public void AcrossABendTheVanHasToBeMoved()
    {
        Assert.That(Pairs(true).Select(p => Between(p.first, p.second)), Is.Not.Empty.And.All.Null, "nowhere's outside both");
        var (a, b) = Pairs(true).First();
        using var server = new TestServer(null, On);
        server.Join("Runs it");
        var robber = server.Join("Robber");
        var (at, yaw) = (Road.OutOfLot(a, 12, -5.5f), (Road.Lot(a).yaw + 270) % 360);
        Here(robber, "foot", at, yaw);
        var (said, body) = Rob(robber, a);
        Assert.That(IsAt(said, InLot(a, at, yaw)));
        body.Stay(0.3f);
        WalkOff(body);
        Here(robber, "foot", at, yaw);
        Assert.That(robber.Ask("POST", $"/street/{b}/rob?x=8&z=-2"), Is.EqualTo((400, JsonSerializer.Serialize(Parking.NoVan))));
        Here(robber, "van", at, yaw);
        Thread.Sleep(1500); // a drive round the corner
        (at, yaw) = (Road.OutOfLot(b, 5, -5.5f), (Road.Lot(b).yaw + 270) % 360);
        Here(robber, "van", at, yaw);
        Here(robber, "foot", at, yaw);
        Assert.That(IsAt(Rob(robber, b).said, InLot(b, at, yaw)));
    }

    [Test]
    public void TheVanStaysPutForBothHouses()
    {
        var (a, b) = Pairs(false).First();
        var (at, yaw) = Between(a, b)!.Value;
        using var server = new TestServer(null, On);
        server.Join("Runs it");
        var (robber, watcher) = (server.Join("Robber"), server.Join("Watcher"));
        Here(robber, "foot", at, yaw);
        foreach (int lot in new[] { a, b })
        {
            var (said, body) = Rob(robber, lot);
            Assert.That(IsAt(said, InLot(lot, at, yaw)), $"lot {lot} thinks it's at {said.GetProperty("vanAt")}");
            Here(robber, "in", at, yaw);
            var seen = VanOf(watcher, lot);
            Assert.That((Vector2.Distance(seen.at, at), Turned(seen.yaw, yaw)), Is.EqualTo((0f, 0f)).Within(0.5f), $"it hopped, for lot {lot}");
            body.Stay(0.3f);
            if (lot == a) WalkOff(body);
            else
            {
                // And it goes from there.
                var van = InLot(lot, at, yaw);
                float x = Math.Clamp(van.At.X, -2, HouseLayout.LotSize + 2);
                Assert.That(body.Walk(x, -3.6f), "couldn't get to it");
                Assert.That(body.Send("getin 0"), Has.None.StartsWith("back "));
                var next = van.At + HouseLayout.Facing(van.Yaw) * 0.02f;
                Assert.That(body.Send(FormattableString.Invariant($"roll 0.066 {next.X} {next.Z} {van.Yaw}")), Has.None.StartsWith("back "));
            }
            Here(robber, "foot", at, yaw);
        }
    }

    [Test]
    public void OnlyWithItSwitchedOnAndOnlyIfItCouldDriveAway()
    {
        var (a, b) = Pairs(false).First();
        var (at, yaw) = Between(a, b)!.Value;
        using (var server = new TestServer())
        {
            server.Join("Runs it");
            var (robber, watcher) = (server.Join("Robber"), server.Join("Watcher"));
            Here(robber, "foot", at, yaw);
            Assert.That(Rob(robber, a).said.GetProperty("vanAt").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Here(robber, "in", at, yaw);
            Assert.That(Vector2.Distance(VanOf(watcher, a).at, Parking.Outside(a).at), Is.LessThan(0.1f), "it goes where it always has");
        }
        using (var server = new TestServer(null, On))
        {
            server.Join("Runs it");
            var (robber, usual) = (server.Join("Robber"), server.Join("Usual"));
            Here(robber, "foot", Road.OutOfLot(a, 8, -2.5f), yaw);
            Assert.That(Rob(robber, a).said.GetProperty("vanAt").ValueKind, Is.EqualTo(JsonValueKind.Null), "up on the grass, it'd never get out");
            var (spot, way) = Parking.Outside(a + 1);
            Here(usual, "foot", spot, way);
            Assert.That(Rob(usual, a + 1).said.GetProperty("vanAt").ValueKind, Is.EqualTo(JsonValueKind.Null), "that's where every house has it");
            var far = server.Join("Far");
            Here(far, "foot", Road.OutOfLot(b + 1, 60, -5.5f), yaw);
            var (status, text) = far.Ask("POST", $"/street/{b + 1}/rob?x=8&z=-2");
            Assert.That(status, Is.EqualTo(400), "and nobody robs a place without it: " + text);
        }
    }

    [Test]
    public void AShopperWhoStartsRobbingThePlaceHasTheirVanWhereItWas()
    {
        int shop = Enumerable.Range(0, 60).First(i => Business.On(i)?.Id == "diner");
        var (window, by) = OneShopTests.WindowOf(StandIns.For(shop));
        using var server = new TestServer(null, On);
        server.Join("Runs it");
        var (robber, watcher) = (server.Join("Robber"), server.Join("Watcher"));
        var (at, yaw) = (Road.OutOfLot(shop, 9, -5.5f), (Road.Lot(shop).yaw + 270) % 360);
        Here(robber, "foot", at, yaw, Road.OutOfLot(shop, by.X, by.Z));
        var said = robber.Need("POST", FormattableString.Invariant($"/street/{shop}/rob?walkin=true&x={by.X:0.###}&z={by.Z:0.###}&yaw=0"));
        Assert.That((said.GetProperty("customer").GetBoolean(), said.GetProperty("vanAt").ValueKind), Is.EqualTo((true, JsonValueKind.Null)));
        var body = new Body(robber, "/robbery/" + said.GetProperty("id").GetString(), new Vector3(said.GetProperty("startX").GetSingle(), said.GetProperty("startY").GetSingle(), said.GetProperty("startZ").GetSingle()));
        body.Stay(0.3f);
        Assert.That(body.Send("window " + window), Does.Contain("customer 0"));
        body.Stay(0.3f);
        Assert.That(body.Heard, Has.Some.Matches<string>(l => l.StartsWith("van ") && Math.Abs(float.Parse(l.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture) - 9) < 0.05f), string.Join("\n", body.Heard));
        Here(robber, "in", at, yaw);
        Assert.That(Vector2.Distance(VanOf(watcher, shop).at, at), Is.LessThan(0.1f));
    }

    /// <summary>How they get from the one to the other, or not even waiting to hear that the first one's over.</summary>
    public enum By { Foot, Van, Hurry }

    [Test]
    public void NextDoorIsASecondJob([Values] By by)
    {
        using var server = new TestServer(null, On);
        server.Join("Runs it");
        var owners = Enumerable.Range(1, 5).Select(i => server.Join("Owner" + i)).ToList();
        var robber = server.Join("Robber");
        var (first, second) = owners.SelectMany(a => owners.Select(b => (a, b))).First(p => p.b.Lot == p.a.Lot + 2 || p.b.Lot == p.a.Lot - 2);
        foreach (var owner in new[] { first, second }) owner.MoveIn(ServerTests.House);
        var (at, yaw) = Parking.Outside(first.Lot);
        Here(robber, "foot", at, yaw);

        Body Steal(Player from)
        {
            var body = Rob(robber, from.Lot).body;
            Here(robber, "in", at, yaw);
            ServerTests.WalkIn(body);
            ServerTests.StealJewelry(body);
            foreach (var (x, z) in new[] { (10.7f, 5.5f), (9.4f, 5.5f), (9.4f, 4f), (8.5f, 2.2f), (8.5f, 1.2f), (8.5f, -4.5f), (5f, -4.5f), (5f, -3.5f) })
                for (int tries = 0; tries < 3 && !body.Walk(x, z); tries++) { }
            return body;
        }
        void Leave(Body body, Action asItEnds = null)
        {
            if (by == By.Foot)
            {
                body.Send("load");
                WalkOff(body);
                return;
            }
            Assert.That(body.Send("getin 0"), Has.None.StartsWith("back "));
            var (x, speed, over) = (4f, 0f, false);
            for (int i = 0; i < 60 && !over; i++)
            {
                speed = Math.Min(JobVan.TopSpeed, speed + JobVan.Pull * 0.13f * 0.8f);
                x -= speed * 0.13f;
                Thread.Sleep(135);
                string roll = FormattableString.Invariant($"roll 0.13 {x:0.####} -5.5 270");
                bool last = x < -HouseLayout.Yard - Parking.HalfLong;
                Here(robber, "in", at, yaw);
                if (last && asItEnds != null)
                {
                    // If the next one gets in first, this one's dropped, and so is what they took.
                    Parallel.Invoke(() => robber.Ask("POST", body.Path, new { number = body.Number + 1, text = roll }), asItEnds);
                    return;
                }
                over = body.Send(roll).Exists(l => l.StartsWith("over Escaped"));
            }
            Assert.That(over, "it never got off the lot");
        }

        string Van() => (string)server.Sql("SELECT van FROM money WHERE account = $0", robber.Id)[0][0];
        int Took() => new[] { first, second }.Count(o => !o.Need("GET", "/house").GetProperty("house").GetString().Contains("jewelry_box"));
        int Count(string van) => van.Split(',').Where(w => w.StartsWith("jewelry_box ")).Sum(w => int.Parse(w.Split(' ')[1]));

        var one = Steal(first);
        if (by == By.Hurry)
        {
            (int status, string text) next = default;
            Leave(one, () => next = robber.Ask("POST", $"/street/{second.Lot}/rob"));
            Assert.That(next.status, Is.EqualTo(200), next.text);
            Thread.Sleep(500);
            Assert.That(Count(Van()), Is.EqualTo(Took()).And.LessThanOrEqualTo(1), "what's in the van is what's gone from the house, whichever came first");
            Assert.That(first.Need("GET", "/tapes").GetProperty("tapes").GetArrayLength(), Is.EqualTo(1));
            return;
        }
        Leave(one);
        Assert.That((Count(Van()), Took()), Is.EqualTo((1, 1)), Van());
        if (by == By.Van)
        {
            Here(robber, "van", Road.OutOfLot(first.Lot, -6, -5.5f), yaw);
            (at, yaw) = Parking.Outside(second.Lot);
            Here(robber, "van", at, yaw);
        }
        else (at, yaw) = Parking.Outside(second.Lot); // they've been back for it, since it has to be outside
        Here(robber, "foot", at, yaw);
        Leave(Steal(second));
        Assert.That((Count(Van()), Took()), Is.EqualTo((2, 2)), Van());
        foreach (var owner in new[] { first, second })
        {
            var tapes = owner.Need("GET", "/tapes").GetProperty("tapes");
            Assert.That(tapes.GetArrayLength(), Is.EqualTo(1), $"a tape for {owner.Lot}");
            Assert.That(tapes[0].GetProperty("seen").GetBoolean(), Is.False, "which is how they find out");
        }
        Assert.That(server.Sql("SELECT COUNT(*) FROM robberies")[0][0], Is.EqualTo(2L));
    }
}
