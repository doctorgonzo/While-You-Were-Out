using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>What there is to say once it's over: what got them, what they missed, and whether they did anything at all. (0.9, step 4)</summary>
    public sealed partial class BreakIn
    {
        /// <summary>What set off the thing that killed them, as something to tell them, or null if there's nothing to say.</summary>
        public string HowItHappened { get; private set; }

        readonly Dictionary<(EntityKind, int), int> _setOff = new Dictionary<(EntityKind, int), int>(); // who last set off each plate, tripwire, sensor, and switch
        readonly Dictionary<(EntityKind, int), Cause> _because = new Dictionary<(EntityKind, int), Cause>(); // why each trap went off

        /// <summary>Somebody setting something off: who, as a place in Robbers, and how to put it to them, or to anybody else.</summary>
        sealed class Cause
        {
            public int Who;
            public string Theirs, Somebodys;
        }

        /// <summary>Goes back along the wires to whatever's sending, and works out who did that.</summary>
        Cause Blame(Node node, int depth = 0)
        {
            if (depth > 8 || !_feeds.TryGetValue(node, out var feeds)) return null;
            foreach (var from in feeds)
            {
                if (!Sends(from)) continue;
                if (!_setOff.TryGetValue(from, out int who)) who = -1;
                Cause why = null;
                if (from.kind == EntityKind.Plate) why = new Cause { Who = who, Theirs = "You stepped on a plate.", Somebodys = "Somebody stepped on a plate." };
                else if (from.kind == EntityKind.Tripwire) why = new Cause { Who = who, Theirs = "You walked into a tripwire.", Somebodys = "Somebody walked into a tripwire." };
                else if (from.kind == EntityKind.Gear)
                {
                    var gear = House.Gears[from.index];
                    if (gear.Kind == GearKind.Sensor) why = new Cause { Who = who, Theirs = "A motion sensor saw you.", Somebodys = "A motion sensor saw somebody." };
                    else if (gear.Kind == GearKind.Switch) why = new Cause { Who = who, Theirs = "You flipped a switch.", Somebodys = "Somebody flipped a switch." };
                    else if (gear.Kind == GearKind.Timer) _because.TryGetValue(from, out why);
                    else if (gear.Kind == GearKind.Both) why = Blame(gear.Node, depth + 1);
                }
                if (why != null) return why;
            }
            return null;
        }

        string Explain()
        {
            var at = States[Me.Id].Position;
            string Why(EntityKind kind, int index, Node node)
            {
                if (!_because.TryGetValue((kind, index), out var why) || why == null) why = Blame(node);
                return why == null ? null : why.Who == Acting ? why.Theirs : why.Somebodys;
            }
            switch (CauseOfDeath)
            {
                case "Electrocuted":
                    for (int i = 0; i < House.ElectricFloors.Count; i++)
                        if (StateOf(EntityKind.ElectricFloor, i) == FloorState.On && IsOn(at, House.ElectricFloors[i])) return Why(EntityKind.ElectricFloor, i, House.ElectricFloors[i]);
                    break;
                case "Hit by a piano":
                    for (int i = 0; i < House.Hangings.Count; i++)
                        if (House.Hangings[i].Kind == HangingKind.Piano && StateOf(EntityKind.Hanging, i) != 0 && IsUnder(House.Hangings[i], at)) return Why(EntityKind.Hanging, i, House.Hangings[i].Node);
                    break;
                case "Gassed":
                    for (int i = 0; i < House.Gears.Count; i++)
                        if (House.Gears[i].Kind == GearKind.Gas && StateOf(EntityKind.Gear, i) == 1 && GasFrom(i, States[Id(EntityKind.Gear, i)].Pitch, States).Contains(Tile.At(at))) return Why(EntityKind.Gear, i, House.Gears[i].Node);
                    break;
                case "Fell in the pit":
                    for (int i = 0; i < House.Trapdoors.Count; i++)
                        if (House.Trapdoors[i].X == Tile.At(at).X && House.Trapdoors[i].Z == Tile.At(at).Z && (StateOf(EntityKind.Trapdoor, i) & FloorState.On) != 0) return Why(EntityKind.Trapdoor, i, House.Trapdoors[i]);
                    break;
            }
            return null;
        }

        /// <summary>
        /// What they saw and didn't take, out of what they've had in view. Nothing a homeowner would want kept quiet: not the vault,
        /// and not whatever's in something that never got opened.
        /// </summary>
        public int MissedValue(IEnumerable<int> seen) => seen.Where(i => IsOutInTheOpen(i) && !IsStolen(i)).Sum(i => House.Loot[i].Value);

        /// <summary>Something to take that anybody standing in front of it can see is there.</summary>
        public bool IsOutInTheOpen(int loot)
        {
            var thing = House.Loot[loot];
            if (thing.InVault || thing.StaysPut || IsFoundOut(loot)) return false;
            int state = StateOf(EntityKind.Loot, loot);
            return state == LootState.Loose || state == LootState.InSafe && thing.Inside is { } box && IsOpened(box);
        }

        /// <summary>Whether something their game says they did leaves a mark on the place. Walking about, snacking, and leaving don't.</summary>
        public static bool Touches(string report)
        {
            switch (report.Split(' ')[0])
            {
                case "move": case "walk": case "drive": case "eat": case "wear": case "pet": case "helping": case "help":
                case "getin": case "getout": case "roll": case "sit": return false;
                default: return true;
            }
        }

        /// <summary>They tried the handle and walked off. Never got in, never touched a thing, and nobody called anybody, so there's nothing to tell the owner.</summary>
        public bool LeftItAlone => Outcome == Outcome.Escaped && !Me.WentIn && !Me.Touched && AlarmAt < 0 && !HasCalled && !Stolen.Any();
    }
}
