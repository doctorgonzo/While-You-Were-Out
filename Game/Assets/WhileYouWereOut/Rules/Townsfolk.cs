using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>A grown-up out on the sidewalk, as they are at some moment. It's measured the same way as an officer.</summary>
    public struct Townsperson
    {
        public int Id;
        public string Skin;
        public float X, Z, Yaw, Speed;

        /// <summary>How fast they go when they're going, and which way along the road: 1 or -1.</summary>
        public float Pace;
        public int Way;
    }

    /// <summary>
    /// The neighbors out on foot: joggers, the mail, people passing through, and whoever lives here and is on their way somewhere. Like the kids, it comes from the real time, so everybody sees
    /// the same ones. What they do about what goes on around them is Bystanders' business, and the server says. (Issue 22)
    /// </summary>
    public sealed class Townsfolk
    {
        const int Slot = 45; // seconds. At most one sets out in each
        const float Sidewalk = 4.75f, Strolling = 1.15f, Slowest = 0.95f, Jogging = 3.5f, Delivering = 1.5f;

        static readonly string[] Joggers = { "male_jogger", "female_jogger", "female_aerobics" };
        static readonly string[] Walkers =
        {
            "female_mom", "male_dad", "female_business", "female_gardener", "male_gardener", "female_retiree", "male_retiree", "female_teen", "female_punk",
            "male_punk", "male_nerd", "male_preppy", "female_nurse",
        };

        readonly int _perSide;
        readonly float _far;
        readonly Dictionary<long, (Townsperson who, Route route, float starts)?> _out = new Dictionary<long, (Townsperson, Route, float)?>();

        public int PerSide => _perSide;

        /// <summary>Whether one of ours lives on a lot, and not a player or a burglar. Without it, nobody's from here. (docs/plan-people.md)</summary>
        public Func<int, bool> LivesThere;

        public Townsfolk(int perSide) => (_perSide, _far) = (perSide, Road.NorthEnd(perSide) + Road.OutOfSight - Road.FootWest);

        static float Chance(float hour) => hour < 5.5f ? 0.01f : hour < 8 ? 0.18f : hour < 18 ? 0.25f : hour < 21 ? 0.15f : hour < 23 ? 0.05f : 0.02f;

        public IEnumerable<Townsperson> At(DateTime utc, Func<int, float> late = null)
        {
            double now = utc.Ticks / (double)TimeSpan.TicksPerSecond;
            long slot = (long)Math.Floor(now / Slot);
            int back = 2 + (int)(_far / Slowest * 1.6f / Slot);
            for (long s = slot - back; s <= slot; s++)
            {
                if (!_out.TryGetValue(s, out var one))
                {
                    if (_out.Count > back * 3) _out.Clear();
                    _out[s] = one = SetsOut(s);
                }
                if (!(one is { } going)) continue;
                float into = (float)(now - s * (double)Slot) - going.starts - (late?.Invoke(going.who.Id) ?? 0);
                if (into < 0 || into >= going.route.Lasts) continue;
                var (who, m) = (going.who, going.route.At(into));
                var at = Road.At(m.At.X, m.At.Y);
                (who.X, who.Z, who.Yaw, who.Speed) = (at.X, at.Y, Road.Turned(m.At.X, m.Yaw), m.Speed);
                yield return who;
            }
            if (LivesThere == null) yield break;
            foreach (var one in Lives.Out(utc, _perSide, LivesThere, late)) yield return one;
        }

        (Townsperson, Route, float)? SetsOut(long slot)
        {
            var luck = new Luck(slot, 22);
            var leaves = new DateTime(slot * Slot * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
            float hour = TownClock.HourAt(leaves);
            bool mail = slot % 12 == 0 && hour > 9 && hour < 15;
            if (!mail && luck.Next() > Chance(hour) * (Weather.RainAt(leaves) > 0 ? 0.2f : 1)) return null;
            bool jogs = !mail && luck.Next() < (hour < 9 || hour > 16.5f ? 0.45f : 0.12f), eastward = luck.Next() < 0.5;
            float side = (luck.Next() < 0.5 ? 1 : -1) * (Sidewalk + luck.Next(-0.3f, 0.3f));
            float pace = mail ? Delivering : jogs ? Jogging * luck.Next(0.92f, 1.08f) : luck.Next(Slowest, Strolling + 0.15f);
            float west = Road.FootWest, east = Road.NorthEnd(_perSide) + Road.OutOfSight;
            var who = new Townsperson
            {
                Id = (int)(slot & 0x7FFFFFFF), Pace = pace, Way = eastward ? 1 : -1,
                Skin = mail ? luck.Next() < 0.5 ? "male_mailman" : "female_mail_carrier" : jogs ? Joggers[luck.Next(Joggers.Length)] : Walkers[luck.Next(Walkers.Length)],
            };
            var route = new Route(new Vector2(eastward ? west : east, side));
            if (mail)
                for (int i = 0; i < _perSide; i++)
                {
                    int house = eastward ? i : _perSide - 1 - i;
                    route.Go(new Vector2(Road.PlotStart(house) + 0.5f * Road.Plot, side), pace).Stay(luck.Next(2, 4.5f), side > 0 ? 0 : 180);
                }
            route.Go(new Vector2(eastward ? east : west, side), pace);
            return (who, route, luck.Next(0, Slot));
        }
    }
}
