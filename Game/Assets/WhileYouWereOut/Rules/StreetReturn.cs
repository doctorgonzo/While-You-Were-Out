namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The street's kept while somebody's building or at the tapes, and these say what has to change on it when they're back.
    /// (docs/plan-seamless.md, step 5)
    /// </summary>
    public static class StreetReturn
    {
        /// <summary>Whether it's still the same street: as long as it was, with them on the same lot. Otherwise a new one's put up.</summary>
        public static bool IsSame(int perSide, int mine, int lastNow, int mineNow) => Patrols.SideOf(lastNow) == perSide && mine == mineNow;

        /// <summary>
        /// Whether the house on a lot has to be put up again. Was and now are whose it is, or null for one of ours, with which version of
        /// it that is. Left is when they were in it, which made it something else than it is from the street.
        /// </summary>
        public static bool IsNew((string name, bool ours, int look)? was, (string name, bool ours, int look)? now, bool left) => left || !Equals(was, now);
    }
}
