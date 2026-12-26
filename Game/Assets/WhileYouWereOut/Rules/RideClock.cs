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

        public void Hear(float so) => _told = so;

        public void Run(float dt)
        {
            _told += dt;
            float out_ = _told - (Now + dt);
            if (Math.Abs(out_) > Jumps) Now = _told;
            else Now += dt + (Math.Abs(out_) <= Near ? 0 : Math.Clamp(out_, -MakesUp * dt, MakesUp * dt));
        }
    }
}
