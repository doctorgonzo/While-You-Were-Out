using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// A drone finding its own way back: straight there if nothing's in between, and otherwise up, across, and down. It never goes through
    /// anything. If whoever it belongs to is under a roof, it lands at the nearest open spot, and if it can't get back at all, it gives up.
    /// </summary>
    public sealed class FlyHome
    {
        const float Speed = 10, Cruise = 8, Highest = 40, Close = 0.4f, Over = 0.15f;
        const float GivesUpAfter = 15;

        /// <summary>How far something its size gets from one spot toward another before it hits something. All the way, if nothing's there.</summary>
        readonly Func<Vector3, Vector3, float> _room;
        float _time, _height = Cruise;
        Vector3? _land, _around;
        Vector3 _for;

        public bool Done { get; private set; }

        /// <summary>It never made it.</summary>
        public bool GaveUp { get; private set; }

        public FlyHome(Func<Vector3, Vector3, float> room) => _room = room;

        bool IsClear(Vector3 from, Vector3 to) => _room(from, to) >= Vector3.Distance(from, to) - 0.02f;
        static float Flat(Vector3 v) => new Vector2(v.X, v.Z).Length();

        /// <summary>Where it's got to. home is just over their head.</summary>
        public Vector3 Step(Vector3 at, Vector3 home, float dt)
        {
            if (Done || GaveUp) return at;
            if ((_time += dt) > GivesUpAfter)
            {
                GaveUp = true;
                return at;
            }
            float left = Speed * dt;
            if (Vector3.Distance(at, home) < Close) return Finish(at);
            if (IsClear(at, home)) return Vector3.Distance(at, home) <= left ? Finish(home) : Toward(at, home, left);

            var land = Landing(home);
            var over = new Vector3(land.X, at.Y, land.Z);
            if (Flat(over - at) < Over)
            {
                if (at.Y - land.Y < Close) return Finish(at);
                float down = _room(at, land);
                return down < 0.03f ? Finish(at) : Toward(at, land, Math.Min(left, down)); // a van, or somebody's head
            }
            if (_around is { } gap)
            {
                // Out from under something first.
                if (Flat(gap - at) < 0.05f || _room(at, gap) < 0.03f) _around = null;
                else return Toward(at, gap, Math.Min(left, _room(at, gap)));
            }
            if (at.Y < _height - 0.05f)
            {
                var top = new Vector3(at.X, _height, at.Z);
                float up = _room(at, top);
                if (up > 0.03f) return Toward(at, top, Math.Min(left, up));
                _around = WayOut(at);
                if (_around == null) GaveUp = true;
                return at;
            }
            float ahead = _room(at, over);
            if (ahead > 0.03f) return Toward(at, over, Math.Min(left, ahead));
            if (_height < Highest) _height = at.Y + 1; // over the top of it
            else GaveUp = true;
            return at;
        }

        Vector3 Finish(Vector3 at)
        {
            Done = true;
            return at;
        }

        /// <summary>Over them, if the sky is, or the nearest place where it is.</summary>
        Vector3 Landing(Vector3 home)
        {
            if (_land is { } known && Vector3.Distance(_for, home) < 1) return known;
            _for = home;
            _land = home;
            foreach (var spot in Around(home, 12))
                if (IsClear(new Vector3(spot.X, Highest, spot.Z), spot))
                {
                    _land = spot;
                    break;
                }
            return _land.Value;
        }

        /// <summary>The nearest spot it can get to on the level that has open sky over it.</summary>
        Vector3? WayOut(Vector3 at)
        {
            foreach (var spot in Around(at, 8))
                if (spot != at && IsClear(at, spot) && IsClear(spot, new Vector3(spot.X, Highest, spot.Z))) return spot;
            return null;
        }

        static IEnumerable<Vector3> Around(Vector3 middle, float far)
        {
            yield return middle;
            for (float r = 1; r <= far; r++)
                for (int i = 0; i < 12; i++) yield return middle + new Vector3(MathF.Sin(i * MathF.PI / 6), 0, MathF.Cos(i * MathF.PI / 6)) * r;
        }

        static Vector3 Toward(Vector3 from, Vector3 to, float most)
        {
            var way = to - from;
            float far = way.Length();
            return far <= most ? to : from + way / far * most;
        }
    }
}
