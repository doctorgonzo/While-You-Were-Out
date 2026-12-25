using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Riding in the crew van, and who has it (docs/plan-crews.md, stage 6).</summary>
public sealed class CrewVanTests
{
    static readonly DateTime Began = DateTime.UtcNow;

    internal static JsonElement Here(Player p, string how, float x = 0, float z = 0, float? vanX = null, float vanZ = 0, int moves = 0) =>
        p.Need("POST", "/street/here", new { how, time = (DateTime.UtcNow - Began).TotalSeconds, x, y = 0, z, yaw = 0, pitch = 0, flags = 0, vanX = vanX ?? x, vanZ, vanYaw = 90, moves });

    static JsonElement Mate(JsonElement here, string name) => here.GetProperty("crew").EnumerateArray().Single(m => m.GetProperty("name").GetString()!.StartsWith(name));

    static Player[] CrewOf(TestServer server, params string[] names)
    {
        var all = names.Select(server.Join).ToArray();
        string code = all[0].Need("GET", "/crew").GetProperty("code").GetString();
        foreach (var p in all) Here(p, "foot");
        foreach (var p in all.Skip(1)) p.Need("POST", "/crew/join", new { code });
        return all;
    }

    /// <summary>Does what their game would with a van the server's moved. Returns the number it goes by.</summary>
    static int Moved(Player p, out JsonElement to)
    {
        to = Here(p, "foot").GetProperty("put");
        Assert.That(to.ValueKind, Is.EqualTo(JsonValueKind.Object), "their van's been moved");
        return to.GetProperty("moves").GetInt32();
    }

    static int Ride(Player p, int seat) => p.Need("POST", "/crew/ride", new { seat }).GetProperty("seat").GetInt32();

    [Test]
    public void EverybodyHearsWhatTheDriverHasOnTheRadio()
    {
        using var server = new TestServer();
        var crew = CrewOf(server, "Amy", "Ben");
        var (amy, ben, passerby) = (crew[0], crew[1], server.Join("Cal"));
        Here(amy, "foot", 20);
        Here(ben, "foot", 20);
        Ride(ben, 1);
        JsonElement Tuned(string how, int radio) => amy.Need("POST", "/street/here",
            new { how, time = (DateTime.UtcNow - Began).TotalSeconds, x = 20f, y = 0, z = 0, yaw = 0, pitch = 0, flags = 0, vanX = 20f, vanZ = 0, vanYaw = 90, radio });
        int Heard(Player p, string how) => Here(p, how, 20).GetProperty("others").EnumerateArray().Max(o => o.GetProperty("radio").GetInt32());

        Tuned("van", 4);
        Assert.That((Heard(ben, "ride"), Heard(passerby, "foot")), Is.EqualTo((4, 4)), "in the van, and going by it");
        Tuned("van", 5);
        Assert.That((Heard(ben, "ride"), Heard(passerby, "foot")), Is.EqualTo((5, 5)), "they've turned the dial");
        Tuned("van", 9999);
        Assert.That(Heard(ben, "ride"), Is.Zero, "there's no such station");
        Tuned("foot", 4);
        Assert.That((Heard(ben, "ride"), Heard(passerby, "foot")), Is.EqualTo((4, 4)), "they got out and left it on");
        Tuned("in", 0);
        Assert.That(Heard(passerby, "foot"), Is.Zero, "they've gone in");
        Assert.That(Here(ben, "foot").GetProperty("clock").GetInt64(), Is.EqualTo(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).Within(5000), "so they all hear the same moment of it");
    }

    [Test]
    public void TheCrewRidesInTheLeadersVanAndNobodyElseDrives()
    {
        using var server = new TestServer();
        var crew = CrewOf(server, "Amy", "Ben", "Cal", "Dee");
        var (amy, ben, cal, dee) = (crew[0], crew[1], crew[2], crew[3]);

        // Joining sends your van home, and what your game says about it doesn't count until it's caught up.
        int moves = Moved(ben, out var home);
        var spot = Road.OutOfLot(ben.Lot, 4, -5.5f);
        var at = Road.At(home.GetProperty("x").GetSingle(), home.GetProperty("z").GetSingle());
        Assert.That(System.Numerics.Vector2.Distance(at, spot), Is.LessThan(0.1f), "outside their own house");
        Here(ben, "foot", vanX: 40);
        Assert.That(Mate(Here(amy, "foot"), "Ben").GetProperty("vanX").GetSingle(), Is.EqualTo(home.GetProperty("x").GetSingle()).Within(0.1f));
        Assert.That(Here(ben, "foot", vanX: home.GetProperty("x").GetSingle(), vanZ: home.GetProperty("z").GetSingle(), moves: moves).GetProperty("put").ValueKind, Is.EqualTo(JsonValueKind.Null), "it's caught up");
        Assert.That(Here(amy, "foot").GetProperty("put").ValueKind, Is.EqualTo(JsonValueKind.Null), "the leader's stays where it is");

        Assert.That(amy.Ask("POST", "/crew/ride", new { seat = 1 }).text, Does.Contain("drives"));
        Assert.That(Ride(ben, 1), Is.EqualTo(1));
        Assert.That(Ride(cal, 1), Is.EqualTo(2), "up front's taken, so it's the back");
        Assert.That(Ride(dee, 2), Is.EqualTo(3));

        Assert.That(home.GetProperty("crews").GetBoolean(), Is.False);

        // They're wherever it goes, whatever their own games say.
        Here(amy, "van", x: 12);
        var here = Here(ben, "foot", x: 0, moves: moves);
        Assert.That(here.GetProperty("seat").GetInt32(), Is.EqualTo(1));
        Assert.That(Mate(here, "Amy").GetProperty("leads").GetBoolean());
        var riding = Mate(Here(amy, "van", x: 12), "Ben");
        Assert.That((riding.GetProperty("how").GetString(), riding.GetProperty("x").GetSingle()), Is.EqualTo(("ride", 12f)));

        Assert.That(Ride(ben, 0), Is.Zero);
        Here(ben, "van", x: 12, moves: moves);
        Assert.That(Mate(Here(amy, "van", x: 12), "Ben").GetProperty("how").GetString(), Is.EqualTo("foot"), "only the leader drives");
        Here(ben, "foot", x: 40, moves: moves);
        Assert.That(ben.Ask("POST", "/crew/ride", new { seat = 1 }).text, Does.Contain("not here"));

        cal.Need("POST", "/crew/leave");
        Assert.That(Here(cal, "foot", x: 12).GetProperty("seat").GetInt32(), Is.Zero, "out of the crew, out of the van");
    }

    [Test]
    public void TheVanStopsAndGoesToTheNextOneIfTheLeaderDropsOutAtTheWheel()
    {
        using var server = new TestServer();
        var crew = CrewOf(server, "Amy", "Ben", "Cal");
        var (amy, ben, cal) = (crew[0], crew[1], crew[2]);
        int bens = Moved(ben, out _);
        Ride(ben, 1);
        Ride(cal, 2);
        Here(amy, "van", x: 14);
        JsonElement here = default;
        for (var waited = System.Diagnostics.Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 20; Thread.Sleep(250))
        {
            Here(cal, "ride");
            here = Here(ben, "ride", moves: bens);
            Assert.That(waited.Elapsed.TotalSeconds > 8 || here.GetProperty("put").ValueKind == JsonValueKind.Null, "not for a hiccup");
            if (here.GetProperty("put").ValueKind != JsonValueKind.Null) break;
        }
        Assert.That(here.GetProperty("put").GetProperty("x").GetSingle(), Is.EqualTo(14).Within(0.1f), "Ben has it now, right where it stopped");
        Assert.That(here.GetProperty("put").GetProperty("crews").GetBoolean(), "so his game gives him the wheel");
        Assert.That(here.GetProperty("seat").GetInt32(), Is.Zero, "and he isn't a passenger any more");
        Assert.That(ben.Need("GET", "/crew").GetProperty("crew").GetProperty("leading").GetBoolean());
        Assert.That(Here(cal, "ride").GetProperty("seat").GetInt32(), Is.EqualTo(2), "Cal never had to get up");
        Assert.That(amy.Need("GET", "/crew").GetProperty("crew").GetProperty("members").GetArrayLength(), Is.EqualTo(3), "Amy can still come back");
    }
}
