using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Where a house stands: its lot's own corner, and which way it's turned. The rules only know about spots in the house, and everything
    /// that's drawn or walked into is somewhere in the world, so this goes from one to the other. One that's never been set is a house in
    /// the middle of the world, like the one on a tape, and changes nothing. (docs/plan-seamless.md, step 3a)
    /// </summary>
    public readonly struct HouseFrame
    {
        public readonly Vector3 At;
        public readonly float Yaw;
        readonly float _sin, _less; // the sine, and one less than the cosine, so that a frame nobody's set isn't turned

        public HouseFrame(Vector3 at, float yaw)
        {
            // Most houses are square with the world, and those come out exact.
            float square = MathF.Round(yaw / 90) * 90;
            if (MathF.Abs(yaw - square) < 0.001f) yaw = square;
            (At, Yaw) = (at, Turned(yaw));
            int quarter = Yaw % 90 == 0 ? (int)(Yaw / 90) : -1;
            double turn = Yaw * Math.PI / 180;
            _sin = quarter switch { 0 or 2 => 0, 1 => 1, 3 => -1, _ => (float)Math.Sin(turn) };
            _less = quarter switch { 0 => 0, 1 or 3 => -1, 2 => -2, _ => (float)(Math.Cos(turn) - 1) };
        }

        static float Turned(float yaw) => (yaw %= 360) < 0 ? yaw + 360 : yaw;

        /// <summary>A spot in the house, in the world.</summary>
        public Vector3 World(Vector3 spot) => At + WorldWay(spot);

        /// <summary>A spot in the world, in the house.</summary>
        public Vector3 House(Vector3 spot) => HouseWay(spot - At);

        /// <summary>Which way something in the house points, in the world.</summary>
        public Vector3 WorldWay(Vector3 way) => new Vector3(way.X * (1 + _less) + way.Z * _sin, way.Y, way.Z * (1 + _less) - way.X * _sin);

        /// <summary>Which way something in the world points, in the house.</summary>
        public Vector3 HouseWay(Vector3 way) => new Vector3(way.X * (1 + _less) - way.Z * _sin, way.Y, way.Z * (1 + _less) + way.X * _sin);

        public float WorldYaw(float yaw) => Turned(yaw + Yaw);

        public float HouseYaw(float yaw) => Turned(yaw - Yaw);

        /// <summary>Half the size of the smallest box in the house that's sure to hold one this size in the world.</summary>
        public Vector3 HouseBox(Vector3 half)
        {
            float cos = MathF.Abs(1 + _less), sin = MathF.Abs(_sin);
            return new Vector3(half.X * cos + half.Z * sin, half.Y, half.X * sin + half.Z * cos);
        }

        /// <summary>Somebody or something in the house, put where that is in the world.</summary>
        public EntityState World(EntityState state)
        {
            (state.Position, state.Yaw) = (World(state.Position), WorldYaw(state.Yaw));
            return state;
        }
    }
}
