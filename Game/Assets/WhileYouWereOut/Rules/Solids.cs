using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What's solid in a house during a break-in: what can't be walked through, stood on or seen through.
    /// The game has Unity's physics for this. The server has only this, so it's a little more forgiving.
    /// </summary>
    public sealed class Solids
    {
        const float Opening = 0.35f, Top = 2.1f, Sill = 0.9f;

        /// <summary>How far above the feet still counts as stepping up onto something.</summary>
        public const float StepUp = 0.35f;

        /// <summary>What's under a pit, and under nothing at all.</summary>
        public const float Nothing = -10;

        readonly BreakIn _job;
        readonly int _firstLoot; // it's all in a row
        readonly Dictionary<(int, int, int, bool), (EdgeKind kind, int index)> _edges = new Dictionary<(int, int, int, bool), (EdgeKind, int)>();
        readonly Dictionary<(int, int, bool), Fence> _fences = new Dictionary<(int, int, bool), Fence>();
        readonly HashSet<Tile> _floors, _roofs, _columns;
        readonly List<FurnitureDef> _furniture;

        // What could be underfoot at each spot on the grid, on any floor, so there's no need to go through the whole house.
        readonly ILookup<(int, int), Edge> _sills;
        readonly ILookup<(int, int), Stairs> _stairs;
        readonly Dictionary<(int, int), List<FurnitureDef>> _tops = new Dictionary<(int, int), List<FurnitureDef>>();
        // Each flight of stairs: how high its foot is, the squares it's on, and the ones it's stepped onto from and off onto.
        readonly List<(float foot, HashSet<(int, int)> on, (int, int) entry, (int, int) exit)> _flights = new List<(float, HashSet<(int, int)>, (int, int), (int, int))>();

        public Solids(BreakIn job)
        {
            _job = job;
            var house = job.House;
            _firstLoot = house.Loot.Count > 0 ? job.Id(EntityKind.Loot, 0) : 0;
            foreach (var e in house.Edges) _edges[(e.X, e.Z, e.Y, e.AlongX)] = (e.Kind, -1);
            for (int i = 0; i < job.Doors.Count; i++) Number(job.Doors[i], i);
            for (int i = 0; i < job.Windows.Count; i++) Number(job.Windows[i], i);
            for (int i = 0; i < job.Walls.Count; i++) Number(job.Walls[i], i);
            void Number(Edge e, int index) => _edges[(e.X, e.Z, e.Y, e.AlongX)] = (e.Kind, index);

            foreach (var f in house.Fences) _fences[(f.Line.X, f.Line.Z, f.Line.AlongX)] = f;
            _floors = new HashSet<Tile>(house.Floors);
            _roofs = new HashSet<Tile>(house.Enclosed().Select(t => t.Above).Where(t => !house.Rooms.Contains(t)));
            _columns = new HashSet<Tile>(house.Rooms.Select(t => new Tile(t.X, t.Z)));
            _furniture = house.Furniture.Where(f => Catalog.Find(f.Id) is { } kind && !kind.Flat && !kind.OnWall && !kind.OnWindow).ToList();
            _sills = house.Edges.Where(e => e.Kind == EdgeKind.Window).SelectMany(e => new[] { (e.X, e.Z), e.AlongX ? (e.X, e.Z - 1) : (e.X - 1, e.Z) }.Select(at => (at, e))).ToLookup(s => s.at, s => s.e);
            _stairs = house.Stairs.SelectMany(s => s.Tiles.Select(t => (t.X, t.Z)).Distinct().Select(at => (at, s))).ToLookup(s => s.at, s => s.s);
            foreach (var s in house.Stairs)
                _flights.Add((s.Foot.Y * HouseLayout.StoryHeight, new HashSet<(int, int)>(s.Tiles.Select(t => (t.X, t.Z))), (s.Entry.X, s.Entry.Z), (s.Exit.X, s.Exit.Z)));
            foreach (var f in _furniture)
            {
                float far = new Vector2(f.Box.X, f.Box.Z).Length() / 2 + 0.5f; // whichever way it's turned
                for (int x = (int)MathF.Floor(f.Position.X - far); x <= (int)MathF.Floor(f.Position.X + far); x++)
                    for (int z = (int)MathF.Floor(f.Position.Z - far); z <= (int)MathF.Floor(f.Position.Z + far); z++)
                    {
                        if (!_tops.TryGetValue((x, z), out var here)) _tops[(x, z)] = here = new List<FurnitureDef>();
                        here.Add(f);
                    }
            }
        }

        /// <summary>True if any story of the house is over or under this spot.</summary>
        public bool IsOverHouse(Vector3 p) => _columns.Contains(new Tile((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z)));

        /// <summary>How near to where grid lines meet still counts as right on it. Nobody's thin enough to get by a wall's end that closely.</summary>
        const float OnCorner = 0.001f;

        /// <summary>
        /// Every grid line between two points: how far along it is, and which edge it is on the ground.
        /// Right where lines meet it's the edges on both sides, or there'd be a gap between two walls.
        /// </summary>
        static IEnumerable<(float t, int x, int z, bool alongX, float aside)> Crossings(Vector3 a, Vector3 b)
        {
            for (int x = (int)MathF.Floor(Math.Min(a.X, b.X)) + 1; x <= Math.Max(a.X, b.X); x++)
            {
                float t = (x - a.X) / (b.X - a.X), z = a.Z + (b.Z - a.Z) * t;
                int tile = (int)MathF.Floor(z);
                yield return (t, x, tile, false, z - tile - 0.5f);
                int by = Beside(z, tile);
                if (by != 0) yield return (t, x, tile + by, false, z - tile - by - 0.5f);
            }
            for (int z = (int)MathF.Floor(Math.Min(a.Z, b.Z)) + 1; z <= Math.Max(a.Z, b.Z); z++)
            {
                float t = (z - a.Z) / (b.Z - a.Z), x = a.X + (b.X - a.X) * t;
                int tile = (int)MathF.Floor(x);
                yield return (t, tile, z, true, x - tile - 0.5f);
                int by = Beside(x, tile);
                if (by != 0) yield return (t, tile + by, z, true, x - tile - by - 0.5f);
            }

            static int Beside(float at, int tile) => at - tile < OnCorner ? -1 : tile + 1 - at < OnCorner ? 1 : 0;
        }

        /// <summary>True if someone can't walk or jump from here to there. climbing is the window they're going through, or -1.</summary>
        /// <summary>True if something's in the way. Shut doors only count for those who don't open them on their way.</summary>
        public bool StopsWalking(Vector3 from, Vector3 to, int climbing, bool throughDoors = false)
        {
            // Most steps don't cross a line on the grid, and there's nothing in the way anywhere else.
            if (MathF.Floor(from.X) == MathF.Floor(to.X) && MathF.Floor(from.Z) == MathF.Floor(to.Z)) return false;
            foreach (var (t, x, z, alongX, _) in Crossings(from, to))
            {
                float feet = from.Y + (to.Y - from.Y) * t;
                if (_fences.TryGetValue((x, z, alongX), out var fence) && !fence.IsGate && feet < fence.Height - 0.2f) return true;
                int story = HouseLayout.StoryOf(feet);
                if (!_edges.TryGetValue((x, z, story, alongX), out var edge)) continue;
                switch (edge.kind)
                {
                    case EdgeKind.Wall:
                    case EdgeKind.SteelWall:
                        if (!IsSawn(edge.index)) return true;
                        break;
                    case EdgeKind.Door:
                    case EdgeKind.FrontDoor:
                    case EdgeKind.LockedDoor:
                    case EdgeKind.SlamDoor:
                        if (!throughDoors && !_job.IsOpen(edge.index)) return true;
                        break;
                    case EdgeKind.Window:
                        bool onSill = _job.StateOf(EntityKind.Window, edge.index) == 1 && feet - story * HouseLayout.StoryHeight > Sill - 0.05f;
                        if (edge.index != climbing && !onSill) return true;
                        break;
                }
            }
            return false;
        }

        /// <summary>Counting planks, and not counting trapdoors that are open.</summary>
        bool HasFloor(Tile tile) => _job.HasFloor(tile, _floors.Contains(tile));

        /// <summary>
        /// Whether there's a floor between somebody and a spot below them, so nothing they put down could get there. Pits and trapdoors
        /// don't count, open or not, since what's put down can go past the end of a plank.
        /// </summary>
        public bool IsFloorBetween(Vector3 feet, Vector3 at)
        {
            for (int y = 0; y < HouseLayout.MaxStories; y++)
            {
                float height = y * HouseLayout.StoryHeight;
                if (height > feet.Y + StepUp || height < at.Y + 0.3f) continue;
                if (new[] { (-0.1f, -0.1f), (-0.1f, 0.1f), (0.1f, -0.1f), (0.1f, 0.1f) }.All(o => IsWhole(new Tile((int)MathF.Floor(at.X + o.Item1), (int)MathF.Floor(at.Z + o.Item2), y)))) return true;
            }
            return false;
            bool IsWhole(Tile tile) => _floors.Contains(tile) && _job.HasFloor(tile, true) && !_job.HasFloor(tile, false);
        }

        bool IsSawn(int wall) => _job.StateOf(EntityKind.Wall, wall) == 1;

        /// <summary>The highest thing that could hold someone whose feet are at this height.</summary>
        public float Support(Vector3 at)
        {
            float best = Nothing, reach = at.Y + StepUp;
            int midX = (int)MathF.Floor(at.X), midZ = (int)MathF.Floor(at.Z);
            for (int i = 0; i < 5; i++)
            {
                var p = at + new Vector3(i == 1 ? 0.1f : i == 2 ? -0.1f : 0, 0, i == 3 ? 0.1f : i == 4 ? -0.1f : 0);
                int x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Z);
                if (i == 0 || x != midX || z != midZ) // the first one's already looked at the rest of its own tile
                {
                    if (!IsOverHouse(p)) Hold(-0.03f);
                    for (int y = 0; y <= HouseLayout.MaxStories; y++)
                        if (HasFloor(new Tile(x, z, y)) || _roofs.Contains(new Tile(x, z, y))) Hold(y * HouseLayout.StoryHeight);
                }
                // Windowsills can be perched on.
                foreach (var e in _sills[(x, z)])
                {
                    var off = p - e.Center;
                    if (Math.Abs(e.AlongX ? off.X : off.Z) < 0.5f && Math.Abs(e.AlongX ? off.Z : off.X) < 0.25f) Hold(e.Y * HouseLayout.StoryHeight + Sill);
                }
                foreach (var s in _stairs[(x, z)])
                {
                    if (s.Spiral)
                    {
                        Hold(s.Foot.Y * HouseLayout.StoryHeight + HouseLayout.StoryHeight * s.RoundAt(p));
                        continue;
                    }
                    var off = p - s.Center;
                    var up = HouseLayout.Facing(s.Turn * 90);
                    Hold(s.Foot.Y * HouseLayout.StoryHeight + HouseLayout.StoryHeight * (0.5f + (off.X * up.X + off.Z * up.Z) / Stairs.Length));
                }
            }
            if (_tops.TryGetValue(((int)MathF.Floor(at.X), (int)MathF.Floor(at.Z)), out var tops))
                foreach (var f in tops)
                    if (IsIn(f.Position, f.Yaw, f.Box, at, 0.25f)) Hold(f.Position.Y + f.Box.Y);
            for (int i = 0; i < _job.House.Hangings.Count; i++)
            {
                var h = _job.House.Hangings[i];
                if (h.Kind == HangingKind.Piano && _job.StateOf(EntityKind.Hanging, i) == 2 && IsIn(h.Tile.Center, h.Yaw, Hanging.Wreck, at, 0.25f)) Hold(h.Tile.Center.Y + Hanging.Wreck.Y);
            }
            for (int i = 0; i < _job.House.Loot.Count; i++)
            {
                // Nearly all of it is somewhere else, so that comes first.
                ref var state = ref _job.States[_firstLoot + i];
                var loot = _job.House.Loot[i];
                float far = loot.Box.X + loot.Box.Z + 1;
                if (Math.Abs(state.Position.X - at.X) > far || Math.Abs(state.Position.Z - at.Z) > far) continue;
                if (state.State != LootState.Loose || loot.InVault) continue;
                if (IsIn(state.Position, state.Yaw, loot.Box, at, 0.25f)) Hold(state.Position.Y + loot.Box.Y);
            }
            return best;

            void Hold(float height)
            {
                if (height <= reach && height > best) best = height;
            }
        }

        /// <summary>How high the floor is that this window's on, which is where climbing through it sets anybody down.</summary>
        public float FloorOf(int window) => _job.Windows[window].Y * HouseLayout.StoryHeight;

        /// <summary>
        /// The top of the flight of stairs that's taking someone from one place to the other, or Nothing if none is: they're on it or stepping
        /// onto it at the bottom, and they're still on it or stepping off it at the top. Nothing else in a house takes anybody up a story on foot.
        /// </summary>
        public float TopOfStairs(Vector3 from, Vector3 to)
        {
            float best = Nothing;
            var (a, b) = (((int)MathF.Floor(from.X), (int)MathF.Floor(from.Z)), ((int)MathF.Floor(to.X), (int)MathF.Floor(to.Z)));
            foreach (var (foot, on, entry, exit) in _flights)
                if (from.Y > foot - StepUp && from.Y < foot + HouseLayout.StoryHeight + StepUp && (on.Contains(a) || entry == a) && (on.Contains(b) || exit == b))
                    best = Math.Max(best, foot + HouseLayout.StoryHeight);
            return best;
        }

        /// <summary>
        /// How high the feet of someone can be who's going where there's a floor or a roof more than a step above where they are now. It's
        /// never within a step of it, or the next thing they'd do is step up onto it. Whether it was over them before doesn't come into it:
        /// from the yard, or from the well of a staircase, it's just as far up. Only stairs take anybody onto a floor from below, and
        /// whoever asks knows about those.
        /// </summary>
        public float Headroom(Vector3 from, Vector3 to)
        {
            int x = (int)MathF.Floor(to.X), z = (int)MathF.Floor(to.Z);
            for (int y = 0; y <= HouseLayout.MaxStories; y++)
            {
                float height = y * HouseLayout.StoryHeight;
                if (height > from.Y + StepUp && IsOverhead(new Tile(x, z, y))) return height - StepUp - 0.05f;
            }
            return float.MaxValue;
        }

        bool IsOverhead(Tile tile) => HasFloor(tile) || _roofs.Contains(tile);

        /// <summary>Whether something this size (that loot, or -1 for anything else) could lie here without being in the furniture, or in anything else that's too big for a pocket.</summary>
        public bool HasRoomFor(Vector3 box, int loot, Vector3 at)
        {
            float around = Math.Min(0.4f, Math.Max(box.X, box.Z) / 2);
            bool Blocks(Vector3 position, float yaw, Vector3 size) => position.Y < at.Y + 1 && position.Y + size.Y > at.Y + 0.05f && IsIn(position, yaw, size, at, around);
            if (_job.Piles.Any(p => Blocks(p.Position, p.Yaw, new Vector3(0.4f, 0.15f, 0.4f)))) return false; // or nobody could get at the tools
            if (_furniture.Any(f => Blocks(f.Position, f.Yaw, f.Box))) return false;
            for (int i = 0; i < _job.House.Loot.Count; i++)
            {
                var other = _job.House.Loot[i];
                if (i == loot || other.Size == LootSize.Small || other.InVault || other.OnWall || _job.StateOf(EntityKind.Loot, i) != LootState.Loose) continue;
                var state = _job.States[_job.Id(EntityKind.Loot, i)];
                if (Blocks(state.Position, state.Yaw, other.Box)) return false;
            }
            return true;
        }

        /// <summary>Half of a wall, and a little to spare.</summary>
        const float WallHalf = 0.12f;

        /// <summary>Whether something this size, turned this way, would lie here with none of it in a wall, a shut door or a fence.</summary>
        public bool IsClearOfWalls(Vector3 box, Vector3 at, float yaw)
        {
            var up = Vector3.UnitY * 0.2f;
            Vector3 ahead = HouseLayout.Facing(yaw) * (box.Z / 2 + WallHalf), aside = HouseLayout.Facing(yaw + 90) * (box.X / 2 + WallHalf);
            at += up;
            var around = new[] { at + ahead + aside, at + ahead - aside, at - ahead - aside, at - ahead + aside };
            for (int i = 0; i < 4; i++)
                if (StopsWalking(at, around[i], -1) || StopsWalking(around[i], around[(i + 1) % 4], -1)) return false; // the second's for the end of a wall between two corners
            return true;
        }

        /// <summary>The same for furniture, and for anything else that's too big for a pocket. What it's standing on top of doesn't count.</summary>
        public bool IsClearOfThings(Vector3 box, int loot, Vector3 at, float yaw)
        {
            bool Blocks(Vector3 position, float turned, Vector3 size) =>
                position.Y < at.Y + box.Y && position.Y + size.Y > at.Y + 0.05f && Overlap(position, turned, size, at, yaw, box);
            if (_furniture.Any(f => Blocks(f.Position, f.Yaw, f.Box))) return false;
            for (int i = 0; i < _job.House.Loot.Count; i++)
            {
                var other = _job.House.Loot[i];
                if (i == loot || other.Size == LootSize.Small || other.InVault || other.OnWall || _job.StateOf(EntityKind.Loot, i) != LootState.Loose) continue;
                var state = _job.States[_job.Id(EntityKind.Loot, i)];
                if (Blocks(state.Position, state.Yaw, other.Box)) return false;
            }
            return true;
        }

        /// <summary>Whether two boxes on the floor overlap, seen from above.</summary>
        static bool Overlap(Vector3 a, float yawA, Vector3 boxA, Vector3 b, float yawB, Vector3 boxB)
        {
            Vector3 aheadA = HouseLayout.Facing(yawA), asideA = HouseLayout.Facing(yawA + 90), aheadB = HouseLayout.Facing(yawB), asideB = HouseLayout.Facing(yawB + 90);
            foreach (var way in new[] { aheadA, asideA, aheadB, asideB })
            {
                float reach = boxA.Z / 2 * Math.Abs(Vector3.Dot(aheadA, way)) + boxA.X / 2 * Math.Abs(Vector3.Dot(asideA, way)) +
                    boxB.Z / 2 * Math.Abs(Vector3.Dot(aheadB, way)) + boxB.X / 2 * Math.Abs(Vector3.Dot(asideB, way));
                if (Math.Abs((b.X - a.X) * way.X + (b.Z - a.Z) * way.Z) >= reach) return false;
            }
            return true;
        }

        static readonly Vector3 Person = new Vector3(0.5f, 1.7f, 0.5f);
        const float HighestStep = 1.1f; // as high as a counter, or the end of a bed

        /// <summary>
        /// Where climbing through a window sets somebody down who was here: just past it, unless there's something in the way. Then it's beside
        /// that, or past it, and if there's no room there either, up on top of it. isClear is anything else the game knows about.
        /// </summary>
        public Vector3 PastWindow(int window, Vector3 from, Func<Vector3, bool> isClear = null)
        {
            var edge = _job.Windows[window];
            var (sill, along) = (edge.Center, edge.AlongX ? Vector3.UnitX : Vector3.UnitZ);
            var way = Vector3.Dot(from - sill, edge.Normal) > 0 ? -edge.Normal : edge.Normal;
            var usual = sill + way * 0.65f;
            bool Stands(Vector3 at) => !StopsWalking(sill + way * 0.1f + Vector3.UnitY * 0.2f, at + Vector3.UnitY * 0.2f, -1) &&
                IsClearOfWalls(new Vector3(0.3f, 0, 0.3f), at, 0) && IsClearOfThings(Person, -1, at, 0) && (isClear == null || isClear(at));
            if (Stands(usual)) return usual;
            bool inside = HasFloor(Tile.At(usual));
            var spots = from step in Enumerable.Range(0, 14) from shift in Enumerable.Range(-6, 13) select usual + way * (step * 0.1f) + along * (shift * 0.1f);
            foreach (var at in spots.OrderBy(p => (p - usual).LengthSquared()))
                if (HasFloor(Tile.At(at)) == inside && Stands(at)) return at;
            foreach (var at in new[] { usual, usual - way * 0.15f, usual - way * 0.25f })
            {
                float top = Support(at + Vector3.UnitY * (HighestStep - StepUp));
                var on = new Vector3(at.X, top, at.Z);
                if (top > at.Y && Stands(on)) return on;
            }
            return usual;
        }

        /// <summary>How high somebody's feet have to be to get over whatever's here on their way in through a window on this floor.</summary>
        public float Over(Vector3 at, float floor) => Math.Max(floor, Support(new Vector3(at.X, floor + HighestStep - StepUp, at.Z)));

        static bool IsIn(Vector3 position, float yaw, Vector3 box, Vector3 p, float margin)
        {
            var local = Turn(p - position, yaw);
            return Math.Abs(local.X) < box.X / 2 + margin && Math.Abs(local.Z) < box.Z / 2 + margin;
        }

        /// <summary>The same offset as seen by something facing this way.</summary>
        static Vector3 Turn(Vector3 off, float yaw)
        {
            var ahead = HouseLayout.Facing(yaw);
            return new Vector3(off.X * ahead.Z - off.Z * ahead.X, off.Y, off.X * ahead.X + off.Z * ahead.Z);
        }

        /// <summary>
        /// True if something is in the way of looking from one point to another. A loose look ignores
        /// furniture and the edges of openings, for checking an arm's reach without calling anyone a cheat.
        /// </summary>
        public bool Hides(Vector3 from, Vector3 to, bool loose = false, bool glassStops = false)
        {
            foreach (var (t, x, z, alongX, aside) in Crossings(from, to))
            {
                float height = from.Y + (to.Y - from.Y) * t;
                if (!loose && _fences.TryGetValue((x, z, alongX), out var fence) && fence.BlocksView && height < fence.Height) return true;
                int story = Math.Max(0, (int)MathF.Floor(height / HouseLayout.StoryHeight));
                if (!_edges.TryGetValue((x, z, story, alongX), out var edge)) continue;
                if ((edge.kind == EdgeKind.Wall || edge.kind == EdgeKind.SteelWall) && !IsSawn(edge.index)) return true;
                if ((edge.kind == EdgeKind.Door || edge.kind == EdgeKind.FrontDoor || edge.kind == EdgeKind.LockedDoor || edge.kind == EdgeKind.SlamDoor) && !_job.IsOpen(edge.index)) return true;
                if (glassStops && edge.kind == EdgeKind.Window && _job.StateOf(EntityKind.Window, edge.index) == 0) return true;
                if (loose) continue;
                height -= story * HouseLayout.StoryHeight;
                if (Math.Abs(aside) > Opening || height > Top || edge.kind == EdgeKind.Window && height < Sill) return true;
            }

            for (int y = 0; y <= HouseLayout.MaxStories; y++)
            {
                float plane = y * HouseLayout.StoryHeight - 0.02f;
                if (from.Y > plane == to.Y > plane) continue;
                var p = Vector3.Lerp(from, to, (plane - from.Y) / (to.Y - from.Y));
                var tile = new Tile((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z), y);
                if (HasFloor(tile) || _roofs.Contains(tile)) return true;
            }
            return !loose && _furniture.Any(f => Hits(f, from, to));
        }

        Dictionary<int, bool> _curtained;

        /// <summary>True if there are blinds or curtains shut across the way. From outside, that is: nobody inside is stopped by their own.</summary>
        public bool IsCurtained(Vector3 from, Vector3 to)
        {
            foreach (var (t, x, z, alongX, _) in Crossings(from, to))
            {
                int story = Math.Max(0, (int)MathF.Floor((from.Y + (to.Y - from.Y) * t) / HouseLayout.StoryHeight));
                if (!_edges.TryGetValue((x, z, story, alongX), out var edge) || edge.kind != EdgeKind.Window) continue;
                _curtained ??= new Dictionary<int, bool>();
                if (!_curtained.TryGetValue(edge.index, out bool shut))
                    _curtained[edge.index] = shut = Front.CoveringOn(_job.House, Front.NameOf(_job.Windows[edge.index])) is { } hung && Catalog.Find(hung.Id).IsShut;
                if (shut) return true;
            }
            return false;
        }

        static bool Hits(FurnitureDef f, Vector3 from, Vector3 to)
        {
            var a = Turn(from - f.Position, f.Yaw);
            var way = Turn(to - f.Position, f.Yaw) - a;
            float enter = 0, leave = 1;
            bool Slab(float start, float step, float low, float high)
            {
                if (Math.Abs(step) < 1e-6f) return start >= low && start <= high;
                float t0 = (low - start) / step, t1 = (high - start) / step;
                enter = Math.Max(enter, Math.Min(t0, t1));
                leave = Math.Min(leave, Math.Max(t0, t1));
                return enter <= leave;
            }
            return Slab(a.X, way.X, -f.Box.X / 2, f.Box.X / 2) && Slab(a.Y, way.Y, 0, f.Box.Y) && Slab(a.Z, way.Z, -f.Box.Z / 2, f.Box.Z / 2);
        }
    }
}
