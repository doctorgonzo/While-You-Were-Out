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

        /// <summary>What it's for, if it isn't work, and which lot that's to do with: the shop's, or their neighbor's. -1 for neither. (Errands)</summary>
        public readonly Errand What;
        public readonly int Other = -1;

        /// <summary>When the two of them start talking, and for how many seconds.</summary>
        public readonly double Meets;
        public readonly float Talks;

        (int perSide, Route there, Route back, float pace)? _way, _instead;
        ParkedCar? _car;

        /// <summary>When their car sets off, and when it's back in its spot, or null if they go on foot.</summary>
        public (double starts, double stops)? Drives(int perSide)
        {
            if (What != Errand.None || Stroll) return null;
            var way = Way(perSide);
            return _car == null ? ((double, double)?)null : (Leaves + way.there.Lasts + OwnersCars.GetsIn, Back - way.back.Lasts - OwnersCars.GetsIn);
        }

        (int perSide, Route there, Route back, float pace) Way(int perSide, bool instead = false)
        {
            var way = (instead ? _instead : _way) is { } known && known.perSide == perSide ? known : MakeWay(perSide, instead);
            if (instead) _instead = way;
            else _way = way;
            return way;
        }

        public Outing(int lot, double leaves, double back, bool away = false, bool stroll = false) => (Lot, Leaves, Back, Away, Stroll) = (lot, leaves, back, away, stroll);

        internal Outing(int lot, double leaves, double back, Errand what, int other = -1, double meets = 0, float talks = 0) =>
            (Lot, Leaves, Back, What, Other, Meets, Talks, Stroll) = (lot, leaves, back, what, other, meets, talks, what == Errand.Walk);

        /// <summary>
        /// Where they are, if they're somewhere they can be seen. The first number's how far along the road that is, and the second's how far to the left.
        /// isThere is whether a shop or a house is still one of ours. If a player has it now, they go for a walk instead, for as long.
        /// </summary>
        public Route.Moment? Seen(double now, int perSide, out float pace, Func<int, bool> isThere = null)
        {
            var way = Way(perSide, Other >= 0 && isThere?.Invoke(Other) == false);
            pace = way.pace;
            if (now < Leaves || now >= Back) return null;
            if (now - Leaves < way.there.Lasts) return way.there.At((float)(now - Leaves));
            return way.back != null && Back - now <= way.back.Lasts ? way.back.At(way.back.Lasts - (float)(Back - now)) : (Route.Moment?)null;
        }

        (int perSide, Route there, Route back, float pace) MakeWay(int perSide, bool instead)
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
            if (What != Errand.None && !Stroll && !instead)
            {
                var errand = Errands.WayFor(this, yard, walk, ref pace);
                return (perSide, errand, null, pace);
            }
            if (Stroll || instead)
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
            float to = curb.X - west < east - curb.X ? west : east, all = MathF.Abs(to - curb.X) + inYard + (to == west ? CityHall.Far : 0);
            pace = Math.Clamp(all * 2 / (lasts * 0.9f), pace, Hurrying);
            if (to == west) return (perSide, Leaving(pace).Enter(walk, pace), Returning(CityHall.Leave(walk, pace), pace), pace);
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

        /// <summary>And back again. The days are counted from 1940 or so, and start over a long time from now.</summary>
        public static DateTime Utc(double clock) => new DateTime((long)((17_000_000.0 * TownClock.DaySeconds + clock) * TimeSpan.TicksPerSecond), DateTimeKind.Utc);

        public static float HourOf(double clock) => (float)((clock % TownClock.DaySeconds + TownClock.DaySeconds) % TownClock.DaySeconds / Hour);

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
        static IEnumerable<Outing> From(int lot, int day) => day < 0 ? Enumerable.Empty<Outing>() : Work(lot, day);

        static IEnumerable<Outing> Work(int lot, int day)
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
        static readonly ConcurrentDictionary<int, (Vector2 box, IReadOnlyList<Vector2> way)> MailWays = new ConcurrentDictionary<int, (Vector2, IReadOnlyList<Vector2>)>();
#pragma warning restore UAL0010, UAL0013

        /// <summary>Every time they go to work or away that has anything to do with this day.</summary>
        public static IEnumerable<Outing> Going(int lot, int day) => Enumerable.Range(day - Stretch, Stretch + 1).SelectMany(d => From(lot, d)).Where(o => o.Back > Clock(day, 0) - GetsReady);

        /// <summary>Every time they go out that has anything to do with this day.</summary>
        static Outing[] On(int lot, int day)
        {
            if (Known.TryGetValue(lot, out var known) && known.day == day) return known.outings;
            var found = Going(lot, day).Concat(Errands.On(lot, day)).ToArray(); // nobody's out on an errand at midnight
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
        public static bool IsHome(int lot, double clock, float late = 0) => OutNow(lot, clock - late) == null;

        /// <summary>Whether they're in, on time or late, and aren't about to go anywhere. Then nobody can tell how late they are, and it can be forgotten.</summary>
        public static bool IsSettled(int lot, double clock, float late)
        {
            double from = Math.Min(clock, clock - late) - GetsReady - 1, to = Math.Max(clock, clock - late) + GetsReady + 1;
            bool Clear(double when)
            {
                foreach (var outing in On(lot, when))
                    if (outing.Leaves < to && outing.Back > from) return false;
                return true;
            }
            return Clear(clock) && Clear(clock - late);
        }

        /// <summary>Whether they're only out front, with the alarm off behind them. (Errands)</summary>
        public static bool IsOutFront(int lot, double clock) => OutNow(lot, clock) is { } trip && Errands.IsOutFront(trip.What);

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
            return BreakIn.WayOut(StandIns.For(l)).Select(p => OnRoad(l, new Vector2(p.X, p.Z))).ToList();
        });

        /// <summary>A spot on a lot, going by how far along the road it is and how far to the left.</summary>
        internal static Vector2 OnRoad(int lot, Vector2 p)
        {
            float along = Road.PlotStart(lot / 2);
            return lot % 2 == 0 ? new Vector2(along + HouseLayout.Yard + p.X, Road.ToLot + p.Y) : new Vector2(along + Road.Plot - HouseLayout.Yard - p.X, -Road.ToLot - p.Y);
        }

        /// <summary>Where their mailbox is, and the way to it from just inside the front door.</summary>
        internal static (Vector2 box, IReadOnlyList<Vector2> way) WayToMail(int lot) => MailWays.GetOrAdd(lot, l =>
        {
            var box = OnRoad(l, FrontYard.Mailbox(StandIns.For(l)) ?? default);
            return (box, WayTo(l, box));
        });

        /// <summary>Works out every way there is through a yard or a shop. It takes a while, so it's for a thread that has nothing better to do.</summary>
        public static void FindWays(int perSide)
        {
            for (int lot = 0; lot < perSide * 2; lot++)
                if (Business.On(lot) is { } shop) ShopFloor.Of(shop);
                else
                {
                    WayOut(lot);
                    WayToMail(lot);
                }
        }

        /// <summary>From just inside the front door to as near as they can stand to a spot in the front yard.</summary>
        internal static List<Vector2> WayTo(int lot, Vector2 spot)
        {
            float along = Road.PlotStart(lot / 2);
            var on = lot % 2 == 0 ? new Vector2(spot.X - along - HouseLayout.Yard, spot.Y - Road.ToLot) : new Vector2(along + Road.Plot - HouseLayout.Yard - spot.X, -Road.ToLot - spot.Y);
            return BreakIn.WayOut(StandIns.For(lot), on).Select(p => OnRoad(lot, new Vector2(p.X, p.Z))).ToList();
        }

        /// <summary>Everybody who's out on foot from one of these houses, and in sight. carLate is how late the road's made somebody who's driving home, by lot.</summary>
        public static IEnumerable<Townsperson> Out(DateTime utc, int perSide, Func<int, bool> livesThere, Func<int, float> late, Func<int, float> carLate = null, Func<int, bool> isThere = null)
        {
            double clock = Clock(utc);
            for (int lot = 0; lot < perSide * 2; lot++)
            {
                if (Business.On(lot) != null || !livesThere(lot)) continue;
                double then = clock - (late?.Invoke(IdOf(lot)) ?? 0) - (carLate?.Invoke(lot) ?? 0);
                if (!(OutNow(lot, then) is { } outing) || !(outing.Seen(then, perSide, out float pace, isThere) is { } m)) continue;
                var at = Road.At(m.At.X, m.At.Y);
                yield return new Townsperson
                {
                    Id = IdOf(lot), Skin = Outfits.AtHome(Outfits.Resident(lot), lot), X = at.X, Z = at.Y, Yaw = Road.Turned(m.At.X, m.Yaw), Speed = m.Speed, Doing = m.Doing, Pace = pace, Way = m.Yaw < 180 && m.Yaw >= 0 ? 1 : -1,
                };
            }
        }
    }

    public sealed partial class BreakIn
    {
        /// <summary>The way from just inside the front door to the front edge of the yard, for whoever lives there. Or to as near as they can stand to a spot out there.</summary>
        internal static List<Vector3> WayOut(HouseLayout house, Vector2? spot = null)
        {
            var way = new List<Vector3>();
            if (!house.TryGetFrontDoor(out var door, out var outward)) return way;
            var map = FloorOf(house);
            var from = map.PointOf(map.NodeAt(door.Center - outward * 0.6f));
            way.Add(from);
            var reach = map.Reach(map.NodeAt(from));
            if (spot is { } want)
            {
                float Off(Tile t) => Vector2.Distance(new Vector2(map.PointOf(t).X, map.PointOf(t).Z), want);
                // Not in the way of whatever it is.
                var by = reach.Keys.Where(t => t.Y == 0 && t.Z < 0 && t.Z >= -HouseLayout.Yard && !house.IsInside(t.Center) && Off(t) > 0.45f).OrderBy(t => MathF.Round(Off(t), 1)).ThenBy(t => reach[t].steps).ThenBy(t => t.X).ThenBy(t => t.Z).ToList();
                if (by.Count > 0) way.AddRange(Straightened(map, from, by[0]));
                return way;
            }
            // As straight out as there is.
            float first = (door.Center + outward).X;
            var edge = reach.Keys.Where(t => t.Y == 0 && t.Z == -HouseLayout.Yard && t.X >= -1 && t.X <= HouseLayout.LotSize).OrderBy(t => reach[t].steps + MathF.Abs(t.Center.X - first) * 0.1f).ThenBy(t => t.X).ToList();
            if (edge.Count == 0) return way;
            way.AddRange(Straightened(map, from, edge[0]));
            return way;
        }

        /// <summary>Where somebody can walk in and around a house, opening the doors they come to.</summary>
        internal static DogMap FloorOf(HouseLayout house)
        {
            var job = new BreakIn(house);
            return new DogMap(job, job.Solid, true) { ThroughDoors = true, OnRoad = _ => false };
        }

        /// <summary>The way from one spot to another, without the first, and with no more corners than it needs.</summary>
        internal static List<Vector3> Straightened(DogMap map, Vector3 from, Tile to)
        {
            var way = new List<Vector3>();
            var rest = map.Path(map.NodeAt(from), to, out _).Select(map.PointOf).ToList();
            // Whichever's the farthest along that they can walk straight to, and again from there.
            for (int i = 0; i < rest.Count;)
            {
                int next = i;
                for (int j = rest.Count - 1; j > i; j--)
                    if (map.IsClear(way.Count > 0 ? way[^1] : from, rest[j]))
                    {
                        next = j;
                        break;
                    }
                way.Add(rest[next]);
                i = next + 1;
            }
            return way;
        }
    }
}
