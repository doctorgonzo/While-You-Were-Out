using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Whoever dies on a job stays where they fell until they wake up. (docs/plan-seamless.md, step 4)</summary>
public sealed class BodyTests
{
    static readonly string[] On = ["--bodiesStay", "true"];

    static JsonElement Here(Player p, Vector2 at, string how = "foot")
    {
        var (along, left) = Road.From(at.X, at.Y);
        return p.Need("POST", "/street/here", new { how, time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw = 90, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = 90, moves = 0 });
    }

    static JsonElement[] Bodies(JsonElement here) => here.GetProperty("bodies") is { ValueKind: JsonValueKind.Array } all ? [.. all.EnumerateArray()] : [];

    /// <summary>In by the front door, onto the plate, and back over the floor it turns on.</summary>
    internal static void Electrocuted(Body burglar, Action meanwhile = null)
    {
        ServerTests.WalkIn(burglar);
        meanwhile?.Invoke(); // or a driver who's said nothing in all this time has gone
        Assert.That(burglar.Walk(9.4f, 6.5f) && burglar.Walk(8.5f, 6.5f) && burglar.Walk(9.4f, 6.5f));
        meanwhile?.Invoke();
        Assert.That(burglar.Walk(9.4f, 4.5f), Is.False, "the floor's not on");
        Assert.That(burglar.Heard, Has.Some.StartsWith("over Died"), string.Join(" / ", burglar.Heard.TakeLast(5)));
    }

    static void IsAt(JsonElement body, int lot, float x, float z, float within)
    {
        var should = Road.OutOfLot(lot, x, z);
        Assert.That(Vector2.Distance(Road.At(body.GetProperty("x").GetSingle(), body.GetProperty("z").GetSingle()), should), Is.LessThan(within));
        Assert.That(body.GetProperty("job").GetInt32(), Is.EqualTo(lot + 1));
    }

    [Test]
    public void ABodyStaysUntilTheyWakeUp()
    {
        using var server = new TestServer(null, On);
        var (owner, eve, friend, inside, faraway) = (server.Join("Owner"), server.Join("Eve"), server.Join("Friend"), server.Join("Inside"), server.Join("Far away"));
        owner.MoveIn(ServerTests.House);
        var street = Road.Lot(owner.Lot).at;
        var far = Road.Lot(owner.Lot > 32 ? 0 : 63).at;
        Assert.That(Vector2.Distance(street, far), Is.GreaterThan(150), "that's further than anybody sees");
        Here(eve, street);
        Here(inside, far); // on foot, so the van's a long way off
        int key = Here(friend, street).GetProperty("others").EnumerateArray().Single().GetProperty("key").GetInt32();
        var eves = eve.Rob(owner);
        var others = inside.Rob(owner);
        others.Stay(0.2f);
        Assert.That(Bodies(Here(friend, street)), Is.Empty);
        Electrocuted(eves);
        Assert.That(Bodies(Here(eve, street, "in")), Is.Empty, "they aren't looking at themselves");
        for (int i = 0; i < 8; i++, Thread.Sleep(500))
        {
            others.Stay(0.1f);
            Here(eve, street, "in");
            var body = Bodies(Here(friend, street)).Single();
            IsAt(body, owner.Lot, 9.4f, 4.7f, 0.8f);
            Assert.That((body.GetProperty("key").GetInt32(), body.GetProperty("y").GetSingle()), Is.EqualTo((key, 0f)), "the same person, on the floor");
            Assert.That(body.GetProperty("outfit").GetString(), Is.Not.Empty);
            Assert.That(body.GetProperty("so").GetSingle(), Is.InRange(i * 0.5f, i * 0.5f + 6));
            Assert.That(Bodies(Here(inside, far, "in")), Has.Length.EqualTo(1), "and whoever's in there");
            Assert.That(Bodies(Here(faraway, far)), Is.Empty);
        }
        Here(eve, street);
        Assert.That(Bodies(Here(friend, street)), Is.Empty, "they're up");
        Assert.That(Bodies(Here(inside, far, "in")), Is.Empty);
        Here(eve, street, "in");
        Assert.That(Bodies(Here(friend, street)), Is.Empty, "and they don't lie down again");
    }

    [Test]
    public void SomebodyWhoQuitsIsClearedAwayInAMinute()
    {
        using var server = new TestServer(null, On);
        var (owner, eve, friend) = (server.Join("Owner"), server.Join("Eve"), server.Join("Friend"));
        owner.MoveIn(ServerTests.House);
        var street = Road.Lot(owner.Lot).at;
        Here(eve, street);
        Electrocuted(eve.Rob(owner));
        Thread.Sleep(4000);
        Here(eve, street, "in"); // the minute's from when they were last heard from
        var quiet = Stopwatch.StartNew();
        while (Bodies(Here(friend, street)).Length > 0)
        {
            Assert.That(quiet.Elapsed.TotalSeconds, Is.LessThan(63));
            Thread.Sleep(500);
        }
        Assert.That(quiet.Elapsed.TotalSeconds, Is.GreaterThan(59));
    }

    [Test]
    public void ASeatInTheCrewsVanDoesntWakeThem()
    {
        using var server = new TestServer(null, On);
        var (owner, amy, ben, friend) = (server.Join("Owner"), server.Join("Amy"), server.Join("Ben"), server.Join("Friend"));
        owner.MoveIn(ServerTests.House);
        var street = Road.Lot(owner.Lot).at;
        Here(amy, street);
        Here(ben, street);
        ben.Need("POST", "/crew/join", new { code = amy.Need("GET", "/crew").GetProperty("code").GetString() });
        ben.Need("POST", "/crew/ride", new { seat = 1 });
        Assert.That(Here(ben, street, "in").GetProperty("seat").GetInt32(), Is.EqualTo(1));
        Electrocuted(ben.Rob(owner));
        for (int i = 0; i < 4; i++, Thread.Sleep(300))
        {
            Here(ben, street, "in");
            Assert.That(Bodies(Here(friend, street)), Has.Length.EqualTo(1));
        }
        Here(ben, street, "ride");
        Assert.That(Bodies(Here(friend, street)), Is.Empty);
    }

    [Test]
    public void NobodyIsLeftLyingThereForGivingUp()
    {
        using var server = new TestServer(null, On);
        var (owner, eve, friend) = (server.Join("Owner"), server.Join("Eve"), server.Join("Friend"));
        owner.MoveIn(ServerTests.House);
        var street = Road.Lot(owner.Lot).at;
        Here(eve, street);
        var eves = eve.Rob(owner);
        eves.Stay(0.2f);
        eve.Need("DELETE", eves.Path);
        Here(eve, street, "in");
        Assert.That(Bodies(Here(friend, street)), Is.Empty);
    }

    [Test]
    public void TheyreOffUntilTheGameCanShowThem()
    {
        using var server = new TestServer();
        var (owner, eve, friend) = (server.Join("Owner"), server.Join("Eve"), server.Join("Friend"));
        owner.MoveIn(ServerTests.House);
        var street = Road.Lot(owner.Lot).at;
        Here(eve, street);
        Electrocuted(eve.Rob(owner));
        Here(eve, street, "in");
        Assert.That(Bodies(Here(friend, street)), Is.Empty);
    }
}
