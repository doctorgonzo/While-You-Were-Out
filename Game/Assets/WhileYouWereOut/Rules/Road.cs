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
    /// It's a chain of squares, each with one block on every side, and each the same as the first. The road comes in from the west,
    /// goes clockwise around the first square, and crosses itself on the way out to the north. It bends east, and does the same around
    /// the next square, which is a little north and east of the last one. Every side of every square is a street of its own, with a name.
    /// There are as many squares as it takes for everybody who's moved in. The last one's road carries on north into the woods.
    ///
    /// On the map, X is east and Z is north, from where the first house's plot starts.
    /// </summary>
    public static partial class Road
    {
        public const float Plot = HouseLayout.LotSize + 2 * HouseLayout.Yard, Half = 4, Edge = 5.5f; // the last one's with the sidewalk
        public const int PerBlock = Business.Block / 2; // houses along one side of it

        /// <summary>Houses along one side of the road in each square, and the streets around one.</summary>
        public const int PerSquare = Business.Blocks * PerBlock, Sides = 4;

        /// <summary>How tight the bends are, in the middle of the road.</summary>
        public const float Bend = 6;

        /// <summary>How far it is from the middle of the road to the back fence, and to the lot itself.</summary>
        public const float Back = Edge + Plot, ToLot = Edge + HouseLayout.Yard;

        const float Block = PerBlock * Plot, Arc = Bend * MathF.PI / 2;
        const float CornerX = Block + Bend, CornerZ = -(Back + Block + Bend); // the far corner of the first square
        const float Walkway = 7.5f; // between two yards, into the middle

        /// <summary>
        /// How far each square is from the one before. Far enough north that the backs of their yards don't meet, and far enough east
        /// that the road between them runs past the new one's yards with room for trees.
        /// </summary>
        public const float SquareEast = 2 * Plot, SquareNorth = 200;

        /// <summary>Where the first square's road crosses itself, and the west side of town, on the map.</summary>
        public const float CrossingX = -35, TownWest = CrossingX - Back - 2;

        /// <summary>Where the way in from the west straightens out for town. Before that it's in Outskirts.cs.</summary>
        public const float JoinsAt = -66;

        const float NorthZ = Back + 2;

        /// <summary>More than anybody will ever need: 2,048 lots.</summary>
        public const int MostSquares = 64;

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

        // Four to a square, in the order the road goes.
        static readonly Leg[] Legs = MakeLegs();

        /// <summary>The middle of each bend, and which way the outside of it is. There's one after every leg but the last.</summary>
        static readonly (Vector2 at, int x, int z)[] AllBends = MakeBends();

        static readonly float[] BlockStarts = MakeBlockStarts();

        static Vector2 Offset(int square) => new Vector2(square * SquareEast, square * SquareNorth);

        /// <summary>Where a square's first plot starts, on the map. In the first square that's the middle of the map.</summary>
        public static Vector2 Start(int square) => Offset(square);

        static Leg[] MakeLegs()
        {
            float down = -CornerZ - 2 * Bend, across = CornerX - CrossingX - 2 * Bend, up = SquareNorth - CornerZ - 2 * Bend;
            var legs = new List<Leg>();
            float Next() => legs[^1].Ends + Arc;
            for (int square = 0; square < MostSquares; square++)
            {
                var o = Offset(square);
                if (square == 0) legs.Add(new Leg(JoinsAt, 0, 90, JoinsAt, Block - JoinsAt));
                else
                {
                    // In from the bend at the top of the road out of the last square.
                    float from = CrossingX + o.X - SquareEast + Bend;
                    legs.Add(new Leg(from, o.Y, 90, Next(), Block + o.X - from));
                }
                legs.Add(new Leg(CornerX + o.X, o.Y - Bend, 180, Next(), down));
                legs.Add(new Leg(CornerX - Bend + o.X, CornerZ + o.Y, 270, Next(), across));
                legs.Add(new Leg(CrossingX + o.X, CornerZ + Bend + o.Y, 0, Next(), square + 1 < MostSquares ? up : Forever));
            }
            return legs.ToArray();
        }

        static (Vector2, int, int)[] MakeBends()
        {
            var bends = new (Vector2, int, int)[Legs.Length - 1];
            for (int i = 0; i < bends.Length; i++)
            {
                // They all turn right, so the middle is to the right of where the leg ends.
                var outside = Legs[i].Way + Legs[i].Left;
                bends[i] = (Legs[i].At(Legs[i].Ends, -Bend), (int)outside.X, (int)outside.Y);
            }
            return bends;
        }

        static float[] MakeBlockStarts()
        {
            var starts = new float[MostSquares * Sides];
            for (int square = 0; square < MostSquares; square++)
            {
                var first = Legs[square * Sides];
                starts[square * Sides] = first.Starts + (Offset(square).X - first.From.X);
                starts[square * Sides + 1] = Legs[square * Sides + 1].Starts + Back - Bend;
                starts[square * Sides + 2] = Legs[square * Sides + 2].Starts + Back - Bend + Walkway;
                starts[square * Sides + 3] = Legs[square * Sides + 3].Starts + Back - Bend;
            }
            return starts;
        }

        /// <summary>How many squares there are, with this many houses along each side of the road.</summary>
        public static int SquaresFor(int perSide) => Math.Clamp((perSide + PerSquare - 1) / PerSquare, 1, MostSquares);

        /// <summary>Which street something is on: the side of which square, counted along the road. -1 is none.</summary>
        public static int StreetOfHouse(int house) => house < 0 ? -1 : house / PerBlock;

        /// <summary>The street that runs along a piece of the road. The road from one square to the next belongs to the next one's first.</summary>
        public static int StreetAt(float along) => LegAt(along);

        /// <summary>Whether a street runs east and west, rather than north and south.</summary>
        public static bool RunsEastWest(int street) => street % 2 == 0;

        /// <summary>Where the road crosses itself in a square, on the way in and on the way out.</summary>
        public static float CrossingIn(int square) => Legs[square * Sides].Starts + (CrossingX + Offset(square).X - Legs[square * Sides].From.X);

        public static float CrossingOut(int square) => Legs[square * Sides + 3].Starts + (Offset(square).Y - Legs[square * Sides + 3].From.Y);

        /// <summary>The spot on the map where a square's road crosses itself.</summary>
        public static Vector2 Crossing(int square) => new Vector2(CrossingX, 0) + Offset(square);

        /// <summary>The bends there are with this many houses along each side.</summary>
        public static IEnumerable<(Vector2 at, int x, int z, int street)> Bends(int perSide)
        {
            for (int i = 0; i < SquaresFor(perSide) * Sides - 1; i++) yield return (AllBends[i].at, AllBends[i].x, AllBends[i].z, i);
        }

        /// <summary>The furthest anybody can go to the south, which is the bottom of the first square.</summary>
        public const float SouthEnd = CornerZ - Back - 2;

        const float FirstEastEnd = CornerX + Back + 2;

        /// <summary>The first square's, which has a road behind it to the east, and a dead end to the south.</summary>
        const float BackEast = 158, BackSouth = -169;

        /// <summary>The furthest anybody can go to the east.</summary>
        public static float EastEnd(int perSide) => MathF.Max(BackEast, FirstEastEnd + (SquaresFor(perSide) - 1) * SquareEast);

        /// <summary>The furthest anybody can go to the north, where the road goes into the woods.</summary>
        public static float NorthEdge(int perSide) => At(NorthEnd(perSide), 0).Y;

        /// <summary>
        /// Where anybody can go: a rectangle for each square, with the road in from the last one, and then the ones west of town. They all
        /// touch. West, south, east and north.
        /// </summary>
        public static List<(float x0, float z0, float x1, float z1)> Areas(int perSide)
        {
            int squares = SquaresFor(perSide);
            var areas = new List<(float, float, float, float)>();
            for (int square = 0; square < squares; square++)
                areas.Add((TownWest + Math.Max(0, square - 1) * SquareEast, square == 0 ? BackSouth : SouthEnd + square * SquareNorth,
                    square == 0 ? BackEast : FirstEastEnd + square * SquareEast, square + 1 < squares ? SouthEnd + (square + 1) * SquareNorth : NorthEdge(perSide)));
            areas.AddRange(Outskirts);
            return areas;
        }

        /// <summary>The edges of all that together, and which way is out from each. There's none where two of them touch.</summary>
        public static List<(Vector2 from, Vector2 to, Vector2 outward)> Outline(int perSide)
        {
            var areas = Areas(perSide);
            var xs = new SortedSet<float>();
            var zs = new SortedSet<float>();
            foreach (var (x0, z0, x1, z1) in areas)
            {
                xs.UnionWith(new[] { x0, x1 });
                zs.UnionWith(new[] { z0, z1 });
            }
            var (x, z) = (new List<float>(xs), new List<float>(zs));
            // Between every two lines next to each other, either all of it's inside or none of it is.
            bool In(int i, int j) => i >= 0 && j >= 0 && i + 1 < x.Count && j + 1 < z.Count &&
                areas.Exists(a => (x[i] + x[i + 1]) / 2 is var ax && (z[j] + z[j + 1]) / 2 is var az && ax > a.x0 && ax < a.x1 && az > a.z0 && az < a.z1);
            var lines = new List<(Vector2, Vector2, Vector2)>();
            void Edges(int across, int on, Func<int, int, int> outward, Func<int, int, Vector2> at, Vector2 way)
            {
                for (int i = 0; i < across; i++)
                    for (int j = 0, from = 0; j < on; j++)
                    {
                        int side = outward(i, j);
                        if (j == 0 || outward(i, j - 1) != side) from = j;
                        if (side != 0 && (j + 1 == on || outward(i, j + 1) != side)) lines.Add((at(i, from), at(i, j + 1), way * side));
                    }
            }
            Edges(x.Count, z.Count - 1, (i, j) => (In(i - 1, j) ? 1 : 0) - (In(i, j) ? 1 : 0), (i, j) => new Vector2(x[i], z[j]), Vector2.UnitX);
            Edges(z.Count, x.Count - 1, (i, j) => (In(j, i - 1) ? 1 : 0) - (In(j, i) ? 1 : 0), (i, j) => new Vector2(x[j], z[i]), Vector2.UnitY);
            return lines;
        }

        /// <summary>Whether a spot on the map is somewhere anybody can go.</summary>
        public static bool IsInside(float x, float z, int perSide) =>
            Areas(perSide).Exists(a => x >= a.x0 && x <= a.x1 && z >= a.z0 && z <= a.z1);

        /// <summary>The inside of a square, behind everyone's yards, and where the ways in are. West, south, east and north.</summary>
        public static (float west, float south, float east, float north) Middle(int square)
        {
            var o = Offset(square);
            return (CrossingX + Back + o.X, CornerZ + Back + o.Y, CornerX - Back + o.X, -Back + o.Y);
        }

        /// <summary>Along the middle of a square, where the paths come in from the north and the south.</summary>
        public static (float north, float south) WaysIn(int square) => (-Walkway / 2 + Offset(square).X, CornerX - Back - Walkway / 2 + Offset(square).X);

        /// <summary>How far along the plot of a pair of houses starts. Houses are counted along one side, from the west.</summary>
        public static float PlotStart(int house) => BlockStarts[Math.Min(house / PerBlock, BlockStarts.Length - 1)] + house % PerBlock * Plot;

        /// <summary>Which pair of houses this is in front of, or -1 at a corner or between squares.</summary>
        public static int HouseAt(float along)
        {
            if (along < BlockStarts[0]) return -1;
            int block = BlockAt(along), house = (int)((along - BlockStarts[block]) / Plot);
            return house < PerBlock ? block * PerBlock + house : -1;
        }

        /// <summary>The last block that's started by there.</summary>
        static int BlockAt(float along)
        {
            int low = 0, high = BlockStarts.Length - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (BlockStarts[middle] <= along) low = middle;
                else high = middle - 1;
            }
            return low;
        }

        /// <summary>The nearest pair of houses, corner or not. At a corner that's the last one before it.</summary>
        public static int NearestHouse(float along)
        {
            if (!(along >= BlockStarts[0])) return 0;
            int house = HouseAt(along);
            return house >= 0 ? house : BlockAt(along) * PerBlock + PerBlock - 1;
        }

        /// <summary>The end of the last plot.</summary>
        public static float Length(int perSide) => PlotStart(perSide - 1) + Plot;

        /// <summary>As far along as anybody can go: out of the last square, into the woods.</summary>
        public static float NorthEnd(int perSide) => Math.Max(CrossingOut(SquaresFor(perSide) - 1) + NorthZ, Length(perSide) + 11);

        /// <summary>How far along somebody has to be before nobody sees them come or go.</summary>
        public const float OutOfSight = 36;

        static int LegAt(float along)
        {
            int low = 0, high = Legs.Length - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (Legs[middle].Starts <= along) low = middle;
                else high = middle - 1;
            }
            return low;
        }

        /// <summary>A spot on the map.</summary>
        public static Vector2 At(float along, float left)
        {
            if (SideAt(along) is { } side) return side.At(along, left);
            if (along < JoinsAt) return West.At(along, left);
            int i = LegAt(along);
            if (along <= Legs[i].Ends || i == AllBends.Length) return Legs[i].At(along, left);
            float turn = (along - Legs[i].Ends) / Bend;
            return AllBends[i].at + (Legs[i].Left * MathF.Cos(turn) + Legs[i].Way * MathF.Sin(turn)) * (Bend + left);
        }

        /// <summary>The way it's heading there. East is 90.</summary>
        public static float YawAt(float along)
        {
            if (SideAt(along) is { } side) return side.YawAt(along);
            if (along < JoinsAt) return West.YawAt(along);
            int i = LegAt(along);
            return Legs[i].Yaw + (along <= Legs[i].Ends || i == AllBends.Length ? 0 : (along - Legs[i].Ends) / Bend * 180 / MathF.PI);
        }

        /// <summary>How far somebody's turned on the map, if this is how far they'd be on a road that went straight east.</summary>
        public static float Turned(float along, float yaw) => (yaw + YawAt(along) - 90 + 720) % 360;

        /// <summary>
        /// How far along a spot on the map is, and how far to the left. Anywhere in somebody's plot, it's by their own piece of the road,
        /// even if there's another one behind them.
        /// </summary>
        public static (float along, float left) From(float x, float z) => From(x, z, out _);

        /// <summary>The legs that could be near a spot: those of the squares on either side of it.</summary>
        static (int first, int last) Near(float z)
        {
            int square = (int)MathF.Floor(z / SquareNorth);
            return (Math.Clamp(square - 1, 0, MostSquares - 1) * Sides, Math.Clamp(square + 1, 0, MostSquares - 1) * Sides + Sides - 1);
        }

        /// <summary>Part is the piece of the road it's on: the same number is the same piece.</summary>
        public static (float along, float left) From(float x, float z, out int part)
        {
            var p = new Vector2(x, z);
            var (first, last) = Near(z);
            for (int i = first; i <= last; i++)
            {
                var found = On(i, p);
                if (MathF.Abs(found.left) is > Edge and <= Back && found.along >= Legs[i].Starts && found.along <= Legs[i].Ends && HouseAt(found.along) >= 0)
                {
                    part = i;
                    return found;
                }
            }
            (float along, float left) best = default;
            float nearest = float.MaxValue;
            part = first;
            for (int j = first; j <= last + (last - first + 1); j++)
            {
                // The legs, then the bends after them.
                bool bend = j > last;
                int i = bend ? j - (last - first + 1) : j;
                if (bend)
                {
                    if (i >= AllBends.Length) continue;
                    var (at, outX, outZ) = AllBends[i];
                    if ((p.X - at.X) * outX < 0 || (p.Y - at.Y) * outZ < 0) continue;
                }
                var found = bend ? OnBend(i, p) : On(i, p);
                if (!bend && i == 0 && found.along < JoinsAt) continue;
                float far = bend ? MathF.Abs(found.left) : (p - Legs[i].At(Math.Clamp(found.along, Legs[i].Starts, Legs[i].Ends), 0)).Length();
                if (far >= nearest) continue;
                (best, nearest, part) = (found, far, bend ? Legs.Length + i : i);
            }
            // Anywhere on the main road or its sidewalks is on the main road, junction or not.
            if (nearest <= Edge || StorageLot.Contains(x, z)) return best;
            var west = West.From(p, nearest);
            if (west.far < nearest) (best, nearest, part) = ((west.along, west.left), west.far, FirstWest + West.PieceIndex(west.along));
            if (nearest <= Edge) return best;
            foreach (var side in SideRoads)
            {
                var (along, left, away) = side.From(p, nearest);
                if (away < nearest) (best, nearest, part) = ((along, left), away, -1 - side.Index);
            }
            return best;
        }

        static (float along, float left) On(int leg, Vector2 p)
        {
            var l = Legs[leg];
            return (l.Starts + Vector2.Dot(p - l.From, l.Way), Vector2.Dot(p - l.From, l.Left));
        }

        static (float along, float left) OnBend(int i, Vector2 p)
        {
            var out_ = p - AllBends[i].at;
            return (Legs[i].Ends + MathF.Atan2(Vector2.Dot(out_, Legs[i].Way), Vector2.Dot(out_, Legs[i].Left)) * Bend, out_.Length() - Bend);
        }

        /// <summary>The corner of a lot that the house on it is measured from, and how far it's turned. Even ones are on the left.</summary>
        public static (Vector2 at, float yaw) Lot(int lot)
        {
            float along = PlotStart(lot / 2), turned = YawAt(along) - 90;
            return lot % 2 == 0 ? (At(along + HouseLayout.Yard, ToLot), (turned + 360) % 360) : (At(along + Plot - HouseLayout.Yard, -ToLot), (turned + 180) % 360);
        }

        /// <summary>The lot whose yard this spot of the map is in, or -1.</summary>
        public static int LotAround(Vector2 at)
        {
            var (along, left) = From(at.X, at.Y);
            int house = MathF.Abs(left) < Edge || MathF.Abs(left) > Back ? -1 : HouseAt(along);
            return house < 0 ? -1 : house * 2 + (left > 0 ? 0 : 1);
        }

        /// <summary>A spot in a house, as it is on the map: InLot the other way round.</summary>
        public static Vector2 OutOfLot(int lot, float x, float z)
        {
            var (corner, yaw) = Lot(lot);
            float turn = yaw * MathF.PI / 180, sin = MathF.Sin(turn), cos = MathF.Cos(turn);
            return corner + new Vector2(x * cos + z * sin, -x * sin + z * cos);
        }

        /// <summary>On the road or its sidewalks, and not in anybody's yard, curve or no curve.</summary>
        public static bool IsOnRoad(int lot, float x, float z)
        {
            var at = OutOfLot(lot, x, z);
            return MathF.Abs(From(at.X, at.Y).left) <= Edge;
        }

        /// <summary>A spot on the map, as it's measured in a house.</summary>
        public static Vector2 InLot(int lot, float x, float z)
        {
            var (corner, yaw) = Lot(lot);
            float turn = yaw * MathF.PI / 180, sin = MathF.Sin(turn), cos = MathF.Cos(turn);
            var p = new Vector2(x, z) - corner;
            return new Vector2(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos);
        }

        /// <summary>The parts of it in town that are straight, between the bends and either side of where it crosses itself.</summary>
        public static IEnumerable<(float from, float to)> Straights(int perSide, float past)
        {
            int squares = SquaresFor(perSide);
            for (int square = 0; square < squares; square++)
            {
                int leg = square * Sides;
                yield return (Legs[leg].Starts, CrossingIn(square) - Bend);
                yield return (CrossingIn(square) + Bend, Legs[leg].Ends);
                yield return (Legs[leg + 1].Starts, Legs[leg + 1].Ends);
                yield return (Legs[leg + 2].Starts, Legs[leg + 2].Ends);
                yield return (Legs[leg + 3].Starts, CrossingOut(square) - Bend);
                yield return (CrossingOut(square) + Bend, square + 1 < squares ? Legs[leg + 3].Ends : NorthEnd(perSide) + past);
            }
        }

        /// <summary>
        /// What each street's called. Every side of every square has its own, so no two that meet have the same one. There are enough
        /// for ten squares, and then they come round again, further out.
        /// </summary>
        public static string NameOf(int street)
        {
            if (street < 0) return Names[0];
            string name = Names[street % Names.Length];
            int round = street / Names.Length;
            return round == 0 ? name : $"{name} {Further[(round - 1) % Further.Length]}";
        }

        static readonly string[] Further = { "North", "East", "Heights", "Park", "Commons", "Row" };

        static readonly string[] Names =
        {
            "Larceny Lane", "Tripwire Terrace", "Five Finger Drive", "Fence Post Road",
            "Burglary Boulevard", "Stakeout Street", "Getaway Court", "Crowbar Crescent",
            "Alibi Avenue", "Deadbolt Drive", "Lookout Lane", "Swag Street",
            "Ski Mask Way", "Tiptoe Trail", "Loot Loop", "Heist Hill",
            "Pawnshop Parkway", "Cash Box Court", "Spare Key Street", "Peephole Place",
            "Safecracker Street", "Vault Avenue", "Moonlight Lane", "Ransack Row",
            "Booby Trap Bend", "Casing Court", "Silent Alarm Street", "Rap Sheet Road",
            "Stash Street", "Bolt Cutter Bend", "Night Owl Road", "Grab Bag Grove",
            "Welcome Mat Way", "Fingerprint Fork", "Back Window Boulevard", "Getaway Van Way",
            "Doormat Drive", "Hot Goods Way", "Pickpocket Place", "Jimmy Lane",
        };
    }
}
