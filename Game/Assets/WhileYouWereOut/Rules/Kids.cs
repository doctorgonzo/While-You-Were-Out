using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>One of the neighborhood's kids, as they are at some moment. It's measured the same way as an officer.</summary>
    public struct Kid
    {
        public int Id;
        public float X, Z, Yaw, Speed;
        public string Skin;
    }

    /// <summary>
    /// Kids out playing. They keep to the sidewalk on one side of the road, stay in when it rains, and are home before dark. It comes
    /// from the real time, so everybody sees the same ones.
    /// </summary>
    public sealed class Kids
    {
        const int Slot = 240; // seconds. At most one bunch of them sets out in each
        const double Chance = 0.7;
        const float Strolling = 1.05f, Running = 2.6f, Sidewalk = 4.75f, Earliest = 8, Latest = 18; // the last two are hours

        readonly int _perSide;
        readonly Dictionary<long, List<(Kid kid, Route route, float starts)>> _bunches = new Dictionary<long, List<(Kid, Route, float)>>();

        /// <summary>For trying them out: one bunch, setting out at this time.</summary>
        public DateTime? Fixed;

        public int PerSide => _perSide;

        public Kids(int perSide) => _perSide = perSide;

        public IEnumerable<Kid> At(DateTime utc)
        {
            if (Fixed is { } from)
            {
                foreach (var kid in Show(Bunch(3), (float)(utc - from).TotalSeconds, false)) yield return kid;
                yield break;
            }
            double now = utc.Ticks / (double)TimeSpan.TicksPerSecond;
            long slot = (long)Math.Floor(now / Slot);
            int back = 2 + (int)((Road.NorthEnd(_perSide) + Road.OutOfSight - Road.FootWest) * 3 / Slot);
            for (long s = slot - back; s <= slot; s++)
            {
                if (!_bunches.TryGetValue(s, out var bunch))
                {
                    if (_bunches.Count > 100) _bunches.Clear();
                    _bunches[s] = bunch = MayGoOut(s) ? Bunch(s) : new List<(Kid, Route, float)>();
                }
                foreach (var kid in Show(bunch, (float)(now - s * (double)Slot), true)) yield return kid;
            }
        }

        static IEnumerable<Kid> Show(List<(Kid, Route, float)> bunch, float time, bool late)
        {
            foreach (var (who, route, starts) in bunch)
            {
                float into = late ? time - starts : time;
                if (into < 0 || into >= route.Lasts) continue;
                var now = route.At(into);
                var kid = who;
                var at = Road.At(now.At.X, now.At.Y);
                (kid.X, kid.Z, kid.Yaw, kid.Speed) = (at.X, at.Y, Road.Turned(now.At.X, now.Yaw), now.Speed);
                yield return kid;
            }
        }

        static bool MayGoOut(long slot)
        {
            if (new Luck(slot, 3).Next() > Chance) return false;
            var leaves = new DateTime(slot * Slot * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
            float hour = TownClock.HourAt(leaves), back = hour + 8 * 60 * 24f / TownClock.DaySeconds;
            if (hour < Earliest || back > Latest + 2.5f || hour > Latest - 2) return false;
            for (int minute = 0; minute <= 8; minute++)
                if (Weather.RainAt(leaves.AddMinutes(minute)) > 0) return false; // they looked at the sky
            return true;
        }

        List<(Kid, Route, float)> Bunch(long slot)
        {
            var luck = new Luck(slot, 4);
            int many = 1 + luck.Next(3);
            bool fromEast = luck.Next() < 0.5;
            float z = luck.Next() < 0.5 ? Sidewalk : -Sidewalk, length = Road.Length(_perSide), starts = luck.Next(0, Slot);
            float east = Road.NorthEnd(_perSide) + Road.OutOfSight, from = east;
            // Where the bunch stops, how long for, and whether they race there.
            var stops = new List<(float x, float seconds, bool race)>();
            int most = 3 + luck.Next(4);
            for (int i = 0; i < most; i++) stops.Add((luck.Next(2, length - 2), luck.Next(6, 16), luck.Next() < 0.45));
            bool leavesEast = luck.Next() < 0.5;
            int first = luck.Next(10);
            var bunch = new List<(Kid, Route, float)>();
            for (int i = 0; i < many; i++)
            {
                int skin = (first + i * 3) % 10; // no two the same
                // In a ring when they stop, and one behind another when they don't.
                float around = i * 2 * MathF.PI / many + (float)luck.Next(), quick = luck.Next(0.94f, 1.06f);
                var spot = many == 1 ? Vector2.Zero : new Vector2(MathF.Sin(around) * 0.75f, MathF.Cos(around) * 0.42f);
                var route = fromEast ? new Route(new Vector2(from + i * 0.8f, z + spot.Y)) : CityHall.Leave(z + spot.Y, Strolling * quick, i * 0.9f);
                foreach (var (x, seconds, race) in stops)
                    route.Go(new Vector2(x, z) + spot, (race ? Running : Strolling) * quick).Stay(seconds + luck.Next(0, 1.5f), many == 1 ? z > 0 ? 180 : 0 : Route.YawOf(-spot));
                if (leavesEast) route.Go(new Vector2(east, z + spot.Y), Strolling * quick);
                else route.Enter(z + spot.Y, Strolling * quick);
                bunch.Add((new Kid { Id = (int)(slot & 0xFFFFFFF) * 4 + i, Skin = skin < 5 ? $"kid_boy_0{skin + 1}" : $"kid_girl_0{skin - 4}" }, route, starts));
            }
            return bunch;
        }
    }
}
