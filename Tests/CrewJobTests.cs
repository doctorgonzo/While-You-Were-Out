using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>A crew's job goes on until its leader ends it, or everybody's got away and nobody who died can still go back (docs/plan-crews.md, crew rules).</summary>
public sealed class CrewJobTests
{
    static Player[] CrewOf(TestServer server, params string[] names)
    {
        var all = names.Select(server.Join).ToArray();
        string code = all[0].Need("GET", "/crew").GetProperty("code").GetString();
        foreach (var p in all) p.IsAt("foot");
        foreach (var p in all.Skip(1)) p.Need("POST", "/crew/join", new { code });
        return all;
    }

    /// <summary>Walking out counts as dying. Returns what their game's told.</summary>
    static string Die(Player p, Body body) => p.Ask("DELETE", body.Path).text;

    static bool JobGoing(Player p) => p.Need("GET", "/crew").GetProperty("crew").GetProperty("job").GetBoolean();
    static int Worth(Player p) => p.Need("GET", "/money") is var m ? m.GetProperty("vault").GetInt32() + m.GetProperty("bank").GetInt32() - m.GetProperty("debt").GetInt32() : 0;
    static int InVan(Player p) => p.Need("GET", "/money").GetProperty("crewVan").GetInt32();
    static string Refused(Player p, int lot)
    {
        var (status, text) = p.Ask("POST", $"/street/{lot}/rob");
        Assert.That(status, Is.EqualTo(400), text);
        return text;
    }

    [Test]
    public void APlaceInTheHouseIsUsedAgainOnceSomebodysLeft()
    {
        var first = new Referee(HouseFile.Read(ServerTests.House), false, 2, "", 600);
        var at = first.Job.House.Start;
        Referee Next(string wears)
        {
            var one = new Referee(first, "", at, 0);
            first.Job.Robbers[one.Robber].Outfit = wears;
            return one;
        }
        var others = new List<Referee> { Next("one"), Next("two"), Next("three") };
        string move = FormattableString.Invariant($"move 0.1 {at.X} {at.Y} {at.Z} 0 0 0\n");
        Assert.That(first.Hear(move, 1), Does.Contain("wears 2 two\n"));
        for (int i = 0; i < 12; i++)
        {
            Assert.That(first.Job.HasRoom, Is.False);
            others[1].Leave();
            others[1] = Next("again" + i); // the fifth one in used to be where this fell over
            Assert.That(first.Hear(move, 1), Does.Contain($"wears 2 again{i}\n"), "they're told who's got it now");
        }
        var inside = first.Job.Robbers.Where(r => !r.Left).ToList();
        Assert.That(inside.Select(r => r.Id).Distinct().Count(), Is.EqualTo(4), "nobody shares one");
        first.Leave();
        others.Add(Next("last"));
        Assert.That(others[1].Hear(move, 1), Does.Contain("wears 1 last\n"), "even the first one's");
    }

    [Test]
    public void SomebodyWhoDiesOnACrewJobIsBackAfterAWaitAndEverybodyElseIsLockedOut()
    {
        using var server = new TestServer();
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        var crew = CrewOf(server, "Amy", "Ben", "Cal");
        var (amy, ben, cal) = (crew[0], crew[1], crew[2]);
        var eve = server.Join("Eve");
        var amys = amy.Rob(owner);
        var bens = ben.Rob(owner);
        amys.Send("move 0.1 7 0 -4.5 0 0 0");

        Assert.That(Die(eve, eve.Rob(owner)), Is.Empty);
        Assert.That(Refused(eve, owner.Lot), Does.Contain("You died in there"), "going in after somebody isn't a way round it");
        var cals = cal.Rob(owner);

        ServerTests.WalkIn(bens);
        ServerTests.StealJewelry(bens);
        int had = Worth(ben);
        Assert.That(Die(ben, bens), Does.Contain("van 20"));
        int then = Worth(ben);
        Assert.That(then, Is.LessThan(had), "the usual bill");
        Assert.That(amys.Send("move 0.1 7 0 -4.5 0 0 0"), Has.Some.Matches<string>(l => l.StartsWith($"their {(int)EntityKind.Loot} {ServerTests.Jewelry} ") && l.TrimEnd().EndsWith(" " + LootState.Loose)), "the jewelry's on the floor");
        Assert.That(Refused(ben, owner.Lot), Does.Contain("more seconds"));
        Assert.That(ben.Need("GET", "/street").GetProperty("closed").GetArrayLength(), Is.Zero, "his game isn't told it's closed");
        for (int i = 0; i < 20; i++)
        {
            Thread.Sleep(1000);
            amys.Send("move 0.1 7 0 -4.5 0 0 0");
            cals.Send("move 0.1 7 0 -4.5 0 0 0");
        }
        var again = ben.Rob(owner); // the fifth to go in there
        again.Send("move 0.1 7 0 -4.5 0 0 0");
        Assert.That(Die(ben, again), Does.Contain("van 20"));
        Assert.That(Worth(ben), Is.LessThan(then), "and again");
        Assert.That(JobGoing(ben));
    }

    [Test]
    public void ALeaderWhoCanGoBackInStillHasTheirVanAndTheCrewIsOnOneTape()
    {
        using var server = new TestServer();
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        var crew = CrewOf(server, "Amy", "Ben");
        var (amy, ben) = (crew[0], crew[1]);
        server.Sql("UPDATE money SET van = 'tv_crt 1' WHERE account = $0", amy.Id);
        var amys = amy.Rob(owner);
        var bens = ben.Rob(owner);
        amys.Send("move 0.1 7 0 -4.5 0 0 0");
        Assert.That(Die(amy, amys), Does.Contain("van 20"));
        var money = amy.Need("GET", "/money");
        Assert.That(money.GetProperty("van").GetString(), Does.Contain("tv_crt"));
        Assert.That(money.GetProperty("news").GetString(), Does.Contain("Hospital").And.Not.Contain("Getting your van back"));
        GetAway(bens);
        Assert.That(owner.Need("GET", "/tapes").GetProperty("tapes").GetArrayLength(), Is.EqualTo(1), "one for the lot of them");
    }

    [Test]
    public void AJobWaitsWhenTheyreAllDeadAndIsOverOnceTheLastOneGetsAway()
    {
        using var server = new TestServer();
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        var crew = CrewOf(server, "Amy", "Ben");
        var (amy, ben) = (crew[0], crew[1]);
        var bens = ben.Rob(owner);
        ServerTests.WalkIn(bens);
        ServerTests.StealJewelry(bens);
        Assert.That(Die(ben, bens), Does.Contain("van 20"));
        Assert.That(JobGoing(amy), "with nobody in there");
        Thread.Sleep(20_000);
        var job = ben.Need("POST", $"/street/{owner.Lot}/rob");
        Assert.That(job.GetProperty("time").GetSingle(), Is.GreaterThan(1), "the same break-in, not a new one");
        Assert.That(job.GetProperty("scene").GetString().Split('\n'), Has.Some.Matches<string>(l => l.StartsWith($"{(int)EntityKind.Loot} {ServerTests.Jewelry} ") && l.TrimEnd().EndsWith(" " + LootState.Loose)), "and it's all where he dropped it");
        var again = new Body(ben, "/robbery/" + job.GetProperty("id").GetString(), new Vector3(7, 0, -4.5f));
        Assert.That(again.Walk(5, -4.5f) && again.Walk(5, -3.5f));
        Assert.That(again.Send("drive"), Has.Some.StartsWith("over Escaped"));
        Assert.That(JobGoing(amy), Is.False);
    }

    static void GetAway(Body who)
    {
        Assert.That(who.Walk(5, -4.5f) && who.Walk(5, -3.5f));
        Assert.That(who.Send("drive"), Has.Some.StartsWith("over Escaped"));
    }

    [Test]
    public void ACrewmateGettingAwayDoesntEndItForSomebodyWhoDied()
    {
        using var server = new TestServer();
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        var crew = CrewOf(server, "Amy", "Ben");
        var (amy, ben) = (crew[0], crew[1]);
        var amys = amy.Rob(owner);
        var bens = ben.Rob(owner);
        amys.Send("move 0.1 7 0 -4.5 0 0 0");
        Assert.That(Die(ben, bens), Does.Contain("van 20"));
        GetAway(amys);
        Assert.That(JobGoing(amy), "it waits for Ben");
        Thread.Sleep(20_000);
        var job = ben.Need("POST", $"/street/{owner.Lot}/rob");
        Assert.That(job.GetProperty("time").GetSingle(), Is.GreaterThan(1), "the same break-in, not a new one");
        GetAway(new Body(ben, "/robbery/" + job.GetProperty("id").GetString(), new Vector3(7, 0, -4.5f)));
        Assert.That(JobGoing(amy), Is.False, "nobody's left to wait for");
    }

    [Test]
    public void TheLeaderEndsTheJobAndTheCrewKeepsWhatsInTheVan()
    {
        using var server = new TestServer();
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        var crew = CrewOf(server, "Amy", "Ben", "Cal");
        var (amy, ben, cal) = (crew[0], crew[1], crew[2]);
        Assert.That(amy.Ask("POST", "/crew/end").text, Does.Contain("no job going"));
        var bens = ben.Rob(owner);
        var cals = cal.Rob(owner);
        ServerTests.WalkIn(bens);
        ServerTests.StealJewelry(bens);
        int had = Worth(cal);
        Assert.That(ben.Ask("POST", "/crew/end").text, Does.Contain("Only the leader"));
        Assert.That(JobGoing(amy));
        amy.Need("POST", "/crew/end");
        Assert.That(JobGoing(amy), Is.False);
        var told = bens.Send("");
        Assert.That(told, Does.Contain("called"));
        Assert.That(told, Has.Some.StartsWith("over Escaped"));
        Assert.That(told, Has.Some.StartsWith($"is {(int)EntityKind.Loot} {ServerTests.Jewelry} "), "it's back where it was");
        Assert.That(cals.Send(""), Does.Contain("called"));
        Assert.That(InVan(amy), Is.Zero, "in his hands isn't in the van");
        Assert.That(owner.Need("GET", "/house").GetProperty("house").GetString(), Does.Contain("jewelry_box"));
        Assert.That(Worth(cal), Is.EqualTo(had), "nobody's billed");
    }

    [Test]
    public void WhatSomebodyLoadedBeforeTheyDiedIsStillInTheVan()
    {
        using var server = new TestServer();
        var owner = server.Join("Owner");
        var house = HouseFile.Read(ServerTests.House);
        Catalog.Find("vcr").Place(house, new Vector3(8, 0, -4), 0); // too big for a pocket, and out by the curb
        house.Settle();
        owner.MoveIn(HouseFile.Write(house));
        var crew = CrewOf(server, "Amy", "Ben");
        var (amy, ben) = (crew[0], crew[1]);
        var bens = ben.Rob(owner);
        Assert.That(bens.Walk(7.4f, -4));
        bens.Stay(1);
        bens.Send($"take {HouseFile.Read(HouseFile.Write(house)).Loot.FindLastIndex(l => l.Id == "vcr")}");
        Assert.That(bens.Walk(5, -4.5f, 1.5f) && bens.Walk(5, -3.5f, 1.5f));
        bens.Send("load");
        Assert.That(bens.Heard, Has.None.StartsWith("back "), "loaded it");
        Assert.That(Die(ben, bens), Does.Contain("van 20"));
        Assert.That(InVan(amy), Is.EqualTo(1));
        amy.Need("POST", "/crew/end");
        Assert.That(InVan(amy), Is.EqualTo(1), "and it's still theirs once it's over");
    }

    [Test]
    public void PocketsCanBeEmptiedIntoTheVanBeforeTheLeaderEndsIt()
    {
        using var server = new TestServer();
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        var crew = CrewOf(server, "Amy", "Ben");
        var (amy, ben) = (crew[0], crew[1]);
        var bens = ben.Rob(owner);
        ServerTests.WalkIn(bens);
        ServerTests.StealJewelry(bens);
        Assert.That(bens.Send("pockets"), Has.Some.StartsWith("back "), "not from in the house");
        Assert.That(bens.Walk(9.4f, 5.5f) && bens.Walk(9.4f, 4) && bens.Walk(8.5f, 1.8f) && bens.Walk(8.5f, -4.5f) && bens.Walk(5, -4.5f) && bens.Walk(5, -3.5f));
        Assert.That(bens.Send("pockets"), Has.None.StartsWith("back "));
        amy.Need("POST", "/crew/end");
        Assert.That(InVan(amy), Is.EqualTo(1));
        Assert.That(owner.Need("GET", "/house").GetProperty("house").GetString(), Does.Not.Contain("jewelry_box"));
    }

    [Test]
    public void ThePoliceKeepTheLeaderFromEndingItAndWhoeverTheyArrestIsOut()
    {
        using var server = new TestServer();
        var owner = server.Join("Owner");
        var house = HouseFile.Read(ServerTests.House);
        Catalog.Find("vcr").Place(house, new Vector3(8, 0, -4), 0);
        house.Settle();
        owner.MoveIn(HouseFile.Write(house));
        var crew = CrewOf(server, "Amy", "Ben");
        var (amy, ben) = (crew[0], crew[1]);
        server.Stop();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        server.Sql("INSERT OR REPLACE INTO lot_scenes (lot, gone, alarm, police, taped) VALUES ($0, '', $1, $2, 0)", owner.Lot, now, now + 25);
        server.Start();
        foreach (var p in crew) p.IsAt("foot");
        var bens = ben.Rob(owner);
        // He loads one thing, and has another in his pocket when they get him.
        Assert.That(bens.Walk(7.4f, -4));
        bens.Stay(1);
        bens.Send($"take {HouseFile.Read(HouseFile.Write(house)).Loot.FindLastIndex(l => l.Id == "vcr")}");
        Assert.That(bens.Walk(5, -4.5f, 1.5f) && bens.Walk(5, -3.5f, 1.5f));
        bens.Send("load");
        Assert.That(bens.Walk(5, -4.5f));
        ServerTests.WalkIn(bens);
        ServerTests.StealJewelry(bens);
        Assert.That(bens.Heard, Has.None.StartsWith("back "), "got both");
        var ends = new List<string>();
        for (int i = 0; i < 500 && !bens.Heard.Exists(l => l.StartsWith("over")); i++)
        {
            bens.Stay(0.1f);
            if (i % 10 == 9 && server.Said.Contains("The police got here")) ends.Add(amy.Ask("POST", "/crew/end").text);
        }
        Assert.That(bens.Heard, Has.Some.StartsWith("over Busted"));
        Assert.That(ends, Is.Not.Empty.And.All.Contains("Not while the police are there"));
        Assert.That(bens.Heard, Has.None.StartsWith("van "));
        Assert.That(Refused(ben, owner.Lot), Does.Contain("locked up"));
        ben.Need("POST", "/station/pay");
        Assert.That(Refused(ben, owner.Lot), Does.Contain("You got arrested"), "and he's still out of it once he's paid");
        Assert.That(JobGoing(amy), "the rest carry on");
        Assert.That(InVan(amy), Is.EqualTo(1), "with what he'd loaded, and not what was on him");
        string left = owner.Need("GET", "/house").GetProperty("house").GetString();
        int Vcrs(string text) => HouseFile.Read(text).Loot.Count(l => l.Id == "vcr");
        Assert.That(Vcrs(left), Is.EqualTo(Vcrs(HouseFile.Write(house)) - 1), "it's gone from the owner's");
        Assert.That(HouseFile.Read(left).Loot.Count(l => l.Id == "jewelry_box"), Is.EqualTo(house.Loot.Count(l => l.Id == "jewelry_box")), "and the jewelry isn't");
    }

    [Test]
    public void ABustIsFinedByTheHaulAndTheRecordWhichFadesOverThreeDaysPlayed()
    {
        using var server = new TestServer();
        var (owner, robber) = (server.Join("Owner"), server.Join("Robber"));
        owner.MoveIn(ServerTests.House);
        robber.Need("GET", "/money");
        robber.Need("POST", "/crew/board", new { up = true });
        robber.Need("GET", "/crew/board"); // makes the table of who's been busted
        server.Stop();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        server.Sql("INSERT OR REPLACE INTO lot_scenes (lot, gone, alarm, police, taped) VALUES ($0, '', $1, $2, 0)", owner.Lot, now, now + 15);
        server.Sql("INSERT OR REPLACE INTO records VALUES ($0, 0, 0, 1)", robber.Id);
        server.Sql("UPDATE money SET busts = 1 WHERE account = $0", robber.Id);
        server.Start();
        long Wallet(string what) => (long)server.Sql($"SELECT {what} FROM money WHERE account = $0", robber.Id)[0][0];
        long before = Wallet("vault + bank");
        robber.IsAt("foot");
        var burglar = robber.Rob(owner);
        ServerTests.WalkIn(burglar);
        ServerTests.StealJewelry(burglar);
        for (int i = 0; i < 500 && !burglar.Heard.Exists(l => l.StartsWith("over")); i++) burglar.Stay(0.1f);
        Assert.That(burglar.Heard, Has.Some.StartsWith("over Busted"));
        robber.Need("POST", "/station/pay");
        int jewelry = HouseFile.Read(ServerTests.House).Loot.First(l => l.Id == "jewelry_box").Value;
        Assert.That(jewelry, Is.GreaterThan(0));
        Assert.That(before - Wallet("vault + bank"), Is.EqualTo(Shop.BustFine(jewelry, 1, 0, false)));
        Assert.That((Wallet("busts"), Wallet("bust_days")), Is.EqualTo((2L, 0L)));

        // Three days they play, and it's gone. Days away aren't any of them.
        for (int day = 1; day <= 3; day++)
        {
            server.Sql("UPDATE money SET pay_day = pay_day - 9 WHERE account = $0", robber.Id);
            string news = robber.Need("GET", "/money").GetProperty("news").GetString();
            Assert.That((Wallet("busts"), Wallet("bust_days")), Is.EqualTo(day < 3 ? (2L, (long)day) : (0L, 0L)));
            Assert.That(news.Contains("record's clean"), Is.EqualTo(day == 3));
        }
    }

    [Test]
    public void WhatALoneBurglarHadIsOnTheFloorForWhoeversStillInThere()
    {
        using var server = new TestServer();
        var (owner, eve, dan) = (server.Join("Owner"), server.Join("Eve"), server.Join("Dan"));
        owner.MoveIn(ServerTests.House);
        var dans = dan.Rob(owner);
        var eves = eve.Rob(owner);
        dans.Send("move 0.1 7 0 -4.5 0 0 0");
        ServerTests.WalkIn(eves);
        ServerTests.StealJewelry(eves);
        Assert.That(Die(eve, eves), Is.Empty, "no crew's van to go back to");
        Assert.That(dans.Send("move 0.1 7 0 -4.5 0 0 0").FindLast(l => l.StartsWith($"their {(int)EntityKind.Loot} {ServerTests.Jewelry} ")), Does.EndWith(" " + LootState.Loose));
    }

    /// <summary>In by the front door, which whoever was last in there could have left open.</summary>
    static void GoIn(Body who)
    {
        Assert.That(who.Walk(8.5f, -4.5f) && who.Walk(8.5f, 1.8f));
        if (who.Walk(9.4f, 4) && who.Walk(9.4f, 5.5f)) return;
        who.Send($"door {ServerTests.FrontDoor}");
        Assert.That(who.Walk(9.4f, 4) && who.Walk(9.4f, 5.5f), "couldn't get in by the front door");
    }

    static string Owns(Player p, string where) => p.Need("GET", "/money").GetProperty(where).GetString();
    static string Piles(Player home) => home.Need("POST", "/home", new { home = true }).GetProperty("piles").GetString();
    static string Lying(string piles) => string.Join(",", ToolPile.Read(piles).Select(p => Toolbelt.Write(p.Tools)));
    static void Pack(TestServer server, Player p, string belt, bool isNew = false) => server.Sql("UPDATE money SET belt = $0, insured_until = $1 WHERE account = $2", belt, isNew ? 99999999999L : 0L, p.Id);
    static Player Named(TestServer server, string name)
    {
        var p = server.Join(name);
        p.Need("GET", "/money");
        return p;
    }

    [Test]
    public void ToolsStayWhereTheirBurglarDiedForSomebodyElseToPickUp()
    {
        using var server = new TestServer();
        var (owner, eve, dan) = (Named(server, "Owner"), Named(server, "Eve"), Named(server, "Dan"));
        owner.MoveIn(ServerTests.House);
        Pack(server, eve, "brick 2,wire_cutters 1");
        Pack(server, dan, "saw 2,brick 1");
        var eves = eve.Rob(owner);
        GoIn(eves);
        Die(eve, eves);
        Assert.That(Owns(eve, "belt"), Is.Empty);
        Assert.That(Owns(owner, "bench"), Is.Empty, "nobody's handed them over");

        // Still there after a restart, for whoever goes in next.
        server.Stop();
        server.Start();
        var dans = dan.Rob(owner);
        dans.Stay(0.2f);
        Assert.That(dans.Send("tools 1"), Has.Some.StartsWith("back "), "not from outside");
        GoIn(dans);
        Assert.That(dans.Send("tools 1"), Has.Some.Matches<string>(l => l.StartsWith("piles 2|") && l.EndsWith("|0|wire_cutters 1")), "just the one");
        Assert.That(dans.Send("tools 3"), Has.Some.StartsWith("back "), "his belt's full");
        // His game goes quiet, so he's got what he came with, and it's all back on the floor.
        server.Stop();
        server.Start();
        Assert.That(Owns(dan, "belt"), Is.EqualTo("brick 1,saw 2"));
        Assert.That(Lying(Piles(owner)), Is.EqualTo("brick 1,brick 1,wire_cutters 1"));
    }

    [Test]
    public void SomebodyCanComeBackForTheirToolsAndTheOwnerCanTakeThemFirst()
    {
        using var server = new TestServer();
        var (owner, eve, dan) = (Named(server, "Owner"), Named(server, "Eve"), Named(server, "Dan"));
        owner.MoveIn(ServerTests.House);
        Pack(server, eve, "brick 2,food_apple 1");
        var eves = eve.Rob(owner);
        GoIn(eves);
        Die(eve, eves);
        server.Sql("DELETE FROM locked_out"); // it's tomorrow
        eves = eve.Rob(owner);
        GoIn(eves);
        Assert.That(eves.Send("tools 1", "tools 2", "tools 3"), Has.Some.EqualTo("piles "), "all of it");
        Assert.That(eves.Walk(9.4f, 4) && eves.Walk(8.5f, 1.8f) && eves.Walk(8.5f, -4.5f) && eves.Walk(5, -4.5f) && eves.Walk(5, -3.5f));
        Assert.That(eves.Send("drive"), Has.Some.StartsWith("over Escaped"));
        Assert.That(Owns(eve, "belt"), Is.EqualTo("brick 2,food_apple 1"));

        eves = eve.Rob(owner);
        GoIn(eves);
        Die(eve, eves);
        string piles = Piles(owner);
        Assert.That(Lying(piles), Is.EqualTo("brick 1,brick 1,food_apple 1"));
        int id = int.Parse(piles.Split('|')[0]);
        Assert.That(dan.Ask("POST", "/home/tools", new { id }).status, Is.EqualTo(400), "not his house");
        owner.Need("POST", "/home/tools", new { id });
        Assert.That(owner.Ask("POST", "/home/tools", new { id }).status, Is.EqualTo(400), "only once");
        Assert.That(Owns(owner, "bench"), Is.EqualTo("brick 1"));
        foreach (var pile in ToolPile.Read(Piles(owner))) owner.Need("POST", "/home/tools", new { id = pile.Id });
        Assert.That(Owns(owner, "bench"), Is.EqualTo("brick 2,food_apple 1"));
        Assert.That(Piles(owner), Is.Empty);
    }

    [Test]
    public void SomebodyWhoDiedGetsOneTripBackForTheirTools()
    {
        using var server = new TestServer();
        var (owner, eve, dan, flo) = (Named(server, "Owner"), Named(server, "Eve"), Named(server, "Dan"), Named(server, "Flo"));
        owner.MoveIn(ServerTests.House);
        Pack(server, eve, "brick 2");
        Pack(server, dan, "");
        Pack(server, flo, "saw 1");
        int Closed(Player p) => p.Need("GET", "/street").GetProperty("closed").GetArrayLength();
        string News(Player p) => p.Need("GET", "/money").GetProperty("news").GetString();

        // Nothing dropped, nothing to go back for, even with somebody else's lying there.
        Die(eve, eve.Rob(owner));
        Die(dan, dan.Rob(owner));
        Assert.That(Refused(dan, owner.Lot), Does.Contain("You died in there"));
        Assert.That((Closed(dan), Closed(eve)), Is.EqualTo((1, 0)));
        Assert.That(News(eve), Does.Contain("one trip back for them"));

        // A server that stops partway doesn't use it up, and neither does anything else that isn't their doing.
        eve.Rob(owner).Send("move 0.1 7 0 -4.5 0 0 0");
        server.Stop();
        server.Start();
        foreach (var p in new[] { eve, dan, flo }) p.IsAt("foot");

        // Dying on the way is it, though they're still lying there.
        Die(eve, eve.Rob(owner));
        Assert.That(Lying(Piles(owner)), Is.EqualTo("brick 1,brick 1"));
        owner.Need("POST", "/home", new { home = false });
        Assert.That(Refused(eve, owner.Lot), Does.Contain("You died in there"));
        Assert.That(Closed(eve), Is.EqualTo(1));

        // So is getting away.
        Die(flo, flo.Rob(owner));
        var flos = flo.Rob(owner);
        flos.Send("move 0.1 7 0 -4.5 0 0 0");
        GetAway(flos);
        Assert.That(Refused(flo, owner.Lot), Does.Contain("You died in there"));
    }

    [Test]
    public void VisitingFirstDoesntKeepYouFromYourTools()
    {
        using var server = new TestServer();
        var (owner, eve, flo) = (Named(server, "Owner"), Named(server, "Eve"), Named(server, "Flo"));
        owner.MoveIn(ServerTests.House);
        Pack(server, eve, "brick 2");
        Pack(server, flo, "");
        Die(eve, eve.Rob(owner));
        foreach (var p in new[] { eve, flo })
            server.Sql("INSERT INTO guests (account, owner, parted) VALUES ($0, $1, unixepoch())", p.Id, owner.Id);
        Assert.That(Refused(flo, owner.Lot), Does.Contain("You were just in there as a friend"));
        eve.Rob(owner);
    }

    [Test]
    public void NobodyGoesBackForToolsSomebodyElseTook()
    {
        using var server = new TestServer();
        var (owner, eve) = (Named(server, "Owner"), Named(server, "Eve"));
        owner.MoveIn(ServerTests.House);
        Pack(server, eve, "brick 1");
        Die(eve, eve.Rob(owner));
        owner.Need("POST", "/home/tools", new { id = ToolPile.Read(Piles(owner))[0].Id });
        owner.Need("POST", "/home", new { home = false });
        Assert.That(Refused(eve, owner.Lot), Does.Contain("You died in there"));
    }

    [Test]
    public void ANewPlayersToolsAreOnlyForThem()
    {
        using var server = new TestServer();
        var (owner, eve) = (Named(server, "Owner"), Named(server, "Eve"));
        owner.MoveIn(ServerTests.House);
        Pack(server, eve, "brick 2", isNew: true);
        var eves = eve.Rob(owner);
        GoIn(eves);
        Die(eve, eves);
        Assert.That(Piles(owner), Does.EndWith("|1|brick 1"));
        Assert.That(owner.Ask("POST", "/home/tools", new { id = 1 }).text, Does.Contain("new player"));
        Assert.That(Owns(owner, "bench"), Is.Empty);
        owner.Need("POST", "/home", new { home = false });
        server.Sql("DELETE FROM locked_out");
        eves = eve.Rob(owner);
        GoIn(eves);
        Assert.That(eves.Send("tools 1", "tools 2"), Has.Some.EqualTo("piles "));
    }

    [Test]
    public void ToolsDropOffTrapsAndMoveIfTheHouseHasChanged()
    {
        var house = HouseFile.Read(ServerTests.House);
        var at = new Vector3(9.4f, 0, 5.5f);
        house.ElectricFloors.Add(Tile.At(at));
        var job = new BreakIn(house);
        job.States[job.Me.Id].Position = at;
        const string belt = "brick 3,wire_cutters 1,lock_picks 1,doorstop 1,food_apple 4"; // as many as anybody can carry
        Toolbelt.Read(belt, job.Tools);
        job.DropTools(0);
        Assert.That(job.Tools, Is.Empty);
        Assert.That(job.Piles, NUnit.Framework.Has.Count.EqualTo(10), "each on its own");
        Assert.That(job.Piles.All(p => p.Tools.Values.Sum() == 1));
        foreach (var p in job.Piles)
        {
            Assert.That(Tile.At(p.Position), Is.Not.EqualTo(Tile.At(at)));
            Assert.That(house.Floors, Does.Contain(Tile.At(p.Position)));
            Assert.That((p.Position - at).Length(), Is.LessThan(4), "nearby");
            Assert.That(job.Piles.Where(o => o != p).Min(o => (o.Position - p.Position).Length()), Is.GreaterThan(0.5f), "with room to see it");
        }

        // Somebody picks one up and their game goes quiet.
        var pile = job.Piles[0];
        job.States[job.Me.Id].Position = pile.Position;
        Assert.That(job.TryTakeTools(pile.Id));
        Assert.That((Toolbelt.Write(job.Tools), job.Piles.Count), Is.EqualTo(("brick 1", 9)));
        job.PutBackPiles();
        Assert.That(job.Piles.Sum(p => Toolbelt.Count(p.Tools, Toolbelt.Brick)), Is.EqualTo(3), "it's all back");

        // The owner digs a pit right there.
        house = HouseFile.Read(ServerTests.House);
        house.Pits.Add(Tile.At(pile.Position));
        var later = new BreakIn(house);
        later.HearPiles(ToolPile.Write(job.Piles), moved: true);
        Assert.That(later.Piles, NUnit.Framework.Has.Count.EqualTo(10));
        Assert.That(later.Piles.Select(p => Tile.At(p.Position)), Does.Not.Contain(Tile.At(pile.Position)));
        Assert.That(ToolPile.Read("nonsense;1|2|3|4;9|1 2 x 0|0|brick 1"), Is.Empty);
    }
}
