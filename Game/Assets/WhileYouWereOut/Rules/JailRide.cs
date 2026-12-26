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

        const float Lane = 1, Corner = 5, StopsShort = 10; // meters. The first is right of the middle of the road, clear of the cars at the curb, and the last leaves room for their own van
        internal const float VansLane = 1.9f;
        const float Pulls = 8, Brakes = 10, Grips = 14; // m/s a second. The last is sideways, in a bend
        const float NextDoor = 40; // meters from the jail's walls

        /// <summary>Somebody caught at the jail is walked in.</summary>
        public static bool Needed(Vector2 from) => Jail.FarFrom(from) > NextDoor;

        const float BacksUp = 5, Backing = 3; // meters, and meters a second
        const float Passes = 1, PastVan = 20, BackInLane = 32; // how far right of the middle it goes around their van, and for how long
        const float Turns = 10; // meters it goes first to get over to the other curb, when it's on the wrong side for turning around

        const float ComesFrom = 120, LeastFrom = 70, KeepsOff = 6; // meters. The last is how far short of them it stops, if they're standing in its way

        readonly Drive _comes, _back, _there, _away; // the first two are null if it's there already, and if there's nothing in front of it to back away from
        readonly float _backFrom; // seconds

        /// <summary>Seconds till it's there to pick them up, for one that had to be sent for.</summary>
        public float Arrives => _comes?.Takes ?? 0;

        /// <summary>Seconds till it's done backing up.</summary>
        float Goes => _backFrom + (_back?.Takes ?? 0);

        /// <summary>Seconds till they're at the jail.</summary>
        public float Takes => Goes + _there.Takes;

        /// <summary>Seconds till there's nothing left of it to see.</summary>
        public float Over => Takes + Waits + Math.Min(LeavesFor, _away.Takes);

        public float Meters => _there.Long;

        /// <summary>
        /// Facing is for a car that's parked there already, because it came for whoever's in the back: it's which way that one's turned. It leaves
        /// from right where it is, around the van it pulled up behind. Without that, it's in the road by where they were caught, and if it comes,
        /// it drives up to there first.
        /// </summary>
        public JailRide(Vector2 from, float? facing = null, bool comes = false)
        {
            var (start, side) = Road.From(from.X, from.Y);
            float caught = start;
            if (comes)
            {
                (_comes, start, side, facing) = Coming(start, side);
                if (_comes != null && facing != null && !new JailRide(Road.At(start, side), facing).PullsAwayCleanly()) (_comes, start, side, facing) = (null, caught, Road.From(from.X, from.Y).left, null);
            }
            _backFrom = Arrives + Loads;
            var way = ShortWay.Between(caught, Jail.VanAlong);
            if (start != caught)
                // Which way's shorter can change over those few meters.
                if (facing == null && Math.Abs(start - caught) < KeepsOff * 2 && way.FindIndex(w => w.from != w.to) is >= 0 and var goes && way[goes].from == caught && (way[goes].to > caught) == (caught > start)) way[goes] = (start, way[goes].to);
                else way = ShortWay.Between(start, Jail.VanAlong);
            var points = facing is { } yaw ? PullOut(start, side, yaw, way, out _back) : Points(way, lane: Lane);
            // Where the way there doubles back around a corner, it needs more room than that to turn.
            if (facing == null && Touches(points, null, _comes?.FacingAtEnd ?? new Drive(points, Speed).At(0).yaw, new List<(Vector2, float, float, float)>()) > 0) points = Points(way);
            if (_comes != null && facing == null && _comes.End is var stops && Vector2.Distance(stops, points[0]) > 0.01f)
            {
                // By a junction, that spot can count as being on either road.
                while (points.Count > 2 && Vector2.Distance(stops, points[0]) < 3) points.RemoveAt(0);
                points.Insert(0, stops);
            }
            // It stops short of the door, where their own van's going to be.
            float all = Length(points);
            while (points.Count > 2 && Length(points) > all - StopsShort) points.RemoveAt(points.Count - 1);
            _there = new Drive(points, Speed, _back?.FacingAtEnd ?? facing ?? _comes?.FacingAtEnd);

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
            _away = new Drive(ahead.Count > 0 ? Points(ahead, points[points.Count - 1], lane: Lane) : new List<Vector2> { points[points.Count - 1] }, LeavesAt);
        }

        /// <summary>Where it is this long after setting off, which way it's facing, and how fast it's going.</summary>
        public (Vector2 at, float yaw, float speed) At(float seconds) => seconds < Arrives ? _comes.At(seconds) : seconds < Goes && _back != null ? _back.At(seconds - _backFrom) : seconds < Takes ? _there.At(seconds - Goes) : seconds < Takes + Waits || _away.Long < 1 ? _there.At(float.MaxValue) : _away.At(seconds - Takes - Waits);

        /// <summary>
        /// Up to whoever's waiting for it, from as far off as there's road. It comes from behind if it can, so it only has to carry on. Out of a
        /// dead end there's nothing back there, so it comes the other way, and has to turn around. The last is which way it's facing then, or null.
        /// </summary>
        static (Drive drive, float start, float side, float? facing) Coming(float start, float side)
        {
            var way = ShortWay.Between(start, Jail.VanAlong);
            int first = way.FindIndex(w => w.from != w.to);
            if (first < 0) return (null, start, side, null);
            int on = way[first].to < way[first].from ? -1 : 1;
            var behind = Back(start, -on, out float far);
            float other = 0;
            var ahead = far < LeastFrom ? Back(start, on, out other) : null;
            bool turns = other > far;
            if (turns) (behind, far, on) = (ahead, other, -on);
            if (far < KeepsOff * 3) return (null, start, side, null);
            var points = Points(behind, lane: Lane);
            float lane = -on * Lane;
            if (Math.Abs(side - lane) < 2.2f)
            {
                float all = Length(points);
                while (points.Count > 2 && Length(points) > all - KeepsOff) points.RemoveAt(points.Count - 1);
            }
            var (stops, left) = Road.From(points[points.Count - 1].X, points[points.Count - 1].Y);
            var drive = new Drive(points, Speed);
            if (turns && ShortWay.Between(stops, Jail.VanAlong).Find(w => w.from != w.to) is var goes && Math.Sign(goes.to - goes.from) == on) turns = false; // there's a way around that's as good
            return (drive, stops, left, turns ? drive.FacingAtEnd : (float?)null);
        }

        /// <summary>The road up to here, from as far off that way as it goes. Nothing if that's not the short way back.</summary>
        static List<(float from, float to)> Back(float start, int way, out float far)
        {
            float at = start;
            int on = way;
            var spots = new List<float>();
            while (spots.Count * 5 < ComesFrom && Road.Step(at, on, 5) is { } next)
            {
                spots.Add(next.along);
                (at, on) = next;
            }
            for (int i = spots.Count - 1; i >= 0; i--)
            {
                var back = ShortWay.Between(spots[i], start).Where(w => w.from != w.to).ToList();
                far = back.Sum(w => Math.Abs(w.to - w.from));
                if (back.Count > 0 && Math.Abs(back[^1].to - start) < 0.01f && Math.Sign(back[^1].to - back[^1].from) == -way && Math.Abs(back[^1].to - back[^1].from) > 1) return back;
            }
            far = 0;
            return new List<(float from, float to)>();
        }

        /// <summary>Whether it gets going without spinning around on the spot. There are a few places by the corners where it can't, when it starts from the middle of the road.</summary>
        public bool PullsAwayCleanly()
        {
            const float step = 0.05f, sharpest = 22; // seconds, and degrees in that long
            var (stood, was, _) = At(0);
            for (float s = step; s < Arrives + Loads + 12; s += step)
            {
                var (at, now, _) = At(s);
                if (Math.Abs(((now - was) % 360 + 540) % 360 - 180) > sharpest || Vector2.Distance(at, stood) > Speed * step + 0.1f) return false;
                (stood, was) = (at, now);
            }
            return true;
        }

        /// <summary>Away from the curb: back a bit if there's a van in front of it, and then around that, or around to face the other way.</summary>
        static List<Vector2> PullOut(float start, float side, float yaw, List<(float from, float to)> way, out Drive back)
        {
            int faces = MathF.Cos((yaw - Road.Turned(start, 90)) * MathF.PI / 180) >= 0 ? 1 : -1;
            // It pulls up behind the van with the curb on its right. One that came the other way cut across in front of it, and has a clear road.
            bool behind = side * faces < 0;
            var room = BacksUp;
            // What's there whoever else is around: the neighbors' cars, and at the curb, whatever it stopped behind.
            var things = new List<(Vector2 at, float yaw, float wide, float half)>();
            foreach (var car in ParkedCars.Near(start))
            {
                things.Add((Road.At(car.Along, car.Left), Road.Turned(car.Along, car.Yaw), car.HalfWide, car.HalfLong));
                if (Math.Abs(car.Left - side) < car.HalfWide + RideAround.HalfWide && (start - car.Along) * faces is > 0 and var off) room = Math.Min(room, off - car.HalfLong - RideAround.HalfLong - 0.4f);
            }
            if (behind && Math.Abs(side) > 2) things.Add((Road.At(start + faces * Police.StopsShort, side), yaw, Parking.HalfWide, 2.3f));
            // The gentlest way that doesn't touch any of that, or the one that touches it least.
            List<Vector2> best = null;
            back = null;
            int least = int.MaxValue;
            foreach (float tight in new[] { 0, 0.35f, 0.6f, 0.8f })
                foreach (float backs in behind ? new[] { room, room * 0.5f, 0 } : new[] { 0f })
                {
                    var points = PullOut(start, side, yaw, new List<(float from, float to)>(way), faces, behind, backs, tight, out var backing);
                    int touches = Touches(points, backing, yaw, things);
                    if (touches >= least) continue;
                    (best, back, least) = (points, backing, touches);
                    if (touches == 0) return best;
                }
            return best;
        }

        /// <summary>How many looks in the first few seconds it'd be up against something, or turning quicker than a car can.</summary>
        static int Touches(List<Vector2> points, Drive back, float yaw, List<(Vector2 at, float yaw, float wide, float half)> things)
        {
            const float step = 0.05f;
            int touches = 0;
            var go = new Drive(points, Speed, back?.FacingAtEnd ?? yaw);
            for (float s = 0; s < (back?.Takes ?? 0); s += step) Look(back.At(s));
            float was = go.At(0).yaw;
            for (float s = step; s < Math.Min(8, go.Takes); s += step)
            {
                var now = go.At(s);
                Look(now);
                if (Math.Abs(((now.yaw - was) % 360 + 540) % 360 - 180) > 14) touches += 3;
                was = now.yaw;
            }
            return touches;

            void Look((Vector2 at, float yaw, float speed) now)
            {
                foreach (var thing in things)
                    if (RideAround.Hits(now.at, now.yaw, thing.at, thing.yaw, thing.wide, thing.half, 0)) touches++;
            }
        }

        static List<Vector2> PullOut(float start, float side, float yaw, List<(float from, float to)> way, int faces, bool behind, float backs, float tight, out Drive back)
        {
            back = null;
            if (behind && backs > 0.3f)
            {
                var spots = new List<Vector2>();
                for (int i = 0; i <= BacksUp; i++) spots.Add(Road.At(start - faces * i * backs / BacksUp, side));
                back = new Drive(spots, Backing, yaw, reverse: true);
                start -= faces * backs;
            }
            int first = way.FindIndex(w => w.from != w.to);
            if (first < 0) return new List<Vector2> { Road.At(start, side) };
            int on = way[first].to < way[first].from ? -1 : 1;
            float over = (behind ? 7 : 10) * (1 - tight * 0.6f);
            if (on == faces)
            {
                way[first] = (start, way[first].to);
                return Points(way, lateral: gone => gone < PastVan ? Eased(side, -on * Passes, gone / over) : Eased(-on * Passes, -on * Lane, (gone - PastVan) / (BackInLane - PastVan)), lane: Lane);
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
            float wide = Math.Clamp(2 * VansLane - Math.Abs(side), VansLane, 2.8f); // or it'd be turning on the spot
            wide += (Lane - wide) * tight;
            float eases = 14 * (1 - tight * 0.7f);
            var rest = Points(way, lateral: behind ? gone => Eased(-on * wide, -on * Lane, gone / eases) : gone => Eased(-on * Passes, -on * Lane, (gone - past) / (BackInLane - PastVan)), lane: Lane);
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
        internal static List<Vector2> Points(List<(float from, float to)> way, Vector2? before = null, Func<float, float> lateral = null, float lane = VansLane, float corner = Corner)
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

            public Vector2 End => _at[_at.Length - 1];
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
