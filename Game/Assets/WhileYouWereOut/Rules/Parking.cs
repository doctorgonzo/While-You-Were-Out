using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Keeps vans out of each other. Everybody robbing a house leaves theirs in the same spot outside it, and so does whoever lives there,
    /// so whoever's second gets the nearest free one. At is on the map, and yaw is by the compass.
    /// </summary>
    public static class Parking
    {
        public const float HalfWide = 0.9f, HalfLong = 2;
        const float DoorReach = 1.6f;
        const float Gap = 0.4f, OverCurb = 0.8f, Farthest = 200;

        /// <summary>Whether two vans are in the same place, or closer together than this.</summary>
        public static bool Overlap(Vector2 a, float yawA, Vector2 b, float yawB, float gap = 0) => Overlap(a, yawA, b, yawB, HalfWide, HalfLong, gap);

        internal static bool Overlap(Vector2 a, float yawA, Vector2 b, float yawB, float halfWide, float halfLong, float gap) => Overlap(a, yawA, b, yawB, HalfWide, HalfLong, halfWide, halfLong, gap);

        /// <summary>The same for any two things, each with its own size.</summary>
        internal static bool Overlap(Vector2 a, float yawA, Vector2 b, float yawB, float wideA, float longA, float halfWide, float halfLong, float gap)
        {
            var apart = b - a;
            if (apart.LengthSquared() > 49) return false;
            var (aheadA, sideA) = Ways(yawA);
            var (aheadB, sideB) = Ways(yawB);
            foreach (var way in new[] { aheadA, sideA, aheadB, sideB })
            {
                float reach = longA * Math.Abs(Vector2.Dot(aheadA, way)) + wideA * Math.Abs(Vector2.Dot(sideA, way)) +
                    halfLong * Math.Abs(Vector2.Dot(aheadB, way)) + halfWide * Math.Abs(Vector2.Dot(sideB, way));
                if (Math.Abs(Vector2.Dot(apart, way)) >= reach + gap) return false;
            }
            return true;
        }

        static (Vector2 ahead, Vector2 side) Ways(float yaw)
        {
            float turn = yaw * MathF.PI / 180;
            var ahead = new Vector2(MathF.Sin(turn), MathF.Cos(turn));
            return (ahead, new Vector2(ahead.Y, -ahead.X));
        }

        /// <summary>Whether somewhere's inside a van, or this close to it.</summary>
        public static bool IsAt(Vector2 van, float yaw, Vector2 at, float gap)
        {
            var (ahead, side) = Ways(yaw);
            return Math.Abs(Vector2.Dot(at - van, side)) < HalfWide + gap && Math.Abs(Vector2.Dot(at - van, ahead)) < HalfLong + gap;
        }

        /// <summary>Where the van outside a house stops, on the map.</summary>
        public static (Vector2 at, float yaw) Outside(int lot)
        {
            var spot = new HouseLayout().Van; // the same for every house
            return (Road.OutOfLot(lot, spot.X, spot.Z), (Road.Lot(lot).yaw + 270) % 360);
        }

        /// <summary>How far from the edge of a lot, yard and all, a van still counts as outside it. Across the road doesn't, and nor does next door.</summary>
        public const float WithinReach = 5;

        /// <summary>What they're told if it isn't.</summary>
        public const string NoVan = "You need the van here. Park it outside first.";

        /// <summary>Nobody robs a place without the van outside to put things in.</summary>
        public static bool IsOutside(int lot, Vector2 van)
        {
            var at = Road.InLot(lot, van.X, van.Y);
            const float near = -HouseLayout.Yard, far = HouseLayout.LotSize + HouseLayout.Yard;
            return Vector2.Distance(at, new Vector2(Math.Clamp(at.X, near, far), Math.Clamp(at.Y, near, far))) <= WithinReach;
        }

        /// <summary>
        /// Whether somebody's standing at the back doors and facing them, which is the only way to what's in a van. Nobody reaches in
        /// through the side of one.
        /// </summary>
        public static bool AtTheBack(Vector2 van, float vanYaw, Vector2 feet, float facing)
        {
            var (ahead, side) = Ways(vanYaw);
            float along = Vector2.Dot(feet - van, ahead), across = Vector2.Dot(feet - van, side);
            return along < 0.1f - HalfLong && along > -HalfLong - DoorReach && Math.Abs(across) < HalfWide + 0.1f && Vector2.Dot(Ways(facing).ahead, ahead) > 0.5f;
        }

        /// <summary>The spot given if nobody's in it, or the nearest one that's free. Along and left are along the road, like everything on the street.</summary>
        public static (float along, float left, float yaw) Near(float along, float left, float yaw, IReadOnlyList<(Vector2 at, float yaw)> others)
        {
            var want = Road.At(along, left);
            if (!others.Any(o => Overlap(want, yaw, o.at, o.yaw)) && !ParkedCars.IsInTheWay(want, yaw)) return (along, left, yaw);
            bool storage = StorageLot.Contains(want.X, want.Y), paved = storage && left > Road.Half;
            float facing = yaw - Road.YawAt(along); // as they've parked it, whichever way the road goes
            // First somewhere that isn't in the way of anything else that parks here, and then anywhere at all.
            for (int pass = storage ? 1 : 0; pass < 3; pass++)
                for (float off = 0; off <= Farthest; off += 0.1f)
                    foreach (float back in paved && pass < 2 ? new[] { 0f, -5, 5 } : new[] { 0f })
                        foreach (int way in new[] { 1, -1 })
                        {
                            float a = along + off * way;
                            if (Road.SideAt(a) is { } side && (a < side.Starts + 8 || a > side.Ends - (side.IsDeadEnd ? 2 : 8))) continue; // not in the junction
                            if (Road.SideAt(a) != Road.SideAt(along)) continue;
                            float l = paved && pass == 2 ? Road.Half - 1.05f : left + back;
                            float turned = (Road.YawAt(a) + (paved && pass == 2 ? 0 : facing) + 720) % 360;
                            var at = Road.At(a, l);
                            if (storage && pass < 2 && !StorageLot.Contains(at.X, at.Y)) continue;
                            if (paved && pass < 2 ? !IsPaved(at, turned) : !IsRoad(at, turned)) continue;
                            if (others.Any(o => Overlap(at, turned, o.at, o.yaw, Gap)) || ParkedCars.IsInTheWay(at, turned, Gap) || pass == 0 && Fixtures(a).Any(f => Overlap(at, turned, f.at, f.yaw, 0.92f, 2.2f, 0))) continue;
                            return (a, l, turned);
                        }
            return (along, left, yaw);
        }

        static IEnumerable<Vector2> Corners(Vector2 at, float yaw)
        {
            var (ahead, side) = Ways(yaw);
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 })
                    yield return at + side * x * HalfWide + ahead * z * HalfLong;
        }

        static bool IsPaved(Vector2 at, float yaw) => Corners(at, yaw).All(StorageLot.IsPaved);
        static bool IsRoad(Vector2 at, float yaw) => Corners(at, yaw).All(c => Road.IsTarmac(c, OverCurb) && (Road.From(c.X, c.Y).along is var along && along > Road.WestEnd + 1 || !Road.IsMain(along)));

        /// <summary>What else parks outside the houses around here: their own van, a well-off neighbor's car, which is by the edge of the lot like the old ones between two lots, and the police.</summary>
        static IEnumerable<(Vector2 at, float yaw)> Fixtures(float along)
        {
            int house = Road.NearestHouse(along);
            for (int lot = Math.Max(0, house - 1) * 2; lot < (house + 2) * 2; lot++)
            {
                var (at, yaw) = Outside(lot);
                var (ahead, _) = Ways(yaw);
                yield return (at, yaw);
                yield return (at + ahead * 7, yaw);
                yield return (at - ahead * 6.5f, yaw);
            }
        }
    }
}
