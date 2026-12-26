using System.Numerics;
using Microsoft.Extensions.Configuration;
using NUnit.Framework;
using WhileYouWereOut.Rules;
using WhileYouWereOut.Server;

namespace WhileYouWereOut.Tests;

/// <summary>The neighbors know a burglar's face the next time (docs/plan-people.md, step 4).</summary>
public sealed class MemoryTests
{
    const long Day = Memories.Lasts, Me = 7, Friend = 8;
    const int Lot = 5, Across = 4, NextDoor = 7;

    // What they keep, and for how long

    [Test]
    public void ItLastsADayAndThreeForWhoeverWasRobbed()
    {
        var all = new Memories();
        Assert.That(all.See(3, Me, false, 0) && all.See(4, Me, true, 0));
        Assert.That((all.Of(3, Me, Day - 1), all.Of(3, Me, Day)), Is.EqualTo((Knowing.Saw, Knowing.Nothing)));
        Assert.That((all.Of(4, Me, 3 * Day - 1), all.Of(4, Me, 3 * Day)), Is.EqualTo((Knowing.Saw, Knowing.Nothing)));
        Assert.That(all.IsKnown(Me, 2 * Day) && !all.IsKnown(Me, 3 * Day));
        Assert.That(all.Fade(Day) && !all.Fade(Day) && all.Fade(3 * Day));
    }

    [Test]
    public void OnePlayersNameNeverTouchesAnothers()
    {
        var all = new Memories();
        all.See(3, Me, true, 0);
        all.Talk(3, 4, 1);
        Assert.That((all.Of(3, Friend, 1), all.Of(4, Friend, 1), all.IsKnown(Friend, 1)), Is.EqualTo((Knowing.Nothing, Knowing.Nothing, false)));
        all.See(3, Friend, false, 1);
        all.Forget(Me);
        Assert.That((all.Of(3, Me, 1), all.Of(4, Me, 1), all.Of(3, Friend, 1)), Is.EqualTo((Knowing.Nothing, Knowing.Nothing, Knowing.Saw)));
    }

    [Test]
    public void WordGetsAsFarAsWhoeverTheyTellAndNoLonger()
    {
        var all = new Memories();
        all.See(3, Me, false, 0);
        Assert.That(all.Talk(4, 3, 100), Is.EqualTo(new[] { (4, Me) }), "whichever of them walked over");
        Assert.That(all.Of(4, Me, 100), Is.EqualTo(Knowing.Told));
        Assert.That(all.Talk(4, 3, 200), Is.Empty, "it's old news");
        Assert.That(all.Talk(4, 9, 200), Is.Empty, "and nobody passes on what they only heard");
        Assert.That(all.Of(4, Me, Day), Is.EqualTo(Knowing.Nothing), "it's over when it is for whoever saw it");
        all.See(4, Me, false, 300);
        all.Talk(3, 4, 400);
        Assert.That(all.Of(4, Me, 400), Is.EqualTo(Knowing.Saw), "being told doesn't undo seeing it");
    }

    [Test]
    public void SeeingThemAgainStartsItOverButNeverCutsItShort()
    {
        var all = new Memories();
        all.See(3, Me, true, 0);
        Assert.That(all.See(3, Me, false, 60), Is.False);
        Assert.That(all.Of(3, Me, 2 * Day), Is.EqualTo(Knowing.Saw));
        all.See(4, Me, false, 0);
        Assert.That(all.See(4, Me, false, 60), Is.False, "that isn't worth writing down");
        Assert.That(all.See(4, Me, false, Day / 2));
        Assert.That(all.Of(4, Me, Day + 1), Is.EqualTo(Knowing.Saw));
    }

    [Test]
    public void OneNumberTurnsItDownOrOff()
    {
        var half = new Memories { Scale = 0.5f };
        half.See(3, Me, false, 0);
        Assert.That((half.Of(3, Me, Day / 2 - 1), half.Of(3, Me, Day / 2)), Is.EqualTo((Knowing.Saw, Knowing.Nothing)));
        var off = new Memories { Scale = 0 };
        Assert.That(off.See(3, Me, true, 0) || off.IsKnown(Me, 0), Is.False);
    }

    [Test]
    public void OnlyWhoeverLivesHereRemembers()
    {
        for (int lot = 0; lot < 80; lot++) Assert.That(Memories.LotOf(Lives.IdOf(lot)), Is.EqualTo(lot));
        Assert.That((Memories.LotOf(0), Memories.LotOf(1234)), Is.EqualTo((-1, -1)));
        Assert.That(new Memories().See(-1, Me, false, 0), Is.False);
    }

    // From the window, and in the house

    static BreakIn Job(string tools, int by = Across, bool knows = false)
    {
        var job = new BreakIn(StandIns.For(Lot)) { StartHour = 12, PoliceTake = 100, Disarmed = true };
        job.Me.Account = Me;
        job.Tools.Clear();
        foreach (string tool in tools.Split(',')) job.Tools[tool] = 1;
        job.LivesNear(Lot, by, StandIns.For(by), false, who => knows && who == Me);
        return job;
    }

    static void Stand(BreakIn job, Vector3 at, float seconds, RobberFlags flags = 0, Func<bool> until = null)
    {
        for (float t = 0; t < seconds && !job.Over && until?.Invoke() != true; t += 0.05f) job.MoveRobber(at, 0, 0, flags, 0.05f);
    }

    /// <summary>Noisy enough to get them to the window, and nothing they could see.</summary>
    static void GetLookedFor(BreakIn job)
    {
        for (int i = 0; i < 9 && !job.LookingOut.Any(); i++)
        {
            int window = Enumerable.Range(0, job.Windows.Count).First(w => job.Windows[w].Y == 0 && job.Windows[w].AlongX && job.Windows[w].Center.Z < 6);
            job.States[job.Id(EntityKind.Window, window)].State = 0;
            Stand(job, job.Windows[window].Center - Vector3.UnitZ * 0.7f, 0.05f);
            job.TrySmashWindow(window);
            Stand(job, new Vector3(-0.5f, 0, 10), 1);
        }
        Assert.That(job.LookingOut.Any() && !job.HasCalled);
        job.TakeFaces();
    }

    /// <summary>In their yard, as near as it gets to whoever's at that window.</summary>
    static Vector3 NearThem(BreakIn job) => job.House.Edges.First(e => e.Kind == EdgeKind.FrontDoor).Center - Vector3.UnitZ * 5;

    [Test]
    public void AMaskLeavesNothingBehind([Values] bool masked)
    {
        var job = Job(masked ? "crowbar,skimask" : "crowbar");
        job.Tools.Clear();
        job.Tools["crowbar"] = 1;
        if (masked) job.Tools[Toolbelt.SkiMask] = 1;
        Stand(job, NearThem(job), 0.05f, RobberFlags.Swinging);
        Assert.That(job.InPlainSight().Single().who, Is.EqualTo(masked ? 0 : Me));

        var inside = new BreakIn(StandIns.For(Lot)) { StartHour = 12, PoliceTake = 100, Disarmed = true };
        inside.Me.Account = Me;
        inside.Tools.Clear();
        if (masked) inside.Tools[Toolbelt.SkiMask] = 1;
        inside.MoveIn(Temper.Hides);
        var them = inside.Other.Position;
        ResidentTests.Run(inside, them + new Vector3(0.4f, 0, 0), 1, () => inside.ResidentKnows);
        Assert.That(inside.ResidentKnows, "they've walked into each other");
        Assert.That(inside.TakeFaces(), Is.EqualTo(masked ? Array.Empty<(int, long)>() : [(-1, Me)]));
        Assert.That(inside.TakeFaces(), Is.Empty, "it's only told once");
    }

    [Test]
    public void SomebodyAtTheWindowCallsAboutAFaceTheyKnow([Values] bool knows, [Values] bool masked)
    {
        var job = Job("crowbar", knows: knows);
        GetLookedFor(job);
        if (masked) job.Tools[Toolbelt.SkiMask] = 1;
        Stand(job, NearThem(job), 14, until: () => job.HasCalled);
        Assert.That(job.HasCalled, Is.EqualTo(knows && !masked), "they're only standing in the yard");
    }

    // What the server keeps

    string _path;

    [SetUp]
    public void Fresh() => _path = Path.Combine(Path.GetTempPath(), $"wywo-memory-{Guid.NewGuid():N}.db");

    [TearDown]
    public void Gone()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { File.Delete(_path); } catch (IOException) { }
    }

    static IConfiguration Settings(params (string, string)[] settings) => new ConfigurationBuilder().AddInMemoryCollection(settings.ToDictionary(s => s.Item1, s => s.Item2)).Build();

    [Test]
    public void ARestartForgetsNobodyAndDeletingAnAccountDoes()
    {
        var database = new Database(_path);
        foreach (long id in new[] { Me, Friend }) database.Run("INSERT INTO accounts (id, provider, subject, name, created) VALUES ($id, 'key', $id, 'x', 0)", c => c.ExecuteNonQuery(), ("$id", id));
        long Rows() => database.Run("SELECT COUNT(*) FROM faces", c => (long)c.ExecuteScalar()!);
        var faces = new Faces(database, Settings());
        Assert.That(faces.Saw(3, Me, true) && faces.Saw(3, Friend, false) && !faces.Saw(3, Me, false));
        Assert.That(faces.Talk(3, 9), Is.EqualTo(2));
        Assert.That(Rows(), Is.EqualTo(4));

        var again = new Faces(database, Settings());
        Assert.That((again.Of(3, Me), again.Of(9, Me), again.Of(8, Me)), Is.EqualTo((Knowing.Saw, Knowing.Told, Knowing.Nothing)));
        database.Run("DELETE FROM accounts WHERE id = $id", c => c.ExecuteNonQuery(), ("$id", Me));
        again.Forget(Me);
        Assert.That((again.IsKnown(Me), again.IsKnown(Friend), Rows()), Is.EqualTo((false, true, 2L)));
        again.Saw(3, Me, false);
        Assert.That(Rows(), Is.EqualTo(2), "nothing's written down about somebody who's gone");

        database.Run("UPDATE faces SET until = $then", c => c.ExecuteNonQuery(), ("$then", Database.Now - 1));
        Assert.That((new Faces(database, Settings()).IsKnown(Friend), Rows()), Is.EqualTo((false, 0L)), "it runs out while the server's off, too");
        Assert.That(new Faces(database, Settings(("rules:memoryPercent", "0"))).Saw(3, Friend, true), Is.False);
    }

    static readonly int MyLot = Enumerable.Range(60, 20).First(l => Business.On(l) == null);

    /// <summary>Two neighbors talking, on a real server, with somebody one of them's seen before standing in a yard close by.</summary>
    [Test]
    public void OnTheStreetTheyTellEachOtherAndCallAboutAKnownFace()
    {
        // The next time that happens to somebody who'd call.
        var from = DateTime.UtcNow;
        double now = Lives.Clock(from);
        int perSide = Patrols.SideOf(MyLot);
        var talk = Enumerable.Range(TownClock.DayAt(from), 14).SelectMany(day => Enumerable.Range(0, 60).Where(l => Business.On(l) == null && Residents.TemperOf(l) == Temper.Calls).SelectMany(l => Errands.On(l, day)))
            .Where(o => o.What == Errand.Talk && o.Talks > 40 && o.Meets > now + 60).MinBy(o => o.Meets)!;
        var seen = talk.Seen(talk.Meets + 1, perSide, out _, _ => true)!.Value;
        var yard = new Vector2(seen.At.X + 4 * MathF.Sign(MathF.Sin(seen.Yaw * MathF.PI / 180)), MathF.Sign(seen.At.Y) * (Road.Edge + 2)); // where they're looking
        using var server = new TestServer(null, "--testTraffic", "true", "--testResidents", "true", "--rules:burglarHours", "0", "--testShift", $"{(int)(talk.Meets - now)}");
        var me = server.Join("Me");
        long until = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + (long)(talk.Meets - now) + 5000;
        server.Stop();
        server.Sql("UPDATE houses SET lot = $0 WHERE account = $1", MyLot, me.Id); // out of their way, and the street's long enough
        server.Sql("INSERT INTO faces (lot, account, saw, until) VALUES ($0, $1, 1, $2)", talk.Lot, me.Id, until);
        server.Start();
        for (int i = 0; i < 250 && !server.Said.Contains("'s face called the police"); i++)
        {
            TrafficTests.Here(me, "foot", yard.X, yard.Y, 0);
            Thread.Sleep(200);
        }
        Assert.That(server.Said, Does.Contain("'s face called the police"));
        Assert.That(server.Sql("SELECT saw FROM faces WHERE lot = $0", talk.Other).Select(r => r[0]), Is.EqualTo(new object[] { 0L }), "and whoever they were talking to has heard");
    }
}
