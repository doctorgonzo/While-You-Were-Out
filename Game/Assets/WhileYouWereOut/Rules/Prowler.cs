using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>One time that Krampus comes and stands under a streetlight.</summary>
    public readonly struct Prowl
    {
        /// <summary>Outside which house, and the same for everyone who sees it.</summary>
        public readonly int Lot, Id;

        /// <summary>Seconds since he set out from behind the house, and how long until he turns around and goes.</summary>
        public readonly float Into, Lasts;

        public Prowl(int lot, int id, float into, float lasts) => (Lot, Id, Into, Lasts) = (lot, id, into, lasts);
    }

    /// <summary>
    /// Krampus on the street, on December nights. Like the crews, he comes from the real time, so everyone sees him in the same place and
    /// nothing has to be sent. He can't touch anybody, or be touched. (docs/plan-santa.md)
    /// </summary>
    public static class Prowler
    {
        const int Every = 180, Shortest = 75, Longest = 130; // seconds
        const double Chance = 0.7;

        /// <summary>Seconds his tracks are still there after he's gone.</summary>
        public const float TracksLast = 300;

        /// <summary>Meters a second, and how near anybody outside can get before he's off.</summary>
        public const float Walks = 2.1f, Runs = 8, Shy = 25;

        // On the lot he's outside of: under the light, past the end of the house, and out the back until there's nothing but dark.
        // In between, it's around the bush and the tree that HouseView puts there, on this side of the fence.
        static readonly Vector2[] Way =
        {
            new Vector2(10.2f, -4.1f), new Vector2(15.5f, -4.1f), new Vector2(17.4f, -1), new Vector2(17.45f, 7.5f), new Vector2(16.7f, 9.3f), new Vector2(16.7f, 11.7f), new Vector2(17.2f, 14), new Vector2(17.2f, 42),
        };

        /// <summary>How far it is from the light to where nobody can see him.</summary>
        public static readonly float Far = Enumerable.Range(1, Way.Length - 1).Sum(i => Vector2.Distance(Way[i - 1], Way[i]));

        /// <summary>Where he is on the map when he's this far from the light, going by the way he comes and goes.</summary>
        public static Vector2 At(int lot, float far)
        {
            var (x, z) = OnLot(far);
            return Road.OutOfLot(lot, x, z);
        }

        static (float x, float z) OnLot(float far)
        {
            for (int i = 1; i < Way.Length; i++)
            {
                float leg = Vector2.Distance(Way[i - 1], Way[i]);
                if (far <= leg || i == Way.Length - 1)
                {
                    var at = Vector2.Lerp(Way[i - 1], Way[i], Math.Clamp(far / leg, 0, 1));
                    return (at.X, at.Y);
                }
                far -= leg;
            }
            return (Way[0].X, Way[0].Y);
        }

        /// <summary>How far he still is from the light on the way in, this long after he set out.</summary>
        public static float Coming(float into) => Math.Max(0, Far - into * Walks);

        /// <summary>Whether he can get out the back of this lot without crossing a road, somebody else's yard, or the police station. He leaves shops alone.</summary>
        public static bool HasWayOut(int lot)
        {
            if (Business.On(lot) != null) return false;
            for (float far = 0; far <= Far; far += 0.5f)
            {
                var at = At(lot, far);
                if (PoliceStation.Contains(at.X, at.Y)) return false;
                if (far > 12 && Road.From(at.X, at.Y) is var (along, left) && MathF.Abs(left) < Road.Edge && Road.IsMain(along)) return false; // nobody's about on a side road
                int around = Road.LotAround(at);
                if (around >= 0 && around != lot) return false;
            }
            return true;
        }

        static readonly Dictionary<int, int[]> Spots = new Dictionary<int, int[]>();

        static int[] SpotsOn(int perSide)
        {
            lock (Spots)
                return Spots.TryGetValue(perSide, out var known) ? known : Spots[perSide] = Enumerable.Range(0, perSide * 2).Where(HasWayOut).ToArray();
        }

        /// <summary>The time he's out there now, if he is, and any before it that have left tracks. There's only ever one of him.</summary>
        public static IEnumerable<Prowl> At(DateTime utc, int perSide)
        {
            var spots = SpotsOn(perSide);
            if (spots.Length == 0) yield break;
            long now = utc.Ticks / TimeSpan.TicksPerSecond / Every;
            for (long slot = now; slot >= now - (Longest + (int)TracksLast) / Every - 1; slot--)
            {
                var began = new DateTime(slot * Every * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
                var luck = new Random(unchecked((int)(slot * 7919 + 41)));
                luck.Next(); // the first one hardly changes from one time to the next
                bool comes = luck.NextDouble() < Chance;
                int spot = spots[luck.Next(spots.Length)], id = luck.Next(), lasts = luck.Next(Shortest, Longest + 1);
                float into = (float)((utc - began).Ticks / (double)TimeSpan.TicksPerSecond);
                if (!comes || into >= lasts + TracksLast || !Season.IsChristmas(began)) continue;
                if (Patrols.IsDark(TownClock.HourAt(began)) && Patrols.IsDark(TownClock.HourAt(began.AddSeconds(lasts)))) yield return new Prowl(spot, id, into, lasts);
            }
        }
    }
}
