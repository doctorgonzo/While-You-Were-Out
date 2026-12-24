using System;
using System.Collections.Generic;
using System.Linq;

namespace WhileYouWereOut.Rules
{
    /// <summary>What the time of year puts up on the houses nobody's living in but us. It goes by the real date, and it's the same for everyone.</summary>
    public static class Season
    {
        /// <summary>From the first of December until New Year's Day is over.</summary>
        public static bool IsChristmas(DateTime utc) => utc.Month == 12 || utc.Month == 1 && utc.Day == 1;

        /// <summary>The first of December this Christmas began on, or the last one did.</summary>
        public static DateTime Began(DateTime utc) => new DateTime(utc.Month == 12 ? utc.Year : utc.Year - 1, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>December and January: there's snow on the ground, and what falls is snow.</summary>
        public static bool IsSnowy(DateTime utc) => utc.Month == 12 || utc.Month == 1;

        /// <summary>From 0 to 1, and always the same for the same spot on the same lot.</summary>
        public static double Any(int lot, int spot, int salt)
        {
            var luck = new Random(unchecked(lot * 7919 + spot * 15485863 + salt * 104729));
            luck.Next();
            return luck.NextDouble();
        }

        /// <summary>What the kids make when it snows.</summary>
        public static readonly Piece[] Built = { new Piece("snowman", 0.8f, 0.45f), new Piece("snowman_burglar", 0.95f, 0.45f), new Piece("snow_fort_wall", 1, 0.6f), new Piece("snowman_melted", 0.96f, 0.72f) };

        /// <summary>What's been made on a lawn out of snow, if anything has. It's only there when there's nothing else on the lawn.</summary>
        public static Piece? BuiltOn(int lot, int year) => Any(lot, year, 4) < 0.6 ? Built[(int)(Any(lot, year, 5) * Built.Length)] : (Piece?)null;

        /// <summary>What goes on a lawn, and how far it reaches to either side of its middle, and toward the house and the street.</summary>
        public readonly struct Piece
        {
            public readonly string Model;
            public readonly float Half, Deep;
            public Piece(string model, float half, float deep) => (Model, Half, Deep) = (model, half, deep);
        }

        public static readonly Piece[] Nice =
        {
            new Piece("lawn_nativity", 1.45f, 1.05f), new Piece("lawn_santa_light_up", 0.5f, 0.35f), new Piece("lawn_deer_light_up", 0.35f, 0.95f), new Piece("lawn_sign_peace", 0.7f, 0.1f),
        };

        public static readonly Piece[] Naughty =
        {
            new Piece("lawn_santa_passed_out", 0.9f, 1.25f), new Piece("lawn_snowman_mooning", 0.45f, 1.1f), new Piece("lawn_gingerbread_crime", 0.7f, 0.95f), new Piece("lawn_sign_naughty", 0.7f, 0.1f), new Piece("lawn_sign_santa_owes", 0.7f, 0.1f),
        };

        /// <summary>How somebody's done up their house: with lights, candy canes along the path, and something on the lawn, or not at all.</summary>
        public readonly struct Spirit
        {
            public readonly bool Lights, Canes;
            public readonly Piece? Lawn;
            public Spirit(bool lights, bool canes, Piece? lawn) => (Lights, Canes, Lawn) = (lights, canes, lawn);
            public bool Any => Lights || Canes || Lawn != null;
        }

        /// <summary>The same all season for each lot, and no two years are alike. There's always somebody who can't be bothered.</summary>
        public static Spirit Of(int lot, int year)
        {
            var luck = new Random(unchecked(lot * 7919 + year * 104729));
            luck.Next(); // the first one hardly changes from one lot to the next
            if (luck.NextDouble() < 0.2) return default;
            bool canes = luck.NextDouble() < 0.4, lawn = luck.NextDouble() < 0.65, naughty = luck.NextDouble() < 0.5;
            var kinds = naughty ? Naughty : Nice;
            return new Spirit(true, canes, lawn ? kinds[luck.Next(kinds.Length)] : (Piece?)null);
        }

        const float Between = 0.35f;
        static readonly float[] Back = { -1.55f, -0.7f, 0.2f, 1.1f, 2 }; // as near the street as it'll go, or behind a fence

        /// <summary>
        /// Where on the front lawn there's room for something, measured from the lot's corner, or null. Taken is whatever's there already:
        /// where its middle is, and how much room it needs either way.
        /// </summary>
        public static (float x, float z)? RoomFor(Piece piece, IReadOnlyCollection<(float x, float z, float room)> taken)
        {
            float middle = HouseLayout.LotSize / 2f;
            var across = Enumerable.Range(0, HouseLayout.LotSize * 2 - 3).Select(i => 1 + i * 0.5f).OrderBy(x => Math.Abs(x - middle)).ThenBy(x => x)
                .Where(x => x - piece.Half > 0 && x + piece.Half < HouseLayout.LotSize).ToList();
            foreach (float z in Back)
                foreach (float x in across)
                    if (taken.All(t => Math.Abs(t.x - x) > piece.Half + t.room + Between || Math.Abs(t.z - z) > piece.Deep + t.room + 0.05f)) return (x, z);
            return null;
        }
    }
}
