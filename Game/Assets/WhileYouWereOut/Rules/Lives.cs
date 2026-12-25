using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>What somebody's days are like.</summary>
    public enum Routine { Days, OutLate, Nights, HomeALot }

    /// <summary>One time that somebody leaves their house, and comes back. Times are seconds on the town's clock. (Lives.Clock)</summary>
    public sealed class Outing
    {
        const float Strolling = 1.05f, Brisk = 1.25f, Hurrying = 3.2f;

        public readonly int Lot;
        public readonly double Leaves, Back;

        /// <summary>They've gone away for a few days, and the mail's piling up.</summary>
        public readonly bool Away;

        /// <summary>Only around the block, so they're on the sidewalk for all of it.</summary>
        public readonly bool Stroll;

        (int perSide, Route there, Route back, float pace)? _way;
        ParkedCar? _car;

        /// <summary>When their car sets off, and when it's back in its spot, or null if they go on foot.</summary>
        public (double starts, double stops)? Drives(int perSide)
        {
            var way = Way(perSide);
            return _car == null || Stroll ? ((double, double)?)null : (Leaves + way.there.Lasts + OwnersCars.GetsIn, Back - way.back.Lasts - OwnersCars.GetsIn);
        }

        (int perSide, Route there, Route back, float pace) Way(int perSide)
        {
            var way = _way is { } known && known.perSide == perSide ? known : MakeWay(perSide);
            _way = way;
            return way;
        }

        public Outing(int lot, double leaves, double back, bool away = false, bool stroll = false) => (Lot, Leaves, Back, Away, Stroll) = (lot, leaves, back, away, stroll);

        /// <summary>Where they are, if they're somewhere they can be seen. The first number's how far along the road that is, and the second's how far to the left.</summary>
        public Route.Moment? Seen(double now, int perSide, out float pace)
        {
            var way = Way(perSide);
            pace = way.pace;
            if (now < Leaves || now >= Back) return null;
            if (now - Leaves < way.there.Lasts) return way.there.At((float)(now - Leaves));
            return way.back != null && Back - now <= way.back.Lasts ? way.back.At(way.back.Lasts - (float)(Back - now)) : (Route.Moment?)null;
        }

        (int perSide, Route there, Route back, float pace) MakeWay(int perSide)
        {
            var luck = new Luck(Lot * 1000003L + (long)(Leaves / 60), 47);
            var yard = Lives.WayOut(Lot);
            float side = Lot % 2 == 0 ? 1 : -1, walk = side * (Sidewalk + luck.Next(-0.25f, 0.25f)), pace = luck.Next(Strolling, Brisk);
            var curb = new Vector2(yard[^1].X, walk);
            float inYard = 0;
            for (int i = 1; i < yard.Count; i++) inYard += Vector2.Distance(yard[i - 1], yard[i]);
            inYard += Vector2.Distance(yard[^1], curb);

            Route Leaving(float at)
            {
                var route = new Route(yard[0]);
                foreach (var p in yard.Skip(1)) route.Go(p, at);
                return route.Go(curb, at);
            }
            Route Returning(Route route, float at)
            {
                route.Go(curb, at);
                foreach (var p in yard.Reverse()) route.Go(p, at);
                return route;
            }

            float west = Road.FootWest, east = Road.NorthEnd(perSide) + Road.OutOfSight;
            float lasts = (float)(Back - Leaves);
            if (Stroll)
            {
                float far = lasts * pace / 2 - inYard;
                int way = curb.X - far < Road.FootWest + Road.OutOfSight + 2 ? 1 : curb.X + far > Road.NorthEnd(perSide) - 2 ? -1 : luck.Next() < 0.5 ? 1 : -1;
                return (perSide, Returning(Leaving(pace).Go(new Vector2(curb.X + way * far, walk), pace), pace), null, pace);
            }
            _car = ParkedCars.Of(Lot);
            if (_car is { } car)
            {
                // Along the sidewalk to it, and over to the door.
                var by = new Vector2(car.Along, walk);
                var door = new Vector2(car.Along, side * AtCar);
                return (perSide, Leaving(pace).Go(by, pace).Go(door, pace), Returning(new Route(door).Go(by, pace), pace), pace);
            }
            // Whichever end of town's nearer. In a big one, somebody in the middle has to step on it.
            float to = curb.X - west < east - curb.X ? west : east, all = MathF.Abs(to - curb.X) + inYard;
            pace = Math.Clamp(all * 2 / (lasts * 0.9f), pace, Hurrying);
            var end = new Vector2(to, walk);
            return (perSide, Leaving(pace).Go(end, pace), Returning(new Route(end), pace), pace);
        }

        const float Sidewalk = 4.75f, AtCar = 4.35f;
    }

    /// <summary>
    /// The people in the houses that aren't anybody's: when they go out, when they come back, and the way they go. All of it comes from the lot
    /// and the town's clock, so every game and the server know it without being told. Days in town are an hour long. (docs/plan-people.md)
    /// </summary>
    public static class Lives
    {
        /// <summary>One hour in town, in real seconds.</summary>
        public const double Hour = TownClock.DaySeconds / 24.0;

        /// <summary>Days in a row that somebody's either away or not, and how often they are.</summary>
        const int Stretch = 4;
        const double AwayShare = 0.38;

        /// <summary>Seconds before they go that they head for the door, and after they're back that it takes them to settle in.</summary>
        public const float GetsReady = 20;

        const float StepsLively = 1.3f, Opens = 0.7f, Shuts = 2.2f;

        /// <summary>Whoever lives on a lot, on the street. The rest of the people out there have numbers above none.</summary>
        public static int IdOf(int lot) => -1 - lot;

        /// <summary>What the town's clock says, in seconds.</summary>
        public static double Clock(int day, float hour) => day * (double)TownClock.DaySeconds + hour * Hour;
        public static double Clock(DateTime utc) => TownClock.DayAt(utc) * (double)TownClock.DaySeconds + utc.Ticks / (double)TimeSpan.TicksPerSecond % TownClock.DaySeconds;

        static float HourOf(double clock) => (float)((clock % TownClock.DaySeconds + TownClock.DaySeconds) % TownClock.DaySeconds / Hour);

        public static Routine RoutineOf(int lot)
        {
            double roll = new Luck(lot + 1, 45).Next();
            return roll < 0.53 ? Routine.Days : roll < 0.70 ? Routine.OutLate : roll < 0.86 ? Routine.Nights : Routine.HomeALot;
        }

        // Which stretch of days that is for them, since they don't all go away on the same one.
        static int StretchOf(int lot, int day, out int into)
        {
            int moved = day + new Luck(lot + 1, 46).Next(Stretch), stretch = (int)Math.Floor(moved / (double)Stretch);
            into = moved - stretch * Stretch;
            return stretch;
        }

        static bool IsAway(int lot, int day, out int into) => new Luck(StretchOf(lot, day, out into) * 100003L + lot, 48).Next() < AwayShare;

        /// <summary>Every time they go out that starts on this day.</summary>
        static IEnumerable<Outing> From(int lot, int day)
        {
            double Time(float hour, int which)
            {
                // Everybody's a bit different, and nobody's the same to the minute two days in a row.
                float own = new Luck(lot * 16L + which, 49).Next(-0.5f, 0.5f), today = new Luck((day * 100003L + lot) * 16 + which, 50).Next(-1 / 6f, 1 / 6f);
                return Clock(day, hour + own + today);
            }
            if (IsAway(lot, day, out int into))
            {
                if (into == 0) yield return new Outing(lot, Time(10, 0), Time(18.5f, 1) + (Stretch - 1) * TownClock.DaySeconds, away: true);
                yield break;
            }
            switch (RoutineOf(lot))
            {
                case Routine.Days: yield return new Outing(lot, Time(8, 2), Time(17.5f, 3)); break;
                case Routine.OutLate: yield return new Outing(lot, Time(8, 2), Time(24, 3)); break;
                case Routine.Nights: yield return new Outing(lot, Time(20, 2), Time(32, 3)); break;
                default:
                    foreach (var (hour, which) in new[] { (10f, 2), (15f, 3) })
                    {
                        double leaves = Time(hour, which);
                        yield return new Outing(lot, leaves, leaves + new Luck(day * 100003L + lot, (ulong)(50 + which)).Next(1, 1.5f) * Hour, stroll: true);
                    }
                    break;
            }
        }

#pragma warning disable UAL0010, UAL0013 // it only ever comes out the same
        static readonly ConcurrentDictionary<int, (int day, Outing[] outings)> Known = new ConcurrentDictionary<int, (int, Outing[])>();
        static readonly ConcurrentDictionary<int, IReadOnlyList<Vector2>> Ways = new ConcurrentDictionary<int, IReadOnlyList<Vector2>>();
#pragma warning restore UAL0010, UAL0013

        /// <summary>Every time they go out that has anything to do with this day.</summary>
        static Outing[] On(int lot, int day)
        {
            if (Known.TryGetValue(lot, out var known) && known.day == day) return known.outings;
            var found = Enumerable.Range(day - Stretch, Stretch + 1).SelectMany(d => From(lot, d)).Where(o => o.Back > Clock(day, 0) - GetsReady).ToArray();
            // The same ones as before, if it had them, since they've worked out which way they go.
            for (int i = 0; known.outings != null && i < found.Length; i++) found[i] = Array.Find(known.outings, o => o.Leaves == found[i].Leaves) ?? found[i];
            Known[lot] = (day, found);
            return found;
        }

        static Outing[] On(int lot, double clock) => On(lot, (int)Math.Floor(clock / TownClock.DaySeconds));

        /// <summary>The time they're out right now, or null if they're in.</summary>
        public static Outing OutNow(int lot, double clock)
        {
            foreach (var outing in On(lot, clock))
                if (clock >= outing.Leaves && clock < outing.Back) return outing;
            return null;
        }

        /// <summary>Whether they're in. Late is how long something on the street has held them up.</summary>
        public static bool IsHome(int lot, double clock, float late = 0)
        {
            if (OutNow(lot, clock) != null) return false;
            return late <= 0 || !(OutNow(lot, clock - late) is { } was) || was.Leaves > clock - late - 1;
        }

        /// <summary>Full days' worth of mail that's piled up, or 0 if they've been in.</summary>
        public static int MailAt(int lot, double clock) => OutNow(lot, clock) is { Away: true } trip ? (int)((clock - trip.Leaves) / TownClock.DaySeconds + 0.6) : 0;

        /// <summary>Whether they're on their way through the front door.</summary>
        public static bool IsDoorOpen(int lot, double clock)
        {
            foreach (var outing in On(lot, clock))
                if (clock > outing.Leaves - Opens && clock < outing.Leaves + Shuts || clock > outing.Back - Shuts && clock < outing.Back + Opens) return true;
            return false;
        }

        /// <summary>Whether they're about to reach their own front door, and have it open already.</summary>
        public static bool IsArriving(int lot, double clock) => OutNow(lot, clock) is { } trip && trip.Back - clock < Shuts;

        /// <summary>What they're doing at home at this moment, and on their way to the door or back from it.</summary>
        public static EntityState Inside(AtHome home, int lot, double clock)
        {
            foreach (var outing in On(lot, clock))
            {
                double left = outing.Leaves - clock, since = clock - outing.Back;
                if (left >= 0 && left < GetsReady) return home.Between(outing.Leaves, home.UpFrom(home.At(HourOf(outing.Leaves - GetsReady))), home.Door, (float)(GetsReady - left), StepsLively);
                if (since >= 0 && since < GetsReady) return home.Between(outing.Back, home.Door, home.UpFrom(home.At(HourOf(outing.Back + GetsReady))), (float)since, StepsLively);
            }
            return home.At(HourOf(clock));
        }

        /// <summary>
        /// From just inside the front door to the edge of the yard, going by how far along the road that is and how far to the left. It's around
        /// whatever's in the way.
        /// </summary>
        public static IReadOnlyList<Vector2> WayOut(int lot) => Ways.GetOrAdd(lot, l =>
        {
            float along = Road.PlotStart(l / 2);
            return BreakIn.WayOut(StandIns.For(l)).Select(p => l % 2 == 0 ? new Vector2(along + HouseLayout.Yard + p.X, Road.ToLot + p.Z)
                : new Vector2(along + Road.Plot - HouseLayout.Yard - p.X, -Road.ToLot - p.Z)).ToList();
        });

        /// <summary>Everybody who's out on foot from one of these houses, and in sight. carLate is how late the road's made somebody who's driving home, by lot.</summary>
        public static IEnumerable<Townsperson> Out(DateTime utc, int perSide, Func<int, bool> livesThere, Func<int, float> late, Func<int, float> carLate = null)
        {
            double clock = Clock(utc);
            for (int lot = 0; lot < perSide * 2; lot++)
            {
                if (Business.On(lot) != null || !livesThere(lot)) continue;
                double then = clock - (late?.Invoke(IdOf(lot)) ?? 0) - (carLate?.Invoke(lot) ?? 0);
                if (!(OutNow(lot, then) is { } outing) || !(outing.Seen(then, perSide, out float pace) is { } m)) continue;
                var at = Road.At(m.At.X, m.At.Y);
                yield return new Townsperson
                {
                    Id = IdOf(lot), Skin = Outfits.AtHome(Outfits.Resident(lot), lot), X = at.X, Z = at.Y, Yaw = Road.Turned(m.At.X, m.Yaw), Speed = m.Speed, Pace = pace, Way = m.Yaw < 180 && m.Yaw >= 0 ? 1 : -1,
                };
            }
        }
    }

    public sealed partial class BreakIn
    {
        /// <summary>The way from just inside the front door to the front edge of the yard, for whoever lives there.</summary>
        internal static List<Vector3> WayOut(HouseLayout house)
        {
            var way = new List<Vector3>();
            if (!house.TryGetFrontDoor(out var door, out var outward)) return way;
            var job = new BreakIn(house);
            var map = new DogMap(job, job.Solid, true) { ThroughDoors = true, OnRoad = _ => false };
            var from = map.PointOf(map.NodeAt(door.Center - outward * 0.6f));
            way.Add(from);
            // As straight out as there is.
            var reach = map.Reach(map.NodeAt(from));
            float first = (door.Center + outward).X;
            var edge = reach.Keys.Where(t => t.Y == 0 && t.Z == -HouseLayout.Yard && t.X >= -1 && t.X <= HouseLayout.LotSize).OrderBy(t => reach[t].steps + MathF.Abs(t.Center.X - first) * 0.1f).ThenBy(t => t.X).ToList();
            if (edge.Count == 0) return way;
            var rest = map.Path(map.NodeAt(from), edge[0], out _).Select(map.PointOf).ToList();
            // Whichever's the farthest along that they can walk straight to, and again from there.
            for (int i = 0; i < rest.Count;)
            {
                int to = i;
                for (int j = rest.Count - 1; j > i; j--)
                    if (map.IsClear(way[^1], rest[j]))
                    {
                        to = j;
                        break;
                    }
                way.Add(rest[to]);
                i = to + 1;
            }
            return way;
        }
    }
}
