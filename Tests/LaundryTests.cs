using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Out through the hole behind the poster, and out of the gate with the laundry. (docs/plan-jailbreak.md, step 1)</summary>
public sealed class LaundryTests
{
    static readonly DateTime Noon = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    static readonly int[] Postered = [.. Enumerable.Range(0, Jail.Cells).Where(Vents.Has)];

    [Test]
    public void TheWayBehindEveryPosterGoesSomewhere()
    {
        Assert.That(Postered, Has.Length.EqualTo(8));
        Assert.That(Vents.Order.Take(8), Is.EqualTo(Postered));
        Assert.That(Vents.Order, Is.EquivalentTo(Enumerable.Range(0, Jail.Cells)));
        foreach (int cell in Postered)
        {
            string name = Jail.NameOf(cell);
            Assert.That(JailPlan.Furniture.Any(f => f.model == "cell_poster" && Vector2.Distance(JailRuns.On(f.x, f.z), Vents.Hole(cell)) < 0.3f), name);
            Assert.That(Jail.IsInCell(cell, Vents.StartsAt(cell)) && !Jail.IsSolid(Vents.StartsAt(cell), 0, 0), name);
            Assert.That(Jail.IsSolid(Vents.Hole(cell), 0, 0), "a wall, to anybody on their feet");
            var room = Jail.Building.Rooms[Jail.Building.RoomAt(Vents.ComesOut(cell))].Name;
            Assert.That(room, Is.EqualTo("SHOWERS").Or.EqualTo("BROOMS"));
            Assert.That(Jail.IsSolid(Vents.ComesOut(cell), 0, 0), Is.False, name);
            var was = Vents.At(cell, 0).at;
            for (float far = 0; far <= Vents.Long(cell); far += 0.1f)
            {
                var (at, _) = Vents.At(cell, far);
                Assert.That(Vector2.Distance(was, at), Is.LessThan(0.11f));
                var (back, off) = Vents.Nearest(cell, at);
                Assert.That((off, MathF.Abs(back - far)), Is.LessThan((0.01f, 0.01f)).Using<(float, float)>((a, b) => a.Item1 < b.Item1 && a.Item2 < b.Item2 ? -1 : 1));
                was = at;
            }
            Assert.That(Vents.IsIn(Vents.At(cell, Vents.Long(cell) / 2).at) && !Vents.IsIn(Vents.StartsAt(cell)) && !Vents.IsIn(Vents.ComesOut(cell)), name);
        }
    }

    [Test]
    public void TheTruckAndItsDriverGoThroughNothing()
    {
        for (int last = 0; last < 3; last++)
            for (int next = 0; next < 3; next++)
            {
                Assert.That(LaundryRun.Loaded(last, next), Is.LessThan(LaundryRun.Every - 3), "in time to leave");
                var was = LaundryRun.At(0, last, next);
                for (float s = 0; s < LaundryRun.Every; s += 0.05f)
                {
                    var now = LaundryRun.At(s, last, next);
                    int gates = (now.GateOpen ? Jail.TruckGate : 0) | (now.DockOpen ? Jail.Dock : 0);
                    if (now.DriverOut) Assert.That(Jail.IsSolid(now.Driver, 0, gates), Is.False, $"{last} to {next}, {s:0.0}: the driver's at {now.Driver - Jail.Building.Middle}");
                    if (now.Pushing >= 0) Assert.That(Jail.IsSolid(now.CartAt, 0, gates), Is.False, $"{last} to {next}, {s:0.0}: the cart's at {now.CartAt - Jail.Building.Middle}");
                    Assert.That(Vector2.Distance(was.Truck, now.Truck), Is.LessThan(1), $"{s:0.0}");
                    if (was.DriverOut && now.DriverOut) Assert.That(Vector2.Distance(was.Driver, now.Driver), Is.LessThan(0.5f), $"{last} to {next}, {s:0.0}");
                    float yaw = now.TruckYaw * MathF.PI / 180;
                    foreach (var (x, z) in new[] { (1f, 1f), (1f, -1f), (-1f, 1f), (-1f, -1f) })
                    {
                        Vector2 ahead = new(MathF.Sin(yaw), MathF.Cos(yaw)), right = new(ahead.Y, -ahead.X), corner = now.Truck + ahead * z * LaundryRun.HalfLong + right * x * LaundryRun.HalfWide;
                        if (last == 0 && next == 1) Assert.That(Jail.IsSolid(corner, 0, gates), Is.False, $"{s:0.0}: a corner of the truck's at {corner - Jail.Building.Middle}");
                    }
                    was = now;
                }
                Assert.That(Vector2.Distance(was.Truck, LaundryRun.At(0, next, -1).Truck), Is.LessThan(0.2f), "and around again");
            }
        Assert.That(Jail.IsInside(LaundryRun.LetOut.at), Is.False);
    }

    /// <summary>The way to a cart, in the bits somebody would do one at a time: each ends somewhere no cop's looking.</summary>
    static List<Vector2>[] WaysTo(int cell, int cart)
    {
        bool blockA = cell < Jail.Cells / 2, showers = cell % 12 < 6;
        float side = blockA ? -1 : 1, block = 30 * side;
        var closet = JailRuns.On(-23, 10.6f);
        // Past the one at the end of block B, behind their back.
        Vector2[] on = blockA ? [JailRuns.On(-30, -14.5f), JailRuns.On(-30, -18), JailRuns.On(-14, -18.5f), JailRuns.On(-7.5f, -17.5f), JailRuns.On(-7.5f, -14)]
            : [JailRuns.On(29.6f, -14.5f), JailRuns.On(29.2f, -17), JailRuns.On(14, -17.8f), JailRuns.On(7.5f, -17.3f), JailRuns.On(7.5f, -14)];
        Vector2[] last = [on[^1], JailRuns.On(4, 3.8f), JailRuns.On(4, 6.5f), LaundryRun.Carts[cart].at];
        var out_ = Vents.ComesOut(cell);
        Vector2[] door = [JailRuns.On(block + (showers ? -4.7f : 4.7f), 10), JailRuns.On(block + (showers ? -3 : 3), 9.5f)];
        // The showers are where the one in block A looks in, and the broom closet across from them isn't.
        if (blockA && showers) return [JailRuns.Path([out_, .. door, JailRuns.On(-26, 10), closet]), JailRuns.Path([closet, JailRuns.On(-26, 10), .. on]), JailRuns.Path(last)];
        return [JailRuns.Path([out_, .. door, .. on]), JailRuns.Path(last)];
    }

    /// <summary>The whole thing: null if they make it, or where it went wrong. Somebody who's watched for a while knows when to go, give or take. Anybody else goes as soon as there's nobody in sight.</summary>
    static string Escape(DateTime from, int cell, bool watched, Random luck)
    {
        const float step = 0.05f, seenFor = 0.5f, usual = 5;
        float Slow(float least, float most) => least + (float)luck.NextDouble() * (most - least);
        float reacts = Slow(0.25f, 0.6f), fast = Slow(4.4f, 5.6f);
        var now = from;
        // Digging, whenever nobody's there. They stop once they've noticed.
        var spot = Vents.StartsAt(cell);
        float dug = 0, seen = 0, quiet = 1;
        for (; dug < Vents.DigTakes; now = now.AddSeconds(step))
        {
            bool noticed = JailRuns.Notices(now, spot) || JailRuns.Cops(now, null).Any(c => Vents.Hears(c, cell));
            (seen, quiet) = noticed ? (seen + step, 0f) : (0f, quiet + step);
            bool digs = noticed ? seen < reacts : quiet > reacts;
            if (digs && seen > seenFor) return "digging";
            if (digs) dug += step;
            if ((now - from).TotalSeconds > 400) return "never dug through";
        }
        now = now.AddSeconds(Vents.Long(cell) / Vents.Crawls + Slow(1, 3));
        int last = luck.Next(3), cart = Enumerable.Range(0, 2).Where(c => c != last).OrderBy(_ => luck.Next()).First();
        var chases = new StreetChases();
        bool caught = false, sent = false;
        DateTime? out_ = null; // nobody's gone until they're out from behind the grate
        // They've missed them, or the driver's said so, and whoever's nearest comes for them.
        void Alarm(DateTime at, Vector2 feet)
        {
            var (_, into) = LaundryRun.Now(at);
            bool told = LaundryRun.Notices(LaundryRun.At(into, last, into < LaundryRun.Picks(last) ? -1 : LaundryRun.Usual(last)), feet);
            if (sent || !told && (at - out_.Value).TotalSeconds < Vents.NoticedAfter) return;
            sent = true;
            JailRuns.Send(chases, JailRuns.Cops(at, chases), feet, 1);
        }
        foreach (var way in WaysTo(cell, cart))
        {
            bool Clear(DateTime at)
            {
                if (watched)
                {
                    for (float s = 0; s < JailRuns.Long(way) / usual; s += 0.2f)
                    {
                        var (_, into) = LaundryRun.Now(at.AddSeconds(s));
                        var feet = JailRuns.Along(way, s * usual, out bool _);
                        if (JailRuns.Notices(at.AddSeconds(s), feet) || LaundryRun.Notices(LaundryRun.At(into, last, into < LaundryRun.Picks(last) ? -1 : LaundryRun.Usual(last)), feet)) return false;
                    }
                    return true;
                }
                return !JailRuns.Cops(at, null).Any(c => Vector2.Distance(new(c.X, c.Z), way[0]) < 14);
            }
            var began = now;
            while (!Clear(now) || watched && !Clear(now.AddSeconds(0.9))) // not one that's gone again before they've moved
                if (((now = now.AddSeconds(0.25)) - began).TotalSeconds > 200) return "never saw a way";
            now = now.AddSeconds(Slow(0, 1.2f));
            out_ ??= now;
            float far = 0;
            for (bool there = false; !there; now = now.AddSeconds(step))
            {
                var at = JailRuns.Along(way, far += fast * step, out there);
                Alarm(now, at);
                chases.Run(now, false, JailRuns.Cops(now, chases), [(1L, at)], _ => at, p => Jail.IsSolid(p, 0, 0), _ => caught = true, [(1L, at)], _ => new Looks());
                if (caught) return "running " + (way[0] == Vents.ComesOut(cell) ? "from the vent" : way[0].X < JailRuns.On(-20, 0).X ? "from the closet" : "from the mess hall") + (sent ? " after the alarm" : "");
            }
        }
        var end = LaundryRun.Carts[cart].at;
        return chases.Now.Any(c => c.After == 1 && !c.GoingBack && !StreetChases.Hidden(c.At, end, Jail.Building.BlocksSight)) ? "tipped out" : null; // under the sheets
    }

    [Test]
    public void ItTakesKnowingWhenToGo()
    {
        const int tries = 80;
        var rates = new System.Collections.Concurrent.ConcurrentDictionary<(int cell, bool watched), float>();
        Parallel.ForEach(Postered.SelectMany(c => new[] { (cell: c, watched: false), (cell: c, watched: true) }), new ParallelOptions { MaxDegreeOfParallelism = 4 }, how =>
        {
            var luck = new Random(how.cell);
            var ends = Enumerable.Range(0, tries).Select(i => Escape(Noon.AddSeconds(i * 7.31), how.cell, how.watched, luck)).ToList();
            rates[how] = ends.Count(e => e == null) / (float)tries;
            TestContext.Progress.WriteLine($"cell {Jail.NameOf(how.cell)}, {(how.watched ? "knows when" : "just goes")}: {rates[how]:P0}; {string.Join(", ", ends.Where(e => e != null).GroupBy(e => e).Select(g => $"{g.Key} {g.Count()}"))}");
        });
        float Of(bool watched) => rates.Where(r => r.Key.watched == watched).Average(r => r.Value);
        TestContext.Progress.WriteLine($"just goes: {Of(false):P0}, knows when: {Of(true):P0}");
        // Easier than the 1 in 2 in the plan for somebody who gets the moment right every time, which nobody does.
        Assert.That(Of(true), Is.InRange(0.5f, 0.88f));
        Assert.That(Of(false), Is.LessThan(0.3f));
        foreach (int cell in Postered) Assert.That(rates[(cell, true)], Is.InRange(0.4f, 0.97f), $"cell {Jail.NameOf(cell)}: there's a way to do it, and it's no sure thing");
    }

    // The server

    static JsonElement Here(Player p, Vector2 at, bool busy = false)
    {
        var (along, left) = Road.From(at.X, at.Y);
        return p.Need("POST", "/street/here", new { how = "foot", time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw = 90, pitch = 0, flags = busy ? (int)RobberFlags.Swinging : 0, vanX = 40, vanZ = -3, vanYaw = 90, moves = 0 });
    }

    static JsonElement? Part(JsonElement here, string name) => here.GetProperty(name) is { ValueKind: JsonValueKind.Object } part ? part : null;
    static void Station(Player boss) => boss.Need("POST", "/operator/test", new { what = "station", kind = (string)null, n = 0, on = false });
    static Vector2 On(JsonElement seen) => Road.At(seen.GetProperty("x").GetSingle(), seen.GetProperty("z").GetSingle());

    [Test]
    public void SomebodyGetsOutWithTheLaundry()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        Here(boss, Vector2.Zero);
        Station(boss);
        // Long enough to wait for the truck to come all the way around, and not just be let go.
        server.Sql("UPDATE lockup SET seconds = 900 WHERE account = $0", boss.Id);
        server.RestartWith();
        int cell = Part(Here(boss, Vector2.Zero), "cell").Value.GetProperty("cell").GetInt32();
        Assert.That(Vents.Has(cell), "one with a poster");
        var spot = Vents.StartsAt(cell);

        // Nobody crawls through a wall that's still there.
        Here(boss, Vents.At(cell, 3).at);
        Assert.That(Part(Here(boss, spot), "cell").Value.GetProperty("dug").GetSingle(), Is.Zero);
        var began = Stopwatch.StartNew();
        for (JsonElement told = default; told.ValueKind == 0 || told.GetProperty("dug").GetSingle() < 1; Thread.Sleep(100))
        {
            Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(110), "never dug through");
            bool safe = new[] { 0, 0.6 }.All(s => !JailRuns.Notices(DateTime.UtcNow.AddSeconds(s), spot) && !JailRuns.Cops(DateTime.UtcNow.AddSeconds(s), null).Any(c => Vents.Hears(c, cell)));
            told = Part(Here(boss, spot, safe), "cell").Value;
            Assert.That(told.GetProperty("tries").GetInt32(), Is.EqualTo(Jail.PickTries), "nobody saw");
        }

        // It takes as long as it takes, whatever their game says.
        var end = Vents.ComesOut(cell);
        Assert.That(Part(Here(boss, end), "cell").Value.GetProperty("open").GetBoolean(), Is.False);
        began.Restart();
        float far = 0;
        while (!Part(Here(boss, Vents.At(cell, far).at), "cell").Value.GetProperty("open").GetBoolean())
        {
            Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(40), "never got to the end");
            Thread.Sleep(100);
            far = Math.Min(Vents.Long(cell), (float)began.Elapsed.TotalSeconds * Vents.Crawls);
        }
        Assert.That(began.Elapsed.TotalSeconds, Is.GreaterThan(Vents.Long(cell) / Vents.Crawls * 0.5));
        var station = Part(Here(boss, end), "station").Value;
        Assert.That(station.GetProperty("cells").GetInt32(), Is.Zero, "the gate's still shut");
        Assert.That(station.GetProperty("holes").GetInt32(), Is.EqualTo(1 << cell));
        Assert.That(station.GetProperty("alarm").GetBoolean(), Is.False);

        Assert.That(boss.Ask("POST", "/station/hide", new { cart = 0 }).text, Does.Contain("too far"));
        // Whichever's there, once nobody's looking.
        int cart = -1;
        for (began.Restart(); cart < 0; Thread.Sleep(100))
        {
            Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(LaundryRun.Every + 10), "never got in"); // all the way around, if the truck's only just come
            var now = Part(Here(boss, end), "station").Value;
            float into = LaundryRun.Now(DateTime.UtcNow).into;
            int last = now.GetProperty("last").GetInt32(), next = now.GetProperty("next").GetInt32(), home = LaundryRun.Home(into, last, next);
            for (int c = 0; c < 2; c++)
            {
                var by = LaundryRun.Carts[c].at + new Vector2(0, -1.2f);
                if ((home & 1 << c) == 0 || c == last || next >= 0 || JailRuns.Notices(DateTime.UtcNow, by) || LaundryRun.Notices(LaundryRun.At(into, last, next), by)) continue;
                Here(boss, by);
                if (boss.Ask("POST", "/station/hide", new { cart = c }).status != 204) continue;
                cart = c;
                break;
            }
        }
        var hid = Part(Here(boss, end), "hiding").Value;
        Assert.That(hid.GetProperty("cart").GetInt32(), Is.EqualTo(cart));

        // Out of the gate, and nobody after them.
        bool boarded = false;
        for (began.Restart(); Part(Here(boss, end), "cell") != null; Thread.Sleep(boarded ? 4500 : 200)) // whatever their game says about where they are, and with a bad connection once they're on the truck
        {
            Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(200), "still in there");
            boarded |= Part(Here(boss, end), "hiding") is { } h && h.GetProperty("truck").GetBoolean();
        }
        Assert.That(boarded);
        Assert.That(server.Said, Does.Contain("got away"));
        JsonElement here = default;
        for (began.Restart(); Part(here = Here(boss, LaundryRun.LetOut.at), "hiding") != null; Thread.Sleep(200)) Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(60), "never let out");
        Assert.That(Part(here, "cell"), Is.Null);
    }

    [Test]
    public void NobodySeesWhosUnderTheLaundry()
    {
        using var server = new TestServer();
        var (thief, other) = (server.Join("Under it"), server.Join("Walks by"));
        for (var began = Stopwatch.StartNew(); ; Thread.Sleep(100))
        {
            Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(120));
            var by = LaundryRun.Carts[2].at + new Vector2(-1.2f, -0.6f);
            if (JailRuns.Notices(DateTime.UtcNow, by) || LaundryRun.Now(DateTime.UtcNow).into is < 5 or > 60) continue;
            Here(thief, by);
            if (thief.Ask("POST", "/station/hide", new { cart = 2 }).status == 204) break;
        }
        Assert.That(other.Ask("POST", "/station/hide", new { cart = 2 }).status, Is.EqualTo(400), "from across town");
        var near = LaundryRun.Carts[2].at + new Vector2(-3, -0.6f);
        Assert.That(Here(other, near).GetProperty("others").EnumerateArray().Where(o => o.GetProperty("how").GetString() == "foot"), Is.Empty);
        var at = LaundryRun.Carts[2].at;
        Here(other, at + new Vector2(-1.2f, -0.6f));
        Assert.That(other.Ask("POST", "/station/hide", new { cart = 2 }).text, Does.Contain("already in there"));
        thief.Need("POST", "/station/hide", new { cart = -1 });
        Here(thief, near);
        Assert.That(Here(other, near).GetProperty("others").EnumerateArray().Count(o => o.GetProperty("how").GetString() == "foot"), Is.EqualTo(1));
    }

    [Test]
    public void EverybodyLockedUpIsInOrange()
    {
        using var server = new TestServer();
        var (boss, other) = (server.Join("Runs it"), server.Join("Looks in"));
        Here(boss, Vector2.Zero);
        Station(boss);
        int cell = Part(Here(boss, Vector2.Zero), "cell").Value.GetProperty("cell").GetInt32();
        string Seen() => Here(other, Jail.OutsideCell(cell)).GetProperty("others").EnumerateArray().Single().GetProperty("outfit").GetString();
        Assert.That(Seen(), Is.AnyOf("male_inmate", "female_inmate"));
        Assert.That(Outfits.Worn(Seen()), Is.EqualTo(Seen()));
        boss.Need("POST", "/station/pay");
        Here(boss, Jail.WayOut);
        Assert.That(Seen(), Does.Not.Contain("inmate"));
    }
}
