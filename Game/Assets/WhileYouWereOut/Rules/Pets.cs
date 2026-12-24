using System;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Cats, birds and snakes that come with somewhere to live. They're company, and nothing more: they don't change how a break-in goes, and
    /// nobody can hurt one. (0.8.9)
    /// </summary>
    public static class Pets
    {
        public const string Group = "Pets", Cage = "parrot_cage", Stand = "parrot_stand", CatBed = "cat_bed", CatTree = "cat_tree", Tank = "snake_tank", Feeder = "bird_feeder";

        static readonly string[] Cats = { "cat_orange", "cat_black", "cat_tuxedo", "cat_grey_tabby", "cat_calico", "cat_siamese", "cat_white" };
        static readonly string[] Parrots = { "parrot_scarlet", "parrot_blue_gold", "parrot_green", "parrot_grey", "parrot_white" };
        static readonly string[] Caged = { "parakeet_green", "parrot_blue_gold", "parakeet_blue", "parrot_green", "parakeet_yellow", "parrot_grey" };
        static readonly string[] Snakes = { "snake_rattlesnake", "snake_black", "snake_copperhead", "snake_garter" };

        /// <summary>
        /// Who lives in this, by the name of their coat, or null if nobody does. It goes by the spot it's standing on, so everybody sees the
        /// same one, and moving it over gets you another.
        /// </summary>
        public static string CoatOf(Placed home)
        {
            var coats = home.Id switch { CatBed or CatTree => Cats, Stand => Parrots, Cage => Caged, Tank => Snakes, _ => null };
            if (coats == null) return null;
            if (home.Coat != null && Array.IndexOf(coats, home.Coat) >= 0) return home.Coat;
            int spot = SpotOf(home);
            return coats[(spot % coats.Length + coats.Length) % coats.Length];
        }

        public static bool HasCat(Placed home) => home?.Id is CatBed or CatTree;
        public static bool IsCat(string coat) => Array.IndexOf(Cats, coat) >= 0;

        /// <summary>Gives the cat that lives in this a name. From then on it's that one, wherever its bed's moved to. (Issue 79)</summary>
        public static void Name(Placed home, string name)
        {
            if (!HasCat(home) || Dogs.Keep(name) is not { Length: > 0 } kept) return;
            (home.Coat, home.Called) = (CoatOf(home), kept);
        }

        public static int SpotOf(Placed home) => (int)MathF.Round(home.Position.X * 2) * 31 + (int)MathF.Round(home.Position.Z * 2) * 17 + (int)MathF.Round(home.Position.Y) * 7;

        /// <summary>
        /// What mood one's in, from 0 to 1, and how many seconds it's been in it. It has a new one every so often, by the town's clock and the
        /// spot it's in, so it's doing the same thing in everybody's game.
        /// </summary>
        public static (float roll, float along) Mood(int spot, double clock, float every)
        {
            clock += (spot % 97 + 97) % 97 * 0.37; // they don't all change their minds at once
            long turn = (long)Math.Floor(clock / every);
            unchecked
            {
                uint mixed = (uint)turn * 2654435761 + (uint)spot * 40503;
                mixed = (mixed ^ mixed >> 15) * 2246822519;
                mixed = (mixed ^ mixed >> 13) * 3266489917;
                return ((mixed ^ mixed >> 16) / 4294967296f, (float)(clock - turn * (double)every));
            }
        }
    }
}
