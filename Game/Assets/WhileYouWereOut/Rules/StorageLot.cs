using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The storage lots, one in every square, by its first crossing. The game builds them, and the server checks you're there. Everybody has
    /// a unit of their own in one of them. A lot starts with one floor of eight, and gets a second and a third when the town needs them.
    ///
    /// A unit is a number: 24 to a square, whether they've been built or not, and eight to a floor. In here, X and Z are from the middle of a
    /// lot at the road, X going east and Z north. (docs/plan-seamless.md, step 2)
    /// </summary>
    public static class StorageLot
    {
        public const float Length = 28; // of road. It ends where the first house's plot begins
        public const int Doors = 8, MostFloors = 3, PerSquare = Doors * MostFloors; // the last is one for every home there

        /// <summary>The row of units: where its front is, out from the middle of the road, and how big it is. The height's for each floor.</summary>
        public const float FrontAt = Road.Edge + 11, RowHalf = 12, RowDepth = 6.2f, RowHeight = 3.4f;

        /// <summary>The forecourt, where vans can go: this far either side of the middle of the lot, and from the road back to the doors.</summary>
        public const float PavedHalf = 12, PavedBack = Road.Edge + 10.6f;

        /// <summary>One unit: how wide its door is, how far apart they are, and the room behind, from the back of the front wall.</summary>
        public const float DoorWide = 2.6f, DoorApart = 3, RoomHalf = 1.45f, RoomFrom = FrontAt + 0.2f, RoomDeep = 5.6f;

        /// <summary>The way up: a walkway along the doors, and a stair at the west end of it that turns halfway up each floor.</summary>
        public const float Walkway = 1.5f, StairWide = 1.3f, StairFrom = -12.1f, StairRun = 2.6f, TurnDeep = 1.3f;
        const float DeckAt = FrontAt - Walkway, TurnAt = DeckAt - StairRun, West = StairFrom - 2 * StairWide;

        /// <summary>The number that's over a door, from 1.</summary>
        public static int NumberOf(int unit) => unit % PerSquare + 1;
        public static int SquareOf(int unit) => unit / PerSquare;
        public static int FloorOf(int unit) => unit % PerSquare / Doors;

        /// <summary>The door that somebody on this lot had back when they were shared, from 1. It's theirs to keep if it's free.</summary>
        public static int DoorOf(int lot) => (lot * 5 + 3) % Doors + 1;

        /// <summary>The middle of a square's lot, at the road, on the map.</summary>
        public static Vector2 Middle(int square) => Road.Start(square) - new Vector2(Length / 2, 0);

        /// <summary>How far along the road that is.</summary>
        public static float AlongAt(int square) => Road.CrossingIn(square) - Road.CrossingX - Length / 2;

        /// <summary>
        /// Which square's lot this spot on the map is on, or -1. Not by how far along the road: the road north out of the square passes close
        /// by its west end, so the doors there are nearer that than the road in, and would count as being somewhere else.
        /// </summary>
        public static int SquareAt(float x, float z)
        {
            int square = (int)MathF.Floor((z + Road.Edge) / Road.SquareNorth);
            if (square < 0 || square >= Road.MostSquares) return -1;
            var at = new Vector2(x, z) - Middle(square);
            return Math.Abs(at.X) < Length / 2 + 1 && at.Y > -Road.Edge && at.Y < Road.Back ? square : -1;
        }

        public static bool Contains(float x, float z) => SquareAt(x, z) >= 0;

        /// <summary>From the middle of whichever lot it's on.</summary>
        static Vector2? InLot(Vector2 map) => SquareAt(map.X, map.Y) is >= 0 and var square ? map - Middle(square) : (Vector2?)null;

        /// <summary>Whether that's where vans can go.</summary>
        public static bool IsPaved(Vector2 map) => InLot(map) is { } at && Math.Abs(at.X) < PavedHalf && at.Y > 0 && at.Y < PavedBack;

        /// <summary>Whether that's in the row of units.</summary>
        public static bool IsRow(Vector2 map) => InLot(map) is { } at && Math.Abs(at.X) < RowHalf && at.Y > FrontAt && at.Y < FrontAt + RowDepth;

        // Units

        /// <summary>The middle of a door.</summary>
        public static float DoorX(int unit)
        {
            int door = unit % Doors;
            return (door < Doors / 2 ? -1 : 1) * (RowHalf / 2) + (door % (Doors / 2) - 1.5f) * DoorApart;
        }

        static Vector3 OnMap(int unit, float z)
        {
            var at = Middle(SquareOf(unit)) + new Vector2(DoorX(unit), z);
            return new Vector3(at.X, FloorOf(unit) * RowHeight, at.Y);
        }

        /// <summary>Just outside a unit's door, and in the middle of the room behind it, on the map.</summary>
        public static Vector3 Doorstep(int unit) => OnMap(unit, FrontAt - 0.8f);
        public static Vector3 Room(int unit) => OnMap(unit, RoomFrom + RoomDeep / 2);

        /// <summary>Which unit somebody's feet are in, or -1. The doorway's nobody's.</summary>
        public static int UnitAt(Vector2 map, float y)
        {
            int square = SquareAt(map.X, map.Y);
            if (square < 0 || !IsRow(map)) return -1;
            var at = map - Middle(square);
            if (at.Y < RoomFrom) return -1;
            int door = Math.Clamp((int)MathF.Floor((at.X + RowHalf) / DoorApart), 0, Doors - 1), floor = Math.Clamp((int)MathF.Floor((y + 0.5f) / RowHeight), 0, MostFloors - 1);
            return square * PerSquare + floor * Doors + door;
        }

        /// <summary>Near enough to a door to have rolled it up, inside or out.</summary>
        public static bool IsBy(int unit, Vector2 map, float y) => Vector2.Distance(map, new Vector2(Doorstep(unit).X, Doorstep(unit).Z)) < LeavesOpen && Math.Abs(y - Doorstep(unit).Y) < 2;

        /// <summary>It comes down behind anybody who goes further away than this.</summary>
        public const float LeavesOpen = 9;

        /// <summary>
        /// The unit for somebody who's moving into this square: the one they'd like, any that's free there, or one in the nearest square. If
        /// there's none in town, a floor goes up, and grows says where. Null if there's nowhere to put one, or somebody's standing there.
        /// </summary>
        public static (int unit, int? grows)? Pick(int square, int likes, int squares, ICollection<int> taken, Func<int, int> floorsAt, Func<int, bool> isBusy)
        {
            var near = Enumerable.Range(0, squares).OrderBy(s => Math.Abs(s - square)).ThenBy(s => s).ToList();
            likes += square * PerSquare;
            if (square < squares && !taken.Contains(likes) && FloorOf(likes) < floorsAt(square)) return (likes, null);
            foreach (int s in near)
                for (int unit = s * PerSquare; unit < s * PerSquare + floorsAt(s) * Doors; unit++)
                    if (!taken.Contains(unit)) return (unit, null);
            foreach (int s in near)
                if (floorsAt(s) < MostFloors && !isBusy(s)) return (s * PerSquare + floorsAt(s) * Doors, s);
            return null;
        }

        /// <summary>The most things anybody passing by is told about, and of each kind. They're the ones on the shelves.</summary>
        public const int MostShown = 40, MostOfEach = 4;

        /// <summary>The best of what's in somebody's storage, as it's written down.</summary>
        public static string BestOf(IEnumerable<KeyValuePair<string, int>> storage)
        {
            int room = MostShown;
            var best = new List<string>();
            foreach (var (id, count) in storage.Where(s => s.Value > 0).OrderByDescending(s => Shop.WorthOf(s.Key)).ThenBy(s => s.Key, StringComparer.Ordinal).Select(s => (s.Key, s.Value)))
            {
                int some = Math.Min(room, Math.Min(count, MostOfEach));
                if (some == 0) break;
                best.Add($"{id} {some}");
                room -= some;
            }
            return string.Join(",", best);
        }

        // Upstairs

        /// <summary>Something to walk on. It's level, or it's steps, and then it goes from one height to the other along Z.</summary>
        public readonly struct Surface
        {
            public readonly float X0, Z0, X1, Z1, Y0, Y1; // Y0 is at Z0

            public Surface(float x0, float z0, float x1, float z1, float y0, float y1) => (X0, Z0, X1, Z1, Y0, Y1) = (x0, z0, x1, z1, y0, y1);
            public bool IsSteps => Y0 != Y1;
            public bool Holds(float x, float z) => x >= X0 && x <= X1 && z >= Z0 && z <= Z1;
            public float At(float z) => Y0 + (Y1 - Y0) * (z - Z0) / (Z1 - Z0);
        }

        /// <summary>What there is to get to a floor from the one below: up, around, up, and along the doors.</summary>
        public static IEnumerable<Surface> WayUpTo(int floor)
        {
            float low = (floor - 1) * RowHeight, half = low + RowHeight / 2, high = low + RowHeight, middle = StairFrom - StairWide;
            yield return new Surface(West, TurnAt, middle, DeckAt, half, low);
            yield return new Surface(West, TurnAt - TurnDeep, StairFrom, TurnAt, half, half);
            yield return new Surface(middle, TurnAt, StairFrom, DeckAt, half, high);
            yield return new Surface(West, DeckAt, RowHalf, FrontAt, high, high);
        }

        /// <summary>The floor of the units themselves, with their doorways.</summary>
        public static Surface FloorAt(int floor) => new Surface(-RowHalf, FrontAt, RowHalf, FrontAt + RowDepth, floor * RowHeight, floor * RowHeight);

        // Up the middle of the stairs, from the ground to the top. Each floor's has as many, and starts at the foot of it.
        const int PerStair = 8;
        static readonly Vector3[] Stair = MakeStair();

        static Vector3[] MakeStair()
        {
            const float outer = West + StairWide / 2, inner = StairFrom - StairWide / 2, foot = DeckAt + 0.7f, turn = TurnAt - TurnDeep / 2;
            var way = new List<Vector3>();
            for (int floor = 1; floor < MostFloors; floor++)
            {
                float low = (floor - 1) * RowHeight, half = low + RowHeight / 2, high = low + RowHeight;
                way.AddRange(new[] { new Vector3(outer, low, foot), new Vector3(outer, low, DeckAt), new Vector3(outer, half, TurnAt), new Vector3(outer, half, turn),
                    new Vector3(inner, half, turn), new Vector3(inner, half, TurnAt), new Vector3(inner, high, DeckAt), new Vector3(inner, high, foot) });
            }
            return way.ToArray();
        }

        /// <summary>The way somebody would walk from the foot of the stairs to a unit's door, from the middle of the lot.</summary>
        public static List<Vector3> WayTo(int unit)
        {
            var way = Stair.Take(FloorOf(unit) * PerStair).ToList();
            float y = FloorOf(unit) * RowHeight;
            way.Add(new Vector3(DoorX(unit), y, DeckAt + 0.7f));
            way.Add(new Vector3(DoorX(unit), y, RoomFrom + 1));
            return way;
        }

        const float OnIt = 0.15f;

        static (float along, float away) OnStair(Vector3 p)
        {
            var best = (along: 0f, away: float.MaxValue);
            for (int i = 0; i + 1 < Stair.Length; i++)
            {
                var way = Stair[i + 1] - Stair[i];
                float t = Math.Clamp(Vector3.Dot(p - Stair[i], way) / way.LengthSquared(), 0, 1), away = Vector3.Distance(p, Stair[i] + way * t);
                if (away < best.away - 1e-4f) best = (i + t, away);
            }
            return best;
        }

        static Vector3 AlongStair(float from, float to, float step)
        {
            int way = Math.Sign(to - from);
            while (step > 0 && from != to)
            {
                int i = way > 0 ? Math.Min((int)from, Stair.Length - 2) : Math.Max((int)MathF.Ceiling(from) - 1, 0);
                float length = Vector3.Distance(Stair[i], Stair[i + 1]), end = way > 0 ? Math.Min(to, i + 1) : Math.Max(to, i), far = Math.Abs(end - from) * length;
                if (far > step) return Vector3.Lerp(Stair[i], Stair[i + 1], from + way * step / length - i);
                (from, step) = (end, step - far);
            }
            int last = Math.Min((int)from, Stair.Length - 2);
            return Vector3.Lerp(Stair[last], Stair[last + 1], from - last);
        }

        /// <summary>Which floor's walkway or doors somebody's on, 0 for the ground, or -1 on the stairs.</summary>
        static int LevelOf(Vector3 p)
        {
            int floor = (int)MathF.Round(p.Y / RowHeight);
            return Math.Abs(p.Y - floor * RowHeight) < 0.9f && (floor == 0 ? p.Y < 0.3f || p.X > StairFrom : p.Z > DeckAt - 0.05f) ? floor : -1;
        }

        /// <summary>
        /// A step for somebody on foot who's after somebody upstairs, or is up there themselves. Null if it's an ordinary step on the ground,
        /// and then to is changed to the foot of the stairs if that's the way. All of it's on the map.
        /// </summary>
        public static Vector3? Climb(Vector3 from, Vector3 at, float step, ref Vector2 to)
        {
            if (from.Y < 0.3f && at.Y < 1.2f) return null; // anybody can jump
            int square = SquareAt(from.X, from.Z);
            if (from.Y < 0.3f || square < 0) square = SquareAt(at.X, at.Z);
            if (square < 0) return null;
            var middle = new Vector3(Middle(square).X, 0, Middle(square).Y);
            Vector3 here = from - middle, there = at - middle;
            bool sameLot = SquareAt(at.X, at.Z) == square;
            if (!sameLot) there.Y = 0; // down first, wherever it is
            int level = LevelOf(here), wants = LevelOf(there);
            Vector3 Straight(Vector3 goal)
            {
                goal = new Vector3(Math.Clamp(goal.X, West + 0.3f, RowHalf - 0.3f), level * RowHeight, Math.Clamp(goal.Z, DeckAt + 0.3f, FrontAt - 0.3f)); // they don't go in
                var way = goal - here;
                float far = way.Length();
                return middle + (far <= step ? goal : here + way / far * step);
            }
            if (level == wants && level >= 0) return level == 0 ? (Vector3?)null : Straight(there);
            var (along, away) = OnStair(here);
            var goal = OnStair(there).along;
            bool up = wants >= 0 ? wants * RowHeight > here.Y : goal > along;
            if (wants >= 0) goal = up ? wants * PerStair - 1 : wants * PerStair;
            if (away < OnIt || level < 0) return middle + AlongStair(along, goal, step);
            var node = Stair[up ? level * PerStair : level * PerStair - 1];
            if (level > 0) return Straight(node);
            to = new Vector2(node.X + middle.X, node.Z + middle.Z);
            return null;
        }
    }
}
