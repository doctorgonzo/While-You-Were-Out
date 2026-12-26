using System.Diagnostics;
using System.Numerics;
using System.Text;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Small things the server used to let slide.</summary>
public sealed class LooseEndsTests
{
    static JsonElement Crew(Player p) => p.Need("GET", "/crew").GetProperty("crew");
    static JsonElement Street(Player p) => CrewVanTests.Here(p, "foot", -10);
    static int KeyOf(Player looking, string name) => Street(looking).GetProperty("others").EnumerateArray().Single(o => o.GetProperty("name").GetString()?.StartsWith(name) == true).GetProperty("key").GetInt32();

    [Test]
    public void NobodyGetsMoreOutOfAShopThanTheresInIt()
    {
        static LootDef Cash(int value) => new() { Id = "till_cash", Name = "Cash", Value = value };
        var tv = new LootDef { Id = "tv_crt", Name = "TV", Value = 400 };
        int[] Got(int there, params LootDef[] stolen) => Business.NoMoreCashThan(there, stolen).Select(l => l.Value).ToArray();
        Assert.That(Got(500, Cash(300), tv, Cash(200)), Is.EqualTo(new[] { 300, 400, 200 }), "it's all there");
        Assert.That(Got(350, Cash(300), tv, Cash(200)), Is.EqualTo(new[] { 300, 400, 50 }), "the owner's had some of it");
        Assert.That(Got(0, Cash(300), tv, Cash(200)), Is.EqualTo(new[] { 400 }), "or all of it");
    }

    [Test]
    public void SomebodyKickedOutCantUseTheOldCodeToGetBackIn()
    {
        using var server = new TestServer();
        var (amy, ben, cal) = (server.Join("Amy"), server.Join("Ben"), server.Join("Cal"));
        string code = amy.Need("GET", "/crew").GetProperty("code").GetString();
        foreach (var p in new[] { ben, cal }) p.Need("POST", "/crew/join", new { code });
        amy.Need("POST", "/crew/kick", new { slot = 2 });
        Assert.That(cal.Ask("POST", "/crew/join", new { code }).text, Does.Contain("no crew with that code"));
        string fresh = Crew(amy).GetProperty("code").GetString();
        Assert.That(fresh, Is.Not.EqualTo(code));
        cal.Need("POST", "/crew/join", new { code = fresh });
        Assert.That(Crew(amy).GetProperty("members").GetArrayLength(), Is.EqualTo(3), "being given the new one is being let back in");
    }

    [Test]
    public void AskingAgainDoesntKeepAnInviteUpAndNoMeansNoForABit()
    {
        using var server = new TestServer();
        var (boss, amy, ben) = (server.Join("Runs it"), server.Join("Amy"), server.Join("Ben")); // whoever runs it sees names
        foreach (var p in new[] { boss, amy, ben }) Street(p);
        int key = KeyOf(boss, "Ben");
        amy.Need("POST", "/crew/invite", new { key });
        Thread.Sleep(4000);
        amy.Need("POST", "/crew/invite", new { key });
        Assert.That(Street(ben).GetProperty("invite").GetProperty("seconds").GetInt32(), Is.LessThanOrEqualTo(56), "it runs out when it was always going to");
        ben.Need("POST", "/crew/answer", new { yes = false });
        Assert.That(amy.Ask("POST", "/crew/invite", new { key }).text, Does.Contain("said no"));
        Assert.That(Street(ben).GetProperty("invite").ValueKind, Is.EqualTo(JsonValueKind.Null));
        boss.Need("POST", "/crew/invite", new { key }); // that was only between the two of them
    }

    [Test]
    public void WhatYouTakeOnYourFirstNightIsYoursToSellOnce()
    {
        using var server = new TestServer();
        var player = server.Join("New");
        player.IsAt("foot"); // at the storage lot, with the van
        player.Need("GET", "/money");
        (int status, string text) Keep(string what) => player.Ask("POST", "/money", new { what = "firstjob", id = what, amount = 1 });
        foreach (string wrong in new[] { "", "vault", "tv_crt,tv_crt", "jewelry_box,tv_crt,jewelry_box", null })
            Assert.That(Keep(wrong).status, Is.EqualTo(400), $"\"{wrong}\" wasn't in there");
        Assert.That(player.Need("GET", "/money").GetProperty("van").GetString(), Is.Empty);

        Assert.That(Keep("tv_crt,jewelry_box").status, Is.EqualTo(200));
        Assert.That(player.Need("GET", "/money").GetProperty("van").GetString(), Is.EqualTo("jewelry_box 1"));
        Assert.That(player.Need("GET", "/money").GetProperty("storage").GetString(), Does.Contain("tv_crt 1"), "the TV's waiting for the house they're about to build");
        Assert.That(Keep("jewelry_box").status, Is.EqualTo(400), "only once");

        player.Need("POST", "/money", new { what = "unload", amount = 1 });
        PhoneTests.Dial(player, Phones.TheMan);
        int had = player.Need("GET", "/money").GetProperty("vault").GetInt32(); // the call cost them a coin
        player.Need("POST", "/money", new { what = "sell", id = "tv_crt", amount = 1 });
        Assert.That(player.Need("POST", "/money", new { what = "sell", id = "jewelry_box", amount = 1 }).GetProperty("vault").GetInt32(), Is.EqualTo(had + Shop.WorthOf("tv_crt") + Shop.WorthOf("jewelry_box")));
        Assert.That(Keep("jewelry_box").status, Is.EqualTo(400), "and not again once it's sold");
    }

    [Test]
    public void TheTvYouTookGoesInYourOwnHouseForNothing()
    {
        using var server = new TestServer();
        var (kept, bought) = (server.Join("Kept"), server.Join("Bought"));
        var house = StandIns.Starters.First(s => s.name == "Rental").house;
        house.Loot.Add(StandIns.For(0).Loot.First(l => l.Id == "tv_crt"));
        string text = HouseFile.Write(house);
        int After(Player who)
        {
            who.Need("GET", "/house");
            who.Need("GET", "/money");
            if (who == kept) who.Need("POST", "/money", new { what = "firstjob", id = "tv_crt,jewelry_box", amount = 1 });
            who.Need("PUT", "/house", new { house = text, robbed = 0 });
            return who.Need("GET", "/money").GetProperty("vault").GetInt32();
        }
        Assert.That(After(kept) - After(bought), Is.EqualTo(Shop.PriceOf("tv_crt")));
        Assert.That(kept.Need("GET", "/money").GetProperty("storage").GetString(), Does.Not.Contain("tv_crt"), "it's on the stand now");
    }

    [Test]
    public void WhatsInTheVanCanBeCarriedInAtHomeOneThingAtATime()
    {
        using var server = new TestServer();
        var player = server.Join("Mover");
        var house = StandIns.Starters.First(s => s.name == "Rental").house;
        house.Proved = true;
        player.MoveIn(HouseFile.Write(house));
        player.Need("GET", "/money");
        server.Sql("UPDATE money SET van = 'tv_crt 2,jewelry_box 1' WHERE account = $0", player.Id);
        (int status, string text) Carry(string what) => player.Ask("POST", "/money", new { what = "carry", id = what, amount = 1 });
        JsonElement Money() => player.Need("GET", "/money");
        float outside = Road.PlotStart(player.Lot / 2) + Road.Plot / 2, side = player.Lot % 2 == 0 ? 1 : -1;
        void Park(float along, string how = "foot") => player.Need("POST", "/street/here", new { how, time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = outside, y = 0, z = side * 5, yaw = 0, pitch = 0, flags = 0, vanX = along, vanZ = side * 2.9f, vanYaw = 90, arms = "tv_crt" });

        Park(outside + 60);
        Assert.That(Carry("tv_crt").text, Does.Contain("outside your house"));
        Park(outside);
        Assert.That(Carry("piano").status, Is.EqualTo(400), "that was never in there");
        Assert.That(Carry(null).status, Is.EqualTo(400));
        int had = Money().GetProperty("vault").GetInt32();
        Assert.That(Carry("tv_crt").status, Is.EqualTo(200));
        Assert.That(Money().GetProperty("van").GetString(), Is.EqualTo("jewelry_box 1,tv_crt 1"), "only the one");

        JsonElement PutIn(params string[] ids)
        {
            var now = HouseFile.Read(player.Need("GET", "/house").GetProperty("house").GetString());
            now.TryGetFrontDoor(out var door, out var outward);
            foreach (string id in ids) Catalog.Find(id).Place(now, door.Center - outward * 0.6f, 0);
            return player.Need("PUT", "/house", new { house = HouseFile.Write(now), robbed = 0 });
        }
        Assert.That(PutIn("tv_crt").GetProperty("proved").GetBoolean(), Is.True, "anybody could walk up to it, so there's nothing to prove");
        Assert.That(Money().GetProperty("vault").GetInt32(), Is.EqualTo(had), "it was free");
        Assert.That(Money().GetProperty("storage").GetString(), Does.Not.Contain("tv_crt"), "it's in the house now");
        Assert.That(PutIn("jewelry_box").GetProperty("proved").GetBoolean(), Is.False, "one that's bought still needs proving");
    }

    [Test]
    public void NobodyWhosBeenHereAWhileGetsAFirstNight()
    {
        using var server = new TestServer();
        var old = server.Join("Old");
        old.Need("GET", "/money");
        old.Need("GET", "/house");
        server.Sql("UPDATE money SET insured_until = 0 WHERE account = $0", old.Id);
        Assert.That(old.Ask("POST", "/money", new { what = "firstjob", id = "tv_crt", amount = 1 }).status, Is.EqualTo(400));
    }

    [Test]
    public void HeOnlyBuysFromSomebodyWhosCalledHim()
    {
        using var server = new TestServer();
        var player = server.Join("Seller");
        player.IsAt("foot"); // at the storage lot, where the phone is
        player.Need("GET", "/money");
        server.Sql("UPDATE money SET storage = 'jewelry_box 2' WHERE account = $0", player.Id);
        (int status, string text) Sell() => player.Ask("POST", "/money", new { what = "sell", id = "jewelry_box", amount = 1 });
        Assert.That(Sell().text, Does.Contain("not on the phone"));
        PhoneTests.Dial(player, Phones.Bank);
        Assert.That(Sell().status, Is.EqualTo(400), "that's the bank");
        PhoneTests.Dial(player, Phones.TheMan);
        Assert.That(Sell().status, Is.EqualTo(200));
        CrewVanTests.Here(player, "foot", 60);
        Assert.That(Sell().status, Is.EqualTo(400), "down the road from it");
    }

    static (Player who, Body body) GoShopping(TestServer server, string name)
    {
        var who = server.Join(name);
        who.Need("GET", "/money");
        server.Sql("UPDATE money SET belt = 'wire_cutters 1', insured_until = 0, fresh = 0 WHERE account = $0", who.Id);
        server.Sql("INSERT INTO cased VALUES ($0, 3, $1)", who.Id, new Casing(StandIns.For(3)).Subjects[0].Id);
        var job = who.Need("POST", "/street/3/rob?walkin=true");
        var at = HouseFile.Read(job.GetProperty("house").GetString()).Start;
        var body = new Body(who, "/robbery/" + job.GetProperty("id").GetString(), at);
        body.Stay(0.5f);
        return (who, body);
    }

    [Test]
    public void ClosingTheGameInAnOpenShopIsntDyingInItAndDoesntUseUpThePhotos()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (who, body) = GoShopping(server, "Shopper");
        who.Need("DELETE", body.Path);
        Assert.That(who.Need("GET", "/money").GetProperty("belt").GetString(), Does.Contain("wire_cutters"));
        Assert.That(server.Said, Does.Not.Contain("from casing"), "not till they rob it");
        Assert.That(server.Sql("SELECT COUNT(*) FROM cased WHERE account = $0", who.Id)[0][0], Is.EqualTo(1L), "nobody robbed anything");

        // At a house it still is.
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        server.Sql("INSERT INTO cased VALUES ($0, $1, $2)", who.Id, owner.Lot, new Casing(HouseFile.Read(ServerTests.House)).Subjects[0].Id);
        var inside = who.Rob(owner);
        inside.Stay(0.3f);
        who.Ask("DELETE", inside.Path);
        Assert.That(who.Need("GET", "/money").GetProperty("belt").GetString(), Does.Not.Contain("wire_cutters"));
        Assert.That(server.Sql("SELECT COUNT(*) FROM cased WHERE account = $0", who.Id)[0][0], Is.EqualTo(1L), "only the shop's are left");
    }

    /// <summary>One cop, somebody painting, and whatever their game's doing. Returns how many times they were caught, and whether anybody's still after them.</summary>
    static (int caught, bool chased) Run(float seconds, Func<float, Vector2?> feet, Func<float, (Vector2, bool)?> quiet)
    {
        var chases = new StreetChases();
        var now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var them = new Vector2(0, 15);
        var cop = new Officer { Id = 7, Kind = PatrolKind.OnFoot, X = 0, Z = 0, Yaw = 0, Heading = 0 };
        int caught = 0;
        for (float t = 0; t < seconds; t += 0.1f)
        {
            float at = t;
            chases.Run(now = now.AddSeconds(0.1), false, [cop], t < 1 ? [(1L, them)] : [], _ => feet(at), _ => false, _ => caught++, quiet: _ => quiet(at));
        }
        return (caught, chases.Now.Any(c => !c.GoingBack && !c.Caught));
    }

    [Test]
    public void ClosingTheGameIsNoWayOutOfAFootChase()
    {
        var far = new Vector2(0, 28); // well ahead of them
        Vector2? Feet(float t) => t < 1 ? new Vector2(0, 15) : null;
        Assert.That(Run(1.3f, Feet, _ => (far, false)), Is.EqualTo((0, true)), "they don't stop because somebody's game has");
        Assert.That(Run(1.3f, Feet, _ => (far, true)).caught, Is.EqualTo(1), "gone is caught, and only once");
        Assert.That(Run(20, Feet, _ => (far, false)).caught, Is.EqualTo(1), "they walk up to wherever they were left standing");
        Assert.That(Run(1.3f, Feet, _ => null), Is.EqualTo((0, false)), "indoors, or in a van, is still away");
    }

    [Test]
    public void WhoeverPaintsAndClosesTheGameIsFined()
    {
        const float back = StorageLot.FrontAt + StorageLot.RowDepth;
        float x = 6 - StorageLot.Length / 2;
        var (copAlong, copLeft) = Road.From(x, back + 12);
        using var server = new TestServer(null, "--testCop", FormattableString.Invariant($"{copAlong},{copLeft},180"));
        var amy = server.Join("Amy");
        amy.Need("GET", "/money");
        server.Sql("UPDATE money SET belt = 'spray_can 1' WHERE account = $0", amy.Id);
        var (along, left) = Road.From(x, back + 1);
        CrewVanTests.Here(amy, "foot", along, left);
        amy.Need("POST", "/graffiti/start", new { lot = -1, piece = 0, x = 6, y = 1.4f, z = back, yaw = 0 });
        int heat = 0;
        for (int i = 0; i < 20 && heat < 3; i++, Thread.Sleep(100)) heat = CrewVanTests.Here(amy, "foot", along, left).GetProperty("heat").GetInt32();
        Assert.That(heat, Is.EqualTo(3), "they saw her");
        // Nobody else is playing, so nobody's game is there to keep the police moving.
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 25 && !server.Said.Contains("fine for graffiti");) Thread.Sleep(250);
        Assert.That(server.Said, Does.Contain("fine for graffiti"));
        Thread.Sleep(5500);
        Assert.That(server.Said.Split("fine for graffiti"), Has.Length.EqualTo(2), "once");
    }

    [Test]
    public void TheNearestHouseIsWhatItAlwaysWasAndFarOffIsNoSlower()
    {
        static int Before(float along)
        {
            while (along > 0 && Road.HouseAt(along) < 0) along -= Road.Plot / 2;
            return Math.Max(0, Road.HouseAt(along));
        }
        for (float along = -60; along < Road.NorthEnd(32) + 200; along += 0.37f) Assert.That(Road.NearestHouse(along), Is.EqualTo(Before(along)), $"{along}");
        var took = Stopwatch.StartNew();
        foreach (float along in new[] { 1e9f, float.MaxValue, float.PositiveInfinity, float.NaN, float.MinValue }) Road.NearestHouse(along);
        Assert.That(took.ElapsedMilliseconds, Is.LessThan(100));
    }

    [Test]
    public void AFloodOfReportsDoesntKeepOutTheNextRealOne()
    {
        using var server = new TestServer();
        string folder = Path.Combine(server.Folder, "reports");
        Directory.CreateDirectory(folder);
        for (int i = 0; i < 400; i++)
        {
            string file = Path.Combine(folder, $"flood{i:000}.json");
            File.WriteAllText(file, JsonSerializer.Serialize(new { What = "x", From = "game", Times = i == 0 ? 2 : 1 }));
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-2).AddMinutes(i));
        }
        var reply = server.Http.PostAsync(server.Address + "/report", new StringContent(JsonSerializer.Serialize(new { from = "game", version = "0.1.2", what = "Something real", where = "A.B ()", log = "" }), Encoding.UTF8, "application/json")).Result;
        Assert.That((int)reply.StatusCode, Is.EqualTo(204));
        var left = Directory.GetFiles(folder, "*.json").Select(Path.GetFileName).ToList();
        Assert.That(left, Has.Count.EqualTo(400).And.Member("flood000.json").And.No.Member("flood001.json"), "the oldest that only happened once makes room");
        Assert.That(left.Count(f => !f.StartsWith("flood")), Is.EqualTo(1));
    }

    [Test]
    public void SomebodyNewIsSentToAHouseThatWontKillThem()
    {
        const float Noon = 12;
        var all = Enumerable.Range(0, 32).Where(l => Business.On(l) == null).ToArray();
        int day = Enumerable.Range(0, 50).First(d => !Residents.IsHome(0, d, Noon) && !Residents.IsHome(16, d, Noon));
        int? Pick(IEnumerable<int> open, int from) => StandIns.Easiest(open.Select(l => (l, (float)Math.Abs(l - from))), day, Noon);
        Assert.That(StandIns.Nasty(StandIns.For(0)), Is.Zero, "there has to be one with nothing in it");
        Assert.That(Pick(all, 3), Is.EqualTo(0), "the nearer of the two like that");
        Assert.That(Pick(all, 14), Is.EqualTo(16));
        Assert.That(Pick(all.Where(l => l != 0 && l != 16), 3), Is.Not.Null.And.Matches<int>(l => StandIns.Nasty(StandIns.For(l)) < 3), "and if somebody lives on both, one that's nearly as easy");
        Assert.That(Pick([], 3), Is.Null);
        int home = Enumerable.Range(0, 50).First(d => Residents.IsHome(0, d, Noon) && !Residents.IsHome(16, d, Noon));
        Assert.That(StandIns.Easiest([(0, 1f), (16, 90f)], home, Noon), Is.EqualTo(16), "farther is better than somebody home");
    }

    [Test]
    public void OnlyTheCrewWhoseVanLeftLosesWhatWasInIt()
    {
        using var server = new TestServer();
        var (owner, amy, ben, eve) = (server.Join("Owner"), server.Join("Amy"), server.Join("Ben"), server.Join("Eve"));
        owner.MoveIn(ServerTests.House);
        ben.Need("POST", "/crew/join", new { code = amy.Need("GET", "/crew").GetProperty("code").GetString() });
        var (at, _) = Road.Lot(owner.Lot);
        float here = Road.From(at.X, at.Y).along;
        CrewVanTests.Here(amy, "van", here);
        var first = amy.Rob(owner);
        ServerTests.WalkIn(first);
        ServerTests.StealJewelry(first);
        var second = ben.Rob(owner);
        ServerTests.GetAway(first);
        string incident = (string)server.Sql("SELECT incident FROM crew_haul")[0][0];
        server.Sql("INSERT INTO crew_haul (leader, what, worth, shares, incident) VALUES ($0, 'tv_crt', 10, $1, $2)", eve.Id, eve.Id.ToString(), incident); // another crew, in on the same one
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 26 && CrewVanTests.Here(amy, "van", here + 90).GetProperty("leash").GetInt32() != -1; Thread.Sleep(200)) second.Stay(0.1f);
        Assert.That(server.Sql("SELECT leader FROM crew_haul").Select(r => r[0]), Is.EqualTo(new object[] { eve.Id }));
    }
}
