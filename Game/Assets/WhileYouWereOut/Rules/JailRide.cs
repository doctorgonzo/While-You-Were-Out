using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The police car that takes somebody to the jail, from wherever they were caught. It's all worked out before it sets off, so nothing can
    /// hold it up: there's no skipping the ride, and a car that got stuck would be a trap. (docs/plan-seamless.md, step 4)
    /// </summary>
    public sealed class JailRide
    {
        /// <summary>With the siren on, and once they've been dropped off.</summary>
        public const float Speed = 18, LeavesAt = 9;

        /// <summary>Seconds it stands there first, while they're put in the back.</summary>
        public const float Loads = 2.5f;

        /// <summary>Seconds it stands outside the jail once they're out, and how long it's around for after that.</summary>
        public const float Waits = 3, LeavesFor = 90;

        const float Lane = 1.9f, Corner = 5, StopsShort = 10; // meters. The first is right of the middle of the road, and the last leaves room for their own van
        const float Pulls = 8, Brakes = 10, Grips = 14; // m/s a second. The last is sideways, in a bend
        const float NextDoor = 40; // meters from the jail's walls

        /// <summary>Somebody caught at the jail is walked in.</summary>
        public static bool Needed(Vector2 from) => Jail.FarFrom(from) > NextDoor;

        readonly Drive _there, _away;

        /// <summary>Seconds till they're at the jail.</summary>
        public float Takes => Loads + _there.Takes;

        /// <summary>Seconds till there's nothing left of it to see.</summary>
        public float Over => Takes + Waits + Math.Min(LeavesFor, _away.Takes);

        public float Meters => _there.Long;

        public JailRide(Vector2 from)
        {
            float start = Road.From(from.X, from.Y).along;
            var way = ShortWay.Between(start, Jail.VanAlong);
            var points = Points(way);
            // It stops short of the door, where their own van's going to be.
            float all = Length(points);
            while (points.Count > 2 && Length(points) > all - StopsShort) points.RemoveAt(points.Count - 1);
            _there = new Drive(points, Speed);

            // And on the way it was going, around the block if that's how the road goes.
            var last = way.Last(w => w.from != w.to);
            int on = last.to < last.from ? -1 : 1;
            float at = Road.From(points[points.Count - 1].X, points[points.Count - 1].Y).along;
            var ahead = new List<(float from, float to)>();
            for (float gone = 0; gone < LeavesAt * LeavesFor && Road.Step(at, on, 5) is { } next; gone += 5)
            {
                if (next.way == on && Math.Abs(next.along - at) < 5.1f) ahead.Add((at, next.along));
                else ahead.Add((next.along, next.along));
                (at, on) = next;
            }
            _away = new Drive(ahead.Count > 0 ? Points(ahead, points[points.Count - 1]) : new List<Vector2> { points[points.Count - 1] }, LeavesAt);
        }

        /// <summary>Where it is this long after setting off, which way it's facing, and how fast it's going.</summary>
        public (Vector2 at, float yaw, float speed) At(float seconds) => seconds < Takes ? _there.At(seconds - Loads) : seconds < Takes + Waits || _away.Long < 1 ? _there.At(float.MaxValue) : _away.At(seconds - Takes - Waits);

        /// <summary>A line down the right side of the road, with its corners cut the way a car would.</summary>
        internal static List<Vector2> Points(List<(float from, float to)> way, Vector2? before = null, float lane = Lane, float corner = Corner)
        {
            var legs = new List<List<Vector2>>();
            foreach (var (from, to) in way)
            {
                if (from == to) continue;
                int on = to < from ? -1 : 1;
                var leg = new List<Vector2>();
                float far = Math.Abs(to - from);
                for (float gone = 0; gone < far; gone += 1) leg.Add(Road.At(from + on * gone, -on * lane));
                leg.Add(Road.At(to, -on * lane));
                // Carrying straight on is no corner.
                if (legs.Count > 0 && Vector2.Distance(legs[legs.Count - 1][^1], leg[0]) < 0.5f) legs[legs.Count - 1].AddRange(leg);
                else legs.Add(leg);
            }
            var points = new List<Vector2>();
            if (before is { } start) points.Add(start);
            for (int i = 0; i < legs.Count; i++)
            {
                var leg = legs[i];
                // Half of a short one's for each corner.
                int first = i == 0 ? 0 : Math.Min((int)corner, (leg.Count - 1) / 2), last = i == legs.Count - 1 ? leg.Count - 1 : leg.Count - 1 - Math.Min((int)corner, (leg.Count - 1) / 2);
                if (i > 0 && points.Count > 0) Bend(points, HeadingAt(legs[i - 1], legs[i - 1].Count - 1 - Math.Min((int)corner, (legs[i - 1].Count - 1) / 2)), leg[first], HeadingAt(leg, first));
                for (int p = first; p <= last; p++) Add(points, leg[p]);
            }
            return points;
        }

        internal static void Add(List<Vector2> points, Vector2 at)
        {
            if (points.Count == 0 || Vector2.Distance(points[points.Count - 1], at) > 0.05f) points.Add(at);
        }

        internal static Vector2 HeadingAt(List<Vector2> leg, int at)
        {
            var way = leg[Math.Min(leg.Count - 1, at + 1)] - leg[Math.Max(0, at - 1)];
            return way.Length() < 0.001f ? Vector2.UnitX : Vector2.Normalize(way);
        }

        internal static void Bend(List<Vector2> points, Vector2 heading, Vector2 to, Vector2 then)
        {
            var from = points[points.Count - 1];
            float pull = Vector2.Distance(from, to) * 0.4f;
            Vector2 a = from + heading * pull, b = to - then * pull;
            for (int i = 1; i <= 16; i++)
            {
                float t = i / 16f, u = 1 - t;
                Add(points, from * u * u * u + a * 3 * u * u * t + b * 3 * u * t * t + to * t * t * t);
            }
        }

        static float Length(List<Vector2> points)
        {
            float far = 0;
            for (int i = 1; i < points.Count; i++) far += Vector2.Distance(points[i - 1], points[i]);
            return far;
        }

        /// <summary>Along some points from a standstill to a standstill, slower around the bends, and never faster than it can stop for the next one.</summary>
        internal sealed class Drive
        {
            readonly Vector2[] _at;
            readonly float[] _far, _speed, _when;

            public float Long => _far[_far.Length - 1];
            public float Takes => _when[_when.Length - 1];

            public Drive(List<Vector2> points, float most)
            {
                _at = points.ToArray();
                int n = _at.Length;
                (_far, _speed, _when) = (new float[n], new float[n], new float[n]);
                for (int i = 1; i < n; i++) _far[i] = _far[i - 1] + Vector2.Distance(_at[i - 1], _at[i]);
                for (int i = 0; i < n; i++) _speed[i] = i == 0 || i == n - 1 ? 0 : Math.Min(most, MathF.Sqrt(Grips * RadiusAt(i)));
                for (int i = 1; i < n; i++) _speed[i] = Math.Min(_speed[i], MathF.Sqrt(_speed[i - 1] * _speed[i - 1] + 2 * Pulls * (_far[i] - _far[i - 1])));
                for (int i = n - 2; i >= 0; i--) _speed[i] = Math.Min(_speed[i], MathF.Sqrt(_speed[i + 1] * _speed[i + 1] + 2 * Brakes * (_far[i + 1] - _far[i])));
                for (int i = 1; i < n; i++) _when[i] = _when[i - 1] + 2 * (_far[i] - _far[i - 1]) / Math.Max(0.1f, _speed[i - 1] + _speed[i]);
            }

            /// <summary>Of the circle through here and a couple of meters either side.</summary>
            float RadiusAt(int i)
            {
                const float reach = 2;
                Vector2 a = On(_far[i] - reach), b = _at[i], c = On(_far[i] + reach);
                Vector2 to = b - a, on = c - b;
                float across = MathF.Abs(to.X * on.Y - to.Y * on.X);
                return across < 0.0001f ? 1e6f : Vector2.Distance(a, b) * Vector2.Distance(b, c) * Vector2.Distance(a, c) / (2 * across);
            }

            Vector2 On(float far)
            {
                int i = Array.BinarySearch(_far, far);
                if (i < 0) i = ~i;
                if (i <= 0) return _at[0];
                if (i >= _at.Length) return _at[_at.Length - 1];
                return Vector2.Lerp(_at[i - 1], _at[i], (far - _far[i - 1]) / (_far[i] - _far[i - 1]));
            }

            public (Vector2 at, float yaw, float speed) At(float seconds)
            {
                int i = Array.BinarySearch(_when, seconds);
                if (i < 0) i = ~i;
                float far, speed;
                if (i <= 0) (far, speed) = (0, 0);
                else if (i >= _at.Length) (far, speed) = (Long, 0);
                else
                {
                    // Speeding up or slowing down evenly from one to the next.
                    float into = seconds - _when[i - 1], lasts = _when[i] - _when[i - 1], more = (_speed[i] - _speed[i - 1]) / lasts;
                    speed = _speed[i - 1] + more * into;
                    far = Math.Min(_far[i], _far[i - 1] + (_speed[i - 1] + speed) / 2 * into);
                }
                const float axles = 1.4f;
                var way = On(Math.Min(Long, far + axles)) - On(Math.Max(0, far - axles));
                return (On(far), way.Length() < 0.001f ? 0 : (Route.YawOf(way) + 360) % 360, speed);
            }
        }
    }
}
