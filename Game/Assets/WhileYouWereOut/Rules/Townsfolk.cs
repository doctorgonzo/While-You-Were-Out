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

        /// <summary>What they're at while they stand there, or null: "mail", "shovel", "browse", "talk", and so on. (Errands)</summary>
        public string Doing;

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
        readonly float _far, _rambles;
        readonly Dictionary<long, (Townsperson who, Route route, float starts, Ramble ramble)?> _out = new Dictionary<long, (Townsperson, Route, float, Ramble)?>();

        readonly List<long> _old = new List<long>();

        public int PerSide => _perSide;

        const int Apart = 1000000000; // the ones who go down the side streets have their own numbers, this far below the rest's

        /// <summary>And whoever turns down a side street, on top of everybody who goes straight through. (Ramble)</summary>
        (Townsperson, Route, float, Ramble)? Rambles(long slot)
        {
            var luck = new Luck(slot, 52);
            var leaves = new DateTime(slot * Slot * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
            float hour = TownClock.HourAt(leaves);
            if (luck.Next() > Chance(hour) * _rambles * (Weather.RainAt(leaves) > 0 ? 0.2f : 1)) return null;
            bool jogs = luck.Next() < 0.25;
            float pace = jogs ? Jogging * luck.Next(0.92f, 1.08f) : luck.Next(Slowest, Strolling + 0.15f);
            if (!(Ramble.Pick(slot, _perSide, pace) is { } ramble)) return null;
            var who = new Townsperson { Id = (int)((slot & 0x7FFFFFFF) - Apart), Pace = pace, Way = 1, Skin = jogs ? Joggers[luck.Next(Joggers.Length)] : Walkers[luck.Next(Walkers.Length)] };
            return (who, ramble.Route, luck.Next(0, Slot), ramble);
        }

        /// <summary>Whether one of ours lives on a lot, and not a player or a burglar. Without it, nobody's from here. (docs/plan-people.md)</summary>
        public Func<int, bool> LivesThere;

        /// <summary>How late the road's made somebody who's driving home, by lot. They can't walk in before they've parked. (OwnersCars)</summary>
        public Func<int, float> CarLate;

        /// <summary>Whether a lot's still one of ours, or a shop's still nobody's, for whoever's going there. (Errands)</summary>
        public Func<int, bool> IsThere;

        public Townsfolk(int perSide) => (_perSide, _far, _rambles) = (perSide, Road.NorthEnd(perSide) + Road.OutOfSight - Road.FootWest + 2 * CityHall.Far, Ramble.Share(perSide));

        static float Chance(float hour) => hour < 5.5f ? 0.01f : hour < 8 ? 0.18f : hour < 18 ? 0.25f : hour < 21 ? 0.15f : hour < 23 ? 0.05f : 0.02f;

        public IEnumerable<Townsperson> At(DateTime utc, Func<int, float> late = null)
        {
            double now = utc.Ticks / (double)TimeSpan.TicksPerSecond;
            long slot = (long)Math.Floor(now / Slot);
            int back = 2 + (int)(Math.Max(_far / Slowest, Ramble.Lasts) * 1.6f / Slot);
            // Two to a slot. The ones who go down the side streets are under the same number, less than none.
            for (long n = 2 * (slot - back); n <= 2 * slot + 1; n++)
            {
                long s = n >> 1, key = (n & 1) == 0 ? s : -s;
                if (!_out.TryGetValue(key, out var one))
                {
                    if (_out.Count > back * 6)
                    {
                        _old.Clear();
                        foreach (long was in _out.Keys) if (Math.Abs(was) < slot - back) _old.Add(was);
                        if (_old.Count < back) _out.Clear(); // it's some other time altogether
                        foreach (long was in _old) _out.Remove(was);
                    }
                    _out[key] = one = key > 0 ? SetsOut(s) : Rambles(s);
                }
                if (!(one is { } going)) continue;
                float into = (float)(now - s * (double)Slot) - going.starts - (late?.Invoke(going.who.Id) ?? 0);
                if (into < 0 || into >= going.route.Lasts) continue;
                var (who, m) = (going.who, going.route.At(into));
                if (going.ramble != null) (who.X, who.Z, who.Yaw, who.Speed, who.Way) = (m.At.X, m.At.Y, m.Yaw, m.Speed, going.ramble.WayAt(into));
                else
                {
                    var at = Road.At(m.At.X, m.At.Y);
                    (who.X, who.Z, who.Yaw, who.Speed) = (at.X, at.Y, Road.Turned(m.At.X, m.Yaw), m.Speed);
                }
                yield return who;
            }
            if (LivesThere == null) yield break;
            foreach (var one in Lives.Out(utc, _perSide, LivesThere, late, CarLate, IsThere)) yield return one;
        }

        (Townsperson, Route, float, Ramble)? SetsOut(long slot)
        {
            var luck = new Luck(slot, 22);
            var leaves = new DateTime(slot * Slot * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
            float hour = TownClock.HourAt(leaves);
            bool mail = slot % 12 == 0 && hour > 9 && hour < 15;
            if (!mail && luck.Next() > Chance(hour) * (Weather.RainAt(leaves) > 0 ? 0.2f : 1)) return null;
            bool jogs = !mail && luck.Next() < (hour < 9 || hour > 16.5f ? 0.45f : 0.12f), eastward = luck.Next() < 0.5;
            float side = (luck.Next() < 0.5 ? 1 : -1) * (Sidewalk + luck.Next(-0.3f, 0.3f));
            float pace = mail ? Delivering : jogs ? Jogging * luck.Next(0.92f, 1.08f) : luck.Next(Slowest, Strolling + 0.15f);
            float east = Road.NorthEnd(_perSide) + Road.OutOfSight;
            var who = new Townsperson
            {
                Id = (int)(slot & 0x7FFFFFFF), Pace = pace, Way = eastward ? 1 : -1,
                Skin = mail ? luck.Next() < 0.5 ? "male_mailman" : "female_mail_carrier" : jogs ? Joggers[luck.Next(Joggers.Length)] : Walkers[luck.Next(Walkers.Length)],
            };
            var route = eastward ? CityHall.Leave(side, pace) : new Route(new Vector2(east, side));
            if (mail)
                for (int i = 0; i < _perSide; i++)
                {
                    int house = eastward ? i : _perSide - 1 - i;
                    route.Go(new Vector2(Road.PlotStart(house) + 0.5f * Road.Plot, side), pace).Stay(luck.Next(2, 4.5f), side > 0 ? 0 : 180);
                }
            if (eastward) route.Go(new Vector2(east, side), pace);
            else route.Enter(side, pace);
            float starts = luck.Next(0, Slot);
            return (who, route, starts, null);
        }
    }
}
