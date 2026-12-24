using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Forming a crew, and everything a crew can do before it robs anybody (docs/plan-crews.md).</summary>
public sealed class CrewTests
{
    static JsonElement Street(Player p) => p.Need("POST", "/street/here", new { how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = 0, y = 0, z = 0, yaw = 0, pitch = 0, flags = 0, vanX = 0, vanZ = 0, vanYaw = 0 });

    /// <summary>The number everybody's game knows them by. Whoever runs the server sees names, so they're asked.</summary>
    static int KeyOf(Player boss, string name) =>
        Street(boss).GetProperty("others").EnumerateArray().Single(o => o.GetProperty("name").GetString()?.StartsWith(name + "#") == true).GetProperty("key").GetInt32();

    static JsonElement Crew(Player p) => p.Need("GET", "/crew").GetProperty("crew");

    [Test]
    public void TestBotsSignInFromThisPcJoinYourCrewAndCarryTheirKit()
    {
        using var server = new TestServer(null, "--keys", "false");
        var you = new Player(server, "You");
        var bot = new Player(server, "[bot] Ash");
        Assert.That(bot.Need("GET", "/me").GetProperty("name").GetString(), Is.EqualTo("[bot] Ash"), "on this PC a key still signs in, brackets and all");

        bot.Need("POST", "/admin/bot/crew", new { leader = you.Id });
        Assert.That(Crew(you).GetProperty("leading").GetBoolean(), "you lead the bots");
        var belt = bot.Need("POST", "/admin/bot/arm", new { tools = new[] { "saw", "lock_picks", "nonsense" } }).GetProperty("belt").GetString();
        Assert.That(belt, Does.Contain("saw").And.Contain("lock_picks").And.Not.Contain("nonsense"));
        Assert.That(you.Ask("POST", "/admin/bot/arm", new { tools = new[] { "crowbar" } }).status, Is.EqualTo(404), "never a real player's belt");
        // Their own clothes, premium or not, and never on a real player.
        bot.Need("POST", "/admin/bot/dress", new { home = "male_punk+mohawk_green", job = "male_burglar_red", van = "van_skin_statik" });
        var me = bot.Need("GET", "/me");
        Assert.That((me.GetProperty("home").GetString(), me.GetProperty("job").GetString()), Is.EqualTo(("male_punk+mohawk_green", "male_burglar_red")));
        Assert.That(you.Ask("POST", "/admin/bot/dress", new { home = "male_punk", job = "male_burglar_red" }).status, Is.EqualTo(404));
        bot.Need("POST", "/admin/bot/leave");
        Assert.That(you.Need("GET", "/crew").GetProperty("crew").ValueKind, Is.EqualTo(JsonValueKind.Null));
    }

    [Test]
    public void SomebodyWithNoCrewHasACodeThatStartsOne()
    {
        using var server = new TestServer();
        var (amy, ben) = (server.Join("Amy"), server.Join("Ben"));
        Street(amy);
        Street(ben);
        string code = amy.Need("GET", "/crew").GetProperty("code").GetString();
        Assert.That(amy.Need("GET", "/crew").GetProperty("code").GetString(), Is.EqualTo(code), "it doesn't change while they're sending it");
        Assert.That(amy.Ask("POST", "/crew/join", new { code }).text, Does.Contain("your own"));
        Assert.That(Crew(amy).ValueKind, Is.EqualTo(JsonValueKind.Null), "having a code isn't a crew");
        ben.Need("POST", "/crew/join", new { code });
        Assert.That(Crew(amy).GetProperty("leading").GetBoolean(), "whoever's code it was leads");
        Assert.That(Crew(ben).GetProperty("code").GetString(), Is.EqualTo(code), "and it's the crew's now");
        amy.Need("POST", "/crew/color", new { color = 3 });
        Assert.That(Street(ben).GetProperty("crewColor").GetInt32(), Is.EqualTo(3));
        ben.Need("POST", "/crew/leave");
        Assert.That(amy.Need("GET", "/crew").GetProperty("code").GetString(), Is.Not.EqualTo(code), "a crew that's over can't be joined");
        Assert.That(ben.Ask("POST", "/crew/join", new { code }).status, Is.EqualTo(400));
    }

    [TestCase("The Night Owls", false), TestCase("Scunthorpe Therapists", false), TestCase("Niger Delta", false), TestCase("Cockatoo Dickens", false), TestCase("No Step On Snek", false)]
    [TestCase("shit kickers", true), TestCase("F.U.C.K the cops", true), TestCase("f u c k", true), TestCase("5h1t", true), TestCase("Fuuuuck", true), TestCase("The Nazis", true)]
    public void CrewNamesAreFiltered(string name, bool bad) => Assert.That(WhileYouWereOut.Server.BadWords.In(name), Is.EqualTo(bad));

    [Test]
    public void OnThisPcTheGameCanCrewUpWithTheNearestPlayerForTesting()
    {
        using var server = new TestServer();
        server.Join("Boss");
        var (amy, ben) = (server.Join("Amy"), server.Join("Ben"));
        Assert.That(amy.Ask("POST", "/admin/crew/nearest").status, Is.EqualTo(400), "nobody's out yet");
        Street(amy);
        Street(ben);
        amy.Need("POST", "/admin/crew/nearest");
        var crew = Crew(ben);
        Assert.That(crew.GetProperty("members").GetArrayLength(), Is.EqualTo(2));
        Assert.That(Crew(amy).GetProperty("leading").GetBoolean(), "whoever pressed the key leads");
    }

    [Test]
    public void FormingACrewByInviteAndCodeUpToFourWithTheLeaderInCharge()
    {
        using var server = new TestServer();
        var boss = server.Join("Boss"); // the first one in runs the server, and sees everybody's name
        var amy = server.Join("Amy");
        var ben = server.Join("Ben");
        var cal = server.Join("Cal");
        var dee = server.Join("Dee");
        foreach (var p in new[] { boss, amy, ben, cal, dee }) Street(p);

        // Walking up to somebody and asking.
        amy.Need("POST", "/crew/invite", new { key = KeyOf(boss, "Ben") });
        var invite = Street(ben).GetProperty("invite");
        Assert.That(invite.GetProperty("from").GetString(), Is.EqualTo("Amy"));
        Assert.That(invite.GetProperty("seconds").GetInt32(), Is.InRange(55, 60), "a minute to answer");
        Assert.That(Crew(amy).ValueKind, Is.EqualTo(JsonValueKind.Null), "asking isn't a crew yet");
        ben.Need("POST", "/crew/answer", new { yes = true });

        var crew = Crew(amy);
        Assert.That(crew.GetProperty("name").GetString(), Is.EqualTo("Amy's crew"));
        Assert.That(crew.GetProperty("leading").GetBoolean(), Is.True, "whoever asked leads");
        Assert.That(crew.GetProperty("members").EnumerateArray().Select(m => m.GetProperty("name").GetString()), Is.EqualTo(new[] { "Amy", "Ben" }));
        Assert.That(Crew(ben).GetProperty("leading").GetBoolean(), Is.False);

        // Crewmates know each other by name, and where each other are, without running the server.
        var benSees = Street(ben);
        Assert.That(benSees.GetProperty("crew").EnumerateArray().Single().GetProperty("name").GetString(), Is.EqualTo("Amy"));
        var amyOnStreet = benSees.GetProperty("others").EnumerateArray().Single(o => o.GetProperty("mate").GetBoolean());
        Assert.That(amyOnStreet.GetProperty("name").GetString(), Is.EqualTo("Amy"));
        Assert.That(benSees.GetProperty("others").EnumerateArray().Where(o => !o.GetProperty("mate").GetBoolean()).Select(o => o.GetProperty("name").ValueKind),
            Is.All.EqualTo(JsonValueKind.Null), "strangers stay strangers");

        // One invite out at a time, so nobody can pester the whole street.
        amy.Need("POST", "/crew/invite", new { key = KeyOf(boss, "Cal") });
        amy.Need("POST", "/crew/invite", new { key = KeyOf(boss, "Dee") });
        Assert.That(Street(cal).GetProperty("invite").ValueKind, Is.EqualTo(JsonValueKind.Null), "asking Dee took back asking Cal");
        Assert.That(cal.Ask("POST", "/crew/answer", new { yes = true }).status, Is.EqualTo(400));
        dee.Need("POST", "/crew/answer", new { yes = false });
        Assert.That(Crew(dee).ValueKind, Is.EqualTo(JsonValueKind.Null), "no means no");

        // Nobody poaches somebody else's crewmate.
        Assert.That(cal.Ask("POST", "/crew/invite", new { key = KeyOf(boss, "Ben") }).status, Is.EqualTo(400));
        Assert.That(amy.Ask("POST", "/crew/invite", new { key = KeyOf(boss, "Amy") }).status, Is.EqualTo(400), "not yourself");

        // A friend who isn't nearby gets the code, on Discord or wherever.
        string code = crew.GetProperty("code").GetString();
        Assert.That(code, Has.Length.EqualTo(6));
        Assert.That(cal.Ask("POST", "/crew/join", new { code = "NOPE00" }).status, Is.EqualTo(400));
        cal.Need("POST", "/crew/join", new { code = code.ToLowerInvariant() });
        dee.Need("POST", "/crew/join", new { code });
        Assert.That(Crew(amy).GetProperty("members").GetArrayLength(), Is.EqualTo(4));
        Assert.That(boss.Ask("POST", "/crew/join", new { code }).text, Does.Contain("full"), "four at most");
        int bossKey = Street(amy).GetProperty("others").EnumerateArray().Single(o => !o.GetProperty("mate").GetBoolean()).GetProperty("key").GetInt32(); // everybody else is in the crew
        Assert.That(amy.Ask("POST", "/crew/invite", new { key = bossKey }).text, Does.Contain("full"));

        // Only the leader names it, colors it, and kicks.
        Assert.That(ben.Ask("POST", "/crew/name", new { name = "Ben's Boys" }).status, Is.EqualTo(400));
        amy.Need("POST", "/crew/name", new { name = "  The   Night Owls " });
        Assert.That(Crew(dee).GetProperty("name").GetString(), Is.EqualTo("The Night Owls"));
        Assert.That(amy.Ask("POST", "/crew/color", new { color = 8 }).status, Is.EqualTo(400), "eight colors, 0 to 7");
        amy.Need("POST", "/crew/color", new { color = 5 });
        Assert.That(Crew(ben).GetProperty("color").GetInt32(), Is.EqualTo(5));
        Assert.That(ben.Ask("POST", "/crew/kick", new { slot = 3 }).status, Is.EqualTo(400));
        Assert.That(amy.Ask("POST", "/crew/kick", new { slot = 0 }).status, Is.EqualTo(400), "the leader leaves, and doesn't kick themselves");
        Assert.That(amy.Ask("POST", "/crew/kick", new { slot = 3, name = "Cal" }).status, Is.EqualTo(400), "that's where Cal was, and it's Dee now");
        amy.Need("POST", "/crew/kick", new { slot = 3, name = "Dee" });
        Assert.That(Crew(dee).ValueKind, Is.EqualTo(JsonValueKind.Null));

        // The leader leaving hands it to whoever joined next.
        amy.Need("POST", "/crew/leave");
        Assert.That(Crew(amy).ValueKind, Is.EqualTo(JsonValueKind.Null));
        crew = Crew(ben);
        Assert.That(crew.GetProperty("leading").GetBoolean(), Is.True);
        Assert.That(crew.GetProperty("members").EnumerateArray().Select(m => m.GetProperty("name").GetString()), Is.EqualTo(new[] { "Ben", "Cal" }));

        // A restart doesn't break it up.
        server.Stop();
        server.Start();
        crew = Crew(cal);
        Assert.That(crew.GetProperty("name").GetString(), Is.EqualTo("The Night Owls"));
        Assert.That(crew.GetProperty("members").EnumerateArray().Select(m => m.GetProperty("name").GetString()), Is.EqualTo(new[] { "Ben", "Cal" }));
        Assert.That(server.Said, Does.Contain("back from before the restart"));

        // A crew of one is no crew.
        cal.Need("POST", "/crew/leave");
        Assert.That(Crew(ben).ValueKind, Is.EqualTo(JsonValueKind.Null));
    }

    static JsonElement[] Cards(Player p) => p.Need("GET", "/crew/board").GetProperty("cards").EnumerateArray().ToArray();
    static int CardOf(Player looking, string name) => Cards(looking).Single(c => c.GetProperty("name").GetString() == name).GetProperty("card").GetInt32();

    [Test]
    public void SomebodyOnTheBoardGetsInvitedAndComesOffItWhenTheyCrewUp()
    {
        using var server = new TestServer();
        var (amy, ben, cal) = (server.Join("Amy"), server.Join("Ben"), server.Join("Cal"));
        foreach (var p in new[] { amy, ben, cal }) Street(p);
        Assert.That(Cards(amy), Is.Empty);
        ben.Need("POST", "/crew/board", new { up = true });
        ben.Need("POST", "/crew/board", new { up = true }); // twice is still one card
        Assert.That(Cards(amy).Single().GetProperty("jobs").GetInt32(), Is.EqualTo(0));
        server.Sql("INSERT INTO records VALUES ($0, 7, 5, 2)", ben.Id);

        var card = Cards(amy).Single();
        Assert.That((card.GetProperty("name").GetString(), card.GetProperty("jobs").GetInt32(), card.GetProperty("busted").GetInt32()), Is.EqualTo(("Ben", 7, 2)));
        Assert.That(card.GetProperty("outfit").GetString(), Is.Not.Empty);
        Assert.That(card.GetProperty("crew").ValueKind, Is.EqualTo(JsonValueKind.Null), "nobody's crew, only them");
        Assert.That(Cards(ben).Single().GetProperty("mine").GetBoolean());
        Assert.That(ben.Ask("POST", "/crew/ask", new { card = CardOf(ben, "Ben") }).text, Does.Contain("your own"));
        Assert.That(amy.Ask("POST", "/crew/ask", new { card = 99 }).text, Does.Contain("gone"));

        amy.Need("POST", "/crew/ask", new { card = CardOf(amy, "Ben") });
        Assert.That(Cards(amy).Single().GetProperty("asked").GetBoolean());
        Assert.That(cal.Ask("POST", "/crew/ask", new { card = CardOf(cal, "Ben") }).text, Does.Contain("Somebody else"));
        var invite = Street(ben).GetProperty("invite");
        Assert.That((invite.GetProperty("from").GetString(), invite.GetProperty("joining").GetBoolean()), Is.EqualTo(("Amy", false)));
        ben.Need("POST", "/crew/answer", new { yes = true });
        Assert.That(Crew(amy).GetProperty("leading").GetBoolean(), "whoever asked leads");
        Assert.That(Cards(cal), Is.Empty, "Ben has a crew now");

        cal.Need("POST", "/crew/board", new { up = true });
        cal.Need("POST", "/crew/board", new { up = false });
        Assert.That(Cards(amy), Is.Empty, "you can take your own down");
    }

    [Test]
    public void ACrewOnTheBoardIsAskedAndTheLeaderDecidesWhoGetsIn()
    {
        using var server = new TestServer();
        var (amy, ben, cal, dee) = (server.Join("Amy"), server.Join("Ben"), server.Join("Cal"), server.Join("Dee"));
        foreach (var p in new[] { amy, ben, cal, dee }) Street(p);
        amy.Need("POST", "/crew/board", new { up = true });
        ben.Need("POST", "/crew/join", new { code = amy.Need("GET", "/crew").GetProperty("code").GetString() });
        Assert.That(Cards(cal), Is.Empty, "Amy was posted as somebody alone, and isn't now");
        Assert.That(ben.Ask("POST", "/crew/board", new { up = true }).text, Does.Contain("leader"));
        amy.Need("POST", "/crew/board", new { up = true });
        Assert.That(Cards(ben), Is.Empty, "it's his own crew");

        var card = Cards(cal).Single();
        Assert.That((card.GetProperty("crew").GetString(), card.GetProperty("members").GetInt32(), card.GetProperty("most").GetInt32()), Is.EqualTo(("Amy's crew", 2, 4)));
        cal.Need("POST", "/crew/ask", new { card = CardOf(cal, "Amy") });
        Assert.That(Crew(cal).ValueKind, Is.EqualTo(JsonValueKind.Null), "asking isn't joining");
        var asks = Street(amy).GetProperty("invite");
        Assert.That((asks.GetProperty("from").GetString(), asks.GetProperty("joining").GetBoolean()), Is.EqualTo(("Cal", true)));
        amy.Need("POST", "/crew/answer", new { yes = false });
        Assert.That(Crew(cal).ValueKind, Is.EqualTo(JsonValueKind.Null), "no means no");

        Assert.That(cal.Ask("POST", "/crew/ask", new { card = CardOf(cal, "Amy") }).text, Does.Contain("said no"));
        Thread.Sleep(15500);
        foreach (var p in new[] { amy, ben, cal, dee }) Street(p);
        cal.Need("POST", "/crew/ask", new { card = CardOf(cal, "Amy") });
        amy.Need("POST", "/crew/answer", new { yes = true });
        Assert.That(Crew(cal).GetProperty("members").EnumerateArray().Select(m => m.GetProperty("name").GetString()), Is.EqualTo(new[] { "Amy", "Ben", "Cal" }));
        Assert.That(Crew(amy).GetProperty("leading").GetBoolean(), "still hers");
        Assert.That(Cards(dee).Single().GetProperty("members").GetInt32(), Is.EqualTo(3), "still looking");
        dee.Need("POST", "/crew/ask", new { card = CardOf(dee, "Amy") });
        amy.Need("POST", "/crew/answer", new { yes = true });
        Assert.That(server.Join("Eli").Need("GET", "/crew/board").GetProperty("cards").GetArrayLength(), Is.EqualTo(0), "full, so it's down");
        Assert.That(amy.Ask("POST", "/crew/board", new { up = true }).text, Does.Contain("full"));
    }

    [Test]
    public void AYesFromAJobWaitsUntilTheyreOutAndCanBeTakenBack()
    {
        using var server = new TestServer();
        var (amy, ben, owner) = (server.Join("Amy"), server.Join("Ben"), server.Join("Owner"));
        foreach (var p in new[] { amy, ben, owner }) Street(p);
        owner.MoveIn(HouseFile.Write(DemoHouse.Create()));
        ben.Need("POST", "/crew/board", new { up = true });
        var body = ben.Rob(owner);
        amy.Need("POST", "/crew/ask", new { card = CardOf(amy, "Ben") });
        Assert.That(ben.Need("GET", "/crew").GetProperty("invite").GetProperty("from").GetString(), Is.EqualTo("Amy"), "it reaches him in there");

        ben.Need("POST", "/crew/answer", new { yes = true });
        Assert.That(Crew(ben).ValueKind, Is.EqualTo(JsonValueKind.Null), "not while he's on a job of his own");
        Assert.That(ben.Need("GET", "/crew").GetProperty("yes").GetString(), Is.EqualTo("Amy"));
        Assert.That(amy.Need("GET", "/crew").GetProperty("soon").GetString(), Is.EqualTo("Ben"), "she's told he said yes");

        ben.Need("POST", "/crew/answer", new { yes = false });
        Assert.That(ben.Need("GET", "/crew").GetProperty("yes").ValueKind, Is.EqualTo(JsonValueKind.Null), "he can take it back");
        amy.Need("POST", "/crew/ask", new { card = CardOf(amy, "Ben") });
        ben.Need("POST", "/crew/answer", new { yes = true });

        body.Send("move 0.1 7 0 -4.5 0 0 0");
        Assert.That(body.Send("drive"), Has.Some.StartsWith("over"));
        for (int i = 0; i < 20 && Crew(amy).ValueKind == JsonValueKind.Null; i++) Thread.Sleep(300);
        Assert.That(Crew(amy).GetProperty("members").EnumerateArray().Select(m => m.GetProperty("name").GetString()), Is.EqualTo(new[] { "Amy", "Ben" }));
        Assert.That(ben.Need("GET", "/crew").GetProperty("yes").ValueKind, Is.EqualTo(JsonValueKind.Null));
    }

    [Test]
    public void SomebodyWhosDoneThreeJobsAloneIsToldAboutTheBoardUnlessTheyveFoundIt()
    {
        using var server = new TestServer();
        var (amy, ben) = (server.Join("Amy"), server.Join("Ben"));
        static bool Loner(Player p) => Street(p).GetProperty("loner").GetBoolean();
        Assert.That(Loner(ben), Is.False, "nobody is to begin with");
        server.Stop(); // it keeps count itself while it's up
        server.Sql("INSERT INTO records VALUES ($0, 5, 2, 0)", amy.Id);
        server.Sql("INSERT INTO records VALUES ($0, 3, 3, 1)", ben.Id);
        server.Start();
        Street(ben);
        Assert.That((Loner(amy), Loner(ben)), Is.EqualTo((false, true)), "only the ones done alone count");

        ben.Need("POST", "/crew/board", new { up = true });
        Assert.That(Loner(ben), Is.False, "he's found it");
        ben.Need("POST", "/crew/board", new { up = false });
        Assert.That(Loner(ben));
        ben.Need("POST", "/crew/join", new { code = amy.Need("GET", "/crew").GetProperty("code").GetString() });
        Assert.That(Loner(ben), Is.False, "he's got a crew");
    }

    [Test]
    public void APingIsSeenByTheCrewAndNobodyElse()
    {
        using var server = new TestServer();
        var (amy, ben, cal) = (server.Join("Amy"), server.Join("Ben"), server.Join("Cal"));
        static (string?, int, bool)[] Pings(Player p) => [.. Street(p).GetProperty("pings").EnumerateArray().Select(g => (g.GetProperty("name").GetString(), g.GetProperty("lot").GetInt32(), g.GetProperty("mine").GetBoolean()))];
        Assert.That(amy.Ask("POST", "/crew/ping", new { lot = 5 }).status, Is.EqualTo(400), "there's nobody to tell");
        ben.Need("POST", "/crew/join", new { code = amy.Need("GET", "/crew").GetProperty("code").GetString() });

        amy.Need("POST", "/crew/ping", new { lot = 5 });
        Assert.That(Pings(amy), Is.EqualTo(new[] { ("Amy", 5, true) }));
        Assert.That(Pings(ben), Is.EqualTo(new[] { ("Amy", 5, false) }));
        Assert.That(Pings(cal), Is.Empty);
        Assert.That(amy.Ask("POST", "/crew/ping", new { lot = -1 }).status, Is.EqualTo(400));

        amy.Need("POST", "/crew/ping", new { lot = 7 });
        ben.Need("POST", "/crew/ping", new { lot = 5 });
        Assert.That(Pings(ben), Is.EquivalentTo(new[] { ("Amy", 7, false), ("Ben", 5, true) }), "one each, and the newest");
        ben.Need("POST", "/crew/ping", new { lot = 5 });
        Assert.That(Pings(amy), Is.EqualTo(new[] { ("Amy", 7, true) }), "pointing at it again takes it down");

        amy.Need("POST", "/crew/leave");
        Assert.That(Pings(ben), Is.Empty);
        Assert.That(Pings(amy), Is.Empty);
    }

    [Test]
    public void CrewmatesHousesAreOffLimitsUntilSomebodyLeaves()
    {
        using var server = new TestServer();
        var boss = server.Join("Boss");
        var amy = server.Join("Amy");
        var ben = server.Join("Ben");
        foreach (var p in new[] { boss, amy, ben }) Street(p);
        ben.MoveIn(HouseFile.Write(DemoHouse.Create()));
        amy.Need("POST", "/crew/invite", new { key = KeyOf(boss, "Ben") });
        ben.Need("POST", "/crew/answer", new { yes = true });

        var (status, text) = amy.Ask("POST", $"/street/{ben.Lot}/rob");
        Assert.That((status, text), Is.EqualTo((400, "\"That's a crewmate's house.\"")));

        amy.Need("POST", "/crew/leave");
        amy.Rob(ben); // fair game again
    }

    [Test]
    public void TheCrewsPhotosOfAHouseCountTogetherEachThingOnce()
    {
        using var server = new TestServer();
        var boss = server.Join("Boss");
        var amy = server.Join("Amy");
        var ben = server.Join("Ben");
        var owner = server.Join("Owner");
        foreach (var p in new[] { boss, amy, ben, owner }) Street(p);
        var house = DemoHouse.Create();
        owner.MoveIn(HouseFile.Write(house));
        var things = new Casing(house).Subjects.Select(t => t.Id).ToList();
        void Cased(Player who, int count)
        {
            foreach (string thing in things.Take(count)) server.Sql("INSERT INTO cased VALUES ($0, $1, $2)", who.Id, owner.Lot, thing);
        }
        Cased(amy, 2); // the first two things
        Cased(ben, 3); // the same two, and one more
        amy.Need("POST", "/crew/invite", new { key = KeyOf(boss, "Ben") });
        ben.Need("POST", "/crew/answer", new { yes = true });

        var job = amy.Need("POST", $"/street/{owner.Lot}/rob");
        Assert.That(job.GetProperty("cased").GetInt32(), Is.EqualTo(3 * Casing.SecondsEach), "the crew's photos together, each thing once");
    }
}
