namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// How long it's been since the server said anything about somebody, not counting when it wasn't saying anything at all. It stands still
    /// through a bad connection, so nobody's gone just because nothing was heard. Past that, the server's really gone, and so are they.
    /// </summary>
    public sealed class NewsClock
    {
        /// <summary>Seconds. The first is an answer that's a bit late, and the second is how long everybody's left standing.</summary>
        public const float Late = 1, Waits = 15;

        float _since;

        public float Now { get; private set; }

        /// <summary>Nothing's been heard for a while, so everybody's standing where they were.</summary>
        public bool IsQuiet => _since >= Late;

        /// <summary>The server's answered, whoever it was about.</summary>
        public void Hear() => _since = 0;

        public void Run(float dt)
        {
            _since += dt;
            if (_since < Late || _since > Waits) Now += dt;
        }
    }
}
