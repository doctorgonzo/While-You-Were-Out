namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// One button that does two things: one when it's let go of quickly, and another once it's been held. While there's nothing to hold
    /// it for, it does the first as soon as it goes down.
    /// </summary>
    public sealed class TapOrHold
    {
        /// <summary>Seconds. Long enough for a tap, and short enough not to wait for.</summary>
        public const float HoldFor = 0.25f;

        bool _deciding;
        float _since;

        /// <summary>It was a tap, for this frame only.</summary>
        public bool Tapped { get; private set; }

        /// <summary>It's just turned into a hold, for this frame only.</summary>
        public bool HoldBegan { get; private set; }

        /// <summary>It's being held, from then until it's let go of.</summary>
        public bool Holding { get; private set; }

        /// <summary>Every frame. Down and up are for what happened in this one, and both can be true.</summary>
        public void Run(bool down, bool up, bool canHold, float now)
        {
            Tapped = HoldBegan = false;
            if (down)
            {
                (_deciding, _since, Tapped) = (canHold, now, !canHold);
                Holding = false;
            }
            if (up)
            {
                if (_deciding) Tapped = true;
                _deciding = Holding = false;
            }
            else if (_deciding && now - _since >= HoldFor)
            {
                _deciding = false;
                HoldBegan = Holding = canHold;
            }
        }
    }
}
