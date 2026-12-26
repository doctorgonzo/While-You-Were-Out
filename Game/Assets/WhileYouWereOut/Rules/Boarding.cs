using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Somebody getting into a van or a police car: over to its door, around the corner of it if they have to, and then into the seat. It's all
    /// measured from the car, with Z toward the front, so whoever's halfway in moves with it. Getting out is the same backward.
    /// </summary>
    public sealed class Boarding
    {
        /// <summary>The least seconds it takes to slide into a seat, meters a second on the way to the door, and how far off anybody still walks it.</summary>
        public const float Slides = 0.4f, Steps = 4.5f, Farthest = 6;

        const float SlidesAt = 3; // meters a second, all the way over from the other side
        const float Bother = 2; // meters they'd go out of their way for their own door
        internal const float Wide = 1.35f, VanLong = 2.6f, CarLong = 2.8f; // from the middle of it, to where there's room to stand

        static readonly Vector3[] VanSeats = { new Vector3(-0.42f, 0.55f, 0.8f), new Vector3(0.42f, 0.55f, 0.8f), new Vector3(-0.42f, 0.55f, -0.7f), new Vector3(0.42f, 0.55f, -0.7f) };

        /// <summary>The ones in the back of a van go in by the back doors.</summary>
        public static bool ByTheBack(int seat) => seat >= 2;

        readonly List<Vector3> _way = new List<Vector3>(); // on the ground, to the door
        readonly Vector3 _seat;
        readonly float _far, _slides;

        /// <summary>Whether they're going through the back doors, so those are open.</summary>
        public bool OpensTheBack { get; private set; }

        public float Takes => _far / Steps + _slides;

        Boarding(Vector3 from, Vector3 door, Vector3 seat, float longest)
        {
            _seat = seat;
            _slides = Math.Max(Slides, Vector3.Distance(door, seat) / SlidesAt);
            _way.Add(from);
            // Around it, a corner at a time, the shorter way.
            if (Crosses(from, door, longest)) _way.AddRange(Around(from, door, longest));
            _way.Add(door);
            for (int i = 1; i < _way.Count; i++) _far += Vector3.Distance(_way[i - 1], _way[i]);
        }

        /// <summary>By their own door, or by the side they're on and over to the seat if that's a lot nearer. Null if they're too far off to be getting in.</summary>
        public static Boarding Van(Vector3 from, int seat)
        {
            if (seat < 0 || seat >= VanSeats.Length) return null;
            var at = VanSeats[seat];
            var own = new Boarding(from, ByTheBack(seat) ? new Vector3(at.X, 0, -VanLong) : new Vector3(MathF.Sign(at.X) * Wide, 0, at.Z), at, VanLong);
            var side = new Boarding(from, new Vector3(from.X >= 0 ? Wide : -Wide, 0, VanSeats[0].Z), at, VanLong);
            var way = Near(own._far > Farthest || !ByTheBack(seat) && own._far > side._far + Bother ? side : own);
            if (way == own) own.OpensTheBack = ByTheBack(seat);
            return way;
        }

        /// <summary>In the back of a police car, by the nearer side.</summary>
        public static Boarding Car(Vector3 from)
        {
            var seat = CopCar.Seats[from.X >= 0 ? 0 : 1];
            return Near(new Boarding(from, new Vector3(MathF.Sign(seat.X) * Wide, 0, seat.Z), seat, CarLong));
        }

        /// <summary>Whoever was driving it, back to the wheel from wherever they'd got to.</summary>
        public static Boarding CopsOwn(Vector3 from)
        {
            var seat = CopCar.Seats[CopCar.Driver];
            return new Boarding(from, new Vector3(MathF.Sign(seat.X) * Wide, 0, seat.Z), seat, CarLong);
        }

        static Boarding Near(Boarding way) => way._far > Farthest ? null : way;

        /// <summary>Where they are this long after they started, which way they're going, and whether they're past the door.</summary>
        public (Vector3 at, Vector3 way, bool isSliding) At(float seconds)
        {
            float far = Math.Max(0, seconds) * Steps;
            for (int i = 1; i < _way.Count; i++)
            {
                var leg = _way[i] - _way[i - 1];
                float length = leg.Length();
                if (far < length) return (_way[i - 1] + leg * (far / length), leg / length, false);
                far -= length;
            }
            var door = _way[_way.Count - 1];
            float k = Math.Min(1, far / Steps / _slides);
            return (Vector3.Lerp(door, _seat, k * k * (3 - 2 * k)), Vector3.Normalize(new Vector3(_seat.X - door.X, 0, _seat.Z - door.Z)), true);
        }

        /// <summary>Whether the straight line between them goes through it.</summary>
        internal static bool Crosses(Vector3 a, Vector3 b, float longest)
        {
            const float body = 0.95f; // half as wide as it is
            for (int i = 1; i < 40; i++)
            {
                var at = Vector3.Lerp(a, b, i / 40f);
                if (Math.Abs(at.X) < body && Math.Abs(at.Z) < longest - 0.4f) return true;
            }
            return false;
        }

        internal static List<Vector3> Around(Vector3 from, Vector3 to, float longest)
        {
            List<Vector3> best = null;
            float least = float.MaxValue;
            var corners = new[] { new Vector3(-Wide, 0, longest), new Vector3(Wide, 0, longest), new Vector3(Wide, 0, -longest), new Vector3(-Wide, 0, -longest) };
            for (int first = 0; first < 4; first++)
                foreach (int on in new[] { 1, 3 })
                {
                    var way = new List<Vector3>();
                    var at = from;
                    float far = 0;
                    for (int n = 0; n < 3; n++)
                    {
                        var next = corners[(first + n * on) % 4];
                        if (Crosses(at, next, longest)) break;
                        way.Add(next);
                        far += Vector3.Distance(at, next);
                        at = next;
                        if (Crosses(at, to, longest)) continue;
                        far += Vector3.Distance(at, to);
                        if (far < least) (best, least) = (way, far);
                        break;
                    }
                }
            return best ?? new List<Vector3>();
        }
    }
}
