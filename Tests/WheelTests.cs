using System.Text.Json;
using NUnit.Framework;

namespace WhileYouWereOut.Tests;

/// <summary>The wheel of lines and emotes (docs/plan-crews.md, stage 7).</summary>
public sealed class WheelTests
{
    static JsonElement[] Said(Player p, float x) => [.. CrewVanTests.Here(p, "foot", x).GetProperty("said").EnumerateArray()];

    [Test]
    public void PeopleNearbyHearTheWheelAndSoDoesACrewFromAnywhere()
    {
        using var server = new TestServer();
        Player amy = server.Join("Amy"), ben = server.Join("Ben"), cal = server.Join("Cal");
        Assert.That(amy.Ask("POST", "/street/say", new { what = "chat_cops" }).status, Is.EqualTo(400), "she isn't out there yet");
        Said(amy, 0); Said(ben, 300); Said(cal, 10);
        ben.Need("POST", "/crew/join", new { code = amy.Need("GET", "/crew").GetProperty("code").GetString() });

        Assert.That(amy.Ask("POST", "/street/say", new { what = "you all suck" }).status, Is.EqualTo(400), "only what's on the wheel");
        Assert.That(amy.Ask("POST", "/street/say", new { }).status, Is.EqualTo(400));
        amy.Need("POST", "/street/say", new { what = "chat_cops" });
        Assert.That(amy.Ask("POST", "/street/say", new { what = "chat_go" }).status, Is.EqualTo(400), "not twice in a second");

        var near = Said(cal, 10).Single();
        Assert.That((near.GetProperty("what").GetString(), near.GetProperty("mate").GetBoolean()), Is.EqualTo(("chat_cops", false)));
        Assert.That(near.TryGetProperty("name", out _), Is.False, "a stranger stays one");
        Assert.That(near.GetProperty("x").GetSingle(), Is.EqualTo(0).Within(0.01f), "where she is");
        var far = Said(ben, 300).Single();
        Assert.That((far.GetProperty("mate").GetBoolean(), far.GetProperty("n").GetInt32()), Is.EqualTo((true, near.GetProperty("n").GetInt32())), "her crew hears her anywhere");
        Assert.That(Said(amy, 0), Is.Empty, "she knows what she said");
        Assert.That(Said(cal, 60), Is.Empty, "too far for a stranger");

        Thread.Sleep(1100);
        Said(amy, 0);
        amy.Need("POST", "/street/say", new { what = "emote_wave" });
        var next = Said(cal, 10).Single();
        Assert.That((next.GetProperty("what").GetString(), next.GetProperty("n").GetInt32() != near.GetProperty("n").GetInt32()), Is.EqualTo(("emote_wave", true)));
        Thread.Sleep(3200);
        Said(amy, 0);
        Assert.That(Said(cal, 10), Is.Empty, "and then it's over");
    }
}
