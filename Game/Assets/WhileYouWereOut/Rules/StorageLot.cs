namespace WhileYouWereOut.Rules
{
    /// <summary>The storage lot past the west end of the street. The game builds it, and the server checks you're there.</summary>
    public static class StorageLot
    {
        public const float Length = 28; // of road. It ends where the first house's plot begins
        public const int Doors = 8;

        /// <summary>The row of units: where its front is, out from the middle of the road, and how big it is.</summary>
        public const float FrontAt = Road.Edge + 11, RowHalf = 12, RowDepth = 6.2f, RowHeight = 3.4f;

        /// <summary>The forecourt, where vans can go: this far either side of the middle of the lot, and from the road back to the doors.</summary>
        public const float PavedHalf = 12, PavedBack = Road.Edge + 10.6f;

        /// <summary>Which door is yours, from 1. Not in the order of the houses, so a door doesn't say whose it is.</summary>
        public static int DoorOf(int lot) => (lot * 5 + 3) % Doors + 1;

        /// <summary>
        /// On the map, where X is east and Z is north. Not by how far along the road: the road north out of the square passes close
        /// by its west end, so the doors there are nearer that than the road in, and would count as being somewhere else.
        /// </summary>
        public static bool Contains(float x, float z) => x > -Length - 1 && x < 1 && z > -Road.Edge && z < Road.Back;
    }
}
