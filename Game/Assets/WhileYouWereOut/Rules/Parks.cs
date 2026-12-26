using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>What the houses go around: where its paths and court are, and where its trees are allowed to be.</summary>
    public static partial class Road
    {
        const float PathWide = 1.8f;

        /// <summary>The paths across the middle of a square, and in from the road.</summary>
        public static IEnumerable<(float x0, float z0, float x1, float z1)> Paths(int square)
        {
            const float half = PathWide / 2;
            var park = Middle(square);
            if (square > 0)
            {
                var (north, south) = WaysIn(square);
                float middle = (park.north + park.south) / 2, west = north - 2, east = south;
                yield return (west - half, middle - half, west + half, park.north + Back - Edge);
                yield return (east - half, park.south - Plot, east + half, middle + half);
                yield return (west + half, middle - half, east - half, middle + half);
            }
            if (!HasCourt(square)) yield break;
            float across = (park.west + park.east) / 2;
            yield return (across - half, -75.6f, across + half, Court.Middle(square).Y - Court.Deep / 2); // up from the alley, which is where the paths used to be
        }

        /// <summary>Every other square has a hoop at either end of a court, and the rest have a picnic spot in a clearing.</summary>
        public static bool HasCourt(int square) => square % 2 == 0;

        /// <summary>Whether somebody walks there, or plays ball, or that's within this much of it. Nothing's planted on it.</summary>
        public static bool IsOnPath(Vector2 at, float gap, int perSide)
        {
            bool In((float x0, float z0, float x1, float z1) r) => at.X > r.x0 - gap && at.X < r.x1 + gap && at.Y > r.z0 - gap && at.Y < r.z1 + gap;
            for (int square = 0; square < SquaresFor(perSide); square++)
            {
                if (Paths(square).Any(In)) return true;
                if (!HasCourt(square)) continue;
                var court = Court.Middle(square);
                if (In((court.X - Court.Long / 2, court.Y - Court.Deep / 2, court.X + Court.Long / 2, court.Y + Court.Deep / 2))) return true;
            }
            return false;
        }

        /// <summary>The trees in the middle of a square: how many there are, and between where.</summary>
        public static (float x0, float z0, float x1, float z1, int many)[] Stands(int square)
        {
            var (west, south, east, north) = Middle(square);
            return HasCourt(square) ? new[]
            {
                (west + 2, north - 14, east - 2, north - 3, 8), (west + 2, south + 3, east - 10, south + 17, 12),
                (east - 22, north - 30, east - 2, north - 12, 4),
            } : new[]
            {
                (west + 2, north - 14, east - 2, north - 3, 6), (west + 2, south + 3, east - 2, south + 14, 8),
                (west + 3, south + 16, west + 20, north - 16, 14), (east - 20, south + 16, east - 3, north - 16, 14),
            };
        }
    }
}
