using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// How a cop on the street gets around a house or a fence that's between them and wherever they're going. In the open they run straight at it.
    /// Otherwise they work out a way around, and again every so often, since whoever they're after doesn't stand still.
    /// </summary>
    public sealed class WayRound
    {
        const float Shoulder = 0.45f, Slim = 0.2f, ThinksEvery = 0.6f, MovedOn = 3;
        const int Most = 1500; // square meters they'd think about, which is a few houses

        static readonly (int x, int z)[] Ways = { (1, 0), (-1, 0), (0, 1), (0, -1) };

        readonly List<Vector2> _way = new List<Vector2>();
        int _next;
        float _since;
        Vector2 _for;
        bool _short; // it doesn't go all the way

        /// <summary>Which spot to walk straight at next.</summary>
        public Vector2 Toward(Vector2 at, Vector2 to, float dt, Func<Vector2, bool> isSolid, Func<Vector2, Vector2, bool> isFenced)
        {
            if (IsOpen(at, to, isSolid, isFenced))
            {
                _way.Clear();
                return to;
            }
            bool done = _way.Count > 0 && Vector2.Distance(at, _way[_way.Count - 1]) < 0.3f;
            if (_way.Count == 0 || (_since += dt) > ThinksEvery && (Vector2.Distance(_for, to) > MovedOn || done && Vector2.Distance(_for, to) > 0.5f))
            {
                Think(at, to, isSolid, isFenced);
                (_next, _since, _for) = (0, 0, to);
            }
            while (_next < _way.Count - 1 && (Vector2.Distance(at, _way[_next]) < 0.3f || IsOpen(at, _way[_next + 1], isSolid, isFenced))) _next++;
            if (_next < _way.Count - 1 || Vector2.Distance(at, _way[_next]) > 0.3f) return _way[_next];
            return _short ? at : to; // as near as anybody can get, or right beside them
        }

        static bool IsOpen(Vector2 a, Vector2 b, Func<Vector2, bool> isSolid, Func<Vector2, Vector2, bool> isFenced)
        {
            var way = b - a;
            float far = way.Length();
            if (far < 0.5f) return !isFenced(a, b);
            var side = new Vector2(-way.Y, way.X) / far * Shoulder;
            int steps = Math.Max(1, (int)MathF.Ceiling(far / 0.4f));
            var narrow = side / Shoulder * Slim;
            var last = a;
            for (int i = 0; i <= steps; i++)
            {
                var p = Vector2.Lerp(a, b, i / (float)steps);
                if (i > 0 && (isFenced(last, p) || isFenced(last + narrow, p + narrow) || isFenced(last - narrow, p - narrow))) return false;
                last = p;
                // Either of them can be standing right up against a wall. In between, there has to be room.
                if (isSolid(p) || i > 0 && i < steps && (isSolid(p + side) || isSolid(p - side))) return false;
            }
            return true;
        }

        /// <summary>The middle of a square that's near them, on the same side of any fence. Squares are the ones of the yard they're in, or going to.</summary>
        static Vector2 Start(Vector2 from, Vector2 to, Func<Vector2, bool> isSolid, Func<Vector2, Vector2, bool> isFenced)
        {
            int lot = Road.LotAround(from) is >= 0 and var here ? here : Math.Max(0, Road.LotAround(to));
            // The police station isn't on a lot, and its own squares go through the middle of its doors.
            var middle = PoliceStation.Contains(from.X, from.Y) || PoliceStation.Contains(to.X, to.Y) ? new Vector2(PoliceStation.RoomDoorX, PoliceStation.SideDoorZ) : Road.OutOfLot(lot, 0.5f, 0.5f);
            var corner = middle + new Vector2(MathF.Floor(from.X - middle.X), MathF.Floor(from.Y - middle.Y));
            var best = from;
            float nearest = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                var spot = corner + new Vector2(i % 2, i / 2);
                float far = Vector2.Distance(from, spot);
                if (far < nearest && !isSolid(spot) && !isFenced(from, spot)) (best, nearest) = (spot, far);
            }
            return best;
        }

        void Think(Vector2 from, Vector2 to, Func<Vector2, bool> isSolid, Func<Vector2, Vector2, bool> isFenced)
        {
            // A big building has squares of its own, small enough to get around the furniture.
            if (Building.Around(from, to) is { } building)
            {
                building.Way(from, to, _way);
                _short = !IsOpen(_way[_way.Count - 1], to, isSolid, isFenced);
                return;
            }
            // A meter at a time, from the middle of one square of the yard to the middle of the next, or they'd miss the gates.
            var start = Start(from, to, isSolid, isFenced);
            Vector2 At((int x, int z) c) => start + new Vector2(c.x, c.z);
            float Left((int x, int z) c) => Vector2.Distance(At(c), to);
            // Just over the fence from them isn't near them.
            float Short((int x, int z) c) => Left(c) + (Left(c) < 1.5f && isFenced(At(c), to) ? 2 : 0);
            var came = new Dictionary<(int x, int z), ((int x, int z) from, int steps)> { [(0, 0)] = ((0, 0), 0) };
            var line = new SortedSet<(float far, int x, int z)> { (Left((0, 0)), 0, 0) };
            var room = new Dictionary<(int, int), bool>();
            var best = (x: 0, z: 0);
            for (int i = 0; i < Most && line.Count > 0 && Short(best) > 0.8f; i++)
            {
                var first = line.Min;
                line.Remove(first);
                var here = (first.x, first.z);
                if (Short(here) < Short(best)) best = here;
                int steps = came[here].steps + 1;
                foreach (var (x, z) in Ways)
                {
                    var next = (x: here.x + x, z: here.z + z);
                    if (!HasRoom(next) || isFenced(At(here), At(next))) continue;
                    if (came.TryGetValue(next, out var had))
                    {
                        if (had.steps <= steps) continue;
                        line.Remove((had.steps + Left(next), next.x, next.z));
                    }
                    came[next] = (here, steps);
                    line.Add((steps + Left(next), next.x, next.z));
                }
            }
            _way.Clear();
            for (var c = best; c != (0, 0); c = came[c].from) _way.Add(At(c));
            _way.Add(start);
            _way.Reverse();
            _short = Short(best) > 0.8f;

            bool HasRoom((int x, int z) c)
            {
                if (room.TryGetValue(c, out bool free)) return free;
                var p = At(c);
                free = !isSolid(p) && !isFenced(p - Vector2.UnitX * Slim, p + Vector2.UnitX * Slim) && !isFenced(p - Vector2.UnitY * Slim, p + Vector2.UnitY * Slim);
                foreach (var (x, z) in Ways) free = free && !isSolid(p + new Vector2(x, z) * 0.5f);
                return room[c] = free;
            }
        }
    }
}
