using System;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What an owner can do about somebody hanging around outside: shut the blinds, or turn on the sprinklers.
    /// Both only work while they're home.
    /// </summary>
    public static class Front
    {
        public const float SprinklersFor = 10, SprinklersRest = 60, WetFor = 20; // seconds

        /// <summary>How high the water gets. A drone below this comes down with it.</summary>
        public const float WaterHeight = 4;

        const float Road = 4, Plot = HouseLayout.LotSize + 2 * HouseLayout.Yard, Deep = 1.5f + HouseLayout.LotSize + 2 * HouseLayout.Yard;

        /// <summary>The same house with every window covered, wherever there weren't closed curtains already.</summary>
        public static HouseLayout WithBlindsShut(HouseLayout house)
        {
            var shut = HouseFile.Read(HouseFile.Write(house));
            var closed = Catalog.Find("curtain_closed");
            var enclosed = shut.Enclosed();
            foreach (var window in shut.Edges.Where(e => e.Kind == EdgeKind.Window && enclosed.Contains(e.Front) != enclosed.Contains(e.Back)).ToList())
            {
                bool Covers(FurnitureDef f) => Catalog.Find(f.Id).OnWindow && HouseRules.TryGetEdgeBehind(shut, f.Position, f.Yaw, EdgeKind.Window, out var behind) && behind.Center == window.Center && behind.AlongX == window.AlongX;
                if (shut.Furniture.Any(f => f.Id == closed.Id && Covers(f))) continue;
                shut.Furniture.RemoveAll(Covers);
                var inward = enclosed.Contains(window.Front) ? window.Normal : -window.Normal;
                float yaw = MathF.Atan2(inward.X, inward.Z) * 180 / MathF.PI;
                closed.Place(shut, window.Center + Vector3.UnitY * 1.5f + inward * 0.1f, yaw);
            }
            return shut;
        }

        /// <summary>
        /// True if a lot's sprinklers reach here. They're on all of its yard and the sidewalk in front, so the only
        /// dry place is the road. X is measured from the west end of the street.
        /// </summary>
        public static bool Sprays(int lot, float x, float y, float z) =>
            (int)MathF.Floor(x / Plot) == lot / 2 && z > 0 == (lot % 2 == 0) && Math.Abs(z) > Road && Math.Abs(z) < Road + Deep && y < WaterHeight;

        /// <summary>Close enough to a house, on its own side of the road, for whoever's inside to wonder what they want.</summary>
        public static bool IsOutside(int lot, float x, float z) =>
            x > lot / 2 * Plot - 2 && x < (lot / 2 + 1) * Plot + 2 && Math.Abs(z) < Road + Deep && (lot % 2 == 0 ? z > -1 : z < 1);
    }
}
