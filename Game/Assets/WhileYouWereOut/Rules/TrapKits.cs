using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>A trap that comes wired already: what sets it off, and what that does. It costs what the pieces do. (0.9)</summary>
    public sealed class TrapKit
    {
        public string Name { get; private set; }
        public string Tip { get; private set; }
        public string[] Pieces { get; private set; }

        /// <summary>Goes on a wall. The rest go on the floor, and catch somebody walking the way they're turned.</summary>
        public bool OnWall { get; private set; }

        public static readonly TrapKit Trapdoor = new TrapKit
        {
            Name = "Trapdoor kit", Pieces = new[] { "plate", "trapdoor" }, Tip = "A pressure plate, and a trapdoor one step past it",
        };
        public static readonly TrapKit Cans = new TrapKit
        {
            Name = "Paint can kit", Pieces = new[] { "tripwire", Shop.PieceOf(HangingKind.Cans) }, Tip = "A tripwire, and paint cans that swing at whoever walks into it",
        };
        public static readonly TrapKit GasRoom = new TrapKit
        {
            Name = "Gas kit", Pieces = new[] { Shop.PieceOf(GearKind.Sensor), Shop.PieceOf(GearKind.Gas) }, OnWall = true, Tip = "A motion sensor, and gas on another wall of the same room",
        };
        public static readonly IReadOnlyList<TrapKit> All = new[] { Trapdoor, Cans, GasRoom };

        /// <summary>Where one would go, or why it can't.</summary>
        public sealed class Spot
        {
            public string Why;
            public Node Trigger, Trap;
            public Gear Sensor, Gas; // for the one that goes on walls
            internal Action<HouseLayout> Put;
        }

        /// <summary>At is the tile that sets it off. Turn is the way they'd be walking, or which way the wall behind the sensor faces.</summary>
        public Spot Find(HouseLayout house, Tile at, int turn)
        {
            turn &= 3;
            if (OnWall) return FindOnWall(house, new Gear(GearKind.Sensor, at, turn));
            var trap = Ahead(at, turn);
            var spot = new Spot { Trigger = at, Trap = this == Cans ? new Node(trap, Node.OnCeiling) : (Node)trap };
            if (new[] { at, trap }.Any(t => !house.Floors.Contains(t))) spot.Why = "It needs two floor tiles in a row";
            else if (Blocked(house, at, turn)) spot.Why = "There's a wall in the way";
            else if (new[] { at, trap }.Any(t => house.Stairs.Any(s => s.Tiles.Contains(t)))) spot.Why = "It can't go on the stairs";
            else if (HasTrap(house, at) || this == Trapdoor && HasTrap(house, trap)) spot.Why = "There's already a trap there";
            else if (HasThing(house, at) || HasThing(house, trap)) spot.Why = "There's something standing there";
            if (spot.Why != null) return spot;

            if (this == Cans)
            {
                var cans = new Hanging(HangingKind.Cans, trap, turn + 2); // they start out at whoever's on the wire
                if (house.Hangings.Count >= Hanging.Most) spot.Why = $"A house can have {Hanging.Most} pianos and paint cans, and this one does";
                else if (house.Hangings.Any(h => h.Tile.Equals(trap)) || house.Lights.Any(l => Tile.At(l).Equals(trap)) || !HouseRules.CanHang(house, cans)) spot.Why = "The cans need clear ceiling, and room to swing";
                spot.Put = h =>
                {
                    h.Tripwires.Add(new Tripwire(at, turn % 2 == 0));
                    h.Hangings.Add(cans);
                };
            }
            else
                spot.Put = h =>
                {
                    h.Plates.Add(at);
                    h.Trapdoors.Add(trap);
                };
            return spot;
        }

        Spot FindOnWall(HouseLayout house, Gear sensor)
        {
            var spot = new Spot { Trigger = sensor.Node, Trap = sensor.Node, Sensor = sensor, Gas = sensor };
            if (house.Gears.Count + 2 > Gear.Most) spot.Why = $"A house can have {Gear.Most} wiring boxes, and this one has {house.Gears.Count}";
            else if (!IsFree(house, sensor)) spot.Why = "There's no room for a sensor there";
            if (spot.Why != null) return spot;
            var found = Places(house, Room(house, sensor.Tile)).Where(g => !g.tile.Equals(sensor.Tile) && Vector3.Distance(new Gear(GearKind.Gas, g.tile, g.turn).Mount, sensor.Mount) > 0.6f)
                .OrderBy(g => Vector3.Distance(g.tile.Center, sensor.Tile.Center)).Take(1).ToList();
            if (found.Count == 0)
            {
                spot.Why = "There's no wall free in here for the gas";
                return spot;
            }
            var gas = new Gear(GearKind.Gas, found[0].tile, found[0].turn);
            (spot.Trap, spot.Gas) = (gas.Node, gas);
            spot.Put = h =>
            {
                h.Gears.Add(sensor);
                h.Gears.Add(gas);
            };
            return spot;
        }

        /// <summary>Puts it in and wires it up, with a breaker box if there isn't one yet. False if it doesn't fit.</summary>
        public bool Place(HouseLayout house, Tile at, int turn)
        {
            var spot = Find(house, at, turn);
            if (spot.Why != null) return false;
            spot.Put(house);
            house.Wires.Add(new Wire(spot.Trigger, spot.Trap));
            if (NeedsBreaker(house) && BreakerSpot(house) is { } breaker) house.Gears.Add(breaker);
            return true;
        }

        public static bool NeedsBreaker(HouseLayout house) => house.Gears.All(g => g.Kind != GearKind.Breaker);

        /// <summary>As far from the front door as it'll go, since whoever finds it turns everything off.</summary>
        static Gear? BreakerSpot(HouseLayout house)
        {
            if (house.Gears.Count >= Gear.Most) return null;
            var door = house.TryGetFrontDoor(out var front, out _) ? front.Center : new Vector3(HouseLayout.LotSize / 2f, 0, 0);
            foreach (var (tile, turn) in Places(house, house.Enclosed().Where(house.Floors.Contains)).OrderByDescending(g => Vector3.Distance(g.tile.Center, door)))
                return new Gear(GearKind.Breaker, tile, turn);
            return null;
        }

        static Tile Ahead(Tile t, int turn) => turn switch { 0 => new Tile(t.X, t.Z + 1, t.Y), 1 => new Tile(t.X + 1, t.Z, t.Y), 2 => new Tile(t.X, t.Z - 1, t.Y), _ => new Tile(t.X - 1, t.Z, t.Y) };

        /// <summary>What's on the line between a tile and the next one that way.</summary>
        static Edge? Between(HouseLayout house, Tile t, int turn)
        {
            var line = turn switch { 0 => new Edge(t.X, t.Z + 1, true, EdgeKind.Wall, t.Y), 1 => new Edge(t.X + 1, t.Z, false, EdgeKind.Wall, t.Y), 2 => new Edge(t.X, t.Z, true, EdgeKind.Wall, t.Y), _ => new Edge(t.X, t.Z, false, EdgeKind.Wall, t.Y) };
            int found = house.Edges.FindIndex(e => e.SamePlace(line));
            return found < 0 ? (Edge?)null : house.Edges[found];
        }

        static bool Blocked(HouseLayout house, Tile t, int turn) => Between(house, t, turn) is { } edge && (edge.IsWall || edge.Kind == EdgeKind.Window);

        static bool HasTrap(HouseLayout house, Tile t) =>
            house.Plates.Contains(t) || house.ElectricFloors.Contains(t) || house.Trapdoors.Contains(t) || house.Snares.Contains(t) || house.Tripwires.Any(w => w.Tile.Equals(t));

        static bool HasThing(HouseLayout house, Tile t) => house.Furniture.Cast<Placed>().Concat(house.Loot.Where(l => l.Inside == null))
            .Any(p => Catalog.Find(p.Id) is { } kind && !kind.Flat && !kind.OnWall && !kind.OnWindow && HouseLayout.StoryOf(p.Position.Y) == t.Y && Covers(p, t));

        static bool Covers(Placed p, Tile t)
        {
            var half = HouseRules.Footprint(p.Box, p.Yaw) / 2;
            var off = p.Position - t.Center;
            return Math.Abs(off.X) < half.X + 0.4f && Math.Abs(off.Z) < half.Z + 0.4f;
        }

        /// <summary>Everything on this side of the walls and doors.</summary>
        static List<Tile> Room(HouseLayout house, Tile from)
        {
            var room = new List<Tile> { from };
            for (int i = 0; i < room.Count; i++)
                for (int turn = 0; turn < 4; turn++)
                    if (Ahead(room[i], turn) is var next && house.Floors.Contains(next) && !room.Contains(next) && Between(house, room[i], turn) == null) room.Add(next);
            return room;
        }

        static IEnumerable<(Tile tile, int turn)> Places(HouseLayout house, IEnumerable<Tile> tiles) =>
            tiles.SelectMany(t => Enumerable.Range(0, 4).Select(turn => (t, turn))).Where(g => IsFree(house, new Gear(GearKind.Gas, g.t, g.turn)));

        /// <summary>There's a wall for it, and nothing on the wall there already.</summary>
        static bool IsFree(HouseLayout house, Gear gear)
        {
            if (!house.Floors.Contains(gear.Tile) || house.Gears.Any(g => g.Tile.Equals(gear.Tile)) || house.Stairs.Any(s => s.Tiles.Contains(gear.Tile))) return false;
            if (!(Between(house, gear.Tile, gear.Turn + 2 & 3) is { IsWall: true })) return false;
            bool Near(Vector3 p) => Vector3.Distance(p, gear.Mount) < 0.5f;
            return !house.Cameras.Any(c => Near(c.Mount)) && !house.Gears.Any(g => Near(g.Mount)) && !house.Loot.Any(l => l.OnWall && Near(l.Position)) &&
                !house.Furniture.Any(f => Catalog.Find(f.Id) is { } kind && (kind.OnWall || kind.OnWindow) && Near(f.Position)) && !(house.HasAlarmPanel && Near(house.AlarmPanel));
        }
    }

    /// <summary>Which traps would never go off, because nothing they're wired to ever sets them off. (0.9)</summary>
    public static class LooseWires
    {
        /// <summary>Everything a signal could get to from any of these, down the wires.</summary>
        static HashSet<Node> Reached(HouseLayout house, IEnumerable<Node> from)
        {
            var next = house.Wires.ToLookup(w => w.From, w => w.To);
            var found = new HashSet<Node>();
            var open = new Stack<Node>(from);
            while (open.Count > 0)
                foreach (var to in next[open.Pop()])
                    if (found.Add(to)) open.Push(to);
            return found;
        }

        /// <summary>What a burglar sets off without meaning to.</summary>
        static IEnumerable<Node> Triggers(HouseLayout house) => house.Plates.Select(t => (Node)t).Concat(house.Tripwires.Select(t => (Node)t.Tile)).Concat(house.Gears.Where(g => g.Kind == GearKind.Sensor).Select(g => g.Node));

        /// <summary>Everything that does something once it's set off, and what it's called.</summary>
        static IEnumerable<(Node node, string name, string many)> Effects(HouseLayout house)
        {
            foreach (var t in house.Trapdoors) yield return (t, "trapdoor", "trapdoors");
            foreach (var t in house.ElectricFloors) yield return (t, "electric floor", "electric floors");
            foreach (var h in house.Hangings) yield return h.Kind == HangingKind.Piano ? (h.Node, "piano", "pianos") : (h.Node, "set of paint cans", "sets of paint cans");
            foreach (var e in house.Edges.Where(e => e.Kind == EdgeKind.SlamDoor)) yield return (Node.Of(e), "slamming door", "slamming doors");
            foreach (var g in house.Gears)
                if (g.Listens && !g.Sends)
                    yield return g.Kind switch
                    {
                        GearKind.Gas => (g.Node, "gas box", "gas boxes"),
                        GearKind.Smoke => (g.Node, "smoke machine", "smoke machines"),
                        GearKind.Blackout => (g.Node, "blackout box", "blackout boxes"),
                        GearKind.Floodlight => (g.Node, "flood light", "flood lights"),
                        GearKind.Strobe => (g.Node, "strobe light", "strobe lights"),
                        GearKind.Beacon => (g.Node, "beacon", "beacons"),
                        _ => (g.Node, "search light", "search lights"),
                    };
        }

        /// <summary>
        /// A line for each kind of trap that can't go off, or that sets off nothing, and where they are. Each says what's wrong, then what to do
        /// about it. None of them stop anybody proving the house. A plate can be a bluff, and a sensor sets off the alarm by itself.
        /// </summary>
        public static List<(string text, List<Node> nodes)> Find(HouseLayout house)
        {
            var fed = Reached(house, Triggers(house).Concat(house.Gears.Where(g => g.Kind is GearKind.Switch or GearKind.Not).Select(g => g.Node)));
            var starts = new HashSet<Node>(house.Wires.Select(w => w.From));
            var loose = Effects(house).Where(e => !fed.Contains(e.node)).ToList();
            foreach (var t in house.Tripwires) if (!starts.Contains(t.Tile)) loose.Add((t.Tile, "tripwire", "tripwires"));
            if (!house.HasAlarmPanel) foreach (var g in house.Gears) if (g.Kind == GearKind.Sensor && !starts.Contains(g.Node)) loose.Add((g.Node, "motion sensor", "motion sensors"));
            return loose.GroupBy(l => (l.name, l.many)).Select(g =>
            {
                bool sends = g.Key.name is "tripwire" or "motion sensor", one = g.Count() == 1;
                string what = one ? $"A {g.Key.name}" : $"{g.Count()} {g.Key.many}";
                if (one && "aeiou".IndexOf(g.Key.name[0]) >= 0) what = "An " + g.Key.name;
                return ((sends ? $"{what} {(one ? "doesn't" : "don't")} set anything off. " : $"Nothing sets off {char.ToLowerInvariant(what[0])}{what.Substring(1)}. ") + "Pick Wire, and click the two things to join", g.Select(l => l.node).ToList());
            }).ToList();
        }

        /// <summary>There's something in here that goes off under somebody who didn't know it was there.</summary>
        public static bool HasHiddenTrap(HouseLayout house)
        {
            var fed = Reached(house, Triggers(house));
            return Effects(house).Any(e => fed.Contains(e.node) && !house.Gears.Any(g => g.IsLight && g.Node.Equals(e.node)));
        }
    }
}
