using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Phone calls, payphones, and 911 (docs/plan-phones.md).</summary>
public sealed class PhoneTests
{
    static string With(string phone) => ServerTests.House.TrimEnd('\n') + $"\nitem {phone} 9.4 1.4 8.2 0\n";
    internal static readonly string House = With("phone_wall");

    internal static void Home(Player p)
    {
        p.IsAt("home");
        p.Need("POST", "/home", new { home = true });
    }

    static (TestServer server, Player one, Player two) TwoAtHome(string phone = "phone_wall", params string[] more)
    {
        var server = new TestServer(null, more);
        server.Join("Runs it");
        var (one, two) = (server.Join("Caller"), server.Join("Called"));
        one.MoveIn(House);
        two.MoveIn(With(phone));
        Home(one);
        Home(two);
        return (server, one, two);
    }

    internal static JsonElement Phone(Player p, string how = "home", float along = 0, float left = 0) =>
        p.Need("POST", "/street/here", new { how, time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = along, y = 0, z = left, yaw = 0, pitch = 0, flags = 0, vanX = 0, vanZ = 0, vanYaw = 0 }).GetProperty("phone");

    internal static string Dial(Player p, int to) => p.Need("POST", "/phone/call", new { to }).GetProperty("state").GetString();
    internal static List<string> Said(JsonElement phone) => [.. phone.GetProperty("call").GetProperty("said").EnumerateArray().Select(s => s.GetProperty("what").GetString())];
    static string State(JsonElement phone) => phone.ValueKind == JsonValueKind.Null || phone.GetProperty("call").ValueKind == JsonValueKind.Null ? "none" : phone.GetProperty("call").GetProperty("state").GetString();
    static int[] Rings(JsonElement phone) => phone.ValueKind == JsonValueKind.Null ? [] : [.. phone.GetProperty("rings").EnumerateArray().Select(r => r.GetInt32())];

    static JsonElement Wait(Func<JsonElement> look, Func<JsonElement, bool> until, float seconds, string why)
    {
        for (var end = DateTime.UtcNow.AddSeconds(seconds); DateTime.UtcNow < end; Thread.Sleep(200))
            if (look() is var now && until(now)) return now;
        Assert.Fail(why);
        return default;
    }

    [Test]
    public void EveryNumberIsDifferent()
    {
        var numbers = Enumerable.Range(0, 5000).Append(Phones.Booth).Append(Phones.TheMan).Append(Phones.Bank).Append(Phones.Work).Append(Phones.Police).Select(Phones.NumberOf).ToList();
        Assert.That(numbers, Is.Unique);
        Assert.That(Phones.Lines.Select(l => l.id), Is.Unique);
        Assert.That(Phones.AddressOf(1), Is.EqualTo("102 Larceny Lane"));
        Assert.That(Phones.AddressOf(0, 420), Is.EqualTo("420 Larceny Lane"));
    }

    [Test]
    public void AnybodyNearbySeesThePhoneInYourHand()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (one, two) = (server.Join("One"), server.Join("Two"));
        var corner = Road.Lot(one.Lot).at;
        float along = Road.From(corner.X, corner.Y).along;
        JsonElement Here(Player p, string how, bool phone) =>
            p.Need("POST", "/street/here", new { how, time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = along, y = 0, z = 0, yaw = 0, pitch = 0, flags = 0, vanX = along, vanZ = 0, vanYaw = 0, phone });
        bool Seen() => Here(one, "foot", false).GetProperty("others").EnumerateArray().Single().GetProperty("phone").GetBoolean();
        Here(two, "foot", true);
        Assert.That(Seen(), Is.True);
        Here(two, "foot", false);
        Assert.That(Seen(), Is.False, "they've put it down");
        Here(two, "van", true);
        Assert.That(Seen(), Is.False, "nobody's got a phone in their van");
    }

    [Test]
    public void EverybodyInTheHouseIsToldWhosOnThePhone()
    {
        var first = new Referee(HouseFile.Read(ServerTests.House), false, 2, "", 600);
        var at = first.Job.House.Start;
        var other = first.Job.Robbers[new Referee(first, "", at, 0).Robber];
        string move = FormattableString.Invariant($"move 0.1 {at.X} {at.Y} {at.Z} 0 0 0\n");
        Assert.That(first.Hear(move, 1), Does.Not.Contain("phone "));
        other.OnPhone = true;
        Assert.That(first.Hear(move, 1), Does.Contain("phone 1 1\n"));
        Assert.That(first.Hear(move, 1), Does.Not.Contain("phone "), "once is enough");
        other.OnPhone = false;
        Assert.That(first.Hear(move, 1), Does.Contain("phone 1 0\n"));
    }

    [Test]
    public void EverythingSaidOnACallHasWords()
    {
        foreach (var (id, line) in Phones.Lines) Assert.That(Phones.Words(id), Is.EqualTo(line));
        foreach (string what in new[] { "resident_hello", "resident_who", "resident_night", "resident_not_interested", "resident_cops", "clerk_open", "clerk_buy", "911_what", "911_coming", "dropped" })
        {
            Assert.That(Phones.Words(what), Is.Not.Null.And.Not.Empty, what);
            Assert.That(Phones.IsLine(what), Is.False, "a player could say " + what);
        }
        Assert.That(Phones.Words("nonsense"), Is.Null);
        var purse = new Purse { Vault = 1200, Bank = 34 };
        Assert.That(purse.CashText, Is.EqualTo("$1,234"));
        Assert.That(purse.PayCoin(Phones.Coin), Is.True);
        Assert.That(purse.CashText, Is.EqualTo("$1,233.75"));
    }

    [Test]
    public void EveryHouseOfOursHasAPhoneInsideOnAWall()
    {
        for (int lot = 0; lot < 80; lot++)
        {
            if (Business.On(lot) != null) continue;
            var house = StandIns.For(lot);
            var phone = house.Loot.SingleOrDefault(l => Catalog.IsPhone(l.Id));
            Assert.That(phone, Is.Not.Null, $"lot {lot}");
            Assert.That(house.IsInside(phone.Position), $"lot {lot}'s is outside");
            Assert.That(HouseFile.Read(HouseFile.Write(house)).Loot.Count(l => Catalog.IsPhone(l.Id)), Is.EqualTo(1));
        }
    }

    [Test]
    public void AQuarterBreaksADollar()
    {
        var purse = new Purse { Vault = 1, Bank = 1 };
        var left = new List<(int, int)>();
        while (purse.PayCoin(Phones.Coin)) left.Add((purse.Cash, purse.Change));
        Assert.That(left, Is.EqualTo(new[] { (1, 75), (1, 50), (1, 25), (1, 0), (0, 75), (0, 50), (0, 25), (0, 0) }), "two dollars is eight calls");
    }

    [Test]
    public void NineOneOneBeatsTheAlarmAndCuttingThePowerDoesntStopIt()
    {
        var job = new BreakIn(HouseFile.Read(ServerTests.House)) { StartHour = 12, PoliceTake = 100 };
        job.HearAlarm(0, 100);
        job.OtherCalled(Phones.EmergencyTakes);
        Assert.That(job.PoliceAt, Is.EqualTo(job.Time + 60).Within(0.01f));
        Assert.That(job.HasCalled);
        job.OtherCalled(1);
        Assert.That(job.PoliceAt, Is.EqualTo(job.Time + 60).Within(0.01f), "calling twice doesn't slow them down");
    }

    [Test]
    public void CallingAHouseRingsItAndTheTwoOfYouCanCrewUp()
    {
        var (server, one, two) = TwoAtHome("phone_rotary_gold");
        using var _ = server;
        var book = one.Need("GET", "/phone/book").GetProperty("listings").EnumerateArray().ToList();
        Assert.That(book.Select(l => l.GetProperty("to").GetInt32()), Is.Unique.And.Contains(two.Lot).And.Contains(Phones.Booth).And.Contains(Phones.Police));
        Assert.That(book.Select(l => l.GetProperty("name").GetString()), Has.None.Contains("Called").And.None.Contains("Caller"), "no names");

        Assert.That(Dial(one, two.Lot), Is.EqualTo("ringing"));
        var there = Phone(two);
        Assert.That(Rings(there), Is.EqualTo(new[] { two.Lot }));
        Assert.That(State(there), Is.EqualTo("none"), "it's only a phone ringing, and nothing says who it is");
        Assert.That(one.Ask("POST", "/phone/answer", new { to = two.Lot }).status, Is.EqualTo(400), "nobody answers a phone in somebody else's house from home");
        Assert.That(one.Ask("POST", "/phone/say", new { what = "call_job" }).status, Is.EqualTo(400), "nobody's picked up");
        two.Need("POST", "/phone/answer", new { to = two.Lot });
        one.Need("POST", "/phone/say", new { what = "call_job" });
        Assert.That(one.Ask("POST", "/phone/say", new { what = "call_van" }).status, Is.EqualTo(400), "not all at once");
        Assert.That(two.Ask("POST", "/phone/say", new { what = "anything they like" }).status, Is.EqualTo(400));
        there = Phone(two);
        Assert.That((State(there), Said(there)), Is.EqualTo(("talking", new List<string> { "call_job" })));
        Assert.That(there.GetProperty("rings").GetArrayLength(), Is.Zero);
        Assert.That(there.ToString(), Does.Not.Contain("Caller").And.Not.Contain($"\"to\":{one.Lot}"));

        one.Need("POST", "/phone/invite");
        two.Need("POST", "/crew/answer", new { yes = true });
        Assert.That(two.Need("GET", "/crew").GetProperty("crew").GetProperty("members").GetArrayLength(), Is.EqualTo(2));
        two.Need("POST", "/phone/hangup");
        Assert.That(State(Phone(one)), Is.EqualTo("over"));
        Assert.That(Dial(one, two.Lot), Is.EqualTo("ringing"), "they picked up, so there's no waiting");
        Assert.That(Dial(two, one.Lot), Is.EqualTo("busy"));
    }

    [Test]
    public void AskingSomebodyWithACrewIsAskingToJoinIt()
    {
        var (server, one, two) = TwoAtHome();
        using var _ = server;
        var third = server.Join("Third");
        third.IsAt("foot");
        third.Need("POST", "/crew/join", new { code = two.Need("GET", "/crew").GetProperty("code").GetString() });
        Dial(one, two.Lot);
        two.Need("POST", "/phone/answer", new { to = two.Lot });
        one.Need("POST", "/phone/invite");
        Assert.That(two.Need("GET", "/crew").GetProperty("invite").GetProperty("joining").GetBoolean());
        two.Need("POST", "/crew/answer", new { yes = true });
        Assert.That(one.Need("GET", "/crew").GetProperty("crew").GetProperty("members").GetArrayLength(), Is.EqualTo(3));
    }

    [Test]
    public void NobodyCanKeepRingingAndADeadPhoneDoesntRing()
    {
        var (server, one, two) = TwoAtHome();
        using var _ = server;
        Dial(one, two.Lot);
        one.Need("POST", "/phone/hangup");
        Assert.That(one.Ask("POST", "/phone/call", new { to = two.Lot }).text, Does.Contain("Give it a minute"));
        Assert.That(Rings(Phone(two)), Is.Empty);
        Assert.That(Dial(two, one.Lot), Is.EqualTo("ringing"), "it's only the one who gave up who has to wait");
        two.Need("POST", "/phone/hangup");
        two.MoveIn(ServerTests.House); // sold it
        var third = server.Join("Third");
        third.MoveIn(House);
        Home(third);
        Assert.That(Dial(third, two.Lot), Is.EqualTo("dead"));
        Assert.That(two.Ask("POST", "/phone/call", new { to = one.Lot }).status, Is.EqualTo(400), "and it doesn't call out");
        third.Need("POST", "/home", new { home = false });
        Phone(third, "foot", 60);
        Assert.That(third.Ask("POST", "/phone/call", new { to = one.Lot }).status, Is.EqualTo(400), "nor does thin air");
    }

    [Test]
    public void ThePayphoneTakesAQuarterOnceSomebodyPicksUp()
    {
        var (server, one, two) = TwoAtHome();
        using var _ = server;
        one.Need("POST", "/home", new { home = false });
        JsonElement AtBooth() => Phone(one, "foot", Phones.BoothAt.X, Phones.BoothAt.Y);
        (int cash, int change) Has()
        {
            var money = one.Need("GET", "/money");
            return (money.GetProperty("vault").GetInt32() + money.GetProperty("bank").GetInt32(), money.GetProperty("change").GetInt32());
        }
        AtBooth();
        int had = Has().cash;
        Assert.That(Dial(one, two.Lot), Is.EqualTo("ringing"));
        Assert.That(Has(), Is.EqualTo((had, 0)), "it's theirs until somebody answers");
        two.Need("POST", "/phone/answer", new { to = two.Lot });
        Assert.That(Has(), Is.EqualTo((had - 1, 75)));
        two.Need("POST", "/phone/hangup");
        Assert.That(Dial(two, Phones.Booth), Is.EqualTo("ringing"));
        Assert.That(Rings(AtBooth()), Is.EqualTo(new[] { Phones.Booth }));
        one.Need("POST", "/phone/answer", new { to = Phones.Booth });
        Assert.That(Has(), Is.EqualTo((had - 1, 75)), "answering's free");
        Assert.That(one.Ask("POST", "/phone/call", new { to = Phones.Police }).status, Is.EqualTo(400));
        two.Need("POST", "/phone/hangup");
        Assert.That(one.Ask("POST", "/phone/call", new { to = Phones.Police }).text, Does.Contain("your own home"));
        server.Sql("UPDATE money SET vault = 0, bank = 0, change = 0 WHERE account = $0", one.Id);
        Assert.That(one.Ask("POST", "/phone/call", new { to = two.Lot }).text, Does.Contain("quarter"));
    }

    [Test]
    public void SomebodyWhoDropsThePhoneLeavesTheLineOpenForAMoment()
    {
        var (server, one, two) = TwoAtHome();
        using var _ = server;
        Dial(one, two.Lot);
        two.Need("POST", "/phone/answer", new { to = two.Lot });
        two.Need("POST", "/home", new { home = false });
        var phone = Phone(one);
        Assert.That((State(phone), Said(phone).Last()), Is.EqualTo(("talking", "dropped")));
        Assert.That(one.Ask("POST", "/phone/invite").status, Is.EqualTo(400));
        phone = Wait(() => Phone(one), p => State(p) == "over", 8, "the line never went dead");
        Assert.That(phone.GetProperty("call").GetProperty("why").GetString(), Is.EqualTo("dead"));
    }

    [Test]
    public void ABurglarCanAnswerYourPhone()
    {
        var (server, one, two) = TwoAtHome();
        using var _ = server;
        two.Need("POST", "/home", new { home = false });
        two.IsAt("foot");
        var burglar = server.Join("Burglar");
        burglar.Rob(two).Send("move 0.1 7 0 -4.5 0 0 0");
        Assert.That(Dial(one, two.Lot), Is.EqualTo("ringing"));
        Assert.That(Rings(Phone(burglar, "in")), Is.EqualTo(new[] { two.Lot }));
        burglar.Need("POST", "/phone/answer", new { to = two.Lot });
        burglar.Need("POST", "/phone/say", new { what = "call_wrong" });
        Assert.That(Said(Phone(one)), Is.EqualTo(new[] { "call_wrong" }));
    }

    [Test]
    public void TheDogBarksAtItAndNobodysToldWhereItIs()
    {
        var server = new TestServer(null);
        using var _ = server;
        server.Join("Runs it");
        var (one, two) = (server.Join("Caller"), server.Join("Called"));
        one.MoveIn(House);
        two.MoveIn(House + $"item {Dogs.House} 1.5 0 1.5 0\ndog dog_terrier_white Secret\n");
        Home(one);
        Home(two);
        Assert.That(Dial(one, two.Lot), Is.EqualTo("ringing"));
        string dogs = Phone(two).GetProperty("dogs").ToString();
        Assert.That(dogs.Replace(" ", ""), Is.EqualTo($"[{{\"place\":{two.Lot},\"coat\":\"dog_terrier_white\"}}]"));
        one.Need("POST", "/phone/hangup");
        Assert.That(Dial(two, one.Lot), Is.EqualTo("ringing"));
        Assert.That(Phone(one).GetProperty("dogs").GetArrayLength(), Is.Zero, "there isn't one here");
        two.Need("POST", "/phone/hangup");

        // On a job, whoever's in there hears it from the dog itself.
        two.Need("POST", "/home", new { home = false });
        two.IsAt("foot");
        var burglar = server.Join("Burglar");
        var job = burglar.Rob(two);
        job.Send("move 0.1 7 0 -4.5 0 0 0");
        var third = server.Join("Third");
        third.MoveIn(House);
        Home(third);
        Assert.That(Dial(third, two.Lot), Is.EqualTo("ringing"));
        Assert.That(Phone(burglar, "in").GetProperty("dogs").GetArrayLength(), Is.Zero);
        Assert.That(job.Send("move 0.1 7 0 -4.5 0 0 0"), Has.Some.StartWith($"dog {(int)BreakIn.DogMind.Bell} "));
    }

    [Test]
    public void ResidentsPickUpAndDontPutUpWithMuch()
    {
        // In the evening, on a street that's long enough for somebody to be in whatever day it is.
        const int hour = 20;
        var (server, one, _) = TwoAtHome("phone_wall", "--testHour", "20");
        using var __ = server;
        server.Sql("UPDATE houses SET lot = 90 WHERE account = $0", server.Join("Far away").Id);
        int today = (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 86400);
        var lots = one.Need("GET", "/phone/book").GetProperty("listings").EnumerateArray().Select(l => l.GetProperty("to").GetInt32())
            .Where(l => l >= 0 && Business.On(l) == null && server.Sql("SELECT 1 FROM houses WHERE lot = $0", l).Count == 0).ToList();
        int shop = Enumerable.Range(0, 200).First(l => Business.On(l)?.IsOpenAt(hour) == true);
        Assert.That(Dial(one, shop), Is.EqualTo("ringing"));
        Wait(() => Phone(one), p => State(p) == "talking" && Said(p).Contains("clerk_open"), 12, "the clerk never picked up");
        one.Need("POST", "/phone/hangup");
        int home = lots.First(l => Residents.IsHome(l, today, hour));
        Assert.That(Dial(one, home), Is.EqualTo("ringing"));
        Wait(() => Phone(one), p => State(p) == "talking" && Said(p).Contains("resident_hello"), 12, "nobody picked up");
        foreach (string answer in new[] { "resident_who", "resident_not_interested", "resident_cops" })
        {
            one.Need("POST", "/phone/say", new { what = "call_fridge" });
            Wait(() => Phone(one), p => Said(p).Contains(answer), 6, "they never said " + answer);
        }
        Wait(() => Phone(one), p => State(p) is "over" or "none", 6, "they never hung up");
    }

    [Test]
    public void CallingThePoliceForNothingCostsALot()
    {
        var (server, one, _) = TwoAtHome();
        using var __ = server;
        int Cash() => Convert.ToInt32(server.Sql("SELECT vault + bank - debt FROM money WHERE account = $0", one.Id)[0][0]);
        int had = Cash();
        one.Need("POST", "/phone/call", new { to = Phones.Police });
        Assert.That(Cash(), Is.EqualTo(had - Phones.FalseAlarm));
        Wait(() => Phone(one), p => State(p) == "talking" && Said(p).Contains("911_coming"), 8, "they never answered");
        one.Need("POST", "/phone/hangup");
        Assert.That(one.Ask("POST", "/phone/call", new { to = Phones.Police }).text, Does.Contain("not taking your calls"));
        Assert.That(Cash(), Is.EqualTo(had - Phones.FalseAlarm), "and it's only charged once");
    }

    [Test]
    public void CallingThePoliceOnARealBurglarBringsThemFast()
    {
        var (server, one, owner) = TwoAtHome();
        using var _ = server;
        owner.Need("POST", "/home", new { home = false });
        var burglar = one.Rob(owner);
        burglar.Send("move 0.1 7 0 -4.5 0 0 0");
        Assert.That(owner.Ask("POST", "/phone/call", new { to = Phones.Police }).status, Is.EqualTo(400), "not from across town");
        owner.Need("POST", "/home", new { home = true });
        owner.Need("POST", "/walkin");
        int had = Convert.ToInt32(server.Sql("SELECT vault + bank FROM money WHERE account = $0", owner.Id)[0][0]);
        owner.Need("POST", "/phone/call", new { to = Phones.Police });
        Assert.That(Convert.ToInt32(server.Sql("SELECT vault + bank FROM money WHERE account = $0", owner.Id)[0][0]), Is.EqualTo(had), "no fine");
        burglar.Send("move 0.1 7 0 -4.5 0 0 0");
        Assert.That(() => server.Said, Does.Contain("The owner called 911").After(5000, 100), "what it prints turns up a moment after what it answers");
    }
}
