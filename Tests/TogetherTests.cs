using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>There's one neighborhood, and everybody's in it: going through a door never takes anybody out of anybody else's sight.</summary>
public sealed class TogetherTests
{
    static readonly int Diner = Enumerable.Range(0, 400).First(i => Business.On(i)?.Id == "diner");

    static JsonElement Say(Player p, string how, float along, float left) => p.Need("POST", "/street/here",
        new { how, time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = along, vanZ = 0, vanYaw = 0 });

    /// <summary>Somewhere on a lot, in the lot's own terms.</summary>
    static JsonElement On(Player p, int lot, string how, float x, float z)
    {
        var at = Road.OutOfLot(lot, x, z);
        var (along, left) = Road.From(at.X, at.Y);
        return Say(p, how, along, left);
    }

    /// <summary>The only other person there, as somebody's game is told about them: how they're seen, and where on the lot.</summary>
    static (string how, Vector2 at) Other(JsonElement heard, int lot)
    {
        var o = heard.GetProperty("others").EnumerateArray().Single();
        var map = Road.At(o.GetProperty("x").GetSingle(), o.GetProperty("z").GetSingle());
        return (o.GetProperty("how").GetString(), Road.InLot(lot, map.X, map.Y));
    }

    [Test]
    public void SomebodyInAShopIsSeenThroughTheGlassAndByWhoeversInThere()
    {
        using var server = new TestServer();
        var (andy, nick) = (server.Join("Andy"), server.Join("Nick"));
        On(andy, Diner, "foot", 8, -2);
        On(nick, Diner, "foot", 6, -2);
        var said = andy.Need("POST", $"/street/{Diner}/rob?walkin=true");
        var body = new Body(andy, "/robbery/" + said.GetProperty("id").GetString(), new Vector3(said.GetProperty("startX").GetSingle(), 0, said.GetProperty("startZ").GetSingle()));
        body.Stay(0.3f);
        On(andy, Diner, "home", 8, 7); // the shop knows where he really is, whatever his game says

        var (how, at) = Other(On(nick, Diner, "foot", 6, -2), Diner);
        Assert.That(how, Is.EqualTo("home"), "through the glass");
        Assert.That(Vector2.Distance(at, new Vector2(body.At.X, body.At.Z)), Is.LessThan(0.1f), "right where he's standing");

        // Once they're both in there, the shop itself shows them to each other, so the street mustn't as well.
        nick.Need("POST", $"/street/{Diner}/rob?walkin=true");
        Assert.That(On(nick, Diner, "home", 6, 6).GetProperty("others").GetArrayLength(), Is.Zero);
        Assert.That(On(andy, Diner, "home", 9, 8).GetProperty("others").GetArrayLength(), Is.Zero);
    }

    [Test]
    public void SomebodyInAShopWithTheirVanMilesAwayStillHearsWhosInThere()
    {
        using var server = new TestServer();
        var (andy, nick) = (server.Join("Andy"), server.Join("Nick"));
        On(andy, Diner, "home", 8, 7);
        var at = Road.OutOfLot(Diner, 6, 6);
        var (along, left) = Road.From(at.X, at.Y);
        var heard = nick.Need("POST", "/street/here",
            new { how = "home", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = along + 1500, vanZ = 0, vanYaw = 0 });
        Assert.That(Other(heard, Diner).how, Is.EqualTo("home"));
    }

    [Test]
    public void SayingYoureInsideOnlyCountsInAShop()
    {
        using var server = new TestServer();
        var (andy, nick) = (server.Join("Andy"), server.Join("Nick"));
        int house = Enumerable.Range(Diner - 3, 7).First(i => i >= 0 && Business.On(i) == null);
        On(andy, house, "foot", 8, -2);
        On(andy, house, "home", 8, 7);
        Assert.That(Other(On(nick, house, "foot", 6, -2), house).how, Is.EqualTo("in"), "it's not his house");
    }

    [Test]
    public void AnOwnerPlanningTheirPlaceOutIsStillStandingInIt()
    {
        using var server = new TestServer();
        var (andy, nick) = (server.Join("Andy"), server.Join("Nick"));
        andy.MoveIn(HouseFile.Write(DemoHouse.Create()));
        andy.Need("POST", "/home", new { home = true });
        On(andy, andy.Lot, "home", 8, 7);
        // The builder says they're home, and nothing about where they are.
        var until = DateTime.UtcNow.AddSeconds(6);
        while (DateTime.UtcNow < until)
        {
            andy.Need("POST", "/home", new { home = true });
            Thread.Sleep(500);
        }
        Assert.That(Other(On(nick, andy.Lot, "foot", 6, -2), andy.Lot).how, Is.EqualTo("home"));
        andy.Need("POST", "/home", new { home = false });
        Assert.That(On(nick, andy.Lot, "foot", 6, -2).GetProperty("others").GetArrayLength(), Is.Zero, "until they've really gone");
    }
}
