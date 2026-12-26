using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// A cop walking somebody from the car to their cell, or from the cell to the front door. It's all worked out before they set off, the way
    /// the ride is, so every game has them in the same place, and nothing can hold them up. (docs/plan-seamless.md, step 4)
    /// </summary>
    public sealed class JailWalk
    {
        /// <summary>With a hand on their arm, and once the cop's on their own.</summary>
        public const float Speed = 3, Strolls = 1.6f;

        /// <summary>Seconds it takes the cop to come and get somebody who's being let go.</summary>
        public const float Comes = 3;

        /// <summary>Seconds left to do in the cell, at least, for somebody whose time ran down on the way.</summary>
        public const float AtLeast = 5;

        /// <summary>Somebody else who was in the same car waits this long, so they aren't all in the same spot.</summary>
        public const float Apart = 1.5f;

        const float Lead = 1.2f, StepsAside = 2.5f, Starts = 0.6f, Lingers = 1; // meters, meters, and seconds
        const float ComesFrom = 6, FromGate = 0.9f, DoorsAhead = 1.6f, DoorsBehind = 0.9f; // meters

        readonly Path _theirs, _cops, _back;
        readonly float _gate, _speedsUp, _lingers; // how far along the cop's way they wait for the gate, seconds to get going, and seconds till the cop turns back
        readonly List<(int gate, float cops, float theirs)> _gates = new List<(int, float, float)>();
        readonly List<(int gate, float back)> _gatesBack = new List<(int, float)>();

        public bool IsOut { get; }

        /// <summary>Seconds till they're there.</summary>
        public float Takes { get; }

        /// <summary>Seconds till the cop's out of sight too.</summary>
        public float Over { get; }

        public float Meters => _theirs.Long;

        /// <summary>Beside the car, on the side by the jail, once a ride's over.</summary>
        public static Vector2 FromCar(JailRide ride)
        {
            var (at, yaw, _) = ride.At(ride.Takes);
            float turned = yaw * MathF.PI / 180;
            return at + new Vector2(MathF.Cos(turned), -MathF.Sin(turned)) * 1.7f; // cars keep right, and so's the jail
        }

        /// <param name="from">Where they are: by the car, wherever they were caught, or in the cell.</param>
        public JailWalk(Vector2 from, int cell, int spot, bool isOut)
        {
            IsOut = isOut;
            var gate = Jail.CellGate(cell);
            Vector2 to = isOut ? Jail.WayOut : Jail.InCell(cell, spot), aside = isOut ? Jail.WayOut + new Vector2(1.7f, 1.5f) : gate + (cell == Jail.Solitary ? new Vector2(1.6f, -1.6f) : (Jail.OutsideCell(cell) - gate) * 0.9f + new Vector2(0, 1.6f));
            _theirs = Path.Between(from, to, true);
            // The same way as them, a little ahead, and out of their way at the end of it. Any other way there, and they'd walk through each other.
            _cops = _theirs.Until(Math.Max(0, isOut ? _theirs.Long - StepsAside : _theirs.Nearest(gate) - StepsAside), aside);
            // It's a long way, so they go off to the staff room, which nobody can see into the corner of.
            _back = Path.Between(_cops.On(_cops.Long), Jail.Building.Middle + new Vector2(41, -27), false);
            _gate = isOut ? Math.Min(_cops.Long, _cops.Nearest(gate) + FromGate) : 0;
            _speedsUp = Math.Min(Starts, _theirs.Long / Speed);
            Takes = (isOut ? Comes : 0) + _theirs.Long / Speed + _speedsUp;
            _lingers = Math.Max(Lingers, (_cops.Long - _theirs.Long - Lead) / Speed + 0.1f); // however far around that is
            Over = Takes + _lingers + _back.Long / Strolls;
            foreach (var (number, far) in _theirs.Gates()) _gates.Add((number, _cops.Nearest(Jail.Building.GateSpot(number)), far));
            foreach (var (number, far) in _back.Gates()) _gatesBack.Add((number, far));
        }

        float Far(float seconds)
        {
            float t = Math.Clamp(seconds - (IsOut ? Comes : 0), 0, Takes), all = Takes - (IsOut ? Comes : 0);
            if (_speedsUp <= 0 || t >= all) return _theirs.Long;
            if (t < _speedsUp) return Speed * t * t / (2 * _speedsUp);
            if (t > all - _speedsUp) return _theirs.Long - Speed * (all - t) * (all - t) / (2 * _speedsUp);
            return Speed * (t - _speedsUp / 2);
        }

        // Once they're there, the cop goes on to where they stand aside.
        float CopFar(float seconds) => Math.Min(_cops.Long, Math.Max(_gate, Far(seconds) + Lead + Speed * Math.Max(0, seconds - Takes)));

        /// <summary>Where they are this long after setting off, and which way that's heading.</summary>
        public (Vector2 at, float yaw) At(float seconds)
        {
            float far = Far(seconds);
            return (_theirs.On(far), _theirs.YawAt(far));
        }

        /// <summary>Where the cop is.</summary>
        public (Vector2 at, float yaw) CopAt(float seconds)
        {
            if (IsOut && seconds < Comes)
            {
                // Up to the gate, and it opens.
                float left = Math.Min(ComesFrom * (1 - Math.Clamp(seconds / (Comes - 0.6f), 0, 1)), _cops.Long - _gate);
                return (_cops.On(_gate + left), (_cops.YawAt(_gate + left) + 180) % 360);
            }
            float gone = (seconds - Takes - _lingers) * Strolls;
            if (gone > 0) return (_back.On(gone), _back.YawAt(gone));
            float far = CopFar(seconds);
            return (_cops.On(far), _cops.YawAt(far));
        }

        /// <summary>Whether they've got this gate open. It's only for them: it's as shut as ever for anybody else.</summary>
        public bool Opens(int gate, float seconds)
        {
            float gone = (seconds - Takes - _lingers) * Strolls;
            if (gone > 0)
            {
                foreach (var (number, back) in _gatesBack) if (number == gate && gone > back - DoorsAhead && gone < back + DoorsBehind) return true;
                return false;
            }
            if (IsOut && seconds < Comes - 0.6f || seconds < 0) return false;
            foreach (var (number, cops, theirs) in _gates) if (number == gate && (CopFar(seconds) > cops - DoorsAhead || Far(seconds) > theirs - DoorsAhead) && Far(seconds) < theirs + DoorsBehind) return true;
            return false;
        }

        /// <summary>A way through the jail, with its corners rounded off.</summary>
        sealed class Path
        {
            const float Apiece = 0.25f, Rounds = 0.5f; // meters

            readonly List<Vector2> _at = new List<Vector2>();
            readonly List<float> _far = new List<float>();

            public float Long => _far[_far.Count - 1];

            /// <param name="exactly">Right to that spot, and not only as near it as there's room to stand.</param>
            public static Path Between(Vector2 from, Vector2 to, bool exactly)
            {
                var by = new List<Vector2>();
                Jail.Building.Way(from, to, by);
                by.Insert(0, from);
                if (exactly) by.Add(to);
                var rough = new Path(by);
                var points = new List<Vector2>();
                int pieces = Math.Max(1, (int)MathF.Ceiling(rough.Long / Apiece));
                for (int i = 0; i <= pieces; i++)
                {
                    // The middle of what's around it. Less and less is, toward either end, so it still begins and ends where it should.
                    float far = rough.Long * i / pieces, around = Math.Min(Rounds, Math.Min(far, rough.Long - far));
                    var sum = Vector2.Zero;
                    for (int s = -4; s <= 4; s++) sum += rough.On(far + around * s / 4);
                    points.Add(sum / 9);
                }
                return new Path(points);
            }

            /// <summary>This way as far as that, and then off to somewhere else.</summary>
            public Path Until(float far, Vector2 to)
            {
                var points = new List<Vector2>();
                for (int i = 0; i < _at.Count && _far[i] < far; i++) points.Add(_at[i]);
                points.AddRange(Between(On(far), to, false)._at);
                return new Path(points);
            }

            Path(List<Vector2> points)
            {
                foreach (var at in points)
                {
                    if (_at.Count > 0 && Vector2.Distance(_at[_at.Count - 1], at) < 0.001f) continue;
                    _far.Add(_at.Count == 0 ? 0 : Long + Vector2.Distance(_at[_at.Count - 1], at));
                    _at.Add(at);
                }
            }

            public Vector2 On(float far)
            {
                int i = _far.BinarySearch(far);
                if (i >= 0) return _at[i];
                i = ~i;
                if (i <= 0) return _at[0];
                if (i >= _at.Count) return _at[_at.Count - 1];
                return Vector2.Lerp(_at[i - 1], _at[i], (far - _far[i - 1]) / (_far[i] - _far[i - 1]));
            }

            public float YawAt(float far)
            {
                const float around = 0.4f;
                far = Math.Clamp(far, 0, Long);
                var way = On(far + around) - On(far - around);
                return way.Length() < 0.001f ? 0 : (Route.YawOf(way) + 360) % 360;
            }

            public float Nearest(Vector2 to)
            {
                int best = 0;
                for (int i = 1; i < _at.Count; i++) if (Vector2.DistanceSquared(_at[i], to) < Vector2.DistanceSquared(_at[best], to)) best = i;
                return _far[best];
            }

            /// <summary>Every gate that's across it, and how far along.</summary>
            public List<(int gate, float far)> Gates()
            {
                var gates = new List<(int, float)>();
                for (int i = 0, last = -1; i < _at.Count; i++)
                {
                    int gate = Jail.Building.GateAt(_at[i]);
                    if (gate >= 0 && gate != last) gates.Add((gate, Nearest(Jail.Building.GateSpot(gate))));
                    last = gate;
                }
                return gates;
            }
        }
    }
}
