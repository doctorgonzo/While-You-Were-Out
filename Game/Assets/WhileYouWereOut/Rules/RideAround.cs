using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The police car with somebody in the back, getting around whatever's in the road. Its way there is settled (JailRide), so all this has to
    /// say is how far along it is, and how far to the side. It slows down, stops, and goes around. Whoever runs the street moves it along, and
    /// everybody's told, so it looks the same from the back seat as from the sidewalk. Nothing holds it up for good: that'd be a trap.
    /// </summary>
    public sealed class RideAround
    {
        public const float HalfWide = 0.97f, HalfLong = 2.4f;

        const float Tick = 0.1f, Sees = 32, Step = 1.5f, Closely = 5; // seconds, and meters
        const float Pulls = 8, Brakes = 9, Berth = 0.3f, Squeeze = 0.06f, StopsShort = 1.2f, PersonHalf = 0.35f, FromPeople = 0.35f;
        const float Slope = 0.3f, Sharply = 0.8f; // meters to the side for each one ahead, and once it's had to wait
        const float Farthest = 5.5f, LeansMost = 28;

        /// <summary>Seconds of getting nowhere till it goes over the curb, till it creeps by whoever's in the way, and till it goes whatever's there.</summary>
        public const float OverCurbAfter = 1.5f, PushesAfter = 5, GoesAfter = 9;

        const float Creeps = 2.5f;

        readonly JailRide _ride;
        readonly List<(Vector2 at, float yaw, float far, float speed)> _ahead = new List<(Vector2, float, float, float)>();
        readonly List<InTheRoad> _things = new List<InTheRoad>();
        readonly List<Vector2> _people = new List<Vector2>();
        const float Near = 60; // meters
        float _waits, _through;
        const float ThroughFor = 4.5f; // seconds, which is enough to be out the other side of a van

        /// <summary>Seconds along its way, and how much of one goes by in each real one.</summary>
        public float So { get; private set; }
        public float Rate { get; private set; } = 1;

        /// <summary>Meters to the right of its way, and how far it's turned for that.</summary>
        public float Side { get; private set; }
        public float Leans { get; private set; }

        public float Speed { get; private set; }

        public RideAround(JailRide ride) => _ride = ride;

        public (Vector2 at, float yaw, float speed) Where => Beside(_ride.At(So), Side, Leans);

        /// <summary>The same spot, but over to one side of it, and turned that much.</summary>
        public static (Vector2 at, float yaw, float speed) Beside((Vector2 at, float yaw, float speed) on, float side, float leans) =>
            (on.at + Right(on.yaw) * side, (on.yaw + leans + 360) % 360, on.speed);

        /// <summary>Things are whatever's on wheels, itself included or not, and people are whoever's on foot and isn't being taken in.</summary>
        public void Run(float dt, IReadOnlyList<InTheRoad> things, IReadOnlyList<Vector2> people)
        {
            for (float left = dt; left > 0.0005f; left -= Tick) Move(Math.Min(left, Tick), things, people);
        }

        void Move(float dt, IReadOnlyList<InTheRoad> things, IReadOnlyList<Vector2> people)
        {
            var on = _ride.At(So);
            if (on.speed < 0.05f && _ride.At(So + dt).speed < 0.05f)
            {
                // Standing there because it means to be.
                (So, Speed, Rate, _waits) = (So + dt, 0, 1, 0);
                return;
            }
            float curb = _waits > OverCurbAfter ? 0.4f : -0.9f, slope = _waits > OverCurbAfter ? Sharply : Slope;
            if (_waits > GoesAfter) (_waits, _through) = (0, ThroughFor);
            bool goes = _through > 0, pushes = goes || _waits > PushesAfter;
            Look();
            // Only what's near enough to matter, since it's asked about for every way there is around it.
            var here = Where.at;
            _things.Clear();
            _people.Clear();
            foreach (var thing in things)
                if (Vector2.Distance(thing.At, here) is >= 1.2f and < Near) _things.Add(thing); // any closer, and that's this one
            foreach (var person in people)
                if (Vector2.Distance(person, here) < Near) _people.Add(person);
            float best = 0, room = 0, least = float.MaxValue;
            for (int i = 0; i <= (int)(Farthest * 8); i++)
            {
                float to = (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 0.25f;
                float asks = Math.Abs(to) + 0.4f * Math.Abs(to - Side);
                if (asks >= least) continue; // however clear it is over there, there's somewhere better
                float free = Free(to, slope, curb, pushes, goes);
                float cost = asks + (Sees - Math.Min(free, Sees)) * 3;
                if (cost >= least) continue;
                (best, room, least) = (to, free, cost);
            }
            float wants = Math.Max(on.speed, _ride.At(So + dt).speed), most = wants;
            if (room < Sees) most = Math.Min(most, room <= StopsShort ? 0 : MathF.Sqrt(2 * Brakes * 0.7f * (room - StopsShort)));
            if (pushes) most = Math.Min(most, Creeps);
            // Going a long way over takes some road, and it's not done at full speed.
            most = Math.Min(most, 6 + 12 / (1 + Math.Abs(best - Side)));
            Speed = most > Speed ? Math.Min(most, Speed + Pulls * dt) : Math.Max(most, Speed - Brakes * dt);
            Rate = Math.Clamp(Speed / wants, 0, 1);
            So += Rate * dt;
            float moves = Speed * dt, was = Side;
            Side = Toward(Side, best, slope * moves);
            float leans = moves < 0.02f ? Leans : Math.Clamp(MathF.Atan2(Side - was, moves) * 180 / MathF.PI, -LeansMost, LeansMost);
            Leans = Toward(Leans, leans, 80 * dt);
            _through -= dt;
            if (goes) return;
            // It stays that sure of itself till it's well clear.
            if (Speed < 0.5f || pushes && room < Sees * 0.5f) _waits += dt;
            else _waits = Math.Max(0, _waits - dt * (pushes ? 0.3f : 1));
        }

        /// <summary>It got a little further than that while nobody was minding it.</summary>
        public void CatchUp(float so) => So = Math.Max(So, so);

        /// <summary>The next stretch of its way, every so many meters.</summary>
        void Look()
        {
            _ahead.Clear();
            float far = 0, last = 0;
            var was = _ride.At(So);
            _ahead.Add((was.at, was.yaw, 0, was.speed));
            for (float s = So + 0.05f; s < So + 12 && far < Sees; s += 0.05f)
            {
                var now = _ride.At(s);
                far += Vector2.Distance(was.at, now.at);
                was = now;
                if (far - last < (far < Closely ? 0.4f : Step)) continue;
                last = far;
                _ahead.Add((now.at, now.yaw, far, now.speed));
            }
        }

        /// <summary>How far it'd get going over to that side, or Sees if nothing's in the way.</summary>
        float Free(float to, float slope, float curb, bool pushes, bool goes)
        {
            float berth = _waits > OverCurbAfter ? Squeeze : Berth;
            var here = _ahead[0].at + Right(_ahead[0].yaw) * Side;
            foreach (var (on, yaw, far, _) in _ahead)
            {
                float side = Toward(Side, to, slope * far);
                var at = on + Right(yaw) * side;
                // Its own way's all right wherever that goes, and so's getting back to it.
                if (far > 0 && Math.Abs(side) > 0.3f && Math.Abs(side) >= Math.Abs(Side) && !Road.IsTarmac(at, curb)) return far;
                if (goes) continue;
                float then = far / Math.Max(4, Speed);
                foreach (var thing in _things)
                {
                    if (pushes && thing.Going.Length() > 0.3f) continue;
                    var there = thing.At + thing.Going * Math.Min(then, 2.5f);
                    if (!Hits(at, yaw, there, thing.Yaw, thing.HalfWide, thing.HalfLong, berth)) continue;
                    // Next to it already, and on the way past it or away.
                    if (Hits(here, _ahead[0].yaw, thing.At, thing.Yaw, thing.HalfWide, thing.HalfLong, berth) &&
                        (Vector2.Distance(at, there) >= Vector2.Distance(here, thing.At) - 0.02f || !Hits(at, yaw, there, thing.Yaw, thing.HalfWide, thing.HalfLong, 0))) continue;
                    return far;
                }
                if (pushes) continue;
                foreach (var person in _people)
                    if (Hits(at, yaw, person, yaw, PersonHalf, PersonHalf, FromPeople) &&
                        !(Hits(here, _ahead[0].yaw, person, yaw, PersonHalf, PersonHalf, FromPeople) && Vector2.Distance(at, person) > Vector2.Distance(here, person))) return far;
            }
            return Sees;
        }

        /// <summary>Whether it'd touch that, or be nearer to it than the gap.</summary>
        public static bool Hits(Vector2 at, float yaw, Vector2 other, float otherYaw, float halfWide, float halfLong, float gap)
        {
            var apart = other - at;
            float reach = HalfLong + HalfWide + halfWide + halfLong + gap;
            if (apart.LengthSquared() > reach * reach) return false;
            Vector2 right = Right(yaw), ahead = new Vector2(-right.Y, right.X), across = Right(otherYaw), along = new Vector2(-across.Y, across.X);
            return !Apart(ahead) && !Apart(right) && !Apart(along) && !Apart(across);

            bool Apart(Vector2 way) => Math.Abs(Vector2.Dot(apart, way)) >= gap + HalfLong * Math.Abs(Vector2.Dot(ahead, way)) + HalfWide * Math.Abs(Vector2.Dot(right, way)) +
                halfLong * Math.Abs(Vector2.Dot(along, way)) + halfWide * Math.Abs(Vector2.Dot(across, way));
        }

        static Vector2 Right(float yaw) => new Vector2(MathF.Cos(yaw * MathF.PI / 180), -MathF.Sin(yaw * MathF.PI / 180));

        static float Toward(float from, float to, float by) => from + Math.Clamp(to - from, -by, by);
    }
}
