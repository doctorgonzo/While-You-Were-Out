using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// A walk somebody takes, worked out all at once before they set off. Anyone who knows when they left knows where they
    /// are now, so nothing has to be sent. X is measured from the west end of the street, and Y is how far north of the middle of the road.
    /// </summary>
    public sealed class Route
    {
        public readonly struct Moment
        {
            public readonly Vector2 At;
            public readonly float Yaw, Speed;
            public readonly string Doing;
            public Moment(Vector2 at, float yaw, float speed, string doing) => (At, Yaw, Speed, Doing) = (at, yaw, speed, doing);
        }

        readonly List<(float from, float to, Vector2 a, Vector2 b, float yaw, float speed, string doing)> _parts = new List<(float, float, Vector2, Vector2, float, float, string)>();
        Vector2 _at;
        float _yaw;

        public float Lasts { get; private set; }

        public Route(Vector2 from) => _at = from;

        public Route Go(Vector2 to, float speed)
        {
            float far = Vector2.Distance(_at, to);
            if (far < 0.01f) return this;
            _yaw = YawOf(to - _at);
            _parts.Add((Lasts, Lasts + far / speed, _at, to, _yaw, speed, null));
            Lasts += far / speed;
            _at = to;
            return this;
        }

        public Route Stay(float seconds, float yaw, string doing = null)
        {
            _parts.Add((Lasts, Lasts + seconds, _at, _at, _yaw = yaw, 0, doing));
            Lasts += seconds;
            return this;
        }

        /// <summary>Where they are this long after setting off.</summary>
        public Moment At(float time)
        {
            foreach (var p in _parts)
                if (time < p.to) return new Moment(Vector2.Lerp(p.a, p.b, Math.Max(0, time - p.from) / (p.to - p.from)), p.yaw, p.speed, p.doing);
            return new Moment(_at, _yaw, 0, null);
        }

        public static float YawOf(Vector2 way) => MathF.Atan2(way.X, way.Y) * 180 / MathF.PI;
    }

    /// <summary>Luck that comes out the same for everyone. Next to each other, two seeds have nothing to do with one another.</summary>
    struct Luck
    {
        ulong _at;
        public Luck(long seed, ulong kind) => _at = (ulong)seed * 0xD1342543DE82EF95 ^ kind * 0x9E3779B97F4A7C15;

        public double Next()
        {
            _at += 0x9E3779B97F4A7C15;
            ulong z = _at;
            z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9;
            z = (z ^ z >> 27) * 0x94D049BB133111EB;
            return ((z ^ z >> 31) >> 11) / (double)(1UL << 53);
        }

        public float Next(float from, float to) => from + (to - from) * (float)Next();
        public int Next(int below) => (int)(Next() * below);
    }
}
