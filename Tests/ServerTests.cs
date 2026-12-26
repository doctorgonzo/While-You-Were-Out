using System.Net;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using NUnit.Framework;
using WhileYouWereOut.Rules;

[assembly: Parallelizable(ParallelScope.All)]
[assembly: FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
[assembly: LevelOfParallelism(8)]

namespace WhileYouWereOut.Tests;

/// <summary>Players against the real server. Each test has one to itself.</summary>
public sealed class ServerTests
{
    internal static readonly string House = HouseFile.Write(Dark(DemoHouse.Create()));
    internal static readonly int FrontDoor = DoorsOf(DemoHouse.Create()).FindIndex(d => d == EdgeKind.FrontDoor);
    internal static readonly int Jewelry = DemoHouse.Create().Loot.FindIndex(l => l.Id == "jewelry_box");

    static HouseLayout Dark(HouseLayout house)
    {
        house.Proved = true;
        return house;
    }

    static List<EdgeKind> DoorsOf(HouseLayout house) => house.Edges.Where(e => e.IsDoor).Select(e => e.Kind).ToList();

    internal static void WalkIn(Body burglar)
    {
        Assert.That(burglar.Walk(8.5f, -4.5f) && burglar.Walk(8.5f, 1.8f));
        burglar.Send($"door {FrontDoor}");
        Assert.That(burglar.Walk(9.4f, 4) && burglar.Walk(9.4f, 5.5f), "couldn't get in by the front door");
    }

    internal static void StealJewelry(Body burglar)
    {
        Assert.That(burglar.Walk(10.7f, 5.5f));
        burglar.Stay(0.3f);
        burglar.Send($"take {Jewelry}");
        burglar.Stay(0.3f);
    }

    internal static void GetAway(Body burglar)
    {
        foreach (var (x, z) in new[] { (10.7f, 5.5f), (9.4f, 5.5f), (9.4f, 4f), (8.5f, 2.2f), (8.5f, 1.2f), (8.5f, -4.5f), (5f, -4.5f), (5f, -3.5f) })
            for (int tries = 0; tries < 3 && !burglar.Walk(x, z); tries++) { }
        Assert.That(burglar.Send("drive"), Has.Some.StartsWith("over Escaped"), "didn't get away");
    }

    [Test]
    public void GettingAwayWithSomethingGoesOnTheirRecordForTheCrewBoard()
    {
        using var server = new TestServer();
        var (owner, robber) = (server.Join("Owner"), server.Join("Robber"));
        owner.MoveIn(HouseFile.Write(Dark(DemoHouse.Create())));
        robber.Need("POST", "/crew/board", new { up = true });
        robber.Need("GET", "/crew/board"); // the first look at anybody's record is what makes the table
        server.Stop();
        server.Sql("INSERT INTO records VALUES ($0, 2, 2, 0)", robber.Id);
        server.Start();
        robber.IsAt("foot");
        bool Loner() => robber.Need("POST", "/street/here", new { how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = 0, y = 0, z = 0, yaw = 0, pitch = 0, flags = 0, vanX = 0, vanZ = 0, vanYaw = 0 }).GetProperty("loner").GetBoolean();
        Assert.That(Loner(), Is.False, "two alone isn't enough to be told about the board");
        robber.Need("POST", "/crew/board", new { up = true });
        int Jobs() => robber.Need("GET", "/crew/board").GetProperty("cards")[0].GetProperty("jobs").GetInt32();
        Assert.That(Jobs(), Is.EqualTo(2));
        var burglar = robber.Rob(owner);
        WalkIn(burglar);
        StealJewelry(burglar);
        GetAway(burglar);
        Assert.That(Jobs(), Is.EqualTo(3));
        Assert.That(server.Sql("SELECT solo, busted FROM records WHERE account = $0", robber.Id)[0], Is.EqualTo(new object[] { 3L, 0L }));
        robber.Need("POST", "/crew/board", new { up = false });
        Assert.That(Loner(), "three is");
    }

    [Test]
    public void ACrewmateOnAJobIsWhereTheyAreInTheHouse()
    {
        using var server = new TestServer();
        var (owner, robber, friend) = (server.Join("Owner"), server.Join("Robber"), server.Join("Friend"));
        owner.MoveIn(HouseFile.Write(Dark(DemoHouse.Create())));
        friend.Need("POST", "/crew/join", new { code = robber.Need("GET", "/crew").GetProperty("code").GetString() });
        robber.IsAt("foot");
        System.Text.Json.JsonElement Mate() => friend.Need("POST", "/street/here", new { how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = 0, y = 0, z = 0, yaw = 0, pitch = 0, flags = 0, vanX = 0, vanZ = 0, vanYaw = 0 }).GetProperty("crew")[0];
        Assert.That(Mate().GetProperty("job").GetInt32(), Is.EqualTo(0));
        var burglar = robber.Rob(owner);
        WalkIn(burglar);
        var mate = Mate();
        int lot = mate.GetProperty("robbing").GetInt32();
        Assert.That(mate.GetProperty("job").GetInt32(), Is.EqualTo(lot + 1), "counted from one, so none is 0");
        var at = Road.At(mate.GetProperty("x").GetSingle(), mate.GetProperty("z").GetSingle());
        var inside = Road.InLot(lot, at.X, at.Y);
        Assert.That(inside.X, Is.InRange(0, HouseLayout.LotSize));
        Assert.That(inside.Y, Is.InRange(0, HouseLayout.LotSize), "in the house, and not out by the van");
    }

    /// <summary>In the storage unit, a move either got to the server and stays, or it didn't happen at all. (Issue 117)</summary>
    [Test]
    public void WhatsPackedOutlivesAServerThatIsKilled()
    {
        using var server = new TestServer();
        var player = server.Join("Packer");
        player.IsAt("foot"); // the middle of the map is the storage lot
        player.Need("GET", "/money");
        var bricks = new Dictionary<string, int>();
        Toolbelt.Add(bricks, Toolbelt.Brick, 2);
        server.Sql("UPDATE money SET bench = $0 WHERE account = $1", Toolbelt.Write(bricks), player.Id);
        var packed = player.Need("POST", "/money", new { what = "pack", id = Toolbelt.Brick, amount = 1 });
        string Has(JsonElement money) => string.Join(" | ", new[] { "bench", "belt", "vault", "bank" }.Select(k => money.GetProperty(k).ToString()));
        server.Stop(); // it's killed, and never gets to close
        Assert.That(() => player.Ask("POST", "/money", new { what = "pack", id = Toolbelt.Brick, amount = 1 }), Throws.Exception, "nobody's there to take it");
        server.Start();
        Assert.That(Has(player.Need("GET", "/money")), Is.EqualTo(Has(packed)), "what was done is kept, and what wasn't isn't half done");
        Assert.That(server.Said, Does.Contain("the last server never closed properly"), "and the next one says so");
    }

    [Test]
    public void SomebodyNewStartsWithCashAndAnEmptyLot()
    {
        using var server = new TestServer();
        var player = server.Join("Maria");
        var money = player.Need("GET", "/money");
        Assert.That(money.GetProperty("vault").GetInt32() + money.GetProperty("bank").GetInt32(), Is.EqualTo(Shop.StartingCash));
        Assert.That(player.Need("GET", "/house").GetProperty("house").GetString() ?? "", Is.Empty);
        Assert.That(player.Ask("POST", "/session/key", new { key = player.Key }).status, Is.EqualTo(200), "the same key gets back in without a name");
        Assert.That(server.Sql("SELECT COUNT(*) FROM accounts")[0][0], Is.EqualTo(1));
    }

    [Test]
    public void NothingWorksWithoutSigningIn()
    {
        using var server = new TestServer();
        foreach (var (method, path) in new[]
        {
            ("GET", "/me"), ("GET", "/house"), ("PUT", "/house"), ("GET", "/street"), ("GET", "/street/0/look"), ("GET", "/street/0/marks"), ("GET", "/shops/3/look"), ("GET", "/money"), ("POST", "/money"), ("POST", "/home"), ("POST", "/home/tools"), ("POST", "/hospital"),
            ("POST", "/street/0/rob"), ("POST", "/prove"), ("POST", "/robbery/x"), ("GET", "/watch"), ("GET", "/operator/live"), ("POST", "/operator/test"), ("POST", "/station/pay"), ("POST", "/station/free"), ("POST", "/station/open"), ("POST", "/station/take"), ("POST", "/walkin"), ("POST", "/walkin/say"), ("GET", "/tapes"),
            ("GET", "/tapes/1"), ("GET", "/tapes/1/log"), ("PUT", "/tapes/1"), ("GET", "/news"), ("GET", "/shops"), ("POST", "/shops/buy"), ("POST", "/shops/open"), ("GET", "/cased"), ("GET", "/grudges"), ("POST", "/street/here"), ("GET", "/street/passing"), ("GET", "/phone/book"), ("POST", "/phone/call"), ("POST", "/phone/answer"), ("POST", "/phone/say"), ("POST", "/phone/invite"), ("POST", "/phone/hangup"), ("POST", "/me/delete"), ("POST", "/complain"),
        })
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), server.Address + path);
            if (method != "GET") request.Content = new StringContent("{\"how\":\"foot\",\"number\":1,\"text\":\"\"}", System.Text.Encoding.UTF8, "application/json");
            using var reply = server.Http.Send(request);
            // What's only for whoever runs the server doesn't admit to being there.
            Assert.That((int)reply.StatusCode, path.StartsWith("/operator") ? Is.EqualTo(404) : method == "GET" ? Is.EqualTo(401) : Is.AnyOf(400, 401), $"{method} {path}");
        }
    }

    [Test]
    public void ASecondBurglarComesIntoTheSameHouse()
    {
        // Issue 18 said one at a time. Issue 34 says together, in the one house.
        using var server = new TestServer();
        server.Join("Runs it");
        var (one, two) = (server.Join("One"), server.Join("Two"));
        const int lot = 3;
        var first = one.Need("POST", $"/street/{lot}/rob");
        var second = two.Need("POST", $"/street/{lot}/rob");
        Assert.That(second.GetProperty("id").GetString(), Is.Not.EqualTo(first.GetProperty("id").GetString()), "a job of their own");
        Assert.That(second.GetProperty("scene").GetString(), Is.Not.Empty, "in the house as it is right now");
        string reply = one.Need("POST", "/robbery/" + first.GetProperty("id").GetString(), new { number = 1, text = "move 0.1 0 0 0 0 0 0" }).GetProperty("reply").GetString()!;
        Assert.That(reply, Does.Contain("rival 1 "), "and the first one can see them");
        Assert.That(reply, Does.Contain("wears 1 "), "in whatever they came in wearing");
        two.Need("DELETE", "/robbery/" + second.GetProperty("id").GetString());
        Assert.That(one.Need("POST", "/robbery/" + first.GetProperty("id").GetString(), new { number = 2, text = "move 0.1 0 0 0 0 0 0" }).GetProperty("reply").GetString(),
            Does.Contain("rival 1 0 -100 0"), "and see them go");
    }

    [Test]
    public void OnFootAJobStartsAtTheDoorYouWalkedUpToAndItOpensRightAway()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (one, two, liar) = (server.Join("One"), server.Join("Two"), server.Join("Liar"));
        int lot = Enumerable.Range(0, 12).First(l => l != one.Lot && l != two.Lot && l != liar.Lot && l > 3 && Business.On(l) == null);
        var house = StandIns.For(lot);
        Assert.That(house.TryGetFrontDoor(out var front, out var outward));
        var at = front.Center + outward * 1.3f;
        string Where(System.Numerics.Vector3 p) => FormattableString.Invariant($"/street/{lot}/rob?x={p.X}&z={p.Z}&yaw=20");
        var (parked, _) = Parking.Outside(lot);
        void Stand(Player p, System.Numerics.Vector3 spot, float vanOff = 0)
        {
            var (along, left) = Road.From(Road.OutOfLot(lot, spot.X, spot.Z).X, Road.OutOfLot(lot, spot.X, spot.Z).Y);
            p.Need("POST", "/street/here", new { how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = Road.From(parked.X, parked.Y).along + vanOff, vanZ = Road.From(parked.X, parked.Y).left, vanYaw = Parking.Outside(lot).yaw });
        }

        Stand(one, at, vanOff: 40);
        var (status, text) = one.Ask("POST", Where(at));
        Assert.That((status, text.Contains("need the van")), Is.EqualTo((400, true)), "no van, no robbery: " + text);
        Stand(one, at, vanOff: 22);
        Assert.That(one.Ask("POST", Where(at)).text, Does.Contain("need the van"), "next door isn't here");
        Stand(liar, at + outward * 30);
        Assert.That(liar.Need("POST", Where(at)).GetProperty("placed").GetBoolean(), Is.False, "they're nowhere near the door, so it's the curb for them");
        Stand(one, at);
        Assert.That(one.Need("POST", Where(front.Center - outward)).GetProperty("placed").GetBoolean(), Is.False, "nobody starts inside");
        Stand(one, at);
        var job = one.Need("POST", Where(at));
        Assert.That(job.GetProperty("placed").GetBoolean());
        int door = new BreakIn(HouseFile.Read(job.GetProperty("house").GetString())).Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor);
        var said = new Body(one, "/robbery/" + job.GetProperty("id").GetString(), new(at.X, 0, at.Z)).Send(FormattableString.Invariant($"move 0.1 {at.X} 0 {at.Z} 20 0 0"), $"door {door}");
        Assert.That(said.Any(l => l.StartsWith("back ")), Is.False, "they're where they said, and it opened: " + string.Join(" | ", said));

        Stand(two, at);
        Assert.That(two.Need("POST", Where(at)).GetProperty("placed").GetBoolean(), "and so does whoever comes in after them");
    }

    [Test]
    public void FromTheStreetYouSeeABurglarOutInTheYard()
    {
        // Issue 34, step 4: not instanced from outside either.
        using var server = new TestServer();
        server.Join("Runs it");
        var (one, two) = (server.Join("One"), server.Join("Two"));
        var job = one.Need("POST", "/street/3/rob");
        one.Need("POST", "/robbery/" + job.GetProperty("id").GetString(), new { number = 1, text = "move 0.1 0 0 0 0 0 0" });
        two.IsAt("foot");
        var seen = two.Need("POST", "/street/here", new { how = "foot", time = 1.0 });
        var lot = seen.GetProperty("police").EnumerateArray().Single(p => p.GetProperty("lot").GetInt32() == 3);
        Assert.That(lot.GetProperty("burglars").GetArrayLength(), Is.EqualTo(1), "out by the van, in plain sight");
    }

    [Test]
    public void OnTheStreetPeopleWearTheirOwnClothes()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (one, two) = (server.Join("One"), server.Join("Two"));
        one.Need("POST", "/me/outfits", new { home = "female_mom", job = "female_burglar" });
        two.IsAt("foot");
        one.IsAt("foot");
        var seen = two.Ask("POST", "/street/here", new { how = "foot", time = 1.0 }).text;
        Assert.That(seen, Does.Contain("female_mom").And.Not.Contain("burglar"), "the job outfit's for a job (issue 11)");
    }

    [Test]
    public void ADronesNumbersAreLookedAtWhetherItsUpOrNot()
    {
        // They go out to everybody near whoever sent them, and one that can't be written down would be the end of the street for all of them.
        using var server = new TestServer();
        var (one, two) = (server.Join("One"), server.Join("Two"));
        object Spot(double droneX, double yaw = 0, double pitch = 0, double vanYaw = 0, double droneYaw = 0) =>
            new { how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = 0, y = 0, z = 0, yaw, pitch, flags = 0, vanX = 0, vanZ = 0, vanYaw, drone = false, droneX, droneY = 0, droneZ = 0, droneYaw };
        one.IsAt("foot");
        Assert.That(two.Ask("POST", "/street/here", Spot(1e39)).status, Is.EqualTo(400), "too big a number to be anywhere");
        // A turn can be a real number and still be too big to make a direction out of.
        Assert.That(two.Ask("POST", "/street/here", Spot(0, yaw: 3e38)).status, Is.EqualTo(400), "which way they're facing");
        Assert.That(two.Ask("POST", "/street/here", Spot(0, pitch: -3e38)).status, Is.EqualTo(400), "how far up they're looking");
        Assert.That(two.Ask("POST", "/street/here", Spot(0, vanYaw: 3e38)).status, Is.EqualTo(400), "which way the van's facing");
        Assert.That(two.Ask("POST", "/street/here", Spot(0, droneYaw: 3e38)).status, Is.EqualTo(400), "which way the drone's facing");
        Assert.That(two.Ask("POST", "/street/here", Spot(0, yaw: 359.9, pitch: -89, vanYaw: 720, droneYaw: -180)).status, Is.EqualTo(200), "real ones are fine");
        Assert.That(two.Ask("POST", "/street/here", Spot(0)).status, Is.EqualTo(200), "the same from a game with no drone up");
        var seen = one.Ask("POST", "/street/here", Spot(0));
        Assert.That(seen.status, Is.EqualTo(200), seen.text);
        Assert.That(JsonDocument.Parse(seen.text).RootElement.GetProperty("others").GetArrayLength(), Is.EqualTo(1), "and everybody still hears who's about");
        Assert.That(one.Ask("GET", "/street/passing").status, Is.EqualTo(200), "from the menu too");
    }

    [Test]
    public void TheMenuSeesWhoGoesByWithoutBeingOnTheStreet()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (one, two) = (server.Join("One"), server.Join("Secretname"));
        var corner = Road.Lot(one.Lot).at;
        float along = Road.From(corner.X, corner.Y).along;
        void Stand(float x, float z) => two.Need("POST", "/street/here", new { how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x, y = 0, z, yaw = 0, pitch = 0, flags = 0, vanX = along, vanZ = 0, vanYaw = 0, can = 3 });
        JsonElement[] Passing() => [.. one.Need("GET", "/street/passing").GetProperty("others").EnumerateArray()];

        Assert.That(Passing(), Is.Empty);
        Stand(along, 0);
        var seen = Passing().Single();
        Assert.That(seen.GetProperty("name").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(seen.GetProperty("can").GetInt32(), Is.EqualTo(3));
        Assert.That(two.Need("POST", "/street/here", new { how = "foot", time = 1.0 }).GetProperty("others").GetArrayLength(), Is.Zero, "looking doesn't put anybody out there");
        var middle = Road.OutOfLot(one.Lot, 8, -1);
        Stand(Road.From(middle.X, middle.Y).along, Road.From(middle.X, middle.Y).left);
        Assert.That(Passing(), Is.Empty, "it's not for seeing who's on your lawn");
        Assert.That(System.Numerics.Vector2.Distance(Road.At(along + 1000, 0), corner), Is.LessThan(130), "the road comes back around, so how far along it is doesn't say");
        Stand(Enumerable.Range(1, 200).Select(i => along + i * 20f).First(x => System.Numerics.Vector2.Distance(Road.At(x, 0), corner) > 200), 0);
        Assert.That(Passing(), Is.Empty, "or who's across town");
        Stand(along, 0);
        two.Need("POST", "/street/3/rob");
        Assert.That(Passing(), Is.Empty, "or who's on a job");
    }

    [Test]
    public void OnlyWhoeverRunsItSeesNames()
    {
        using var server = new TestServer();
        server.Join("Runs it"); // the first one in from this PC
        var (one, two) = (server.Join("Secretname"), server.Join("Two"));
        two.IsAt("foot");
        one.IsAt("foot");
        Assert.That(two.Ask("GET", "/street").text, Does.Not.Contain("Secretname"));
        Assert.That(two.Ask("POST", "/street/here", new { how = "foot", time = 1.0 }).text, Does.Contain("outfit").And.Not.Contain("Secretname"));
        Assert.That(two.Ask("GET", "/operator/live").status, Is.Not.EqualTo(200));
        Assert.That(two.Ask("GET", "/watch").status, Is.Not.EqualTo(200));
    }

    [Test]
    public void AHouseIsPaidForAndTheServerDoesTheSums()
    {
        using var server = new TestServer();
        var player = server.Join("Builder");
        var house = new HouseLayout();
        for (int x = 4; x < 8; x++)
            for (int z = 4; z < 8; z++) house.Floors.Add(new Tile(x, z));
        for (int i = 4; i < 8; i++)
        {
            house.Edges.Add(new Edge(i, 4, true, i == 5 ? EdgeKind.FrontDoor : EdgeKind.Wall));
            house.Edges.Add(new Edge(i, 8, true, EdgeKind.Wall));
            house.Edges.Add(new Edge(4, i, false, EdgeKind.Wall));
            house.Edges.Add(new Edge(8, i, false, EdgeKind.Wall));
        }
        int bill = Shop.Count(house).Sum(t => Shop.PriceOf(t.Key) * t.Value), cash = player.Need("GET", "/money").GetProperty("vault").GetInt32();
        Assert.That(bill, Is.GreaterThan(0));
        house.Proved = true; // saying so isn't enough
        var saved = player.Need("PUT", "/house", new { house = HouseFile.Write(house), robbed = 0 });
        Assert.That(saved.GetProperty("proved").GetBoolean(), Is.False);
        Assert.That(player.Need("GET", "/money").GetProperty("vault").GetInt32(), Is.EqualTo(cash - bill));
        Assert.That(player.Ask("PUT", "/house", new { house = "rubbish", robbed = 0 }).status, Is.EqualTo(400));
        for (int i = 0; i < 40; i++) Catalog.Find("tv_crt").Place(house, new System.Numerics.Vector3(6, 0, 6), 0);
        Assert.That(player.Ask("PUT", "/house", new { house = HouseFile.Write(house), robbed = 0 }).status, Is.EqualTo(400));
        Assert.That(player.Need("GET", "/money").GetProperty("vault").GetInt32(), Is.EqualTo(cash - bill), "nothing was charged for what was turned down");
    }

    [Test]
    public void AnOldCopyOfAHouseCantBeSavedOverANewerOne()
    {
        using var server = new TestServer();
        var player = server.Join("Two PCs");
        string Painted(int color)
        {
            var house = new HouseLayout();
            house.Floors.Add(new Tile(4 + color, 4));
            return HouseFile.Write(house);
        }
        (int status, long version) Save(string house, long version, string writer)
        {
            var (status, said) = player.Ask("PUT", "/house", new { house, robbed = 0, version, writer });
            return (status, status == 200 ? System.Text.Json.JsonDocument.Parse(said).RootElement.GetProperty("version").GetInt64() : -1);
        }
        string Now() => player.Need("GET", "/house").GetProperty("house").GetString();

        Assert.That(player.Need("GET", "/house").GetProperty("version").GetInt64(), Is.Zero);
        Assert.That(Save(Painted(0), 0, "first"), Is.EqualTo((200, 1L)));
        // The answer never arrived, so the first PC doesn't know. It still gets to carry on.
        Assert.That(Save(Painted(1), 0, "first"), Is.EqualTo((200, 2L)));

        // The second PC has the newest, and builds on it. What the first had left over is from before that.
        Assert.That(Save(Painted(2), 2, "second"), Is.EqualTo((200, 3L)));
        string newest = Now();
        Assert.That(Save(Painted(3), 2, "first").status, Is.EqualTo(409));
        Assert.That(Save(Painted(3), 2, "").status, Is.EqualTo(409), "not saying who it is doesn't help");
        Assert.That(Now(), Is.EqualTo(newest));
        // Once it's caught up, it can save again.
        Assert.That(Save(Painted(3), 3, "third"), Is.EqualTo((200, 4L)));

        // A game that doesn't know what it had is believed, as it was before there were versions.
        Assert.That(Save(Painted(4), -1, "fourth"), Is.EqualTo((200, 5L)));
        Assert.That(player.Ask("PUT", "/house", new { house = Painted(5), robbed = 0 }).status, Is.EqualTo(200));
        Assert.That(player.Ask("PUT", "/house", new { house = Painted(5), robbed = 0, writer = new string('x', 65) }).status, Is.EqualTo(400));

        // A shop of theirs counts on its own.
        player.Need("POST", "/shops/open", new { kind = "donut" });
        const string shop = "/house?shop=true&opened=true";
        var before = player.Need("GET", shop);
        string inside = before.GetProperty("house").GetString();
        Assert.That(before.GetProperty("version").GetInt64(), Is.Zero);
        Assert.That(player.Need("PUT", shop, new { house = inside, robbed = 0, version = 0, writer = "first" }).GetProperty("version").GetInt64(), Is.EqualTo(1));
        Assert.That(player.Ask("PUT", shop, new { house = inside, robbed = 0, version = 0, writer = "second" }).status, Is.EqualTo(409));
    }

    [Test]
    public void WithPremiumLockedOnlyThePlainClothesAreFree()
    {
        using var server = new TestServer(null, "--lockPremium", "true");
        server.Join("Runs it");
        var who = server.Join("Plain");
        Assert.That(who.Ask("POST", "/me/outfits", new { home = "male_punk+mohawk_green", job = "male_burglar" }).status, Is.EqualTo(400), "mohawks take premium");
        Assert.That(who.Ask("POST", "/me/outfits", new { home = "female_mom", job = "female_burglar", van = "van_skin_statik" }).status, Is.EqualTo(400), "so do vans");
        who.Need("POST", "/me/outfits", new { home = "female_mom", job = "female_burglar" });
        server.Sql("UPDATE accounts SET home_outfit = 'male_punk+mohawk_green', van = 'van_skin_statik' WHERE id = $0", who.Id);
        server.Sql("UPDATE accounts SET gifted = 1 WHERE id = $0", who.Id);
        who.Need("POST", "/me/outfits", new { home = "male_punk+mohawk_green", job = "male_burglar", van = "van_skin_statik" });
    }

    [Test]
    public void BuyingOnItchUnlocksPremiumForOneAccountAtATime()
    {
        using var itch = new FakeItch();
        using var server = new TestServer(null, "--lockPremium", "true", "--itch:clientId", "test-app", "--itch:game", "77", "--itch:api", itch.Address, "--itch:site", itch.Address);
        server.Join("Runs it");
        var (first, second) = (server.Join("First"), server.Join("Second"));
        Assert.That(first.Need("GET", "/me").GetProperty("buy").GetBoolean(), Is.True);

        Assert.That(Unlock(server, first, "cheap"), Does.Contain("Not bought yet").And.Contain("<b>x</b>"), "it says which itch account it checked");
        Assert.That(first.Need("GET", "/me").GetProperty("locked").GetBoolean(), Is.True, "an itch account that didn't buy it unlocks nothing");

        Assert.That(Unlock(server, first, "buyer"), Does.Contain("Premium's yours"));
        Assert.That(first.Need("GET", "/me").GetProperty("locked").GetBoolean(), Is.False);
        first.Need("POST", "/me/outfits", new { home = "male_punk+mohawk_green", job = "male_burglar", van = "van_skin_statik" });
        Assert.That(first.Ask("POST", "/premium/itch").status, Is.EqualTo(400), "nothing to unlock twice");

        Assert.That(Unlock(server, second, "buyer"), Does.Contain("Premium's yours"));
        Assert.That(second.Need("GET", "/me").GetProperty("locked").GetBoolean(), Is.False);
        Assert.That(first.Need("GET", "/me").GetProperty("locked").GetBoolean(), Is.True, "one purchase is one account: it moved");

    }

    [Test]
    public void TheAdminWindowOnlyAnswersThisPcAndCanGiveKickBanAndRename()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var who = server.Join("Someone");
        HttpResponseMessage Admin(string path, object body = null, bool header = true, string forwarded = null)
        {
            using var ask = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, server.Address + path);
            if (header) ask.Headers.Add("X-WYWO-Admin", "1");
            if (forwarded != null) ask.Headers.Add("CF-Connecting-IP", forwarded);
            if (body != null) ask.Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
            return server.Http.Send(ask);
        }

        Assert.That((int)Admin("/admin/accounts", header: false).StatusCode, Is.EqualTo(404), "a web page can't ask without saying so first");
        Assert.That((int)Admin("/admin/accounts", forwarded: "203.0.113.9").StatusCode, Is.EqualTo(404), "nothing through the tunnel");
        Assert.That((int)Admin("/admin", header: false, forwarded: "203.0.113.9").StatusCode, Is.EqualTo(404));
        Assert.That(Admin("/admin", header: false).Content.ReadAsStringAsync().Result, Does.Contain("While You Were Out"));

        using var list = JsonDocument.Parse(Admin("/admin/accounts").Content.ReadAsStringAsync().Result);
        var people = list.RootElement.GetProperty("people").EnumerateArray().ToList();
        Assert.That(people.Select(p => p.GetProperty("name").GetString()), Is.EquivalentTo(new[] { "Runs it", "Someone" }));
        Assert.That(people.Single(p => p.GetProperty("name").GetString() == "Runs it").GetProperty("operator").GetBoolean(), Is.True);

        int bank = who.Need("GET", "/money").GetProperty("bank").GetInt32();
        Assert.That((int)Admin("/admin/money", new { id = who.Id }).StatusCode, Is.EqualTo(204));
        Assert.That((int)Admin("/admin/money", new { id = who.Id }, header: false).StatusCode, Is.EqualTo(404));
        Assert.That(who.Need("GET", "/money").GetProperty("bank").GetInt32(), Is.EqualTo(bank + 10_000), "ten thousand a press, in the bank");
        Assert.That((int)Admin("/admin/premium", new { id = who.Id, on = true }).StatusCode, Is.EqualTo(204));
        Assert.That(who.Need("GET", "/me").GetProperty("premium").GetBoolean(), Is.True);
        Assert.That((int)Admin("/admin/name", new { id = who.Id, name = "Renamed" }).StatusCode, Is.EqualTo(204));
        Assert.That(who.Need("GET", "/me").GetProperty("name").GetString(), Is.EqualTo("Renamed"));
        Assert.That((int)Admin("/admin/kick", new { id = who.Id }).StatusCode, Is.EqualTo(204));
        Assert.That(who.Ask("GET", "/me").status, Is.EqualTo(401), "kicked means signed out");
        string WhyOut(Player player)
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, server.Address + "/money");
            ask.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", player.Token);
            return server.Http.Send(ask).Headers.TryGetValues("X-WYWO-Out", out var why) ? why.Single() : null;
        }
        Assert.That(WhyOut(who), Is.EqualTo("kicked"), "so their game can say so and close");
        var pest = server.Join("Pest");
        Assert.That(WhyOut(pest), Is.Null);
        Assert.That((int)Admin("/admin/ban", new { id = pest.Id, on = true }).StatusCode, Is.EqualTo(204));
        Assert.That(WhyOut(pest), Is.EqualTo("banned"));
        Assert.That((int)Admin("/admin/ban", new { id = who.Id, on = true }).StatusCode, Is.EqualTo(204));
        Assert.That(server.Sql("SELECT banned FROM accounts WHERE id = $0", who.Id)[0][0], Is.EqualTo(1L));
        long boss = people.Single(p => p.GetProperty("operator").GetBoolean()).GetProperty("id").GetInt64();
        Assert.That((int)Admin("/admin/ban", new { id = boss, on = true }).StatusCode, Is.EqualTo(400), "nobody bans whoever runs it");
    }

    [Test]
    public void TheAdminWindowShowsWhatTheServersWindowSays()
    {
        using var server = new TestServer();
        HttpResponseMessage Ask(long after, bool header = true, string forwarded = null)
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, server.Address + "/admin/log?after=" + after);
            if (header) ask.Headers.Add("X-WYWO-Admin", "1");
            if (forwarded != null) ask.Headers.Add("CF-Connecting-IP", forwarded);
            return server.Http.Send(ask);
        }
        List<JsonElement> Lines(long after) => JsonDocument.Parse(Ask(after).Content.ReadAsStringAsync().Result).RootElement.GetProperty("lines").EnumerateArray().ToList();

        Assert.That((int)Ask(0, header: false).StatusCode, Is.EqualTo(404), "a web page can't ask without saying so first");
        Assert.That((int)Ask(0, forwarded: "203.0.113.9").StatusCode, Is.EqualTo(404), "it says who's who, so nothing through the tunnel");

        server.Join("Someone");
        var all = Lines(0);
        Assert.That(all.Select(l => l.GetProperty("n").GetInt64()), Is.Ordered.Ascending);
        Assert.That(all.Any(l => l.GetProperty("tag").GetString() == "SYS"), Is.True, "from before anybody asked");
        long last = all[^1].GetProperty("n").GetInt64();
        Assert.That(Lines(last), Is.Empty, "watching doesn't fill it");

        server.Http.GetAsync(server.Address + "/hello").Wait();
        var more = Lines(last);
        Assert.That(more, Has.Count.EqualTo(1));
        Assert.That(more[0].GetProperty("tag").GetString(), Is.EqualTo("NET"));
        Assert.That(more[0].GetProperty("text").GetString(), Does.Contain("/hello"));
    }

    [Test]
    public void EveryReplySaysHowLongItTook()
    {
        using var server = new TestServer();
        foreach (string path in new[] { "/hello", "/me", "/nothing-here" })
        {
            using var reply = server.Http.GetAsync(server.Address + path).Result;
            Assert.That(reply.Headers.TryGetValues("X-WYWO-Took", out var said), Is.True, path);
            Assert.That(double.Parse(said.Single(), System.Globalization.CultureInfo.InvariantCulture), Is.InRange(0, 5000), path);
        }
    }

    [Test]
    public void StoppingWarnsEveryReplyWithACountdownThatCanBeCalledOff()
    {
        using var server = new TestServer(null, "--closeDelay", "3");
        HttpResponseMessage Admin(string path, object body, bool header = true)
        {
            using var ask = new HttpRequestMessage(HttpMethod.Post, server.Address + path);
            if (header) ask.Headers.Add("X-WYWO-Admin", "1");
            ask.Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
            return server.Http.Send(ask);
        }
        string Warning() => server.Http.GetAsync(server.Address + "/hello").Result.Headers.TryGetValues("X-WYWO-Closing", out var said) ? said.Single() : null;

        Assert.That(Warning(), Is.Null, "nothing's said while it isn't stopping");
        Assert.That((int)Admin("/admin/close", new { restart = true }, header: false).StatusCode, Is.EqualTo(404), "only this PC, asking properly");
        Assert.That((int)Admin("/admin/close", new { seconds = 9999, restart = true }).StatusCode, Is.EqualTo(400));

        var started = Admin("/admin/close", new { restart = true });
        Assert.That(JsonDocument.Parse(started.Content.ReadAsStringAsync().Result).RootElement.GetProperty("seconds").GetInt32(), Is.EqualTo(3), "closeDelay, when it isn't told");
        Assert.That(Warning(), Is.AnyOf("3;restart", "2;restart"));
        Assert.That((int)Admin("/admin/close/cancel", new { }).StatusCode, Is.EqualTo(204));
        Assert.That(Warning(), Is.Null, "called off");
        Assert.That((int)Admin("/admin/close/cancel", new { }).StatusCode, Is.EqualTo(409), "nothing left to call off");
        Thread.Sleep(3500);
        Assert.That(server.Running, Is.True, "a countdown that was called off never stops it");

        Assert.That((int)Admin("/admin/close", new { seconds = 1, restart = false }).StatusCode, Is.EqualTo(200));
        Assert.That(Warning(), Is.EqualTo("1;stop"));
        for (var waited = Stopwatch.StartNew(); server.Running && waited.Elapsed.TotalSeconds < 15;) Thread.Sleep(100);
        Assert.That(server.Running, Is.False, "it stops itself when the time's up");
        Assert.That(server.Said, Does.Contain("stopping    now"));
    }

    [Test]
    public void AnOldGameCantKeepPlayingThroughARelease()
    {
        using var server = new TestServer(null, "--testVersion", "0.8.12");
        var stayed = new Player(server, "Stayed", hurry: true); // the front door's open to any of them, or they could never update
        (int status, string text, string wanted, string shouted) Ask(string path, string version)
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, server.Address + path);
            ask.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", stayed.Token);
            if (version != null) ask.Headers.Add("X-WYWO-Version", version);
            using var reply = server.Http.Send(ask);
            string Head(string name) => reply.Headers.TryGetValues(name, out var said) ? said.Single() : null;
            return ((int)reply.StatusCode, reply.Content.ReadAsStringAsync().Result, Head("X-WYWO-Version"), Head("X-WYWO-Say"));
        }

        foreach (string version in new[] { "0.8.12", "0.8.13", "0.9.0", "0.10.0", "99.0" })
        {
            var let = Ask("/money", version);
            Assert.That((let.status, let.wanted, let.shouted), Is.EqualTo((200, "0.8.12", (string)null)), version);
        }
        foreach (string version in new[] { "0.8.11", "0.8.2", "0.7.20", "what", null })
        {
            var old = Ask("/money", version);
            Assert.That((old.status, old.text, old.wanted), Is.EqualTo((400, "\"Version 0.8.12 is out. Restart the game to get it.\"", "0.8.12")), version ?? "a game that doesn't say");
            if (version != null) Assert.That(old.shouted, Is.Null, "it closes by itself");
            else Assert.That(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(old.shouted.Split(';')[2])), Is.EqualTo("RESTART THE GAME TO UPDATE"));
            Assert.That(Ask("/me", version).status, Is.EqualTo(200));
            Assert.That(Ask("/hello", version).status, Is.EqualTo(200));
        }
        Assert.That(server.Said, Does.Contain("is on an old version, 0.8.11, and was told to restart"));
        Assert.That(server.Said.Split("is on an old version"), Has.Length.EqualTo(2), "said once, whatever else their game claims to be");
        Assert.That(new Player(server, "Older", hurry: true).Ask("GET", "/money").status, Is.EqualTo(400));
        for (int i = 0; i < 20 && !server.Said.Contains("is on an old version, and"); i++) Thread.Sleep(100); // what the window says gets here a moment late
        Assert.That(server.Said, Does.Contain("is on an old version, and was told to restart"));

        using var unreleased = new TestServer();
        unreleased.Join("Anybody"); // and with nothing released, anybody can play
    }

    [Test]
    public void WhatsSaidToEverybodyGoesOutWithEveryReplyUntilItsTimeIsUp()
    {
        using var server = new TestServer();
        HttpStatusCode Say(object body, bool header = true)
        {
            using var ask = new HttpRequestMessage(HttpMethod.Post, server.Address + "/admin/say");
            if (header) ask.Headers.Add("X-WYWO-Admin", "1");
            ask.Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
            return server.Http.Send(ask).StatusCode;
        }
        string[] Heard() => server.Http.GetAsync(server.Address + "/hello").Result.Headers.TryGetValues("X-WYWO-Say", out var said) ? said.Single().Split(';') : null;

        Assert.That(Heard(), Is.Null);
        Assert.That(Say(new { text = "nope" }, header: false), Is.EqualTo(HttpStatusCode.NotFound), "only this PC, asking properly");
        Assert.That(Say(new { text = "Cops are bored tonight 🚓", seconds = 2 }), Is.EqualTo(HttpStatusCode.NoContent));
        var first = Heard();
        Assert.That(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(first[2])), Is.EqualTo("Cops are bored tonight 🚓"), "anything at all, through a header");
        Assert.That(first[1], Is.AnyOf("1", "2"));
        JsonElement Up()
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, server.Address + "/admin/accounts");
            ask.Headers.Add("X-WYWO-Admin", "1");
            return JsonDocument.Parse(server.Http.Send(ask).Content.ReadAsStringAsync().Result).RootElement.GetProperty("saying");
        }

        Assert.That(Say(new { text = new string('x', 500) }), Is.EqualTo(HttpStatusCode.NoContent));
        var second = Heard();
        Assert.That(Up().GetProperty("text").GetString(), Is.EqualTo(new string('x', 140)), "the admin page knows what's up");
        Assert.That(Up().GetProperty("left").GetInt32(), Is.InRange(1, 10));
        Assert.That(second[0], Is.Not.EqualTo(first[0]), "a new one is a new number, so the game slams it in again");
        Assert.That(Convert.FromBase64String(second[2]), Has.Length.EqualTo(140), "cut short");

        Assert.That(Say(new { text = "" }), Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(Heard(), Is.Null, "empty takes it down");
        Assert.That(Up().ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(Say(new { text = "brief", seconds = 1 }), Is.EqualTo(HttpStatusCode.NoContent));
        Thread.Sleep(1300);
        Assert.That(Heard(), Is.Null, "gone when its time's up");
    }

    [Test]
    public void ABurglarIsSeenWhereTheyAreInsideAndASecondCanWalkInToo()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, robber, second, watcher) = (server.Join("Owner"), server.Join("Robber"), server.Join("Second"), server.Join("Watcher"));
        owner.MoveIn(House);
        JsonElement Street(Player p) => p.Need("POST", "/street/here", new { how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = 0, y = 0, z = 0, yaw = 0, pitch = 0, flags = 0, vanX = 0, vanZ = 0, vanYaw = 0 });
        foreach (var p in new[] { robber, second, watcher }) Street(p);
        var burglar = robber.Rob(owner);
        WalkIn(burglar);

        var seen = Street(watcher).GetProperty("others").EnumerateArray().Where(o => o.GetProperty("how").GetString() == "home").ToList();
        Assert.That(seen, Has.Count.EqualTo(1), "the burglar's seen in there, not just their van");
        var inMap = Road.OutOfLot(owner.Lot, 9.4f, 5.5f);
        var (along, left) = Road.From(inMap.X, inMap.Y);
        Assert.That(seen[0].GetProperty("x").GetSingle(), Is.EqualTo(along).Within(1.5f));
        Assert.That(seen[0].GetProperty("z").GetSingle(), Is.EqualTo(left).Within(1.5f));
        Assert.That(seen[0].GetProperty("job").GetInt32(), Is.EqualTo(owner.Lot + 1), "it says they're on a job, since they're in the break-in's own list too, and a game that drew both would show two of them");
        Assert.That(Street(watcher).GetProperty("police").EnumerateArray().Single(p => p.GetProperty("lot").GetInt32() == owner.Lot).GetProperty("burglars").GetArrayLength(), Is.EqualTo(1));
        Assert.That(Street(watcher).GetProperty("others").EnumerateArray().Where(o => o.GetProperty("how").GetString() != "home").All(o => o.GetProperty("job").GetInt32() == 0), "and nobody else is");

        Assert.That(second.Ask("POST", $"/street/{owner.Lot}/rob?walkin=true").status, Is.EqualTo(200), "walking in on somebody's robbery joins it");
        Assert.That(Street(second).GetProperty("others").EnumerateArray().Any(o => o.GetProperty("how").GetString() == "home"), Is.False,
            "in there together, the robbery shows them: the street mustn't as well");
        Assert.That(Street(watcher).GetProperty("others").EnumerateArray().Count(o => o.GetProperty("how").GetString() == "home"), Is.EqualTo(2), "out here, both of them are seen in there");
    }

    /// <summary>The test bot (Bots/), waiting outside your house until somebody walks up and asks.</summary>
    [Test, Explicit("Needs Bots built: dotnet build Bots")]
    public void ATestBotThinksAboutAnInviteAndThenFollowsWhoeverAsked()
    {
        string exe = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../Bots/bin/Debug/net10.0-windows/WhileYouWereOut.Bots.exe"));
        Assume.That(File.Exists(exe), "build the bots first");
        using var server = new TestServer();
        var you = server.Join("You"); // running the server, so they see names
        using var list = new HttpRequestMessage(HttpMethod.Get, server.Address + "/admin/accounts");
        list.Headers.Add("X-WYWO-Admin", "1");
        var lives = JsonDocument.Parse(server.Http.Send(list).Content.ReadAsStringAsync().Result).RootElement.GetProperty("people").EnumerateArray().Single(p => p.GetProperty("id").GetInt64() == you.Id);
        Assert.That(lives.GetProperty("lot").GetInt32(), Is.EqualTo(you.Lot), "the bots are told where you live");
        float x = Road.PlotStart(you.Lot / 2) + Road.Plot / 2, z = you.Lot % 2 == 0 ? 4.7f : -4.7f;
        JsonElement Here() => you.Need("POST", "/street/here", new { how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x, y = 0, z, yaw = 0, pitch = 0, flags = 0, vanX = x, vanZ = 3, vanYaw = 0 });
        JsonElement? Bot() => Here().GetProperty("others").EnumerateArray().Where(o => o.GetProperty("name").GetString()?.StartsWith("[bot]") == true).Cast<JsonElement?>().FirstOrDefault();
        var said = new System.Text.StringBuilder();
        using var bot = Process.Start(new ProcessStartInfo(exe) { ArgumentList = { "--headless", server.Address, you.Id.ToString(), "Somebody else", "invited", $"{you.Lot}" }, RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false })!;
        bot.OutputDataReceived += (_, e) => { lock (said) said.AppendLine(e.Data); };
        bot.BeginOutputReadLine();
        try
        {
            JsonElement? seen = null;
            for (var waited = Stopwatch.StartNew(); (seen = Bot()) == null && waited.Elapsed.TotalSeconds < 20;) Thread.Sleep(200);
            Assert.That(seen, Is.Not.Null, "it's standing about outside\n" + said);
            Assert.That(seen!.Value.GetProperty("x").GetSingle(), Is.EqualTo(x).Within(1));
            Assert.That(seen.Value.GetProperty("z").GetSingle(), Is.EqualTo(z).Within(0.1), "on your side of the road");

            you.Need("POST", "/crew/invite", new { key = seen.Value.GetProperty("key").GetInt32() });
            var asked = Stopwatch.StartNew();
            while (Here().GetProperty("crew").GetArrayLength() == 0 && asked.Elapsed.TotalSeconds < 12) Thread.Sleep(100);
            Assert.That(asked.Elapsed.TotalSeconds, Is.InRange(1.8, 7), "it thinks about it first\n" + said);

            x += 10; // and off you go
            for (var waited = Stopwatch.StartNew(); Bot() is { } now && now.GetProperty("x").GetSingle() < x - 5 && waited.Elapsed.TotalSeconds < 10;) Thread.Sleep(200);
            Assert.That(Bot()!.Value.GetProperty("x").GetSingle(), Is.EqualTo(x - 3.5f).Within(1.5), "it's following whoever asked\n" + said);
        }
        finally
        {
            bot.StandardInput.Close();
            if (!bot.WaitForExit(5000)) bot.Kill();
            TestContext.Out.WriteLine(said);
        }
    }

    /// <summary>The test bot (Bots/), for real: it follows you in, finds its own way to the jewelry, and gets out with it after you.</summary>
    [Test, Explicit("Needs Bots built: dotnet build Bots")]
    public void ATestBotFollowsYouInGrabsSomethingAndGetsAwayWithIt()
    {
        string exe = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../Bots/bin/Debug/net10.0-windows/WhileYouWereOut.Bots.exe"));
        Assume.That(File.Exists(exe), "build the bots first");
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, you) = (server.Join("Owner"), server.Join("You"));
        owner.MoveIn(House);
        you.IsAt("foot");
        var said = new System.Text.StringBuilder();
        using var bot = Process.Start(new ProcessStartInfo(exe) { ArgumentList = { "--headless", server.Address, you.Id.ToString(), "You" }, RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false })!;
        bot.OutputDataReceived += (_, e) => { lock (said) said.AppendLine(e.Data); };
        bot.BeginOutputReadLine();
        try
        {
            for (var waited = Stopwatch.StartNew(); !said.ToString().Contains("armed") && waited.Elapsed.TotalSeconds < 20;) Thread.Sleep(200);
            for (int i = 0; i < 6; i++) { you.IsAt("foot"); Thread.Sleep(250); } // the bot sees where you are

            var burglar = you.Rob(owner);
            WalkIn(burglar);
            for (var waited = Stopwatch.StartNew(); !said.ToString().Contains("grabbed the jewelry") && waited.Elapsed.TotalSeconds < 40;)
            {
                Thread.Sleep(300);
                burglar.Stay(0.3f);
            }
            Assert.That(said.ToString(), Does.Contain("went in after You").And.Contain("grabbed the jewelry"), "it should've come in and found its own way to the jewelry\n" + said);
            GetAway(burglar);
            for (var waited = Stopwatch.StartNew(); !said.ToString().Contains("done:") && waited.Elapsed.TotalSeconds < 40;) { you.IsAt("foot"); Thread.Sleep(300); }
            Assert.That(said.ToString(), Does.Contain("done: Escaped"), "and got away after you\n" + said);
            Assert.That(server.Said, Does.Not.Contain("Pressure plate stepped on"), "it knows where the traps are, and keeps off them");
            Assert.That(said.ToString(), Does.Not.Contain("couldn't take"), "it knows when its hands are full");
        }
        finally
        {
            bot.StandardInput.Close();
            if (!bot.WaitForExit(5000)) bot.Kill();
            TestContext.Out.WriteLine(said);
        }
    }

    [Test]
    public void ARestartInTheMiddleOfARobberyVoidsIt()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, robber) = (server.Join("Owner"), server.Join("Robber"));
        owner.MoveIn(House);
        int bank = robber.Need("GET", "/money").GetProperty("bank").GetInt32();
        var burglar = robber.Rob(owner);
        WalkIn(burglar);
        StealJewelry(burglar);

        using (var ask = new HttpRequestMessage(HttpMethod.Post, server.Address + "/admin/close"))
        {
            ask.Headers.Add("X-WYWO-Admin", "1");
            ask.Content = new StringContent("{\"seconds\":0,\"restart\":true}", System.Text.Encoding.UTF8, "application/json");
            server.Http.Send(ask);
        }
        for (var waited = Stopwatch.StartNew(); server.Running && waited.Elapsed.TotalSeconds < 15;) Thread.Sleep(100);
        Assert.That(server.Running, Is.False);
        server.Start();

        var money = robber.Need("GET", "/money");
        Assert.That(money.GetProperty("van").GetString(), Is.Empty, "nothing gained");
        Assert.That(money.GetProperty("bank").GetInt32(), Is.EqualTo(bank), "and nothing lost: no hospital bill, no fine");
        Assert.That(owner.Need("GET", "/house").GetProperty("house").GetString(), Does.Contain("jewelry_box"), "it's all still there");
    }

    [Test]
    public void ACrewsHaulRidesInTheLeadersVanAndIsFencedAndSplitWhenItsUnloaded()
    {
        using var server = new TestServer();
        var boss = server.Join("Boss");
        var (owner, amy, ben, cal) = (server.Join("Owner"), server.Join("Amy"), server.Join("Ben"), server.Join("Cal"));
        owner.MoveIn(House);
        JsonElement Street(Player p, float vanX = 0) => p.Need("POST", "/street/here", new { how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = 0, y = 0, z = 0, yaw = 0, pitch = 0, flags = 0, vanX, vanZ = 0, vanYaw = 0 });
        int KeyOf(string name) => Street(boss).GetProperty("others").EnumerateArray().Single(o => o.GetProperty("name").GetString()?.StartsWith(name + "#") == true).GetProperty("key").GetInt32();
        foreach (var p in new[] { boss, owner, amy, ben, cal }) Street(p);
        amy.Need("POST", "/crew/invite", new { key = KeyOf("Ben") });
        ben.Need("POST", "/crew/answer", new { yes = true });
        foreach (var p in new[] { owner, amy, ben, cal }) p.Need("GET", "/money"); // hears today's news, so only what follows is new

        var burglar = ben.Rob(owner);
        string code = amy.Need("GET", "/crew").GetProperty("crew").GetProperty("code").GetString();
        cal.Need("POST", "/crew/join", new { code }); // too late for this job
        WalkIn(burglar);
        StealJewelry(burglar);
        GetAway(burglar);

        Assert.That(ben.Need("GET", "/money").GetProperty("van").GetString(), Is.Empty, "nobody keeps anything from a crew job");
        Assert.That(owner.Need("GET", "/news").GetProperty("news").GetString(), Does.Contain("AMY'S CREW STRIKE AGAIN"), "the news has the crew's name, nobody's own");
        Assert.That(amy.Need("GET", "/money").GetProperty("crewVan").GetInt32(), Is.EqualTo(1), "it's in the leader's van, though Amy sat this one out");
        Assert.That(ben.Ask("POST", "/money", new { what = "unload", amount = 1 }).status, Is.EqualTo(400), "his own van's at home");
        Assert.That(amy.Need("GET", "/money").GetProperty("crewVan").GetInt32(), Is.EqualTo(1), "only the leader's van unloads the crew's haul");

        Street(amy, vanX: -10); // at the storage lot, as everybody's been all along
        int Paid(Player p) => Street(p).GetProperty("paid").GetInt32();
        var (benWas, calWas) = (Paid(ben), Paid(cal));
        int benHad = ben.Need("GET", "/money").GetProperty("vault").GetInt32();
        amy.Need("POST", "/money", new { what = "unload", amount = 1 });
        Assert.That(Paid(ben), Is.Not.EqualTo(benWas), "so his game knows to look at his money");
        Assert.That(Paid(cal), Is.EqualTo(calWas), "nothing for Cal to look at");
        int worth = Shop.WorthOf("jewelry_box"), each = worth / 2;
        var benNow = ben.Need("GET", "/money");
        Assert.That(benNow.GetProperty("news").GetString(), Does.Contain($"Your cut: ${each:n0}"));
        Assert.That(benNow.GetProperty("vault").GetInt32(), Is.EqualTo(benHad + each), "and it's really there");
        var amyNow = amy.Need("GET", "/money");
        Assert.That(amyNow.GetProperty("news").GetString(), Does.Contain($"Your cut: ${worth - each:n0}"), "the leader gets what doesn't divide");
        Assert.That(amyNow.GetProperty("crewVan").GetInt32(), Is.Zero);
        Assert.That(amyNow.GetProperty("storage").GetString(), Does.Not.Contain("jewelry_box"), "fenced, not stored");
        Assert.That(cal.Need("GET", "/money").GetProperty("news").GetString(), Does.Not.Contain("cut"), "Cal wasn't in the crew when the job started");

        using var ask = new HttpRequestMessage(HttpMethod.Get, server.Address + "/admin/metrics");
        ask.Headers.Add("X-WYWO-Admin", "1");
        var metrics = JsonDocument.Parse(server.Http.Send(ask).Content.ReadAsStringAsync().Result).RootElement;
        Assert.That(metrics.GetProperty("crewsFormed").GetInt32(), Is.EqualTo(1));
        Assert.That(metrics.GetProperty("joinedBy").GetProperty("walk-up").GetInt32(), Is.EqualTo(1));
        Assert.That(metrics.GetProperty("joinedBy").GetProperty("code").GetInt32(), Is.EqualTo(1));
        Assert.That(metrics.GetProperty("jobs").GetProperty("crew").GetInt32(), Is.EqualTo(1));
        Assert.That(metrics.GetProperty("payPerPersonPerHour").GetProperty("crew").GetDouble(), Is.GreaterThan(0));
    }

    [Test]
    public void EverythingInStorageCanBeSoldInOneCallExceptWhatBurglarsCanStillSee()
    {
        using var server = new TestServer();
        var player = server.Join("Seller");
        player.IsAt("foot"); // at the storage lot, where the phone is
        player.Need("GET", "/money");
        (int status, string text) SellAll() => player.Ask("POST", "/money", new { what = "sellall", amount = 1 });
        void Store(string what) => server.Sql("UPDATE money SET storage = $0, debt = 0 WHERE account = $1", what, player.Id);
        Store("");
        PhoneTests.Dial(player, Phones.TheMan);
        Assert.That(SellAll().text, Does.Contain("nothing in storage"));

        Store("jewelry_box 3,tv_crt 2");
        var before = player.Need("GET", "/money");
        Assert.That(before.GetProperty("storage").GetString(), Does.Contain("jewelry_box").And.Contain("tv_crt"));
        int had = before.GetProperty("vault").GetInt32();
        var after = player.Need("POST", "/money", new { what = "sellall", amount = 1 });
        Assert.That(after.GetProperty("storage").GetString(), Is.Empty);
        Assert.That(after.GetProperty("vault").GetInt32(), Is.EqualTo(had + 2 * Shop.WorthOf("tv_crt") + 3 * Shop.WorthOf("jewelry_box")));

        // Their proved house still has a jewelry box in it that they've since put away.
        var bare = HouseFile.Read(House);
        bare.Loot.RemoveAll(l => l.Id == "jewelry_box");
        server.Sql("UPDATE houses SET house = $0, live = $1 WHERE account = $2", HouseFile.Write(bare), House, player.Id);
        Store("jewelry_box 3");
        Assert.That(player.Need("POST", "/money", new { what = "sellall", amount = 1 }).GetProperty("storage").GetString(), Does.Contain("jewelry_box").And.Contain("1"));
        Assert.That(SellAll().text, Does.Contain("Prove the new one"));
    }

    [Test]
    public void ALeaderWhoDrivesOffFromAJobEndsItAndNobodyGetsAnything()
    {
        using var server = new TestServer();
        var (owner, amy, ben, cal) = (server.Join("Owner"), server.Join("Amy"), server.Join("Ben"), server.Join("Cal"));
        owner.MoveIn(House);
        string code = amy.Need("GET", "/crew").GetProperty("code").GetString();
        foreach (var p in new[] { ben, cal }) p.Need("POST", "/crew/join", new { code });
        var (at, _) = Road.Lot(owner.Lot);
        float here = Road.From(at.X, at.Y).along, away = here + 90;
        int Leash(Player p, string how, float x) => CrewVanTests.Here(p, how, x).GetProperty("leash").GetInt32();
        Leash(amy, "van", here);

        var first = ben.Rob(owner);
        WalkIn(first);
        var second = cal.Rob(owner);
        StealJewelry(first);
        GetAway(first);
        Assert.That(amy.Need("GET", "/money").GetProperty("crewVan").GetInt32(), Is.EqualTo(1));
        int bank = cal.Need("GET", "/money").GetProperty("bank").GetInt32();

        second.Stay(0.2f);
        Assert.That(Leash(amy, "van", here), Is.Zero);
        Assert.That(Leash(amy, "van", away), Is.InRange(18, 20));
        Assert.That(Leash(ben, "foot", here), Is.InRange(18, 20), "everybody's warned");
        Assert.That(Leash(amy, "van", here), Is.Zero, "back in time");
        Leash(amy, "van", away);
        Assert.That(Leash(amy, "foot", away), Is.GreaterThan(0), "getting out doesn't stop it");
        int left = 1;
        for (var waited = Stopwatch.StartNew(); left > 0 && waited.Elapsed.TotalSeconds < 25; Thread.Sleep(200))
        {
            left = Leash(amy, "foot", away);
            if (left > 1) second.Stay(0.1f);
        }
        Assert.That(left, Is.EqualTo(-1));
        Assert.That(cal.Ask("POST", second.Path, new { number = second.Number + 1, text = "" }).text, Does.Contain("The van left without you"));
        Assert.That(amy.Need("GET", "/money").GetProperty("crewVan").GetInt32(), Is.Zero, "not even what was in the van already");
        Assert.That(cal.Need("GET", "/money").GetProperty("bank").GetInt32(), Is.EqualTo(bank), "and Cal isn't billed for it");
    }

    [Test]
    public void TheHaulGoesWithTheVanWhenSomebodyElseLeads()
    {
        using var server = new TestServer();
        var (owner, amy, ben, cal) = (server.Join("Owner"), server.Join("Amy"), server.Join("Ben"), server.Join("Cal"));
        owner.MoveIn(House);
        string code = amy.Need("GET", "/crew").GetProperty("code").GetString();
        foreach (var p in new[] { ben, cal }) p.Need("POST", "/crew/join", new { code });
        CrewVanTests.Here(amy, "foot", -10);
        var burglar = cal.Rob(owner);
        WalkIn(burglar);
        StealJewelry(burglar);
        GetAway(burglar);
        CrewVanTests.Here(ben, "foot", -10);
        amy.Need("POST", "/crew/leave");
        Assert.That(amy.Need("GET", "/money").GetProperty("crewVan").GetInt32(), Is.Zero);
        Assert.That(ben.Need("GET", "/money").GetProperty("crewVan").GetInt32(), Is.EqualTo(1));
        CrewVanTests.Here(ben, "foot", -10);
        ben.Need("POST", "/money", new { what = "unload", amount = 1 });
        foreach (var p in new[] { amy, ben, cal }) Assert.That(p.Need("GET", "/money").GetProperty("news").GetString(), Does.Contain("Your cut"), "whoever was in on it still gets theirs");
    }

    [Test]
    public void WalkingOutOnTheCrewInTheMiddleOfAJobDoesntKeepTheHaul()
    {
        using var server = new TestServer();
        var (owner, amy, ben) = (server.Join("Owner"), server.Join("Amy"), server.Join("Ben"));
        owner.MoveIn(House);
        string code = amy.Need("GET", "/crew").GetProperty("code").GetString();
        ben.Need("POST", "/crew/join", new { code });
        var burglar = ben.Rob(owner);
        WalkIn(burglar);
        StealJewelry(burglar);
        ben.Need("POST", "/crew/leave"); // and a crew of one is no crew, so nobody leads it now
        GetAway(burglar);

        var bens = ben.Need("GET", "/money");
        Assert.That(bens.GetProperty("van").GetString(), Is.Empty, "nobody keeps anything from a crew job");
        Assert.That(bens.GetProperty("crewVan").GetInt32(), Is.EqualTo(1), "it's still the crew's, and his to unload");
        int amyHad = amy.Need("GET", "/money").GetProperty("vault").GetInt32();
        // His own van's wherever it was put when he left the crew, until his game says it's heard so. Then it's his to drive to storage.
        int moved = CrewVanTests.Here(ben, "foot", -10).GetProperty("put").GetProperty("moves").GetInt32();
        CrewVanTests.Here(ben, "foot", -10, moves: moved);
        ben.Need("POST", "/money", new { what = "unload", amount = 1 });
        Assert.That(amy.Need("GET", "/money").GetProperty("vault").GetInt32(), Is.EqualTo(amyHad + Shop.WorthOf("jewelry_box") / 2), "whoever was in on it when it started still gets theirs");
    }

    /// <summary>Goes through what the browser would, with itch answering for whoever the code says. Returns the last page.</summary>
    static string Unlock(TestServer server, Player who, string code)
    {
        string url = who.Need("POST", "/premium/itch").GetProperty("url").GetString();
        using var browser = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new System.Net.CookieContainer() });
        using var start = browser.GetAsync(url).Result;
        Assert.That((int)start.StatusCode, Is.EqualTo(302));
        var to = start.Headers.Location!;
        var query = System.Web.HttpUtility.ParseQueryString(to.Query);
        Assert.That(query["client_id"], Is.EqualTo("test-app"));
        Assert.That(query["scope"], Does.Contain("game:view:ownership"));
        using var stranger = new HttpClient();
        Assert.That((int)stranger.GetAsync($"{server.Address}/premium/itch?code={code}&state={query["state"]}").Result.StatusCode, Is.EqualTo(400), "another browser can't finish it");
        return browser.GetStringAsync($"{server.Address}/premium/itch?code={code}&state={query["state"]}").Result;
    }

    /// <summary>Stands in for itch.io. The code is the token, and "buyer" (itch user 11) owns game 77; "cheap" (12) doesn't.</summary>
    sealed class FakeItch : IDisposable
    {
        readonly System.Net.HttpListener _listener = new();
        public string Address { get; }

        public FakeItch()
        {
            using (var spare = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0))
            {
                spare.Start();
                Address = $"http://localhost:{((System.Net.IPEndPoint)spare.LocalEndpoint).Port}";
            }
            _listener.Prefixes.Add(Address + "/");
            _listener.Start();
            new Thread(Serve) { IsBackground = true }.Start();
        }

        void Serve()
        {
            while (_listener.IsListening)
            {
                System.Net.HttpListenerContext context;
                try
                {
                    context = _listener.GetContext();
                }
                catch (System.Net.HttpListenerException)
                {
                    return;
                }
                string path = context.Request.Url!.AbsolutePath, token = context.Request.Headers["Authorization"]?.Replace("Bearer ", "");
                string body = "{}";
                int status = 200;
                if (path == "/oauth/token")
                {
                    var form = System.Web.HttpUtility.ParseQueryString(new StreamReader(context.Request.InputStream).ReadToEnd());
                    if (form["client_id"] == "test-app" && form["code_verifier"] is { Length: > 40 }) body = $"{{\"access_token\":\"{form["code"]}\",\"token_type\":\"bearer\"}}";
                    else status = 400;
                }
                else if (path == "/profile" && token is "buyer" or "cheap") body = $"{{\"user\":{{\"id\":{(token == "buyer" ? 11 : 12)},\"username\":\"x\"}}}}";
                else if (path == "/games/77/ownership" && token is "buyer" or "cheap") body = $"{{\"owns\":{(token == "buyer" ? "true" : "false")},\"game_id\":77}}";
                else status = 401;
                context.Response.StatusCode = status;
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(body);
                context.Response.OutputStream.Write(bytes);
                context.Response.Close();
            }
        }

        public void Dispose() => _listener.Close();
    }

    [Test]
    public void OnlyComingHomeTellsYouSomebodysInAndOnlyThenCanYouWalkIn()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, robber) = (server.Join("Owner"), server.Join("Burglar"));
        owner.MoveIn(House);
        robber.Rob(owner);
        Assert.That(owner.Need("POST", "/home", new { home = false }).GetProperty("burglar").GetBoolean(), Is.False, "saying you're out isn't an alarm");
        Assert.That(owner.Ask("POST", "/walkin").status, Is.EqualTo(400), "nobody walks in from across town");
        Assert.That(owner.Ask("POST", "/prove").status, Is.EqualTo(400), "proving now would put back whatever they take");
        Assert.That(owner.Need("POST", "/home", new { home = true }).GetProperty("burglar").GetBoolean(), Is.True);
        owner.Need("POST", "/walkin");
    }

    [Test]
    public void TheOwnerStaysInWhenOneOfTwoBurglarsLeaves()
    {
        // Issue 34, step 4: the owner's in the house, not in one burglar's job.
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, one, two) = (server.Join("Owner"), server.Join("One"), server.Join("Two"));
        owner.MoveIn(House);
        var first = one.Rob(owner);
        var second = two.Rob(owner);
        first.Send("move 0.1 7 0 -4.5 0 0 0");
        Assert.That(owner.Need("POST", "/home", new { home = true }).GetProperty("burglar").GetBoolean());
        owner.Need("POST", "/walkin");
        Assert.That(owner.Ask("POST", "/walkin/say", new { number = 1, text = "move 0.1 9.4 0 1.5 0 0 0" }).status, Is.EqualTo(200));
        // Straight to the van and off, quick enough that the owner's game isn't taken for gone.
        first.Walk(5f, -4.5f);
        Assert.That(first.Send("drive"), Has.Some.StartsWith("over Escaped"));
        var after = owner.Ask("POST", "/walkin/say", new { number = 2, text = "move 0.1 9.4 0 1.5 0 0 0" });
        Assert.That(after.status, Is.EqualTo(200), "still in, with the other one: " + after.text);
        second.Send("move 0.1 7 0 -4.5 0 0 0");
    }

    [Test]
    public void ARobberyMovesTheLootAndTheOwnerGetsATapeWithNoNameOnIt()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, robber) = (server.Join("Owner"), server.Join("Secretname"));
        owner.MoveIn(House);
        var burglar = robber.Rob(owner);
        Assert.That(owner.Ask("PUT", "/house", new { house = House, robbed = 0 }).status, Is.EqualTo(409), "nobody builds in a house with a burglar in it");
        WalkIn(burglar);
        StealJewelry(burglar);
        GetAway(burglar);
        Assert.That(robber.Need("GET", "/money").GetProperty("van").GetString(), Does.Contain("jewelry_box"));
        Assert.That(owner.Need("GET", "/house").GetProperty("house").GetString(), Does.Not.Contain("jewelry_box"));
        var tapes = owner.Need("GET", "/tapes").GetProperty("tapes");
        Assert.That(tapes.GetArrayLength(), Is.EqualTo(1));
        long id = tapes[0].GetProperty("id").GetInt64();
        Assert.That(owner.Ask("GET", $"/tapes/{id}").text, Does.Contain("Escaped").And.Not.Contain("Secretname").And.Not.Contain("\"robber\""));
        Assert.That(robber.Ask("GET", $"/tapes/{id}").status, Is.Not.EqualTo(200), "and it's nobody else's tape");
    }

    [Test]
    public void AStrangerWhoComesInAfterSomebodyGetsTheirOwnTape()
    {
        // Only a crew shares one.
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, one, two) = (server.Join("Owner"), server.Join("One"), server.Join("Two"));
        owner.MoveIn(House);
        var first = one.Rob(owner);
        WalkIn(first);
        var second = two.Rob(owner);
        StealJewelry(first);
        GetAway(first);
        long early = owner.Need("GET", "/tapes").GetProperty("tapes")[0].GetProperty("id").GetInt64();
        owner.Need("GET", $"/tapes/{early}");
        // The first one left the front door open, so the second just walks in.
        Assert.That(second.Walk(8.5f, -4.5f) && second.Walk(8.5f, 1.8f) && second.Walk(9.4f, 4) && second.Walk(9.4f, 5.5f), "the door's still open");
        GetAway(second);
        var tapes = owner.Need("GET", "/tapes").GetProperty("tapes");
        Assert.That(tapes.GetArrayLength(), Is.EqualTo(2), "one each");
        Assert.That(tapes[0].GetProperty("seen").GetBoolean(), Is.False, "the new one's new");
        Assert.That(tapes[1].GetProperty("seen").GetBoolean(), "and the one they watched is as they left it");
        var (theirs, before) = (owner.Need("GET", $"/tapes/{tapes[0].GetProperty("id").GetInt64()}"), owner.Need("GET", $"/tapes/{early}"));
        Assert.That(theirs.GetProperty("burglars").GetInt32(), Is.EqualTo(1));
        Assert.That(theirs.GetProperty("stolen").GetString(), Is.Empty, "what the first one took isn't on them");
        Assert.That(before.GetProperty("stolen").GetString(), Does.Contain("ewel"));
        Assert.That(theirs.GetProperty("hour").GetSingle(), Is.Not.EqualTo(before.GetProperty("hour").GetSingle()), "it starts when they came in");
    }

    /// <summary>One room with a vault and a jewelry box, and nothing in the way.</summary>
    static HouseLayout Shack(bool jewelry = true)
    {
        var house = new HouseLayout { Proved = true };
        for (int x = 4; x < 11; x++)
            for (int z = 3; z < 10; z++) house.Floors.Add(new Tile(x, z));
        for (int i = 0; i < 7; i++)
        {
            house.Edges.Add(new Edge(4 + i, 3, true, i == 3 ? EdgeKind.Doorway : EdgeKind.Wall));
            house.Edges.Add(new Edge(4 + i, 10, true, EdgeKind.Wall));
            house.Edges.Add(new Edge(4, 3 + i, false, EdgeKind.Wall));
            house.Edges.Add(new Edge(11, 3 + i, false, EdgeKind.Wall));
        }
        Catalog.Find("vault").Place(house, new System.Numerics.Vector3(7.5f, 0, 9.4f), 180);
        if (jewelry) Catalog.Find("jewelry_box").Place(house, new System.Numerics.Vector3(9.5f, 0, 7.5f), 0);
        return house;
    }

    static void TakeItAll(Player robber, Player owner)
    {
        var inside = HouseFile.Read(HouseFile.Write(Shack()));
        inside.Settle();
        var burglar = robber.Rob(owner);
        Assert.That(burglar.Walk(7.5f, -4.5f) && burglar.Walk(7.5f, 7.5f), "couldn't get in");
        burglar.Stay(3.5f, 0);
        burglar.Send($"take {inside.Loot.FindIndex(l => l.InVault)}");
        Assert.That(burglar.Walk(8.6f, 7.3f));
        burglar.Stay(1, 90);
        burglar.Send($"take {inside.Loot.FindIndex(l => l.Id == "jewelry_box")}");
        burglar.Stay(0.3f);
        Assert.That(burglar.Walk(7.5f, 7.3f) && burglar.Walk(7.5f, -4.5f) && burglar.Walk(5, -4.5f) && burglar.Walk(5, -3.5f));
        Assert.That(burglar.Send("drive"), Has.Some.StartsWith("over Escaped"));
    }

    static (int cash, string van) HasNow(Player player)
    {
        var money = player.Need("GET", "/money");
        return (money.GetProperty("vault").GetInt32(), money.GetProperty("van").GetString());
    }

    [Test]
    public void EveryBreakInGetsATapeOfItsOwn()
    {
        // Issue 83: the same person, over and over, with the first tape already watched.
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, robber) = (server.Join("Owner"), server.Join("Robber"));
        owner.MoveIn(HouseFile.Write(Shack()));
        int Tapes() => owner.Need("GET", "/tapes").GetProperty("tapes").GetArrayLength();
        TakeItAll(robber, owner);
        Assert.That(Tapes(), Is.EqualTo(1));
        owner.Need("GET", $"/tapes/{owner.Need("GET", "/tapes").GetProperty("tapes")[0].GetProperty("id").GetInt64()}");

        var nothing = robber.Rob(owner);
        Assert.That(nothing.Walk(7.5f, -4.5f) && nothing.Walk(7.5f, 5) && nothing.Walk(7.5f, -4.5f) && nothing.Walk(5, -4.5f) && nothing.Walk(5, -3.5f));
        Assert.That(nothing.Send("drive"), Has.Some.StartsWith("over Escaped"));
        Assert.That(Tapes(), Is.EqualTo(2), "even with nothing taken");

        var quits = robber.Rob(owner);
        Assert.That(quits.Walk(7.5f, -4.5f) && quits.Walk(7.5f, 5));
        robber.Ask("DELETE", quits.Path);
        var tapes = owner.Need("GET", "/tapes").GetProperty("tapes");
        Assert.That(tapes.GetArrayLength(), Is.EqualTo(3), "and when their game goes away");
        Assert.That(tapes[0].GetProperty("seen").GetBoolean(), Is.False, "newest first");
        Assert.That(tapes[2].GetProperty("seen").GetBoolean(), Is.True);
    }

    [Test]
    public void AWatchedTapeSaysHowTheHouseIsDoingAndWhoseDoorIsMarked()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, robber) = (server.Join("Owner"), server.Join("Robber"));
        owner.MoveIn(HouseFile.Write(Shack()));
        robber.MoveIn(HouseFile.Write(Shack()));
        TakeItAll(robber, owner);
        var nothing = robber.Rob(owner);
        Assert.That(nothing.Walk(7.5f, -4.5f) && nothing.Walk(7.5f, 5) && nothing.Walk(7.5f, -4.5f) && nothing.Walk(5, -4.5f) && nothing.Walk(5, -3.5f));
        Assert.That(nothing.Send("drive"), Has.Some.StartsWith("over Escaped"));

        (int, int) Tally(JsonElement said) => (said.GetProperty("robbed").GetInt32(), said.GetProperty("stopped").GetInt32());
        (bool, bool) Face(JsonElement said) => (said.GetProperty("face").GetBoolean(), said.GetProperty("marked").GetBoolean());
        int Even() => owner.Need("GET", "/street").GetProperty("lots").EnumerateArray().Single(l => l.GetProperty("lot").GetInt32() == robber.Lot).GetProperty("even").GetInt32();
        var list = owner.Need("GET", "/tapes");
        Assert.That(Tally(list), Is.EqualTo((0, 0)), "a new tape isn't given away");
        long[] ids = [.. list.GetProperty("tapes").EnumerateArray().Select(t => t.GetProperty("id").GetInt64())];
        // The shack has no cameras, so somebody else has to say one of them saw a face.
        server.Sql("INSERT OR IGNORE INTO cards (owner, number, robber) VALUES ($0, 1, $1)", owner.Id, robber.Id);
        server.Sql("UPDATE robberies SET face = (id = $0), card = 1, met = 0", ids[0]);

        var first = owner.Need("GET", $"/tapes/{ids[1]}");
        Assert.That((Tally(first), Face(first), Even()), Is.EqualTo(((1, 0), (false, false), 0)));
        var second = owner.Need("GET", $"/tapes/{ids[0]}");
        Assert.That((Tally(second), Face(second), Even()), Is.EqualTo(((2, 1), (true, true), 1)));
        Assert.That(second.GetRawText(), Does.Not.Contain("\"robber\""), "it still doesn't say who");

        server.Sql("UPDATE cards SET evened = 9999999999");
        Assert.That((Face(owner.Need("GET", $"/tapes/{ids[0]}")), Even()), Is.EqualTo(((true, false), 0)), "they're even");

        server.Sql("UPDATE robberies SET seen = 0");
        int Unwatched() => owner.Need("GET", "/grudges").GetProperty("unwatched").GetInt32();
        Assert.That(Unwatched(), Is.EqualTo(2));
        owner.Need("PUT", $"/tapes/{ids[0]}", new { label = "", binned = true });
        Assert.That(Unwatched(), Is.EqualTo(1), "it's in the bin");
    }

    [Test]
    public void OneOfOursIsMarkedOnceSeenUntilTheyreEven()
    {
        using var server = new TestServer(null, "--testHour", "23");
        var (victim, other) = (server.Join("Victim"), server.Join("Other"));
        foreach (var who in new[] { victim, other }) who.Need("GET", "/street");
        const int lot = 4;
        const string item = "big_screen_tv";
        server.Sql("UPDATE hideouts SET lot = 1000 + crook");
        server.Sql("INSERT OR REPLACE INTO hideouts (crook, lot) VALUES (2, $0)", lot);
        server.Sql("INSERT INTO hoards (crook, item, victim, at) VALUES (2, $0, $1, 1)", item, other.Id);
        server.Sql("INSERT INTO cards (owner, number, robber) VALUES ($0, 1, -2)", victim.Id);
        server.Sql("INSERT INTO robberies (owner, robber, at, hour, outcome, house, log, stolen, tapes, reports, card, face) VALUES ($0, -2, 100, 23, 'Escaped', '', '', '', x'', x'', 1, 1)", victim.Id);
        int Even(Player p) => p.Need("GET", "/street").GetProperty("lots").EnumerateArray().Single(l => l.GetProperty("lot").GetInt32() == lot).GetProperty("even").GetInt32();
        Assert.That(Even(victim), Is.Zero, "not till they've watched it");
        server.Sql("UPDATE robberies SET seen = 1");
        Assert.That((Even(victim), Even(other)), Is.EqualTo((1, 0)), "and only for whoever he robbed");

        var house = StandIns.For(lot);
        Stash.Put(house, [item]);
        house.VaultCash = Shop.StandInCash;
        house.Settle();
        var practice = new Referee(house, false, 23, "", 150);
        string[] moves = Burglar.Rob(Crook.All.First(c => c.Wants == Wants.TheTv), practice, 1).Reports.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.That(practice.Job.Stolen.Select(l => l.Id), Does.Contain(item));
        string path = "/robbery/" + victim.Need("POST", $"/street/{lot}/rob").GetProperty("id").GetString();
        int number = 0;
        foreach (var part in moves.Chunk(20))
        {
            Thread.Sleep(part.Count(m => m.StartsWith("move")) * 50);
            victim.Need("POST", path, new { number = ++number, text = string.Join("\n", part) });
        }
        Assert.That(victim.Need("GET", "/money").GetProperty("news").GetString(), Does.Contain("You got even with Burglar 1"));
        Assert.That(Even(victim), Is.Zero);
    }

    [Test]
    public void TheTapeSaysWhatEachTrapDid()
    {
        static List<LogLine> Log(params string[] lines) => [.. lines.Select((l, i) => new LogLine(i, l))];
        static string Says(List<LogLine> log) => string.Join(", ", TrapLog.Read(log).Select(d => $"{d.Trap}: {d.What} {d.Times}"));
        Assert.That(Says(Log("Front door opened", "Somebody walked into a tripwire", "The paint cans swung", "Somebody took a paint can to the head", "The paint cans swung", "Somebody took a paint can to the head", "Somebody picked up a cardboard TV")),
            Is.EqualTo("Paint cans: Knocked them down 2, Cardboard TV: Fooled them 1, Tripwire: Set off 1"));
        Assert.That(TrapLog.WhySoSoon(Log("The piano came down")), Is.EqualTo("Your traps ran them off."));
        Assert.That(TrapLog.WhySoSoon(Log("The dog started barking", "A motion sensor went off")), Is.EqualTo("Your dog ran them off."));
        Assert.That(TrapLog.WhySoSoon(Log("A motion sensor went off")), Is.EqualTo("The alarm ran them off."));
        Assert.That(TrapLog.WhySoSoon(Log("Front door opened")), Is.EqualTo("They left with nothing."));
        Assert.That((Grudges.Tally(0, 0), Grudges.Tally(1, 1), Grudges.Tally(6, 4), Grudges.Tally(3, 0)), Is.EqualTo(("", "Robbed once, stopped it", "Robbed 6 times, stopped 4", "Robbed 3 times")));

        // Every line it knows has to be one the game really writes.
        string rules = string.Concat(Directory.GetFiles(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../Game/Assets/WhileYouWereOut/Rules"), "*.cs").Where(f => !f.EndsWith("Grudges.cs")).Select(File.ReadAllText));
        foreach (var line in TrapLog.Lines) Assert.That(rules, Does.Contain(line));
    }

    [Test]
    public void ASecondAccountsStartingMoneyIsWorthNothing()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (alt, main, later) = (server.Join("Alt"), server.Join("Main"), server.Join("Later"));
        alt.MoveIn(HouseFile.Write(Shack()));
        // They bought the jewelry, and they've earned $300 on top of what they started with.
        server.Sql("UPDATE money SET bought = 'jewelry_box 1', vault = vault + 300 WHERE account = $0", alt.Id);
        Assert.That(main.Ask("GET", "/street").text, Does.Contain("\"insured\":true"));
        TakeItAll(main, alt);
        Assert.That(HasNow(main), Is.EqualTo((Shop.StartingCash + 300, "")), "only what they'd earned");
        Assert.That(HasNow(alt).cash, Is.EqualTo(Shop.StartingCash));
        Assert.That(alt.Need("GET", "/house").GetProperty("house").GetString(), Does.Contain("jewelry_box"), "and they keep the rest");
        long tape = alt.Need("GET", "/tapes").GetProperty("tapes")[0].GetProperty("id").GetInt64();
        Assert.That(alt.Ask("GET", $"/tapes/{tape}").text, Does.Contain("(insured)"));
        Assert.That(main.Ask("GET", "/news").text, Does.Contain("$300").And.Not.Contain("INSURED"));

        // A few days on, it's like anybody else's.
        server.Sql("UPDATE money SET insured_until = 1 WHERE account = $0", alt.Id);
        TakeItAll(later, alt);
        Assert.That(HasNow(later), Is.EqualTo((Shop.StartingCash * 2, "jewelry_box 1")));
        Assert.That(HasNow(alt).cash, Is.Zero);
        Assert.That(alt.Need("GET", "/house").GetProperty("house").GetString(), Does.Not.Contain("jewelry_box"));
    }

    [Test]
    public void NewPlayersAreToldOnTheirLastDayOfInsurance()
    {
        using var server = new TestServer();
        var p = server.Join("New");
        string News() => p.Need("GET", "/money").GetProperty("news").GetString();
        void Left(int seconds, bool told = false) => server.Sql("UPDATE money SET insured_until = unixepoch() + $0, insured_warned = $1 WHERE account = $2", seconds, told ? 1 : 0, p.Id);
        News();
        Left(90000);
        Assert.That(News(), Does.Not.Contain("insurance"), "there's more than a day of it");
        Left(8 * 3600);
        Assert.That(News(), Does.Contain("runs out in 8 hours"));
        Assert.That(News(), Does.Not.Contain("insurance"), "once is enough");
        Left(1500);
        Assert.That(News(), Does.Contain("runs out in 25 minutes"));
        Left(-1, told: true);
        Assert.That(News(), Does.Contain("Your insurance has run out"));
        Assert.That(News(), Does.Not.Contain("insurance"));
    }

    /// <summary>However it's moved about, starting cash is still starting cash.</summary>
    [Test]
    public void BuyingAndReturningThingsDoesntMakeNewMoneyOld()
    {
        using var server = new TestServer();
        var alt = server.Join("Alt");
        int Fresh() => Convert.ToInt32(server.Sql("SELECT fresh FROM money WHERE account = $0", alt.Id)[0][0]);
        int Save(HouseLayout house) => alt.Need("PUT", "/house", new { house = HouseFile.Write(house), robbed = 0 }).GetProperty("money").GetProperty("vault").GetInt32();
        Assert.That(Fresh(), Is.EqualTo(Shop.StartingCash));
        int bare = Save(Shack(false)), full = Save(Shack());
        Assert.That((bare - full, Fresh()), Is.EqualTo((Shop.PriceOf("jewelry_box"), full)), "starting cash gets spent first");
        Assert.That((Save(Shack(false)), Fresh()), Is.EqualTo((bare, bare)));
        alt.Need("POST", "/money", new { what = "deposit", amount = 1000 });
        alt.Need("POST", "/money", new { what = "withdraw", amount = 900 });
        Assert.That(Fresh(), Is.EqualTo(bare - 100), "the bank's fee comes out of it");
    }

    [Test]
    public void ToolsOnANewPlayerDontGoToTheHomeowner()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (main, alt, old) = (server.Join("Main"), server.Join("Alt"), server.Join("Old"));
        main.MoveIn(HouseFile.Write(Shack()));
        string tool = Toolbelt.All[0].Id;
        server.Sql($"UPDATE money SET belt = '{tool} 1' WHERE account IN ($0, $1)", alt.Id, old.Id);
        server.Sql("UPDATE money SET insured_until = 0, fresh = 0 WHERE account = $0", old.Id);
        string Bench() => main.Need("GET", "/money").GetProperty("bench").GetString();
        foreach (var (who, gets) in new[] { (alt, ""), (old, tool + " 1") })
        {
            var job = who.Need("POST", $"/street/{main.Lot}/rob");
            who.Need("DELETE", "/robbery/" + job.GetProperty("id").GetString()); // walking out counts as dying
            Assert.That(Bench(), Is.Empty, "it's on the floor");
            var pile = ToolPile.Read(main.Need("POST", "/home", new { home = true }).GetProperty("piles").GetString()).Last();
            Assert.That(main.Ask("POST", "/home/tools", new { id = pile.Id }).status == 400, Is.EqualTo(gets == ""));
            Assert.That(Bench(), Is.EqualTo(gets));
            main.Need("POST", "/home", new { home = false });
        }
    }

    [Test]
    public void CheatingGetsPutBack()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, robber) = (server.Join("Owner"), server.Join("Cheat"));
        owner.MoveIn(House);
        var burglar = robber.Rob(owner);
        burglar.Stay(0.3f);
        burglar.JumpTo(10.7f, 5.5f);
        Assert.That(burglar.At.Z, Is.LessThan(0), "walked through a wall");
        burglar.Send($"take {Jewelry}");
        Assert.That(burglar.Walk(5, -4.5f) && burglar.Walk(5, -3.5f));
        burglar.Send("drive");
        Assert.That(robber.Need("GET", "/money").GetProperty("van").GetString(), Is.Empty, "took something from outside");
        Assert.That(owner.Need("GET", "/house").GetProperty("house").GetString(), Does.Contain("jewelry_box"));
        Assert.That(robber.Ask("POST", $"/street/{robber.Lot}/rob").status, Is.EqualTo(400), "and nobody robs themselves");
    }

    [Test]
    public void SomebodyHomeIsInTheHouseWhenABurglarBreaksIn()
    {
        // Issue 34, step 4: home isn't a world of its own any more.
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, robber) = (server.Join("Owner"), server.Join("Burglar"));
        owner.MoveIn(House);
        owner.Need("POST", "/home", new { home = true });
        var burglar = robber.Rob(owner);
        var told = owner.Need("POST", "/home", new { home = true });
        Assert.That(told.GetProperty("inside").GetBoolean(), "they were in there already");
        Assert.That(told.GetProperty("company").ValueKind, Is.Not.EqualTo(System.Text.Json.JsonValueKind.String), "and nobody said who it was");
        owner.Need("POST", "/walkin?x=9.4&y=0&z=8.2&yaw=180");
        var host = new Body(owner, "/walkin/say", new System.Numerics.Vector3(9.4f, 0, 8.2f));
        Together(() => burglar.Stay(1), () => host.Stay(1, 180));
        Assert.That(burglar.Heard, Has.Some.StartsWith("owner "), "and the burglar's in there with them, where they were standing");
    }

    [Test]
    public void ASlowGameTellsWhereItsOwnerWentWhileTheHouseWentUp()
    {
        static string Steps(int many) => string.Concat(Enumerable.Range(1, many).Select(i => FormattableString.Invariant($"move 0.1 9.4 0 {8.2 - i % 2 * 0.2:0.0} 180 0 0\n")));
        static Referee Home()
        {
            var referee = new Referee(HouseFile.Read(House), false, 12);
            referee.WalkIn(new System.Numerics.Vector3(9.4f, 0, 8.2f), 180);
            return referee;
        }
        var late = Home();
        Assert.That(late.HearOwner(Steps(30), 3, out _), Does.Not.StartWith("back"), "three seconds of steps, three seconds after they came");
        Assert.That(late.HearOwner(Steps(30), 3, out _), Does.StartWith("back"), "that's only for the first thing they say");
        Assert.That(Home().HearOwner(Steps(60), 3, out _), Does.StartWith("back"), "and it can't be more than there was time for");
    }

    [Test]
    public void SomebodyHomeLetsTheGasManIn()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, robber) = (server.Join("Owner"), server.Join("Gas man"));
        owner.MoveIn(House);
        owner.Need("POST", "/home", new { home = true });
        Assert.That(robber.Ask("POST", $"/street/{owner.Lot}/rob?undercover=true").status, Is.EqualTo(400), "that takes a uniform");
        server.Sql("UPDATE money SET disguise = 1 WHERE account = $0", robber.Id);
        owner.IsAt("home");
        owner.Need("POST", "/home", new { home = true });
        var burglar = robber.Rob(owner, undercover: true);
        Assert.That(owner.Need("POST", "/home", new { home = true }).GetProperty("company").GetString(), Is.AnyOf(Outfits.Companies.Cast<object>().ToArray()));
        owner.Need("POST", "/walkin?x=9.4&y=0&z=8.2&yaw=180");
        var host = new Body(owner, "/walkin/say", new System.Numerics.Vector3(9.4f, 0, 8.2f));
        Together(() => WalkIn(burglar), () => host.Stay(5, 180));
        Together(() => burglar.Stay(1), () =>
        {
            host.Walk(9.4f, 6.2f);
            host.Send("grab");
        });
        Assert.That(burglar.Heard, Has.None.StartsWith("grabbed 1"), "they can't lay a hand on the gas man");
        Together(() => burglar.Walk(10.7f, 5.5f), () => host.Walk(9.9f, 5.5f));
        Together(() =>
        {
            burglar.Send($"take {Jewelry}");
            burglar.Stay(1.5f);
        }, () => host.Stay(1.8f, 90));
        Assert.That(burglar.Heard, Has.Some.StartsWith("made"), "until they've seen what he's up to");
        Together(() => burglar.Stay(1), () =>
        {
            host.Send("grab");
            host.Stay(0.6f);
        });
        Assert.That(burglar.Heard, Has.Some.StartsWith("grabbed 1"));
        Together(() =>
        {
            burglar.Stay(1.4f);
            burglar.Send("shove");
            burglar.Stay(0.3f);
            GetAway(burglar);
        }, () => host.Stay(4));
        Assert.That(robber.Need("GET", "/money").GetProperty("van").GetString(), Is.Empty, "being grabbed makes them drop everything");
        Assert.That(server.Sql("SELECT disguise FROM money WHERE account = $0", robber.Id)[0][0], Is.EqualTo(0), "and the uniform's no good any more");
    }

    static void Together(params Action[] all) => Task.WaitAll(all.Select(a => Task.Factory.StartNew(a, TaskCreationOptions.LongRunning)).ToArray());

    [Test]
    public void ABackupPutsBackWhatWasLost()
    {
        using var server = new TestServer();
        var player = server.Join("Owner");
        player.MoveIn(House);
        string backups = Path.Combine(server.Folder, "backups");
        foreach (string early in Directory.GetFiles(backups, "*.db")) File.Delete(early); // those were from before anybody moved in
        server.Stop();
        server.Start();
        for (int i = 0; i < 100 && Directory.GetFiles(backups, "daily-*.db").Length == 0; i++) Thread.Sleep(100);
        Assert.That(server.Restore("newest"), Is.False, "not while it's running");
        server.Stop();
        server.Sql("UPDATE houses SET house = NULL, live = NULL");
        File.WriteAllBytes(Path.Combine(backups, "daily-2020-01-01.db"), new byte[5000]);
        Assert.That(server.Restore("newest"), server.Said);
        server.Start();
        Assert.That(player.Need("GET", "/house").GetProperty("house").GetString(), Is.EqualTo(House));
    }

    [Test]
    public void OnlyOneProgramHasTheDatabaseAtATime()
    {
        using var server = new TestServer();
        server.Join("Owner").MoveIn(House);
        Assert.That(server.StartAnother(), Is.Not.Zero, "a second server on the same database");
        Assert.That(server.Said, Does.Contain("another server is already using this database"));
        Assert.That(server.Running);
        server.Stop();
        // With the database itself closed, the way SQLite leaves it when nobody's playing, and the way it always looks on a Mac or Linux.
        using (new FileStream(server.Database + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.That(server.Restore("newest"), Is.False, "somebody still has it");
        Assert.That(server.Restore("newest"), server.Said);
        server.Start();
    }

    [Test]
    public void APlayerIsntToldWhatBroke()
    {
        using var server = new TestServer();
        var player = server.Join("Owner");
        var (status, said) = player.Ask("PUT", "/house", new { house = House + "\nsecretthing 1 2 3" });
        Assert.That((status, said), Is.EqualTo((400, "\"The server can't read this house. If your game is up to date, that's a bug worth reporting.\"")));
        for (int i = 0; i < 50 && !server.Said.Contains("secretthing"); i++) Thread.Sleep(100); // the window is written a moment later
        Assert.That(server.Said, Does.Contain("secretthing"), "but the window says which line it was");

        server.Sql("DROP TABLE money");
        using var request = new HttpRequestMessage(HttpMethod.Get, server.Address + "/money");
        request.Headers.Authorization = new("Bearer", player.Token);
        using var reply = server.Http.Send(request);
        string words = reply.Content.ReadAsStringAsync().Result;
        Assert.That((int)reply.StatusCode, Is.EqualTo(500));
        Assert.That(words, Does.StartWith("Something broke on the server").And.Not.Contain("money"));
        Assert.That(reply.Headers.CacheControl?.NoStore, Is.True);
        Assert.That(reply.Headers.Contains("X-Frame-Options") && reply.Headers.Contains("X-WYWO-Took"));
        for (int i = 0; i < 50 && Reports().Length == 0; i++) Thread.Sleep(100);
        player.Ask("GET", "/money");
        Thread.Sleep(300);
        Assert.That(Reports(), Has.Length.EqualTo(1), "written down once, however often it happens");
        Assert.That(File.ReadAllText(Reports()[0]), Does.Contain("no such table"));

        string[] Reports() => Directory.Exists(Path.Combine(server.Folder, "reports")) ? Directory.GetFiles(Path.Combine(server.Folder, "reports"), "*.json") : [];
    }

    [Test]
    public void AMangledHouseIsRefusedAndNeverBreaksTheServer()
    {
        using var server = new TestServer();
        var player = server.Join("Owner");
        var random = new Random(5);
        var lines = House.Split('\n');
        foreach (int i in Enumerable.Range(0, 150))
        {
            var bad = (string[])lines.Clone();
            int line = random.Next(1, bad.Length);
            var words = bad[line].Split(' ');
            words[random.Next(words.Length)] = new[] { "", "-1", "99999999999", "1e30", "NaN", "x", "-2000000000" }[i % 7];
            bad[line] = string.Join(' ', words);
            var (status, said) = player.Ask("PUT", "/house", new { house = string.Join('\n', bad) });
            Assert.That(status, Is.LessThan(500), $"{bad[line]}: {said}");
        }
    }

    [Test]
    public void CrashReportsArriveAndAFloodDoesnt()
    {
        using var server = new TestServer();
        int Report(string what, string version = "0.1.2") => (int)server.Http.PostAsync(server.Address + "/report",
            new StringContent(JsonSerializer.Serialize(new { from = "game", version, what, where = "A.B ()\nC.D ()", log = "C:\\Users\\Maria\\x" }), System.Text.Encoding.UTF8, "application/json")).Result.StatusCode;
        Assert.That((Report("Broke at 1"), Report("Broke at 2"), Report("Something else"), Report("x", "../..")), Is.EqualTo((204, 204, 204, 400)));
        var files = Directory.GetFiles(Path.Combine(server.Folder, "reports"), "*.json");
        Assert.That(files, Has.Length.EqualTo(2), "the same trouble twice is one file");
        Assert.That(string.Concat(files.Select(File.ReadAllText)), Does.Not.Contain("Maria").And.Contain("\"Times\": 2"));
        Assert.That(Enumerable.Range(0, 60).Select(_ => Report("Broke")), Has.Some.EqualTo(429));
    }

    [Test]
    public void OneOfOursComesRoundWhileYoureOut()
    {
        using var server = new TestServer(null, "--testBurglars", "true", "--testBurglar", "1"); // the amateur, since the houseguest sometimes dies in this house
        var owner = server.Join("Owner");
        long Tapes() => (long)server.Sql("SELECT COUNT(*) FROM robberies WHERE owner = $0 AND robber < 0", owner.Id)[0][0];
        owner.Need("POST", "/home", new { home = true });
        string house = HouseFile.Write(StandIns.For(1)); // he always gets away with something from here
        owner.MoveIn(house);
        server.Sql("UPDATE money SET insured_until = 1 WHERE account = $0", owner.Id);
        Thread.Sleep(13000);
        Assert.That(Tapes(), Is.Zero, "not while they're home");

        owner.Need("POST", "/home", new { home = false });
        for (int i = 0; i < 80 && Tapes() == 0; i++) Thread.Sleep(250);
        Assert.That(Tapes(), Is.EqualTo(1));
        var tape = server.Sql("SELECT stolen, outcome FROM robberies")[0];
        int stolen = ((string)tape[0]).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
        Assert.That(stolen, Is.InRange(1, 2), (string)tape[1]);
        string left = (string)server.Sql("SELECT live FROM houses WHERE account = $0", owner.Id)[0][0];
        Assert.That(HouseFile.Read(left).Loot, Has.Count.EqualTo(HouseFile.Read(house).Loot.Count - stolen));
        Assert.That(server.Sql("SELECT COUNT(*) FROM hoards WHERE victim = $0", owner.Id)[0][0], Is.EqualTo((long)stolen));
        Assert.That(owner.Ask("GET", "/tapes").text, Does.Not.Contain("smasher").And.Not.Contain("amateur").And.Not.Contain("ours"));
        Thread.Sleep(6000);
        Assert.That(Tapes(), Is.EqualTo(1), "once a day");
    }

    [Test]
    public void WhatOursStoleCanBeStolenBack()
    {
        using var server = new TestServer(null, "--testHour", "23");
        var (victim, other) = (server.Join("Victim"), server.Join("Other"));
        foreach (var who in new[] { victim, other }) who.Need("GET", "/street");
        JsonElement[] Ours(Player p) => [.. p.Need("GET", "/street").GetProperty("lots").EnumerateArray().Where(l => l.GetProperty("ours").GetBoolean())];
        Assert.That(Ours(victim).Select(l => l.GetProperty("lot").GetInt32()).Distinct().Count(), Is.EqualTo(Crook.All.Count(c => c.HasHome(DateTime.UtcNow))), "each of them lives somewhere");

        const int lot = 4;
        const string item = "big_screen_tv";
        server.Sql("UPDATE hideouts SET lot = 1000 + crook");
        server.Sql("INSERT OR REPLACE INTO hideouts (crook, lot) VALUES (2, $0)", lot);
        server.Sql("INSERT INTO hoards (crook, item, victim, at) VALUES (2, $0, $1, 1)", item, victim.Id);
        int Glowing(Player p) => Ours(p).First(l => l.GetProperty("lot").GetInt32() == lot).GetProperty("yours").GetArrayLength();
        Assert.That((Glowing(victim), Glowing(other)), Is.EqualTo((1, 0)), "only whoever lost it can tell");

        // Somebody who only wants the TV knows how to get it out of there.
        var house = StandIns.For(lot);
        Stash.Put(house, [item]);
        house.VaultCash = Shop.StandInCash;
        house.Settle();
        var practice = new Referee(house, false, 23, "", 150);
        string[] moves = Burglar.Rob(Crook.All.First(c => c.Wants == Wants.TheTv), practice, 1).Reports.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.That(practice.Job.Stolen.Select(l => l.Id), Does.Contain(item));

        var job = victim.Need("POST", $"/street/{lot}/rob");
        Assert.That(job.GetProperty("yours").GetArrayLength(), Is.EqualTo(1));
        // Somebody else can come in too, but it's whoever lays hands on it first. (Issue 34)
        var alongside = other.Need("POST", $"/street/{lot}/rob");
        Assert.That(alongside.GetProperty("yours").GetArrayLength(), Is.Zero, "it isn't theirs to know about");
        other.Need("DELETE", "/robbery/" + alongside.GetProperty("id").GetString());
        string path = "/robbery/" + job.GetProperty("id").GetString();
        int number = 0;
        foreach (var part in moves.Chunk(20))
        {
            Thread.Sleep(part.Count(m => m.StartsWith("move")) * 50);
            victim.Need("POST", path, new { number = ++number, text = string.Join("\n", part) });
        }
        Assert.That(server.Sql("SELECT COUNT(*) FROM hoards")[0][0], Is.EqualTo(0L));
        Assert.That(server.Sql("SELECT COUNT(*) FROM marks")[0][0], Is.EqualTo(0L), "it isn't stolen any more");
        Assert.That(Glowing(victim), Is.Zero);
        Assert.That(victim.Need("GET", "/money").ToString(), Does.Contain("You got your own big-screen tv back"));

        // When somebody moves in there, he has to live somewhere else.
        server.Sql("UPDATE houses SET lot = $0 WHERE account = $1", lot, other.Id);
        var left = Ours(victim).Select(l => l.GetProperty("lot").GetInt32()).ToList();
        Assert.That(left, Has.Count.EqualTo(Crook.All.Count(c => c.HasHome(DateTime.UtcNow))).And.No.Member(lot));
    }

    [Test]
    public void AShopNobodyOwnsGetsPutBackInOrder()
    {
        // Issues 75 and 87, starting from a server that never fixed anything.
        using var server = new TestServer(null, "--testHour", "23");
        var (robber, owner) = (server.Join("Robber"), server.Join("Owner"));
        robber.Need("GET", "/street");
        owner.MoveIn(House);
        const int lot = 3, other = 6;
        string Smashed(int at)
        {
            var plan = new BreakIn(StandIns.For(at));
            var start = (EntityState[])plan.States.Clone();
            plan.States[plan.Id(EntityKind.SafeDoor, plan.House.Loot.FindIndex(l => l.IsSafe))].State = 1;
            plan.States[plan.Id(EntityKind.Window, 0)].State = 1;
            return Leftovers.Write(Leftovers.Take(plan, start));
        }
        string inside = "";
        bool SafeOpen(int at)
        {
            var job = robber.Need("POST", $"/street/{at}/rob");
            inside = robber.Need("POST", "/robbery/" + job.GetProperty("id").GetString(), new { number = 1, text = "" }).GetProperty("reply").GetString();
            robber.Need("DELETE", "/robbery/" + job.GetProperty("id").GetString());
            return job.GetProperty("scene").GetString()!.Split('\n').Any(l => l.StartsWith((int)EntityKind.SafeDoor + " "));
        }
        server.Stop();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        void Leave(int at, string left, long when) => server.Sql("INSERT OR REPLACE INTO lot_scenes (lot, gone, alarm, police, taped, left, left_at) VALUES ($0, '', 0, 0, 0, $1, $2)", at, left, when);
        Leave(lot, Smashed(lot), now - 24 * 3600);
        Leave(other, Smashed(other), now);
        Leave(owner.Lot, "Window:1.0,1.5,2.0|1 1.5 2 0 0 1", now - 24 * 3600);
        server.Start();
        Assert.That(SafeOpen(lot), Is.False, "a day later the safe's shut, so there's money to find in it");
        Assert.That(inside, Does.Not.Contain("reveal "), "which nobody can see until they've cracked it");
        Assert.That(SafeOpen(other), "one from just now is still open");
        Assert.That(inside, Does.Contain("reveal ").And.Not.Contain("cash").And.Not.Contain("deposit_bag"), "and cleaned out, or it'd be free money until it's fixed");
        Assert.That((string)server.Sql("SELECT left FROM lot_scenes WHERE lot = $0", owner.Lot)[0][0], Does.StartWith("Window"), "and a player's window waits for them");
    }

    [Test]
    public void AnOpenRegisterNobodyOwnsHasNothingLeftInIt()
    {
        // Issue 73. It can be taken once the game's been told that there's nothing in it.
        using var server = new TestServer(null, "--testHour", "23");
        var robber = server.Join("Robber");
        robber.Need("GET", "/street");
        int lot = Enumerable.Range(0, 200).First(i => Business.On(i)?.Id == "video");
        var plan = new BreakIn(StandIns.For(lot));
        var start = (EntityState[])plan.States.Clone();
        int register = plan.House.Loot.FindIndex(l => l.Id == "cash_register");
        plan.States[plan.Id(EntityKind.Appliance, plan.ApplianceOf(plan.House.Loot[register]))].State |= Appliance.Open;
        server.Stop();
        server.Sql("INSERT OR REPLACE INTO lot_scenes (lot, gone, alarm, police, taped, left, left_at) VALUES ($0, '', 0, 0, 0, $1, $2)", lot, Leftovers.Write(Leftovers.Take(plan, start)), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        server.Start();
        var job = robber.Need("POST", $"/street/{lot}/rob");
        string reply = robber.Need("POST", "/robbery/" + job.GetProperty("id").GetString(), new { number = 1, text = "" }).GetProperty("reply").GetString()!;
        Assert.That(job.GetProperty("scene").GetString(), Does.Contain((int)EntityKind.Appliance + " "), "it's still open");
        Assert.That(reply, Does.Contain($" {Catalog.EmptySlot}").And.Not.Contain("till_cash"));
    }

    [Test]
    public void OnlyTheOwnerIsToldWhatAShopsDogIsCalled()
    {
        // Issue 93
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, other) = (server.Join("Owner"), server.Join("Other"));
        owner.Need("GET", "/street");
        other.Need("GET", "/street");
        int lot = Enumerable.Range(0, 200).First(i => Business.On(i)?.Id == "video");
        var shop = StandIns.For(lot);
        shop.Dog = new DogDef(Dogs.Coats[0].id, "Yoak'I");
        shop.Furniture.RemoveAll(f => Dogs.IsHome(f.Id));
        for (float z = -2; shop.DogHome == null || Outside.Of(shop).Dog == null; z += 0.5f)
        {
            Assert.That(z, Is.LessThan(20), "nowhere for a dog that anybody can see");
            shop.Furniture.RemoveAll(f => Dogs.IsHome(f.Id));
            Catalog.Find(Dogs.House).Place(shop, new System.Numerics.Vector3(3, 0, z), 180);
        }
        string house = HouseFile.Write(shop);
        server.Sql("INSERT INTO shops (lot, account, house, live, counted) VALUES ($0, $1, $2, $2, $3)", lot, owner.Id, house, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        string Seen(Player who) => who.Need("GET", "/street").GetProperty("lots").EnumerateArray().Single(l => l.GetProperty("lot").GetInt32() == lot).GetProperty("house").GetString()!;
        Assert.That(HouseFile.Read(Seen(owner)).Dog.Name, Is.EqualTo("Yoak'I"));
        Assert.That(Seen(other), Does.Not.Contain("Yoak'I"));
        Assert.That(HouseFile.Read(Seen(other)).Dog, Is.Not.Null);
        Assert.That(HouseFile.Read(Seen(owner)).Loot.Count, Is.EqualTo(HouseFile.Read(Seen(other)).Loot.Count), "and nothing else is different");
    }

    [Test]
    public void WhatsInASafeThatsOpenAlreadyIsThereToTake()
    {
        // Issue 75: only whoever cracked it ever got to see what was in it, so a safe with a broken lock kept things safer than one that worked.
        using var server = new TestServer();
        server.Join("Runs it");
        var (owner, one, two, later, last) = (server.Join("Owner"), server.Join("One"), server.Join("Two"), server.Join("Later"), server.Join("Last"));
        server.Sql("UPDATE money SET insured_until = 1 WHERE account = $0", owner.Id);
        var house = Shack(jewelry: false);
        Catalog.Find("safe").Place(house, new System.Numerics.Vector3(5.3f, 0, 7.5f), 90);
        house.Store(house.Loot.Last(), Catalog.Find("jewelry_box"));
        owner.MoveIn(HouseFile.Write(house));
        var plan = HouseFile.Read(HouseFile.Write(house));
        plan.Settle();
        plan.FillSafes(Catalog.EmptySlot);
        int safe = plan.Loot.FindIndex(l => l.IsSafe), box = plan.Loot.FindIndex(l => l.Id == "jewelry_box");
        string found = $"reveal {box} jewelry_box";

        var cracks = one.Rob(owner);
        var watches = two.Rob(owner);
        watches.Stay(0.3f);
        Assert.That(cracks.Walk(7.5f, -4.5f) && cracks.Walk(7.5f, 7.3f) && cracks.Walk(6.3f, 7.3f), "couldn't get to the safe");
        cracks.Stay(6.5f, 270);
        Assert.That(watches.Heard.Concat(cracks.Heard), Has.None.StartsWith("reveal"), "it's a secret till it's open");
        Assert.That(cracks.Send($"crack {safe}"), Does.Contain(found));
        watches.Stay(0.3f);
        Assert.That(watches.Heard.Count(l => l == found), Is.EqualTo(1), "somebody else in there finds out too, once");
        Assert.That(cracks.Heard.Count(l => l == found), Is.EqualTo(1));
        var joins = later.Rob(owner);
        joins.Stay(0.3f);
        Assert.That(joins.Heard, Does.Contain(found), "and so does somebody who comes in after");
        foreach (var body in new[] { cracks, watches, joins }) (body == cracks ? one : body == watches ? two : later).Ask("DELETE", body.Path);

        // Everybody's gone, and the owner hasn't fixed the lock.
        var next = last.Rob(owner);
        next.Stay(0.3f);
        Assert.That(next.Heard, Does.Contain(found), "the next one sees it");
        Assert.That(next.Walk(7.5f, -4.5f) && next.Walk(7.5f, 7.3f) && next.Walk(6.3f, 7.3f));
        next.Stay(0.3f, 270);
        next.Send($"take {box}");
        Assert.That(next.Walk(7.5f, 7.3f) && next.Walk(7.5f, -4.5f) && next.Walk(5, -4.5f) && next.Walk(5, -3.5f));
        Assert.That(next.Send("drive"), Has.Some.StartsWith("over Escaped"));
        Assert.That(HasNow(last).van, Does.Contain("jewelry_box"));
    }

    [Test]
    public void AShopIsShutWhileItsRobbedAndItsShelvesAreAsTheBurglarLeftThem()
    {
        using var server = new TestServer(null, "--testHour", "23");
        var (robber, shopper) = (server.Join("Robber"), server.Join("Shopper"));
        robber.Need("GET", "/street");
        int lot = Enumerable.Range(0, 200).First(i => Business.On(i)?.Id == "video");
        var plan = StandIns.For(lot);
        var taken = plan.Loot.First(l => l.Inside == null && !Catalog.IsCash(l.Id));
        var door = new BreakIn(plan);
        string front = Leftovers.KeyOf(EntityKind.Door, door.States[door.Id(EntityKind.Door, door.Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor))]);
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        server.Stop();
        server.Sql("INSERT OR REPLACE INTO lot_scenes (lot, gone, alarm, police, taped, left, left_at) VALUES ($0, $1, 0, 0, 0, $2, $3)", lot, $"{WhileYouWereOut.Server.Scenes.KeyOf(taken)} {now + 1000}",
            Leftovers.Write(new Dictionary<string, EntityState> { [front] = new() { State = DoorState.Smashed }, ["Wall:1.0,0.0,1.0"] = new() { State = 1 } }), now);
        server.Start();

        var inside = shopper.Need("GET", $"/shops/{lot}/look");
        Assert.That(HouseFile.Read(inside.GetProperty("house").GetString()).Loot, Has.None.Matches<LootDef>(l => WhileYouWereOut.Server.Scenes.KeyOf(l) == WhileYouWereOut.Server.Scenes.KeyOf(taken)), "it's off the shelf");
        Assert.That(inside.GetProperty("damage").GetString(), Does.Contain(front));
        var marks = shopper.Need("GET", $"/street/{lot}/marks");
        Assert.That(marks.GetProperty("left").GetString(), Does.Contain(front).And.Not.Contain("Wall"), "only what's a door or a window");
        JsonElement Front() => shopper.Need("POST", "/street/here", new { how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = 0, y = 0, z = 0, yaw = 0, pitch = 0, flags = 0 }).GetProperty("fronts").EnumerateArray().Single(f => f.GetProperty("lot").GetInt32() == lot);
        Assert.That(Front().GetProperty("marks").GetInt32(), Is.EqualTo(marks.GetProperty("marks").GetInt32()).And.Not.Zero);
        Assert.That(Front().GetProperty("shut").GetBoolean(), Is.False);

        var job = robber.Need("POST", $"/street/{lot}/rob");
        Assert.That(Front().GetProperty("shut").GetBoolean());
        var (status, why) = shopper.Ask("GET", $"/shops/{lot}/look");
        Assert.That(status, Is.EqualTo(400));
        Assert.That(why, Does.Contain("robbing the place"));
        var body = new Body(robber, "/robbery/" + job.GetProperty("id").GetString(), new System.Numerics.Vector3(7, 0, -4.5f));
        Assert.That(body.Walk(5, -4.5f) && body.Walk(5, -3.5f), "couldn't get to the van");
        Assert.That(body.Send("drive"), Has.Some.StartsWith("over Escaped"));
        Assert.That(Front().GetProperty("shut").GetBoolean(), Is.False, "it's over, so it's open again");
        shopper.Need("GET", $"/shops/{lot}/look");
        Assert.That(shopper.Ask("GET", $"/shops/{lot + 1}/look").status, Is.EqualTo(400), "a house isn't a shop");
    }

    [Test]
    public void AShopRobberyIsOnTheNews()
    {
        using var server = new TestServer(null, "--testHour", "23");
        var robber = server.Join("Robber");
        robber.Need("GET", "/street");
        const int lot = 3;
        Assert.That(Business.On(lot), Is.Not.Null, "it's a shop");
        Assert.That(robber.Need("GET", "/news").GetProperty("tape").GetInt64(), Is.Zero);

        var house = StandIns.For(lot);
        house.VaultCash = Shop.StandInCash;
        house.Settle();
        var practice = new Referee(house, false, 23, "", 150);
        string[] moves = Burglar.Rob(Crook.All[0], practice, 1).Reports.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.That(practice.Tapes.Any(t => t.Frames.Any(f => f.SawRobber)), "the cameras saw him");

        var job = robber.Need("POST", $"/street/{lot}/rob");
        string path = "/robbery/" + job.GetProperty("id").GetString();
        int number = 0;
        foreach (var part in moves.Chunk(20))
        {
            Thread.Sleep(part.Count(m => m.StartsWith("move")) * 50);
            robber.Need("POST", path, new { number = ++number, text = string.Join("\n", part) });
        }
        long tape = 0;
        for (int i = 0; i < 40 && tape == 0; i++, Thread.Sleep(250)) tape = robber.Need("GET", "/news").GetProperty("tape").GetInt64();
        Assert.That(tape, Is.Positive);
        // Anybody can watch it, and it doesn't say who it was.
        var other = server.Join("Watcher");
        string news = other.Ask("GET", "/news/" + tape).text;
        Assert.That(news, Does.Contain(Business.On(lot)!.Name).And.Contain("\"tapes\"").And.Not.Contain("Robber"));
        Assert.That(other.Ask("GET", "/news/" + (tape + 1)).status, Is.EqualTo(400));
    }

    [Test]
    public void GettingAwayFromSomebodysShopIsntDyingInIt()
    {
        using var server = new TestServer(null, "--testHour", "23");
        var (owner, robber) = (server.Join("Owner"), server.Join("Robber"));
        const int lot = 3;
        server.Sql("UPDATE money SET bank = 10000000 WHERE account = $0", owner.Id);
        owner.Need("POST", "/shops/buy", new { lot });
        server.Sql("UPDATE money SET belt = 'wire_cutters 1', insured_until = 0 WHERE account = $0", robber.Id);

        var job = robber.Need("POST", $"/street/{lot}/rob");
        var body = new Body(robber, "/robbery/" + job.GetProperty("id").GetString(), new System.Numerics.Vector3(7, 0, -4.5f));
        Assert.That(body.Walk(5, -4.5f) && body.Walk(5, -3.5f), "couldn't get to the van");
        Assert.That(body.Send("drive"), Has.Some.StartsWith("over Escaped"));

        var money = robber.Need("GET", "/money");
        Assert.That(money.GetProperty("belt").GetString(), Does.Contain("wire_cutters"), "their tools came back with them");
        Assert.That(money.GetProperty("news").GetString(), Does.Not.Contain("You dropped"));
        Assert.That(server.Sql("SELECT COUNT(*) FROM locked_out WHERE account = $0", robber.Id)[0][0], Is.EqualTo(0L), "and it isn't shut to them the way it is to somebody who died in there");
    }

    [Test]
    public void TheHouseguestLeavesAMess()
    {
        using var server = new TestServer(null, "--testBurglars", "true", "--testBurglar", "5");
        var owner = server.Join("Owner");
        string house = HouseFile.Write(StandIns.For(2));
        owner.MoveIn(house);
        owner.Need("POST", "/home", new { home = false });
        string Live() => (string)server.Sql("SELECT live FROM houses WHERE account = $0", owner.Id)[0][0];
        // The tape's there a moment before the mess is.
        bool IsMoved(LootDef l) => HouseFile.Read(house).Loot.All(was => was.Id != l.Id || (was.Position - l.Position).Length() > 0.5f);
        for (int i = 0; i < 360 && !HouseFile.Read(Live()).Loot.Any(IsMoved); i++) Thread.Sleep(250);
        var left = HouseFile.Read(Live());
        Assert.That(left.Loot.Any(IsMoved), "something's in the wrong room");
        Assert.That(left.Proved, Is.EqualTo(HouseFile.Read(house).Proved), "and nobody has to prove the house again for it");
    }

    [Test]
    public void SomebodyBannedIsOutUntilTheyreLetBackIn()
    {
        using var server = new TestServer();
        var (boss, pest) = (server.Join("Runs it"), server.Join("Pest"));
        int SignIn() => pest.Ask("POST", "/session/key", new { key = pest.Key }).status;
        Assert.That(pest.Ask("POST", "/operator/ban", new { id = boss.Id, banned = true }).status, Is.EqualTo(404));
        Assert.That(pest.Ask("GET", "/operator/people").status, Is.EqualTo(404));
        Assert.That(boss.Ask("POST", "/operator/ban", new { id = boss.Id, banned = true }).status, Is.EqualTo(400), "nobody can lock themselves out");

        boss.Need("POST", "/operator/ban", new { id = pest.Id, banned = true });
        Assert.That(pest.Ask("GET", "/street").status, Is.EqualTo(401));
        Assert.That(SignIn(), Is.EqualTo(400));
        Assert.That(server.Sql("SELECT COUNT(*) FROM houses WHERE account = $0", pest.Id)[0][0], Is.EqualTo(1L), "their house stays");
        boss.Need("POST", "/operator/ban", new { id = pest.Id, banned = false });
        Assert.That(SignIn(), Is.EqualTo(200));
    }

    [Test]
    public void PremiumCanBeGivenAndTakenBack()
    {
        using var server = new TestServer();
        var (boss, friend) = (server.Join("Runs it"), server.Join("Friend"));
        bool Has() => friend.Need("GET", "/me").GetProperty("premium").GetBoolean();
        Assert.That(Has(), Is.False);
        Assert.That(friend.Ask("POST", "/operator/gift", new { id = friend.Id, given = true }).status, Is.EqualTo(404), "nobody gives it to themselves");
        boss.Need("POST", "/operator/gift", new { id = friend.Id, given = true });
        Assert.That(Has(), Is.True);
        boss.Need("POST", "/operator/gift", new { id = friend.Id, given = false });
        Assert.That(Has(), Is.False);
    }

    [Test]
    public void AFullStreetStaysFullUntilSomebodyLeaves()
    {
        using var server = new TestServer(null, "--mostPlayers", "2");
        var boss = server.Join("Runs it");
        var one = server.Join("One");
        string key = new string('k', 43);
        var late = new Player(server, "Late", key, hurry: true);
        bool IsFull() => late.Need("GET", "/me?playing=true").GetProperty("full").GetBoolean();
        Assert.That(IsFull(), Is.True);
        Assert.That(late.Ask("GET", "/street").status, Is.EqualTo(503));
        one.Need("GET", "/street");
        boss.Need("GET", "/street"); // always fits
        one.Ask("DELETE", "/session");
        Assert.That(IsFull(), Is.False);
        late.Need("GET", "/street");
    }

    [Test]
    public void OneAddressCantDrownTheServer()
    {
        using var server = new TestServer();
        var (boss, pest) = (server.Join("Runs it"), server.Join("Pest"));
        var flood = Enumerable.Range(0, 400).AsParallel().WithDegreeOfParallelism(32).Select(_ => pest.Ask("GET", "/cased").status).ToList();
        Assert.That(flood, Has.Some.EqualTo(429).And.Some.EqualTo(200));
        boss.Need("GET", "/street"); // and nobody else notices

        int From(string address, string path)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, server.Address + path);
            request.Headers.Add("CF-Connecting-IP", address);
            return (int)server.Http.Send(request).StatusCode;
        }
        Assert.That(Enumerable.Range(0, 40).Select(_ => From("203.0.113.5", "/signin")).ToList(), Has.Some.EqualTo(429));
        Assert.That(From("203.0.113.6", "/signin"), Is.EqualTo(200));
        Assert.That(From("203.0.113.5", "/hello"), Is.EqualTo(200), "it's only signing in that's used up");
    }

    /// <summary>A database as the first version of the server left it. Every update since has to be able to open it.</summary>
    [Test]
    public void TheOldestDatabaseStillOpens()
    {
        using var server = new TestServer(path =>
        {
            using var old = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
            old.Open();
            using var command = old.CreateCommand();
            command.CommandText = """
                CREATE TABLE accounts (id INTEGER PRIMARY KEY AUTOINCREMENT, provider TEXT NOT NULL, subject TEXT NOT NULL, name TEXT NOT NULL, created INTEGER NOT NULL, UNIQUE (provider, subject));
                CREATE TABLE sessions (token TEXT PRIMARY KEY, account INTEGER NOT NULL REFERENCES accounts (id) ON DELETE CASCADE, expires INTEGER NOT NULL);
                CREATE TABLE houses (account INTEGER PRIMARY KEY REFERENCES accounts (id) ON DELETE CASCADE, lot INTEGER NOT NULL UNIQUE, house TEXT, live TEXT);
                INSERT INTO accounts VALUES (1, 'discord', '1', 'First', 0), (2, 'google', '2', 'Neighbor 1234', 0);
                INSERT INTO houses VALUES (1, 0, NULL, NULL), (2, 1, NULL, NULL);
                """;
            command.ExecuteNonQuery();
        });
        Assert.That(server.Sql("SELECT name, unnamed FROM accounts ORDER BY id"), Is.EqualTo(new[] { new object[] { "First", 0L }, ["Neighbor 1234", 1L] }));
        Assert.That(server.Join("New").Lot, Is.Not.AnyOf(0, 1));
    }

    /// <summary>
    /// The rehearsal: this version of the server, on a copy of this PC's own database, before it gets the real one. Says
    /// nothing about who's in it. Anywhere that hasn't got one, there's nothing to do.
    /// </summary>
    [Test]
    public void TheRealDatabaseComesThroughThisUpdate()
    {
        string real = Environment.GetEnvironmentVariable("WYWO_REHEARSE");
        if (string.IsNullOrEmpty(real) || !File.Exists(real)) Assert.Ignore("No database here to rehearse on.");
        List<object[]> before = null;
        const string all = "SELECT a.id, a.name, h.lot, h.house, h.live, m.vault, m.bank, m.debt, m.storage, m.van, m.bench, m.belt, m.drone, (SELECT COUNT(*) FROM robberies WHERE owner = a.id) FROM accounts a LEFT JOIN houses h ON h.account = a.id LEFT JOIN money m ON m.account = a.id ORDER BY a.id";
        using var server = new TestServer(path =>
        {
            using (var from = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = real, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            using (var to = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
            {
                from.Open();
                to.Open();
                from.BackupDatabase(to);
                using var command = to.CreateCommand();
                command.CommandText = all;
                using var row = command.ExecuteReader();
                before = [];
                while (row.Read())
                {
                    var cells = new object[row.FieldCount];
                    row.GetValues(cells);
                    before.Add(cells);
                }
            }
        });
        var after = server.Sql(all);
        Assert.That(after, Has.Count.EqualTo(before.Count));
        for (int i = 0; i < before.Count; i++)
            for (int k = 0; k < before[i].Length; k++) Assert.That(Equals(before[i][k], after[i][k]), $"account {i + 1} of {before.Count} came out different in column {k}");
        foreach (var row in after)
            foreach (string house in new[] { row[3], row[4] }.OfType<string>()) HouseFile.Read(house);
        TestContext.Progress.WriteLine($"Rehearsed on the real database: {after.Count} accounts came through the same.");
    }
}
