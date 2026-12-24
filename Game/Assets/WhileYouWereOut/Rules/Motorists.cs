using System;
using System.Collections.Generic;

namespace WhileYouWereOut.Rules
{
    /// <summary>One of the neighbors, driving by.</summary>
    public struct Motorist
    {
        public int Id;
        public string Model;

        /// <summary>Along the road, and to the left of the middle. Way is 1 going along it and -1 coming back.</summary>
        public float Along, Left, Speed;
        public int Way;
    }

    /// <summary>
    /// The neighbors out driving. Like the patrols, it comes from the real time, so everybody sees the same ones. How far behind that they've
    /// got is Motoring's business, and the server says. (Issue 22)
    /// </summary>
    public sealed class Motorists
    {
        const int Slot = 15; // seconds. At most one sets out in each
        const float Slowest = 6.4f, Fastest = 7.6f; // meters a second

        /// <summary>To the side of the middle that they keep to.</summary>
        public const float Lane = 1.15f;

        static readonly string[] Models =
        {
            "sports_wedge_red", "sports_wedge_white", "sports_wedge_black", "sports_wedge_yellow", "sports_coupe_green", "sports_coupe_blue", "sports_coupe_silver", "sports_coupe_orange",
            "pickup_classic_teal", "pickup_classic_red", "pickup_classic_orange", "pickup_classic_green", "pickup_lifted_black", "pickup_lifted_white", "pickup_lifted_brown", "pickup_lifted_blue",
            "luxury_sedan_black", "luxury_sedan_maroon", "luxury_sedan_navy", "luxury_sedan_silver", "sports_coupe_green", "sports_coupe_silver", "pickup_classic_red", "luxury_sedan_navy",
        };

        public readonly int PerSide;
        readonly float _far;

        /// <summary>For trying them out: this many times as many.</summary>
        public float Busy = 1;

        public Motorists(int perSide) => (PerSide, _far) = (perSide, Road.NorthEnd(perSide) - Road.WestEnd + 2 * Road.OutOfSight);

        /// <summary>How likely somebody is to set out, by the hour. There's a rush in the morning and one after work, and next to nobody at night.</summary>
        static float Chance(float hour) => hour < 5 ? 0.12f : hour < 7 ? 0.35f : hour < 9.5f ? 0.8f : hour < 16 ? 0.55f : hour < 19 ? 0.8f : hour < 22 ? 0.45f : 0.22f;

        public IEnumerable<Motorist> At(DateTime utc, Func<int, float> late = null)
        {
            double now = utc.Ticks / (double)TimeSpan.TicksPerSecond;
            long slot = (long)Math.Floor(now / Slot);
            int back = 2 + (int)(_far / Slowest * 1.5f / Slot); // half as long again, for the ones who've been held up
            for (long s = slot - back; s <= slot; s++)
            {
                var luck = new Luck(s, 21);
                if (luck.Next() > Chance(TownClock.HourAt(new DateTime(s * Slot * TimeSpan.TicksPerSecond, DateTimeKind.Utc))) * Busy) continue;
                int id = (int)(s & 0x7FFFFFFF), way = luck.Next() < 0.5 ? 1 : -1;
                float speed = luck.Next(Slowest, Fastest);
                float into = (float)(now - s * (double)Slot) - luck.Next(0, Slot * 0.5f) - (late?.Invoke(id) ?? 0);
                if (into < 0 || into * speed >= _far) continue;
                float gone = into * speed;
                yield return new Motorist
                {
                    Id = id, Model = Models[luck.Next(Models.Length)], Way = way, Speed = speed, Left = -way * Lane,
                    Along = way > 0 ? Road.WestEnd - Road.OutOfSight + gone : Road.NorthEnd(PerSide) + Road.OutOfSight - gone,
                };
            }
        }
    }
}
