using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>Houses of ours, for the lots nobody has taken.</summary>
    public static partial class StandIns
    {
        /// <summary>How long one of these stays closed to someone who robbed it, or died in it: a day in town, in seconds.</summary>
        public const int ReopensAfter = 60 * 60;

        public static IReadOnlyList<Func<HouseLayout>> All => new Func<HouseLayout>[]
            { Rental, Bungalow, TwoStory, Grandmas, DemoHouse.Create, McMansion, Ranch, Bachelor, Music, Shotgun, Corner, Bunker };

        /// <summary>
        /// Which of them is on a lot, or the business that is. No two are the same for four blocks: once each of them has had a turn,
        /// they go around again the other way about.
        /// </summary>
        public static HouseLayout For(int lot)
        {
            if (Business.On(lot) is { } business) return business.Layout();
            int house = Enumerable.Range(0, lot).Count(l => Business.On(l) == null);
            var found = All[house % All.Count]();
            if (house / All.Count % 2 != 0) found = Flipped(found);
            HangPhone(found); // they're in the phone book too
            return found;
        }

        /// <summary>For the tests. Hears about anything in one of these that didn't fit where it was put, and so isn't there.</summary>
        public static Action<string> Dropped;

        /// <summary>Layouts for anybody who'd sooner not draw their own. Walls, doors, windows, lights and a vault. The rest is up to them.</summary>
        public static IReadOnlyList<(string name, string about, HouseLayout house)> Starters => new[]
        {
            ("Bungalow", "Three rooms on one floor", Bare(Bungalow())),
            ("Ranch", "Long and low, with three rooms in a row", Bare(Ranch())),
            ("Two-story", "Five rooms, two of them up the stairs", Bare(TwoStory())),
            ("Rental", "Two rooms, and that's it", Bare(Rental())),
            ("Shotgun house", "One room wide and three deep, so there's only one way through", Bare(Shotgun())),
            ("Bachelor pad", "One big room and two small ones", Bare(Bachelor())),
            ("Cottage", "Four rooms on one floor", Bare(Grandmas())),
            ("Townhouse", "Two small rooms with three more up the stairs", Bare(Music())),
            ("Bunker", "Three rooms, front to back, and only one window", Bare(Bunker())),
            ("McMansion", "Five stories, with the vault at the very top", Bare(McMansion())),
        };

        static HouseLayout Bare(HouseLayout h)
        {
            h.Floors.AddRange(h.Pits);
            h.Pits.Clear();
            h.Plates.Clear();
            h.ElectricFloors.Clear();
            h.Trapdoors.Clear();
            h.Tripwires.Clear();
            h.Snares.Clear();
            h.Hangings.Clear();
            h.Wires.Clear();
            h.Gears.Clear();
            // Locks, steel and doors that drop are for whoever moves in to pay for.
            for (int i = 0; i < h.Edges.Count; i++)
            {
                var e = h.Edges[i];
                var plain = e.Kind switch { EdgeKind.SteelWall => EdgeKind.Wall, EdgeKind.LockedDoor => EdgeKind.Door, EdgeKind.SlamDoor => EdgeKind.Doorway, _ => e.Kind };
                if (plain != e.Kind) h.Edges[i] = new Edge(e.X, e.Z, e.AlongX, plain, e.Y);
            }
            h.Fences.Clear();
            h.Loot.Clear();
            h.Cameras.Clear();
            h.HasAlarmPanel = false;
            h.Dog = null;
            h.Furniture.RemoveAll(f => f.Id != Catalog.Vault);
            Finish(h);
            HangPhone(h);
            h.Proved = false;
            return h;
        }

        /// <summary>Everyone's got a phone in storage to start with, so these come with somewhere for it: inside, on the wall nearest the front door.</summary>
        static void HangPhone(HouseLayout h)
        {
            if (!h.TryGetFrontDoor(out var door, out _)) return;
            var spots = from e in h.Edges where e.Kind == EdgeKind.Wall && e.Y == door.Y
                        from n in new[] { e.Normal, -e.Normal } where h.IsInside(e.Center + n * 0.5f + Vector3.UnitY * 0.1f)
                        let at = e.Center + n * 0.1f + Vector3.UnitY * 1.5f
                        where (at - h.AlarmPanel).Length() > 0.8f && h.Furniture.All(f => (f.Position - e.Center).Length() > 1.2f)
                        orderby (at - door.Center).Length()
                        select (at, yaw: (MathF.Atan2(n.X, n.Z) * 180 / MathF.PI + 360) % 360);
            foreach (var (at, yaw) in spots)
            {
                Catalog.Find(Catalog.Phone).Place(h, at, yaw);
                return;
            }
        }

        /// <summary>How much there is in a house to hurt anybody, or to chase them out.</summary>
        public static int Nasty(HouseLayout house) =>
            house.Pits.Count + house.Plates.Count + house.ElectricFloors.Count + house.Trapdoors.Count + house.Tripwires.Count + house.Snares.Count + house.Hangings.Count
            + (house.Dog != null || house.DogHome != null ? 3 : 0);

        /// <summary>Which of these lots is the kindest to somebody new, or null if there aren't any: the least in it, nobody home, and then whichever's nearest.</summary>
        public static int? Easiest(IEnumerable<(int lot, float away)> open, int day, float hour) =>
            open.Where(o => Business.On(o.lot) == null).OrderBy(o => Nasty(For(o.lot)) + (Residents.IsHome(o.lot, day, hour) ? 3 : 0)).ThenBy(o => o.away).Select(o => (int?)o.lot).FirstOrDefault();

        /// <summary>
        /// The first house anybody robs, and it's easy. The pit's in plain sight with room to go around it, and the paint cans past the
        /// doorway aren't. Nothing in here that can't be seen can kill anyone.
        /// </summary>
        public static HouseLayout FirstJob()
        {
            var h = Start(4, 4, 12, 12);
            Line(h, 4, 8, 12, true);
            Put(h, EdgeKind.FrontDoor, 7, 4, true);
            foreach (int x in new[] { 5, 10 }) Put(h, EdgeKind.Window, x, 4, true);
            foreach (int x in new[] { 5, 10 }) Put(h, EdgeKind.Window, x, 12, true);
            Put(h, EdgeKind.Doorway, 8, 8, true);
            foreach (int x in new[] { 7, 8 }) Pit(h, x, 6);
            var plate = new Tile(8, 8);
            var cans = new Hanging(HangingKind.Cans, new Tile(8, 9), 2);
            h.Plates.Add(plate);
            h.Hangings.Add(cans);
            h.Wires.Add(new Wire(plate, cans.Node));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(11, 11), 2));

            Add(h, "couch", 4.57f, 0, 6, 90);
            Add(h, "tv_stand", 11.65f, 0, 6, 270);
            Add(h, "tv_crt", 11.6f, 0.5f, 6, 270);
            Add(h, "houseplant", 11.5f, 0, 7.5f, 0);
            Add(h, "bed", 5, 0, 10.83f, 180);
            Add(h, "dresser", 8.5f, 0, 11.6f, 180);
            Add(h, "jewelry_box", 8.5f, 0.85f, 11.6f, 180);
            Add(h, "rug_small", 7, 0, 10, 0);
            Lights(h, 2.4f, (8, 6), (8, 10));
            h.Walls = WallStyle.Siding;
            DemoHouse.FenceIn(h, FenceStyle.Picket);
            return Finish(h);
        }

        static HouseLayout Bungalow()
        {
            var h = Start(4, 4, 12, 11);
            Line(h, 4, 8, 12, true);
            Line(h, 9, 8, 11, false);
            Put(h, EdgeKind.FrontDoor, 7, 4, true);
            foreach (int x in new[] { 5, 10 }) Put(h, EdgeKind.Window, x, 4, true);
            Put(h, EdgeKind.Window, 6, 11, true);
            Put(h, EdgeKind.Window, 4, 6, false);
            Put(h, EdgeKind.Doorway, 6, 8, true);
            Put(h, EdgeKind.Doorway, 10, 8, true);
            Pit(h, 10, 8);

            Add(h, "couch", 4.57f, 0, 6, 90);
            Add(h, "rug_large", 7.5f, 0, 6, 0);
            Add(h, "tv_stand", 11.65f, 0, 6, 270);
            Add(h, "tv_crt", 11.6f, 0.5f, 6, 270);
            Add(h, "stereo_system", 10.6f, 0, 4.4f, 0);
            Add(h, "bed", 5, 0, 9.83f, 180);
            Add(h, "dresser", 8, 0, 10.6f, 180);
            Add(h, "jewelry_box", 8, 0.85f, 10.6f, 180);
            Add(h, "vault", 11.4f, 0, 10.47f, 180);
            h.Cameras.Add(CameraDef.Indoor("Living room", 75, new Vector3(11.5f, 2.45f, 7.9f), 180, new Vector3(7, 0.8f, 5.5f)));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(9, 9), 1));
            Panel(h, 8.55f, 4.1f);
            Lights(h, 2.4f, (8, 6), (6.5f, 9.5f), (10.5f, 9.5f));
            h.Walls = WallStyle.Brick;
            // A picket all the way around, with a gate at the front path.
            DemoHouse.FenceIn(h, FenceStyle.Picket);
            foreach (int x in new[] { -2, 18 }) h.Fences.Add(new Fence(new Edge(x, -2, false, EdgeKind.Wall), FenceStyle.Picket));
            for (int x = -2; x < 18; x++) h.Fences.Add(new Fence(new Edge(x, -2, true, EdgeKind.Wall), x == 7 ? FenceStyle.Gate : FenceStyle.Picket));
            return Finish(h);
        }

        static HouseLayout TwoStory()
        {
            var h = Start(4, 3, 12, 12, 2);
            Line(h, 4, 9, 12, true);
            Line(h, 9, 3, 9, false);
            Put(h, EdgeKind.FrontDoor, 10, 3, true);
            foreach (int x in new[] { 5, 7 }) Put(h, EdgeKind.Window, x, 3, true);
            foreach (int x in new[] { 6, 10 }) Put(h, EdgeKind.Window, x, 12, true);
            Put(h, EdgeKind.Doorway, 9, 6, false);
            Put(h, EdgeKind.Doorway, 5, 9, true);
            Put(h, EdgeKind.Doorway, 9, 9, true);
            h.Stairs.Add(new Stairs(new Tile(11, 4), 0));
            Line(h, 9, 3, 12, false, 1);
            Line(h, 4, 7, 9, true, 1);
            foreach (int x in new[] { 6, 10 }) Put(h, EdgeKind.Window, x, 3, true, 1);
            Put(h, EdgeKind.Window, 7, 12, true, 1);
            Put(h, EdgeKind.Doorway, 9, 10, false, 1);
            Put(h, EdgeKind.Doorway, 6, 7, true, 1);
            Pit(h, 6, 6, 1);
            Trap(h, new Tile(10, 5), new Tile(10, 6), new Tile(10, 7));

            Add(h, "couch", 6.5f, 0, 3.6f, 0);
            Add(h, "coffee_table", 6.5f, 0, 5, 0);
            Add(h, "tv_stand", 6.5f, 0, 8.65f, 180);
            Add(h, "tv_crt", 6.4f, 0.5f, 8.6f, 180);
            Add(h, "guitar", 4.5f, 0, 8.5f, 135);
            Add(h, "counter", 5.5f, 0, 11.58f, 180);
            Add(h, "counter_sink", 6.5f, 0, 11.58f, 180);
            Add(h, "counter", 7.5f, 0, 11.58f, 180);
            Add(h, "stove", 8.4f, 0, 11.56f, 180);
            Add(h, "fridge", 9.6f, 0, 11.53f, 180);
            Add(h, "microwave", 7.5f, 0.9f, 11.6f, 180);
            Add(h, "dining_table", 7.5f, 0, 10, 0);
            Add(h, "silverware", 7.5f, 0.75f, 10, 0);
            Add(h, "vault", 4.55f, 3, 3.6f, 90);
            Add(h, "desk", 7.5f, 3, 3.45f, 0);
            Add(h, "computer_pc", 7.5f, 3.75f, 3.45f, 0);
            Add(h, "bed", 5, 3, 10.83f, 180);
            Add(h, "nightstand", 6.1f, 3, 11.65f, 180);
            Add(h, "watch", 6.1f, 3.55f, 11.65f, 180);
            Add(h, "safe", 8.5f, 3, 11.55f, 180);
            var safe = h.Loot.Last();
            h.Store(safe, Catalog.Find("jewelry_box"));
            h.Store(safe, Catalog.Find("cash_stack"));
            h.Cameras.Add(CameraDef.Indoor("Stairs", 70, new Vector3(9.1f, 2.45f, 8.5f), 90, new Vector3(11, 0.8f, 4)));
            h.Cameras.Add(CameraDef.Indoor("Landing", 70, new Vector3(9.1f, 5.45f, 11.5f), 90, new Vector3(11, 3.8f, 9)));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(8, 4, 1), 3));
            Panel(h, 11.5f, 3.1f);
            Lights(h, 2.4f, (6.5f, 5.5f), (9.8f, 4.5f), (7.5f, 10.5f));
            Lights(h, 5.4f, (6, 4.5f), (6.5f, 9), (10.5f, 10));
            DemoHouse.FenceIn(h);
            return Finish(h);
        }

        static HouseLayout Ranch()
        {
            var h = Start(2, 5, 14, 11);
            Line(h, 6, 5, 11, false);
            Line(h, 10, 5, 11, false);
            Put(h, EdgeKind.FrontDoor, 4, 5, true);
            foreach (int x in new[] { 2, 7, 12 }) Put(h, EdgeKind.Window, x, 5, true);
            foreach (int x in new[] { 3, 8 }) Put(h, EdgeKind.Window, x, 11, true);
            Put(h, EdgeKind.Doorway, 6, 9, false);
            Put(h, EdgeKind.Doorway, 10, 6, false);
            Trap(h, new Tile(8, 8), new Tile(9, 6), new Tile(10, 6));

            Add(h, "couch", 3.5f, 0, 10.4f, 180);
            Add(h, "armchair", 2.6f, 0, 8, 90);
            Add(h, "boombox", 5.5f, 0, 10.6f, 200);
            Add(h, "counter", 6.65f, 0, 5.42f, 0);
            Add(h, "counter_sink", 7.65f, 0, 5.42f, 0);
            Add(h, "stove", 8.55f, 0, 5.44f, 0);
            Add(h, "microwave", 6.6f, 0.9f, 5.4f, 0);
            Add(h, "fridge", 9.45f, 0, 10.53f, 180);
            Add(h, "rug_small", 8.5f, 0, 8.5f, 0);
            Add(h, "bed", 11, 0, 9.83f, 180);
            Add(h, "dresser", 12.5f, 0, 5.4f, 0);
            Add(h, "coin_collection", 12.6f, 0.85f, 5.4f, 0);
            Add(h, "camcorder", 12.2f, 0.85f, 5.4f, 20);
            Add(h, "painting_small", 13.9f, 1.5f, 7.5f, 270);
            Add(h, "vault", 13.4f, 0, 10.45f, 180);
            h.Cameras.Add(CameraDef.Indoor("Kitchen", 80, new Vector3(9.9f, 2.45f, 9.5f), 270, new Vector3(7, 0.8f, 7.5f)));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(13, 9), 3));
            Panel(h, 5.5f, 5.1f);
            Lights(h, 2.4f, (4, 8), (8, 8), (12, 8));
            h.Walls = WallStyle.Brick;
            DemoHouse.FenceIn(h, FenceStyle.Hedge);
            return Finish(h);
        }

        static HouseLayout Corner()
        {
            var h = Start(3, 3, 13, 12);
            Line(h, 9, 3, 12, false);
            Line(h, 3, 8, 9, true);
            Line(h, 9, 7, 13, true);
            Put(h, EdgeKind.FrontDoor, 11, 3, true);
            foreach (int x in new[] { 4, 7 }) Put(h, EdgeKind.Window, x, 3, true);
            foreach (int x in new[] { 4, 11 }) Put(h, EdgeKind.Window, x, 12, true);
            Put(h, EdgeKind.Window, 13, 9, false);
            Put(h, EdgeKind.Doorway, 9, 5, false);
            Put(h, EdgeKind.Doorway, 9, 10, false);
            Put(h, EdgeKind.Doorway, 4, 8, true);
            Put(h, EdgeKind.Doorway, 11, 7, true);
            Pit(h, 8, 10);
            Pit(h, 4, 8);

            Add(h, "couch", 6, 0, 7.4f, 180);
            Add(h, "tv_stand", 6, 0, 3.4f, 0);
            Add(h, "tv_crt", 5.8f, 0.5f, 3.42f, 0);
            Add(h, "vcr", 6.3f, 0.5f, 3.42f, 0);
            Add(h, "houseplant", 3.5f, 0, 3.5f, 0);
            Add(h, "counter", 9.65f, 0, 11.58f, 180);
            Add(h, "counter_sink", 10.65f, 0, 11.58f, 180);
            Add(h, "stove", 11.55f, 0, 11.56f, 180);
            Add(h, "fridge", 12.45f, 0, 11.53f, 180);
            Add(h, "silverware", 9.6f, 0.9f, 11.6f, 180);
            Add(h, "painting_large", 12.9f, 1.5f, 5.5f, 270);
            Add(h, "vault", 6, 0, 11.45f, 180);
            Add(h, "trophy", 3.5f, 0, 11.5f, 150);
            h.Cameras.Add(CameraDef.Indoor("Hall", 75, new Vector3(12.9f, 2.45f, 3.5f), 270, new Vector3(10, 0.8f, 6)));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(7, 11), 2));
            Panel(h, 12.5f, 3.1f);
            Lights(h, 2.4f, (6, 5.5f), (11, 5), (11, 9.5f), (6, 10));
            h.Walls = WallStyle.Plain;
            h.FlatRoof = true;
            DemoHouse.FenceIn(h, FenceStyle.Chain);
            return Finish(h);
        }

        /// <summary>
        /// As much house as the rules allow: the whole lot, five floors, four furnished rooms on each, every light and every
        /// camera. Nobody lives in it. It's what the game's speed is measured against, a street of them at a time.
        /// </summary>
        public static HouseLayout Biggest()
        {
            const int size = HouseLayout.LotSize, stories = HouseLayout.MaxStories;
            var h = Start(0, 0, size, size, stories);
            for (int y = 0; y < stories; y++)
            {
                float up = y * HouseLayout.StoryHeight;
                Line(h, 8, 0, size, false, y);
                Line(h, 0, 8, size, true, y);
                Put(h, EdgeKind.Doorway, 8, 5, false, y);
                Put(h, EdgeKind.Doorway, 8, 12, false, y);
                Put(h, EdgeKind.Doorway, 3, 8, true, y);
                Put(h, EdgeKind.Doorway, 12, 8, true, y);
                foreach (int i in new[] { 2, 5, 10, 13 })
                {
                    if (y > 0 || i != 5) Put(h, EdgeKind.Window, i, 0, true, y);
                    Put(h, EdgeKind.Window, i, size, true, y);
                    Put(h, EdgeKind.Window, 0, i, false, y);
                    Put(h, EdgeKind.Window, size, i, false, y);
                }
                if (y < stories - 1) h.Stairs.Add(new Stairs(new Tile(y % 2 == 0 ? 10 : 13, 1, y), 0));

                Add(h, "couch", 3.5f, up, 1, 0);
                Add(h, "coffee_table", 3.5f, up, 2.5f, 0);
                Add(h, "tv_stand", 3.5f, up, 7.4f, 180);
                Add(h, "tv_crt", 3.5f, up + 0.5f, 7.4f, 180);
                Add(h, "guitar", 0.6f, up, 7.3f, 135);
                Add(h, "counter", 1.5f, up, 15.58f, 180);
                Add(h, "counter_sink", 2.5f, up, 15.58f, 180);
                Add(h, "stove", 3.5f, up, 15.56f, 180);
                Add(h, "fridge", 4.7f, up, 15.53f, 180);
                Add(h, "microwave", 1.5f, up + 0.9f, 15.6f, 180);
                Add(h, "dining_table", 4, up, 12, 0);
                Add(h, "silverware", 4, up + 0.75f, 12, 0);
                Add(h, "bed", 12, up, 14.8f, 180);
                Add(h, "nightstand", 13.4f, up, 15.65f, 180);
                Add(h, "watch", 13.4f, up + 0.55f, 15.65f, 180);
                Add(h, "safe", 9.5f, up, 15.55f, 180);
                Add(h, "desk", 12, up, 7.45f, 180);
                Add(h, "computer_pc", 12, up + 0.75f, 7.45f, 180);
            }
            Put(h, EdgeKind.FrontDoor, 5, 0, true);
            Add(h, "vault", 15.4f, 0, 10, 270);
            // Twelve lights is every light: one in the front rooms of each floor, and two more downstairs.
            for (int y = 0; y < stories; y++) Lights(h, y * HouseLayout.StoryHeight + 2.4f, (4, 4), (12, 5));
            Lights(h, 2.4f, (4, 12), (12, 12));
            for (int i = 0; i < HouseLayout.MaxCameras; i++)
            {
                float up = i % stories * HouseLayout.StoryHeight;
                h.Cameras.Add(CameraDef.Indoor("Camera " + (i + 1), 70, new Vector3(i < stories ? 0.1f : 15.9f, up + 2.45f, 4), i < stories ? 90 : 270, new Vector3(i < stories ? 5 : 11, up + 0.8f, 4)));
            }
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(15, 12), 3));
            Panel(h, 0.1f, 2);
            return Finish(h);
        }

        static HouseLayout Start(int x0, int z0, int x1, int z1, int stories = 1)
        {
            var h = new HouseLayout();
            for (int y = 0; y < stories; y++)
            {
                for (int x = x0; x < x1; x++)
                    for (int z = z0; z < z1; z++) h.Floors.Add(new Tile(x, z, y));
                Line(h, x0, z0, x1, true, y);
                Line(h, x0, z1, x1, true, y);
                Line(h, x0, z0, z1, false, y);
                Line(h, x1, z0, z1, false, y);
            }
            return h;
        }

        /// <summary>A run of wall from (x, z) to a point further along X or Z.</summary>
        static void Line(HouseLayout h, int x, int z, int to, bool alongX, int y = 0)
        {
            for (int i = alongX ? x : z; i < to; i++)
                h.Edges.Add(alongX ? new Edge(i, z, true, EdgeKind.Wall, y) : new Edge(x, i, false, EdgeKind.Wall, y));
        }

        static void Put(HouseLayout h, EdgeKind kind, int x, int z, bool alongX, int y = 0)
        {
            var edge = new Edge(x, z, alongX, kind, y);
            h.Edges.RemoveAll(e => e.SamePlace(edge));
            h.Edges.Add(edge);
        }

        static void Pit(HouseLayout h, int x, int z, int y = 0)
        {
            h.Floors.Remove(new Tile(x, z, y));
            h.Pits.Add(new Tile(x, z, y));
        }

        static void Trap(HouseLayout h, Tile plate, params Tile[] floors)
        {
            h.Plates.Add(plate);
            foreach (var t in floors)
            {
                h.ElectricFloors.Add(t);
                h.Wires.Add(new Wire(plate, t));
            }
        }

        static void Add(HouseLayout h, string id, float x, float y, float z, float yaw) => Catalog.Find(id).Place(h, new Vector3(x, y, z), yaw);

        static void Panel(HouseLayout h, float x, float z)
        {
            h.HasAlarmPanel = true;
            h.AlarmPanel = new Vector3(x, 1.5f, z);
        }

        static void Lights(HouseLayout h, float y, params (float x, float z)[] at)
        {
            foreach (var (x, z) in at) h.Lights.Add(new Vector3(x, y, z));
        }

        static HouseLayout Finish(HouseLayout h)
        {
            static IEnumerable<string> Things(HouseLayout of) => of.Furniture.Cast<Placed>().Concat(of.Loot.Where(l => !l.InVault)).Select(p => p is LootDef { Inside: { } } ? p.Id + " in something" : $"{p.Id} at {p.Position}")
                .Concat(of.Gears.Select(g => $"{g.Kind} at {g.Tile.Center}")).Concat(of.Hangings.Select(o => $"{o.Kind} at {o.Tile.Center}")).Concat(of.Wires.Select(w => $"wire from {w.From.Point} to {w.To.Point}"))
                .Concat(of.Cameras.Where(c => c.Smashable).Select(c => "camera " + c.Name)).Concat(of.Lights.Select(l => $"light at {l}")).Concat(of.HasAlarmPanel ? new[] { "alarm panel" } : new string[0])
                .Concat(of.Plates.Concat(of.ElectricFloors).Select(t => $"trap at {t.Center}")).Concat(of.Stairs.Select(s => $"stairs at {s.Center}"));
            var before = Dropped == null ? null : Things(h).ToList();
            HouseRules.Tidy(h);
            h.Proved = true;
            if (before != null)
                foreach (string gone in before.GroupBy(t => t).Where(g => Things(h).Count(t => t == g.Key) < g.Count()).Select(g => g.Key)) Dropped(gone);
            return h;
        }
    }
}
