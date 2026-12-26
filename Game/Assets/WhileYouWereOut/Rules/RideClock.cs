using System;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// How far along a ride to the jail is, kept by the game in between what the server says. The news is never on time by quite the same
    /// amount, so a little out is left alone, and more than that is made up slowly. Otherwise the whole street would jerk past the window.
    /// </summary>
    public sealed class RideClock
    {
        const float Near = 0.12f, Jumps = 1.5f, MakesUp = 0.15f; // seconds, seconds, and how much of every second

        float _told;

        public float Now { get; private set; }

        public RideClock(float so) => Now = _told = so;

        /// <summary>How much of a second on its way goes by in a real one. It's less while something's holding it up. (RideAround)</summary>
        float _rate = 1;

        public void Hear(float so, float rate = 1) => (_told, _rate) = (so, rate);

        public void Run(float dt)
        {
            float on = _rate * dt;
            _told += on;
            float out_ = _told - (Now + on);
            if (Math.Abs(out_) > Jumps) Now = _told;
            else Now += Math.Max(0, on + (Math.Abs(out_) <= Near ? 0 : Math.Clamp(out_, -MakesUp * dt, MakesUp * dt))); // it's never seen backing up over that
        }
    }
}
