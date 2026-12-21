namespace WhileYouWereOut.Rules
{
    /// <summary>The storage lot past the west end of the street. The game builds it, and the server checks you're there.</summary>
    public static class StorageLot
    {
        public const float Length = 28; // of road. It ends where the first house's plot begins
        public const int Doors = 8;

        /// <summary>Which door is yours, from 1. Not in the order of the houses, so a door doesn't say whose it is.</summary>
        public static int DoorOf(int lot) => (lot * 5 + 3) % Doors + 1;

        /// <summary>
        /// On the map, where X is east and Z is north. Not by how far along the road: the road north out of the square passes close
        /// by its west end, so the doors there are nearer that than the road in, and would count as being somewhere else.
        /// </summary>
        public static bool Contains(float x, float z) => x > -Length - 1 && x < 1 && z > -Road.Edge && z < Road.Back;
    }
}
