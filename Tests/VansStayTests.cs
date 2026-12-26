using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>A van only goes anywhere by itself when nobody could see it go or turn up. (docs/plan-seamless.md)</summary>
public sealed class VansStayTests
{
    const float OutOfSight = 155;

    static JsonElement Here(Player p, Vector2 stands, (Vector2 at, float yaw) van, string how = "foot", int moves = 0)
    {
        var (x, z) = Road.From(stands.X, stands.Y);
        var (vanX, vanZ) = Road.From(van.at.X, van.at.Y);
        return p.Need("POST", "/street/here", new { how, time = Environment.TickCount64 / 1000.0, x, y = 0, z, yaw = 0, pitch = 0, flags = 0, vanX, vanZ, vanYaw = van.yaw, moves });
    }

    static Vector2 VanIn(JsonElement of) => Road.At(of.GetProperty("vanX").GetSingle(), of.GetProperty("vanZ").GetSingle());
    static Vector2 MatesVan(JsonElement here, string name) => VanIn(here.GetProperty("crew").EnumerateArray().Single(m => m.GetProperty("name").GetString()!.StartsWith(name)));
    static List<Vector2> VansSeen(JsonElement here) => here.GetProperty("others").EnumerateArray().Select(VanIn).ToList();
    static bool IsPut(JsonElement here) => here.GetProperty("put").ValueKind == JsonValueKind.Object;
    static float Apart(Vector2 a, Vector2 b) => Vector2.Distance(a, b);

    /// <summary>By the side of the road, a long way from all of these. The first that leaves room for another just as far from it, if there is one.</summary>
    static (Vector2 at, float yaw) FarFrom(params Vector2[] these)
    {
        var all = Enumerable.Range(0, 80).Select(i => 20 + i * 10f).Where(a => Road.SideAt(a) == null).Select(a => (at: Road.At(a, 2.95f), yaw: Road.Turned(a, 270))).ToList();
        var far = all.Where(s => these.All(t => Apart(s.at, t) > OutOfSight)).ToList();
        Assert.That(far, Is.Not.Empty, "nowhere's far enough away");
        return far.FirstOrDefault(s => far.Any(o => Apart(o.at, s.at) > OutOfSight), far[0]);
    }

    static void Join(Player leader, params Player[] others)
    {
        string code = leader.Need("GET", "/crew").GetProperty("code").GetString();
        foreach (var p in others) p.Need("POST", "/crew/join", new { code });
    }

    static void For(float seconds, Action look)
    {
        for (var began = Stopwatch.StartNew(); began.Elapsed.TotalSeconds < seconds; Thread.Sleep(400)) look();
    }

    [Test]
    public void AVanWaitsUntilNobodysLookingBeforeItGoesHome([Values] bool byTheVan)
    {
        using var server = new TestServer();
        var (amy, ben, watcher) = (server.Join("Amy"), server.Join("Ben"), server.Join("Watcher"));
        var home = Parking.Outside(ben.Lot);
        var left = FarFrom(home.at);
        var away = FarFrom(home.at, left.at);
        var looksFrom = byTheVan ? left.at : home.at;
        void Look(Vector2 from)
        {
            Here(ben, away.at, left);
            Here(watcher, from, away);
        }
        Here(amy, away.at, away);
        Look(looksFrom);
        Join(amy, ben);
        For(12, () =>
        {
            Look(looksFrom);
            Assert.That(Apart(MatesVan(Here(amy, away.at, away), "Ben"), left.at), Is.LessThan(0.1f), "somebody would have seen it");
        });
        Assert.That(ben.Ask("POST", "/money", new { what = "carry", id = "tv", amount = 1 }).text, Does.Contain("outside your house"), "and nothing comes out of it anywhere else");

        JsonElement put = default;
        var waited = Stopwatch.StartNew();
        for (; put.ValueKind != JsonValueKind.Object; Thread.Sleep(300))
        {
            Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(15), "nobody's looking now");
            Here(watcher, away.at, away);
            put = Here(ben, away.at, left).GetProperty("put");
        }
        Assert.That(Apart(Road.At(put.GetProperty("x").GetSingle(), put.GetProperty("z").GetSingle()), home.at), Is.LessThan(8));
        Assert.That(put.GetProperty("crews").GetBoolean(), Is.False);
    }

    [Test]
    public void SomebodyOnTheirMenuSeesTheirStreetToo()
    {
        using var server = new TestServer();
        var (amy, ben) = (server.Join("Amy"), server.Join("Ben"));
        var home = Parking.Outside(ben.Lot);
        var left = FarFrom(home.at);
        var away = FarFrom(home.at, left.at);
        var neighbor = server.Join("Neighbor"); // who lives close to Ben, like everybody who's new
        Assert.That(Apart(Road.Lot(neighbor.Lot).at, home.at), Is.LessThan(100));
        neighbor.Need("GET", "/street/passing");
        Here(ben, away.at, left);
        Here(amy, away.at, away);
        Join(amy, ben);
        For(7, () =>
        {
            neighbor.Need("GET", "/street/passing");
            Assert.That(IsPut(Here(ben, away.at, left)), Is.False);
        });
    }

    /// <summary>They keep going until they get out, and then it isn't theirs to drive again.</summary>
    [Test]
    public void WhoeversDrivingWhenTheyJoinIsntThrownOut()
    {
        using var server = new TestServer();
        var (amy, ben) = (server.Join("Amy"), server.Join("Ben"));
        var home = Parking.Outside(ben.Lot);
        var start = FarFrom(home.at);
        var (along, left) = Road.From(start.at.X, start.at.Y);
        string How() => Here(amy, start.at, start).GetProperty("crew")[0].GetProperty("how").GetString();
        Here(amy, start.at, start);
        Here(ben, start.at, start, "van");
        Join(amy, ben);
        var van = start;
        for (int i = 1; i <= 8; i++, Thread.Sleep(700))
        {
            van = (Road.At(along + i * 3, left), start.yaw);
            Assert.That(IsPut(Here(ben, van.at, van, "van")), Is.False);
            Assert.That(How(), Is.EqualTo("van"));
            Assert.That(Apart(MatesVan(Here(amy, start.at, start), "Ben"), van.at), Is.LessThan(0.1f));
        }
        Here(ben, van.at, van);
        Assert.That(How(), Is.EqualTo("foot"));
        Here(ben, van.at, van, "van");
        Assert.That(How(), Is.EqualTo("foot"), "only the leader drives");
        ben.Need("POST", "/crew/leave");
        Here(ben, van.at, van, "van");
        For(7, () => Assert.That(IsPut(Here(ben, van.at, van, "van")), Is.False, "it's his again, and it stays with him"));
    }

    /// <summary>The leader leaves the crew. Whoever's looking still sees a van in both places.</summary>
    [Test]
    public void TheOldLeadersVanTakesTheNewOnesPlace()
    {
        using var server = new TestServer();
        var (amy, ben, cal) = (server.Join("Amy"), server.Join("Ben"), server.Join("Cal"));
        var watcher = server.Join("Watcher");
        var skins = Outfits.Vans.Take(3).ToArray();
        foreach (var (p, skin) in new[] { (amy, skins[0]), (ben, skins[1]), (cal, skins[2]) }) server.Sql("UPDATE accounts SET van = $0 WHERE id = $1", skin, p.Id);
        var crews = FarFrom(Parking.Outside(amy.Lot).at);
        var bens = (at: Road.At(Road.From(crews.at.X, crews.at.Y).along + 12, Road.From(crews.at.X, crews.at.Y).left), crews.yaw);
        var cals = (at: Road.At(Road.From(crews.at.X, crews.at.Y).along + 24, Road.From(crews.at.X, crews.at.Y).left), crews.yaw);
        Here(amy, crews.at, crews);
        Here(ben, crews.at, bens);
        Here(cal, crews.at, cals);
        var mine = FarFrom(crews.at);
        var before = VansSeen(Here(watcher, crews.at, mine));
        Join(amy, ben, cal);
        static List<(Vector2 at, string paint)> Painted(JsonElement here) => here.GetProperty("others").EnumerateArray().Select(o => (VanIn(o), o.GetProperty("van").GetString())).ToList();
        var looked = Painted(Here(watcher, crews.at, mine));
        Assert.That(looked.Select(v => v.paint).Distinct().Count(), Is.EqualTo(3), "or there's nothing to see change");
        void Same()
        {
            var now = VansSeen(Here(watcher, crews.at, mine));
            foreach (var spot in before) Assert.That(now.Count(v => Apart(v, spot) < 0.2f), Is.EqualTo(1), $"the one at {spot}");
            var paint = Painted(Here(watcher, crews.at, mine));
            foreach (var (at, was) in looked) Assert.That(paint.Single(v => Apart(v.at, at) < 0.2f).paint, Is.EqualTo(was), $"the one at {at}");
        }
        Same();
        amy.Need("POST", "/crew/leave");
        var put = Here(ben, crews.at, bens).GetProperty("put");
        Assert.That(put.GetProperty("crews").GetBoolean());
        Assert.That(Apart(Road.At(put.GetProperty("x").GetSingle(), put.GetProperty("z").GetSingle()), crews.at), Is.LessThan(0.1f), "the crew's van is Ben's now");
        For(7, () =>
        {
            Here(amy, crews.at, crews);
            Here(cal, crews.at, cals);
            Same();
        });
        string Bens() => Here(ben, crews.at, crews, moves: put.GetProperty("moves").GetInt32()).GetProperty("myVan").GetString();
        Assert.That(Bens(), Is.EqualTo(skins[0]), "and Ben sees the same van as everybody else");
        // They all go off somewhere else, and it's his own paint by the time he's back.
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 7; Thread.Sleep(400))
            foreach (var p in new[] { amy, cal, ben, watcher }) Here(p, mine.at, p == ben ? crews : p == amy ? bens : p == cal ? cals : mine, moves: p == ben ? put.GetProperty("moves").GetInt32() : 0);
        Assert.That(Bens(), Is.EqualTo(skins[1]));
    }

    /// <summary>Somebody's van is right where the burglar's would go, so the burglar's stops beside it, on the street and on the job.</summary>
    [Test]
    public void ABurglarParksBesideAVanThatsThereAlready()
    {
        using var server = new TestServer(null, "--driveAway", "true");
        var (owner, robber) = (server.Join("Owner"), server.Join("Robber"));
        owner.MoveIn(ServerTests.House);
        int lot = owner.Lot;
        var usual = Parking.Outside(lot);
        Here(owner, FarFrom(usual.at).at, usual);
        var (along, left) = Road.From(usual.at.X, usual.at.Y);
        Here(robber, usual.at, (Road.At(along, -2), usual.yaw), "van"); // still at the wheel, so it hasn't been parked
        var said = robber.Need("POST", $"/street/{lot}/rob");
        var at = said.GetProperty("vanAt");
        Assert.That(at.ValueKind, Is.EqualTo(JsonValueKind.Object), "it can't be in the usual spot");
        var onJob = Road.OutOfLot(lot, at.GetProperty("x").GetSingle(), at.GetProperty("z").GetSingle());
        Here(robber, usual.at, usual, "in");
        Assert.That(IsPut(Here(owner, FarFrom(usual.at).at, usual)), Is.False, "the owner's stays where it is");
        var watcher = server.Join("Watcher");
        var vans = VansSeen(Here(watcher, usual.at, FarFrom(usual.at)));
        Assert.That(vans.Any(v => Apart(v, usual.at) < 0.1f), "the owner's");
        Assert.That(vans.Any(v => Apart(v, onJob) < 0.1f), "and the burglar's, right where the job has it");
        Assert.That(Parking.Overlap(usual.at, usual.yaw, onJob, usual.yaw), Is.False);
    }

    /// <summary>A visitor's by the van of somebody who's just been locked up. It goes to the jail once they've gone, or never, if it's too late.</summary>
    [Test]
    public void AVanComesToTheJailWhenNobodysLooking([Values] bool inTime)
    {
        using var server = new TestServer();
        var (boss, watcher) = (server.Join("Boss"), server.Join("Watcher"));
        server.Stop();
        File.WriteAllLines(Path.Combine(server.Folder, "operators.txt"), server.Sql("SELECT provider, subject FROM accounts").Select(r => $"{r[0]}:{r[1]}"));
        server.Start();
        var jail = Road.At(Jail.VanAlong, Jail.VanLeft);
        var left = FarFrom(jail);
        var away = FarFrom(jail, left.at);
        Here(boss, left.at, left);
        Here(watcher, left.at, away);
        boss.Need("POST", "/operator/test", new { what = "station", kind = (string)null, n = 0, on = false });
        For(12, () =>
        {
            Here(boss, left.at, left);
            Assert.That(VansSeen(Here(watcher, left.at, away)).Any(v => Apart(v, left.at) < 0.1f), "somebody's standing right by it");
        });
        if (!inTime)
        {
            boss.Need("POST", "/station/pay");
            For(12, () =>
            {
                Here(watcher, away.at, away);
                Assert.That(IsPut(Here(boss, Jail.DoorOut, left)), Is.False, "it's too late for that now");
            });
            return;
        }
        JsonElement put = default;
        for (var waited = Stopwatch.StartNew(); put.ValueKind != JsonValueKind.Object; Thread.Sleep(300))
        {
            Assert.That(waited.Elapsed.TotalSeconds, Is.LessThan(15));
            Here(watcher, away.at, away);
            put = Here(boss, left.at, left).GetProperty("put");
        }
        Assert.That(Apart(Road.At(put.GetProperty("x").GetSingle(), put.GetProperty("z").GetSingle()), jail), Is.LessThan(8));
    }
}
