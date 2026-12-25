using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>The courts in the middle of every other square, each with one ball. (Issue 80)</summary>
    public static class Court
    {
        /// <summary>The pavement, and how far in from its ends the boards hang.</summary>
        public const float Long = 20, Deep = 11, PoleIn = 0.4f;

        /// <summary>The hoop goes by its board, and the pole's this far behind that.</summary>
        public const float PoleBehind = 0.3f;

        /// <summary>How far from the middle somebody can take the ball, and how far it can get by itself.</summary>
        public const float Wide = Long / 2 + 6, Far = Deep / 2 + 5;

        /// <summary>The top of the pavement and the grass around it, and the middle of the ball above whatever it's on.</summary>
        public const float Pavement = -0.02f, Grass = -0.03f, Radius = 0.12f;

        public const float RimHigh = Grass + 2.4f, RimWide = 0.23f, RimOut = 0.27f; // the ring's own middle, and how far it is from the board

        public static bool Has(int square) => square >= 0 && square < Road.MostSquares && square % 2 == 0;

        /// <summary>The middle of one, on the map.</summary>
        public static Vector2 Middle(int square)
        {
            var (west, south, east, north) = Road.Middle(square);
            return new Vector2((west + east) / 2, (north + south) / 2 + 9);
        }

        /// <summary>From the middle of a court to the middle of one of its rings. Side is -1 for the west, and 1 for the east.</summary>
        public static Vector3 Rim(int side) => new Vector3(side * (Long / 2 - PoleIn - RimOut), RimHigh, 0);

        /// <summary>Where the ball waits when nobody's touched it.</summary>
        public static readonly Vector3 Waits = new Vector3(2.5f, Pavement + Radius, 1.5f);

        public static bool IsOnPavement(double x, double z) => Math.Abs(x) < Long / 2 && Math.Abs(z) < Deep / 2;
        public static bool Reaches(Vector2 fromMiddle) => Math.Abs(fromMiddle.X) < Wide && Math.Abs(fromMiddle.Y) < Far;

        public const float Slowest = 3, Fastest = 11, Arc = 52, Charges = 1.1f; // meters a second, degrees up from level, and seconds to the hardest there is

        /// <summary>
        /// A shot from somebody looking this way, by how long they've held it, from 0 to 1: where the ball leaves their hands, and which way
        /// it goes. It always goes up in an arc, unless they're looking at the ground, and then it's a bounce pass. Pitch is down.
        /// </summary>
        public static (Vector3 from, Vector3 way) Shot(Vector3 eyes, float yaw, float pitch, float held)
        {
            const float turn = MathF.PI / 180;
            float up = pitch > 20 ? -pitch * turn : (Arc + Math.Clamp(-pitch, 0, 40) * 0.2f) * turn, speed = Slowest + (Fastest - Slowest) * Math.Clamp(held, 0, 1);
            var ahead = new Vector3(MathF.Sin(yaw * turn), 0, MathF.Cos(yaw * turn));
            return (Rounded(eyes + ahead * 0.35f + Vector3.UnitY * (pitch > 20 ? -0.2f : 0.3f)), Rounded((ahead * MathF.Cos(up) + Vector3.UnitY * MathF.Sin(up)) * speed));
        }

        /// <summary>To the millimeter, so it's the same number for everybody once it's been sent.</summary>
        public static Vector3 Rounded(Vector3 v) => new Vector3(MathF.Round(v.X, 3), MathF.Round(v.Y, 3), MathF.Round(v.Z, 3));
    }

    public enum BallHits { Pavement, Grass, Rim, Board, Pole, Basket }

    /// <summary>
    /// A ball from when it's let go of until it lies still, from the middle of the court. It only depends on how it was thrown: the steps are
    /// always the same length, and it's all in doubles with nothing fancier than a square root, so it bounces the same in every game and on the server.
    /// </summary>
    public sealed class BallFlight
    {
        const double Step = 1 / 240.0, Gravity = 9.81, Radius = Court.Radius, Still = 0.04, StuckAfter = 15;
        const double RimBounces = 0.5, BoardBounces = 0.65, PavementBounces = 0.78, GrassBounces = 0.4, Ring = 0.01;

        double _x, _y, _z, _vx, _vy, _vz;
        int _steps;

        /// <summary>What it's hit so far, how hard in meters a second, and when.</summary>
        public readonly List<(BallHits what, float hard, float at)> Hits = new List<(BallHits, float, float)>();

        public bool IsStill { get; private set; }
        public bool WentIn { get; private set; }
        public float Time => (float)(_steps * Step);
        public Vector3 At => new Vector3((float)_x, (float)_y, (float)_z);
        public Vector3 Way => new Vector3((float)_vx, (float)_vy, (float)_vz);

        public BallFlight(Vector3 from, Vector3 way)
        {
            (_x, _y, _z, _vx, _vy, _vz) = (from.X, from.Y, from.Z, way.X, way.Y, way.Z);
            IsStill = way == Vector3.Zero && from.Y <= Court.Pavement + Court.Radius + 0.02f;
        }

        /// <summary>On to where it is this many seconds after it was thrown.</summary>
        public void RunTo(float seconds)
        {
            while (!IsStill && (_steps + 1) * Step <= seconds) Move();
        }

        void Move()
        {
            _steps++;
            _vy -= Gravity * Step;
            double was = _y;
            _x += _vx * Step;
            _y += _vy * Step;
            _z += _vz * Step;
            for (int side = -1; side <= 1; side += 2) Hoop(side, was);
            // As far as it goes.
            if (Math.Abs(_x) > Court.Wide && _x * _vx > 0) _vx *= -0.3;
            if (Math.Abs(_z) > Court.Far && _z * _vz > 0) _vz *= -0.3;
            if (_steps * Step > StuckAfter && _y > 1) _vx = _x > 0 ? -1 : 1; // sitting on top of something
            Ground();
        }

        void Ground()
        {
            bool paved = Court.IsOnPavement(_x, _z);
            double floor = (paved ? Court.Pavement : Court.Grass) + Radius;
            if (_y > floor) return;
            _y = floor;
            if (_vy < -0.6)
            {
                Hit(paved ? BallHits.Pavement : BallHits.Grass, -_vy);
                _vy *= paved ? -PavementBounces : -GrassBounces;
                double keeps = paved ? 0.96 : 0.75;
                _vx *= keeps;
                _vz *= keeps;
                return;
            }
            _vy = 0;
            double speed = Math.Sqrt(_vx * _vx + _vz * _vz), slower = speed - (paved ? 0.4 : 3) * Step;
            if (slower < Still) (_vx, _vz, IsStill) = (0, 0, true);
            else (_vx, _vz) = (_vx * slower / speed, _vz * slower / speed);
        }

        void Hoop(int side, double was)
        {
            const double pole = Court.Long / 2 - Court.PoleIn;
            if (_x * side < pole - 1.2) return;
            // The ring: whichever bit of it is nearest.
            double x = _x - side * (pole - Court.RimOut), up = _y - Court.RimHigh, across = Math.Sqrt(x * x + _z * _z);
            if (was >= Court.RimHigh && up < 0 && across < Court.RimWide)
            {
                WentIn = true;
                Hit(BallHits.Basket, -_vy);
                (_vx, _vy, _vz) = (_vx * 0.3, _vy * 0.6, _vz * 0.3); // the net
            }
            if (across > 1e-6)
            {
                double k = 1 - Court.RimWide / across;
                Bounce(x * k, up, _z * k, Radius + Ring, RimBounces, BallHits.Rim);
            }
            // The board, the pole behind it, and its foot.
            Box(side * pole, Court.Grass + 2.6, 0.02, 0.4, 0.55, BoardBounces, BallHits.Board);
            if (_y < Court.Grass + 3) Bounce(_x - side * (pole + Court.PoleBehind), 0, _z, Radius + 0.06, RimBounces, BallHits.Pole);
            Box(side * (pole + Court.PoleBehind), Court.Grass + 0.05, 0.18, 0.05, 0.18, RimBounces, BallHits.Pole); // round, and near enough
        }

        void Box(double x, double y, double halfX, double halfY, double halfZ, double bounces, BallHits what)
        {
            double Off(double at, double half) => at > half ? at - half : at < -half ? at + half : 0;
            Bounce(Off(_x - x, halfX), Off(_y - y, halfY), Off(_z, halfZ), Radius, bounces, what);
        }

        /// <summary>Off something this way from the nearest part of it, if that's closer than reach.</summary>
        void Bounce(double x, double y, double z, double reach, double bounces, BallHits what)
        {
            double far = Math.Sqrt(x * x + y * y + z * z);
            if (far >= reach || far < 1e-9) return;
            (x, y, z) = (x / far, y / far, z / far);
            _x += x * (reach - far);
            _y += y * (reach - far);
            _z += z * (reach - far);
            double into = _vx * x + _vy * y + _vz * z;
            if (into >= 0) return;
            _vx -= (1 + bounces) * into * x;
            _vy -= (1 + bounces) * into * y;
            _vz -= (1 + bounces) * into * z;
            if (into < -0.4) Hit(what, -into);
        }

        void Hit(BallHits what, double hard) => Hits.Add((what, (float)hard, Time));
    }
}
