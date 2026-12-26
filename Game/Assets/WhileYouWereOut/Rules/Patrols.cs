using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    public enum PatrolKind { OnFoot, Car, Unmarked }

    /// <summary>One police officer on the street, as they are at some moment. X and Z are on the map, and so is the way they're facing.</summary>
    public struct Officer
    {
        /// <summary>The same for everyone who sees them.</summary>
        public int Id;
        public PatrolKind Kind;
        public float X, Z, Yaw, Speed;
        public string Doing, Skin;

        /// <summary>The same spot, measured along the road. Nothing for somebody who isn't on a round.</summary>
        public float Along, Left;

        /// <summary>Somebody's cut the power at the jail, and they can't see half as far.</summary>
        public bool InTheDark;

        /// <summary>There's a shepherd walking next to them.</summary>
        public bool HasDog;

        /// <summary>The way the street goes there, which is how a car stays.</summary>
        public float Heading;

        /// <summary>They've heard something, and they're looking at where it came from.</summary>
        public bool Listening;
    }

    /// <summary>
    /// The police on their rounds. Like the weather, it comes from the real time, so everybody sees the same ones in the same places,
    /// and the server knows where they are without being told.
    /// </summary>
    public sealed class Patrols
    {
        const double WithDog = 0.45; // of the ones on foot
        const int Slot = 300; // seconds. There's at most one that sets out in each
        const double Chance = 0.6;
        const float Walking = 1.4f, Cruising = 5, Creeping = 4, Sidewalk = 4.75f, Lane = 1; // meters, and meters a second

        readonly int _perSide;
        readonly Dictionary<long, List<(Officer officer, Route route, float starts)>> _rounds = new Dictionary<long, List<(Officer, Route, float)>>();

        /// <summary>For trying one out: only this kind, setting out at this time.</summary>
        public (PatrolKind kind, DateTime from)? Fixed;

        /// <summary>Whoever's sitting in a car outside somebody's house, on top of the ones going around. (docs/plan-cops.md)</summary>
        public IReadOnlyList<Officer> Parked = Array.Empty<Officer>();

        /// <summary>Whoever an operator's put out there, on top of all of them.</summary>
        public IReadOnlyList<Officer> Extras = Array.Empty<Officer>();

        /// <summary>The ones who've left their round for good, to answer a call.</summary>
        public Func<int, bool> IsCalled = _ => false;

        /// <summary>The ones with their hands full already, after somebody or following them, who can't go and answer one.</summary>
        public Func<int, bool> IsBusy = _ => false;

        /// <summary>Slots go by in shifts, and how bad each street's been is settled when one starts, so nobody's round changes under them.</summary>
        public const int Shift = 3, Worst = 3;

        public static long ShiftAt(DateTime utc) => (long)Math.Floor(utc.Ticks / (double)TimeSpan.TicksPerSecond / Slot / Shift);

        /// <summary>When a shift starts, in Unix seconds.</summary>
        public static long StartOf(long shift) => shift * Shift * Slot - DateTime.UnixEpoch.Ticks / TimeSpan.TicksPerSecond;

        /// <summary>How many shifts back somebody still out there could have set out.</summary>
        public int ShiftsBack => SlotsBack / Shift + 1;

        /// <summary>How bad each street was when a shift started: a digit for each, from 0 to Worst. Whatever isn't here was quiet. The server says. (docs/plan-cops.md)</summary>
        public void HearTrouble(IEnumerable<(long shift, string streets)> trouble)
        {
            var now = new Dictionary<long, string>();
            foreach (var (shift, streets) in trouble) now[shift] = streets;
            if (now.Count == _trouble.Count && now.All(t => _trouble.TryGetValue(t.Key, out var was) && was == t.Value)) return;
            _trouble = now;
            _rounds.Clear();
        }

        Dictionary<long, string> _trouble = new Dictionary<long, string>();

        int TroubleOn(long slot, int street) =>
            _trouble.TryGetValue((long)Math.Floor(slot / (double)Shift), out var streets) && street < streets.Length ? Math.Clamp(streets[street] - '0', 0, Worst) : 0;

        public int PerSide => _perSide;

        int SlotsBack => 2 + (int)((Road.NorthEnd(_perSide) - Road.WestEnd + 2 * Road.OutOfSight) * 3 / Walking / Slot);

        public Patrols(int perSide) => _perSide = perSide;

        /// <summary>How many houses there are along each side, given the last lot that's taken. Squares come whole.</summary>
        public static int SideOf(int lastLot) => Math.Max(Road.Always, Road.SquaresFor(Math.Max(1, lastLot / 2 + 1))) * Road.PerSquare;

        /// <summary>They put their flashlights on.</summary>
        public static bool IsDark(float hour) => hour % 24 < 6 || hour % 24 > 18.5f;

        /// <summary>Everybody who's out there. Late is how long each of them has been held up since.</summary>
        public IEnumerable<Officer> At(DateTime utc, Func<int, float> late = null)
        {
            foreach (var still in Parked) yield return still;
            foreach (var extra in Extras)
                if (!IsCalled(extra.Id)) yield return extra;
            if (Fixed is { } one)
            {
                var (who, route, _) = Plan(1, one.kind);
                float into = (float)(utc - one.from).TotalSeconds - (late?.Invoke(who.Id) ?? 0);
                if (into >= 0 && into < route.Lasts) yield return As(who, route.At(into));
                yield break;
            }
            double now = utc.Ticks / (double)TimeSpan.TicksPerSecond;
            long slot = (long)Math.Floor(now / Slot);
            for (long s = slot - SlotsBack; s <= slot; s++)
            {
                if (!_rounds.TryGetValue(s, out var round))
                {
                    if (_rounds.Count > 100) _rounds.Clear();
                    _rounds[s] = round = PlanAll(s);
                }
                foreach (var going in round)
                {
                    float into = (float)(now - s * (double)Slot) - going.starts - (late?.Invoke(going.officer.Id) ?? 0);
                    if (into >= 0 && into < going.route.Lasts && !IsCalled(going.officer.Id)) yield return As(going.officer, going.route.At(into));
                }
            }
        }

        static Officer As(Officer who, Route.Moment now)
        {
            var at = Road.At(now.At.X, now.At.Y);
            (who.X, who.Z, who.Yaw, who.Speed, who.Doing) = (at.X, at.Y, Road.Turned(now.At.X, now.Yaw), now.Speed, now.Doing);
            (who.Along, who.Left) = (now.At.X, now.At.Y);
            who.Heading = Road.Turned(now.At.X, now.At.Y > 0 ? 270 : 90);
            return who;
        }

        List<(Officer, Route, float)> PlanAll(long slot)
        {
            var all = new List<(Officer, Route, float)>();
            if (Plan(slot) is { } usual) all.Add(usual);
            for (int street = 0; street * Road.PerBlock < _perSide; street++)
                if (TroubleOn(slot, street) is > 0 and var bad && SentTo(slot, street, bad) is { } extra) all.Add(extra);
            return all;
        }

        const double SentEach = 0.22; // for how bad it's been, each slot

        /// <summary>One more car, for a street that keeps getting robbed: it drives in, sits at the curb there a while, and drives on.</summary>
        (Officer, Route, float)? SentTo(long slot, int street, int bad)
        {
            var luck = new Luck(slot * 1024 + street, 13);
            if (luck.Next() > SentEach * bad) return null;
            bool female = luck.Next() < 0.5, fromEast = luck.Next() < 0.5, marked = luck.Next() < 0.7;
            string sex = female ? "female" : "male";
            var officer = new Officer
            {
                Id = 1000000000 + (int)(slot % 1000000) * Most + street, Kind = marked ? PatrolKind.Car : PatrolKind.Unmarked,
                Skin = marked ? $"{sex}_police_officer_{1 + luck.Next(3)}" : $"{sex}_detective_{1 + luck.Next(2)}",
            };
            float starts = luck.Next(0, Slot), east = Road.NorthEnd(_perSide) + Road.OutOfSight, west = Road.WestEnd - Road.OutOfSight;
            float near = fromEast ? east : west, far = fromEast ? west : east, side = fromEast ? 1 : -1;
            int house = street * Road.PerBlock + luck.Next(Math.Min(Road.PerBlock, _perSide - street * Road.PerBlock));
            float at = Road.PlotStart(house) + (side > 0 ? 17 : 5); // clear of where the vans park
            var route = new Route(new Vector2(near, side * Lane)).Go(new Vector2(at + side * 7, side * Lane), Cruising).Go(new Vector2(at, side * Curbside), 2.5f)
                .Stay(luck.Next(60, 150), fromEast ? 270 : 90).Go(new Vector2(at - side * 7, side * Lane), 2.5f).Go(new Vector2(far, side * Lane), Cruising);
            return (officer, route, starts);
        }

        const int Most = 1024; // streets
        const float Curbside = 3;

        (Officer, Route, float)? Plan(long slot)
        {
            var luck = new Luck(slot, 1);
            if (luck.Next() > Chance) return null;
            double which = luck.Next();
            return Plan(slot, which < 0.5 ? PatrolKind.OnFoot : which < 0.85 ? PatrolKind.Car : PatrolKind.Unmarked);
        }

        /// <summary>For trying one out: whoever it is has a dog.</summary>
        public bool FixedDog;

        (Officer, Route, float) Plan(long slot, PatrolKind kind)
        {
            var luck = new Luck(slot, 2);
            bool female = luck.Next() < 0.5, fromEast = luck.Next() < 0.5;
            string sex = female ? "female" : "male";
            var officer = new Officer
            {
                Id = (int)(slot & 0x7FFFFFFF), Kind = kind,
                Skin = kind == PatrolKind.Unmarked ? $"{sex}_detective_{1 + luck.Next(2)}" : $"{sex}_police_officer_{1 + luck.Next(3)}",
                HasDog = kind == PatrolKind.OnFoot && new Luck(slot, 7).Next() < WithDog || FixedDog,
            };
            float starts = luck.Next(0, Slot), length = Road.Length(_perSide), east = Road.NorthEnd(_perSide) + Road.OutOfSight, west = kind == PatrolKind.OnFoot ? Road.FootWest : Road.WestEnd - Road.OutOfSight;
            float near = fromEast ? east : west, far = fromEast ? west : east;
            float side = fromEast ? 1 : -1; // everyone keeps to the right, and west is right on the north side
            if (kind != PatrolKind.OnFoot)
                return (officer, new Route(new Vector2(near, side * Lane)).Go(new Vector2(far, side * Lane), kind == PatrolKind.Car ? Cruising : Creeping), starts);

            // Up one side, over the road, and back down the other, with a look at some of the houses.
            var route = fromEast ? new Route(new Vector2(near, side * Sidewalk)) : CityHall.Leave(side * Sidewalk, Walking);
            void Along(bool eastward, float z)
            {
                for (int i = 0; i < _perSide; i++)
                {
                    int house = eastward ? i : _perSide - 1 - i;
                    if (luck.Next() > 0.45 + 0.15 * TroubleOn(slot, house / Road.PerBlock)) continue;
                    route.Go(new Vector2(Road.PlotStart(house) + luck.Next(0.3f, 0.7f) * Road.Plot, z), Walking);
                    if (luck.Next() < 0.25) route.Stay(luck.Next(4, 7), eastward ? 90 : 270, "radio_talk");
                    else route.Stay(luck.Next(4, 8), z > 0 ? 0 : 180, "flashlight_aim");
                }
            }
            float turns = fromEast ? 0 : length;
            Along(!fromEast, side * Sidewalk);
            route.Go(new Vector2(turns, side * Sidewalk), Walking).Go(new Vector2(turns, -side * Sidewalk), Walking);
            Along(fromEast, -side * Sidewalk);
            if (fromEast) route.Go(new Vector2(near, -side * Sidewalk), Walking);
            else route.Enter(-side * Sidewalk, Walking);
            return (officer, route, starts);
        }
    }
}
