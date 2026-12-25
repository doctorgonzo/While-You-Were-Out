using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    public enum FenceStyle { Wood, Chain, Picket, Hedge, Gate }

    /// <summary>What the outside walls are covered in.</summary>
    public enum WallStyle { Siding, Brick, Plain }

    /// <summary>One tile's length of fence, on a grid line in the yard.</summary>
    public readonly struct Fence
    {
        public readonly Edge Line;
        public readonly FenceStyle Style;

        public Fence(Edge line, FenceStyle style = FenceStyle.Wood)
        {
            Line = line;
            Style = style;
        }

        /// <summary>A gate swings out of anyone's way. Everything else has to be gone around, or hopped over if it's low enough.</summary>
        public bool IsGate => Style == FenceStyle.Gate;

        /// <summary>How high it stops people. A picket is a bit taller than this, so a good jump just clears it.</summary>
        public float Height => Style switch { FenceStyle.Chain => 1.4f, FenceStyle.Picket => 0.7f, FenceStyle.Hedge => 1.5f, _ => 1.25f };
        public float Thickness => Style == FenceStyle.Hedge ? 0.6f : 0.1f;

        /// <summary>Whether anybody on foot can get to the other side right here.</summary>
        public bool LetsThrough => IsGate || Height < 0.8f;

        public bool BlocksView => Style == FenceStyle.Wood || Style == FenceStyle.Hedge;

        /// <summary>
        /// What a gate should look like: the fence it's in line with, or else one it meets at a corner. Side by side gates match,
        /// and one that's all alone is wood. (Issue 101)
        /// </summary>
        public static FenceStyle GateLike(IReadOnlyList<Fence> fences, Edge gate)
        {
            FenceStyle? At(int x, int z, bool alongX)
            {
                foreach (var f in fences)
                    if (f.Line.X == x && f.Line.Z == z && f.Line.AlongX == alongX) return f.Style;
                return null;
            }
            int stepX = gate.AlongX ? 1 : 0, stepZ = 1 - stepX, first = 0, last = 0;
            while (At(gate.X + (first - 1) * stepX, gate.Z + (first - 1) * stepZ, gate.AlongX) == FenceStyle.Gate) first--;
            while (At(gate.X + (last + 1) * stepX, gate.Z + (last + 1) * stepZ, gate.AlongX) == FenceStyle.Gate) last++;
            foreach (int next in new[] { first - 1, last + 1 })
                if (At(gate.X + next * stepX, gate.Z + next * stepZ, gate.AlongX) is { } inLine) return inLine;
            foreach (int end in new[] { first, last + 1 })
            {
                int x = gate.X + end * stepX, z = gate.Z + end * stepZ;
                foreach (int back in new[] { 0, 1 })
                    if (At(x - back * stepZ, z - back * stepX, !gate.AlongX) is { } corner && corner != FenceStyle.Gate) return corner;
            }
            return FenceStyle.Wood;
        }

        /// <summary>Whether going straight from one spot in the yard to another crosses this.</summary>
        public bool IsBetween(Vector2 a, Vector2 b)
        {
            float line = Line.AlongX ? Line.Z : Line.X, start = Line.AlongX ? Line.X : Line.Z;
            float from = (Line.AlongX ? a.Y : a.X) - line, to = (Line.AlongX ? b.Y : b.X) - line;
            if (from < 0 == to < 0) return false;
            float along = Line.AlongX ? a.X + (b.X - a.X) * from / (from - to) : a.Y + (b.Y - a.Y) * from / (from - to);
            return along >= start && along <= start + 1;
        }

        /// <summary>
        /// Whether there's a fence nobody can get over between two spots on the map that are near each other. The houses are asked for by lot.
        /// </summary>
        public static bool IsInTheWay(Vector2 a, Vector2 b, Func<int, HouseLayout> houses)
        {
            int one = Road.LotAround(a), other = Road.LotAround(b);
            return Crosses(one) || other != one && Crosses(other);

            bool Crosses(int lot)
            {
                if (lot < 0 || houses(lot) is not { } house) return false;
                Vector2 p = Road.InLot(lot, a.X, a.Y), q = Road.InLot(lot, b.X, b.Y);
                foreach (var fence in house.Fences)
                    if (!fence.LetsThrough && fence.IsBetween(p, q)) return true;
                return false;
            }
        }

        /// <summary>How far off the ground somebody is who's running over a picket fence, for a game to draw. The way they're going is the yard's own.</summary>
        public static float HopAt(HouseLayout house, Vector2 at, Vector2 way)
        {
            const float Reach = 0.8f;
            if (way.LengthSquared() < 1e-6f) return 0;
            way = Vector2.Normalize(way);
            foreach (var fence in house.Fences)
            {
                if (fence.IsGate || !fence.LetsThrough) continue;
                var line = fence.Line;
                float off = line.AlongX ? at.Y - line.Z : at.X - line.X, along = line.AlongX ? at.X - line.X : at.Y - line.Z, across = MathF.Abs(line.AlongX ? way.Y : way.X);
                if (MathF.Abs(off) < Reach && along >= 0 && along <= 1 && across > 0.4f) return 0.75f * (1 - off * off / (Reach * Reach));
            }
            return 0;
        }
    }
}
