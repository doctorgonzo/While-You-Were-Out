using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The server can move to another address, and everybody's still themselves there.</summary>
public sealed class MovingTests
{
    const string Secret = "a-secret-that-is-only-in-this-test-and-nowhere";

    [Test]
    public void AServerGoesByItsFirstName()
    {
        void Reads(string text, string address, string knownAs)
        {
            var home = HomeServer.Read(text);
            Assert.That((home.Address, home.KnownAs), Is.EqualTo((address, knownAs)), $"\"{text}\"");
        }
        Reads("https://old.example\r\n", "https://old.example", "old.example");
        Reads("https://Old.Example/", "https://Old.Example", "old.example");
        Reads("http://localhost:5180", "http://localhost:5180", "localhost:5180");
        Reads("https://new.example old.example", "https://new.example", "old.example");
        Reads("https://new.example/\r\nhttps://Old.Example/\r\n", "https://new.example", "old.example");
        Reads("https://new.example localhost:5180", "https://new.example", "localhost:5180");
        Reads("", "", "");
        Reads(null, "", "");
    }

    /// <summary>What every game out there has always sent, worked out the long way. If this changes, everybody with a key loses their house.</summary>
    [Test]
    public void KeysAreTheOnesTheyAlwaysWere()
    {
        string always = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes("While You Were Out\nold.example"))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.That(HomeServer.KeyFor(Secret, HomeServer.Read("https://old.example").KnownAs), Is.EqualTo(always));
        Assert.That(HomeServer.KeyFor(Secret, "other.example"), Is.Not.EqualTo(always), "and no other server gets it");
    }

    [Test]
    public void AReleaseThatWouldLeaveKeysBehindIsStopped()
    {
        HomeServer last = HomeServer.Read("https://old.example"), moved = HomeServer.Read("https://new.example old.example");
        Assert.That(last.WhyNotAfter(last), Is.Null);
        Assert.That(moved.WhyNotAfter(last), Is.Null);
        Assert.That(HomeServer.Read("https://third.example old.example").WhyNotAfter(moved), Is.Null, "however often it moves");
        Assert.That(HomeServer.Read("https://new.example").WhyNotAfter(last), Does.Contain("\"https://new.example old.example\""), "and it says what to write");
        Assert.That(HomeServer.Read("https://third.example new.example").WhyNotAfter(moved), Does.Contain("old.example"), "it's the first name that counts");
    }

    [Test]
    public void EverybodyIsStillThemselvesAfterAMove()
    {
        using var server = new TestServer();
        string first = server.Address, firstName = HomeServer.Read(first).KnownAs;
        var before = new Player(server, "Mover", HomeServer.KeyFor(Secret, firstName));
        before.MoveIn(HouseFile.Write(StandIns.For(before.Lot)));
        string house = before.Ask("GET", "/house").text, money = before.Need("GET", "/money").GetProperty("vault").GetRawText();

        server.MoveAway();
        Assert.That(server.Address, Is.Not.EqualTo(first));
        Assert.That(before.Ask("GET", "/me").status, Is.EqualTo(200), "still signed in, too");

        var after = new Player(server, "Mover", HomeServer.KeyFor(Secret, HomeServer.Read($"{server.Address} {firstName}").KnownAs));
        Assert.That((after.Id, after.Lot), Is.EqualTo((before.Id, before.Lot)));
        Assert.That(after.Ask("GET", "/house").text, Is.EqualTo(house));
        Assert.That(after.Need("GET", "/money").GetProperty("vault").GetRawText(), Is.EqualTo(money));

        var stranger = new Player(server, "Mover", HomeServer.KeyFor(Secret, HomeServer.Read(server.Address).KnownAs));
        Assert.That(stranger.Id, Is.Not.EqualTo(before.Id), "which is what happened without the first name");
    }
}
