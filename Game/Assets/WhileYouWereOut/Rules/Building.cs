using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// A building that takes up a whole lot, with its front facing south: what's solid in it, which room a spot's in, and the way through it.
    /// Everything it's asked is on the map, where X is east and Z is north, and everything it's made of is in meters from its own middle.
    /// The game draws it from the same numbers. (docs/plan-map.md, step 4)
    /// </summary>
    public sealed class Building
    {
        public readonly struct Box
        {
            public readonly float X0, Z0, X1, Z1, Bottom, Tall;
            public Box(float x0, float z0, float x1, float z1, float tall, float bottom = 0) => (X0, Z0, X1, Z1, Tall, Bottom) = (x0, z0, x1, z1, tall, bottom);
            public bool Near(Vector2 p, float by) => p.X > X0 - by && p.X < X1 + by && p.Y > Z0 - by && p.Y < Z1 + by;
        }

        /// <summary>A way through a wall. Along is true if the wall runs east.</summary>
        public readonly struct Door
        {
            public readonly Vector2 At;
            public readonly float Wide, Tall;
            public readonly bool Along, Shut;
            public readonly string Name;
            public Door(Vector2 at, float wide, float tall, bool along, bool shut, string name) => (At, Wide, Tall, Along, Shut, Name) = (at, wide, tall, along, shut, name);
        }

        public readonly struct Room
        {
            public readonly string Name;
            public readonly float X0, Z0, X1, Z1;
            public Room(string name, float x0, float z0, float x1, float z1) => (Name, X0, Z0, X1, Z1) = (name, x0, z0, x1, z1);
            public Vector2 Middle => new Vector2((X0 + X1) / 2, (Z0 + Z1) / 2);
            public bool Contains(Vector2 p) => p.X >= X0 && p.X < X1 && p.Y >= Z0 && p.Y < Z1;
        }

        /// <summary>All there are.</summary>
        public static IReadOnlyList<Building> All => _all ??= new[] { CityHall.Building };
        static Building[] _all;

        /// <summary>There's something there, but only a desk or a bench.</summary>
        public static bool CanSeeOver(Vector2 at)
        {
            foreach (var building in All) if (building.Contains(at)) return !building.BlocksSight(at);
            return false;
        }

        /// <summary>The one that either of these spots is in, or right by, or null.</summary>
        public static Building Around(Vector2 at, Vector2 to)
        {
            foreach (var building in All) if (building.Contains(at) || building.Contains(to)) return building;
            return null;
        }

        public readonly Vector2 Middle, Half;
        public readonly IReadOnlyList<Box> Walls, Lintels, Things;
        public readonly IReadOnlyList<Door> Doors;
        public readonly IReadOnlyList<Room> Rooms;

        /// <summary>How near the middle of somebody can get to something, and how tall it is if you can't see over it.</summary>
        const float Close = 0.2f, OverYourHead = 1.6f;

        // Everything solid, by which square meter it reaches into.
        const float Over = 3; // steps out front
        readonly List<Box>[] _squares;
        readonly int _wide, _deep;

        public Building(Vector2 middle, Vector2 size, IEnumerable<(string name, float x0, float z0, float x1, float z1)> rooms, IReadOnlyList<(float x0, float z0, float x1, float z1, float thick, float tall)> walls,
            IReadOnlyList<(int wall, float at, float wide, float tall, bool shut, string name)> openings, IEnumerable<(float x0, float z0, float x1, float z1, float tall)> things)
        {
            (Middle, Half) = (middle, size / 2);
            var allRooms = new List<Room>();
            foreach (var (name, x0, z0, x1, z1) in rooms) allRooms.Add(new Room(name, x0, z0, x1, z1));
            Rooms = allRooms;
            var allWalls = new List<Box>();
            var lintels = new List<Box>();
            var doors = new List<Door>();
            for (int i = 0; i < walls.Count; i++)
            {
                var w = walls[i];
                bool along = w.z0 == w.z1;
                float from = along ? Math.Min(w.x0, w.x1) : Math.Min(w.z0, w.z1), to = along ? Math.Max(w.x0, w.x1) : Math.Max(w.z0, w.z1), line = along ? w.z0 : w.x0, half = w.thick / 2;
                Box Part(float a, float b, float bottom) => along ? new Box(a, line - half, b, line + half, w.tall, bottom) : new Box(line - half, a, line + half, b, w.tall, bottom);
                var here = new List<(int wall, float at, float wide, float tall, bool shut, string name)>();
                foreach (var o in openings) if (o.wall == i) here.Add(o);
                here.Sort((a, b) => a.at.CompareTo(b.at));
                foreach (var o in here)
                {
                    doors.Add(new Door(along ? new Vector2(o.at, line) : new Vector2(line, o.at), o.wide, o.tall, along, o.shut, o.name));
                    if (o.shut) continue; // as good as a wall
                    allWalls.Add(Part(from, o.at - o.wide / 2, 0));
                    lintels.Add(Part(o.at - o.wide / 2, o.at + o.wide / 2, o.tall));
                    from = o.at + o.wide / 2;
                }
                allWalls.Add(Part(from, to, 0));
            }
            (Walls, Lintels, Doors) = (allWalls, lintels, doors);
            var allThings = new List<Box>();
            foreach (var (x0, z0, x1, z1, tall) in things) allThings.Add(new Box(x0, z0, x1, z1, tall));
            Things = allThings;

            (_wide, _deep) = ((int)MathF.Ceiling(size.X + 2 * Over), (int)MathF.Ceiling(size.Y + 2 * Over));
            _squares = new List<Box>[_wide * _deep];
            foreach (var boxes in new[] { allWalls, allThings })
                foreach (var b in boxes)
                    for (int x = Math.Max(0, Column(b.X0 - Close)); x <= Math.Min(_wide - 1, Column(b.X1 + Close)); x++)
                        for (int z = Math.Max(0, Row(b.Z0 - Close)); z <= Math.Min(_deep - 1, Row(b.Z1 + Close)); z++)
                            (_squares[x * _deep + z] ??= new List<Box>()).Add(b);
            Map();
        }

        int Column(float x) => (int)MathF.Floor(x + Half.X + Over);
        int Row(float z) => (int)MathF.Floor(z + Half.Y + Over);

        /// <summary>On its lot, or just off it.</summary>
        public bool Contains(Vector2 at) => Math.Abs(at.X - Middle.X) < Half.X + Over && Math.Abs(at.Y - Middle.Y) < Half.Y + Over;

        /// <summary>Whether there's a wall there, or anything else nobody could stand on.</summary>
        public bool IsSolid(Vector2 at) => Touches(at, 0);

        /// <summary>The same, but only for what you can't see over.</summary>
        public bool BlocksSight(Vector2 at) => Touches(at, OverYourHead);

        bool Touches(Vector2 at, float taller)
        {
            var p = at - Middle;
            int x = Column(p.X), z = Row(p.Y);
            if (x < 0 || z < 0 || x >= _wide || z >= _deep || !(_squares[x * _deep + z] is { } boxes)) return false;
            foreach (var box in boxes) if (box.Tall > taller && box.Near(p, Close)) return true;
            return false;
        }

        /// <summary>Which room that is, or -1 outside.</summary>
        public int RoomAt(Vector2 at)
        {
            var p = at - Middle;
            if (Math.Abs(p.X) <= Half.X && Math.Abs(p.Y) <= Half.Y)
                for (int i = 0; i < Rooms.Count; i++) if (Rooms[i].Contains(p)) return i;
            return -1;
        }

        /// <summary>In out of the rain.</summary>
        public bool IsInside(Vector2 at) => RoomAt(at) >= 0;

        // The way through it, half a meter at a time. Every door's in the middle of one of these squares, or on the line between two.

        const float Step = 0.5f;
        int _across, _up;
        bool[] _open; // squares there's room in, and that can be got to from outside
        int[] _from, _seen;
        float[] _so;
        int _search;

        static readonly (int x, int z)[] Ways = { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) };

        Vector2 At(int square) => Middle + new Vector2(square / _up - _across / 2, square % _up - _up / 2) * Step;

        void Map()
        {
            (_across, _up) = ((int)((Half.X + Over) / Step) * 2 - 1, (int)((Half.Y + Over) / Step) * 2 - 1);
            int all = _across * _up;
            var room = new bool[all];
            const float slim = 0.12f;
            for (int i = 0; i < all; i++)
            {
                var p = At(i);
                room[i] = !IsSolid(p) && !IsSolid(p + new Vector2(slim, slim)) && !IsSolid(p + new Vector2(slim, -slim)) && !IsSolid(p + new Vector2(-slim, slim)) && !IsSolid(p + new Vector2(-slim, -slim));
            }
            (_open, _from, _seen, _so) = (new bool[all], new int[all], new int[all], new float[all]);
            var line = new Queue<int>();
            _open[0] = true; // a corner of the lawn
            line.Enqueue(0);
            while (line.Count > 0)
            {
                int here = line.Dequeue();
                foreach (var way in Ways)
                    if (Next(here, way, room) is >= 0 and var to && !_open[to])
                    {
                        _open[to] = true;
                        line.Enqueue(to);
                    }
            }
        }

        /// <summary>The square that way, or -1 if nobody can go there. Nobody cuts a corner.</summary>
        int Next(int here, (int x, int z) way, bool[] room)
        {
            int x = here / _up + way.x, z = here % _up + way.z;
            if (x < 0 || z < 0 || x >= _across || z >= _up || !room[x * _up + z]) return -1;
            return way.x == 0 || way.z == 0 || room[(x - way.x) * _up + z] && room[x * _up + z - way.z] ? x * _up + z : -1;
        }

        /// <summary>The nearest square to a spot that somebody can stand in.</summary>
        int Nearest(Vector2 at)
        {
            var p = (at - Middle) / Step;
            int x0 = Math.Clamp((int)MathF.Round(p.X) + _across / 2, 0, _across - 1), z0 = Math.Clamp((int)MathF.Round(p.Y) + _up / 2, 0, _up - 1);
            for (int reach = 1; ; reach += 2)
            {
                int best = -1;
                for (int x = Math.Max(0, x0 - reach); x <= Math.Min(_across - 1, x0 + reach); x++)
                    for (int z = Math.Max(0, z0 - reach); z <= Math.Min(_up - 1, z0 + reach); z++)
                        if (_open[x * _up + z] && (best < 0 || Cost(x * _up + z) < Cost(best))) best = x * _up + z;
                if (best >= 0) return best;
            }
            // The other side of a wall is near, but it isn't the way.
            float Cost(int square) => Vector2.Distance(At(square), at) + (RoomAt(At(square)) == RoomAt(at) ? 0 : 1);
        }

        /// <summary>
        /// The spots to go by on the way from one place to another, half a meter apart. It goes to the nearest there is to either of them,
        /// if it's off the lot, or somewhere there isn't room.
        /// </summary>
        public void Way(Vector2 from, Vector2 to, List<Vector2> by)
        {
            by.Clear();
            lock (_open)
            {
                int start = Nearest(from), end = Nearest(to);
                int search = ++_search;
                var goal = At(end);
                var line = new SortedSet<(float far, int square)>();
                (_seen[start], _so[start], _from[start]) = (search, 0, -1);
                line.Add((Vector2.Distance(At(start), goal), start));
                while (line.Count > 0)
                {
                    var first = line.Min;
                    line.Remove(first);
                    int here = first.square;
                    if (here == end) break;
                    foreach (var way in Ways)
                    {
                        int next = Next(here, way, _open);
                        if (next < 0) continue;
                        float so = _so[here] + (way.x == 0 || way.z == 0 ? Step : Step * 1.4142f), left = Vector2.Distance(At(next), goal);
                        if (_seen[next] == search)
                        {
                            if (_so[next] <= so + 0.001f) continue;
                            line.Remove((_so[next] + left, next));
                        }
                        (_seen[next], _so[next], _from[next]) = (search, so, here);
                        line.Add((so + left, next));
                    }
                }
                for (int at = end; at >= 0; at = _from[at]) by.Add(At(at));
            }
            by.Reverse();
        }
    }
}
