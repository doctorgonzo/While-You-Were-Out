using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Being stopped settles the price on your head, wherever it happens, and whoever stopped you gets it. (Issue 54)</summary>
public sealed class BountyTests
{
    static long Of(TestServer server, Player p, string what) => (long)server.Sql($"SELECT {what} FROM money WHERE account = $0", p.Id)[0][0];
    static void Wanted(TestServer server, Player p, int bounty, int vault = 5000) =>
        server.Sql("UPDATE money SET bounty = $0, vault = $1, bank = 0, insured_until = 0 WHERE account = $2", bounty, vault, p.Id);
    static string News(Player p) => p.Need("GET", "/money").GetProperty("news").GetString()!;
    static void Die(Player p, string path) => p.Ask("DELETE", path);

    static (Player owner, Player robber) Two(TestServer server)
    {
        var (owner, robber) = (server.Join("Owner"), server.Join("Robber"));
        owner.MoveIn(ServerTests.House);
        foreach (var p in new[] { owner, robber }) News(p); // so there's an account to look at, and nothing old to hear
        robber.IsAt("foot");
        return (owner, robber);
    }

    [Test]
    public void DyingInOneOfOursSettlesItWithThePolice()
    {
        using var server = new TestServer();
        var (owner, robber) = Two(server);
        // Houses of ours, and not shops: walking out of one that's open isn't dying in it.
        var ours = Enumerable.Range(0, 12).Where(l => l != owner.Lot && l != robber.Lot && Business.On(l) == null).Take(2).ToArray();
        const int dying = 5000 * Shop.HospitalPercent / 100 + Shop.ImpoundFee;
        Wanted(server, robber, 0);
        Die(robber, "/robbery/" + robber.Need("POST", $"/street/{ours[0]}/rob").GetProperty("id").GetString());
        Assert.That(Of(server, robber, "vault + bank"), Is.EqualTo(5000 - dying));
        Assert.That(News(robber), Does.Not.Contain("on your head"), "nothing to settle, nothing to say");

        Wanted(server, robber, 432);
        long owners = Of(server, owner, "vault + bank");
        Die(robber, "/robbery/" + robber.Need("POST", $"/street/{ours[1]}/rob").GetProperty("id").GetString());
        Assert.That(Of(server, robber, "bounty"), Is.EqualTo(0));
        Assert.That(Of(server, robber, "vault + bank"), Is.EqualTo(5000 - dying - 432));
        Assert.That(News(robber), Does.Contain("The police got the $432 on your head. That's settled."));
        Assert.That(Of(server, owner, "vault + bank"), Is.EqualTo(owners));
    }

    [Test]
    public void DyingInSomebodysHousePaysThemOnlyWhatTheyHave()
    {
        using var server = new TestServer();
        var (owner, robber) = Two(server);
        Wanted(server, robber, 2000, 1500);
        long before = Of(server, owner, "vault");
        Die(robber, robber.Rob(owner).Path);
        long got = Of(server, owner, "vault") - before;
        Assert.That(got, Is.GreaterThan(0).And.LessThan(1500), "what was left after the hospital");
        Assert.That((Of(server, robber, "bounty"), Of(server, robber, "vault + bank")), Is.EqualTo((0L, 0L)));
        Assert.That(News(robber), Does.Contain($"Whoever owns the house got ${got:n0} of the $2,000 on your head"));
        Assert.That(News(owner), Does.Contain($"A burglar died in your house. The ${got:n0} on their head is in your vault."));
    }

    [Test]
    public void BeingArrestedInSomebodysHousePaysThem()
    {
        using var server = new TestServer();
        var (owner, robber) = Two(server);
        server.Stop();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        server.Sql("INSERT OR REPLACE INTO lot_scenes (lot, gone, alarm, police, taped) VALUES ($0, '', $1, $2, 0)", owner.Lot, now, now + 15);
        Wanted(server, robber, 300);
        server.Start();
        robber.IsAt("foot");
        long before = Of(server, owner, "vault");
        var burglar = robber.Rob(owner);
        ServerTests.WalkIn(burglar);
        for (int i = 0; i < 500 && !burglar.Heard.Exists(l => l.StartsWith("over")); i++) burglar.Stay(0.1f);
        Assert.That(burglar.Heard, Has.Some.StartsWith("over Busted"));
        Assert.That(Of(server, robber, "bounty"), Is.EqualTo(0));
        Assert.That(Of(server, robber, "vault + bank"), Is.EqualTo(4700), "the fine's for later, on the way out");
        Assert.That(Of(server, owner, "vault") - before, Is.EqualTo(300));
        Assert.That(News(owner), Does.Contain("A burglar got arrested in your house. The $300 on their head is in your vault."));
    }

    [Test]
    public void WhatTheyLoadedBeforeTheyDiedIsPartOfIt()
    {
        using var server = new TestServer();
        var (owner, ben) = Two(server);
        var amy = server.Join("Amy");
        News(amy);
        amy.IsAt("foot");
        ben.Need("POST", "/crew/join", new { code = amy.Need("GET", "/crew").GetProperty("code").GetString() });
        var house = HouseFile.Read(ServerTests.House);
        Catalog.Find("vcr").Place(house, new Vector3(8, 0, -4), 0); // out by the curb
        house.Settle();
        owner.MoveIn(HouseFile.Write(house));
        // Nobody's insured, or it'd just go back.
        server.Sql("UPDATE money SET insured_until = 0");
        Wanted(server, ben, 100);
        long before = Of(server, owner, "vault");
        var bens = ben.Rob(owner);
        var loot = HouseFile.Read(HouseFile.Write(house)).Loot;
        int vcr = loot.FindLastIndex(l => l.Id == "vcr");
        Assert.That(bens.Walk(7.4f, -4));
        bens.Stay(1);
        bens.Send($"take {vcr}");
        Assert.That(bens.Walk(5, -4.5f, 1.5f) && bens.Walk(5, -3.5f, 1.5f));
        bens.Send("load");
        Die(ben, bens.Path);
        int share = loot[vcr].Value * Shop.BountyPercent / 100;
        Assert.That(share, Is.GreaterThan(0));
        Assert.That(Of(server, ben, "bounty"), Is.EqualTo(0), "they don't walk away with a fresh one");
        Assert.That(Of(server, owner, "vault") - before, Is.EqualTo(100 + share));
        Assert.That(News(ben), Does.Contain($"got the ${100 + share:n0} on your head").And.Not.Contain("bounty on you until"));
    }

    [Test]
    public void GettingAwayKeepsItAndSoDoesARestart()
    {
        using var server = new TestServer();
        var (owner, robber) = Two(server);
        server.Sql("UPDATE money SET insured_until = 0");
        Wanted(server, robber, 200);
        robber.Rob(owner).Send("move 0.1 7 0 -4.5 0 0 0");
        server.Stop();
        server.Start();
        Assert.That(Of(server, robber, "bounty"), Is.EqualTo(200), "that wasn't their doing");
        robber.IsAt("foot");
        var burglar = robber.Rob(owner);
        ServerTests.WalkIn(burglar);
        ServerTests.StealJewelry(burglar);
        ServerTests.GetAway(burglar);
        int jewelry = HouseFile.Read(ServerTests.House).Loot[ServerTests.Jewelry].Value;
        long now = 200 + jewelry * Shop.BountyPercent / 100;
        Assert.That(Of(server, robber, "bounty"), Is.EqualTo(now));
        Assert.That(News(robber), Does.Contain($"There's a ${now:n0} bounty on you until somebody stops you."));
    }
}
