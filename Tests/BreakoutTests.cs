using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;
using WhileYouWereOut.Server;

namespace WhileYouWereOut.Tests;

/// <summary>Out in a uniform, over the wall, through the tunnel, and with a crew. (docs/plan-jailbreak.md, steps 2 to 4)</summary>
public sealed class BreakoutTests
{
    static readonly DateTime Noon = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    static Vector2 On(float x, float z) => JailRuns.On(x, z);
    const int CopsOpen = Jail.SideDoors | Jail.LobbyGate | Jail.Dock; // what's no trouble for them

    // The places

    [Test]
    public void EverythingsSomewhereSomebodyCanStand()
    {
        foreach (var (what, at) in Breakout.Works.Select(w => (w.what, w.at)).Append(("lockers", Breakout.Lockers)).Append(("pile", Breakout.Pile)).Append(("rope", Breakout.RopeAt)).Append(("over", Breakout.RopeEnds)))
        {
            float reach = what switch { "lockers" => Breakout.LockersReach, "pile" => Breakout.PileReach, "rope" or "over" => 0.3f, _ => Breakout.Reach };
            bool can = false;
            for (float x = -reach; x <= reach; x += 0.1f)
                for (float z = -reach; z <= reach; z += 0.1f)
                    can |= new Vector2(x, z).Length() < reach && !Jail.IsSolid(at + new Vector2(x, z), 0, 0) && (Breakout.Works.All(w => w.what != what) || Breakout.Works[Math.Max(0, Breakout.WorkAt(at + new Vector2(x, z)))].what == what);
            Assert.That(can, what);
        }
        var staff = Jail.Building.Rooms[Jail.Building.RoomAt(Breakout.Lockers)].Name;
        Assert.That(staff, Does.Contain("STAFF"));
        Assert.That(Breakout.IsBehindTheWall(Breakout.RopeEnds) && Breakout.IsBehindTheWall(Vents.ComesOut(Jail.Solitary)) && !Breakout.IsBehindTheWall(Breakout.RopeAt));
        Assert.That(Breakout.WorkAt(On(12, 32)), Is.Not.EqualTo(0), "nobody charges it from inside");
    }

    [Test]
    public void EveryBunkHasRoomToTieSheets()
    {
        for (int cell = 0; cell < Jail.Cells; cell++)
            for (int spot = 0; spot < 2; spot++)
            {
                bool can = false;
                for (float x = -1.4f; x <= 1.4f; x += 0.1f)
                    for (float z = -1.4f; z <= 1.4f; z += 0.1f)
                        can |= Jail.Seat(cell, spot) + new Vector2(x, z) is var by && Vector2.Distance(by, Jail.Seat(cell, spot)) < 1.4f && Vector2.Distance(by, Jail.CellGate(cell)) > Jail.PickReach + 0.1f && Jail.IsInCell(cell, by) && !Jail.IsSolid(by, 0, 0) &&
                            !(Vents.Has(cell) && Vector2.Distance(by, Vents.Hole(cell)) < Vents.Reach + 0.2f);
                Assert.That(can, $"{Jail.NameOf(cell)} {spot}");
            }
    }

    [Test]
    public void TheRopeGoesUpAndOver()
    {
        var (was, high) = (Breakout.RopeAt, 0f);
        for (float s = 0; s <= Breakout.ClimbTakes; s += 0.05f)
        {
            var (at, y) = Breakout.OnRope(s);
            Assert.That(Breakout.SoFar(at, y), Is.EqualTo(s).Within(0.4f), $"{s:0.00}");
            Assert.That(Vector2.Distance(was, at), Is.LessThan(0.2f));
            (was, high) = (at, Math.Max(high, y));
        }
        Assert.That((was, high), Is.EqualTo((Breakout.RopeEnds, Breakout.WallTall + 0.2f)));
        Assert.That(Breakout.SoFar(On(0, 20), 0), Is.EqualTo(-1));
        Assert.That(Breakout.IsOnRope(Breakout.RopeAt, 0), Is.False, "only standing there");
    }

    [Test]
    public void TheTunnelGoesUnderTheWall()
    {
        const int cell = Jail.Solitary;
        for (int which = 0; which < 6; which++)
        {
            var at = Jail.InCell(cell, which);
            Assert.That(Jail.IsInCell(cell, at) && !Jail.IsSolid(at, 0, 0) && Jail.IsInside(at), $"{which}");
        }
        Assert.That(Jail.IsSolid(Jail.CellGate(cell), -1, -1), "nothing opens that door");
        Assert.That(Jail.IsInCell(cell, Vents.StartsAt(cell)) && !Jail.IsSolid(Vents.StartsAt(cell), 0, 0));
        Assert.That(Jail.IsInside(Vents.ComesOut(cell)), Is.False);
        Assert.That(Vents.Long(cell), Is.InRange(10, 13));
        float deep = 0, was = 0;
        for (float far = 0; far <= Vents.Long(cell); far += 0.1f)
        {
            float floor = Vents.Floor(cell, far);
            Assert.That(Math.Abs(floor - was), Is.LessThan(0.2f));
            (deep, was) = (Math.Min(deep, floor), floor);
            Assert.That(Vents.Nearest(cell, Vents.At(cell, far).at).far, Is.EqualTo(far).Within(0.01f));
        }
        Assert.That(deep, Is.LessThan(-1));
        Assert.That(Vents.Floor(cell, Vents.Long(cell)), Is.EqualTo(0).Within(0.01f));
        // Somebody looks in, and you hear them first every time.
        int looks = 0;
        float before = 99, lit = 0;
        for (float s = 0; s < 600; s += 0.1f)
        {
            float until = Vents.UntilHatch(Noon.AddSeconds(s));
            if (until <= 0 && before > 0)
            {
                Assert.That(before, Is.LessThan(0.25f), "no warning");
                looks++;
            }
            if (until <= 0) lit += 0.1f;
            before = until;
        }
        Assert.That(looks, Is.InRange(43, 48));
        Assert.That(lit / looks, Is.EqualTo(Vents.HatchOpen).Within(0.3f));
    }

    [Test]
    public void TheSearchlightsSweepWithoutJumping()
    {
        for (int which = 0; which < 2; which++)
        {
            var was = Breakout.LightAt(which, Noon);
            for (float s = 0; s < 120; s += 0.05f)
            {
                var at = Breakout.LightAt(which, Noon.AddSeconds(s));
                Assert.That(Vector2.Distance(was, at), Is.LessThan(0.6f), $"{which} at {s:0.0}");
                was = at;
            }
        }
        float lit = Enumerable.Range(0, 6000).Count(i => Breakout.IsLit(Breakout.RopeAt, Noon.AddSeconds(i * 0.1))) / 6000f;
        TestContext.Progress.WriteLine($"the rope's lit {lit:P0} of the time");
        Assert.That(lit, Is.InRange(0.05f, 0.4f));
        Assert.That(Enumerable.Range(0, 600).Any(i => Breakout.IsLit(Vents.ComesOut(Jail.Solitary), Noon.AddSeconds(i * 0.1))), "and the far end of the tunnel is now and then");
    }

    // The odds, acted out

    /// <summary>A bit of the way. They stop at the end of it for as long as it says, and wait there until the next one looks clear.</summary>
    sealed record Leg(List<Vector2> Way, float Stops = 0, bool Dressed = false, bool Rings = false, bool Climbs = false);

    static bool Bad(DateTime at, Vector2 feet, bool dressed, bool dark) =>
        dressed ? JailRuns.Cops(at, null).Any(c => Breakout.SeesThrough(c, feet, false)) : JailRuns.Notices(at, feet) || dark && Breakout.IsLit(feet, at);

    /// <summary>Null if they get to the end of all of it, or where it went wrong. Somebody watched goes when the whole of the next bit's clear, and anybody else when there's nobody near.</summary>
    static string Act(DateTime from, Leg[] legs, bool watched, bool dark, Random luck, float missedAfter)
    {
        const float step = 0.05f;
        float Slow(float least, float most) => least + (float)luck.NextDouble() * (most - least);
        float runs = Slow(4.4f, 5.6f), lit = 0;
        var now = from;
        var chases = new StreetChases();
        bool caught = false, sent = false, known = false;
        DateTime? out_ = null;
        for (int n = 0; n < legs.Length; n++)
        {
            var leg = legs[n];
            bool dressed = leg.Dressed && !known;
            float fast = dressed ? 3.1f : runs, takes = leg.Climbs ? Breakout.ClimbUp : JailRuns.Long(leg.Way) / fast;
            bool Clear(DateTime at)
            {
                if (!watched) return !JailRuns.Cops(at, null).Any(c => Vector2.Distance(new(c.X, c.Z), leg.Way[0]) < 14);
                // It's loud, so not with one of them just around the corner.
                if (leg.Rings && JailRuns.Cops(at.AddSeconds(takes), null).Any(c => Vector2.Distance(new(c.X, c.Z), leg.Way[^1]) < 42)) return false;
                for (float s = 0; s < takes + leg.Stops; s += 0.25f)
                    if (Bad(at.AddSeconds(s), leg.Climbs ? Breakout.OnRope(s).at : JailRuns.Along(leg.Way, s * fast, out bool _), dressed, dark)) return false;
                return true;
            }
            var began = now;
            bool chased() => chases.Now.Any(c => c.After == 1 && !c.GoingBack);
            while (!chased() && (!Clear(now) || watched && !Clear(now.AddSeconds(0.6))))
            {
                now = now.AddSeconds(0.25);
                if ((now - began).TotalSeconds > (out_ == null ? 200 : 45)) break; // it's never quite right, so they chance it
            }
            if (!chased()) now = now.AddSeconds(Slow(0, 0.8f));
            out_ ??= now;
            float so = 0, stopped = 0;
            for (bool there = false; !there || stopped < leg.Stops; now = now.AddSeconds(step))
            {
                Vector2 at;
                if (leg.Climbs) (at, there) = (Breakout.OnRope(so += step).at, so >= Breakout.ClimbUp);
                else at = JailRuns.Along(leg.Way, so += (dressed ? 3.1f : runs) * step, out there);
                if (there) stopped += step;
                var cops = JailRuns.Cops(now, chases);
                if (dressed && cops.Any(c => Breakout.SeesThrough(c, at, false))) (dressed, known) = (false, true);
                if (dark && !dressed && (lit = Breakout.IsLit(at, now) ? lit + step : 0) > Breakout.LitFor) (lit, sent) = (-3, Go(cops, at, true));
                if (!dressed && !sent && (known || (now - out_.Value).TotalSeconds > missedAfter)) sent = Go(cops, at, false);
                chases.Run(now, dark, cops, dressed ? [] : [(1L, at)], _ => at, p => Jail.IsSolid(p, 0, CopsOpen), _ => caught = true, [(1L, at)], _ => new Looks());
                if (caught) return $"bit {n + 1}{(known ? ", known" : "")}{(leg.Climbs ? ", on the rope" : "")}";
            }
            if (leg.Rings && !chased()) Go(JailRuns.Cops(now, chases), leg.Way[^1], true);
        }
        return null;

        bool Go(List<Officer> cops, Vector2 at, bool anywhere)
        {
            var free = cops.Where(c => (anywhere || JailRound.Hears(c, at)) && !chases.Now.Any(n => n.Officer == c.Id)).ToList();
            if (free.Count == 0) return false;
            chases.Send(free.MinBy(c => Vector2.Distance(new(c.X, c.Z), at)), 1);
            return true;
        }
    }

    static readonly int[] Postered = [.. Enumerable.Range(0, Jail.Cells).Where(Vents.Has)];

    /// <summary>Out from behind the wall and along to one end of Main Street, in bits.</summary>
    static List<Leg> FromVent(int cell, Vector2[] on)
    {
        bool blockA = cell < Jail.Cells / 2, showers = cell % 12 < 6;
        float side = blockA ? -1 : 1, block = 30 * side;
        var closet = On(-23, 10.6f);
        var out_ = Vents.ComesOut(cell);
        Vector2[] door = [On(block + (showers ? -4.7f : 4.7f), 10), On(block + (showers ? -3 : 3), 9.5f)];
        if (blockA && showers) return [new(JailRuns.Path([out_, .. door, On(-26, 10), closet])), new(JailRuns.Path([closet, On(-26, 10), .. on]))];
        return [new(JailRuns.Path([out_, .. door, .. on]))];
    }

    static Leg[] InUniform(int cell)
    {
        bool blockA = cell < Jail.Cells / 2;
        var lockers = Breakout.Lockers + new Vector2(0.4f, -0.45f);
        Vector2 spot = On(-7.5f, -14), visits = On(30, -14.5f);
        // From block A, there's somewhere to stop out of sight on the way.
        List<Leg> legs = blockA ? [.. FromVent(cell, [On(-30, -14.5f), On(-30, -18), On(-14, -18.5f), On(-7.5f, -17.5f), spot]), new(JailRuns.Path(spot, On(-7.5f, -17.5f), On(14, -17.8f), On(39, -18.5f), On(39, -20.6f), lockers), Breakout.ChangeTakes)]
            : [.. FromVent(cell, [visits, On(30, -17.5f), On(39, -18.5f), On(39, -20.6f), lockers])];
        if (!blockA) legs[^1] = legs[^1] with { Stops = Breakout.ChangeTakes };
        legs.Add(new(JailRuns.Path(lockers, On(39, -20.6f), On(39, -18.5f), Jail.LobbyGateAt + new Vector2(0, 1), JailRuns.InLobby, JailRuns.OutFront), Dressed: true));
        return [.. legs];
    }

    static Leg[] OverTheWall(int cell)
    {
        bool blockA = cell < Jail.Cells / 2;
        Vector2[] on = blockA ? [On(-30, -14.5f), On(-30, -18), On(-14, -18.5f), On(-7.5f, -17.5f), On(-7.5f, -14)] : [On(29.6f, -14.5f), On(29.2f, -17), On(14, -17.8f), On(7.5f, -17.3f), On(7.5f, -14)];
        return [.. FromVent(cell, on), new(JailRuns.Path(on[^1], On(4, 3.8f), On(4, 6.5f), On(8, 10.8f), On(8, 13.5f))), new(JailRuns.Path(On(8, 13.5f), On(28, 14.5f)), Rings: true),
            new([.. JailRuns.Path(On(28, 14.5f), On(32, 15), On(29.5f, 18), On(29, 31), Breakout.RopeAt)]), new([Breakout.RopeAt], Climbs: true)];
    }

    static float[] Odds(string what, IReadOnlyList<(string name, Func<int, Random, string> go)> ways, int tries)
    {
        var rates = new float[ways.Count];
        Parallel.For(0, ways.Count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, w =>
        {
            var luck = new Random(w);
            var ends = Enumerable.Range(0, tries).Select(i => ways[w].go(i, luck)).ToList();
            rates[w] = ends.Count(e => e == null) / (float)tries;
            TestContext.Progress.WriteLine($"{what}, {ways[w].name}: {rates[w]:P0}; {string.Join("; ", ends.Where(e => e != null).GroupBy(e => e).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}"))}");
        });
        return rates;
    }

    static (string, Func<int, Random, string>) One(int cell, Func<int, Leg[]> way, bool watched, bool dark)
    {
        var legs = way(cell);
        return ($"cell {Jail.NameOf(cell)}{(watched ? "" : ", just goes")}", (i, luck) => Act(Noon.AddSeconds(i * 7.31), legs, watched, dark, luck, Vents.NoticedAfter));
    }

    [Test]
    public void AUniformWorksForSomebodyWhoKeepsTheirDistance()
    {
        var knows = Odds("uniform", [.. Postered.Select(c => One(c, InUniform, true, false))], 60);
        var goes = Odds("uniform", [.. Postered.Select(c => One(c, InUniform, false, false))], 60);
        TestContext.Progress.WriteLine($"uniform: {knows.Average():P0} knowing when, {goes.Average():P0} just going");
        Assert.That(knows.Average(), Is.InRange(0.4f, 0.88f));
        Assert.That(goes.Average(), Is.LessThan(knows.Average() - 0.15f));
    }

    [Test]
    public void TheWallsARace([Values] bool dark)
    {
        var rates = Odds(dark ? "sheets at night" : "sheets by day", [.. Postered.Select(c => One(c, OverTheWall, true, dark))], 40);
        TestContext.Progress.WriteLine($"sheets: {rates.Average():P0} {(dark ? "at night" : "by day")}");
        Assert.That(rates.Average(), Is.InRange(0.25f, 0.7f));
    }

    [Test]
    public void TheTunnelTakesListening([Values] bool dark)
    {
        const int cell = Jail.Solitary;
        // The odd one's listening for the hatch, and stops. Then it's a look at the light, and off along the back.
        string Go(int i, Random luck)
        {
            float Slow(float least, float most) => least + (float)luck.NextDouble() * (most - least);
            var now = Noon.AddSeconds(i * 7.31);
            float dug = 0, seen = 0, stops = 0;
            bool heard = false;
            for (float step = 0.05f; dug < Vents.Takes(cell); now = now.AddSeconds(step))
            {
                float until = Vents.UntilHatch(now);
                bool coming = until < Vents.HearsThem;
                // Now and then they weren't listening.
                if (coming && !heard) stops = luck.NextDouble() < 0.12 ? 4 : Slow(0.4f, 1.6f);
                heard = coming;
                bool digs = !coming || (stops -= step) > 0;
                if (digs) dug += step;
                if ((seen = digs && until <= 0 ? seen + step : 0) > 0.5f) return "the hatch";
            }
            now = now.AddSeconds(Vents.Long(cell) / Vents.Crawls);
            var way = JailRuns.Path(Vents.ComesOut(cell), On(-52, 38), On(-60, 44));
            float fast = Slow(4.4f, 5.6f), lit = 0;
            for (int waited = 0; dark && waited < 120 && Enumerable.Range(0, 16).Any(s => Breakout.IsLit(JailRuns.Along(way, s * 0.25f * fast, out bool _), now.AddSeconds(s * 0.25 + 0.4))); waited++) now = now.AddSeconds(0.25);
            now = now.AddSeconds(Slow(0, 1.2f));
            float far = 0;
            for (bool there = false; !there; now = now.AddSeconds(0.05))
            {
                var at = JailRuns.Along(way, far += fast * 0.05f, out there);
                if ((lit = dark && Breakout.IsLit(at, now) ? lit + 0.05f : 0) > Breakout.LitFor) return "the light";
            }
            return null;
        }
        var rates = Odds(dark ? "tunnel at night" : "tunnel by day", [("solitary", Go)], 400);
        Assert.That(rates[0], Is.InRange(0.35f, 0.88f));
    }

    /// <summary>Three of them: one blows the wall and gets clear, and one who got in earlier pulls the lever once the cops have run out back.</summary>
    [Test]
    public void AWholeCrewUsuallyDoesIt()
    {
        string Go(int i, int cell, Random luck)
        {
            float Slow(float least, float most) => least + (float)luck.NextDouble() * (most - least);
            var now = Noon.AddSeconds(i * 7.31);
            var chases = new StreetChases();
            var lever = On(0.55f, -9);
            var outs = new[] { (who: 1L, way: JailRuns.Path([Jail.OutsideCell(cell), .. JailRuns.BySide(cell)]), fast: Slow(4.4f, 5.6f), waits: Slow(0.3f, 1.5f)), (who: 2L, way: JailRuns.Path([lever, On(0, -17.5f), .. JailRuns.ByLobby]), fast: Slow(4.4f, 5.6f), waits: 0.8f) };
            foreach (var cop in JailRuns.Cops(now, null)) chases.Send(cop, -1);
            float pulls = Slow(5, 16); // they can't see where the cops have got to from in there, so it's a count, and a guess
            long caught = 0;
            for (float s = 0; s < 70; s += 0.05f, now = now.AddSeconds(0.05))
            {
                var at = outs.ToDictionary(o => o.who, o => JailRuns.Along(o.way, Math.Max(0, s - pulls - o.waits) * o.fast, out bool _));
                var seen = at.Where(a => Jail.IsInside(a.Value) && s > pulls + (a.Key == 2 ? 0 : outs[0].waits)).Select(a => (a.Key, a.Value)).ToList();
                foreach (var chase in chases.Now.Where(c => c.After == -1 && !c.GoingBack && !c.Caught))
                    foreach (var (who, spot) in seen)
                        if (Vector2.Distance(chase.At, spot) < 16 && !StreetChases.Hidden(chase.At, spot, Jail.Building.BlocksSight)) chase.After = who;
                if (s >= pulls && s < pulls + 0.05f) JailRuns.Send(chases, JailRuns.Cops(now, chases), lever, 2);
                chases.Run(now, false, JailRuns.Cops(now, chases), seen, who => who == -1 ? s < Breakout.LooksIntoIt ? Breakout.Hole : null : at[who], p => Jail.IsSolid(p, -1, CopsOpen | Jail.WeakWall), who => caught = who > 0 ? who : caught, seen, _ => new Looks());
                if (caught != 0) return caught == 1 ? "whoever was locked up" : "whoever pulled it";
                if (outs.All(o => (s - pulls - o.waits) * o.fast > JailRuns.Long(o.way))) return null;
            }
            return null;
        }
        var rates = Odds("a crew", [.. new[] { 1, 4, 7, 10, 13, 16, 19, 22 }.Select(c => ($"cell {Jail.NameOf(c)}", (Func<int, Random, string>)((i, luck) => Go(i, c, luck))))], 40);
        TestContext.Progress.WriteLine($"a crew: {rates.Average():P0}");
        Assert.That(rates.Average(), Is.InRange(0.5f, 0.9f));
    }

    // The server

    static JsonElement Here(Player p, Vector2 at, bool busy = false, float y = 0)
    {
        var (along, left) = Road.From(at.X, at.Y);
        return p.Need("POST", "/street/here", new { how = "foot", time = Environment.TickCount64 / 1000.0, x = along, y, z = left, yaw = 90, pitch = 0, flags = busy ? (int)RobberFlags.Swinging : 0, vanX = 40, vanZ = -3, vanYaw = 90, moves = 0 });
    }

    static JsonElement? Part(JsonElement here, string name) => here.GetProperty(name) is { ValueKind: JsonValueKind.Object } part ? part : null;
    static JsonElement? Cell(JsonElement here) => Part(here, "cell");
    static JsonElement Station(Player p, Vector2 at) => Part(Here(p, at), "station").Value;
    static (int status, string text) Try(Player p, string what) => p.Ask("POST", "/station/open", new { what });
    static readonly Vector2 AtLever = On(0.55f, -9), Outback = On(12, 34.2f);
    static bool Quiet(Vector2 at) => !JailRuns.Notices(DateTime.UtcNow, at) && !JailRuns.Notices(DateTime.UtcNow.AddSeconds(0.7), at);

    static void Wait(Func<bool> until, double most, string why)
    {
        for (var began = Stopwatch.StartNew(); !until(); Thread.Sleep(50)) Assert.That(began.Elapsed.TotalSeconds, Is.LessThan(most), why);
    }

    /// <summary>Somebody in cell B11, somebody in with nothing to do with them, and somebody who's free with this on their belt.</summary>
    static (Player boss, Player other, Player free) Arrested(TestServer server, string belt = "", int cell = 22)
    {
        var (boss, other, free) = (server.Join("Locked up"), server.Join("Stranger"), server.Join("Out there"));
        Here(free, Vector2.Zero);
        server.Stop();
        server.Sql("INSERT INTO lockup VALUES ($0, 150, 0, $1, 0, 100)", boss.Id, cell);
        server.Sql("INSERT INTO lockup VALUES ($0, 150, 0, 2, 0, 100)", other.Id);
        if (belt != "") server.Sql("UPDATE money SET belt = $0 WHERE account = $1", belt, free.Id);
        server.Start();
        return (boss, other, free);
    }

    /// <summary>Out of B11 with nobody any the wiser, for a while.</summary>
    static void PickOut(Player boss)
    {
        // One who'd come after them sees further than one who'd notice them at the lock.
        var hall = Jail.OutsideCell(22);
        bool Clear(DateTime when) => !JailRuns.Cops(when, null).Any(c => new Vector2(c.X, c.Z) is var cop && Vector2.Distance(cop, hall) < 25 &&
            Vector2.Dot(hall - cop, new(MathF.Sin(c.Yaw * MathF.PI / 180), MathF.Cos(c.Yaw * MathF.PI / 180))) > 0 && !StreetChases.Hidden(cop, hall, Jail.Building.BlocksSight));
        Wait(() => Cell(Here(boss, Jail.AtLock(22), Quiet(Jail.AtLock(22)))).Value.GetProperty("open").GetBoolean(), 80, "never got it open");
        // Still playing while they wait for it: go quiet for ten seconds, and that's quitting, which shuts the cell again.
        Wait(() => Here(boss, Jail.InCell(22, 0)).ValueKind == JsonValueKind.Object && Clear(DateTime.UtcNow) && Clear(DateTime.UtcNow.AddSeconds(0.7)), 40, "never clear");
        Here(boss, hall);
    }

    /// <summary>The quickest way out of a cell, with whoever pulled the lever gone again.</summary>
    static void PullLever(Player free)
    {
        Wait(() => Quiet(AtLever), 60, "never quiet");
        Here(free, AtLever);
        Assert.That(Try(free, "lever").status, Is.EqualTo(204));
        Here(free, Road.At(400, 4));
    }

    // Quitting, and bad connections

    static readonly Vector2 AtDoor = On(0, -32.5f), GotOut = On(0, -55);

    /// <summary>The lock's open, and they're still in the cell.</summary>
    static void Unlock(Player boss) => Wait(() => Cell(Here(boss, Jail.AtLock(22), Quiet(Jail.AtLock(22)))).Value.GetProperty("open").GetBoolean(), 80, "never got it open");

    /// <summary>Where somebody out front sees them, if they do.</summary>
    static Vector2? SeenFrom(Player free) => Here(free, On(6, -45)).GetProperty("others").EnumerateArray().Where(o => o.GetProperty("how").GetString() == "foot")
        .Select(o => (Vector2?)Road.At(o.GetProperty("x").GetSingle(), o.GetProperty("z").GetSingle())).FirstOrDefault();

    [Test]
    public void ABadConnectionDoesntUndoARealEscape()
    {
        using var server = new TestServer();
        var (boss, _, free) = Arrested(server);
        Here(boss, Vector2.Zero);
        Unlock(boss);
        // Not with a cop near enough to catch them while nobody's hearing from them.
        bool Far(double s) => JailRuns.Cops(DateTime.UtcNow.AddSeconds(s), null).All(c => Vector2.Distance(new(c.X, c.Z), AtDoor) > 28);
        Wait(() => Here(boss, Jail.InCell(22, 0)).ValueKind == JsonValueKind.Object && Far(0) && Far(4), 40, "never clear");
        Here(boss, AtDoor);
        Thread.Sleep(4200);
        for (int i = 0; i < 5; i++, Thread.Sleep(100)) Here(boss, GotOut);
        Assert.That(SeenFrom(free) is { } at ? Vector2.Distance(at, GotOut) : 1000, Is.LessThan(2), "they're back in the cell");
    }

    [Test]
    public void NobodySkipsTheWayOutByGoingQuiet()
    {
        using var server = new TestServer();
        var (boss, _, free) = Arrested(server);
        Here(boss, GotOut); // what their game says before the cell's open doesn't count either
        Unlock(boss);
        Here(boss, Jail.OutsideCell(22));
        Thread.Sleep(4200);
        for (int i = 0; i < 20; i++, Thread.Sleep(100)) Here(boss, GotOut);
        Assert.That(SeenFrom(free) is { } at ? Vector2.Distance(at, GotOut) : 1000, Is.GreaterThan(10), "nobody runs that far in four seconds");
        Assert.That(server.Said, Does.Not.Contain("got away"));
    }

    [Test]
    public void OnlyARunThroughOpenGatesIsBelieved()
    {
        const int open = Jail.LobbyGate | Jail.SideDoors;
        foreach (int cell in new[] { 1, 7, 22 })
            foreach (bool lobby in new[] { true, false })
            {
                var way = JailRuns.Path([Jail.AtLock(cell), .. lobby ? JailRuns.ByLobby : JailRuns.BySide(cell)]);
                for (float far = 0; far < JailRuns.Long(way); far += 2)
                    for (int s = 1; s <= 9; s += 2)
                    {
                        var (from, to) = (JailRuns.Along(way, far, out _), JailRuns.Along(way, far + s * 5.5f, out bool done));
                        if (done) break;
                        Assert.That(JailReach.CouldHave(from, to, s, 1 << cell, open), $"{Jail.NameOf(cell)}, {far} m along, {s} seconds");
                        if (Jail.IsRestricted(from) && !Jail.IsInside(to)) Assert.That(JailReach.CouldHave(from, to, s, 1 << cell, 0), Is.False, "through a shut gate");
                    }
                Assert.That(JailReach.CouldHave(Jail.InCell(cell, 0), GotOut, 10, 0, open), Is.False, "through the bars");
            }
        Assert.That(JailReach.CouldHave(AtDoor, GotOut, 4.2, 0, 0));
        Assert.That(JailReach.CouldHave(AtDoor, GotOut, 1, 0, 0), Is.False, "too fast");
    }

    [Test]
    public void TheJailGoesOnWithoutSomebodyWhoQuits()
    {
        using var server = new TestServer();
        var (boss, _, free) = Arrested(server);
        Here(boss, Vector2.Zero);
        PickOut(boss);
        JsonElement Now() => Station(free, Jail.WayOut + new Vector2(0, -4));
        Assert.That(Now().GetProperty("cells").GetInt32(), Is.EqualTo(1 << 22));
        Wait(() => Now().GetProperty("cells").GetInt32() == 0, 20, "their cell's never shut");
        for (var began = Stopwatch.StartNew(); began.Elapsed.TotalSeconds < Jail.NoticedAfter; Thread.Sleep(500)) Assert.That(Now().GetProperty("alarm").GetBoolean(), Is.False, "nobody's out");
        Assert.That(Cell(Here(boss, Vector2.Zero)).Value.GetProperty("open").GetBoolean(), Is.False, "and they're still locked up");
    }

    [Test]
    public void TheLeverDoesntOpenACellForGood()
    {
        using var server = new TestServer();
        var (boss, _, free) = Arrested(server);
        Thread.Sleep(10500); // neither of them's playing
        PullLever(free);
        for (var began = Stopwatch.StartNew(); began.Elapsed.TotalSeconds < Breakout.CellsStayOpen + 1; Thread.Sleep(1000)) Here(free, Road.At(400, 4));
        Assert.That(Station(free, Jail.WayOut + new Vector2(0, -4)).GetProperty("cells").GetInt32(), Is.Zero);
        Assert.That(Cell(Here(boss, Vector2.Zero)).Value.GetProperty("open").GetBoolean(), Is.False);
    }

    [Test]
    public void TheLeverOpensEverybodysCell()
    {
        using var server = new TestServer();
        var (boss, other, free) = Arrested(server);
        foreach (var p in new[] { boss, other }) Here(p, Vector2.Zero);
        Here(free, On(0, -20));
        Assert.That(Try(free, "lever").text, Does.Contain("too far"));
        Assert.That(Try(boss, "lever").text, Does.Contain("locked up"));
        Wait(() => Quiet(AtLever), 60, "never quiet");
        Here(free, AtLever);
        Assert.That(Try(free, "lever").status, Is.EqualTo(204));
        Assert.That(Try(free, "lever").text, Does.Contain("so soon"));
        foreach (var p in new[] { boss, other }) Assert.That(Cell(Here(p, Vector2.Zero)).Value.GetProperty("by").GetString(), Is.EqualTo("Out there"), "strangers too");
        var station = Station(free, AtLever);
        Assert.That((station.GetProperty("cells").GetInt32(), station.GetProperty("alarm").GetBoolean(), station.GetProperty("lever").GetBoolean()), Is.EqualTo(((1 << Jail.Cells) - 1, true, false)));
    }

    [Test]
    public void AUniformGetsYouPastTheDesk()
    {
        using var server = new TestServer();
        var (boss, other, free) = Arrested(server);
        PickOut(boss);
        var spot = Breakout.Lockers;
        float changed = 0;
        // Whoever the lever brought has to have gone home first.
        Wait(() =>
        {
            var here = Here(boss, spot, Quiet(spot));
            Assert.That(Cell(here).Value.GetProperty("open").GetBoolean(), "caught");
            return (changed = Cell(here).Value.GetProperty("changed").GetSingle()) >= 1;
        }, 60, "never got changed");
        string Seen() => Here(free, spot + new Vector2(3, -3)).GetProperty("others").EnumerateArray().Single(o => o.GetProperty("how").GetString() == "foot").GetProperty("outfit").GetString();
        Assert.That(Seen(), Is.AnyOf("male_police_officer_1", "female_police_officer_1"));
        Assert.That(Outfits.Worn(Seen()), Is.EqualTo(Seen()));
        Here(free, Road.At(400, 4));

        // At a walk, all the way out, starting when nobody's going to be near enough to know their face.
        var way = JailRuns.Path(spot, On(39, -20.6f), On(39, -18.5f), Jail.LobbyGateAt + new Vector2(0, 1), JailRuns.InLobby, JailRuns.OutFront, On(0, -38));
        const float walks = 3;
        Wait(() =>
        {
            Here(boss, spot);
            var now = DateTime.UtcNow;
            for (float s = 0; s < JailRuns.Long(way) / walks; s += 0.2f)
                if (JailRuns.Cops(now.AddSeconds(s), null).Any(c => Vector2.Distance(new(c.X, c.Z), JailRuns.Along(way, s * walks, out bool _)) < 5)) return false;
            return true;
        }, 100, "never a good moment");
        var began = Stopwatch.StartNew();
        bool gate = false, done = false;
        JsonElement last = default;
        while (!done)
        {
            var at = JailRuns.Along(way, (float)began.Elapsed.TotalSeconds * walks, out done);
            last = Here(boss, at);
            Assert.That(Cell(last)?.GetProperty("known").GetBoolean() != true, $"found out at {at - Jail.Building.Middle}");
            Assert.That(last.GetProperty("heat").GetInt32(), Is.LessThan(3), $"after them at {at - Jail.Building.Middle}");
            if (!gate && Vector2.Distance(at, Jail.LobbyGateAt) < 2) gate = Try(boss, "gate").status == 204;
            Thread.Sleep(100);
        }
        Assert.That(gate);
        Wait(() => Cell(last = Here(boss, On(0, -39))) == null, 10, "they never got away");
        Assert.That(server.Said, Does.Contain("got into a uniform").And.Contain("got away"));
        var home = Here(free, On(3, -42)).GetProperty("others").EnumerateArray().Single(o => o.GetProperty("how").GetString() == "foot").GetProperty("outfit").GetString();
        Assert.That(home, Does.Not.Contain("police").And.Not.Contain("inmate"), "it never leaves the building");
    }

    [Test]
    public void RunningInAUniformGivesItAway()
    {
        using var server = new TestServer();
        var (boss, _, free) = Arrested(server);
        PickOut(boss);
        Wait(() => Cell(Here(boss, Breakout.Lockers, Quiet(Breakout.Lockers))).Value.GetProperty("changed").GetSingle() >= 1, 60, "never got changed");
        // Up and down the lobby at a sprint, in front of the desk.
        var began = Stopwatch.StartNew();
        Wait(() => Cell(Here(boss, On(MathF.Sin((float)began.Elapsed.TotalSeconds * 2) * 4, -24))) is not { } cell || cell.GetProperty("known").GetBoolean() || !cell.GetProperty("open").GetBoolean(), 10, "nobody minded");
        Assert.That(server.Said, Does.Contain("saw through"));
    }

    [Test]
    public void TheSheetsGetYouOverTheWall()
    {
        using var server = new TestServer();
        var (boss, other, free) = Arrested(server);
        foreach (var p in new[] { boss, other }) Here(p, Vector2.Zero);
        // Tied by the bunk, while nobody's looking in.
        var bunk = Jail.AtLock(22);
        for (float x = -1.5f; x <= 1.5f; x += 0.1f)
            for (float z = -1.5f; z <= 1.5f; z += 0.1f)
                if (Jail.Seat(22, 0) + new Vector2(x, z) is var by && Vector2.Distance(by, Jail.Seat(22, 0)) < 1.3f && Vector2.Distance(by, Jail.CellGate(22)) > Jail.PickReach && Vector2.Distance(by, Vents.Hole(22)) > Vents.Reach + 0.2f && Jail.IsInCell(22, by) && !Jail.IsSolid(by, 0, 0)) bunk = by;
        Wait(() => Cell(Here(boss, bunk, Quiet(bunk))).Value.GetProperty("rope").GetBoolean(), 60, "never got them tied");
        PullLever(free);
        Here(boss, Jail.OutsideCell(22));
        Here(other, Jail.OutsideCell(2));
        // Nobody's over it who hasn't been up it.
        Assert.That(Cell(Here(other, Breakout.RopeEnds)).Value.GetProperty("open").GetBoolean());
        Assert.That(server.Said, Does.Not.Contain("got away"));
        Here(other, Breakout.RopeAt);
        Assert.That(Try(other, "rope").text, Does.Contain("need a rope"));
        Here(boss, Breakout.RopeAt);
        Assert.That(Try(boss, "rope").status, Is.EqualTo(204));
        Assert.That(Station(other, Breakout.RopeAt + new Vector2(3, 0)).GetProperty("rope").GetBoolean(), "it's there for everybody");
        var began = Stopwatch.StartNew();
        bool caught = false;
        Wait(() =>
        {
            float so = (float)began.Elapsed.TotalSeconds;
            var (at, y) = Breakout.OnRope(Math.Min(so, Breakout.ClimbTakes));
            var cell = Cell(Here(boss, at, false, y));
            caught |= cell?.GetProperty("open").GetBoolean() == false;
            return cell == null || caught;
        }, 40, "still up there");
        // The lever had them both out after somebody, so it can go either way. What can't happen is neither.
        Assert.That(caught || server.Said.Contains("got away"));
        TestContext.Progress.WriteLine(caught ? "over the wall: caught" : "over the wall: got away");
    }

    [Test]
    public void ThreeTimesPutsYouInSolitaryAndTheresATunnel()
    {
        using var server = new TestServer();
        var (boss, _, free) = Arrested(server);
        JsonElement told = default;
        Wait(() => (told = Cell(Here(boss, Jail.AtLock(22), JailRuns.Notices(DateTime.UtcNow, Jail.AtLock(22)))).Value).GetProperty("cell").GetInt32() == Jail.Solitary, 150, "never moved");
        Assert.That((told.GetProperty("fine").GetInt32(), told.GetProperty("tries").GetInt32()), Is.EqualTo((375, 0)), "two and a half times what it was");
        PullLever(free);
        var start = Vents.StartsAt(Jail.Solitary);
        Assert.That(Cell(Here(boss, start)).Value.GetProperty("open").GetBoolean(), Is.False, "not even the lever");
        server.Stop();
        server.Start();
        Assert.That(Cell(Here(boss, start)).Value.GetProperty("cell").GetInt32(), Is.EqualTo(Jail.Solitary), "still, after a restart");

        // Dig until somebody looks in, once, to see that it's filled in again.
        float dug = 0;
        Wait(() => (dug = Cell(Here(boss, start, Vents.UntilHatch(DateTime.UtcNow) > 0.5f)).Value.GetProperty("dug").GetSingle()) > 0.05f, 20, "never started");
        Wait(() => (told = Cell(Here(boss, start, true)).Value).GetProperty("dug").GetSingle() == 0, 40, "nobody looked in");
        Assert.That((told.GetProperty("fine").GetInt32(), told.GetProperty("cell").GetInt32()), Is.EqualTo((375, Jail.Solitary)), "it's no dearer in there");
        Wait(() => Cell(Here(boss, start, Vents.UntilHatch(DateTime.UtcNow) > 0.4f)).Value.GetProperty("dug").GetSingle() >= 1, 90, "never dug through");
        var began = Stopwatch.StartNew();
        float deep = 0;
        Wait(() =>
        {
            var here = Here(boss, Vents.At(Jail.Solitary, Math.Min(Vents.Long(Jail.Solitary), (float)began.Elapsed.TotalSeconds * Vents.Crawls)).at);
            deep = Math.Min(deep, Cell(here)?.GetProperty("under").GetSingle() ?? 0);
            return Cell(here)?.GetProperty("open").GetBoolean() != false;
        }, 30, "never came out");
        Assert.That(deep, Is.LessThan(-1));
        Wait(() => Cell(Here(boss, On(-48, 60))) == null, 20, "never got away");
        Assert.That(server.Said, Does.Contain("got away"));
    }

    [Test]
    public void WhatACrewBringsOpensThingsAndTheyShutAgain()
    {
        using var server = new TestServer();
        var (boss, other, free) = Arrested(server, "charge 1,wire_cutters 1,lock_picks 1");
        int Gates(Vector2 at) => Station(free, at).GetProperty("gates").GetInt32();
        Here(free, On(12, 31.5f));
        Assert.That(Try(free, Breakout.Charge).text, Does.Contain("too far"), "not from inside");
        Here(free, Outback);
        Assert.That(Try(free, Breakout.Charge).status, Is.EqualTo(204));
        Assert.That(Try(free, Breakout.Charge).text, Does.Contain("one on it already"));
        var station = Station(free, Outback);
        Assert.That(station.GetProperty("fuse").GetSingle(), Is.InRange(8, 10));
        Assert.That(station.GetProperty("gates").GetInt32() & Jail.WeakWall, Is.Zero, "not yet");
        Wait(() => (Gates(Outback) & Jail.WeakWall) != 0, 12, "it was a dud");
        Assert.That(server.Sql("SELECT belt FROM money WHERE account = $0", free.Id)[0][0].ToString(), Does.Not.Contain("charge"));
        Wait(() => server.Said.Contains("blew up"), 3, "nobody heard it");

        Here(free, On(12, 28));
        Assert.That(Try(free, Breakout.Snip).status, Is.EqualTo(204));
        Here(free, On(30, 11));
        Assert.That(Try(free, "north b").status, Is.EqualTo(204));
        Here(free, On(-12, 17));
        Assert.That(Try(free, Breakout.YardGate).text, Does.Contain("need a set").Or.Contain("need"), "that was the only one");
        Here(free, On(41.5f, 14.8f));
        Assert.That(Try(free, Breakout.Breaker).status, Is.EqualTo(204));
        Assert.That(Try(free, Breakout.Breaker).text, Does.Contain("taped"));
        station = Station(free, Road.At(Jail.VanAlong, 4));
        Assert.That(station.GetProperty("dark").GetSingle(), Is.InRange(55, 60));
        Assert.That(station.GetProperty("gates").GetInt32() & (Jail.WeakWall | Jail.CutFence | Jail.NorthGateB), Is.EqualTo(Jail.WeakWall | Jail.CutFence | Jail.NorthGateB));
        Wait(() => (Gates(Road.At(Jail.VanAlong, 4)) & Jail.NorthGateB) == 0, 60, "they never shut the gate");
    }
}
