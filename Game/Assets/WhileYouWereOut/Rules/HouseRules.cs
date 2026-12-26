using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>What makes a house allowed.</summary>
    public static class HouseRules
    {
        /// <summary>Why this house can't be proved yet. Empty if it can. Each one says what's wrong, then what to do about it.</summary>
        public static List<string> Problems(HouseLayout house)
        {
            var problems = new List<string>();
            var doors = house.Edges.Where(e => e.Kind == EdgeKind.FrontDoor).ToList();
            if (house.Rooms.Count == 0) problems.Add($"There's no {(house.Business == null ? "house" : "shop")} here yet. Pick Room under Building, and drag one out on the lot.");
            else if (doors.Count == 0) problems.Add("There's no front door. Pick Front door under Building, then click an outside wall on story 1.");
            else if (!house.TryGetFrontDoor(out _, out _))
                problems.Add($"The front door ({Place(doors[0].Center)}) doesn't lead outside. It needs a room on one side and the yard on the other.");
            else if (!CanReachDoor(house)) problems.Add($"Nobody can walk from the sidewalk to the front door ({Place(doors[0].Center)}). Open up the fence, or put a gate in it.");
            if (house.Business == null && house.Furniture.All(f => f.Id != Catalog.Vault)) problems.Add("There's no vault, and that's where your cash is kept. Pick one under Vault, and put it on any floor you can walk to.");
            if (house.UsesPower && house.Gears.All(g => g.Kind != GearKind.Breaker))
                problems.Add($"There's no breaker box to run your {string.Join(", ", Powered(house))}. Pick Breaker box under Wiring, then click an inside wall.");
            if (problems.Count == 0 && house.Business is { Opened: true } shop && shop.Trouble(house) is { } trouble) problems.Add(trouble);
            if (problems.Count == 0 && house.Business is { } place && house.DogHome is { Id: Dogs.Bed } bed && !place.IsBack(bed.Position)) problems.Add($"The dog's bed is out front with the customers ({Place(bed.Position)}). Move it into the back.");
            var floating = Floating(house).OrderBy(t => t.Y).ToList();
            if (floating.Count > 0) problems.Add($"{Count(floating.Count, "floor tile")} on story {floating[0].Y + 1} {(floating.Count == 1 ? "has" : "have")} nothing underneath to hold it up ({Place(floating[0].Center)}). It's marked in red. Build walls below it on story {floating[0].Y}, or take it out.");
            return problems;
        }

        /// <summary>Everywhere on the ground floor a front door could go: what's between a room and the yard.</summary>
        public static IEnumerable<Edge> DoorSpots(HouseLayout house) =>
            house.Edges.Where(e => e.Y == 0 && e.Kind != EdgeKind.FrontDoor && house.Rooms.Contains(e.Front) != house.Rooms.Contains(e.Back));

        /// <summary>True if there's a camera with nothing to run it. The one by the front door has its own power.</summary>
        public static bool CamerasAreDead(HouseLayout house) => house.Cameras.Any(c => c.Smashable) && house.Gears.All(g => g.Kind != GearKind.Breaker);

        static string Count(int n, string thing) => n == 1 ? "1 " + thing : $"{n} {thing}s";

        /// <summary>Everything in the house that needs electricity, by name.</summary>
        static IEnumerable<string> Powered(HouseLayout house)
        {
            if (house.ElectricFloors.Count > 0) yield return "electric floor";
            if (house.Trapdoors.Count > 0) yield return "trapdoors";
            if (house.Hangings.Any(h => h.Kind == HangingKind.Piano)) yield return "piano";
            if (house.Hangings.Any(h => h.Kind != HangingKind.Piano)) yield return "paint cans";
            if (house.Edges.Any(e => e.Kind == EdgeKind.SlamDoor)) yield return "slamming doors";
            if (house.Cameras.Any(c => c.Smashable)) yield return "cameras";
            if (house.Gears.Any(g => !g.LooksLikeBreaker)) yield return "wiring boxes";
        }

        /// <summary>Roughly where something is, the way somebody standing in the street would say it.</summary>
        public static string Place(Vector3 at)
        {
            if (!(Math.Abs(at.X) < 1000 && Math.Abs(at.Y) < 1000 && Math.Abs(at.Z) < 1000)) return "nowhere on the lot";
            const float third = HouseLayout.LotSize / 3f;
            string side = at.X < third ? "left" : at.X < third * 2 ? "" : "right", depth = at.Z < third ? "front" : at.Z < third * 2 ? "" : "back";
            string spot = side == "" && depth == "" ? "in the middle" : side == "" ? $"at the {depth}" : depth == "" ? $"on the {side}" : $"at the {depth} {side}";
            return $"story {HouseLayout.StoryOf(at.Y) + 1}, {spot}";
        }

        const int MostThings = 600;

        /// <summary>Why a house couldn't have come from the game at all, or null if it's fine. For a server, which can't trust what it's sent. Shop is the one it's meant to be, if it isn't a house.</summary>
        public static string Refusal(HouseLayout house, Business shop = null) => Refusal(house, shop, false);

        /// <summary>
        /// Why a change can't be made, or null if it can. It's what the server would say, asked before anything's paid for. A house that was
        /// already wrong can still be changed, or there'd be no putting it right.
        /// </summary>
        public static string Blocks(HouseLayout before, HouseLayout after)
        {
            string no = Refusal(after, after.Business, true);
            if (no == null || Refusal(before, before.Business, true) == null) return no;
            if (after.Business?.Refusal(after) is { } shop) return shop;
            return CamerasAreDead(after) && (!CamerasAreDead(before) || after.Cameras.Count > before.Cameras.Count) ? NeedsBreaker : null;
        }

        const string NeedsBreaker = "The cameras need the breaker box. Take them out first, or move it instead";

        static string Refusal(HouseLayout house, Business shop, bool building)
        {
            // Anything here means the game let something through that it shouldn't have, so each one says enough to track it down.
            string bug = building ? "" : " Undo your last change, or take it out. The game shouldn't have allowed it, so it's a bug worth reporting.";
            string Over(int have, int most, string things) => building ? $"A house can only have {most} {things}" : $"This house has {have} {things}, and the most it can have is {most}. Take out {have - most}.";
            string Off(string what, Vector3 at) => FormattableString.Invariant($"The {what} at {at.X:0.#}, {at.Z:0.#} ({Place(at)}) is off the property.") + bug;
            string Twice(string what, Vector3 at) => $"There are two {what} in the same spot ({Place(at)}).{bug}";

            if (shop?.Refusal(house) is { } no) return no;
            if (shop == null && (house.Business != null || house.Furniture.Cast<Placed>().Concat(house.Loot).Any(p => Catalog.Find(p.Id)?.Group == Catalog.ShopFittings))) return "That belongs in a shop, and this is a house. Take it out.";
            int things = house.Furniture.Count + house.Loot.Count;
            if (things > MostThings) return Over(things, MostThings, "pieces of furniture and valuables");
            if (house.Cameras.Count > HouseLayout.MaxCameras) return Over(house.Cameras.Count, HouseLayout.MaxCameras, "cameras, counting the one by the front door");
            if (house.Lights.Count > HouseLayout.MaxLights) return Over(house.Lights.Count, HouseLayout.MaxLights, "ceiling lights");
            if (house.Gears.Count > Gear.Most) return Over(house.Gears.Count, Gear.Most, "wiring boxes");
            if (house.Hangings.Count > Hanging.Most) return Over(house.Hangings.Count, Hanging.Most, "pianos and paint cans");
            if (house.Wires.Count > 4000) return Over(house.Wires.Count, 4000, "wires");

            static bool Near(Vector3 p) => p.X > -4 && p.Z > -4 && p.X < HouseLayout.LotSize + 4 && p.Z < HouseLayout.LotSize + 4 &&
                p.Y > -1 && p.Y < HouseLayout.StoryHeight * (HouseLayout.MaxStories + 1); // false for numbers that aren't numbers
            static bool OnLot(Tile t) => t.X >= 0 && t.Z >= 0 && t.Y >= 0 && t.X < HouseLayout.LotSize && t.Z < HouseLayout.LotSize && t.Y < HouseLayout.MaxStories;
            static int Repeat<T>(IReadOnlyList<T> all)
            {
                var seen = new HashSet<T>();
                for (int i = 0; i < all.Count; i++)
                    if (!seen.Add(all[i])) return i;
                return -1;
            }
            string Tiles(string what, IEnumerable<Tile> tiles)
            {
                var all = tiles.ToList();
                foreach (var t in all)
                    if (!OnLot(t)) return Off(what, t.Center);
                return Repeat(all) is int i && i >= 0 ? Twice(what + " tiles", all[i].Center) : null;
            }

            string wrong = Tiles("floor", house.Floors) ?? Tiles("pit", house.Pits) ?? Tiles("pressure plate", house.Plates) ?? Tiles("electric floor", house.ElectricFloors) ??
                Tiles("trapdoor", house.Trapdoors) ?? Tiles("tripwire", house.Tripwires.Select(t => t.Tile)) ?? Tiles("snare", house.Snares) ?? Tiles("wiring box", house.Gears.Select(g => g.Tile)) ??
                Tiles("piano or paint can", house.Hangings.Select(h => h.Tile)) ?? Tiles("floor and pit", house.Floors.Concat(house.Pits)) ??
                Tiles("floor trap", house.Plates.Concat(house.ElectricFloors).Concat(house.Trapdoors).Concat(house.Tripwires.Select(t => t.Tile)).Concat(house.Snares));
            if (wrong != null) return wrong;

            var breakers = house.Gears.Where(g => g.Kind == GearKind.Breaker).ToList();
            if (breakers.Count > 1) return $"This house has {breakers.Count} breaker boxes, and it can only have one. The second is at {Place(breakers[1].Mount)}.{bug}";
            if (CamerasAreDead(house)) return building ? NeedsBreaker : "Cameras run off a breaker box, and this house hasn't got one. Pick Breaker box under Wiring and click an inside wall, or take the cameras out.";
            foreach (var g in house.Gears)
                if (g.Seconds < (g.Kind == GearKind.Timer ? 1 : 0) || g.Seconds > Gear.LongestWait) return $"The timer at {Place(g.Mount)} is set to {g.Seconds} seconds. It has to be from 1 to {Gear.LongestWait}.{bug}";
            if (Repeat(house.Wires.Select(w => (w.From, w.To)).ToList()) is int wire && wire >= 0) return Twice("wires", house.Wires[wire].From.Tile.Center);

            foreach (var e in house.Edges)
                if (!(e.X >= 0 && e.Z >= 0 && e.Y >= 0 && e.Y < HouseLayout.MaxStories && Enum.IsDefined(typeof(EdgeKind), e.Kind) &&
                    e.X < HouseLayout.LotSize + (e.AlongX ? 0 : 1) && e.Z < HouseLayout.LotSize + (e.AlongX ? 1 : 0))) return Off("wall, door or window", e.Center);
            if (Repeat(house.Edges.Select(e => (e.X, e.Z, e.Y, e.AlongX)).ToList()) is int edge && edge >= 0) return Twice("walls, doors or windows", house.Edges[edge].Center);
            var fronts = house.Edges.Where(e => e.Kind == EdgeKind.FrontDoor).ToList();
            if (fronts.Count > 1) return $"This house has {fronts.Count} front doors, and it can only have one. The second is at {Place(fronts[1].Center)}.{bug}";
            if (Repeat(house.Fences.Select(f => (f.Line.X, f.Line.Z, f.Line.AlongX)).ToList()) is int fence && fence >= 0) return Twice("pieces of fence", house.Fences[fence].Line.Center);
            foreach (var s in house.Stairs)
                if (s.Foot.Y >= HouseLayout.MaxStories - 1) return $"The stairs at {Place(s.Center)} go up past story {HouseLayout.MaxStories}, the highest there is.{bug}";
            var steps = house.Stairs.SelectMany(s => s.Tiles).ToList();
            if (Repeat(steps) is int step && step >= 0) return Twice("sets of stairs", steps[step].Center);

            if (house.Furniture.Count(f => Dogs.IsHome(f.Id)) > 1) return "This house has beds for two dogs, and it can only have one dog." + bug;
            // Each vault shows all the cash there is, so a second one would be the same money twice.
            if (house.Furniture.Count(f => f.Id == Catalog.Vault) > 1) return "This house has two vaults, and it can only have one." + bug;
            foreach (var f in house.Furniture)
                if (!Near(f.Position) || !(Math.Abs(f.Yaw) < 1000)) return Off(Catalog.Find(f.Id)?.Name ?? f.Id, f.Position);
            foreach (var l in house.Loot)
                if (!Near(l.Position) || !(Math.Abs(l.Yaw) < 1000)) return Off(l.Name, l.Position);
            // The one by the front door isn't the player's doing. It comes with the door, and can look out past the edge of the lot.
            foreach (var c in house.Cameras.Where(c => c.Smashable))
            {
                if (c.Name.Length > 40) return $"The name of the camera at {Place(c.Mount)} is too long. It can be up to 40 letters.";
                if (!Near(c.Mount) || !Near(c.Position) || !(Math.Abs(c.MountYaw) < 1000)) return Off(c.Name + " camera", c.Mount);
                if (!Near(c.LookAt)) return $"The {c.Name} camera ({Place(c.Mount)}) is pointed at something off the property. Take it out, and aim it somewhere closer.";
                if (!(c.FieldOfView >= 20 && c.FieldOfView <= 120)) return $"The {c.Name} camera ({Place(c.Mount)}) has a lens that doesn't exist.{bug}";
            }
            foreach (var l in house.Lights)
                if (!Near(l)) return Off("ceiling light", l);
            return house.HasAlarmPanel && (!Near(house.AlarmPanel) || !(Math.Abs(house.AlarmPanelYaw) < 1000)) ? Off("alarm panel", house.AlarmPanel) : null;
        }

        /// <summary>True if someone on the sidewalk can walk to the front door.</summary>
        static bool CanReachDoor(HouseLayout house)
        {
            house.TryGetFrontDoor(out var door, out var outward);
            var goal = Tile.At(door.Center + outward * 0.5f);
            const int min = -HouseLayout.Yard, max = HouseLayout.LotSize + HouseLayout.Yard;
            var blocked = new HashSet<(int, int, bool)>(house.Fences.Where(f => !f.IsGate).Select(f => f.Line).Concat(house.Edges.Where(e => e.Y == 0)).Select(e => (e.X, e.Z, e.AlongX)));
            var seen = new HashSet<Tile>();
            var next = new Stack<Tile>();
            void Reach(int x, int z)
            {
                var tile = new Tile(x, z);
                if (x >= min && x < max && z >= min - 1 && z < max && !house.Rooms.Contains(tile) && seen.Add(tile)) next.Push(tile);
            }
            Reach(min, min - 1); // the sidewalk
            while (next.Count > 0)
            {
                var t = next.Pop();
                if (t.Equals(goal)) return true;
                if (!blocked.Contains((t.X, t.Z, false))) Reach(t.X - 1, t.Z);
                if (!blocked.Contains((t.X + 1, t.Z, false))) Reach(t.X + 1, t.Z);
                if (!blocked.Contains((t.X, t.Z, true))) Reach(t.X, t.Z - 1);
                if (!blocked.Contains((t.X, t.Z + 1, true))) Reach(t.X, t.Z + 1);
            }
            return false;
        }

        /// <summary>Upstairs floor that isn't joined to any floor with a wall under it.</summary>
        public static List<Tile> Floating(HouseLayout house)
        {
            var left = new HashSet<Tile>(house.Floors.Concat(house.Pits).Where(t => t.Y > 0));
            var held = new HashSet<Tile>(house.Edges.SelectMany(e => new[] { e.Front.Above, e.Back.Above }));
            var floating = new List<Tile>();
            while (left.Count > 0)
            {
                var group = new List<Tile>();
                var next = new Stack<Tile>();
                next.Push(left.First());
                left.Remove(next.Peek());
                while (next.Count > 0)
                {
                    var t = next.Pop();
                    group.Add(t);
                    foreach (var n in new[] { new Tile(t.X + 1, t.Z, t.Y), new Tile(t.X - 1, t.Z, t.Y), new Tile(t.X, t.Z + 1, t.Y), new Tile(t.X, t.Z - 1, t.Y) })
                        if (left.Remove(n)) next.Push(n);
                }
                if (!group.Any(held.Contains)) floating.AddRange(group);
            }
            return floating;
        }

        /// <summary>Clears away whatever the last change left standing on nothing, then settles the house.</summary>
        public static void Tidy(HouseLayout house)
        {
            var climb = new HashSet<Tile>(house.Stairs.SelectMany(s => s.Tiles));
            var open = new HashSet<Tile>(house.Stairs.SelectMany(s => s.Open).Select(t => t.Above));
            house.Floors.RemoveAll(open.Contains);
            house.Pits.RemoveAll(t => open.Contains(t) || climb.Contains(t));
            var pits = new HashSet<Tile>(house.Pits);
            house.Floors.RemoveAll(pits.Contains);

            var floors = new HashSet<Tile>(house.Floors);
            house.Stairs.RemoveAll(s => !s.Tiles.All(floors.Contains));
            house.Settle();
            var rooms = house.Rooms;
            house.Edges.RemoveAll(e => e.Y > 0 && !rooms.Contains(e.Front) && !rooms.Contains(e.Back));
            house.Plates.RemoveAll(t => !floors.Contains(t) || climb.Contains(t));
            house.ElectricFloors.RemoveAll(t => !floors.Contains(t) || climb.Contains(t));
            house.Trapdoors.RemoveAll(t => !floors.Contains(t) || climb.Contains(t));
            house.Tripwires.RemoveAll(t => !floors.Contains(t.Tile) || climb.Contains(t.Tile));
            house.Snares.RemoveAll(t => !floors.Contains(t) || climb.Contains(t));
            house.Gears.RemoveAll(g => !OnAWall(house, g.OnWall, g.Yaw));
            house.Hangings.RemoveAll(h => !CanHang(house, h));
            var nodes = house.Nodes();
            house.Wires.RemoveAll(w => !nodes.TryGetValue(w.From, out var from) || !from.sends || !nodes.TryGetValue(w.To, out var to) || !to.listens || w.From.Equals(w.To));
            // Something moved onto another that's wired to the same thing has the same wire twice.
            var strung = new HashSet<(Node, Node)>();
            house.Wires.RemoveAll(w => !strung.Add((w.From, w.To)));
            house.Lights.RemoveAll(l => !rooms.Contains(Tile.At(l)));

            house.Furniture.RemoveAll(f => !Stands(house, f));
            house.Loot.RemoveAll(l => l.Inside == null && (l.OnWall ? !OnAWall(house, l.Position, l.Yaw) : !floors.Contains(Tile.At(l.Position)) || house.Trapdoors.Contains(Tile.At(l.Position))));
            foreach (var hung in house.Loot.Where(l => l.OnWall && !l.InVault && l.Inside == null).Cast<Placed>().Concat(house.Furniture.Where(f => Catalog.Find(f.Id).OnWall))) FitOnWall(house, ref hung.Position, hung.Yaw, hung.Box.X);
            var kept = new HashSet<Placed>(house.Loot.Cast<Placed>().Concat(house.Furniture));
            house.Loot.RemoveAll(l => l.Inside != null && !kept.Contains(l.Inside)); // goes with what it was in
            house.Cameras.RemoveAll(c => c.Smashable && !OnAWall(house, c.Mount, c.MountYaw) && !InACorner(house, c.Mount, c.MountYaw));
            house.HasAlarmPanel &= OnAWall(house, house.AlarmPanel, house.AlarmPanelYaw);
            house.AlarmWatched &= house.HasAlarmPanel && house.Business == null; // a shop's has no wire outside to watch
            house.AlarmBoxSeen = false; // nobody gets a box without the alarm
            foreach (var loot in house.Loot.Where(l => !l.OnWall && !l.InVault && l.Inside == null)) Drop(house, loot);
            house.Settle();
            house.Business = house.Business?.After(house);
        }

        static bool Stands(HouseLayout house, FurnitureDef f)
        {
            var kind = Catalog.Find(f.Id);
            return kind.OnWindow ? OnAWall(house, f.Position, f.Yaw, EdgeKind.Window) : kind.OnWall ? OnAWall(house, f.Position, f.Yaw) :
                Fits(house, f.Box, f.Position, f.Yaw, f, kind.Flat, kind.Outdoors);
        }

        /// <summary>True if there's ceiling over this spot, and nothing in the way of what would hang from it.</summary>
        public static bool CanHang(HouseLayout house, Hanging h)
        {
            var above = h.Tile.Above;
            if (!house.Floors.Contains(h.Tile) || house.Pits.Contains(above) || house.Trapdoors.Contains(above) || house.Stairs.Any(s => s.Tiles.Any(t => t.Equals(h.Tile) || t.Above.Equals(above)))) return false;
            var half = Footprint(h.Box, h.Yaw);
            foreach (var e in house.Edges)
            {
                var off = h.Tile.Center - e.Center;
                if (e.Y == h.Tile.Y && Math.Abs(off.X) < half.X + (e.AlongX ? 0.5f : 0.1f) - 0.02f && Math.Abs(off.Z) < half.Z + (e.AlongX ? 0.1f : 0.5f) - 0.02f) return false;
            }
            foreach (var o in house.Hangings)
            {
                if (o.Tile.Equals(h.Tile) || o.Tile.Y != h.Tile.Y) continue;
                var other = Footprint(o.Box, o.Yaw);
                var off = h.Tile.Center - o.Tile.Center;
                if (Math.Abs(off.X) < half.X + other.X && Math.Abs(off.Z) < half.Z + other.Z) return false;
            }
            return true;
        }

        internal static bool TakesFloor(FurnitureDef f)
        {
            var kind = Catalog.Find(f.Id);
            return !kind.Flat && !kind.OnWall && !kind.OnWindow;
        }

        /// <summary>True if a thing can stand here: all on floor, off the stairs, and clear of walls and furniture.</summary>
        public static bool Fits(HouseLayout house, Vector3 box, Vector3 at, float yaw, FurnitureDef itself = null, bool flat = false, bool outdoors = false) => WhyNotFit(house, box, at, yaw, itself, flat, outdoors) == null;

        /// <summary>What's in the way of a thing standing here, or null if nothing is.</summary>
        public static string WhyNotFit(HouseLayout house, Vector3 box, Vector3 at, float yaw, FurnitureDef itself = null, bool flat = false, bool outdoors = false)
        {
            const float slack = 0.02f, wall = 0.1f;
            var half = Footprint(box, yaw) - new Vector3(slack, 0, slack);
            int story = HouseLayout.StoryOf(at.Y);
            if (outdoors && (story != 0 || !(at.X - half.X > -HouseLayout.Yard && at.Z - half.Z > -HouseLayout.Yard && at.X + half.X < HouseLayout.LotSize + HouseLayout.Yard && at.Z + half.Z < HouseLayout.LotSize + HouseLayout.Yard))) return "That's off your property";
            for (int x = (int)MathF.Floor(at.X - half.X); x <= (int)MathF.Floor(at.X + half.X); x++)
                for (int z = (int)MathF.Floor(at.Z - half.Z); z <= (int)MathF.Floor(at.Z + half.Z); z++)
                {
                    var tile = new Tile(x, z, story);
                    if (outdoors)
                    {
                        if (house.Rooms.Contains(tile)) return "It goes outside, on the grass";
                        continue;
                    }
                    if (!house.Floors.Contains(tile)) return house.Pits.Contains(tile) ? "Part of it would be over a pit" : "It all has to be on floor";
                    if (house.Trapdoors.Contains(tile)) return "Part of it would be on a trapdoor";
                    if (house.Stairs.Any(s => s.Tiles.Contains(tile))) return "The stairs are in the way";
                }
            foreach (var e in house.Edges)
            {
                if (e.Y != story) continue;
                var off = at - e.Center;
                if (outdoors && e.IsDoor && Math.Abs(off.X) < half.X + (e.AlongX ? 0.4f : 0.8f) && Math.Abs(off.Z) < half.Z + (e.AlongX ? 0.8f : 0.4f)) return "It would block a door";
                if (Math.Abs(off.X) < half.X + (e.AlongX ? 0.5f : wall) && Math.Abs(off.Z) < half.Z + (e.AlongX ? wall : 0.5f)) return e.IsWall ? "There's a wall in the way" : e.IsDoor ? "It would block a door" : "There's a window or doorway in the way";
            }
            foreach (var f in house.Fences)
            {
                if (!outdoors) break;
                var off = at - f.Line.Center;
                float room = f.IsGate ? 0.6f : wall;
                if (Math.Abs(off.X) < half.X + (f.Line.AlongX ? 0.5f : room) && Math.Abs(off.Z) < half.Z + (f.Line.AlongX ? room : 0.5f)) return f.IsGate ? "It would block the gate" : "There's a fence in the way";
            }
            foreach (var f in house.Furniture)
            {
                if (flat || f == itself || HouseLayout.StoryOf(f.Position.Y) != story || !TakesFloor(f)) continue;
                var other = Footprint(f.Box, f.Yaw);
                if (Math.Abs(at.X - f.Position.X) < half.X + other.X - slack && Math.Abs(at.Z - f.Position.Z) < half.Z + other.Z - slack) return $"The {Catalog.Find(f.Id).Name.ToLowerInvariant()} is in the way";
            }
            return null;
        }

        /// <summary>True if a point is over a piece of furniture.</summary>
        public static bool Covers(FurnitureDef f, Vector3 p)
        {
            var half = Footprint(f.Box, f.Yaw);
            return Math.Abs(p.X - f.Position.X) <= half.X && Math.Abs(p.Z - f.Position.Z) <= half.Z;
        }

        /// <summary>Half the floor space a box takes up once it's turned.</summary>
        public static Vector3 Footprint(Vector3 box, float yaw)
        {
            var facing = HouseLayout.Facing(yaw);
            float x = Math.Abs(facing.X), z = Math.Abs(facing.Z);
            return new Vector3(box.X * z + box.Z * x, 0, box.X * x + box.Z * z) / 2;
        }

        static bool OnAWall(HouseLayout house, Vector3 at, float yaw, EdgeKind kind = EdgeKind.Wall) => TryGetEdgeBehind(house, at, yaw, kind, out _);

        /// <summary>How far out from each wall something in a corner sits.</summary>
        public const float CornerOut = 0.1f;

        /// <summary>
        /// True if this is in a corner where two walls meet, facing out of it at 45 degrees. Only cameras go there: they see more
        /// of the room from it.
        /// </summary>
        public static bool InACorner(HouseLayout house, Vector3 at, float yaw)
        {
            if (Math.Abs(Math.IEEERemainder(yaw - 45, 90)) > 0.5f) return false;
            var facing = HouseLayout.Facing(yaw);
            int sx = Math.Sign(facing.X), sz = Math.Sign(facing.Z);
            float cx = at.X - sx * CornerOut, cz = at.Z - sz * CornerOut;
            int x = (int)MathF.Round(cx), z = (int)MathF.Round(cz), y = HouseLayout.StoryOf(at.Y);
            if (Math.Abs(cx - x) > 0.02f || Math.Abs(cz - z) > 0.02f) return false;
            bool Wall(int ex, int ez, bool alongX) => house.Edges.Any(e => e.IsWall && e.X == ex && e.Z == ez && e.Y == y && e.AlongX == alongX);
            return Wall(sx > 0 ? x : x - 1, z, true) && Wall(x, sz > 0 ? z : z - 1, false);
        }

        /// <summary>The wall or window that something is hung on.</summary>
        public static bool TryGetEdgeBehind(HouseLayout house, Vector3 at, float yaw, EdgeKind kind, out Edge edge)
        {
            var behind = at - HouseLayout.Facing(yaw) * 0.1f;
            foreach (var e in house.Edges)
            {
                if (e.Kind != kind && !(kind == EdgeKind.Wall && e.IsWall) || e.Y != HouseLayout.StoryOf(at.Y)) continue;
                var off = behind - e.Center;
                float across = e.AlongX ? off.Z : off.X, along = e.AlongX ? off.X : off.Z;
                edge = e;
                if (Math.Abs(across) < 0.05f && Math.Abs(along) <= 0.51f) return true;
            }
            edge = default;
            return false;
        }

        const float WallFace = 0.1f; // how far a wall's two sides are from its middle

        /// <summary>
        /// Slides something this wide along the wall it's on until none of it is in the next wall, over a window or a doorway, or on whatever
        /// else is hanging there. False if there isn't the room, and then it stays where it was.
        /// </summary>
        public static bool FitOnWall(HouseLayout house, ref Vector3 at, float yaw, float wide, IEnumerable<(Vector3 at, float wide)> others = null)
        {
            if (!TryGetEdgeBehind(house, at, yaw, EdgeKind.Wall, out var edge)) return false;
            var outward = HouseLayout.Facing(yaw);
            bool alongX = edge.AlongX, front = (alongX ? outward.Z : outward.X) > 0;
            int line = alongX ? edge.Z : edge.X, room = front ? line : line - 1; // the tiles on this side of it
            bool Carries(int i) => house.Edges.Any(e => e.IsWall && e.Y == edge.Y && e.AlongX == alongX && (alongX ? e.Z == line && e.X == i : e.X == line && e.Z == i));
            bool Meets(int i) => house.Edges.Any(e => e.Y == edge.Y && e.AlongX != alongX && (alongX ? e.X == i && e.Z == room : e.Z == i && e.X == room));
            int from = alongX ? edge.X : edge.Z, to = from + 1;
            while (!Meets(from) && Carries(from - 1)) from--;
            while (!Meets(to) && Carries(to)) to++;
            float low = from + (Meets(from) ? WallFace : 0), high = to - (Meets(to) ? WallFace : 0), middle = alongX ? at.X : at.Z;
            foreach (var other in others ?? Enumerable.Empty<(Vector3 at, float wide)>())
            {
                if (Math.Abs(Vector3.Dot(other.at - at, outward)) > WallFace) continue; // on another wall, or the other side of this one
                float there = alongX ? other.at.X : other.at.Z;
                if (there < middle) low = Math.Max(low, there + other.wide / 2);
                else high = Math.Min(high, there - other.wide / 2);
            }
            if (high - low < wide - 0.001f) return false;
            float goes = Math.Clamp(middle, Math.Min(low + wide / 2, high - wide / 2), high - wide / 2);
            if (Math.Abs(goes - middle) < 0.001f) return true;
            if (alongX) at.X = goes;
            else at.Z = goes;
            return true;
        }

        /// <summary>Lowers loot onto the floor if the furniture it was standing on has gone.</summary>
        static void Drop(HouseLayout house, LootDef loot)
        {
            float floor = HouseLayout.StoryOf(loot.Position.Y) * HouseLayout.StoryHeight;
            if (loot.Position.Y < floor + 0.01f) return;
            if (house.Furniture.Any(f => Covers(f, loot.Position) && HouseLayout.StoryOf(f.Position.Y) == HouseLayout.StoryOf(floor) && Catalog.Find(f.Id).Surface > 0)) return;
            loot.Position.Y = floor;
        }
    }
}
