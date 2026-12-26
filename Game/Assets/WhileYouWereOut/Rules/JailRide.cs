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

        const float BacksUp = 5, Backing = 3; // meters, and meters a second
        const float Passes = 1, PastVan = 20, BackInLane = 32; // how far right of the middle it goes around their van, and for how long
        const float Turns = 10; // meters it goes first to get over to the other curb, when it's on the wrong side for turning around

        readonly Drive _back, _there, _away; // the first is null if there's nothing in front of it to back away from

        /// <summary>Seconds till it's done backing up.</summary>
        float Goes => Loads + (_back?.Takes ?? 0);

        /// <summary>Seconds till they're at the jail.</summary>
        public float Takes => Goes + _there.Takes;

        /// <summary>Seconds till there's nothing left of it to see.</summary>
        public float Over => Takes + Waits + Math.Min(LeavesFor, _away.Takes);

        public float Meters => _there.Long;

        /// <summary>
        /// Facing is for a car that's parked there already, because it came for whoever's in the back: it's which way that one's turned. It leaves
        /// from right where it is, around the van it pulled up behind. Without that, it's in the road by where they were caught.
        /// </summary>
        public JailRide(Vector2 from, float? facing = null)
        {
            var (start, side) = Road.From(from.X, from.Y);
            var way = ShortWay.Between(start, Jail.VanAlong);
            var points = facing is { } yaw ? PullOut(start, side, yaw, way, out _back) : Points(way);
            // It stops short of the door, where their own van's going to be.
            float all = Length(points);
            while (points.Count > 2 && Length(points) > all - StopsShort) points.RemoveAt(points.Count - 1);
            _there = new Drive(points, Speed, _back?.FacingAtEnd ?? facing);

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
        public (Vector2 at, float yaw, float speed) At(float seconds) => seconds < Goes && _back != null ? _back.At(seconds - Loads) : seconds < Takes ? _there.At(seconds - Goes) : seconds < Takes + Waits || _away.Long < 1 ? _there.At(float.MaxValue) : _away.At(seconds - Takes - Waits);

        /// <summary>Away from the curb: back a bit if there's a van in front of it, and then around that, or around to face the other way.</summary>
        static List<Vector2> PullOut(float start, float side, float yaw, List<(float from, float to)> way, out Drive back)
        {
            back = null;
            int faces = MathF.Cos((yaw - Road.Turned(start, 90)) * MathF.PI / 180) >= 0 ? 1 : -1;
            // It pulls up behind the van with the curb on its right. One that came the other way cut across in front of it, and has a clear road.
            bool behind = side * faces < 0;
            if (behind)
            {
                var backs = new List<Vector2>();
                for (int i = 0; i <= BacksUp; i++) backs.Add(Road.At(start - faces * i, side));
                back = new Drive(backs, Backing, yaw, reverse: true);
                start -= faces * BacksUp;
            }
            int first = way.FindIndex(w => w.from != w.to);
            if (first < 0) return new List<Vector2> { Road.At(start, side) };
            int on = way[first].to < way[first].from ? -1 : 1;
            float over = behind ? 7 : 10;
            if (on == faces)
            {
                way[first] = (start, way[first].to);
                return Points(way, lateral: gone => gone < PastVan ? Eased(side, -on * Passes, gone / over) : Eased(-on * Passes, -on * Lane, (gone - PastVan) / (BackInLane - PastVan)));
            }
            var points = new List<Vector2>();
            float curb = -faces * Math.Max(2.6f, Math.Abs(side) - 0.4f);
            if (behind) points.Add(Road.At(start, side));
            else
            {
                for (int i = 0; i <= Turns; i++) points.Add(Road.At(start + faces * i, Eased(side, curb, i / Turns)));
                start += faces * Turns;
            }
            way[first] = (start, way[first].to);
            // Having come the other way, it goes back past their van, which is parked on this side.
            float past = Turns + PastVan;
            var rest = Points(way, lateral: behind ? null : gone => Eased(-on * Passes, -on * Lane, (gone - past) / (BackInLane - PastVan)));
            var ahead = Vector2.Normalize(Road.At(start + faces * 0.5f, 0) - Road.At(start - faces * 0.5f, 0));
            if (rest.Count > 0) Bend(points, ahead, rest[0], -ahead, 0.667f); // half a circle, near enough
            foreach (var p in rest) Add(points, p);
            return points;
        }

        /// <summary>From one to the other, starting and ending straight.</summary>
        static float Eased(float a, float b, float k)
        {
            k = Math.Clamp(k, 0, 1);
            return a + (b - a) * k * k * k * (k * (6 * k - 15) + 10);
        }

        /// <summary>A line down the right side of the road, with its corners cut the way a car would. Lateral is how far to the left of the middle the first stretch goes, by how far along it is.</summary>
        internal static List<Vector2> Points(List<(float from, float to)> way, Vector2? before = null, Func<float, float> lateral = null, float lane = Lane, float corner = Corner)
        {
            var legs = new List<List<Vector2>>();
            foreach (var (from, to) in way)
            {
                if (from == to) continue;
                int on = to < from ? -1 : 1;
                var leg = new List<Vector2>();
                float far = Math.Abs(to - from);
                float Left(float gone) => lateral != null && legs.Count == 0 ? lateral(gone) : -on * lane;
                for (float gone = 0; gone < far; gone += 1) leg.Add(Road.At(from + on * gone, Left(gone)));
                leg.Add(Road.At(to, Left(far)));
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

        internal static void Bend(List<Vector2> points, Vector2 heading, Vector2 to, Vector2 then, float pulls = 0.4f)
        {
            var from = points[points.Count - 1];
            float pull = Vector2.Distance(from, to) * pulls;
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
            readonly float? _faces; // which way it's turned before it's moved
            readonly bool _reverse;

            public float Long => _far[_far.Length - 1];
            public float Takes => _when[_when.Length - 1];

            /// <summary>Which way it's turned once it's stopped.</summary>
            public float FacingAtEnd => At(float.MaxValue).yaw;

            public Drive(List<Vector2> points, float most, float? faces = null, bool reverse = false)
            {
                (_faces, _reverse) = (faces, reverse);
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

            const float Straightens = 3; // meters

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
                float yaw = way.Length() < 0.001f ? _faces ?? 0 : Route.YawOf(way) + (_reverse ? 180 : 0);
                // It only comes around as it moves.
                if (_faces is { } was && far < Straightens) yaw = was + (((yaw - was) % 360 + 540) % 360 - 180) * Eased(0, 1, far / Straightens);
                return (On(far), (yaw % 360 + 360) % 360, speed);
            }
        }
    }
}
