using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Driving off, the ride to the jail, and bodies that stay, all switched on at once, where one runs into another. (docs/plan-seamless.md, step 4)</summary>
public sealed class EverythingOnTests
{
    internal static readonly string[] On = ["--driveAway", "true", "--jailRide", "true", "--bodiesStay", "true", "--jailWalk", "true"];

    internal static JsonElement Here(Player p, string how, Vector2 van, float yaw) => DriveAwayTests.Here(p, how, van, yaw);
    internal static JsonElement? Get(JsonElement here, string what) => here.GetProperty(what) is { ValueKind: JsonValueKind.Object } it ? it : null;
    internal static JsonElement[] Bodies(JsonElement here) => here.GetProperty("bodies") is { ValueKind: JsonValueKind.Array } all ? [.. all.EnumerateArray()] : [];

    /// <summary>Somebody across the street who keeps up with one person, and says so the moment they can't see them.</summary>
    internal sealed class Eyes(Player who, int key, Vector2 from)
    {
        public Vector2 At { get; private set; } = from;
        public List<string> Saw { get; } = [];
        public float Farthest { get; private set; }

        public string Look(string when)
        {
            var (along, left) = Road.From(At.X, At.Y);
            var here = who.Need("POST", "/street/here", new { how = "foot", time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = 0, moves = 0 });
            string how;
            Vector2 at;
            var them = here.GetProperty("others").EnumerateArray().Where(o => o.GetProperty("key").GetInt32() == key).ToList();
            var body = Bodies(here).Where(b => b.GetProperty("key").GetInt32() == key).ToList();
            if (body.Count > 0) (how, at) = ("body", Road.At(body[0].GetProperty("x").GetSingle(), body[0].GetProperty("z").GetSingle()));
            else
            {
                Assert.That(them, Has.Count.EqualTo(1), $"gone, {when}. Last seen: {string.Join(", ", Saw)}");
                how = them[0].GetProperty("how").GetString();
                Assert.That(how, Is.AnyOf("foot", "home", "van", "ride"), $"nowhere to be seen, {when}. Last seen: {string.Join(", ", Saw)}");
                string x = how == "van" ? "vanX" : "x", z = how == "van" ? "vanZ" : "z";
                at = Road.At(them[0].GetProperty(x).GetSingle(), them[0].GetProperty(z).GetSingle());
            }
            if (Saw.Count > 0 && Vector2.Distance(at, _last) is var hop && hop > Farthest)
            {
                Farthest = hop;
                TestContext.Out.WriteLine($"moved {hop:0.0} m at once, {when}, {Saw[^1]} to {how}");
            }
            if (Saw.Count == 0 || Saw[^1] != how) Saw.Add(how);
            _last = at;
            At = at + new Vector2(4, 0);
            return how;
        }

        Vector2 _last;
    }

    internal static int KeyOf(Player seen, Player by, Vector2 at)
    {
        Here(seen, "foot", at, 0);
        return Here(by, "foot", at, 0).GetProperty("others").EnumerateArray().Single().GetProperty("key").GetInt32();
    }

    /// <summary>A cop who's after them, right now.</summary>
    internal static void CopOn(Player p) => Assert.That(p.Need("POST", "/operator/test", new { what = "cop", kind = (string)null, n = 0, on = true }).GetProperty("said").GetString(), Is.EqualTo("One's after you"));

    internal static void EverybodyRunsIt(TestServer server)
    {
        server.Stop();
        File.WriteAllLines(Path.Combine(server.Folder, "operators.txt"), server.Sql("SELECT provider, subject FROM accounts").Select(r => $"{r[0]}:{r[1]}"));
        server.Start();
    }

    internal static (Player owner, Player[] crew, Vector2 at, float yaw) Outside(TestServer server, params string[] names)
    {
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        var crew = DriveAwayTests.CrewOf(server, names);
        EverybodyRunsIt(server);
        var (at, yaw) = Parking.Outside(owner.Lot);
        foreach (var p in crew) Here(p, "foot", at, yaw);
        return (owner, crew, at, yaw);
    }

    /// <summary>Sat in the van until the police have them out of it.</summary>
    static void SitTillBusted(Body body, Action meanwhile)
    {
        for (var waited = Stopwatch.StartNew(); !body.Heard.Exists(l => l.StartsWith("over ")); Thread.Sleep(135))
        {
            Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(60), "nobody came for them");
            body.Send("sit 0.066", "sit 0.066");
            meanwhile();
        }
        Assert.That(body.Heard, Has.Some.StartsWith("over Busted"));
    }

    [Test]
    public void ALeaderArrestedAtTheWheelLeavesTheVanToWhoeverWasInIt()
    {
        using var server = new TestServer(null, On);
        var (owner, crew, at, yaw) = Outside(server, "Amy", "Ben");
        var (amy, ben) = (crew[0], crew[1]);
        var watcher = server.Join("Watcher");
        var eyes = new Eyes(watcher, Here(ben, "foot", at, yaw).GetProperty("others").EnumerateArray().Single(o => o.GetProperty("name").GetString() == "Amy").GetProperty("key").GetInt32(), at);
        var (amys, bens) = (amy.Rob(owner), ben.Rob(owner));
        Here(amy, "in", at, yaw);
        Here(ben, "in", at, yaw);
        // She's the one who carries it out, so she's who they want most.
        DriveAwayTests.WithJewelry(amys);
        Assert.That(amys.Send("pockets"), Has.None.StartsWith("back "), "it's in the van");
        DriveAwayTests.ToTheVan(bens);
        Assert.That(amys.Send("getin 0"), Has.None.StartsWith("back "));
        Assert.That(bens.Send("getin 1"), Has.None.StartsWith("back "));
        CopOn(amy);
        SitTillBusted(amys, () =>
        {
            if (!bens.Heard.Exists(l => l.StartsWith("over "))) bens.Send("sit 0.066", "sit 0.066");
            Here(amy, "in", at, yaw);
            Here(ben, "in", at, yaw);
            eyes.Look("while the police come");
        });
        eyes.Look("as the cuffs go on");
        var ride = Get(Here(amy, "in", at, yaw), "ride");
        Assert.That(ride, Is.Not.Null, "she's in the back of a car");
        TestContext.Out.WriteLine("ben: " + string.Join(" / ", bens.Heard.Where(l => l.StartsWith("over ") || l.StartsWith("back ") || l.StartsWith("wheel "))));
        if (bens.Heard.Exists(l => l.StartsWith("over ")))
        {
            Assert.That(bens.Heard, Has.Some.StartsWith("over Busted"), "or they had him too");
            Assert.That(Get(Here(ben, "in", at, yaw), "ride")?.GetProperty("id").GetInt32(), Is.EqualTo(ride.Value.GetProperty("id").GetInt32()), "in the same car");
            return;
        }
        Assert.That(bens.Send("getout"), Has.None.StartsWith("back "));
        Assert.That(bens.Send("getin 0"), Has.None.StartsWith("back "), "it's his to drive");
        // The police can still be after him, and a game that's gone quiet on them is caught.
        Assert.That(DriveAwayTests.DriveOff(bens, _ => Here(ben, "in", at, yaw)), Has.Some.StartsWith("over Escaped"));
        Here(ben, "van", Road.OutOfLot(owner.Lot, -7, -5.5f), yaw);
        var money = ben.Need("GET", "/money");
        Assert.That(money.GetProperty("crewVan").GetInt32(), Is.EqualTo(1), $"with what was in it. He was told: {money.GetProperty("news").GetString()}");
        Assert.That(Get(Here(amy, "foot", at, yaw), "ride"), Is.Not.Null, "and she's still on her way");
    }

    [Test]
    public void SomebodyWhoDiesIsStillLyingThereOnceTheVansGone()
    {
        using var server = new TestServer(null, On);
        var (owner, crew, at, yaw) = Outside(server, "Amy", "Ben");
        var (amy, ben) = (crew[0], crew[1]);
        var watcher = server.Join("Watcher");
        var amys = amy.Rob(owner);
        Here(amy, "in", at, yaw);
        DriveAwayTests.ToTheVan(amys);
        Assert.That(amys.Send("getin 0"), Has.None.StartsWith("back "));
        var bens = ben.Rob(owner);
        Here(ben, "in", at, yaw);
        BodyTests.Electrocuted(bens, () => amys.Send("sit 0.066"));
        Assert.That(Bodies(Here(watcher, "foot", at, yaw)), Has.Length.EqualTo(1));
        Assert.That(DriveAwayTests.DriveOff(amys, _ =>
        {
            Here(ben, "in", at, yaw);
            Assert.That(Bodies(Here(watcher, "foot", at, yaw)), Has.Length.EqualTo(1), "as it goes");
        }), Has.Some.StartsWith("over Escaped").And.None.StartsWith("back "));
        var gone = Road.OutOfLot(owner.Lot, -6, -5.5f);
        for (int i = 0; i < 4; i++, Thread.Sleep(300))
        {
            Here(amy, "van", gone, yaw);
            var bens2 = Here(ben, "in", at, yaw);
            Assert.That(bens2.GetProperty("seat").GetInt32(), Is.Zero, "he isn't in it");
            Assert.That(Bodies(Here(watcher, "foot", at, yaw)), Has.Length.EqualTo(1), "and after it's gone");
        }
        Assert.That(amy.Need("GET", "/crew").GetProperty("crew").GetProperty("job").GetBoolean(), "he can still go back in");
        Here(ben, "foot", at, yaw);
        Assert.That(Bodies(Here(watcher, "foot", at, yaw)), Is.Empty);
    }

    [Test]
    public void GettingUpAndBeingArrestedOnTheWayBackInLeavesNobodyBehind()
    {
        using var server = new TestServer(null, On);
        var (owner, crew, at, yaw) = Outside(server, "Amy", "Ben");
        var (amy, ben) = (crew[0], crew[1]);
        var watcher = server.Join("Watcher");
        var amys = amy.Rob(owner);
        amys.Stay(0.3f);
        BodyTests.Electrocuted(ben.Rob(owner), () => amys.Stay(0.1f));
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 19.5; amys.Stay(0.3f)) Here(ben, "in", at, yaw);
        Here(ben, "foot", at, yaw);
        var again = ben.Rob(owner);
        again.Stay(0.3f);
        CopOn(ben);
        for (int i = 0; i < 300 && !again.Heard.Exists(l => l.StartsWith("over ")); i++)
        {
            again.Stay(0.1f);
            Here(ben, "in", at, yaw);
        }
        Assert.That(again.Heard, Has.Some.StartsWith("over Busted"));
        Assert.That(Get(Here(ben, "in", at, yaw), "ride"), Is.Not.Null);
        Assert.That(Bodies(Here(watcher, "foot", at, yaw)), Is.Empty, "he's in the car, and not on the floor as well");
    }

    [Test]
    public void QuittingInThePoliceCarLeavesTheBodyWhereItIs()
    {
        using var server = new TestServer(null, On);
        var (owner, crew, at, yaw) = Outside(server, "Amy");
        var amy = crew[0];
        var (eve, watcher) = (server.Join("Eve"), server.Join("Watcher"));
        Here(eve, "foot", at, yaw);
        BodyTests.Electrocuted(eve.Rob(owner));
        var amys = amy.Rob(owner);
        amys.Stay(0.3f);
        Here(amy, "in", at, yaw);
        CopOn(amy);
        for (int i = 0; i < 300 && !amys.Heard.Exists(l => l.StartsWith("over ")); i++)
        {
            amys.Stay(0.1f);
            Here(eve, "in", at, yaw);
            Here(amy, "in", at, yaw);
        }
        Assert.That(amys.Heard, Has.Some.StartsWith("over Busted"));
        Assert.That(Get(Here(amy, "in", at, yaw), "ride"), Is.Not.Null);
        // Amy's game's closed. Eve's still looking at the dark.
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 12; Thread.Sleep(500))
        {
            Here(eve, "in", at, yaw);
            Assert.That(Bodies(Here(watcher, "foot", at, yaw)), Has.Length.EqualTo(1));
        }
        var back = Here(amy, "foot", at, yaw);
        Assert.That((Get(back, "ride"), Get(back, "cell")), Is.EqualTo(((JsonElement?)null, Get(back, "cell"))));
        Assert.That(Get(back, "cell"), Is.Not.Null, "and she's in her cell");
        Assert.That(Bodies(Here(watcher, "foot", at, yaw)), Has.Length.EqualTo(1));
    }
}
