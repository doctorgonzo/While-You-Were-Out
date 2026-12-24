using System;
using System.Collections.Generic;

namespace WhileYouWereOut.Rules
{
    /// <summary>One utility crew's stop on the street.</summary>
    public readonly struct CrewVisit
    {
        public readonly string Company;

        /// <summary>The same for everyone who sees it. Where they park and who's on the crew come from this.</summary>
        public readonly int Id;

        /// <summary>Seconds since they turned onto the street, and how long until they're off it again.</summary>
        public readonly float Into, Lasts;

        public CrewVisit(string company, int id, float into, float lasts) => (Company, Id, Into, Lasts) = (company, id, into, lasts);
    }

    /// <summary>
    /// When the utility companies have somebody on the street. Like the weather, it comes from the
    /// real time, so everyone sees the same crew doing the same thing, and nothing has to be sent. They keep office hours.
    /// </summary>
    public static class Crews
    {
        public const string Electric = "electric", Telephone = "telephone", Sewer = "sewer", Gas = "gas", Cable = "cable", Water = "water", Sanitation = "sanitation", Oil = "oil";
        public static readonly string[] Companies = { Electric, Telephone, Sewer, Gas, Cable, Water, Sanitation, Oil };

        const int Shift = 750, ShiftsADay = 2, From = TownClock.DaySeconds * 7 / 24; // seconds, starting at seven in the morning
        const double Chance = 0.6;
        const int Shortest = 300, Longest = 600;

        /// <summary>
        /// Whose box, valve, or tank stands at a gap between houses for good, or null if there's nothing there. Gaps are counted from the
        /// west, with the even ones on the north side, where the poles are. The one by the phone booth is always bare.
        /// </summary>
        public static string BoxAt(int spot)
        {
            int gap = spot / 2;
            return spot % 2 == 0 ? (gap % 3) switch { 0 => Electric, 1 => Telephone, _ => null } : (gap % 5) switch { 1 => Cable, 2 => Gas, 3 => Water, 4 => Oil, _ => null };
        }

        /// <summary>Everyone who's out there now. A longer street can have more than one crew. Late is how long something's held each of them up for.</summary>
        public static IEnumerable<CrewVisit> At(DateTime utc, int most, Func<int, float> late = null)
        {
            double at = utc.Ticks / (double)TimeSpan.TicksPerSecond - From;
            long day = (long)Math.Floor(at / TownClock.DaySeconds);
            at -= day * (double)TownClock.DaySeconds;
            int shift = (int)(at / Shift);
            if (shift >= ShiftsADay) yield break;
            at -= shift * Shift;
            for (int i = 0; i < most; i++)
            {
                var luck = new Random(unchecked((int)(day * 7919 + shift * 131 + i * 17)));
                luck.Next(); // the first one hardly changes from one day to the next
                if (luck.NextDouble() > Chance) continue;
                string company = Companies[luck.Next(Companies.Length)];
                int id = luck.Next(), lasts = luck.Next(Shortest, Longest + 1), starts = luck.Next(Shift - lasts + 1);
                float into = (float)(at - starts) - (late?.Invoke(id) ?? 0);
                if (into >= 0 && into < lasts) yield return new CrewVisit(company, id, into, lasts);
            }
        }
    }
}
