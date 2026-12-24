using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>A car that's always at the curb. Along and left are along the road, like everything on the street.</summary>
    public readonly struct ParkedCar
    {
        public readonly string Model;
        public readonly float Along, Left, Yaw, HalfWide, HalfLong, High;

        public ParkedCar(string model, float along, float left, float yaw, (float halfWide, float halfLong, float high) size) =>
            (Model, Along, Left, Yaw, HalfWide, HalfLong, High) = (model, along, left, yaw, size.halfWide, size.halfLong, size.high);
    }

    /// <summary>
    /// The neighbors' cars, which never go anywhere. They're between two lots, where nobody's van stops, at gaps where no crew has
    /// anything to do. Nice ones are only outside the houses of people with money, so you can still tell those from the street. (Andy's props_cars)
    /// </summary>
    public static class ParkedCars
    {
        const float FromMiddle = 2.98f, Over = 0.5f; // a little toward the van's side of the gap, since police cars stop on the other

        public const string Snek = "sports_wedge_snek";

        static readonly string[] Everyday =
        {
            "sports_wedge_red", "sports_wedge_white", "sports_wedge_black", "sports_wedge_yellow", Snek,
            "sports_coupe_green", "sports_coupe_blue", "sports_coupe_silver", "sports_coupe_orange",
            "pickup_classic_teal", "pickup_classic_red", "pickup_classic_orange", "pickup_classic_green",
            "pickup_lifted_black", "pickup_lifted_white", "pickup_lifted_brown", "pickup_lifted_blue",
        };

        static readonly string[] Sedans = { "luxury_sedan_black", "luxury_sedan_maroon", "luxury_sedan_navy", "luxury_sedan_silver" };
        static readonly string[] OpenTops = { "luxury_convertible_pink", "luxury_convertible_teal", "luxury_convertible_cream", "luxury_convertible_black" };

        public static bool Is(string model) => model.StartsWith("sports_") || model.StartsWith("luxury_") || model.StartsWith("pickup_");

        /// <summary>What somebody with money drives. Nobody has the top down in the snow.</summary>
        public static string Nice(int lot, bool best, bool snowy) => (best && !snowy ? OpenTops : Sedans)[(lot & int.MaxValue) % 4];

        /// <summary>Whether there's one at this gap between houses. They're counted the way Crews.BoxAt does.</summary>
        public static bool IsAt(int spot) => spot % 2 == 0 ? spot / 2 % 6 == 2 : spot > 1 && spot / 2 % 5 == 0;

        static ParkedCar At(int spot)
        {
            int gap = spot / 2, side = spot % 2 == 0 ? 1 : -1, which = side > 0 ? gap / 6 * 2 : gap / 5 * 2 - 1;
            string model = Everyday[(which * 5 + 4) % Everyday.Length];
            return new ParkedCar(model, Road.PlotStart(gap) + side * Over, side * FromMiddle, side > 0 ? 270 : 90, SizeOf(model));
        }

        public static IEnumerable<ParkedCar> On(int perSide) => Enumerable.Range(0, perSide * 2).Where(IsAt).Select(At);

        /// <summary>The ones by here.</summary>
        public static IEnumerable<ParkedCar> Near(float along)
        {
            int house = Road.NearestHouse(along);
            for (int spot = Math.Max(0, house - 1) * 2; spot < (house + 3) * 2; spot++)
                if (IsAt(spot)) yield return At(spot);
        }

        /// <summary>Whether a van there would be in one.</summary>
        public static bool IsInTheWay(Vector2 at, float yaw, float gap = 0) => Near(Road.From(at.X, at.Y).along).Any(c =>
            Parking.Overlap(at, yaw, Road.At(c.Along, c.Left), Road.Turned(c.Along, c.Yaw), c.HalfWide, c.HalfLong, gap));

        public static (float halfWide, float halfLong, float high) SizeOf(string model) =>
            model.StartsWith("sports_wedge") ? (1, 2.29f, 1.12f) : model.StartsWith("sports_coupe") ? (0.88f, 2.34f, 1.28f) :
            model.StartsWith("pickup_classic") ? (1, 2.63f, 1.85f) : (1.06f, 2.88f, 2.2f);
    }
}
