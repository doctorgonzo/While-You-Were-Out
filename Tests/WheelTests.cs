using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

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

    [Test]
    public void OneButtonIsTheHeadlampOnATapAndTheWheelWhenHeld()
    {
        var button = new WhileYouWereOut.Rules.TapOrHold();
        (bool, bool, bool) Run(bool down, bool up, bool can, float now)
        {
            button.Run(down, up, can, now);
            return (button.Tapped, button.HoldBegan, button.Holding);
        }
        Assert.That(Run(true, false, true, 0), Is.EqualTo((false, false, false)), "it could be either");
        Assert.That(Run(false, true, true, 0.1f), Is.EqualTo((true, false, false)), "a tap, once it's let go of");
        Assert.That(Run(false, true, true, 0.12f), Is.EqualTo((false, false, false)), "only once");

        Run(true, false, true, 1);
        Assert.That(Run(false, false, true, 1.3f), Is.EqualTo((false, true, true)));
        Assert.That(Run(false, false, true, 1.4f), Is.EqualTo((false, false, true)), "still held");
        Assert.That(Run(false, true, true, 2), Is.EqualTo((false, false, false)), "and letting go isn't a tap");

        Assert.That(Run(true, true, true, 3), Is.EqualTo((true, false, false)), "all in one frame");
        Assert.That(Run(true, false, false, 4), Is.EqualTo((true, false, false)), "no waiting when there's no wheel");
        Assert.That(Run(false, false, true, 4.5f), Is.EqualTo((false, false, false)), "and it doesn't turn into one");
        Run(true, false, true, 5);
        Assert.That(Run(false, false, false, 5.3f), Is.EqualTo((false, false, false)), "something else took the screen");
    }

    [Test]
    public void LinesAreInTheVoiceTheyPicked()
    {
        using var server = new TestServer(null, "--lockPremium", "true");
        server.Join("Runs it");
        Player amy = server.Join("Amy"), cal = server.Join("Cal");
        amy.Need("POST", "/me/outfits", new { home = "female_mom", job = "female_burglar" });
        Assert.That(amy.Need("GET", "/me").GetProperty("voice").GetString(), Is.Empty, "not picked yet");
        Assert.That(Voice(), Is.EqualTo("c"), "so it goes with her clothes");

        Assert.That(amy.Ask("POST", "/me/outfits", new { home = "female_mom", job = "female_burglar", voice = "z" }).status, Is.EqualTo(400));
        amy.Need("POST", "/me/outfits", new { home = "female_mom", job = "female_burglar", voice = "a" }); // without premium
        amy.Need("POST", "/me/outfits", new { home = "female_mom", job = "male_burglar", voice = "" });
        Assert.That(amy.Need("GET", "/me").GetProperty("voice").GetString(), Is.EqualTo("a"), "changing clothes leaves it alone");
        Thread.Sleep(1100);
        Assert.That(Voice(), Is.EqualTo("a"));
        foreach (string voice in Outfits.Voices)
        {
            amy.Need("POST", "/me/outfits", new { home = "female_mom", job = "female_burglar", voice });
            Assert.That(amy.Need("GET", "/me").GetProperty("voice").GetString(), Is.EqualTo(voice));
        }

        string? Voice()
        {
            Said(amy, 0);
            amy.Need("POST", "/street/say", new { what = "chat_cops" });
            return Said(cal, 10).Single().GetProperty("voice").GetString();
        }
    }
}
