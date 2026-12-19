using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>What makes a house allowed.</summary>
    public static class HouseRules
    {
        /// <summary>Why this house can't be proved yet. Empty if it can.</summary>
        public static List<string> Problems(HouseLayout house)
        {
            var problems = new List<string>();
            bool hasDoor = house.Edges.Any(e => e.Kind == EdgeKind.FrontDoor);
            if (!hasDoor) problems.Add("Needs a front door");
            else if (!house.TryGetFrontDoor(out _, out _)) problems.Add("The front door has to lead outside");
            else if (!CanReachDoor(house)) problems.Add("The fence has to leave a way to the front door");
            if (house.Furniture.All(f => f.Id != Catalog.Vault)) problems.Add("Needs a vault");
            int floating = Floating(house).Select(t => t.Y).DefaultIfEmpty(0).Min();
            if (floating > 0) problems.Add($"Story {floating + 1} has floor hanging in the air");
            return problems;
        }

        /// <summary>True if someone on the sidewalk can walk to the front door.</summary>
        static bool CanReachDoor(HouseLayout house)
        {
            house.TryGetFrontDoor(out var door, out var outward);
            var goal = Tile.At(door.Center + outward * 0.5f);
            const int min = -HouseLayout.Yard, max = HouseLayout.LotSize + HouseLayout.Yard;
            var blocked = new HashSet<(int, int, bool)>(house.Fences.Concat(house.Edges.Where(e => e.Y == 0)).Select(e => (e.X, e.Z, e.AlongX)));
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
            var open = new HashSet<Tile>(climb.Select(t => t.Above));
            house.Floors.RemoveAll(open.Contains);
            house.Pits.RemoveAll(t => open.Contains(t) || climb.Contains(t));

            var floors = new HashSet<Tile>(house.Floors);
            house.Stairs.RemoveAll(s => !s.Tiles.All(floors.Contains));
            house.Settle();
            var rooms = house.Rooms;
            house.Edges.RemoveAll(e => e.Y > 0 && !rooms.Contains(e.Front) && !rooms.Contains(e.Back));
            house.Plates.RemoveAll(t => !floors.Contains(t) || climb.Contains(t));
            house.ElectricFloors.RemoveAll(t => !floors.Contains(t) || climb.Contains(t));
            house.Wires.RemoveAll(w => !house.Plates.Contains(w.Plate) || !house.ElectricFloors.Contains(w.Trap));
            house.Lights.RemoveAll(l => !rooms.Contains(Tile.At(l)));

            house.Furniture.RemoveAll(f => !Stands(house, f));
            house.Loot.RemoveAll(l => l.Inside == null && (l.OnWall ? !OnAWall(house, l.Position, l.Yaw) : !floors.Contains(Tile.At(l.Position))));
            var kept = new HashSet<LootDef>(house.Loot);
            house.Loot.RemoveAll(l => l.Inside != null && !kept.Contains(l.Inside)); // goes with its safe
            house.Cameras.RemoveAll(c => c.Smashable && !OnAWall(house, c.Mount, c.MountYaw));
            house.HasAlarmPanel &= OnAWall(house, house.AlarmPanel, house.AlarmPanelYaw);
            foreach (var loot in house.Loot.Where(l => !l.OnWall && !l.InVault && l.Inside == null)) Drop(house, loot);
            house.Settle();
        }

        static bool Stands(HouseLayout house, FurnitureDef f)
        {
            var kind = Catalog.Find(f.Id);
            return kind.OnWindow ? OnAWall(house, f.Position, f.Yaw, EdgeKind.Window) : kind.OnWall ? OnAWall(house, f.Position, f.Yaw) :
                Fits(house, f.Box, f.Position, f.Yaw, f, kind.Flat);
        }

        static bool TakesFloor(FurnitureDef f)
        {
            var kind = Catalog.Find(f.Id);
            return !kind.Flat && !kind.OnWall && !kind.OnWindow;
        }

        /// <summary>True if a thing can stand here: all on floor, off the stairs, and clear of walls and furniture.</summary>
        public static bool Fits(HouseLayout house, Vector3 box, Vector3 at, float yaw, FurnitureDef itself = null, bool flat = false)
        {
            const float slack = 0.02f, wall = 0.1f;
            var half = Footprint(box, yaw) - new Vector3(slack, 0, slack);
            int story = HouseLayout.StoryOf(at.Y);
            for (int x = (int)MathF.Floor(at.X - half.X); x <= (int)MathF.Floor(at.X + half.X); x++)
                for (int z = (int)MathF.Floor(at.Z - half.Z); z <= (int)MathF.Floor(at.Z + half.Z); z++)
                {
                    var tile = new Tile(x, z, story);
                    if (!house.Floors.Contains(tile) || house.Stairs.Any(s => s.Tiles.Contains(tile))) return false;
                }
            foreach (var e in house.Edges)
            {
                if (e.Y != story) continue;
                var off = at - e.Center;
                if (Math.Abs(off.X) < half.X + (e.AlongX ? 0.5f : wall) && Math.Abs(off.Z) < half.Z + (e.AlongX ? wall : 0.5f)) return false;
            }
            foreach (var f in house.Furniture)
            {
                if (flat || f == itself || HouseLayout.StoryOf(f.Position.Y) != story || !TakesFloor(f)) continue;
                var other = Footprint(f.Box, f.Yaw);
                if (Math.Abs(at.X - f.Position.X) < half.X + other.X - slack && Math.Abs(at.Z - f.Position.Z) < half.Z + other.Z - slack) return false;
            }
            return true;
        }

        /// <summary>True if a point is over a piece of furniture.</summary>
        public static bool Covers(FurnitureDef f, Vector3 p)
        {
            var half = Footprint(f.Box, f.Yaw);
            return Math.Abs(p.X - f.Position.X) <= half.X && Math.Abs(p.Z - f.Position.Z) <= half.Z;
        }

        /// <summary>Half the floor space a box takes up once it's turned.</summary>
        static Vector3 Footprint(Vector3 box, float yaw)
        {
            var facing = HouseLayout.Facing(yaw);
            float x = Math.Abs(facing.X), z = Math.Abs(facing.Z);
            return new Vector3(box.X * z + box.Z * x, 0, box.X * x + box.Z * z) / 2;
        }

        static bool OnAWall(HouseLayout house, Vector3 at, float yaw, EdgeKind kind = EdgeKind.Wall)
        {
            var behind = at - HouseLayout.Facing(yaw) * 0.1f;
            foreach (var e in house.Edges)
            {
                if (e.Kind != kind || e.Y != HouseLayout.StoryOf(at.Y)) continue;
                var off = behind - e.Center;
                float across = e.AlongX ? off.Z : off.X, along = e.AlongX ? off.X : off.Z;
                if (Math.Abs(across) < 0.05f && Math.Abs(along) <= 0.51f) return true;
            }
            return false;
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
