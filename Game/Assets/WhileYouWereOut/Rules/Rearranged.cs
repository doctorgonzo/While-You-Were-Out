using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Where the things in a proved house could be moved to without proving it again: anywhere you can walk to from
    /// something that's been proved already, without stepping on a trap or getting through a locked door.
    /// It would sooner say no than be wrong.
    /// </summary>
    public sealed class Rearranged
    {
        const int PerTile = 4, Side = HouseLayout.LotSize * PerTile;
        const float Body = 0.2f, Arm = 1.2f, Highest = 2.3f;

        readonly HouseLayout _house;
        readonly List<Edge> _solid; // what you can't walk or reach through
        readonly int[,,] _parts = new int[HouseLayout.MaxStories, Side, Side]; // which connected part of the floor each bit is in, or 0
        readonly HashSet<int> _proved = new HashSet<int>();

        public Rearranged(HouseLayout house)
        {
            _house = house;
            _solid = house.Edges.Where(e => e.Kind != EdgeKind.Doorway && e.Kind != EdgeKind.Door).ToList();
            Divide();
            if (house.TryGetFrontDoor(out var door, out var outward)) Prove(door.Center - outward * 0.5f);
            foreach (var loot in house.Loot.Where(l => !(l.Inside is LootDef))) Prove(loot.Position);
        }

        /// <summary>True if something here could be got at by anyone who can get at the rest.</summary>
        public bool CanReach(Vector3 at) => PartsNear(at).Any(_proved.Contains);

        /// <summary>If there are different ways to have got to it, there's no telling which one was used.</summary>
        void Prove(Vector3 at)
        {
            var near = PartsNear(at);
            if (near.Count == 1) _proved.UnionWith(near);
        }

        static Vector3 Middle(int x, int z, int story) => new Vector3((x + 0.5f) / PerTile, story * HouseLayout.StoryHeight, (z + 0.5f) / PerTile);

        void Divide()
        {
            var floor = new HashSet<Tile>(_house.Floors);
            floor.ExceptWith(_house.Pits);
            floor.ExceptWith(_house.Plates);
            floor.ExceptWith(_house.ElectricFloors);
            floor.ExceptWith(_house.Trapdoors);
            floor.ExceptWith(_house.Tripwires.Select(t => t.Tile));
            floor.ExceptWith(_house.Snares);
            floor.ExceptWith(_house.Stairs.SelectMany(s => s.Tiles));
            floor.RemoveWhere(t => _house.Hangings.Any(h => h.Tile.Y == t.Y && Math.Abs(h.Tile.X - t.X) <= 1 && Math.Abs(h.Tile.Z - t.Z) <= 1) || _house.Gears.Any(g => Senses(g, t)));
            var free = new bool[HouseLayout.MaxStories, Side, Side];
            foreach (var t in floor)
            {
                if (t.X < 0 || t.Z < 0 || t.Y < 0 || t.X >= HouseLayout.LotSize || t.Z >= HouseLayout.LotSize || t.Y >= HouseLayout.MaxStories) continue;
                var walls = _solid.Where(e => e.Y == t.Y && Math.Abs(e.Center.X - t.Center.X) < 1.6f && Math.Abs(e.Center.Z - t.Center.Z) < 1.6f).ToList();
                var things = _house.Furniture.Where(f => HouseLayout.StoryOf(f.Position.Y) == t.Y && HouseRules.TakesFloor(f) && Math.Abs(f.Position.X - t.Center.X) < 3 && Math.Abs(f.Position.Z - t.Center.Z) < 3).ToList();
                for (int x = t.X * PerTile; x < (t.X + 1) * PerTile; x++)
                    for (int z = t.Z * PerTile; z < (t.Z + 1) * PerTile; z++)
                    {
                        var p = Middle(x, z, t.Y);
                        free[t.Y, x, z] = !walls.Any(e => Math.Abs(p.X - e.Center.X) < Body + (e.AlongX ? 0.5f : 0) && Math.Abs(p.Z - e.Center.Z) < Body + (e.AlongX ? 0 : 0.5f)) &&
                            !things.Any(f => HouseRules.Footprint(f.Box, f.Yaw) is var half && Math.Abs(p.X - f.Position.X) < half.X + Body && Math.Abs(p.Z - f.Position.Z) < half.Z + Body);
                    }
            }

            int part = 0;
            var next = new Stack<(int x, int z)>();
            for (int y = 0; y < HouseLayout.MaxStories; y++)
                for (int x = 0; x < Side; x++)
                    for (int z = 0; z < Side; z++)
                    {
                        if (!free[y, x, z] || _parts[y, x, z] != 0) continue;
                        part++;
                        void Reach(int i, int j)
                        {
                            if (i < 0 || j < 0 || i >= Side || j >= Side || !free[y, i, j] || _parts[y, i, j] != 0) return;
                            _parts[y, i, j] = part;
                            next.Push((i, j));
                        }
                        Reach(x, z);
                        while (next.Count > 0)
                        {
                            var (i, j) = next.Pop();
                            Reach(i - 1, j);
                            Reach(i + 1, j);
                            Reach(i, j - 1);
                            Reach(i, j + 1);
                        }
                    }
        }

        /// <summary>Walls don't count, which only makes it stricter.</summary>
        static bool Senses(Gear gear, Tile tile)
        {
            if (gear.Kind != GearKind.Sensor || gear.Tile.Y != tile.Y) return false;
            var off = tile.Center - gear.Tile.Center;
            return off.Length() <= BreakIn.SensorRange + 1 && Vector3.Dot(off, HouseLayout.Facing(gear.Yaw)) >= off.Length() * 0.5f - 0.5f;
        }

        HashSet<int> PartsNear(Vector3 at)
        {
            var near = new HashSet<int>();
            int story = HouseLayout.StoryOf(at.Y);
            if (story >= HouseLayout.MaxStories || at.Y - story * HouseLayout.StoryHeight > Highest) return near;
            int Cell(float v) => (int)MathF.Floor(v * PerTile);
            for (int x = Math.Max(0, Cell(at.X - Arm)); x <= Math.Min(Side - 1, Cell(at.X + Arm)); x++)
                for (int z = Math.Max(0, Cell(at.Z - Arm)); z <= Math.Min(Side - 1, Cell(at.Z + Arm)); z++)
                {
                    int part = _parts[story, x, z];
                    var p = Middle(x, z, story);
                    if (part == 0 || near.Contains(part) || new Vector2(p.X - at.X, p.Z - at.Z).Length() > Arm) continue;
                    if (!_solid.Any(e => e.Y == story && Crosses(e, p, at))) near.Add(part);
                }
            return near;
        }

        static bool Crosses(Edge e, Vector3 a, Vector3 b)
        {
            float from = e.AlongX ? a.Z - e.Center.Z : a.X - e.Center.X, to = e.AlongX ? b.Z - e.Center.Z : b.X - e.Center.X;
            if (from * to > 0) return false;
            float t = from == to ? 0 : from / (from - to);
            float along = e.AlongX ? a.X + (b.X - a.X) * t - e.Center.X : a.Z + (b.Z - a.Z) * t - e.Center.Z;
            return Math.Abs(along) <= 0.5f;
        }

        /// <summary>
        /// True if the only difference from a proved house is that its own things have been moved about, to places like the ones they were in.
        /// What's been carried in from the van since is fine too, as long as anybody could get at it.
        /// </summary>
        public static bool StillProved(HouseLayout proved, HouseLayout now, IEnumerable<string> carriedIn = null)
        {
            if (Bones(proved) != Bones(now)) return false;
            // Nothing's gone, and there's nothing new apart from what came in by hand.
            var extra = now.Loot.Select(l => l.Id).ToList();
            if (!proved.Loot.All(l => extra.Remove(l.Id))) return false;
            var brought = (carriedIn ?? Enumerable.Empty<string>()).ToList();
            if (!extra.All(brought.Remove)) return false;
            Rearranged reach = null;
            foreach (var loot in now.Loot)
            {
                // What's in a safe is as easy to get at as the safe. Furniture doesn't get carried to the door, so what's hidden in it counts.
                if (loot.InVault || loot.Inside is LootDef || proved.Loot.Any(l => l.Id == loot.Id && !(l.Inside is LootDef) && (l.Position - loot.Position).Length() < 0.01f)) continue;
                reach ??= new Rearranged(proved);
                if (!reach.CanReach(loot.Position)) return false;
            }
            return true;
        }

        /// <summary>The house without any of the things in it that can be carried off, how it's painted, or which curtains are drawn.</summary>
        static string Bones(HouseLayout house) => string.Join("\n", HouseFile.WithoutLook(HouseFile.Write(house)).Split('\n').Where(line =>
        {
            var words = line.Split(' ');
            return words[0] != "proved" && words[0] != "stored" && !(words[0] == "item" && Catalog.Find(words[1]) is { IsLoot: true });
        }).Select(line => line.StartsWith("item ") && line.Split(' ')[1] is var id && Catalog.Open(id) != id ? line.Replace(id, Catalog.Open(id)) : line));
    }
}
