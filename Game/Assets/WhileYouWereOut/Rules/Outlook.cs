using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What can be seen of the outside from inside a house: only what's through a window, an open door, a hole in a wall, or a hatch in the roof.
    /// The game doesn't draw the rest of the street. When it can't be sure, it says you can see everything.
    /// </summary>
    public sealed class Outlook
    {
        /// <summary>A way for light to get in or out of the house, and which way is out.</summary>
        public readonly struct Way
        {
            public readonly Vector3 Center, Side, Up, Outward; // side and up go from the middle to the edges
            public readonly EntityKind? Kind; // null for a doorway or a hatch, which nothing shuts
            public readonly int Index;
            public readonly Tile Inside, Outside;

            public Way(Tile inside, Tile outside, Vector3 center, Vector3 side, Vector3 up, Vector3 outward, EntityKind? kind = null, int index = -1) =>
                (Inside, Outside, Center, Side, Up, Outward, Kind, Index) = (inside, outside, center, side, up, outward, kind, index);
        }

        /// <summary>Everything that shows through one way out, from one spot.</summary>
        public readonly struct View
        {
            readonly Plane _a, _b, _c, _d, _wall;

            internal View(Plane a, Plane b, Plane c, Plane d, Plane wall) => (_a, _b, _c, _d, _wall) = (a, b, c, d, wall);

            /// <summary>False only if none of this box can be seen.</summary>
            public bool Sees(in Vector3 center, in Vector3 half) => Touches(_wall, center, half) && Touches(_a, center, half) && Touches(_b, center, half)
                && Touches(_c, center, half) && Touches(_d, center, half);

            // Written out, because it's asked thousands of times a frame.
            static bool Touches(in Plane p, in Vector3 center, in Vector3 half) => p.Normal.X * center.X + p.Normal.Y * center.Y + p.Normal.Z * center.Z + p.D
                + Math.Abs(p.Normal.X) * half.X + Math.Abs(p.Normal.Y) * half.Y + Math.Abs(p.Normal.Z) * half.Z >= 0;
        }

        const float Half = 0.52f, Slack = 0.05f; // of a way out's width, and what it's given up and down
        const float TooClose = 0.15f; // to a way out, to say what isn't seen through it
        const float Porch = 0.3f; // things right up against the wall

        const float Swings = 1.5f; // how long a door takes to shut, at most

        readonly BreakIn _job;
        readonly HashSet<Tile> _indoors, _floors;
        readonly Dictionary<(int x, int z, int y, bool alongX), (EntityKind? kind, int index)> _edges = new Dictionary<(int, int, int, bool), (EntityKind?, int)>();
        readonly Dictionary<(EntityKind, int), float> _clearUntil = new Dictionary<(EntityKind, int), float>();
        readonly Stack<Tile> _next = new Stack<Tile>();
        float _now;
        readonly bool _open; // underneath

        public List<Way> Ways { get; } = new List<Way>();

        /// <summary>The corners of a box around everything that's indoors.</summary>
        public Vector3 Low { get; }
        public Vector3 High { get; }

        public Outlook(BreakIn job)
        {
            _job = job;
            var house = job.House;
            _indoors = house.Enclosed();
            var floors = _floors = new HashSet<Tile>(house.Floors);
            _open = _indoors.Count == 0 || _indoors.Any(t => t.Y > 0 && !_indoors.Contains(new Tile(t.X, t.Z, t.Y - 1)) && (!floors.Contains(t) || house.Trapdoors.Contains(t)));
            foreach (var edge in house.Edges)
            {
                var (kind, index) = edge.IsDoor ? (EntityKind.Door, IndexOf(job.Doors, edge)) : edge.IsWall ? (EntityKind.Wall, IndexOf(job.Walls, edge))
                    : edge.Kind == EdgeKind.Window ? (EntityKind.Window, IndexOf(job.Windows, edge)) : ((EntityKind?)null, -1);
                _edges[(edge.X, edge.Z, edge.Y, edge.AlongX)] = (kind, index);
                bool front = _indoors.Contains(edge.Front);
                if (front == _indoors.Contains(edge.Back)) continue;
                var center = new Vector3(edge.Center.X, (edge.Y + 0.5f) * HouseLayout.StoryHeight, edge.Center.Z);
                Ways.Add(new Way(front ? edge.Front : edge.Back, front ? edge.Back : edge.Front, center, (edge.AlongX ? Vector3.UnitX : Vector3.UnitZ) * Half, Vector3.UnitY * (HouseLayout.StoryHeight / 2 + Slack), front ? -edge.Normal : edge.Normal, kind, index));
            }
            // Stairs that go up onto the roof leave a hole in it.
            foreach (var tile in _indoors.Where(t => !_indoors.Contains(t.Above) && !floors.Contains(t.Above) && house.Rooms.Contains(t.Above)))
                Ways.Add(new Way(tile, tile.Above, tile.Above.Center, Vector3.UnitX * Half, Vector3.UnitZ * Half, Vector3.UnitY));
            if (_indoors.Count == 0) return;
            Low = new Vector3(_indoors.Min(t => t.X), 0, _indoors.Min(t => t.Z));
            High = new Vector3(_indoors.Max(t => t.X) + 1, (_indoors.Max(t => t.Y) + 1) * HouseLayout.StoryHeight, _indoors.Max(t => t.Z) + 1);
        }

        static int IndexOf(IReadOnlyList<Edge> edges, Edge edge)
        {
            for (int i = 0; i < edges.Count; i++)
                if (edges[i].SamePlace(edge)) return i;
            return -1;
        }

        /// <summary>True if there's a room all around this spot, with walls, a floor, and a ceiling.</summary>
        public bool IsShutIn(Vector3 eye)
        {
            var tile = Tile.At(eye);
            float up = eye.Y - tile.Y * HouseLayout.StoryHeight;
            return !_open && up > 0 && up < HouseLayout.StoryHeight - 0.15f && _indoors.Contains(tile);
        }

        /// <summary>What time it is, in seconds. A door that's just been shut can still be seen past until it's done swinging.</summary>
        public void Tick(float now) => _now = now;

        /// <summary>Whether anybody can see through it right now.</summary>
        public bool IsClear(Way way) => IsClear(way.Kind, way.Index);

        // A shop's doors are glass, so they never hide anything.
        bool IsClear(EntityKind? kind, int index)
        {
            if (kind is not (EntityKind.Wall or EntityKind.Door) || index < 0) return true;
            if (kind == EntityKind.Wall) return _job.StateOf(EntityKind.Wall, index) != 0;
            if (_job.House.Business != null) return true;
            if (!_job.IsOpen(index)) return _clearUntil.TryGetValue((EntityKind.Door, index), out float until) && _now < until;
            _clearUntil[(EntityKind.Door, index)] = _now + Swings;
            return true;
        }

        /// <summary>
        /// Adds every room that might be seen into from here: all that's connected without a wall or a shut door in the way. It goes around
        /// corners too, so it's more than can really be seen, and never less.
        /// </summary>
        public void AddRooms(Vector3 eye, HashSet<Tile> rooms)
        {
            Reach(Tile.At(eye));
            while (_next.Count > 0)
            {
                var t = _next.Pop();
                Cross(t.X, t.Z, t.Y, false, new Tile(t.X - 1, t.Z, t.Y));
                Cross(t.X + 1, t.Z, t.Y, false, new Tile(t.X + 1, t.Z, t.Y));
                Cross(t.X, t.Z, t.Y, true, new Tile(t.X, t.Z - 1, t.Y));
                Cross(t.X, t.Z + 1, t.Y, true, new Tile(t.X, t.Z + 1, t.Y));
                if (!_floors.Contains(t.Above) || _job.House.Trapdoors.Contains(t.Above)) Reach(t.Above);
                if (t.Y > 0 && (!_floors.Contains(t) || _job.House.Trapdoors.Contains(t))) Reach(new Tile(t.X, t.Z, t.Y - 1));
            }

            void Cross(int x, int z, int y, bool alongX, Tile to)
            {
                if (!_edges.TryGetValue((x, z, y, alongX), out var edge) || IsClear(edge.kind, edge.index)) Reach(to);
            }

            void Reach(Tile tile)
            {
                if (_indoors.Contains(tile) && rooms.Add(tile)) _next.Push(tile);
            }
        }

        /// <summary>
        /// What shows through this from here, or null if nothing does. The spot can be behind a wall, where a mirror's picture is taken from.
        /// Certain is false if it's too close to tell.
        /// </summary>
        public static View? Through(Way way, Vector3 eye, out bool certain)
        {
            var center = way.Center;
            float before = Vector3.Dot(center - eye, way.Outward);
            bool IsPast(Vector3 half) => Math.Abs(Vector3.Dot(eye - center, half)) > half.LengthSquared() * 1.5f;
            certain = Math.Abs(before) >= TooClose || IsPast(way.Side) || IsPast(way.Up);
            if (before < 0.01f) return null;
            Vector3 side = way.Side, up = way.Up;
            Vector3 a = center - side - up, b = center + side - up, c = center + side + up, d = center - side + up;
            Plane Past(Vector3 from, Vector3 to)
            {
                var normal = Vector3.Normalize(Vector3.Cross(from - eye, to - eye));
                if (Vector3.Dot(normal, center - eye) < 0) normal = -normal;
                return new Plane(normal, -Vector3.Dot(normal, eye));
            }
            return new View(Past(a, b), Past(b, c), Past(c, d), Past(d, a), new Plane(way.Outward, -Vector3.Dot(way.Outward, center) + Porch));
        }

        /// <summary>
        /// Everything in front of a camera that's out in the open, like one over the front door. Across and tall are how far its picture
        /// reaches to each side, and up and down, a metre in front of it.
        /// </summary>
        public static View From(Vector3 eye, Vector3 forward, Vector3 right, Vector3 up, float across, float tall) =>
            Through(new Way(default, default, eye + forward, right * across, up * tall, forward), eye, out _) ?? default;

        /// <summary>What the light coming in through this passes on its way, or null if it doesn't shine in here.</summary>
        public static View? Along(Way way, Vector3 light) =>
            Vector3.Dot(light, way.Outward) < -0.02f ? Through(way, way.Center + Vector3.Normalize(light) * 80, out _) : null;
    }
}
