using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Which way the street goes. It's measured like a straight one: how far along it something is, and how far to the left of the
    /// middle. That's how the server, the police and everyone else keep track of things. This is where the bends are, and it's the
    /// only place that knows.
    ///
    /// It comes in from the west past the storage lot, goes clockwise around a square with one block on each side, and crosses itself
    /// on the way out to the north. Once the four blocks are full, it carries on north.
    ///
    /// On the map, X is east and Z is north, from where the first house's plot starts.
    /// </summary>
    public static class Road
    {
        public const float Plot = HouseLayout.LotSize + 2 * HouseLayout.Yard, Half = 4, Edge = 5.5f; // the last one's with the sidewalk
        public const int PerBlock = Business.Block / 2; // houses along one side of it

        /// <summary>How tight the bends are, in the middle of the road.</summary>
        public const float Bend = 6;

        /// <summary>How far it is from the middle of the road to the back fence, and to the lot itself.</summary>
        public const float Back = Edge + Plot, ToLot = Edge + HouseLayout.Yard;

        const float Block = PerBlock * Plot, Arc = Bend * MathF.PI / 2;
        const float CornerX = Block + Bend, CornerZ = -(Back + Block + Bend); // the far corner of the square
        const float Walkway = 7.5f; // between two yards, into the middle

        /// <summary>Where it crosses itself, and as far as anybody can go to the west and the north. The woods start there.</summary>
        public const float CrossingX = -35, WestEnd = CrossingX - Back - 2;
        const float NorthZ = Back + 2, MoreFrom = Back + 2.5f; // any more houses start past the storage lot

        readonly struct Leg
        {
            public readonly Vector2 From, Way, Left;
            public readonly float Starts, Ends, Yaw; // the first two are how far along the street

            public Leg(float x, float z, float yaw, float starts, float length)
            {
                (From, Yaw, Starts, Ends) = (new Vector2(x, z), yaw, starts, starts + length);
                float turn = yaw * MathF.PI / 180;
                Way = new Vector2(MathF.Round(MathF.Sin(turn)), MathF.Round(MathF.Cos(turn)));
                Left = new Vector2(-Way.Y, Way.X);
            }

            public Vector2 At(float along, float left) => From + Way * (along - Starts) + Left * left;
        }

        const float Forever = 100000;

        // The first one's measured from its east end, and starts long before that.
        static readonly Leg[] Legs = MakeLegs();
        static readonly float[] BlockStarts =
        {
            0, Legs[1].Starts + Back - Bend, Legs[2].Starts + Back - Bend + Walkway, Legs[3].Starts + Back - Bend,
        };

        static Leg[] MakeLegs()
        {
            float down = -CornerZ - 2 * Bend, across = CornerX - CrossingX - 2 * Bend;
            float one = Block + Arc, two = one + down + Arc, three = two + across + Arc;
            return new[]
            {
                new Leg(-Forever, 0, 90, -Forever, Forever + Block),
                new Leg(CornerX, -Bend, 180, one, down),
                new Leg(CornerX - Bend, CornerZ, 270, two, across),
                new Leg(CrossingX, CornerZ + Bend, 0, three, Forever),
            };
        }

        /// <summary>Where it crosses itself, on the way in and on the way out.</summary>
        public const float CrossingIn = CrossingX;
        public static float CrossingOut => Legs[3].Starts - Legs[3].From.Y;

        /// <summary>The middles of the three bends, and which way the outside of each one is.</summary>
        public static readonly (Vector2 at, int x, int z)[] Bends =
        {
            (new Vector2(Block, -Bend), 1, 1), (new Vector2(Block, CornerZ + Bend), 1, -1), (new Vector2(CrossingX + Bend, CornerZ + Bend), -1, -1),
        };

        /// <summary>The furthest anybody can go to the east and the south.</summary>
        public const float EastEnd = CornerX + Back + 2, SouthEnd = CornerZ - Back - 2;

        /// <summary>The inside of the square, behind everyone's yards, and where the ways in are.</summary>
        public const float SquareWest = CrossingX + Back, SquareEast = CornerX - Back, SquareNorth = -Back, SquareSouth = CornerZ + Back;
        public const float NorthWayIn = -Walkway / 2, SouthWayIn = SquareEast - Walkway / 2;

        /// <summary>How far along the plot of a pair of houses starts. Houses are counted along one side, from the west.</summary>
        public static float PlotStart(int house)
        {
            int block = house / PerBlock;
            return block < BlockStarts.Length ? BlockStarts[block] + house % PerBlock * Plot
                : CrossingOut + MoreFrom + (house - BlockStarts.Length * PerBlock) * Plot;
        }

        /// <summary>Which pair of houses this is in front of, or -1 at a corner.</summary>
        public static int HouseAt(float along)
        {
            for (int block = BlockStarts.Length; block >= 0; block--)
            {
                int first = block * PerBlock;
                float into = along - PlotStart(first);
                if (into < 0) continue;
                int house = (int)(into / Plot);
                return block == BlockStarts.Length || house < PerBlock ? first + house : -1;
            }
            return -1;
        }

        /// <summary>The nearest pair of houses, corner or not.</summary>
        public static int NearestHouse(float along)
        {
            while (along > 0 && HouseAt(along) < 0) along -= Plot / 2;
            return Math.Max(0, HouseAt(along));
        }

        /// <summary>The end of the last plot.</summary>
        public static float Length(int perSide) => PlotStart(perSide - 1) + Plot;

        /// <summary>As far along as anybody can go.</summary>
        public static float NorthEnd(int perSide) => Math.Max(CrossingOut + NorthZ, Length(perSide) + 11);

        /// <summary>How far along somebody has to be before nobody sees them come or go.</summary>
        public const float OutOfSight = 36;

        static int LegAt(float along)
        {
            int leg = Legs.Length - 1;
            while (leg > 0 && along < Legs[leg].Starts) leg--;
            return leg;
        }

        /// <summary>A spot on the map.</summary>
        public static Vector2 At(float along, float left)
        {
            int i = LegAt(along);
            if (along <= Legs[i].Ends) return Legs[i].At(along, left);
            float turn = (along - Legs[i].Ends) / Bend;
            return Bends[i].at + (Legs[i].Left * MathF.Cos(turn) + Legs[i].Way * MathF.Sin(turn)) * (Bend + left);
        }

        /// <summary>The way it's heading there. East is 90.</summary>
        public static float YawAt(float along)
        {
            int i = LegAt(along);
            return Legs[i].Yaw + (along <= Legs[i].Ends ? 0 : (along - Legs[i].Ends) / Bend * 180 / MathF.PI);
        }

        /// <summary>How far somebody's turned on the map, if this is how far they'd be on a road that went straight east.</summary>
        public static float Turned(float along, float yaw) => (yaw + YawAt(along) - 90 + 720) % 360;

        /// <summary>
        /// How far along a spot on the map is, and how far to the left. Anywhere in somebody's plot, it's by their own piece of the road,
        /// even if there's another one behind them.
        /// </summary>
        public static (float along, float left) From(float x, float z) => From(x, z, out _);

        /// <summary>Part is the piece of the road it's on: the same number is the same piece.</summary>
        public static (float along, float left) From(float x, float z, out int part)
        {
            var p = new Vector2(x, z);
            for (int i = 0; i < Legs.Length; i++)
            {
                var found = On(i, p);
                if (MathF.Abs(found.left) is > Edge and <= Back && found.along >= Legs[i].Starts && found.along <= Legs[i].Ends && HouseAt(found.along) >= 0 &&
                    HouseAt(found.along) < BlockStarts.Length * PerBlock)
                {
                    part = i;
                    return found;
                }
            }
            (float along, float left) best = default;
            float nearest = float.MaxValue;
            part = 0;
            for (int i = 0; i < Legs.Length + Bends.Length; i++)
            {
                if (i >= Legs.Length)
                {
                    var bend = Bends[i - Legs.Length];
                    if ((p.X - bend.at.X) * bend.x < 0 || (p.Y - bend.at.Y) * bend.z < 0) continue;
                }
                var found = On(i, p);
                float far = i < Legs.Length ? (p - Legs[i].At(Math.Clamp(found.along, Legs[i].Starts, Legs[i].Ends), 0)).Length() : MathF.Abs(found.left);
                if (far >= nearest) continue;
                (best, nearest, part) = (found, far, i);
            }
            return best;
        }

        static (float along, float left) On(int part, Vector2 p)
        {
            if (part < Legs.Length)
            {
                var leg = Legs[part];
                return (leg.Starts + Vector2.Dot(p - leg.From, leg.Way), Vector2.Dot(p - leg.From, leg.Left));
            }
            int i = part - Legs.Length;
            var out_ = p - Bends[i].at;
            return (Legs[i].Ends + MathF.Atan2(Vector2.Dot(out_, Legs[i].Way), Vector2.Dot(out_, Legs[i].Left)) * Bend, out_.Length() - Bend);
        }

        /// <summary>The corner of a lot that the house on it is measured from, and how far it's turned. Even ones are on the left.</summary>
        public static (Vector2 at, float yaw) Lot(int lot)
        {
            float along = PlotStart(lot / 2), turned = YawAt(along) - 90;
            return lot % 2 == 0 ? (At(along + HouseLayout.Yard, ToLot), (turned + 360) % 360) : (At(along + Plot - HouseLayout.Yard, -ToLot), (turned + 180) % 360);
        }

        /// <summary>A spot on the map, as it's measured in a house.</summary>
        public static Vector2 InLot(int lot, float x, float z)
        {
            var (corner, yaw) = Lot(lot);
            float turn = yaw * MathF.PI / 180, sin = MathF.Sin(turn), cos = MathF.Cos(turn);
            var p = new Vector2(x, z) - corner;
            return new Vector2(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos);
        }

        /// <summary>The parts of it that are straight, between the bends and either side of the crossing.</summary>
        public static IEnumerable<(float from, float to)> Straights(int perSide, float past)
        {
            yield return (WestEnd - past, CrossingIn - Bend);
            yield return (CrossingIn + Bend, Legs[0].Ends);
            yield return (Legs[1].Starts, Legs[1].Ends);
            yield return (Legs[2].Starts, Legs[2].Ends);
            yield return (Legs[3].Starts, CrossingOut - Bend);
            yield return (CrossingOut + Bend, NorthEnd(perSide) + past);
        }
    }
}
