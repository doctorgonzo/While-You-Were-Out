namespace WhileYouWereOut.Rules
{
    /// <summary>The storage lot past the west end of the street. The game builds it, and the server checks you're there.</summary>
    public static class StorageLot
    {
        public const float Length = 28; // of road. It ends where the first house's plot begins
        public const int Doors = 8;

        /// <summary>Which door is yours, from 1. Not in the order of the houses, so a door doesn't say whose it is.</summary>
        public static int DoorOf(int lot) => (lot * 5 + 3) % Doors + 1;

        /// <summary>X is measured from the west end of the houses, where the server measures from.</summary>
        public static bool Contains(float x) => x > -Length - 1 && x < 1;
    }
}
