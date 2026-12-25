using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>What somebody goes out of the house for, when it isn't work.</summary>
    public enum Errand { None, Mail, Water, Sweep, Shovel, Shop, Talk, Walk }

    /// <summary>
    /// What the people who live here do with the time they're in and up. They pick the things they like best that suit the hour and the weather, and never start two
    /// days in a row the same way. An errand's an outing like going to work is, so everything that goes for one goes for the other. Like the rest of
    /// their lives, it comes from the lot and the town's clock. (docs/plan-people.md, step 2)
    /// </summary>
    public static class Errands
    {
        const float First = 7.4f, Last = 22.4f; // hours
        const float BeforeGoing = 0.4f, OnceIn = 1.1f; // hours to themselves on either side of going out
        const float Lazy = 0.2f, Meets = 0.6f, Again = 0.35f;

        /// <summary>Seconds they give themselves to get to where they're talking, and to get home.</summary>
        internal const float ToTalk = 26;

        /// <summary>Whether there's anything to see. Andy hasn't done a hose or a broom yet, so nobody waters or sweeps. (docs/briefs)</summary>
        public static bool IsDrawn(Errand what) => what != Errand.Water && what != Errand.Sweep;

        /// <summary>They're in their own yard, or right outside it, and they've left the alarm off.</summary>
        public static bool IsOutFront(Errand what) => what is Errand.Mail or Errand.Water or Errand.Sweep or Errand.Shovel or Errand.Talk;

        static readonly Errand[] Picks = { Errand.Mail, Errand.Water, Errand.Sweep, Errand.Shovel, Errand.Shop, Errand.Walk };

        static float Likes(int lot, Errand what) => new Luck(lot * 16L + (int)what, 70).Next(0.3f, 1);

        /// <summary>The shop they go to: the one on their own block, on their own side of the road.</summary>
        public static int ShopFor(int lot) => lot - lot % Business.Block + (lot % 2 == 0 ? 6 : 3);

        /// <summary>From nothing, if it's the wrong weather for it, up.</summary>
        internal static float Suits(Errand what, double from, double to)
        {
            float rain = 0, snow = 0;
            for (double at = from; at < to + 20; at += 20)
            {
                var utc = Lives.Utc(Math.Min(at, to));
                (rain, snow) = (Math.Max(rain, Weather.RainAt(utc)), Math.Max(snow, Weather.SnowAt(utc)));
            }
            bool lies = Season.IsSnowy(Lives.Utc(from));
            switch (what)
            {
                case Errand.Mail: return rain > 0 ? 0.4f : 1;
                case Errand.Shop: return rain + snow > 0 ? 0.4f : 1;
                case Errand.Water: return lies || rain > 0 || Weather.WetAt(Lives.Utc(from)) > 0 ? 0 : 1;
                case Errand.Sweep: return lies || rain > 0 ? 0 : 1;
                case Errand.Shovel: return lies ? 1.2f : 0;
                default: return rain > 0 ? 0 : snow > 0 ? 0.5f : 1;
            }
        }

        /// <summary>Whether that's something people do at this hour.</summary>
        internal static bool IsTimeFor(Errand what, float hour, int lot)
        {
            switch (what)
            {
                case Errand.Mail: return hour > 10 && hour < 20.5f; // it comes from nine on
                case Errand.Water: return hour > 8 && hour < 11 || hour > 16 && hour < 20;
                case Errand.Sweep: return hour > 8 && hour < 19;
                case Errand.Shovel: return hour > 7.5f && hour < 20;
                case Errand.Shop: return Business.On(ShopFor(lot)).IsOpenAt(hour);
                default: return hour > 8 && hour < 21.5f;
            }
        }

        static float Takes(Errand what, int lot, ref Luck luck)
        {
            switch (what)
            {
                case Errand.Mail: return luck.Next(24, 32);
                case Errand.Shovel: return luck.Next(90, 160);
                case Errand.Water: case Errand.Sweep: return luck.Next(60, 110);
                case Errand.Shop: return 2 * (Road.Plot * Math.Abs(ShopFor(lot) / 2 - lot / 2) + 24) / 1.1f + luck.Next(30, 60);
                default: return luck.Next(95, 150);
            }
        }

        /// <summary>When they're in, up, and haven't got to be anywhere soon, on the town's clock.</summary>
        static List<(double from, double to)> Free(int lot, int day)
        {
            var free = new List<(double from, double to)>();
            double from = Lives.Clock(day, First), end = Lives.Clock(day, Last);
            foreach (var trip in Lives.Going(lot, day).OrderBy(o => o.Leaves))
            {
                double until = Math.Min(end, trip.Leaves - BeforeGoing * Lives.Hour);
                if (until > from) free.Add((from, until));
                from = Math.Max(from, trip.Back + OnceIn * Lives.Hour);
            }
            if (end > from) free.Add((from, end));
            return free;
        }

        /// <summary>Who somebody next door is today. It takes turns, so everybody knows both sides, and it's never anybody around a corner. -1 for nobody.</summary>
        static int NextDoor(int lot, int day)
        {
            int house = lot / 2, other = ((house + day) & 1) == 0 ? house + 1 : house - 1;
            const int side = Business.Block / 2;
            if (other < 0 || other / side != house / side) return -1;
            int next = other * 2 + lot % 2;
            return Business.On(next) == null ? next : -1;
        }

        /// <summary>When two neighbors stop to talk today, if they do. They come out the same whichever of them's asked about.</summary>
        static (int with, double starts, float lasts)? Meeting(int lot, int day)
        {
            int with = NextDoor(lot, day);
            if (with < 0) return null;
            var luck = new Luck(day * 100003L + Math.Min(lot, with), 71);
            if (luck.Next() > Meets) return null;
            var (mine, theirs) = (Free(lot, day), Free(with, day));
            for (int i = 0; i < 6; i++)
            {
                double starts = Lives.Clock(day, luck.Next(8.5f, 21.5f));
                float lasts = luck.Next(28, 55);
                var (from, to) = (starts - ToTalk, starts + lasts + ToTalk);
                if (!mine.Exists(f => from >= f.from && to <= f.to) || !theirs.Exists(f => from >= f.from && to <= f.to) || Suits(Errand.Talk, from, to) <= 0) continue;
                return (with, starts, lasts);
            }
            return null;
        }

        /// <summary>Everything they go out for on this day, in order.</summary>
        public static List<Outing> On(int lot, int day, Func<Errand, bool> drawn = null)
        {
            drawn ??= IsDrawn;
            if ((day & 1) == 0) return Pick(lot, day, drawn, null, null);
            // Every other day's picked knowing what the ones on either side of it are like, so no two come out the same.
            var (before, after) = (Pick(lot, day - 1, drawn, null, null), Pick(lot, day + 1, drawn, null, null));
            var firsts = new HashSet<Errand>(new[] { FirstOf(before), FirstOf(after) });
            return Pick(lot, day, drawn, firsts, new HashSet<Errand>(before.Concat(after).Select(o => o.What)));
        }

        /// <summary>What they'd pick first, going by themselves.</summary>
        public static Errand FirstOf(IEnumerable<Outing> errands) => errands.FirstOrDefault(o => o.What != Errand.Talk)?.What ?? Errand.None;

        static List<Outing> Pick(int lot, int day, Func<Errand, bool> drawn, HashSet<Errand> notFirst, HashSet<Errand> lately)
        {
            var found = new List<Outing>();
            var free = Free(lot, day);
            if (free.Count == 0) return found;
            var talk = Meeting(lot, day);
            if (talk is { } meets)
            {
                var (from, to) = (meets.starts - ToTalk, meets.starts + meets.lasts + ToTalk);
                found.Add(new Outing(lot, from, to, Errand.Talk, meets.with, meets.starts, meets.lasts));
                int within = free.FindIndex(f => from >= f.from && to <= f.to);
                var (start, end) = free[within];
                free.RemoveAt(within);
                free.InsertRange(within, new[] { (start, from - BeforeGoing * Lives.Hour), (to + BeforeGoing * Lives.Hour, end) });
            }
            var luck = new Luck(day * 100003L + lot, 72);
            var done = new HashSet<Errand>();
            // They've got their own walks already.
            if (Lives.RoutineOf(lot) == Routine.HomeALot) done.Add(Errand.Walk);
            foreach (var (from, to) in free)
            {
                double now = from + luck.Next(0, 0.5f) * Lives.Hour;
                while (now < to)
                {
                    if (luck.Next() >= Lazy)
                    {
                        (Errand what, float score, float takes) best = default, second = default;
                        foreach (var what in Picks)
                        {
                            float takes = Takes(what, lot, ref luck), whim = luck.Next(0.7f, 1.3f);
                            double ends = now + takes;
                            if (!drawn(what) || done.Contains(what) || ends > to || done.Count == (done.Contains(Errand.Walk) ? 1 : 0) && notFirst?.Contains(what) == true) continue;
                            if (!IsTimeFor(what, Lives.HourOf(now), lot) || !IsTimeFor(what, Lives.HourOf(ends), lot)) continue;
                            float score = Likes(lot, what) * whim * Suits(what, now, ends) * (lately?.Contains(what) == true ? Again : 1);
                            if (score <= 0) continue;
                            if (score > best.score) (second, best) = (best, (what, score, takes));
                            else if (score > second.score) second = (what, score, takes);
                        }
                        // One of the best two, and the better one more often.
                        var picked = luck.Next() * (best.score + second.score) < best.score ? best : second;
                        if (picked.what != Errand.None)
                        {
                            done.Add(picked.what);
                            found.Add(new Outing(lot, now, now + picked.takes, picked.what, picked.what == Errand.Shop ? ShopFor(lot) : -1));
                            now += picked.takes;
                        }
                    }
                    now += luck.Next(0.6f, 1.7f) * Lives.Hour;
                }
            }
            found.Sort((a, b) => a.Leaves.CompareTo(b.Leaves));
            return found;
        }

        // Where they go

        const float Sidewalk = 4.75f, OutOfTheWay = Road.Edge - 0.3f, Least = 6;

        /// <summary>The way there and back, which takes exactly as long as they're out for.</summary>
        internal static Route WayFor(Outing errand, IReadOnlyList<Vector2> yard, float walk, ref float pace)
        {
            int lot = errand.Lot;
            float side = lot % 2 == 0 ? 1 : -1, lasts = (float)(errand.Back - errand.Leaves);
            var curb = new Vector2(yard[^1].X, walk);
            var luck = new Luck(lot * 1000003L + (long)(errand.Leaves / 60), 73);
            // Where they stop, which way they face there, and how much of the time that's for.
            var way = new List<(Vector2 at, float stays, float yaw, string doing)>();
            void Go(Vector2 to) => way.Add((to, 0, 0, null));
            void Stop(float share, float yaw, string doing) => way[^1] = (way[^1].at, share, yaw, doing);
            float away = side > 0 ? 180 : 0; // from the house

            switch (errand.What)
            {
                case Errand.Mail:
                {
                    var (box, there) = Lives.WayToMail(lot);
                    foreach (var p in there) Go(p);
                    Stop(1, Route.YawOf(box - way[^1].at), "mail");
                    break;
                }
                case Errand.Water:
                    // The lawn on one side of the walk or the other.
                    foreach (var p in Lives.WayTo(lot, yard[^1] + new Vector2((luck.Next() < 0.5 ? -1 : 1) * luck.Next(1.5f, 3.5f), side * 1.2f))) Go(p);
                    Stop(1, away + luck.Next(-50, 50), "water");
                    break;
                case Errand.Shovel:
                case Errand.Sweep:
                {
                    // Down the walk from the door, a bit at a time, and the sidewalk in front of it.
                    string doing = errand.What == Errand.Shovel ? "shovel" : "sweep";
                    float all = 0;
                    for (int i = 1; i < yard.Count; i++) all += Vector2.Distance(yard[i - 1], yard[i]);
                    float next = Math.Min(2, all * 0.5f), gone = 0;
                    for (int i = 1; i < yard.Count; i++)
                    {
                        float leg = Vector2.Distance(yard[i - 1], yard[i]);
                        for (; next < gone + leg; next += 1.3f)
                        {
                            Go(Vector2.Lerp(yard[i - 1], yard[i], (next - gone) / leg));
                            Stop(1, Route.YawOf(yard[i] - yard[i - 1]), doing);
                        }
                        gone += leg;
                        Go(yard[i]);
                    }
                    for (int i = -1; i <= 1; i++)
                    {
                        Go(curb + new Vector2(i * 1.3f, 0));
                        Stop(1, away, doing);
                    }
                    Go(curb);
                    break;
                }
                case Errand.Talk:
                {
                    int house = lot / 2, other = errand.Other / 2;
                    float between = Road.PlotStart(Math.Max(house, other)), mine = house < other ? -0.6f : 0.6f;
                    foreach (var p in yard.Skip(1)) Go(p);
                    Go(curb);
                    Go(new Vector2(between + mine * 3, walk));
                    Go(new Vector2(between + mine, side * OutOfTheWay));
                    float far = 0;
                    var at = yard[0];
                    foreach (var leg in way) (far, at) = (far + Vector2.Distance(at, leg.at), leg.at);
                    pace = Math.Max(pace, far / (Errands.ToTalk - 1));
                    float early = (float)(errand.Meets - errand.Leaves) - far / pace, faces = mine < 0 ? 90 : 270;
                    // They wait for each other, and whoever's first is home first.
                    var talk = new Route(yard[0]);
                    foreach (var leg in way) talk.Go(leg.at, pace);
                    talk.Stay(early, faces).Stay(errand.Talks, faces, "talk");
                    for (int i = way.Count - 2; i >= 0; i--) talk.Go(way[i].at, far / ToTalk);
                    return talk.Go(yard[0], far / ToTalk);
                }
                case Errand.Shop:
                {
                    int shop = errand.Other;
                    var floor = ShopFloor.Of(Business.On(shop));
                    foreach (var p in yard.Skip(1)) Go(p);
                    Go(curb);
                    var shopWay = floor.WayIn.Select(p => Lives.OnRoad(shop, p)).ToList();
                    Go(new Vector2(shopWay[0].X, walk));
                    foreach (var p in shopWay) Go(p);
                    int here = -1;
                    for (int i = 0; i < 2 && floor.Stops.Count > 0; i++)
                    {
                        int to = luck.Next(floor.Stops.Count);
                        if (to == here) continue;
                        foreach (var p in floor.Way(here, to)) Go(Lives.OnRoad(shop, p));
                        Stop(luck.Next(0.7f, 1.3f), floor.Stops[to].yaw + (shop % 2 == 0 ? 0 : 180), "browse");
                        here = to;
                    }
                    if (here < 0) Stop(1, way.Count > 1 ? Route.YawOf(way[^1].at - way[^2].at) : 0, "browse");
                    else foreach (var p in floor.Way(here, -1)) Go(Lives.OnRoad(shop, p));
                    foreach (var p in Enumerable.Reverse(shopWay)) Go(p);
                    Go(new Vector2(shopWay[0].X, walk));
                    Go(curb);
                    break;
                }
            }
            // Whatever way they came through their own yard, they go back the same.
            if (errand.What is Errand.Mail or Errand.Water) for (int i = way.Count - 2; i >= 0; i--) Go(way[i].at);
            else foreach (var p in Enumerable.Reverse(yard).Take(yard.Count - 1)) Go(p);
            Go(yard[0]);

            float length = 0, shares = 0;
            var last = yard[0];
            foreach (var leg in way) (length, shares, last) = (length + Vector2.Distance(last, leg.at), shares + leg.stays, leg.at);
            pace = Math.Max(pace, length / Math.Max(1, lasts - Least));
            float spare = lasts - length / pace;
            var route = new Route(yard[0]);
            foreach (var leg in way)
            {
                route.Go(leg.at, pace);
                if (leg.stays > 0) route.Stay(spare * leg.stays / shares, leg.yaw, leg.doing);
            }
            return route;
        }
    }

    /// <summary>The inside of a shop, for a customer: the way in from the curb, and the shelves worth stopping at. Everything's measured on the shop's own lot.</summary>
    public sealed class ShopFloor
    {
        const int Most = 6;

        /// <summary>From the edge of the lot to just inside the door.</summary>
        public readonly List<Vector2> WayIn;
        public readonly List<(Vector2 at, float yaw)> Stops = new List<(Vector2, float)>();

        readonly Dictionary<(int, int), List<Vector2>> _ways = new Dictionary<(int, int), List<Vector2>>();

#pragma warning disable UAL0010, UAL0013 // the shops never change
        static readonly ConcurrentDictionary<string, ShopFloor> Known = new ConcurrentDictionary<string, ShopFloor>();
#pragma warning restore UAL0010, UAL0013

        public static ShopFloor Of(Business shop) => Known.GetOrAdd(shop.Id, _ => new ShopFloor(shop));

        /// <summary>From one stop to another, a corner at a time. -1 is just inside the door.</summary>
        public List<Vector2> Way(int from, int to) => _ways[(from, to)];

        ShopFloor(Business shop)
        {
            var house = shop.Layout();
            static Vector2 Flat(Vector3 p) => new Vector2(p.X, p.Z);
            WayIn = BreakIn.WayOut(house).Select(Flat).Reverse().ToList();
            if (WayIn.Count < 2) return;
            var map = BreakIn.FloorOf(house);
            map.Only = p => !shop.IsForStaff(p); // no cutting a corner behind the counter
            var door = map.NodeAt(new Vector3(WayIn[^1].X, 0, WayIn[^1].Y));
            var reach = map.Reach(door);
            // In front of something, on the customers' side of the counter, and spread out.
            var spots = new List<Tile>();
            foreach (var thing in house.Furniture.Where(f => f.Position.Y < 1).OrderBy(f => new Luck((long)(f.Position.X * 100) * 7919 + (long)(f.Position.Z * 100), 74).Next()))
            {
                var by = map.NodeAt(thing.Position + HouseLayout.Facing(thing.Yaw) * (thing.Box.Z / 2 + 0.45f));
                if (!reach.ContainsKey(by) || by.Y != 0 || !house.IsInside(by.Center) || by.Equals(door) || spots.Any(s => Math.Abs(s.X - by.X) + Math.Abs(s.Z - by.Z) < 3)) continue;
                spots.Add(by);
                Stops.Add((Flat(map.PointOf(by)), HouseLayout.YawOf(thing.Position - map.PointOf(by))));
                if (Stops.Count == Most) break;
            }
            for (int a = -1; a < spots.Count; a++)
                for (int b = -1; b < spots.Count; b++)
                    if (a != b) _ways[(a, b)] = BreakIn.Straightened(map, map.PointOf(a < 0 ? door : spots[a]), b < 0 ? door : spots[b]).Select(Flat).ToList();
        }
    }
}
