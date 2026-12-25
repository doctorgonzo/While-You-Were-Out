using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What time it is on the server's clock, a little while ago. What the server says turns up unevenly, so anything that moves is drawn from
    /// a moment back, between two things it's already said, in place of a guess at what comes next.
    /// </summary>
    public sealed class ServerClock
    {
        const double Least = 0.1, Most = 0.7, Spare = 0.04, Hurries = 0.08, TooFar = 1.5; // seconds behind, and then how much faster or slower it runs to get there

        double _offset, _wait = 0.2, _last, _said, _now;
        bool _heard, _runs;

        /// <summary>What to draw.</summary>
        public double Now => _now;

        /// <summary>Something's turned up that the server said at this time by its own clock. here is the time by ours.</summary>
        public void Hear(double said, double here)
        {
            if (_heard && said < _said - 5) _heard = _runs = false; // the server's started again
            if (_heard && said <= _said) return; // nothing's moved since the last one
            double took = here - said;
            // The quickest one there's been is the best guess, and it's let go of slowly, in case the two clocks don't keep time.
            _offset = !_heard ? took : Math.Min(took, _offset + 0.002 * (here - _last));
            // As far back as the last gap was long, and quicker to fall back than to catch up.
            double needs = _heard ? Math.Min(Most, Math.Max(Least, said - _said + (took - _offset) + Spare)) : _wait;
            _wait = needs > _wait ? needs : _wait + (needs - _wait) * 0.03;
            (_said, _last, _heard) = (said, here, true);
        }

        /// <summary>Moves it on, once a frame.</summary>
        public void Run(double here, float dt)
        {
            if (!_heard) return;
            double to = here - _offset - _wait;
            if (!_runs || Math.Abs(to - _now) > TooFar) (_now, _runs) = (to, true);
            else
            {
                double off = to - (_now + dt);
                _now += dt + Math.Max(-Hurries * dt, Math.Min(Hurries * dt, off));
            }
        }
    }

    /// <summary>The last few places the server's had something, and where that puts it at any time in between.</summary>
    public sealed class Playback
    {
        const int Keeps = 10;
        const double Guesses = 0.35; // seconds past the last one that it keeps on going for

        struct Spot
        {
            public double Time;
            public Vector2 At;
            public float Yaw, Speed;
        }

        readonly List<Spot> _spots = new List<Spot>();

        public void Hear(double time, Vector2 at, float yaw, float speed)
        {
            if (_spots.Count > 0 && time < _spots[_spots.Count - 1].Time - 5) _spots.Clear(); // the server's started again
            if (_spots.Count > 0 && time <= _spots[_spots.Count - 1].Time) return;
            if (_spots.Count == Keeps) _spots.RemoveAt(0);
            _spots.Add(new Spot { Time = time, At = at, Yaw = yaw, Speed = speed });
        }

        /// <summary>Whether that's since the first anybody said of it. Before then, all there is to go by is its timetable.</summary>
        public bool Reaches(double time) => _spots.Count > 0 && time >= _spots[0].Time;

        /// <summary>Where it was then. False if nobody's ever said.</summary>
        public bool At(double time, out Vector2 at, out float yaw, out float speed)
        {
            (at, yaw, speed) = (Vector2.Zero, 0, 0);
            if (_spots.Count == 0) return false;
            int next = _spots.FindIndex(s => s.Time > time);
            var one = _spots[next < 0 ? _spots.Count - 1 : Math.Max(0, next - 1)];
            (at, yaw, speed) = (one.At, one.Yaw, one.Speed);
            if (next == 0) return true;
            if (next < 0)
            {
                float turn = yaw * MathF.PI / 180;
                at += new Vector2(MathF.Sin(turn), MathF.Cos(turn)) * (speed * (float)Math.Min(time - one.Time, Guesses));
                return true;
            }
            var then = _spots[next];
            float k = (float)((time - one.Time) / (then.Time - one.Time));
            at = Vector2.Lerp(one.At, then.At, k);
            speed += (then.Speed - speed) * k;
            float far = (then.Yaw - yaw) % 360;
            yaw += (far > 180 ? far - 360 : far < -180 ? far + 360 : far) * k;
            return true;
        }
    }

    /// <summary>
    /// The server only talks about what's near you, and the rest goes by its timetable, which has it somewhere a little different. This takes
    /// it over from one to the other without anybody noticing.
    /// </summary>
    public sealed class Handover
    {
        const float Eases = 1; // how much of what's left it makes up each second
        const float TooFar = 9; // meters, and then it's just put there

        Vector2 _off, _drawn, _step;
        bool _told, _any;

        /// <summary>Where to draw it. at is where it ought to be, and told is whether that came from the server.</summary>
        public Vector2 Over(Vector2 at, bool told, float dt)
        {
            if (_any && told != _told) _off = _drawn + _step - at;
            _off = _off.Length() > TooFar ? Vector2.Zero : _off * MathF.Exp(-Eases * dt);
            _step = _any && Vector2.Distance(at + _off, _drawn) < 1 ? at + _off - _drawn : Vector2.Zero;
            (_drawn, _told, _any) = (at + _off, told, true);
            return _drawn;
        }
    }
}
