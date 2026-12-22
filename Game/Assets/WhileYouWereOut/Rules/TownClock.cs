using System;

namespace WhileYouWereOut.Rules
{
    /// <summary>The neighborhood's one clock. It comes from the real time, so it's the same hour for everyone.</summary>
    public static class TownClock
    {
        /// <summary>How long a day and night last, in real seconds.</summary>
        public const int DaySeconds = 60 * 60;

        public static float HourAt(DateTime utc) => (float)(utc.Ticks / (double)TimeSpan.TicksPerSecond % DaySeconds / DaySeconds * 24);

        /// <summary>Which day it is in town. They're an hour long, so there are a lot of them.</summary>
        public static int DayAt(DateTime utc) => (int)(utc.Ticks / TimeSpan.TicksPerSecond / DaySeconds % 1_000_000);

        public static string Show(float hour)
        {
            int minutes = (int)((hour % 24 + 24) % 24 * 60), h = minutes / 60;
            return $"{(h + 11) % 12 + 1}:{minutes % 60:00} {(h < 12 ? "AM" : "PM")}";
        }
    }
}
