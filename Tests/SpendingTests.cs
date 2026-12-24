using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Money worth having: snacks in the pocket, and things to save up for. (0.9, step 6)</summary>
public class SpendingTests
{
    static string Has(Player p, string what) => p.Need("GET", "/money").GetProperty(what).ToString();

    /// <summary>At the door of the first shop of this kind on the street, with this much in the vault.</summary>
    static int GoTo(TestServer server, Player who, string kind, int cash)
    {
        who.Need("GET", "/money");
        server.Sql("UPDATE money SET vault = $1, bank = 0, bench = '', belt = '' WHERE account = $0", who.Id, cash);
        int lot = Enumerable.Range(0, Business.Blocks * Business.Block).First(l => Business.On(l)?.Id == kind);
        var (at, _) = (Road.Lot(lot).at, 0);
        var (along, left) = Road.From(at.X, at.Y);
        CrewVanTests.Here(who, "foot", along, left);
        return lot;
    }

    [Test]
    public void WhatsToEatGoesInYourPocketUntilItsFull()
    {
        using var server = new TestServer(null, "--testHour", "12");
        var who = server.Join("Hungry");
        int lot = GoTo(server, who, "gas", 500);
        JsonElement Buy(string id) => who.Need("POST", "/money", new { what = "store", id, amount = 1, lot });
        for (int i = 0; i < Toolbelt.Pocket; i++) Buy("drink_soda_can");
        Assert.That(Has(who, "belt"), Is.EqualTo("drink_soda_can 4"));
        Assert.That(Has(who, "bench"), Is.Empty);
        Buy("food_hotdog");
        Assert.That(Has(who, "belt"), Is.EqualTo("drink_soda_can 4"));
        Assert.That(Has(who, "bench"), Is.EqualTo("food_hotdog 1"), "the pocket's full");
        Buy(Toolbelt.Steak);
        Assert.That(Has(who, "bench"), Does.Contain(Toolbelt.Steak + " 1"), "that's a tool");
        Assert.That(Has(who, "vault"), Is.EqualTo((500 - 4 - 3 - 60).ToString()));
    }

    [Test]
    public void SomeOfAFewGoOnTheBenchWhenTheyDontAllFit()
    {
        using var server = new TestServer(null, "--testHour", "12");
        var who = server.Join("Hungrier");
        int lot = GoTo(server, who, "gas", 500);
        who.Need("POST", "/money", new { what = "store", id = "drink_soda_can", amount = 6, lot });
        Assert.That((Has(who, "belt"), Has(who, "bench")), Is.EqualTo(("drink_soda_can 4", "drink_soda_can 2")));
    }

    [Test]
    public void TheHardwareStoreSellsToolsOnTheSmallestStreet()
    {
        using var server = new TestServer(null, "--testHour", "12");
        var who = server.Join("Handy");
        int lot = GoTo(server, who, "hardware", 500);
        who.Need("POST", "/money", new { what = "store", id = Toolbelt.Picks, amount = 1, lot });
        Assert.That(Has(who, "bench"), Is.EqualTo(Toolbelt.Picks + " 1"));
        Assert.That(Has(who, "vault"), Is.EqualTo("420"), "a fifth off");
    }

    static Player OnThePhone(TestServer server, int cash)
    {
        var who = server.Join("Rich");
        who.IsAt("foot");
        who.Need("GET", "/money");
        server.Sql("UPDATE money SET vault = 100, bank = $1 WHERE account = $0", who.Id, cash - 99); // the payphone takes a quarter, so it breaks a dollar
        PhoneTests.Dial(who, Phones.TheMan);
        return who;
    }

    [Test]
    public void PearlPaintIsBoughtOnceAndOnlyThenGoesOnTheVan()
    {
        using var server = new TestServer(null, "--lockPremium", "true");
        var who = OnThePhone(server, Shop.PearlPrice + 50);
        (int status, string text) Paint() => who.Ask("POST", "/me/outfits", new { home = "male_dad", job = "male_burglar", van = Outfits.PearlVan });
        (int status, string text) Buy() => who.Ask("POST", "/money", new { what = "pearl", amount = 1 });
        Assert.That(Paint().status, Is.EqualTo(400), "it isn't theirs");
        Assert.That(Buy().status, Is.EqualTo(200));
        Assert.That(Has(who, "pearl"), Is.EqualTo("True"));
        Assert.That(Has(who, "bank"), Is.EqualTo("50"));
        Assert.That(Buy().status, Is.EqualTo(400), "one's enough");
        Assert.That(Paint().status, Is.EqualTo(204), "and it doesn't take premium");
        Assert.That(who.Need("GET", "/me").GetProperty("van").GetString(), Is.EqualTo(Outfits.PearlVan));
        // Somebody whose premium ran out loses the clothes, and not what they paid the game's own money for.
        server.Sql("UPDATE accounts SET home_outfit = 'male_nerd' WHERE id = $0", who.Id);
        Assert.That(who.Need("GET", "/me").GetProperty("van").GetString(), Is.EqualTo(Outfits.PearlVan));
        Assert.That(who.Need("GET", "/me").GetProperty("home").GetString(), Is.EqualTo("male_dad"));
    }

    [Test]
    public void ARackInTheVanMakesRoomForMoreTools()
    {
        using var server = new TestServer();
        var who = OnThePhone(server, Shop.RackPrice);
        server.Sql("UPDATE money SET bench = 'saw 5', belt = '' WHERE account = $0", who.Id);
        int Pack()
        {
            int packed = 0;
            while (who.Ask("POST", "/money", new { what = "pack", id = Toolbelt.Saw, amount = 1 }).status == 200) packed++;
            return packed;
        }
        Assert.That(Pack(), Is.EqualTo(3));
        Assert.That(who.Ask("POST", "/money", new { what = "rack", amount = 1 }).status, Is.EqualTo(200));
        Assert.That(Has(who, "rack"), Is.EqualTo("True"));
        Assert.That(Pack(), Is.EqualTo(1), "nine takes four of them, with one to spare");
        Assert.That(who.Ask("POST", "/money", new { what = "rack", amount = 1 }).status, Is.EqualTo(400));
    }

    [Test]
    public void NobodyWithoutTheMoneyGetsEither()
    {
        using var server = new TestServer();
        var who = OnThePhone(server, Shop.PearlPrice - 1);
        foreach (string what in new[] { "pearl", "rack" }) Assert.That(who.Ask("POST", "/money", new { what, amount = 1 }).text, Does.Contain("afford"), what);
        Assert.That(Has(who, "bank"), Is.EqualTo((Shop.PearlPrice - 100).ToString()));
    }

    /// <summary>What they dropped with a rack all fits back on their belt, and a belt without one still holds what it always has.</summary>
    [Test]
    public void ToolsOffTheFloorFitTheSameBelt()
    {
        var pile = new ToolPile();
        Toolbelt.Add(pile.Tools, Toolbelt.Saw, 4);
        var job = new BreakIn(DemoHouse.Create());
        Assert.That(job.FitsFrom(pile)[Toolbelt.Saw], Is.EqualTo(3));
        job.Me.ToolRoom = Toolbelt.RackRoom;
        Assert.That(job.FitsFrom(pile)[Toolbelt.Saw], Is.EqualTo(4));
    }
}
