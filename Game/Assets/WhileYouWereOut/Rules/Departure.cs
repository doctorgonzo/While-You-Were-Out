using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Somebody who's quit, on their way off: over to their van, off down the road in it, or away along the sidewalk. It goes on until nobody can
    /// see them, and it's all worked out before they set off. (docs/plan-seamless.md)
    /// </summary>
    public sealed class Departure
    {
        /// <summary>How long they stand there first, in case they come back, and how far they'd walk to their van.</summary>
        public const float Stands = 60, WalksToVan = 30;

        const float Strolls = 1.6f, Drives = 11, Sidewalk = 4.75f, Farthest = 3000, OverCurb = 0.8f, WideCorner = 8, PullsOut = 10;

        readonly JailRide.Drive _path;

        Departure(List<Vector2> points, float speed) => _path = new JailRide.Drive(points, speed);

        public float Takes => _path.Takes;

        public (Vector2 at, float yaw) At(float seconds)
        {
            var (at, yaw, _) = _path.At(seconds);
            return (at, yaw);
        }

        /// <summary>Beside the driver's door.</summary>
        public static Vector2 Door(Vector2 van, float yaw)
        {
            var ahead = Ahead(yaw);
            return van - new Vector2(ahead.Y, -ahead.X) * (Parking.HalfWide + 0.5f);
        }

        /// <summary>Straight over to their van.</summary>
        public static Departure ToVan(Vector2 feet, Vector2 van, float yaw) => new Departure(Line(feet, Door(van, yaw)), Strolls);

        /// <summary>Off down the road, the way it's facing. Null if it isn't on one.</summary>
        public static Departure Drive(Vector2 van, float yaw)
        {
            if (!Road.IsTarmac(van, OverCurb) || StorageLot.Contains(van.X, van.Y)) return null;
            float along = Road.From(van.X, van.Y).along;
            var heading = Ahead(yaw);
            int way = Vector2.Dot(Ahead(Road.YawAt(along)), heading) < 0 ? -1 : 1;
            var road = JailRide.Points(Ways(along, way));
            if (road.Count < 2) return null;
            var points = new List<Vector2> { van };
            int joins = Math.Min((int)PullsOut, road.Count - 1);
            JailRide.Bend(points, heading, road[joins], JailRide.HeadingAt(road, joins));
            for (int i = joins + 1; i < road.Count; i++) JailRide.Add(points, road[i]);
            return new Departure(points, Drives);
        }

        /// <summary>Along the sidewalk on their side of the road. Null if they aren't by one.</summary>
        public static Departure Walk(Vector2 feet)
        {
            var (along, left) = Road.From(feet.X, feet.Y);
            if (Math.Abs(left) > Road.Edge + HouseLayout.Yard) return null;
            var walk = JailRide.Points(Ways(along, left > 0 ? -1 : 1), lane: Sidewalk, corner: WideCorner);
            if (walk.Count < 2) return null;
            var points = Line(feet, walk[0]);
            foreach (var p in walk) JailRide.Add(points, p);
            return new Departure(points, Strolls);
        }

        static Vector2 Ahead(float yaw)
        {
            float turn = yaw * MathF.PI / 180;
            return new Vector2(MathF.Sin(turn), MathF.Cos(turn));
        }

        static List<Vector2> Line(Vector2 from, Vector2 to)
        {
            var points = new List<Vector2> { from };
            int steps = Math.Max(1, (int)Vector2.Distance(from, to));
            for (int i = 1; i <= steps; i++) JailRide.Add(points, Vector2.Lerp(from, to, i / (float)steps));
            if (points.Count == 1) points.Add(to + new Vector2(0.01f, 0)); // they're there already
            return points;
        }

        static List<(float from, float to)> Ways(float at, int way)
        {
            const float step = 5;
            var ways = new List<(float, float)>();
            for (float gone = 0; gone < Farthest && Road.Step(at, way, step) is { } next; gone += step)
            {
                ways.Add(next.way == way && Math.Abs(next.along - at) < step + 0.1f ? (at, next.along) : (next.along, next.along));
                (at, way) = next;
            }
            return ways;
        }
    }
}
