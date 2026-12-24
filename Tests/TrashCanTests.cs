using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;
using WhileYouWereOut.Server;

namespace WhileYouWereOut.Tests;

/// <summary>Kicking trash cans over, carrying them off, and dumping them on people. (Issue 59)</summary>
public sealed class TrashCanTests
{
    [Test]
    public void ItSpillsOnceAndGetsDentedInTheEnd()
    {
        var can = new TrashCan { At = new Vector2(10, 5) };
        can.Kick(90);
        Assert.That((can.Down, can.Full, can.IsDented), Is.EqualTo((true, false, false)));
        Assert.That(Vector2.Distance(can.Spill, new Vector2(10 + TrashCan.SpillsAt, 5)), Is.LessThan(0.01f), "the way it was kicked");
        var spill = can.Spill;
        can.Kick(0);
        Assert.That(can.Way, Is.EqualTo(90), "it's lying there already");
        can.Stand();
        can.Kick(180);
        Assert.That((can.Down, can.Way, can.Spill), Is.EqualTo((true, 180f, spill)), "there was nothing left in it");
        can.Kick(180);
        Assert.That(can.IsDented, Is.True);
    }

    [Test]
    public void EachBelongsToOnePlace()
    {
        foreach (int lot in new[] { 0, 1, 5, 14 })
        {
            Assert.That(TrashCan.IsAbout(lot, Road.OutOfLot(lot, -0.8f, 1.5f)), Is.True, $"by house {lot}");
            Assert.That(TrashCan.IsAbout(lot + 6, Road.OutOfLot(lot, -0.8f, 1.5f)), Is.False);
        }
        Assert.That(TrashCan.IsAbout(TrashCan.InSquare(0), Court.Middle(0) + new Vector2(3, -10.6f)), Is.True);
        Assert.That(TrashCan.IsAbout(1_000_000, Vector2.Zero) || TrashCan.IsAbout(int.MinValue, Vector2.Zero), Is.False);
    }

    static readonly Vector2 Square = Court.Middle(0) + new Vector2(3, -10.6f);

    static JsonElement Stand(Player p, Vector2 at)
    {
        var (along, left) = Road.From(at.X, at.Y);
        return p.Need("POST", "/street/here", new { how = "foot", time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = 0, vanZ = 2, vanYaw = 90 });
    }

    static JsonElement? Can(JsonElement here) =>
        here.GetProperty("cans") is { ValueKind: JsonValueKind.Array } cans ? cans.EnumerateArray().Single(c => c.GetProperty("can").GetInt32() == TrashCan.InSquare(0)) : null;

    static object Use(string what, Vector2 at, int key = 0, int person = 0) => new { can = TrashCan.InSquare(0), what, x = at.X, z = at.Y, way = 90, key, person };

    [Test]
    public void EverybodySeesItKickedOverAndDumpedOnSomebody()
    {
        using var server = new TestServer();
        Player amy = server.Join("Amy"), ben = server.Join("Ben");
        Vector2 here = Square + new Vector2(0, -1), there = Square + new Vector2(2, -1);
        Assert.That(amy.Ask("POST", "/street/can", Use("kick", Square)).status, Is.EqualTo(400), "she isn't out there");
        Stand(amy, here);
        Assert.That(Can(Stand(ben, there)), Is.Null, "nobody's touched it");
        Assert.That(amy.Ask("POST", "/street/can", Use("kick", Square + new Vector2(9, 0))).status, Is.EqualTo(400), "it's too far away");
        Assert.That(amy.Ask("POST", "/street/can", Use("eat", Square)).status, Is.EqualTo(400));

        // Picked up first, since there's nothing in it once it's been kicked.
        amy.Need("POST", "/street/can", Use("take", Square));
        Assert.That(ben.Ask("POST", "/street/can", Use("kick", Square)).status, Is.EqualTo(400), "it's in her hands");
        var seen = Stand(ben, there);
        Assert.That((Can(seen)!.Value.GetProperty("holder").GetInt32() != 0, Can(seen)!.Value.GetProperty("full").GetBoolean()), Is.EqualTo((true, true)));
        int ben1 = Stand(amy, here).GetProperty("others").EnumerateArray().Single().GetProperty("key").GetInt32();
        Assert.That(amy.Ask("POST", "/street/can", Use("dump", here, key: ben1 + 1)).status, Is.EqualTo(400), "nobody by that number");
        amy.Need("POST", "/street/can", Use("dump", here, key: ben1));
        Assert.That(amy.Ask("POST", "/street/can", Use("dump", here, key: ben1)).status, Is.EqualTo(400), "there's nothing left in it");

        seen = Stand(ben, there);
        Assert.That(seen.GetProperty("dumped").GetInt32(), Is.EqualTo(1), "he's told");
        Assert.That((Can(seen)!.Value.GetProperty("full").GetBoolean(), Can(seen)!.Value.GetProperty("did").GetString()), Is.EqualTo((false, "dump")));
        Assert.That(Can(seen)!.Value.GetProperty("spillX").GetSingle(), Is.EqualTo(there.X).Within(0.1f), "all over him");
        var him = Stand(amy, here).GetProperty("others").EnumerateArray().Single();
        Assert.That((him.GetProperty("dumped").GetInt32(), him.GetProperty("dirty").GetBoolean()), Is.EqualTo((1, true)));

        amy.Need("POST", "/street/can", Use("put", here));
        ben.Need("POST", "/street/can", Use("kick", here));
        var over = Can(Stand(amy, here))!.Value;
        Assert.That((over.GetProperty("down").GetBoolean(), over.GetProperty("holder").GetInt32(), over.GetProperty("kicks").GetInt32()), Is.EqualTo((true, 0, 1)));
    }

    [TestCase(90, true)]
    [TestCase(270, false)]
    public void ACopWhoSeesItComesAfterThem(float facing, bool sees)
    {
        var cop = Square + new Vector2(-7, -1);
        using var server = new TestServer(null, "--testHour", "12", "--testCop", FormattableString.Invariant($"{cop.X},{cop.Y},{facing}"));
        Player amy = server.Join("Amy"), ben = server.Join("Ben");
        Vector2 here = Square + new Vector2(0, -1), there = Square + new Vector2(2, -1);
        int Heat(Player p, Vector2 at) => Stand(p, at).GetProperty("heat").GetInt32();
        Stand(ben, there);
        int key = Stand(amy, here).GetProperty("others").EnumerateArray().Single().GetProperty("key").GetInt32();
        amy.Need("POST", "/street/can", Use("take", Square));
        for (int i = 0; i < 8; i++, Thread.Sleep(100)) Assert.That(Heat(amy, here), Is.LessThan(3), "carrying one is no crime");
        amy.Need("POST", "/street/can", Use("dump", here, key: key));
        int most = 0;
        for (int i = 0; i < 20 && most < 3; i++, Thread.Sleep(100)) (most, _) = (Math.Max(most, Heat(amy, here)), Stand(ben, there));
        Assert.That(most == 3, Is.EqualTo(sees), server.Said);
        Assert.That(Heat(ben, there), Is.LessThan(3), "it isn't his fault");
        if (!sees) return;
        const string fine = "fine for dumping trash on people";
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 15 && !server.Said.Contains(fine); Thread.Sleep(100)) Stand(amy, here);
        for (int i = 0; i < 60; i++, Thread.Sleep(100)) Stand(amy, here); // while they go back to their round
        Assert.That(server.Said.Split(fine), Has.Length.EqualTo(2), "once");
        Assert.That(server.Said, Does.Not.Contain("fine for graffiti"));
    }

    [Test]
    public void ItStaysBehindWhenWhoeverHasItGoesIn()
    {
        using var server = new TestServer();
        Player amy = server.Join("Amy"), ben = server.Join("Ben");
        Stand(amy, Square);
        Stand(ben, Square);
        amy.Need("POST", "/street/can", Use("take", Square));
        var (along, left) = Road.From(Square.X, Square.Y);
        amy.Need("POST", "/street/here", new { how = "van", time = 1.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = 90 });
        Assert.That(Can(Stand(ben, Square))!.Value.GetProperty("holder").GetInt32(), Is.EqualTo(0));
        ben.Need("POST", "/street/can", Use("take", Square));
    }

    [Test]
    public void ANeighborShakesItOffAndHasSomethingToSay()
    {
        var one = new Townsperson { Id = 7, X = 10, Z = 4.75f, Yaw = 90, Speed = 1.1f, Pace = 1.1f, Way = 1 };
        var street = new Bystanders();
        void Run(float seconds)
        {
            for (float t = 0; t < seconds; t += 0.1f) street.Run(0.1f, _ => [one], [], _ => true);
        }
        Run(0.2f);
        Assert.That(street.Soak(8, Vector2.Zero), Is.False);
        Assert.That(street.Soak(7, new Vector2(10, 3)), Is.True);
        Assert.That(street.Soak(7, new Vector2(10, 3)), Is.False, "once is enough");
        Run(0.5f);
        Assert.That((street.Find(7).Doing, street.Find(7).Speed), Is.EqualTo((Bystanders.Does.Soaked, 0f)));
        Run(1.5f);
        Assert.That((street.Find(7).Doing, street.Find(7).Yells), Is.EqualTo((Bystanders.Does.Fume, 0)), "they've yelled already");
        Run(4);
        Assert.That(street.Find(7).Doing, Is.EqualTo(Bystanders.Does.Walk));
    }

    [Test]
    public void SomebodyOutForAWalkGetsATrashCanOverTheHead()
    {
        // Whoever goes right past a house, and stays out long enough.
        var (folk, shift) = TrafficTests.OutForAWalk();
        using var server = new TestServer(null, "--testTraffic", "true", "--testShift", $"{shift}");
        var amy = server.Join("Amy");
        Stand(amy, Square);
        amy.Need("POST", "/street/can", Use("take", Square));
        var at = new Vector2(folk.X, folk.Z);
        JsonElement? Them(JsonElement heard) => heard.GetProperty("traffic").GetProperty("people").EnumerateArray().Where(p => p.GetProperty("id").GetInt32() == folk.Id).Select(p => (JsonElement?)p).FirstOrDefault();
        JsonElement? them = null;
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 20; Thread.Sleep(100))
        {
            them = Them(Stand(amy, at));
            if (them is not { } now) continue;
            at = new Vector2(now.GetProperty("x").GetSingle(), now.GetProperty("z").GetSingle());
            if (now.GetProperty("doing").GetInt32() < (int)Bystanders.Does.Down) break;
        }
        Assert.That(them, Is.Not.Null, "she's told who's out there");
        Stand(amy, at);
        amy.Need("POST", "/street/can", Use("dump", at, person: folk.Id));
        Assert.That(Them(Stand(amy, at))!.Value.GetProperty("doing").GetInt32(), Is.EqualTo((int)Bystanders.Does.Soaked), server.Said);
    }
}
