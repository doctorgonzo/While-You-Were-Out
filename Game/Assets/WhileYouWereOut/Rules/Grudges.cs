using System.Collections.Generic;
using System.Linq;

namespace WhileYouWereOut.Rules
{
    /// <summary>What an owner could really know about whoever broke in: only what a camera filmed, or what they saw themselves.</summary>
    public static class Grudges
    {
        public const int LongestName = 24;
        public const string NobodySaw = "Nobody saw how they got in";

        public sealed class Noticed
        {
            public bool OnTape, InPerson; // at least one, or nobody has any idea who it was
            public bool Seen => OnTape || InPerson;
            /// <summary>Somebody got a look at their face: seen, with no ski mask on the belt they packed. That's what lets the owner find them. (0.8)</summary>
            public bool Face;
            public string Tools = "", Entry = NobodySaw;
        }

        public static Noticed Look(BreakIn job, IReadOnlyList<Tape> tapes)
        {
            var found = new Noticed { OnTape = tapes.Any(t => t.Frames.Any(f => f.SawRobber)), InPerson = job.Spotted };
            var flags = found.InPerson ? (RobberFlags)job.States[job.Me.Id].State : RobberFlags.None;
            found.Face = found.Seen && Toolbelt.Count(job.Tools, Toolbelt.SkiMask) == 0;
            float first = float.MaxValue;
            foreach (var frame in tapes.SelectMany(t => t.Frames))
                foreach (var sight in frame.Seen)
                {
                    if (sight.Entity == 0) flags |= (RobberFlags)sight.State.State;
                    else if (frame.Time < first && sight.Entity < job.Entities.Length && EntryThrough(job, job.Entities[sight.Entity], sight.State.State) is string way) (first, found.Entry) = (frame.Time, way);
                }
            found.Tools = Toolbelt.InHand(flags)?.Name.ToLowerInvariant() ?? "";
            return found;
        }

        static string EntryThrough(BreakIn job, EntityInfo thing, int state)
        {
            switch (thing.Kind)
            {
                case EntityKind.Door when job.Doors[thing.Index].Kind == EdgeKind.FrontDoor && state == DoorState.Open: return "Came in the front door";
                case EntityKind.Window when state != 0: return "Broke a window";
                case EntityKind.Wall when state != 0: return "Sawed through a wall";
                default: return null;
            }
        }

        /// <summary>However they typed it, on one line and not too long. Empty means there's no name yet.</summary>
        public static string Tidy(string name)
        {
            string clean = string.Join(" ", new string((name ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Split(' ').Where(w => w != ""));
            return clean.Length > LongestName ? clean.Substring(0, LongestName).TrimEnd() : clean;
        }

        /// <summary>How the house is doing. Nothing at all until somebody's been in.</summary>
        public static string Tally(int robbed, int stopped) => robbed <= 0 ? "" : robbed == 1 ? stopped > 0 ? "Robbed once, stopped it" : "Robbed once"
            : $"Robbed {robbed} times" + (stopped > 0 ? $", stopped {stopped}" : "");

        public static string NameOf(int number, string name) => string.IsNullOrEmpty(name) ? "Burglar " + number : name;
    }

    /// <summary>What the traps did about it, going by what the alarm wrote down.</summary>
    public static class TrapLog
    {
        public sealed class Did
        {
            public string Trap, What;
            public int Times;
            public bool Hit; // it got somebody, and didn't only go off
        }

        // Going off comes before what it did to anybody, which is what's said if it did both.
        static readonly (string line, string trap, string what, bool hit)[] Known =
        {
            ("Pit triggered", "Pit", "Got them", true),
            ("Electric floor live", "Electric floor", "Went live", false), ("Electric floor hit someone", "Electric floor", "Got them", true),
            ("The piano came down", "Piano", "Missed", false), ("The piano landed on someone", "Piano", "Got them", true),
            ("Gas let loose", "Gas", "Let loose", false), ("The gas got someone", "Gas", "Got them", true),
            ("The paint cans swung", "Paint cans", "Missed", false), ("Somebody took a paint can to the head", "Paint cans", "Knocked them down", true),
            ("A snare caught somebody", "Snare", "Caught them", true),
            ("Somebody walked into a tripwire", "Tripwire", "Set off", false),
            ("Pressure plate stepped on", "Pressure plate", "Set off", false),
            ("Trapdoor opened", "Trapdoor", "Opened", false),
            ("A steel door slammed", "Slamming door", "Slammed", false),
            ("The smoke machine went off", "Smoke machine", "Went off", false),
            ("The lights went out", "Blackout", "Lights out", false),
            ("A boxing glove came out of the safe", "Boxing glove", "Went off", true),
            ("Somebody fell for the decoy breaker box", "Decoy breaker box", "Fooled them", true),
        };
        const string Cardboard = "Somebody picked up a cardboard ", DogBit = "The dog bit somebody", DogBarked = "The dog started barking", Sensor = "A motion sensor went off", Police = "The police got here";

        /// <summary>Everything it looks for in the log.</summary>
        public static IEnumerable<string> Lines => Known.Select(k => k.line).Concat(new[] { Cardboard, DogBit, DogBarked, Sensor, Police });

        /// <summary>Each kind of trap once, the ones that got somebody first.</summary>
        public static List<Did> Read(IEnumerable<LogLine> log)
        {
            var found = new List<Did>();
            foreach (var line in log)
            {
                var (_, trap, what, hit) = line.Text.StartsWith(Cardboard) ? (null, "Cardboard " + line.Text.Substring(Cardboard.Length), "Fooled them", true) : Known.FirstOrDefault(k => k.line == line.Text);
                if (trap == null) continue;
                var did = found.Find(d => d.Trap == trap);
                if (did == null) found.Add(did = new Did { Trap = trap });
                if (did.Hit && !hit) continue;
                if (did.What != what) (did.What, did.Hit, did.Times) = (what, hit, 0);
                did.Times++;
            }
            return found.OrderBy(d => d.Hit ? 0 : 1).ToList();
        }

        /// <summary>Who gets the credit when they got away with nothing.</summary>
        public static string WhySoSoon(IReadOnlyCollection<LogLine> log) => Read(log).Count > 0 ? "Your traps ran them off."
            : log.Any(l => l.Text == DogBit || l.Text == DogBarked) ? "Your dog ran them off."
            : log.Any(l => l.Text == Sensor || l.Text == Police) ? "The alarm ran them off." : "They left with nothing.";
    }

    /// <summary>
    /// Stolen things stay their owner's to recognize, wherever they end up. Nobody keeps track of one particular
    /// TV, only of how many of the TVs somebody has were stolen, and from whom. The ones that still aren't out in
    /// the house are the stolen ones for as long as that adds up, and after that it's the ones that were put up last.
    /// </summary>
    public static class StolenGoods
    {
        /// <summary>Cash is cash. Nobody can tell whose it was.</summary>
        public static bool CanTell(LootDef item) => !item.InVault && !Catalog.IsCash(item.Id) && Catalog.Find(item.Id) != null;

        /// <summary>Whose each thing in a house was. Marks are oldest first, and stored is how many of each the owner has that aren't in the house.</summary>
        public static Dictionary<LootDef, long> Find(HouseLayout house, IEnumerable<(string item, long victim)> marks, System.Func<string, int> stored)
        {
            var found = new Dictionary<LootDef, long>();
            foreach (var kind in marks.GroupBy(m => m.item))
            {
                var shown = kind.Take(System.Math.Max(0, kind.Count() - stored(kind.Key)));
                var things = house.Loot.Where(l => l.Id == kind.Key && CanTell(l)).Reverse().OrderBy(l => l.Inside == null ? 0 : 1);
                foreach (var (mark, thing) in shown.Zip(things, (m, t) => (m, t))) found[thing] = mark.victim;
            }
            return found;
        }
    }
}
