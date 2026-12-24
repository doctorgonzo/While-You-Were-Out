using System;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The neighborhood's weather. Like the clock, it comes from the real time, so it's raining on everyone or no one, and
    /// nothing has to be sent. Each day and each night has its own luck, and rain never runs from one into the next.
    /// </summary>
    public static class Weather
    {
        const int Half = TownClock.DaySeconds / 2, Dawn = TownClock.DaySeconds / 4; // seconds in a day or a night, and when the day starts
        const double NightChance = 0.4, DayChance = 0.25;
        const float Shortest = 480, Longest = 1080, Change = 60, Lightest = 0.55f, DriesIn = 150; // seconds, but for the third

        /// <summary>How much of what there is to hear rain covers, at its hardest: out in it, and under a roof.</summary>
        public const float CoverOutside = 0.7f, CoverInside = 0.45f;

        /// <summary>From 0 when it's dry to 1 when it's pouring. In winter it never is, because it's snow instead, and nobody hears snow.</summary>
        public static float RainAt(DateTime utc) => Season.IsSnowy(utc) ? 0 : FallAt(utc);

        /// <summary>From 0 to 1 the same way. It's whatever would have been rain.</summary>
        public static float SnowAt(DateTime utc) => Season.IsSnowy(utc) ? FallAt(utc) : 0;

        /// <summary>How hard it's coming down, whichever it is.</summary>
        public static float FallAt(DateTime utc)
        {
            double at = utc.Ticks / (double)TimeSpan.TicksPerSecond - Dawn;
            long half = (long)Math.Floor(at / Half);
            ulong luck = (ulong)half * 0xD1342543DE82EF95;
            double Next()
            {
                luck += 0x9E3779B97F4A7C15;
                ulong z = luck;
                z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9;
                z = (z ^ z >> 27) * 0x94D049BB133111EB;
                return ((z ^ z >> 31) >> 11) / (double)(1UL << 53);
            }
            if (Next() > (half % 2 == 0 ? DayChance : NightChance)) return 0;
            double lasts = Shortest + (Longest - Shortest) * Next(), from = (Half - lasts) * Next(), into = at - half * (double)Half - from;
            float hard = Lightest + (1 - Lightest) * (float)Next(), part = (float)Math.Min(into, lasts - into) / Change;
            if (part <= 0) return 0;
            part = Math.Min(1, part);
            return hard * part * part * (3 - 2 * part);
        }

        /// <summary>How wet the ground is, from 0 to 1. It takes a couple of minutes to dry.</summary>
        public static float WetAt(DateTime utc)
        {
            float wet = 0;
            for (int ago = 0; ago < DriesIn; ago += 10) wet = Math.Max(wet, Math.Min(1, RainAt(utc.AddSeconds(-ago)) * 1.8f) * (1 - ago / DriesIn));
            return wet;
        }
    }
}
