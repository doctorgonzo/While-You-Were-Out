using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>The test bots (Bots/), leaving a job in the van on a server that has that on. ServerTests has one leaving the old way.</summary>
[Explicit("Needs Bots built: dotnet build Bots")]
public sealed class BotDrivesTests
{
    /// <summary>One bot in a program of its own, and everything it's said.</summary>
    sealed class TestBot : IDisposable
    {
        readonly Process _process;
        readonly StringBuilder _said = new();

        public TestBot(TestServer server, Player crewsWith, string follows)
        {
            string exe = Path.GetFullPath(Path.Combine(TestContext.CurrentContext.TestDirectory, "../../../../Bots/bin/Debug/net10.0-windows/WhileYouWereOut.Bots.exe"));
            Assume.That(File.Exists(exe), "build the bots first");
            _process = Process.Start(new ProcessStartInfo(exe) { ArgumentList = { "--headless", server.Address, crewsWith.Id.ToString(), follows }, RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false })!;
            _process.OutputDataReceived += (_, e) => { lock (_said) _said.AppendLine(e.Data); };
            _process.BeginOutputReadLine();
        }

        public string Said
        {
            get { lock (_said) return _said.ToString(); }
        }

        public void Until(string says, Action meanwhile, float longest = 40)
        {
            for (var waited = Stopwatch.StartNew(); !Said.Contains(says); meanwhile()) Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(longest), $"it never said \"{says}\"\n{Said}");
        }

        public void Dispose()
        {
            _process.StandardInput.Close();
            if (!_process.WaitForExit(5000)) _process.Kill();
            _process.Dispose();
            TestContext.Out.WriteLine(Said);
        }
    }

    static JsonElement Here(Player p, string how, Vector2 van, float yaw)
    {
        var (along, left) = Road.From(van.X, van.Y);
        return p.Need("POST", "/street/here", new { how, time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = yaw, moves = 0 });
    }

    static JsonElement BotIn(JsonElement street) => street.GetProperty("crew").EnumerateArray().Single(c => c.GetProperty("name").GetString()!.StartsWith("[bot]"));

    static void Sit(Body body)
    {
        Thread.Sleep(135);
        body.Send("sit 0.066", "sit 0.066");
    }

    /// <summary>It's wherever it was parked, which the server says at the start if that's not the usual spot.</summary>
    static void ToTheVan(Body body)
    {
        Assert.That(body.Walk(5, -4.5f) && body.Walk(5, -3.5f));
        if (body.Heard.FindLast(l => l.StartsWith("van ")) is { } said) Assert.That(body.Walk(float.Parse(said.Split(' ')[1], CultureInfo.InvariantCulture) + 1, -3.5f));
    }

    /// <summary>Straight down the road till it's over. Returns whether it is.</summary>
    static bool DriveOff(Body body)
    {
        var (x, speed) = (4f, 0f);
        for (int i = 0; i < 60; i++)
        {
            var lines = new string[2];
            for (int n = 0; n < 2; n++)
            {
                speed = Math.Min(JobVan.TopSpeed, speed + JobVan.Pull * 0.066f * 0.8f);
                x -= speed * 0.066f;
                lines[n] = FormattableString.Invariant($"roll 0.066 {x:0.####} -5.5 270");
            }
            Thread.Sleep(135);
            var said = body.Send(lines);
            if (said.Exists(l => l.StartsWith("over Escaped"))) return true;
            Assert.That(said, Has.None.StartsWith("back "));
        }
        return false;
    }

    static (TestServer server, Player owner) Town()
    {
        var server = new TestServer(null, "--driveAway", "true");
        server.Join("Runs it");
        var owner = server.Join("Owner");
        owner.MoveIn(ServerTests.House);
        return (server, owner);
    }

    /// <summary>You're standing by your van outside, with the bot there too, and then you're both in.</summary>
    static Body GoIn(TestBot bot, Player you, Player owner, Vector2 at, float yaw)
    {
        bot.Until("armed", () => Thread.Sleep(200), 20);
        for (int i = 0; i < 6; i++, Thread.Sleep(250)) Here(you, "foot", at, yaw); // it sees where you are
        var body = you.Rob(owner);
        Here(you, "in", at, yaw);
        bot.Until("went in after You", () => body.Stay(0.3f));
        return body;
    }

    [Test]
    public void ItRidesWithYouAndGetsOutWhenYouDo()
    {
        var (server, owner) = Town();
        using var _ = server;
        var you = server.Join("You");
        var (at, yaw) = Parking.Outside(owner.Lot);
        using var bot = new TestBot(server, you, "You");
        var body = GoIn(bot, you, owner, at, yaw);
        ToTheVan(body);
        Assert.That(body.Send("getin 0"), Has.None.StartsWith("back "));
        bot.Until("got in the van", () => Sit(body));
        Assert.That(DriveOff(body));
        bot.Until("done: Escaped", () => Thread.Sleep(100), 5);
        for (float x = -6; x > -30; x -= 2, Thread.Sleep(200))
        {
            var spot = Road.OutOfLot(owner.Lot, x, -5.5f);
            var it = BotIn(Here(you, "van", spot, yaw));
            if (x < -10) Assert.That(it.GetProperty("how").GetString(), Is.EqualTo("ride"), "it's still in there with you");
        }
        var parked = Road.OutOfLot(owner.Lot, -30, -5.5f);
        bot.Until("got out of the van", () => { Here(you, "foot", parked, yaw); Thread.Sleep(200); }, 5);
        Thread.Sleep(500);
        var after = BotIn(Here(you, "foot", parked, yaw));
        Assert.That(after.GetProperty("how").GetString(), Is.EqualTo("foot"));
        Assert.That(Vector2.Distance(Road.At(after.GetProperty("x").GetSingle(), after.GetProperty("z").GetSingle()), parked), Is.LessThan(6), "and with you");
        Assert.That(server.Said, Does.Not.Contain("claimed something that can't happen"));
    }

    [Test]
    public void LeftBehindItGetsAwayOnFoot()
    {
        var (server, owner) = Town();
        using var _ = server;
        var you = server.Join("You");
        var (at, yaw) = Parking.Outside(owner.Lot);
        using var bot = new TestBot(server, you, "You");
        var body = GoIn(bot, you, owner, at, yaw);
        // They both go for the front door, and whoever's second shuts it again.
        Assert.That(body.Walk(8.5f, -4.5f) && body.Walk(8.5f, 1.8f));
        for (int tries = 0; !body.Walk(9.4f, 4); tries++)
        {
            Assert.That(tries, Is.LessThan(4), "couldn't get in by the front door");
            body.Send($"door {ServerTests.FrontDoor}");
        }
        bot.Until("grabbed the jewelry", () => body.Stay(0.3f));
        ServerTests.ToTheCurb(body);
        ToTheVan(body);
        if (bot.Said.Contains("got in")) Assert.Fail("it can't have, with nobody at the wheel");
        Assert.That(body.Send("getin 0"), Has.None.StartsWith("back "));
        Assert.That(DriveOff(body));
        var gone = Road.OutOfLot(owner.Lot, -6, -5.5f);
        bot.Until("done: ", () => { Here(you, "van", gone, yaw); Thread.Sleep(200); });
        Assert.That(bot.Said, Does.Contain("on foot it is").And.Contain("done: Escaped"));
    }

    [Test]
    public void ItDrivesWhenItsTheOneWhoLeads()
    {
        var (server, owner) = Town();
        using var _ = server;
        var (boss, you) = (server.Join("Boss"), server.Join("You"));
        var (at, yaw) = Parking.Outside(owner.Lot);
        using var bot = new TestBot(server, boss, "You");
        bot.Until("armed", () => Thread.Sleep(200), 20);
        Here(you, "foot", at, yaw);
        you.Need("POST", "/crew/join", new { code = boss.Need("GET", "/crew").GetProperty("crew").GetProperty("code").GetString() });
        boss.Need("POST", "/crew/leave");
        Assert.That(BotIn(Here(you, "foot", at, yaw)).GetProperty("leads").GetBoolean(), "with the boss gone, it's the bot's crew");
        var body = GoIn(bot, you, owner, at, yaw);
        ToTheVan(body);
        Assert.That(body.Send("getin 0"), Has.Some.StartsWith("back "), "you don't drive");
        Assert.That(body.Send("getin 1"), Has.None.StartsWith("back "));
        bot.Until("got in to drive", () => Sit(body));
        for (var waited = Stopwatch.StartNew(); !body.Heard.Exists(l => l.StartsWith("over Escaped"));)
        {
            Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(15), "it never drove off\n" + bot.Said);
            Sit(body);
        }
        bot.Until("done: Escaped", () => Thread.Sleep(50), 5);

        // And on down the street from there, without a jump.
        var edge = Road.OutOfLot(owner.Lot, -HouseLayout.Yard - Parking.HalfLong, -5.5f);
        var been = new List<(string how, Vector2 van)>();
        for (int i = 0; i < 40; i++, Thread.Sleep(200))
        {
            var it = BotIn(Here(you, "foot", at, yaw));
            been.Add((it.GetProperty("how").GetString()!, Road.At(it.GetProperty("vanX").GetSingle(), it.GetProperty("vanZ").GetSingle())));
        }
        var driving = been.TakeWhile(b => b.how == "van").Select(b => b.van).ToList();
        Assert.That(driving, Has.Count.GreaterThan(10), string.Join(" ", been));
        Assert.That(Vector2.Distance(driving[0], edge), Is.LessThan(5), "from where the job left it");
        Assert.That(driving.Zip(driving.Skip(1), Vector2.Distance).Max(), Is.LessThan(5));
        Assert.That(Vector2.Distance(driving[^1], edge), Is.InRange(25, 55));
        Assert.That(been[^1].how, Is.Not.EqualTo("van"), "and then it stops");
    }
}
