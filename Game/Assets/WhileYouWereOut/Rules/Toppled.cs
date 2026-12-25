using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// A cone or a sign on the street, standing until a van goes through it. Then it's on its side, and skids off out of the way. It's only
    /// for looks, so each game knocks over its own.
    /// </summary>
    public sealed class Toppled
    {
        const float Hits = 0.4f, Aside = 2.5f, Drags = 9, Fastest = 14, FallsIn = 0.35f, Between = 0.35f, Breaks = 6.5f; // meters a second, and seconds

        Vector2 _going;
        float _quiet;

        /// <summary>Where it is on the map, and which way it fell.</summary>
        public Vector2 At { get; private set; }
        public Vector2 Way { get; private set; }

        /// <summary>From 0, standing, to 1, on its side.</summary>
        public float Down { get; private set; }
        public bool IsHit { get; private set; }

        /// <summary>It was hit hard enough to break something made of wood, and not only tip it over. (Issue 113)</summary>
        public bool IsBroken { get; private set; }

        public Toppled(Vector2 at) => At = at;

        /// <summary>Moves it on. True if it just got hit hard enough to hear. size is how far it sticks out from its middle, along is from there to one end, for something long, and reach is how far it lies in front of its middle once it's down, so all of it stops short of a wall.</summary>
        public bool Step(IReadOnlyList<Oncoming> vans, Func<Vector2, Vector2, bool> isBlocked, float size, float dt, Vector2 along = default, float reach = 0)
        {
            _quiet -= dt;
            bool heard = false;
            foreach (var van in vans)
            {
                float speed = van.Going.Length();
                if (speed < Hits) continue;
                var out_ = Sidestep.Out(At, van, size) - At;
                // Once it's over, only its middle counts, or it'd never get out from under.
                for (int end = -1; end <= 1 && !IsHit && out_ == Vector2.Zero && along != Vector2.Zero; end += 2)
                    out_ = Sidestep.Out(At + along * end, van, size) - (At + along * end);
                if (out_ == Vector2.Zero) continue;
                // Along with the van, a little faster than it's going, and off to the nearer side.
                _going = van.Going * 1.15f + Vector2.Normalize(out_) * Aside;
                if (_going.Length() > Fastest) _going *= Math.Max(Fastest, speed * 1.15f) / _going.Length();
                if (!IsHit) (IsHit, Way, IsBroken) = (true, Vector2.Normalize(_going), speed >= Breaks);
                if (_quiet > 0) continue;
                (heard, _quiet) = (true, Between);
            }
            if (!IsHit) return false;
            Down = Math.Min(1, Down + dt / FallsIn);
            float going = _going.Length();
            if (going <= 0) return heard;
            var next = At + _going * dt;
            if (IsStopped(next, _going / going, isBlocked, along, reach)) _going = Vector2.Zero;
            else
            {
                At = next;
                _going *= Math.Max(0, going - Drags * dt) / going;
            }
            return heard;
        }

        /// <summary>Something long falls flat on its front or its back, whichever way it slides, and either end can be what runs into something.</summary>
        bool IsStopped(Vector2 next, Vector2 way, Func<Vector2, Vector2, bool> isBlocked, Vector2 along, float reach)
        {
            if (along == Vector2.Zero) return isBlocked(At, next + way * reach);
            var front = Vector2.Normalize(new Vector2(-along.Y, along.X));
            if (Vector2.Dot(front, way) < 0) front = -front;
            for (int end = -1; end <= 1; end++)
                if (isBlocked(At + along * end, next + along * end + front * reach)) return true;
            return false;
        }
    }
}
