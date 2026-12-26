using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;
using static WhileYouWereOut.Tests.EverythingOnTests;

namespace WhileYouWereOut.Tests;

static class Called
{
    public static readonly ConcurrentDictionary<Player, string> Names = [];
    static readonly ConcurrentDictionary<Player, int> Moves = [];

    extension(Player p)
    {
        public string Name => Names[p];

        /// <summary>What they say to the street, going along with wherever the server's put their van.</summary>
        public JsonElement Says(string how, Vector2 van, float yaw)
        {
            var (along, left) = Road.From(van.X, van.Y);
            JsonElement Say() => p.Need("POST", "/street/here", new { how, time = Environment.TickCount64 / 1000.0, x = along, y = 0, z = left, yaw, pitch = 0, flags = 0, vanX = along, vanZ = left, vanYaw = yaw, moves = Moves.GetValueOrDefault(p) });
            var here = Say();
            if (Get(here, "put") is not { } put || put.GetProperty("moves").GetInt32() is var moves && moves == Moves.GetValueOrDefault(p)) return here;
            Moves[p] = moves;
            return Say();
        }
    }
}

/// <summary>Whole crews that run into trouble, with everything switched on and the rest of the street walking around. (docs/plan-seamless.md)</summary>
public sealed class CrewTroubleTests
{
    /// <summary>Somebody standing outside the house who writes down what becomes of everybody in one crew.</summary>
    sealed class Watcher(Player who, Vector2 at)
    {
        public readonly Dictionary<int, string> Crew = [];
        public readonly ConcurrentQueue<string> Diary = [], Wrong = [];
        readonly Dictionary<int, (string how, Vector2 at)> _last = [];
        readonly Stopwatch _clock = Stopwatch.StartNew();

        bool _off;

        /// <summary>From here on they're only being put places.</summary>
        public void Stop() => Volatile.Write(ref _off, true);

        /// <summary>All the time, whatever they're up to.</summary>
        public void Watch(Func<bool> done)
        {
            while (!done() && !Volatile.Read(ref _off))
            {
                try { Look(); }
                catch (Exception e) { Wrong.Enqueue("the watcher: " + e.Message.Split('\n')[0]); }
                Thread.Sleep(80);
            }
        }

        void Look()
        {
            var here = Here(who, "foot", at, 0);
            var bodies = Bodies(here);
            foreach (var (key, name) in Crew)
            {
                var them = here.GetProperty("others").EnumerateArray().Where(o => o.GetProperty("key").GetInt32() == key).ToList();
                int dead = bodies.Count(b => b.GetProperty("key").GetInt32() == key);
                string how = them.Count == 0 ? dead > 0 ? "body" : "gone" : them[0].GetProperty("how").GetString();
                string says = $"{_clock.Elapsed.TotalSeconds,5:0.0} {name}";
                if (them.Count > 1 || dead > 1 || dead == 1 && them.Count == 1 && how != "in") Wrong.Enqueue($"{says} is there {them.Count} times, and dead {dead} times");
                var stands = them.Count == 0 ? default : how == "van" ? Road.At(them[0].GetProperty("vanX").GetSingle(), them[0].GetProperty("vanZ").GetSingle()) : Road.At(them[0].GetProperty("x").GetSingle(), them[0].GetProperty("z").GetSingle());
                bool had = _last.TryGetValue(key, out var was);
                string more = them.Count == 0 ? "" : $" seat {them[0].GetProperty("seat").GetInt32()}{(them[0].GetProperty("away").GetBoolean() ? " quit" : "")}{(them[0].GetProperty("taken").GetInt32() is not 0 and var car ? $" car {car}" : "")}";
                if (had && was.how.Split(' ')[0] is "foot" or "van" or "ride" && how == "gone" && Vector2.Distance(was.at, at) < 110 && Vector2.Distance(was.at, Jail.WayOut) > 30)
                    Wrong.Enqueue($"{says} vanished {Vector2.Distance(was.at, at):0} m away, last seen as {was.how}");
                if (had && was.how == "gone" && how != "gone") Wrong.Enqueue($"{says} was missing, and is back as {how}, {Vector2.Distance(stands, at):0} m off");
                if (!had || was.how != how + more) Diary.Enqueue($"{says}: {how}{more} {(how == "gone" ? "" : $"{Vector2.Distance(stands, at):0} m off")}");
                _last[key] = (how + more, how == "gone" ? was.at : stands);
            }
        }
    }

    static bool IsOver(Body body) => body.Heard.Exists(l => l.StartsWith("over "));
    static bool IsHeld(JsonElement here) => Get(here, "cell") != null || Get(here, "ride") != null;
    static bool IsWalked(JsonElement here) => here.GetProperty("walks").EnumerateArray().Any(w => w.GetProperty("mine").GetBoolean());
    static JsonElement Money(Player p) => p.Need("GET", "/money");
    static string Leader(Player p) => string.Join("+", p.Need("GET", "/crew").GetProperty("crew").GetProperty("members").EnumerateArray().Where(m => m.GetProperty("leader").GetBoolean()).Select(m => m.GetProperty("name").GetString()));

    /// <summary>One crew, on one job, and everything they need to keep saying while something else goes on.</summary>
    sealed class Gang(TestServer server, Player[] crew, Player owner, Watcher watcher, List<string> log)
    {
        public readonly Player[] Crew = crew;
        public readonly Vector2 At = Parking.Outside(owner.Lot).at;
        public readonly float Yaw = Parking.Outside(owner.Lot).yaw;
        public readonly Body[] Bodies = new Body[crew.Length];
        public readonly HashSet<int> Quit = [];
        public readonly TestServer Server = server;
        public Player Owner => owner;
        public void Say(string what) => log.Add(what);
        public void Wrong(string what) => watcher.Wrong.Enqueue(what);
        public Vector2 Down(float along) => Road.OutOfLot(owner.Lot, along, -5.5f);

        public void GoIn()
        {
            for (int i = 0; i < Crew.Length; i++)
            {
                Crew[i].Says("foot", At, Yaw);
                Bodies[i] = Crew[i].Rob(owner);
                Crew[i].Says("in", At, Yaw);
            }
        }

        /// <summary>Everybody but these says they're where they were.</summary>
        public void Idle(params int[] but)
        {
            for (int i = 0; i < Crew.Length; i++)
            {
                if (Quit.Contains(i) || but.Contains(i)) continue;
                if (!IsOver(Bodies[i]) && !Lost.ContainsKey(i)) Tell(i, InVan.Contains(i) ? ["sit 0.066", "sit 0.066"] : [Still(Bodies[i]), Still(Bodies[i])]);
                Crew[i].Says("in", At, Yaw);
            }
        }

        /// <summary>Why it's over for them, if the server's called it off.</summary>
        public readonly Dictionary<int, string> Lost = [];

        void Tell(int who, params string[] lines)
        {
            using var _ = new NUnit.Framework.Internal.TestExecutionContext.IsolatedContext();
            try { Bodies[who].Send(lines); }
            catch (AssertionException e) { Lost[who] = e.Message.Split('\n')[0].Trim(); }
        }

        static string Still(Body b) => FormattableString.Invariant($"move 0.066 {b.At.X:0.###} {b.At.Y:0.###} {b.At.Z:0.###} 0 0 0");
        public readonly HashSet<int> InVan = [];

        public bool GetIn(int who, int seat)
        {
            bool yes = !Bodies[who].Send("getin " + seat).Exists(l => l.StartsWith("back "));
            if (yes) InVan.Add(who);
            return yes;
        }

        /// <summary>A cop after them, or one more if there's one already.</summary>
        public void Cop(int who) => Say($"cop for {Crew[who].Name}: {Crew[who].Need("POST", "/operator/test", new { what = "cop", kind = (string)null, n = 0, on = true }).GetProperty("said").GetString()}");

        public void Until(Func<bool> done, float seconds, string or, params int[] but)
        {
            for (var waited = Stopwatch.StartNew(); !done(); Thread.Sleep(135))
            {
                if (waited.Elapsed.TotalSeconds > seconds)
                {
                    Wrong(or);
                    return;
                }
                Idle(but);
            }
        }

        public void For(float seconds, Action also = null, params int[] but)
        {
            for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < seconds; Thread.Sleep(100))
            {
                also?.Invoke();
                Idle(but);
            }
        }

        public bool DriveOff(int who) => DriveAwayTests.DriveOff(Bodies[who], _ => Idle(who)).Exists(l => l.StartsWith("over Escaped"));
        public string Ended(int i) => $"{Crew[i].Name}: {Bodies[i].Heard.FindLast(l => l.StartsWith("over "))?.Trim() ?? (Lost.TryGetValue(i, out string why) ? why : "still on it")}";

        /// <summary>Whoever's locked up pays, everybody comes back out on the street, and then the whole crew can go and rob somebody else.</summary>
        public void CleanUp(Player next)
        {
            watcher.Stop();
            for (int i = 0; i < Crew.Length; i++)
            {
                var me = Crew[i];
                var waited = Stopwatch.StartNew();
                bool paid = false, was = false;
                for (JsonElement here; IsHeld(here = me.Says("foot", was ? Jail.WayOut : At, Yaw)) || IsWalked(here); Thread.Sleep(200))
                {
                    was = true;
                    if (!paid) paid = me.Ask("POST", "/station/pay").status == 204;
                    if (waited.Elapsed.TotalSeconds <= 170) continue;
                    Wrong($"{me.Name} is stuck locked up. Paid: {paid}");
                    break;
                }
                if (was) Say($"{me.Name} was locked up, and out after {waited.Elapsed.TotalSeconds:0} s");
            }
            string leads = Leader(Crew[0]);
            if (leads.Contains('+') || leads == "") Wrong($"led by \"{leads}\"");
            foreach (var p in Crew.Skip(1)) if (Leader(p) != leads) Wrong($"{p.Name} thinks {Leader(p)} leads, and {Crew[0].Name} thinks {leads}");
            Say($"{leads} leads");
            var (at, yaw) = Parking.Outside(next.Lot);
            foreach (var p in Crew.OrderByDescending(p => leads.StartsWith(p.Name + "#") || leads == p.Name))
            {
                (int status, string text) said = default;
                for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 75; Thread.Sleep(500))
                {
                    foreach (var other in Crew) other.Says("foot", at, yaw);
                    said = p.Ask("POST", $"/street/{next.Lot}/rob");
                    if (said.status == 200) break;
                }
                if (said.status != 200) Wrong($"{p.Name} can't rob anybody: {said.status} {said.text}");
            }
        }

        /// <summary>Whoever has the van unloads it, and everybody gets what they should.</summary>
        public void Unload(int who, int[] shares, int worth)
        {
            watcher.Stop();
            foreach (var p in Crew) Money(p);
            int[] Has() => [.. Crew.Select(p => Money(p) is var m ? m.GetProperty("bank").GetInt32() + m.GetProperty("vault").GetInt32() - m.GetProperty("debt").GetInt32() : 0)];
            var before = Has();
            (int status, string text) said = default;
            for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 60; Thread.Sleep(500))
            {
                int unit = Crew[who].Says("foot", At, Yaw).GetProperty("unit").GetInt32();
                var door = StorageLot.Doorstep(Math.Max(0, unit - 1));
                Crew[who].Says("foot", new Vector2(door.X, door.Z), 0);
                said = Crew[who].Ask("POST", "/money", new { what = "unload", amount = 1 });
                if (said.status == 200) break;
            }
            if (said.status != 200) Wrong($"{Crew[who].Name} couldn't unload: {said.text}");
            var got = Has().Zip(before, (now, then) => now - then).ToArray();
            Say($"unloaded ${worth}, and got {string.Join(", ", Crew.Select((p, i) => $"{p.Name} ${got[i]}"))}");
            for (int i = 0; i < Crew.Length; i++)
            {
                int should = shares.Contains(i) ? worth / shares.Length + (i == who ? worth % shares.Length : 0) : 0;
                if (got[i] != should) Wrong($"{Crew[i].Name} got ${got[i]}, and should've got ${should}");
            }
        }

        public int InVanWorth() => Convert.ToInt32(Server.Sql("SELECT COALESCE(SUM(worth), 0) FROM crew_haul WHERE leader IN (" + string.Join(",", Crew.Select(p => p.Id)) + ")")[0][0]);
        public string VanOwners() => string.Join(",", Server.Sql("SELECT DISTINCT leader FROM crew_haul WHERE leader IN (" + string.Join(",", Crew.Select(p => p.Id)) + ")").Select(r => Crew.Single(p => p.Id == Convert.ToInt64(r[0])).Name));
    }

    static void LeaderArrested(Gang g)
    {
        g.GoIn();
        DriveAwayTests.WithJewelry(g.Bodies[0]);
        g.Bodies[0].Send("pockets");
        DriveAwayTests.ToTheVan(g.Bodies[1]);
        if (!g.GetIn(0, 0) || !g.GetIn(1, 1)) g.Wrong("couldn't get in");
        g.Cop(0);
        g.Until(() => IsOver(g.Bodies[0]), 60, "nobody came for the leader");
        g.For(0.5f);
        g.Say(string.Join(", ", Enumerable.Range(0, g.Crew.Length).Select(g.Ended)));
        int driver = Enumerable.Range(1, g.Crew.Length - 1).FirstOrDefault(i => !IsOver(g.Bodies[i]));
        if (driver == 0)
        {
            g.Say("they were all caught, so nobody drove off");
            return;
        }
        if (g.InVan.Remove(driver)) g.Bodies[driver].Send("getout");
        else DriveAwayTests.ToTheVan(g.Bodies[driver]);
        if (!g.GetIn(driver, 0)) g.Wrong($"{g.Crew[driver].Name} couldn't take the wheel");
        bool off = g.DriveOff(driver);
        g.Say($"{g.Crew[driver].Name} drove off: {off}. In the van: ${g.InVanWorth()}, {g.VanOwners()}'s");
        if (!off) return;
        g.Crew[driver].Says("van", g.Down(-8), g.Yaw);
        if (g.VanOwners() != g.Crew[driver].Name) g.Wrong($"the van's {g.VanOwners()}'s, and {g.Crew[driver].Name} drove it off");
        if (!Leader(g.Crew[driver]).StartsWith(g.Crew[driver].Name)) g.Wrong($"{Leader(g.Crew[driver])} leads");
        // Whoever's left is on foot, and gives up.
        for (int i = 1; i < g.Crew.Length; i++)
            if (i != driver && !IsOver(g.Bodies[i])) g.Crew[i].Ask("DELETE", g.Bodies[i].Path);
        g.Unload(driver, [.. Enumerable.Range(0, g.Crew.Length)], g.InVanWorth());
    }

    static void LeftBehind(Gang g)
    {
        g.GoIn();
        DriveAwayTests.WithJewelry(g.Bodies[0]);
        g.Bodies[0].Send("pockets");
        DriveAwayTests.ToTheVan(g.Bodies[1]);
        if (!g.GetIn(0, 0) || !g.GetIn(1, 1)) g.Wrong("couldn't get in");
        if (!g.DriveOff(0)) g.Wrong("the leader couldn't drive off");
        g.Say($"in the van: ${g.InVanWorth()}, {g.VanOwners()}'s");
        int leash = 0;
        var far = g.Down(-80);
        g.For(26, () =>
        {
            leash = Math.Max(leash, g.Crew[0].Says("van", far, g.Yaw).GetProperty("leash").GetInt32());
            g.Crew[1].Says("ride", far, g.Yaw);
        }, 0, 1);
        if (leash < 10) g.Wrong($"nobody was told to come back: {leash}");
        int seat = g.Crew[1].Says("foot", far, g.Yaw).GetProperty("seat").GetInt32();
        if (seat != 1) g.Wrong($"{g.Crew[1].Name} should be up front, and is in seat {seat}");
        g.For(1, null, 0, 1);
        if (!g.Lost.ContainsKey(2)) g.Wrong("whoever was left behind is still on it");
        g.Say(string.Join(", ", Enumerable.Range(0, g.Crew.Length).Select(g.Ended)) + $". In the van afterward: ${g.InVanWorth()}");
        if (g.InVanWorth() != 0) g.Wrong("they kept what they left somebody behind for");
    }

    static void MatesQuit(Gang g)
    {
        g.GoIn();
        DriveAwayTests.ToTheVan(g.Bodies[0]);
        DriveAwayTests.ToTheVan(g.Bodies[1]);
        if (!g.GetIn(0, 0) || !g.GetIn(1, 1)) g.Wrong("couldn't get in");
        g.Quit.Add(1); // in the van, before it's gone anywhere
        g.Quit.Add(2); // and in the house
        g.For(8);
        bool off = g.DriveOff(0);
        g.Say($"drove off with somebody who'd quit: {off}. {g.Ended(1)}, {g.Ended(2)}");
        if (!off) return;
        // Up and down past everybody, with the one who quit in the front seat.
        for (var going = Stopwatch.StartNew(); going.Elapsed.TotalSeconds < 45; Thread.Sleep(100))
        {
            g.Crew[0].Says("van", g.Down(-20 - 25 * (1 + MathF.Sin((float)going.Elapsed.TotalSeconds / 4))), g.Yaw);
            g.Idle(0);
        }
        g.Quit.Clear();
        for (int i = 1; i < 3; i++)
        {
            var back = g.Crew[i].Says("foot", g.At, g.Yaw);
            g.Say($"{g.Crew[i].Name} is back, in seat {back.GetProperty("seat").GetInt32()}, held: {IsHeld(back)}");
        }
    }

    /// <summary>Tries the driver's seat every so often until it's theirs. Returns how long that took, or -1.</summary>
    static float TriesForWheel(Gang g, int who, float seconds, Action also = null)
    {
        for (var waited = Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < seconds;)
        {
            if (g.GetIn(who, 0)) return (float)waited.Elapsed.TotalSeconds;
            DriveAwayTests.ToTheVan(g.Bodies[who]);
            g.For(2, also);
        }
        return -1;
    }

    /// <summary>They've taken the wheel, so it all goes with them.</summary>
    static void HasItAll(Gang g, int who)
    {
        if (!Leader(g.Crew[who]).StartsWith(g.Crew[who].Name)) g.Wrong($"{g.Crew[who].Name} is at the wheel, and {Leader(g.Crew[who])} leads");
        if (!g.DriveOff(who))
        {
            g.Wrong($"{g.Crew[who].Name} couldn't drive off");
            return;
        }
        g.Crew[who].Says("van", g.Down(-20), g.Yaw);
        g.Say($"{g.Crew[who].Name} drove off. In the van: ${g.InVanWorth()}, {g.VanOwners()}'s");
        if (g.InVanWorth() == 0 || g.VanOwners() != g.Crew[who].Name) g.Wrong("what they took isn't in it, or it's not theirs");
    }

    /// <summary>Nothing in the house is touched until the wait's nearly over, or the police would be there before it is.</summary>
    static float TakesOver(Gang g, int who, Stopwatch gone, float gives)
    {
        g.For(40);
        DriveAwayTests.WithJewelry(g.Bodies[who]);
        g.Bodies[who].Send("pockets");
        return TriesForWheel(g, who, gives - (float)gone.Elapsed.TotalSeconds) < 0 ? -1 : (float)gone.Elapsed.TotalSeconds;
    }

    /// <summary>How long it is if nobody touches a thing.</summary>
    static void WaitsItOut(Gang g)
    {
        g.GoIn();
        var gone = Stopwatch.StartNew();
        g.Quit.Add(0);
        DriveAwayTests.ToTheVan(g.Bodies[1]);
        float took = TriesForWheel(g, 1, 300);
        g.Say($"took the wheel {(took < 0 ? -1 : gone.Elapsed.TotalSeconds):0} s after the leader quit, with nothing touched");
        if (took is < 0 or > 75) g.Wrong("that isn't about a minute");
        g.Quit.Clear();
    }

    static void LeaderQuits(Gang g)
    {
        g.GoIn();
        var gone = Stopwatch.StartNew();
        g.Quit.Add(0);
        float took = TakesOver(g, 1, gone, 100);
        g.Say($"took the wheel {took:0} s after the leader quit");
        if (took is < 50 or > 75) g.Wrong("that isn't about a minute");
        if (took < 0) return;
        HasItAll(g, 1);
        // And the old leader's back, with the van gone.
        g.Quit.Clear();
        g.Crew[0].Says("foot", g.At, g.Yaw);
        if (!Leader(g.Crew[0]).StartsWith(g.Crew[1].Name)) g.Wrong($"{Leader(g.Crew[0])} leads once the old leader's back");
    }

    static void QuitsAtTheWheel(Gang g)
    {
        g.GoIn();
        DriveAwayTests.ToTheVan(g.Bodies[0]);
        if (!g.GetIn(0, 0)) g.Wrong("the leader couldn't get in");
        var gone = Stopwatch.StartNew();
        g.Quit.Add(0);
        float took = TakesOver(g, 1, gone, 100);
        g.Say($"took the wheel {took:0} s after the leader quit in the driver's seat");
        if (took is < 50 or > 75) g.Wrong("that isn't about a minute");
        // Back while somebody else is sitting there, and it hasn't gone anywhere yet.
        g.Quit.Clear();
        var said = g.Crew[0].Ask("POST", g.Bodies[0].Path, new { number = g.Bodies[0].Number + 1, text = "getin 0" });
        g.Say($"the old leader's back, and wants to drive: {said.status} {said.text.Replace("\n", " / ")}");
        g.Crew[0].Says("foot", g.At, g.Yaw);
        if (took >= 0) HasItAll(g, 1);
    }

    /// <summary>Gone for this long at a time, which isn't long enough, and the van's still theirs.</summary>
    static void DropsOut(Gang g, float gone, int times)
    {
        g.GoIn();
        for (int i = 0; i < times; i++)
        {
            g.Quit.Add(0);
            if (TriesForWheel(g, 1, gone) >= 0) g.Wrong($"{g.Crew[1].Name} took the wheel from a leader who'd dropped out for a moment");
            g.Quit.Clear();
            if (TriesForWheel(g, 1, 4) >= 0) g.Wrong($"{g.Crew[1].Name} took the wheel from a leader who was back");
        }
        DriveAwayTests.WithJewelry(g.Bodies[0]);
        g.Bodies[0].Send("pockets");
        if (!g.GetIn(0, 0)) g.Wrong("the leader can't drive their own van");
        else HasItAll(g, 0);
    }

    static void TwoAtOnce(Gang g)
    {
        g.GoIn();
        DriveAwayTests.ToTheVan(g.Bodies[0]);
        DriveAwayTests.ToTheVan(g.Bodies[1]);
        if (!g.GetIn(0, 0) || !g.GetIn(1, 1)) g.Wrong("couldn't get in");
        if (!g.DriveOff(0)) g.Wrong("the leader couldn't drive off");
        // Stopped in the road with the police after them, and only so far off that the rest can carry on.
        var stopped = g.Down(-40);
        JsonElement[] Say() => [g.Crew[0].Says("van", stopped, g.Yaw), g.Crew[1].Says("ride", stopped, g.Yaw)];
        static int? Car(JsonElement here) => Get(here, "ride")?.GetProperty("id").GetInt32();
        Say();
        g.Cop(0);
        JsonElement[] here = [];
        g.Until(() => (here = Say()).All(IsHeld), 60, "they didn't get both of them", 0, 1);
        g.Say($"held: {string.Join(", ", here.Select(IsHeld))}. Cars: {string.Join(", ", here.Select(h => Car(h)?.ToString() ?? "none"))}");
        if (!here.All(IsHeld)) return;
        if (Car(here[0]) == null || Car(here[0]) != Car(here[1])) g.Wrong("they aren't in the same car");
        // One of them quits in the back of it, and the other doesn't.
        g.For(40, () => g.Crew[0].Says("foot", stopped, g.Yaw), 0, 1);
        var back = g.Crew[1].Says("foot", stopped, g.Yaw);
        g.Say($"{g.Crew[1].Name} quit in the car, and is back after 40 s: in a cell {Get(back, "cell") != null}, riding {Get(back, "ride") != null}");
        if (!IsHeld(back)) g.Wrong("quitting in the police car got them off");
        for (int i = 2; i < g.Crew.Length; i++)
            if (!IsOver(g.Bodies[i]) && !g.Lost.ContainsKey(i)) g.Crew[i].Ask("DELETE", g.Bodies[i].Path);
    }

    [Test, Explicit("Takes minutes")]
    public void NobodysLostWhateverHappensToACrew() => Happens(("leader arrested", 4, LeaderArrested), ("left behind", 3, LeftBehind), ("mates quit", 3, MatesQuit), ("two at once", 4, TwoAtOnce));

    [Test, Explicit("Takes minutes")]
    public void AnybodyDrivesOnceTheLeadersQuit() => Happens(("waits it out", 3, WaitsItOut), ("leader quits", 3, LeaderQuits), ("quits at the wheel", 3, QuitsAtTheWheel), ("back just before", 3, g => DropsOut(g, 48, 1)), ("drops for a moment", 3, g => DropsOut(g, 8, 5)));

    static void Happens(params (string what, int size, Action<Gang> happens)[] all)
    {
        using var server = new TestServer(null, On);
        int joined = 0;
        Player Join(string name)
        {
            if (++joined % 10 == 0)
            {
                server.Stop();
                server.Start();
            }
            var p = server.Join(name);
            Called.Names[p] = name;
            return p;
        }
        var street = Enumerable.Range(0, 30).Select(i => Join($"Neighbor{i}")).ToList(); // two to a crew to rob, far apart, and the rest walk
        foreach (var p in street) p.MoveIn(ServerTests.House);
        var gangs = all.Select((a, n) =>
        {
            var crew = Enumerable.Range(0, a.size).Select(i => Join($"{(char)('A' + n)}{i}")).ToArray();
            string code = crew[0].Need("GET", "/crew").GetProperty("code").GetString();
            foreach (var p in crew) p.IsAt("foot");
            foreach (var p in crew.Skip(1)) p.Need("POST", "/crew/join", new { code });
            return (a.what, a.happens, crew, owner: street[n * 6], next: street[n * 6 + 3], eyes: Join($"Watcher{n}"));
        }).ToList();
        foreach (var p in gangs.SelectMany(g => g.crew)) Money(p);
        server.Sql("UPDATE money SET insured_until = 0, bank = 50000, vault = 4000");
        EverybodyRunsIt(server);
        var reports = new ConcurrentQueue<(string what, List<string> log, Watcher watcher)>();
        bool done = false;
        var walkers = street.Where((_, i) => i % 6 is not (0 or 3)).ToList();
        var walks = new Thread(() =>
        {
            for (int n = 0; !Volatile.Read(ref done); n++, Thread.Sleep(100))
                foreach (var p in walkers)
                {
                    var (x, z) = Road.From(Road.Lot(p.Lot).at.X, Road.Lot(p.Lot).at.Y);
                    try { Here(p, "foot", Road.At(x + n % 60 * 0.1f, z < 0 ? -4.5f : 4.5f), 0); }
                    catch (Exception) { }
                }
        });
        walks.Start();
        var threads = gangs.Select(g => new Thread(() =>
        {
            var (at, yaw) = Parking.Outside(g.owner.Lot);
            var log = new List<string>();
            var watcher = new Watcher(g.eyes, at + new Vector2(3, 0));
            reports.Enqueue((g.what, log, watcher));
            try
            {
                foreach (var p in g.crew) Here(p, "foot", at, yaw);
                foreach (var p in g.crew)
                {
                    var asks = g.crew.First(o => o != p);
                    watcher.Crew[Here(asks, "foot", at, yaw).GetProperty("others").EnumerateArray().Single(o => o.GetProperty("name").GetString() is { } name && name.Split('#')[0] == p.Name).GetProperty("key").GetInt32()] = p.Name;
                }
                var gang = new Gang(server, g.crew, g.owner, watcher, log);
                bool over = false;
                var watches = new Thread(() => watcher.Watch(() => Volatile.Read(ref over)));
                watches.Start();
                try
                {
                    g.happens(gang);
                    gang.CleanUp(g.next);
                }
                finally
                {
                    Volatile.Write(ref over, true);
                    watches.Join();
                }
            }
            catch (Exception e) { watcher.Wrong.Enqueue("stopped: " + string.Join(" ", e.ToString().Split('\n').Take(12).Select(l => l.Trim()))); }
        })).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());
        Volatile.Write(ref done, true);
        walks.Join();
        foreach (var (what, log, watcher) in reports)
            TestContext.Out.WriteLine($"=== {what}\n  {string.Join("\n  ", log)}\n  seen:\n    {string.Join("\n    ", watcher.Diary.Take(60))}\n  WRONG {watcher.Wrong.Count}:\n    {string.Join("\n    ", watcher.Wrong.Take(15))}");
        Assert.That(server.Said, Does.Not.Contain("| ERROR"));
        Assert.That(reports.Sum(r => r.watcher.Wrong.Count), Is.Zero);
    }
}
