using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The roads that turn off the main one. They're measured the same way, along and left, but each has a range of numbers to itself a long way
    /// below zero, so a spot's still two numbers and nothing on the main road ever moves. Taking one along from another is only a distance on
    /// the same road: ShortWay knows the rest. (docs/plan-map.md)
    /// </summary>
    public static partial class Road
    {
        /// <summary>One straight or curved piece. Bends is 1 to the right, -1 to the left, and 0 straight on.</summary>
        public readonly struct Piece
        {
            public readonly Vector2 From;
            public readonly float Yaw, Starts, Length, Radius; // starts is measured from the start of its own road
            public readonly int Bends;
            readonly Vector2 _low, _high; // the corners of a box with all of it in

            public Piece(Vector2 from, float yaw, float starts, float length, float radius = 0, int bends = 0)
            {
                (From, Yaw, Starts, Length, Radius, Bends) = (from, yaw, starts, length, radius, bends);
                (_low, _high) = (from, from);
                for (int i = 0; i <= 16; i++)
                {
                    var at = At(starts + length * i / 16, 0);
                    (_low, _high) = (Vector2.Min(_low, at), Vector2.Max(_high, at));
                }
                var spare = new Vector2(1); // a curve bulges a little between those
                (_low, _high) = (_low - spare, _high + spare);
            }

            /// <summary>It's at least this far off, squared, and working that out is a lot quicker than how far it is.</summary>
            public float AtLeast(Vector2 p) => Vector2.DistanceSquared(p, Vector2.Clamp(p, _low, _high));

            public float Ends => Starts + Length;

            /// <summary>The middle of the circle it's part of.</summary>
            public Vector2 Middle => From - LeftOf(Yaw) * (Radius * Bends);

            public float YawAt(float on) => Yaw + (Bends == 0 ? 0 : Bends * (on - Starts) / Radius * 180 / MathF.PI);

            public Vector2 At(float on, float left) => Bends == 0 ? From + WayOf(Yaw) * (on - Starts) + LeftOf(Yaw) * left : Middle + LeftOf(YawAt(on)) * (Bends * Radius + left);

            /// <summary>How far on and how far left a spot is, or null if it's not beside this piece.</summary>
            public (float on, float left)? Beside(Vector2 p)
            {
                if (Bends == 0)
                {
                    float on = Vector2.Dot(p - From, WayOf(Yaw));
                    return on < -0.001f || on > Length + 0.001f ? ((float, float)?)null : (Starts + on, Vector2.Dot(p - From, LeftOf(Yaw)));
                }
                var out_ = (p - Middle) * Bends;
                float turn = MathF.Atan2(Vector2.Dot(out_, WayOf(Yaw)), Vector2.Dot(out_, LeftOf(Yaw))) * Bends;
                if (turn < -0.0001f || turn > Length / Radius + 0.0001f) return null;
                return (Starts + turn * Radius, (out_.Length() - Radius) * Bends);
            }
        }

        static Vector2 WayOf(float yaw) => new Vector2(MathF.Sin(yaw * MathF.PI / 180), MathF.Cos(yaw * MathF.PI / 180));
        static Vector2 LeftOf(float yaw) => new Vector2(-MathF.Cos(yaw * MathF.PI / 180), MathF.Sin(yaw * MathF.PI / 180));

        public sealed class Side
        {
            public string Name;
            public int Index;
            public float Length, Half = Road.Half, Edge = Road.Edge; // to the curb, and with the sidewalk
            public List<Piece> Pieces = new List<Piece>();

            /// <summary>It stops at a place to turn around.</summary>
            public bool IsDeadEnd;

            /// <summary>Where the numbers start, if that's not up to its index.</summary>
            internal float? First;

            public float Starts => First ?? FirstSide - Index * Apart;
            public float Ends => Starts + Length;

            internal Piece PieceAt(float on)
            {
                foreach (var piece in Pieces) if (on <= piece.Ends) return piece;
                return Pieces[^1];
            }

            /// <summary>Which piece that's on.</summary>
            internal int PieceIndex(float along) => Pieces.IndexOf(PieceAt(along - Starts));

            internal Vector2 At(float along, float left)
            {
                float on = along - Starts;
                if (on >= 0 && on <= Length) return PieceAt(on).At(on, left);
                // Straight on, off either end.
                var last = on < 0 ? Pieces[0] : Pieces[^1];
                float end = on < 0 ? 0 : Length, yaw = last.YawAt(end);
                return last.At(end, left) + WayOf(yaw) * (on - end);
            }

            internal float YawAt(float along)
            {
                float on = Math.Clamp(along - Starts, 0, Length);
                return (PieceAt(on).YawAt(on) + 720) % 360;
            }

            /// <summary>On its tarmac, or this much over the curb.</summary>
            public bool IsOn(Vector2 at, float over) => From(at) is var (along, _, far) && far < Half + over && along >= Starts && along <= Ends;

            /// <summary>Whether it's paved there, or within this much of it. The round bit at a dead end counts.</summary>
            public bool Covers(Vector2 at, float gap)
            {
                var (along, _, far) = From(at);
                return far < Edge + gap && along > Starts - gap && along < Ends + gap || IsDeadEnd && Vector2.Distance(at, At(Ends, 0)) < Turnaround + Road.Edge - Road.Half + gap;
            }

            Vector2? _end;

            /// <summary>
            /// And how far from the middle of the road that is, off the end or not. With nothing nearer than within, that's as far as there is.
            /// </summary>
            internal (float along, float left, float far) From(Vector2 p, float within = float.MaxValue)
            {
                (float, float, float) best = (0, 0, float.MaxValue);
                float nearest = within;
                foreach (var piece in Pieces)
                    if (piece.AtLeast(p) < nearest * nearest && piece.Beside(p) is { } found && MathF.Abs(found.left) < nearest)
                        (best, nearest) = ((Starts + found.on, found.left, MathF.Abs(found.left)), MathF.Abs(found.left));
                for (int i = 0; i < 2; i++)
                {
                    float end = i * Length;
                    if (Vector2.DistanceSquared(p, i == 0 ? Pieces[0].From : _end ??= At(Ends, 0)) >= nearest * nearest) continue;
                    float yaw = YawAt(Starts + end);
                    var off = p - At(Starts + end, 0);
                    float on = Vector2.Dot(off, WayOf(yaw));
                    if (end == 0 ? on > 0 : on < 0) continue;
                    if (off.Length() < nearest) (best, nearest) = ((Starts + end + on, Vector2.Dot(off, LeftOf(yaw)), off.Length()), off.Length());
                }
                return best;
            }
        }

        /// <summary>Two spots, on two roads or the same one, that you can turn from one onto the other at. Across is how far that is to drive.</summary>
        public readonly struct Junction
        {
            public readonly float A, B, Across;

            public Junction(float a, float b)
            {
                (A, B, Across) = (a, b, Vector2.Distance(At(a, 0), At(b, 0)));
                if (Across < 0.05f) Across = 0;
            }
        }

        const float FirstSide = -20000, Apart = 1000, Off = 300;

        /// <summary>Squares there are however few people have moved in. (docs/plan-map.md, step 2)</summary>
        public const int Always = 2;

        /// <summary>How big the round bit at the end of a dead end is, from its middle to the curb.</summary>
        public const float Turnaround = 9;

        /// <summary>Every side road there is, in the order they're numbered. New ones only ever go on the end.</summary>
        public static IReadOnlyList<Side> SideRoads => Town.Sides;

        /// <summary>Where they meet the main road, or one another, and where it crosses itself west of town. B's always on the later one. Where it crosses itself in the squares is in CrossingIn and CrossingOut.</summary>
        public static IReadOnlyList<Junction> Junctions => Town.Junctions;

        /// <summary>Apart from the rest, so the main road's always there before these are measured from it.</summary>
        static class Town
        {
            public static readonly Side West = MakeWest();
            public static readonly List<Side> Sides = MakeSides();
            public static readonly List<Junction> Junctions = MakeJunctions();
        }

        /// <summary>Draws one, a piece at a time.</summary>
        sealed class Pen
        {
            readonly Side _side;
            Vector2 _at;
            float _yaw;

            public Pen(Side side, float x, float z, float yaw) => (_side, _at, _yaw) = (side, new Vector2(x, z), yaw);

            void Add(Piece piece)
            {
                _side.Pieces.Add(piece);
                (_at, _yaw, _side.Length) = (piece.At(piece.Ends, 0), (piece.YawAt(piece.Ends) + 720) % 360, piece.Ends);
            }

            public Pen Go(float meters)
            {
                Add(new Piece(_at, _yaw, _side.Length, meters));
                return this;
            }

            /// <summary>Straight on until it's level with there.</summary>
            public Pen ToX(float x) => Go(MathF.Abs(x - _at.X));

            public Pen ToZ(float z) => Go(MathF.Abs(z - _at.Y));

            /// <summary>Right, or left if it's less than none.</summary>
            public Pen Turn(float degrees, float radius)
            {
                Add(new Piece(_at, _yaw, _side.Length, MathF.Abs(degrees) * MathF.PI / 180 * radius, radius, Math.Sign(degrees)));
                return this;
            }

            /// <summary>This far over to the right by the time it's gone this far, facing the same way again.</summary>
            public Pen Over(float right, float forward)
            {
                float turn = 2 * MathF.Atan(MathF.Abs(right) / forward), radius = forward / 2 / MathF.Sin(turn), degrees = turn * 180 / MathF.PI * Math.Sign(right);
                return Turn(degrees, radius).Turn(-degrees, radius);
            }
        }

        static List<Side> MakeSides()
        {
            var sides = new List<Side>();
            Pen New(string name, float x, float z, float yaw, bool deadEnd, float half, float edge)
            {
                var side = new Side { Name = name, Index = sides.Count, IsDeadEnd = deadEnd, Half = half, Edge = edge };
                sides.Add(side);
                return new Pen(side, x, z, yaw);
            }
            // Straight on where the main road turns south, behind the houses, and back in where it turns west.
            New("Back Door Drive", CornerX - Bend, 0, 90, false, Half, Edge).ToX(123).Turn(90, 15).Go(5).Over(-8, 40).Over(8, 40).ToZ(CornerZ + 15).Turn(90, 15).ToX(CornerX - Bend);
            // Through the park, one lane wide.
            New("Shortcut Alley", WaysIn(0).north, 0, 180, false, 2.5f, 2.5f).ToZ(-58).Turn(-90, 20).ToX(WaysIn(0).south - 20).Turn(90, 20).ToZ(CornerZ);
            New("Wrong Turn", CrossingX, CornerZ + Bend, 180, true, Half, Edge).Go(Bend + 18.5f).Turn(90, 14).Go(4);
            // Off the way out of the first square, so it's only there once there's a second.
            New("Gas Can Court", CrossingX, 36, 90, true, Half, Edge).Go(15).Over(-4.4f, 30).Go(49);
            // On north from the bend behind the houses, and into the corner of the second square.
            New("Long Way Home", CornerX + SquareEast, -15, 0, false, Half, Edge).ToZ(-8).Over(9, 36).Over(-9, 36).ToZ(CornerZ + SquareNorth + Bend);
            AddOutskirts(sides, New);
            return sides;
        }

        static List<Junction> MakeJunctions()
        {
            Side back = SideRoads[0], alley = SideRoads[1], wrong = SideRoads[2], gas = SideRoads[3], home = SideRoads[4];
            // Where a bend in the main road has another road going straight on, there's a way in from both sides of the bend.
            var all = new List<Junction>
            {
                new Junction(Legs[0].Ends, back.Starts), new Junction(Legs[1].Starts, back.Starts + 2 * Bend),
                new Junction(Legs[2].Starts, back.Ends), new Junction(Legs[1].Ends, back.Ends - 2 * Bend),
                new Junction(WaysIn(0).north, alley.Starts), new Junction(Legs[2].Starts + (CornerX - Bend - WaysIn(0).south), alley.Ends),
                new Junction(Legs[3].Starts, wrong.Starts), new Junction(Legs[2].Ends, wrong.Starts + 2 * Bend),
                new Junction(CrossingOut(0) + 36, gas.Starts),
                // Off the end of the first curve in the road behind the houses, and a way in from the start of it.
                new Junction(back.Starts + back.Pieces[1].Ends, home.Starts), new Junction(back.Starts + back.Pieces[1].Starts + 15 * MathF.PI / 6, home.Starts + 10),
                new Junction(Legs[Sides + 1].Ends, home.Ends), new Junction(Legs[Sides + 2].Starts, home.Ends - 2 * Bend),
            };
            AddOutskirts(all);
            return all;
        }

        /// <summary>The side road this is on, or null on the main one.</summary>
        public static Side SideAt(float along)
        {
            if (along > FirstSide + Apart - Off) return null;
            int index = (int)MathF.Ceiling((FirstSide - Off - along) / Apart);
            return index >= 0 && index < SideRoads.Count ? SideRoads[index] : null;
        }

        public static bool IsMain(float along) => SideAt(along) == null;

        /// <summary>From the middle of the road to the curb, and to the far side of the sidewalk.</summary>
        public static float HalfAt(float along) => SideAt(along)?.Half ?? Half;

        public static float EdgeAt(float along) => SideAt(along)?.Edge ?? Edge;

        /// <summary>What the road's called there.</summary>
        public static string NameAt(float along) => SideAt(along)?.Name ?? (along < JoinsAt ? WestName(along) : NameOf(StreetAt(along)));

        /// <summary>Side roads there are with this many houses along each side of the main one.</summary>
        public static IEnumerable<Side> SidesFor(int perSide)
        {
            foreach (var side in SideRoads) if (side.Index < 3 || SquaresFor(perSide) > 1) yield return side; // the first square's
        }

        /// <summary>On the tarmac, or this much over the curb. The round bit at a dead end counts.</summary>
        public static bool IsTarmac(Vector2 at, float over = 0)
        {
            var (along, left) = From(at.X, at.Y);
            var side = SideAt(along);
            if (MathF.Abs(left) < (side?.Half ?? Half) + over && (side == null || !side.IsDeadEnd || along < side.Ends)) return true;
            // Where one turns off, the main road's sidewalk stops for it.
            if (side == null && MathF.Abs(left) < Edge + 1)
                foreach (var other in SideRoads)
                    if (other.IsOn(at, over)) return true;
            return side is { IsDeadEnd: true } && Vector2.Distance(at, side.At(side.Ends, 0)) < Turnaround + over;
        }

        /// <summary>
        /// Where you'd be this much further on, and which way along the road you'd be going then: 1 or -1. Off the end of a side road it's onto
        /// whatever that joins. Null past a dead end, or out of town to the west.
        /// </summary>
        public static (float along, int way)? Step(float along, int way, float meters)
        {
            for (int turns = 0; turns < 8; turns++)
            {
                if (!(SideAt(along) is { } side))
                {
                    float to = along + way * meters;
                    return to < WestEnd ? ((float, int)?)null : (to, way);
                }
                float left = way > 0 ? side.Ends - along : along - side.Starts;
                if (meters <= left) return (along + way * meters, way);
                if (way > 0 && side.IsDeadEnd) return null;
                meters -= Math.Max(0, left);
                float end = way > 0 ? side.Ends : side.Starts, on = end;
                foreach (var junction in Junctions) if (junction.B == end) on = junction.A;
                // The way that's less of a turn.
                int next = Vector2.Dot(WayOf(YawAt(end)) * way, WayOf(YawAt(on))) < -0.01f ? -1 : 1;
                (along, way) = (on, next);
            }
            return null;
        }
    }
}
