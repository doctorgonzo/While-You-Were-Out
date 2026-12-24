using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What anyone could learn about a house by walking or flying all the way around it and looking in. The server
    /// sends neighbors this and nothing more, so there's no secret in it for a modified game to find.
    /// </summary>
    public static class Outside
    {
        sealed class Sight
        {
            readonly Dictionary<(int, int, int, bool), EdgeKind> _edges = new Dictionary<(int, int, int, bool), EdgeKind>();
            readonly HashSet<(int, int, int, bool)> _curtained = new HashSet<(int, int, int, bool)>();
            readonly bool _frontOpen;
            readonly HashSet<(int, int, int, bool)> _open = new HashSet<(int, int, int, bool)>();

            public Sight(HouseLayout house)
            {
                _frontOpen = house.FrontOpen;
                if (house.LeavesDoorsOpen) _open.UnionWith(house.Edges.Where(house.IsInnerDoor).Select(Key));
                foreach (var e in house.Edges) _edges[Key(e)] = e.Kind;
                foreach (var f in house.Furniture.Where(f => Catalog.Find(f.Id).IsShut))
                    if (HouseRules.TryGetEdgeBehind(house, f.Position, f.Yaw, EdgeKind.Window, out var window)) _curtained.Add(Key(window));
            }

            public static (int, int, int, bool) Key(Edge e) => (e.X, e.Z, e.Y, e.AlongX);

            public bool SeesThrough((int, int, int, bool) edge) =>
                !_edges.TryGetValue(edge, out var kind) || (kind == EdgeKind.Window || kind == EdgeKind.Doorway || kind == EdgeKind.SlamDoor || _open.Contains(edge) || kind == EdgeKind.FrontDoor && _frontOpen) && !_curtained.Contains(edge);

            /// <summary>Follows a line of sight from tile to tile until something is in the way.</summary>
            public void Follow(float x, float z, float dx, float dz, Tile tile, float reach, Action<(int, int, int, bool)> crossed, Action<Tile> entered)
            {
                while (true)
                {
                    float toX = dx > 0 ? (tile.X + 1 - x) / dx : dx < 0 ? (tile.X - x) / dx : float.MaxValue;
                    float toZ = dz > 0 ? (tile.Z + 1 - z) / dz : dz < 0 ? (tile.Z - z) / dz : float.MaxValue;
                    float step = Math.Min(toX, toZ);
                    reach -= step;
                    if (reach < 0) return;
                    (int, int, int, bool) edge;
                    if (toX < toZ)
                    {
                        edge = (dx > 0 ? tile.X + 1 : tile.X, tile.Z, tile.Y, false);
                        x = edge.Item1;
                        z += dz * step;
                        tile = new Tile(tile.X + (dx > 0 ? 1 : -1), tile.Z, tile.Y);
                    }
                    else
                    {
                        edge = (tile.X, dz > 0 ? tile.Z + 1 : tile.Z, tile.Y, true);
                        z = edge.Item2;
                        x += dx * step;
                        tile = new Tile(tile.X, tile.Z + (dz > 0 ? 1 : -1), tile.Y);
                    }
                    crossed?.Invoke(edge);
                    if (!SeesThrough(edge)) return;
                    entered(tile);
                }
            }
        }

        /// <summary>The floor that shows through a window, or a doorway.</summary>
        public static HashSet<Tile> FloorSeen(HouseLayout house) => Look(house, house.Enclosed(), new Sight(house), new HashSet<(int, int, int, bool)>());

        static HashSet<Tile> Look(HouseLayout house, HashSet<Tile> enclosed, Sight sight, HashSet<(int, int, int, bool)> seenEdges)
        {
            var seen = new HashSet<Tile>(house.Rooms.Where(t => !enclosed.Contains(t)));
            foreach (var e in house.Edges)
            {
                bool front = enclosed.Contains(e.Front);
                if (front == enclosed.Contains(e.Back) || !sight.SeesThrough(Sight.Key(e))) continue;
                LookIn(e, front, sight, seen, seenEdges);
            }
            return seen;
        }

        public static HouseLayout Of(HouseLayout house)
        {
            var rooms = house.Rooms;
            var enclosed = house.Enclosed();
            var sight = new Sight(house);
            var seenEdges = new HashSet<(int, int, int, bool)>();
            var seen = Look(house, enclosed, sight, seenEdges);

            // Upstairs counts too, now that there are drones.
            bool Seen(Tile t) => seen.Contains(t) || !enclosed.Contains(t);
            bool SeenThing(Vector3 at, float yaw, Vector3 box)
            {
                var ahead = HouseLayout.Facing(yaw);
                var side = new Vector3(ahead.Z, 0, -ahead.X) * box.X * 0.45f;
                ahead *= box.Z * 0.45f;
                return new[] { at, at + side + ahead, at + side - ahead, at - side + ahead, at - side - ahead }.Any(p => Seen(Tile.At(p)));
            }

            var shown = new HouseLayout();
            foreach (var s in house.Stairs.Where(s => s.Tiles.Any(Seen))) shown.Stairs.Add(s);
            var open = new HashSet<Tile>(shown.Stairs.SelectMany(s => s.Tiles).Select(t => t.Above));
            var pits = new HashSet<Tile>(house.Pits);
            foreach (var t in rooms.OrderBy(t => t.GetHashCode()))
            {
                // Upstairs, a hole in the floor shows in the ceiling of the room below.
                bool hole = pits.Contains(t) && (Seen(t) || t.Y > 0 && Seen(new Tile(t.X, t.Z, t.Y - 1)));
                if (hole) shown.Pits.Add(t);
                else if (!open.Contains(t)) shown.Floors.Add(t);
            }
            shown.Plates.AddRange(house.Plates.Where(Seen));
            shown.ElectricFloors.AddRange(house.ElectricFloors.Where(Seen));
            shown.Trapdoors.AddRange(house.Trapdoors.Where(Seen));
            shown.Tripwires.AddRange(house.Tripwires.Where(t => Seen(t.Tile)));
            shown.Snares.AddRange(house.Snares.Where(Seen));
            // A decoy has to fool people who read what the server sends, too.
            shown.Gears.AddRange(house.Gears.Where(g => Seen(g.Tile)).Select(g => g.Kind == GearKind.Decoy ? new Gear(GearKind.Breaker, g.Tile, g.Turn) : g));
            shown.Hangings.AddRange(house.Hangings.Where(h => Seen(h.Tile)));
            shown.Edges.AddRange(house.Edges.Select(e => e.Kind == EdgeKind.SteelWall ? new Edge(e.X, e.Z, e.AlongX, EdgeKind.Wall, e.Y) : e).Where(e => !enclosed.Contains(e.Front) || !enclosed.Contains(e.Back) || seenEdges.Contains(Sight.Key(e))));
            shown.Fences.AddRange(house.Fences);
            shown.Walls = house.Walls;
            shown.FlatRoof = house.FlatRoof;
            shown.RoofLights = house.RoofLights;
            shown.Business = house.Business;
            shown.FrontOpen = house.FrontOpen;
            house.Paint.CopyTo(shown.Paint, 0); // the paint job shows from the street
            shown.DriveThrus.UnionWith(house.DriveThrus); // and a drive-thru does

            foreach (var f in house.Furniture)
            {
                var kind = Catalog.Find(f.Id);
                bool hung = kind.OnWall || kind.OnWindow;
                bool inWindow = kind.OnWindow && HouseRules.TryGetEdgeBehind(house, f.Position, f.Yaw, EdgeKind.Window, out var w) && (!enclosed.Contains(w.Front) || !enclosed.Contains(w.Back));
                if (inWindow || SeenThing(hung ? f.Position + HouseLayout.Facing(f.Yaw) * 0.2f : f.Position, f.Yaw, hung ? Vector3.Zero : f.Box)) shown.Furniture.Add(f);
            }
            // What's in a safe stays a secret.
            shown.Loot.AddRange(house.Loot.Where(l => !l.InVault && l.Inside == null &&
                SeenThing(l.OnWall ? l.Position + HouseLayout.Facing(l.Yaw) * 0.2f : l.Position, l.Yaw, l.OnWall ? Vector3.Zero : l.Box)));
            shown.Cameras.AddRange(house.Cameras.Where(c => c.Smashable && Seen(Tile.At(c.Mount + HouseLayout.Facing(c.MountYaw) * 0.2f))));
            shown.Lights.AddRange(house.Lights.Where(l => !enclosed.Contains(Tile.At(l)) || Lights(l, sight, seen)));
            shown.HasAlarmPanel = house.HasAlarmPanel && Seen(Tile.At(house.AlarmPanel + HouseLayout.Facing(house.AlarmPanelYaw) * 0.2f));
            shown.AlarmPanel = house.AlarmPanel;
            shown.AlarmPanelYaw = house.AlarmPanelYaw;
            (shown.AlarmBoxSeen, shown.AlarmWatched) = (house.HasAlarmWire, house.AlarmWatched); // its box is out where anybody can look at it
            shown.Settle();
            // Neither does the dog's name, or where it goes when nobody can see it.
            (shown.Dog, shown.DogSeen) = (null, null);
            shown.DoorsSeenOpen = house.LeavesDoorsOpen && shown.Edges.Any(house.IsInnerDoor);
            if (house.Dog != null && BreakIn.RoundOf(house)?.Seen(p => Seen(Tile.At(p))) is { } round)
            {
                shown.Dog = new DogDef(house.Dog.Coat, "Dog");
                if (round.Legs.Any(l => !l.Hidden)) shown.DogSeen = round;
            }
            return shown;
        }

        static void LookIn(Edge opening, bool frontIsInside, Sight sight, HashSet<Tile> seen, HashSet<(int, int, int, bool)> seenEdges)
        {
            var inside = frontIsInside ? opening.Front : opening.Back;
            var inward = frontIsInside ? opening.Normal : -opening.Normal;
            var along = opening.AlongX ? Vector3.UnitX : Vector3.UnitZ;
            seen.Add(inside);
            for (int i = -2; i <= 2; i++)
            {
                var from = opening.Center + along * (i * 0.2f + 0.003f);
                for (float angle = -88.3f; angle < 89; angle += 1.5f)
                {
                    float turn = angle * MathF.PI / 180;
                    var way = inward * MathF.Cos(turn) + along * MathF.Sin(turn);
                    sight.Follow(from.X, from.Z, way.X, way.Z, inside, 30, e => seenEdges.Add(e), t => seen.Add(t));
                }
            }
        }

        /// <summary>True if this light shines on anything that can be seen.</summary>
        static bool Lights(Vector3 light, Sight sight, HashSet<Tile> seen)
        {
            var tile = Tile.At(light);
            foreach (var goal in seen.Where(t => t.Y == tile.Y))
            {
                if (goal.Equals(tile)) return true;
                var way = goal.Center + new Vector3(0.013f, 0, 0.007f) - light;
                way.Y = 0;
                float far = way.Length();
                way /= far;
                bool lit = false;
                sight.Follow(light.X, light.Z, way.X, way.Z, tile, far, null, t => lit |= t.Equals(goal));
                if (lit) return true;
            }
            return false;
        }
    }
}
