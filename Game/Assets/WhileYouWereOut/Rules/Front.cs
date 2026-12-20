using System;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What an owner can do about somebody hanging around outside: pull whatever's hanging in the window, or turn on the
    /// sprinklers. Both only work while they're home, and the blinds stay how they were left.
    /// </summary>
    public static class Front
    {
        public const float SprinklersFor = 10, SprinklersRest = 60, WetFor = 20; // seconds

        /// <summary>How high the water gets. A drone below this comes down with it.</summary>
        public const float WaterHeight = 4;

        public const float Road = 4, Plot = HouseLayout.LotSize + 2 * HouseLayout.Yard;
        const float Deep = 1.5f + HouseLayout.LotSize + 2 * HouseLayout.Yard;

        /// <summary>What a window is called when somebody pulls the blinds. It only depends on where the window is.</summary>
        public static string NameOf(Edge window) => FormattableString.Invariant($"{window.X},{window.Z},{window.Y},{(window.AlongX ? 1 : 0)}");

        /// <summary>The blinds or curtains on a window, or null if it's bare.</summary>
        public static FurnitureDef CoveringOn(HouseLayout house, string window) => house.Furniture.FirstOrDefault(f =>
            Catalog.Find(f.Id).OnWindow && HouseRules.TryGetEdgeBehind(house, f.Position, f.Yaw, EdgeKind.Window, out var behind) && NameOf(behind) == window);

        /// <summary>Pulls the blinds or curtains on a window. False if there aren't any, or they're like that already.</summary>
        public static bool Pull(HouseLayout house, string window, bool shut)
        {
            if (CoveringOn(house, window) is not { } hung || Catalog.Find(hung.Id).IsShut == shut) return false;
            hung.Id = hung.Model = Catalog.Pulled(hung.Id, shut);
            return true;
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
