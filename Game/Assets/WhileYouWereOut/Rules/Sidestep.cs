using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>A van, or anything else that drives, as somebody on foot sees it. At is on the map, yaw is by the compass, and Going is how fast, in meters a second each way.</summary>
    public readonly struct Oncoming
    {
        public readonly Vector2 At, Going;
        public readonly float Yaw, HalfWide, HalfLong;

        public Oncoming(Vector2 at, float yaw, Vector2 going, float halfWide = Parking.HalfWide, float halfLong = Parking.HalfLong) =>
            (At, Yaw, Going, HalfWide, HalfLong) = (at, yaw, going, halfWide, halfLong);

        /// <summary>Whether this spot's in it.</summary>
        public bool Covers(Vector2 p) => Sidestep.Out(p, this, 0) != p;
    }

    /// <summary>
    /// Keeps somebody on foot out from under a van. They dive aside when one's coming, walk around one that's standing there, and drift back
    /// to where they were going after it. It's only how they're drawn: where they really are doesn't change, so every game still agrees about that.
    /// </summary>
    public sealed class Sidestep
    {
        const float Shoulder = 0.3f, Berth = 0.6f; // from the side of the van, standing still and going by
        const float Notices = 0.9f, Scary = 2; // seconds before it gets here, and meters a second
        const float Startled = 0.25f, Near = 0.4f; // seconds to spare for a dive, and how close to their side one has to be coming by for them to need it
        const float Leaps = 5.5f, Steps = 2.2f, Back = 2.2f; // meters a second
        const float High = 0.3f;

        /// <summary>Seconds a dive's in the air, and seconds until they've rolled and they're back on their feet.</summary>
        public const float InTheAir = 0.45f, Dives = 0.9f;

        static int _made;

        /// <summary>Whose this is, since everybody on the street has one of their own.</summary>
        public readonly int Id = ++_made;

        int _side; // of the van. It's picked once for each one
        float _dive = -1;
        Vector2? _was;

        /// <summary>How far they are from where they'd be, on the map.</summary>
        public Vector2 Off { get; private set; }

        /// <summary>They're off the ground, and this high if it's only a hop.</summary>
        public bool Leaping => _dive >= 0 && _dive < InTheAir;
        public float Height => Leaping ? High * MathF.Sin(MathF.PI * _dive / InTheAir) : 0;

        /// <summary>Which way they last had to jump, on the map.</summary>
        public Vector2 Way { get; private set; }

        /// <summary>
        /// Moves them on. at is where they'd be without any vans, and isBlocked is whether something's in the way between two spots.
        /// True when they've just had to jump.
        /// </summary>
        public bool Step(Vector2 at, IReadOnlyList<Oncoming> vans, Func<Vector2, Vector2, bool> isBlocked, float dt)
        {
            if (_dive >= 0 && (_dive += dt) >= Dives) _dive = -1;
            var here = at + Off;
            // They see a parked one coming too, since they're the one who's moving.
            var walks = dt > 0 && _was is { } was && Vector2.Distance(was, at) < 1 ? (at - was) / dt : Vector2.Zero;
            _was = at;
            int worst = -1;
            float soonest = float.MaxValue;
            for (int i = 0; i < vans.Count; i++)
            {
                // Beside a parked one, they're where they ought to be, and it only matters where they're going.
                float when = ComesIn(vans[i], at, walks);
                if (vans[i].Going.Length() > Scary) when = Math.Min(when, ComesIn(vans[i], here, walks));
                if (when < soonest) (worst, soonest) = (i, when);
            }
            if (worst < 0)
            {
                _side = 0;
                if (_dive < 0) here = Toward(here, WayBack(here, at, vans), Back * dt); // once they're up again
                foreach (var each in vans) here = Out(here, each, Shoulder - 0.1f);
                Off = here - at;
                if (Off.Length() < 0.001f) Off = Vector2.Zero;
                return false;
            }

            var van = vans[worst];
            bool scary = van.Going.Length() > Scary;
            float wide = van.HalfWide + (scary ? Berth : Shoulder) + 0.02f;
            var (ahead, right) = Ways(van.Yaw);
            float along = Vector2.Dot(at - van.At, ahead);
            Vector2 Beside(int side) => van.At + ahead * along + right * (side * wide);
            if (_side == 0)
            {
                float mine = Vector2.Dot(here - van.At, right);
                _side = mine < 0 ? -1 : 1;
                if (isBlocked(here, Beside(_side)) && !isBlocked(here, Beside(-_side))) _side = -_side;
            }
            var to = Beside(_side);
            float far = Vector2.Distance(here, to);
            bool jumps = scary && _dive < 0 && far > 0.35f && ComesIn(van, here, walks) < float.MaxValue;
            if (jumps) (_dive, Way) = (0, Vector2.Normalize(to - here));
            // Quicker, if that's what it takes to be out of the way by the time it gets here.
            float speed = scary ? Math.Max(Leaps, far / Math.Max(0.05f, soonest)) : Steps;
            here = Toward(here, to, speed * dt);
            // Never in it, however fast it turned up.
            foreach (var each in vans) here = Out(here, each, Shoulder - 0.05f, each.At == van.At ? _side : 0);
            Off = here - at;
            return jumps;
        }

        /// <summary>Where to head next to get back to there: straight at it, or around the end of a van that's in between.</summary>
        static Vector2 WayBack(Vector2 here, Vector2 at, IReadOnlyList<Oncoming> vans)
        {
            foreach (var van in vans)
            {
                bool crosses = false;
                for (int i = 1; i < 12 && !crosses; i++)
                {
                    var p = Vector2.Lerp(here, at, i / 12f);
                    crosses = Out(p, van, Shoulder - 0.1f) != p;
                }
                if (!crosses) continue;
                var (ahead, right) = Ways(van.Yaw);
                float across = Vector2.Dot(here - van.At, right), along = Vector2.Dot(here - van.At, ahead), end = van.HalfLong + Shoulder + 0.05f;
                float toEnd = (along + Vector2.Dot(at - van.At, ahead) < 0 ? -1 : 1) * end;
                if (Math.Abs(along) < end - 0.05f) return van.At + ahead * toEnd + right * across;
                return van.At + ahead * along + right * ((Vector2.Dot(at - van.At, right) < 0 ? -1 : 1) * (van.HalfWide + Shoulder + 0.05f));
            }
            return at;
        }

        /// <summary>The nearest spot to this one that's not in the van, or on that side of it, if there's one to say (-1 for the left, and 1 for the right).</summary>
        public static Vector2 Out(Vector2 at, Oncoming van, float berth, int side = 0)
        {
            var (ahead, right) = Ways(van.Yaw);
            float across = Vector2.Dot(at - van.At, right), along = Vector2.Dot(at - van.At, ahead), wide = van.HalfWide + berth;
            if (Math.Abs(across) >= wide || Math.Abs(along) >= van.HalfLong + berth) return at;
            if (side == 0) side = across < 0 ? -1 : 1;
            return at + right * (side * wide - across);
        }

        /// <summary>Seconds until it'd be on top of them, 0 if it is, and never (the biggest number there is) if it's going by.</summary>
        static float ComesIn(Oncoming van, Vector2 at, Vector2 walks)
        {
            var (ahead, right) = Ways(van.Yaw);
            float speed = Vector2.Dot(van.Going - walks, ahead), across = Math.Abs(Vector2.Dot(at - van.At, right)), along = Vector2.Dot(at - van.At, ahead);
            bool scary = van.Going.Length() > Scary;
            float reach = van.HalfWide + (scary ? Near : Shoulder);
            if (across >= reach) return float.MaxValue;
            float gap = Math.Abs(along) - van.HalfLong - Shoulder;
            if (gap <= 0) return 0;
            if (along * speed <= 0) return float.MaxValue;
            float when = gap / Math.Abs(speed);
            // They stand their ground until it's nearly on them. Whoever's driving could still turn, and any sooner they'd dive for a wobble.
            return when < (scary ? Startled + (van.HalfWide + Berth - across) / Leaps : Notices) ? when : float.MaxValue;
        }

        static (Vector2 ahead, Vector2 right) Ways(float yaw)
        {
            float turn = yaw * MathF.PI / 180;
            var ahead = new Vector2(MathF.Sin(turn), MathF.Cos(turn));
            return (ahead, new Vector2(ahead.Y, -ahead.X));
        }

        static Vector2 Toward(Vector2 from, Vector2 to, float most)
        {
            var way = to - from;
            float far = way.Length();
            return far <= most ? to : from + way / far * most;
        }
    }
}
