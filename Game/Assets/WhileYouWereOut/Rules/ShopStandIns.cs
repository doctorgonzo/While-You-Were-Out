using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The bank's own shops after the first two, built by hand. Each has its sales floor out front, a counter with somebody behind it, and
    /// a back with the safe and a trap in it. The street front is always at the low Z, with the door in the middle.
    /// </summary>
    public static partial class StandIns
    {
        static void Safe(HouseLayout h, float x, float z, float yaw, params string[] inside)
        {
            Add(h, Catalog.OfficeSafe, x, 0, z, yaw);
            var safe = h.Loot.Last();
            foreach (string id in inside) h.Store(safe, Catalog.Find(id));
        }

        static void Register(HouseLayout h, float x, float y, float z, float yaw)
        {
            Add(h, "cash_register", x, y, z, yaw);
            h.Store(h.Loot.Last(), Catalog.Find("till_cash"));
        }

        static void Front(HouseLayout h, int z, int door, params int[] windows)
        {
            foreach (int x in windows) Put(h, EdgeKind.Window, x, z, true);
            Put(h, EdgeKind.FrontDoor, door, z, true);
        }

        static HouseLayout Shut(HouseLayout h, WallStyle walls, FenceStyle fence)
        {
            h.Walls = walls;
            h.FlatRoof = true;
            DemoHouse.FenceIn(h, fence);
            return Finish(h);
        }

        /// <summary>
        /// A lobby with the tellers at the back of it, and behind them a hall, an office with the safe, and the vault. The vault's door is
        /// locked, and the floor in front of it is wired to a plate in the hall.
        /// </summary>
        internal static HouseLayout Bank()
        {
            var h = Start(1, 2, 15, 15);
            Front(h, 2, 7, 2, 3, 4, 5, 10, 11, 12, 13);
            Line(h, 1, 9, 15, true);
            Put(h, EdgeKind.Door, 13, 9, true);
            Line(h, 6, 9, 15, false);
            Put(h, EdgeKind.LockedDoor, 6, 10, false);
            Line(h, 10, 12, 15, true);
            Line(h, 10, 12, 15, false);
            Put(h, EdgeKind.Door, 12, 12, true);
            Trap(h, new Tile(8, 11), new Tile(6, 10), new Tile(7, 10));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(8, 14), 2));

            Add(h, "bank_teller_counter", 7.5f, 0, 7.3f, 180);
            Register(h, 8.2f, 1.16f, 7.3f, 180);
            foreach (float x in new[] { 5.4f, 6.56f, 7.72f }) Add(h, "velvet_rope_post", x, 0, 5f, 90);
            Add(h, "atm_machine", 14.45f, 0, 3.4f, 270);
            Add(h, "desk", 3f, 0, 7.6f, 0);
            Add(h, "dining_chair", 2.6f, 0, 6.8f, 0);
            Add(h, "dining_chair", 3.4f, 0, 6.8f, 0);
            Add(h, "dining_chair", 3f, 0, 8.4f, 180);

            Add(h, "bank_vault", 3.5f, 0, 14.51f, 180);
            Add(h, "deposit_box_wall", 1.34f, 0, 11.6f, 90);
            Add(h, "counter", 5.6f, 0, 12.4f, 270);
            foreach (float z in new[] { 12.1f, 12.4f, 12.7f }) Add(h, "gold_bar", 5.6f, 0.9f, z, 270);
            Add(h, "money_bag", 2.6f, 0, 13.2f, 20);
            Add(h, "money_bag", 3.2f, 0, 13.5f, 200);
            Add(h, "money_bag", 4.3f, 0, 13.1f, 90);

            Add(h, "desk", 12f, 0, 14.58f, 180);
            Add(h, "computer_pc", 12f, 0.75f, 14.58f, 180);
            Add(h, "dining_chair", 12f, 0, 13.7f, 0);
            Safe(h, 14.45f, 13f, 270, "deposit_bag", "cash_stack", "cash_stack");

            h.Cameras.Add(CameraDef.Indoor("Lobby", 85, new Vector3(1.1f, 2.45f, 2.6f), 90, new Vector3(8, 0.8f, 5.5f)));
            h.Cameras.Add(CameraDef.Indoor("Tellers", 70, new Vector3(14.9f, 2.45f, 8.6f), 270, new Vector3(7.5f, 0.8f, 7.5f)));
            h.Cameras.Add(CameraDef.Indoor("Hall", 80, new Vector3(6.1f, 2.45f, 14.4f), 90, new Vector3(8, 0.6f, 10)));
            h.Cameras.Add(CameraDef.Indoor("Vault", 80, new Vector3(5.9f, 2.45f, 14.6f), 270, new Vector3(3, 0.6f, 12)));
            Panel(h, 8.5f, 2.1f);
            Lights(h, 2.4f, (4, 4.5f), (11, 4.5f), (4, 7.5f), (11, 7.5f), (3.5f, 12), (8, 11), (12.5f, 13.5f));
            h.Business = Business.Find(Business.BankId, true);
            return Shut(h, WallStyle.Brick, FenceStyle.Hedge);
        }

        /// <summary>Cases down both walls of the showroom. The good stuff goes in the safe at night, in a locked room off the workshop.</summary>
        internal static HouseLayout Jeweler()
        {
            var h = Start(2, 3, 14, 14);
            Front(h, 3, 7, 3, 4, 5, 9, 10, 11, 12);
            Line(h, 2, 10, 14, true);
            Put(h, EdgeKind.Door, 12, 10, true);
            Line(h, 8, 10, 14, false);
            Put(h, EdgeKind.LockedDoor, 8, 12, false);
            Trap(h, new Tile(10, 11), new Tile(8, 12), new Tile(8, 13));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(13, 12), 3));

            Add(h, "store_counter", 7.5f, 0, 8.6f, 180);
            Register(h, 8.5f, 1.05f, 8.6f, 180);
            Add(h, "jewelry_case", 2.4f, 0, 5.5f, 90);
            Add(h, "watch_case", 2.4f, 0, 7.6f, 90);
            Add(h, "jewelry_case", 13.6f, 0, 5.5f, 270);
            Add(h, "watch_case", 13.6f, 0, 7.6f, 270);
            Add(h, "ring_tower", 5.5f, 0, 6f, 0);
            Add(h, "ring_tower", 9.5f, 0, 6f, 0);

            Safe(h, 2.45f, 13.2f, 90, "necklace_box", "necklace_box", "watch", "watch", "deposit_bag");
            Add(h, "desk", 11f, 0, 13.58f, 180);
            Add(h, "jewelry_box", 10.7f, 0.75f, 13.6f, 180);
            Add(h, "watch", 11.4f, 0.75f, 13.5f, 160);
            Add(h, "dining_chair", 11f, 0, 12.8f, 0);

            h.Cameras.Add(CameraDef.Indoor("Showroom", 85, new Vector3(2.1f, 2.45f, 3.6f), 90, new Vector3(8, 0.8f, 6.5f)));
            h.Cameras.Add(CameraDef.Indoor("Counter", 70, new Vector3(13.9f, 2.45f, 9.6f), 270, new Vector3(7.5f, 0.8f, 8)));
            h.Cameras.Add(CameraDef.Indoor("Workshop", 80, new Vector3(8.1f, 2.45f, 13.6f), 90, new Vector3(11, 0.6f, 11.5f)));
            Panel(h, 8.5f, 3.1f);
            Lights(h, 2.4f, (4.5f, 5.5f), (10.5f, 5.5f), (7.5f, 8), (5, 12), (11, 12));
            h.Business = Business.Find("jeweler", true);
            return Shut(h, WallStyle.Plain, FenceStyle.Hedge);
        }

        /// <summary>Guitars on one wall and TVs on the other. Everything that didn't sell is piled up in the back, where the office is.</summary>
        internal static HouseLayout Pawn()
        {
            var h = Start(1, 2, 15, 14);
            Front(h, 2, 7, 2, 3, 4, 5, 10, 11, 12, 13);
            Line(h, 1, 10, 15, true);
            Put(h, EdgeKind.Door, 2, 10, true);
            Line(h, 10, 10, 14, false);
            Put(h, EdgeKind.Door, 10, 12, false);
            Trap(h, new Tile(6, 11), new Tile(8, 12), new Tile(9, 12));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(1, 12), 1));

            Add(h, "store_counter", 7.5f, 0, 8.4f, 180);
            Register(h, 6.6f, 1.05f, 8.4f, 180);
            Add(h, "jewelry_case", 4f, 0, 6.6f, 0);
            Add(h, "watch_case", 11f, 0, 6.6f, 0);
            Add(h, "guitar_wall", 1.1f, 0, 6f, 90);
            Add(h, "guitar", 1.4f, 0, 3.4f, 90);
            Add(h, "guitar", 1.4f, 0, 4f, 90);
            Add(h, "grocery_shelf_wall", 1.33f, 0, 8.9f, 90);
            Add(h, "pawn_tv_stack", 14.5f, 0, 4f, 270);
            Add(h, "pawn_tv_stack", 14.5f, 0, 6f, 270);
            Add(h, "tv_crt", 14.5f, 1f, 4f, 270);
            Add(h, "vcr", 14.5f, 1f, 6.3f, 270);
            Add(h, "boombox", 14.5f, 1f, 5.6f, 270);

            foreach (var (id, x, z) in new[] { ("camcorder", 3f, 12.5f), ("golf_clubs", 1.4f, 13.4f), ("trophy", 5f, 13.5f), ("accordion", 7f, 12.8f), ("telescope", 4f, 11.2f) })
                Add(h, id, x, 0, z, 180);
            Add(h, "desk", 12.5f, 0, 13.58f, 180);
            Add(h, "dining_chair", 12.5f, 0, 12.8f, 0);
            Safe(h, 14.45f, 11f, 270, "deposit_bag", "jewelry_box", "cash_stack");

            h.Cameras.Add(CameraDef.Indoor("Floor", 85, new Vector3(1.1f, 2.45f, 2.6f), 90, new Vector3(7, 0.8f, 6)));
            h.Cameras.Add(CameraDef.Indoor("Counter", 70, new Vector3(14.9f, 2.45f, 9.6f), 270, new Vector3(7.5f, 0.8f, 8)));
            h.Cameras.Add(CameraDef.Indoor("Back", 80, new Vector3(1.1f, 2.45f, 13.6f), 90, new Vector3(8, 0.6f, 12)));
            Panel(h, 8.5f, 2.1f);
            Lights(h, 2.4f, (4, 4.5f), (11, 4.5f), (7.5f, 7.5f), (5, 12), (12.5f, 12));
            h.Business = Business.Find("pawn", true);
            return Shut(h, WallStyle.Brick, FenceStyle.Chain);
        }

        /// <summary>The register's behind glass down one side. Bottles everywhere else, and more of them in the stockroom.</summary>
        internal static HouseLayout Liquor()
        {
            var h = Start(2, 2, 14, 13);
            Front(h, 2, 7, 3, 4, 5, 9, 10, 11, 12);
            Line(h, 2, 10, 14, true);
            Put(h, EdgeKind.Door, 3, 10, true);
            Line(h, 10, 10, 13, false);
            Put(h, EdgeKind.LockedDoor, 10, 11, false);
            Trap(h, new Tile(5, 11), new Tile(9, 11), new Tile(9, 12));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(2, 12), 1));

            Add(h, "plexi_counter", 11.6f, 0, 6.5f, 270);
            Register(h, 11.6f, 1.04f, 6f, 270);
            Add(h, "cigarette_carton", 11.6f, 1.04f, 7.1f, 250);
            Add(h, "lottery_tickets", 11.5f, 1.04f, 7.5f, 270);
            Add(h, "cigarette_rack", 13.75f, 0, 6.5f, 270);
            foreach (float z in new[] { 4f, 6f, 8f }) Add(h, "liquor_shelf", 2.3f, 0, z, 90);
            foreach (float x in new[] { 6f, 8f }) Add(h, "liquor_shelf", x, 0, 9.7f, 180);
            foreach (var (x, z) in new[] { (6f, 5f), (6.9f, 5f), (6f, 6.5f) })
            {
                Add(h, "beer_case_stack", x, 0, z, 0);
                Add(h, "liquor_bottle", x, 1f, z, 0);
            }
            Add(h, "snack_rack", 8.5f, 0, 6f, 90);

            Add(h, "beer_case_stack", 5f, 0, 12.5f, 180);
            Add(h, "beer_case_stack", 6f, 0, 12.5f, 180);
            Add(h, "liquor_bottle", 6f, 1f, 12.5f, 0);
            Add(h, "cigarette_carton", 5f, 1f, 12.5f, 30);
            Add(h, "desk", 12f, 0, 12.58f, 180);
            Safe(h, 13.55f, 11f, 270, "deposit_bag", "cash_stack");

            h.Cameras.Add(CameraDef.Indoor("Floor", 85, new Vector3(2.1f, 2.45f, 2.6f), 90, new Vector3(7, 0.8f, 6)));
            h.Cameras.Add(CameraDef.Indoor("Counter", 70, new Vector3(13.9f, 2.45f, 9.6f), 270, new Vector3(11, 0.8f, 6.5f)));
            h.Cameras.Add(CameraDef.Indoor("Office", 80, new Vector3(10.1f, 2.45f, 12.6f), 90, new Vector3(13, 0.4f, 11)));
            Panel(h, 8.5f, 2.1f);
            Lights(h, 2.4f, (5, 4.5f), (10, 4.5f), (5, 8), (11, 7.5f), (6, 11.5f), (12, 11.5f));
            h.Business = Business.Find("liquor", true);
            return Shut(h, WallStyle.Brick, FenceStyle.Chain);
        }

        /// <summary>Aisles out front and the pharmacy counter at the back. The pills are kept in a locked room behind it, and so's the safe.</summary>
        internal static HouseLayout Pharmacy()
        {
            var h = Start(1, 2, 15, 15);
            Front(h, 2, 7, 2, 3, 4, 5, 10, 11, 12, 13);
            Line(h, 1, 11, 15, true);
            Put(h, EdgeKind.Door, 13, 11, true);
            Line(h, 7, 11, 15, false);
            Put(h, EdgeKind.LockedDoor, 7, 13, false);
            Trap(h, new Tile(10, 13), new Tile(7, 13), new Tile(7, 14));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(12, 14), 2));

            Add(h, "pharmacy_counter", 7.5f, 0, 9.6f, 180);
            Register(h, 8.6f, 1.08f, 9.6f, 180);
            Add(h, "pill_bottle", 6.6f, 1.08f, 9.5f, 180);
            Add(h, "pill_bottle", 6.9f, 1.08f, 9.6f, 200);
            foreach (float z in new[] { 5f, 7f, 9f }) Add(h, "pharmacy_shelf", 1.3f, 0, z, 90);
            Add(h, "grocery_shelf_double", 5f, 0, 6f, 90);
            Add(h, "grocery_shelf_double", 9.5f, 0, 6f, 90);
            Add(h, "cooler_wall", 14.47f, 0, 6.5f, 270);
            Add(h, "grocery_endcap_sale", 7.5f, 0, 4.5f, 180);
            Add(h, "coin_scale", 2f, 0, 3f, 90);

            Add(h, "pharmacy_shelf", 1.3f, 0, 13f, 90);
            Add(h, "desk", 4.5f, 0, 14.58f, 180);
            foreach (float x in new[] { 4.1f, 4.4f, 4.8f }) Add(h, "pill_bottle", x, 0.75f, 14.5f, 180);
            Add(h, "desk", 11f, 0, 14.58f, 180);
            Safe(h, 14.45f, 13f, 270, "deposit_bag", "pill_bottle", "pill_bottle", "cash_stack");

            h.Cameras.Add(CameraDef.Indoor("Aisles", 85, new Vector3(1.1f, 2.45f, 2.6f), 90, new Vector3(8, 0.8f, 6)));
            h.Cameras.Add(CameraDef.Indoor("Counter", 70, new Vector3(14.9f, 2.45f, 10.6f), 270, new Vector3(7.5f, 0.8f, 9)));
            h.Cameras.Add(CameraDef.Indoor("Pills", 80, new Vector3(6.9f, 2.45f, 14.6f), 270, new Vector3(3.5f, 0.6f, 13)));
            Panel(h, 8.5f, 2.1f);
            Lights(h, 2.4f, (4, 4.5f), (11, 4.5f), (4, 8.5f), (11, 8.5f), (4, 13), (11, 13));
            h.Business = Business.Find("pharmacy", true);
            return Shut(h, WallStyle.Plain, FenceStyle.Chain);
        }

        /// <summary>New releases down both walls and two racks in the middle. What's out for rent comes back through the box by the window.</summary>
        internal static HouseLayout Video()
        {
            var h = Start(1, 2, 15, 14);
            Front(h, 2, 7, 2, 3, 4, 5, 10, 11, 12, 13);
            Line(h, 1, 10, 15, true);
            Put(h, EdgeKind.Door, 2, 10, true);
            Line(h, 10, 10, 14, false);
            Put(h, EdgeKind.Door, 10, 12, false);
            Trap(h, new Tile(6, 11), new Tile(9, 12), new Tile(9, 11));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(1, 12), 1));

            Add(h, "store_counter", 7.5f, 0, 8.4f, 180);
            Register(h, 6.6f, 1.05f, 8.4f, 180);
            Add(h, "tape_collection", 8.4f, 1.05f, 8.4f, 180);
            Add(h, "vcr", 7.6f, 1.05f, 8.45f, 180);
            foreach (float z in new[] { 4f, 6.2f }) { Add(h, "video_shelf", 1.3f, 0, z, 90); Add(h, "video_shelf", 14.7f, 0, z, 270); }
            Add(h, "video_shelf", 5.6f, 0, 5.4f, 180);
            Add(h, "video_shelf", 9.4f, 0, 5.4f, 180);
            Add(h, "movie_standee", 4f, 0, 3.3f, 0);
            Add(h, "movie_standee", 11f, 0, 3.3f, 0);
            Add(h, "video_return_box", 5.6f, 0, 2.4f, 0);
            Add(h, "snack_rack", 10.4f, 0, 8.4f, 180);

            foreach (var (id, x, z) in new[] { ("tv_crt", 3f, 12.8f), ("vcr", 4.2f, 12.8f), ("tape_collection", 5.2f, 12.6f), ("camcorder", 6.4f, 12.8f), ("vcr", 7.4f, 12.5f) })
                Add(h, id, x, 0, z, 180);
            Add(h, "desk", 12.5f, 0, 13.58f, 180);
            Add(h, "dining_chair", 12.5f, 0, 12.8f, 0);
            Safe(h, 14.45f, 11f, 270, "deposit_bag", "cash_stack", "cash_stack");

            h.Cameras.Add(CameraDef.Indoor("Floor", 85, new Vector3(1.1f, 2.45f, 2.6f), 90, new Vector3(7, 0.8f, 6)));
            h.Cameras.Add(CameraDef.Indoor("Counter", 70, new Vector3(14.9f, 2.45f, 9.6f), 270, new Vector3(7.5f, 0.8f, 8)));
            h.Cameras.Add(CameraDef.Indoor("Stockroom", 80, new Vector3(1.1f, 2.45f, 13.6f), 90, new Vector3(6, 0.6f, 12)));
            Panel(h, 8.5f, 2.1f);
            Lights(h, 2.4f, (4, 4.5f), (11, 4.5f), (7.5f, 7.5f), (5, 12), (12.5f, 12));
            h.Business = Business.Find("video", true);
            return Shut(h, WallStyle.Plain, FenceStyle.Chain);
        }

        /// <summary>Bins down the middle, a couple of places to listen by the wall, and guitars on the other one. The stereo's behind the counter.</summary>
        internal static HouseLayout Records()
        {
            var h = Start(2, 2, 14, 13);
            Front(h, 2, 7, 3, 4, 5, 9, 10, 11, 12);
            Line(h, 2, 10, 14, true);
            Put(h, EdgeKind.Door, 3, 10, true);
            Line(h, 10, 10, 13, false);
            Put(h, EdgeKind.Door, 10, 11, false);
            Trap(h, new Tile(5, 11), new Tile(9, 11), new Tile(9, 12));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(2, 12), 1));

            Add(h, "store_counter", 11.2f, 0, 8.4f, 180);
            Register(h, 12.1f, 1.05f, 8.4f, 180);
            Add(h, "stereo_system", 10.2f, 1.05f, 8.45f, 180);
            foreach (float x in new[] { 5.5f, 8.5f }) foreach (float z in new[] { 4.5f, 6.5f }) Add(h, "record_bin", x, 0, z, 0);
            Add(h, "listening_station", 2.4f, 0, 7.5f, 90);
            Add(h, "listening_station", 2.4f, 0, 8.5f, 90);
            Add(h, "poster_wall", 2.1f, 0, 4.5f, 90);
            Add(h, "guitar_wall", 13.9f, 0, 5f, 270);
            Add(h, "guitar", 13.6f, 0, 7.2f, 270);
            Add(h, "guitar", 13.6f, 0, 7.7f, 270);

            Add(h, "boombox", 4f, 0, 12.5f, 180);
            Add(h, "stereo_system", 5.2f, 0, 12.6f, 180);
            Add(h, "accordion", 6.6f, 0, 12.6f, 180);
            Add(h, "desk", 12f, 0, 12.58f, 180);
            Safe(h, 13.55f, 11f, 270, "deposit_bag", "cash_stack");

            h.Cameras.Add(CameraDef.Indoor("Floor", 85, new Vector3(2.1f, 2.45f, 2.6f), 90, new Vector3(7, 0.8f, 6)));
            h.Cameras.Add(CameraDef.Indoor("Counter", 70, new Vector3(13.9f, 2.45f, 9.6f), 270, new Vector3(10, 0.8f, 7.5f)));
            h.Cameras.Add(CameraDef.Indoor("Office", 80, new Vector3(10.1f, 2.45f, 12.6f), 90, new Vector3(12.5f, 0.4f, 11)));
            Panel(h, 8.5f, 2.1f);
            Lights(h, 2.4f, (5, 4.5f), (10, 4.5f), (5, 8), (11, 7.5f), (6, 11.5f), (12, 11.5f));
            h.Business = Business.Find("records", true);
            return Shut(h, WallStyle.Brick, FenceStyle.Chain);
        }

        /// <summary>Cabinets in rows, pinball down one wall and skee-ball down the other. The prizes are at the back, and the tokens add up in the office.</summary>
        internal static HouseLayout Arcade()
        {
            var h = Start(1, 2, 15, 15);
            Front(h, 2, 7, 2, 3, 4, 5, 10, 11, 12, 13);
            Line(h, 1, 11, 15, true);
            Put(h, EdgeKind.Door, 13, 11, true);
            Line(h, 7, 11, 15, false);
            Put(h, EdgeKind.Door, 7, 13, false);
            Trap(h, new Tile(10, 13), new Tile(7, 13), new Tile(7, 14));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(12, 14), 2));

            Add(h, "arcade_prize_counter", 7.5f, 0, 9.7f, 180);
            Register(h, 8.3f, 1.04f, 9.7f, 180);
            Add(h, "game_console", 6.6f, 1.04f, 9.7f, 180);
            Add(h, "giant_teddy", 10.2f, 0, 9.7f, 180);
            foreach (float z in new[] { 4f, 5f, 6f, 7f }) Add(h, "pinball_machine", 1.72f, 0, z, 90);
            Add(h, "skeeball_lane", 13.4f, 0, 4.5f, 270);
            Add(h, "skeeball_lane", 13.4f, 0, 5.7f, 270);
            Add(h, "token_machine", 5.5f, 0, 2.36f, 0);
            Add(h, "jukebox", 9.8f, 0, 2.42f, 0);
            foreach (float x in new[] { 4.6f, 5.4f, 9.6f, 10.4f }) Add(h, "arcade_cabinet", x, 0, 6.6f, 180);

            Add(h, "arcade_cabinet", 2.5f, 0, 13.5f, 90);
            Add(h, "game_console", 4.5f, 0, 12.5f, 180);
            Add(h, "giant_teddy", 5.5f, 0, 14.2f, 180);
            Add(h, "desk", 11f, 0, 14.58f, 180);
            Add(h, "dining_chair", 11f, 0, 13.8f, 0);
            Safe(h, 14.45f, 13f, 270, "deposit_bag", "cash_stack", "cash_stack");

            h.Cameras.Add(CameraDef.Indoor("Floor", 85, new Vector3(1.1f, 2.45f, 2.6f), 90, new Vector3(8, 0.8f, 6)));
            h.Cameras.Add(CameraDef.Indoor("Prizes", 70, new Vector3(14.9f, 2.45f, 10.6f), 270, new Vector3(7.5f, 0.8f, 9)));
            h.Cameras.Add(CameraDef.Indoor("Office", 80, new Vector3(7.1f, 2.45f, 14.6f), 90, new Vector3(11, 0.6f, 12.5f)));
            Panel(h, 8.5f, 2.1f);
            Lights(h, 2.4f, (4, 4.5f), (11, 4.5f), (4, 8.5f), (11, 8.5f), (4, 13), (11, 13));
            h.Business = Business.Find("arcade", true);
            return Shut(h, WallStyle.Plain, FenceStyle.Chain);
        }

        /// <summary>Toys up both walls, two aisles and a sale stand in the middle. The biggest teddy's by the till.</summary>
        internal static HouseLayout Toys()
        {
            var h = Start(2, 3, 14, 14);
            Front(h, 3, 7, 3, 4, 5, 9, 10, 11, 12);
            Line(h, 2, 10, 14, true);
            Put(h, EdgeKind.Door, 12, 10, true);
            Line(h, 8, 10, 14, false);
            Put(h, EdgeKind.Door, 8, 12, false);
            Trap(h, new Tile(10, 11), new Tile(8, 12), new Tile(8, 13));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(13, 12), 3));

            Add(h, "checkout_counter", 7.5f, 0, 8.6f, 180);
            Register(h, 8.3f, 0.9f, 8.6f, 180);
            Add(h, "game_console", 6.7f, 0.9f, 8.6f, 180);
            Add(h, "giant_teddy", 10.5f, 0, 8.6f, 180);
            foreach (float z in new[] { 5f, 7.2f }) { Add(h, "toy_shelf", 2.3f, 0, z, 90); Add(h, "toy_shelf", 13.7f, 0, z, 270); }
            Add(h, "grocery_shelf_double", 5.2f, 0, 6.2f, 90);
            Add(h, "grocery_shelf_double", 9.8f, 0, 6.2f, 90);
            Add(h, "grocery_endcap_sale", 7.5f, 0, 4.6f, 180);
            Add(h, "rocking_horse", 4f, 0, 4.2f, 90);
            Add(h, "rocking_horse", 11f, 0, 4.2f, 270);

            Safe(h, 2.45f, 13.2f, 90, "deposit_bag", "cash_stack");
            Add(h, "giant_teddy", 5f, 0, 12.6f, 180);
            Add(h, "game_console", 6.5f, 0, 13.2f, 180);
            Add(h, "desk", 12f, 0, 13.58f, 180);
            Add(h, "game_console", 11.8f, 0.75f, 13.6f, 180);
            Add(h, "dining_chair", 12f, 0, 12.8f, 0);

            h.Cameras.Add(CameraDef.Indoor("Floor", 85, new Vector3(2.1f, 2.45f, 3.6f), 90, new Vector3(8, 0.8f, 6.5f)));
            h.Cameras.Add(CameraDef.Indoor("Till", 70, new Vector3(13.9f, 2.45f, 9.6f), 270, new Vector3(7.5f, 0.8f, 8)));
            h.Cameras.Add(CameraDef.Indoor("Office", 80, new Vector3(8.1f, 2.45f, 13.6f), 90, new Vector3(11, 0.6f, 11.5f)));
            Panel(h, 8.5f, 3.1f);
            Lights(h, 2.4f, (4.5f, 5.5f), (10.5f, 5.5f), (7.5f, 8), (5, 12), (11, 12));
            h.Business = Business.Find("toys", true);
            return Shut(h, WallStyle.Plain, FenceStyle.Hedge);
        }

        /// <summary>Sets for sale out front. Everything that's in for fixing is on the benches in the workshop, which is most of the place.</summary>
        internal static HouseLayout TvRepair()
        {
            var h = Start(2, 2, 14, 13);
            Front(h, 2, 7, 3, 4, 5, 9, 10, 11, 12);
            Line(h, 2, 8, 14, true);
            Put(h, EdgeKind.Door, 3, 8, true);
            Line(h, 10, 8, 13, false);
            Put(h, EdgeKind.Door, 10, 11, false);
            Trap(h, new Tile(5, 10), new Tile(9, 11), new Tile(9, 10));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(2, 10), 1));

            Add(h, "store_counter", 9f, 0, 6.6f, 180);
            Register(h, 9.8f, 1.05f, 6.6f, 180);
            Add(h, "vcr", 8.4f, 1.05f, 6.65f, 180);
            Add(h, "tv_wall", 13.68f, 0, 4.5f, 270);
            foreach (float z in new[] { 4f, 5.6f }) Add(h, "pawn_tv_stack", 2.5f, 0, z, 90);
            Add(h, "tv_crt", 2.5f, 1f, 4f, 90);
            Add(h, "tv_crt", 2.5f, 1f, 5.6f, 90);
            Add(h, "pawn_tv_stack", 5.8f, 0, 4.4f, 180);
            Add(h, "boombox", 5.8f, 1f, 4.4f, 180);

            Add(h, "repair_bench", 4.5f, 0, 12.5f, 180);
            Add(h, "repair_bench", 7.2f, 0, 12.5f, 180);
            Add(h, "tv_crt", 4.5f, 0.9f, 12.5f, 180);
            Add(h, "vcr", 7.4f, 0.9f, 12.5f, 180);
            Add(h, "camcorder", 6.7f, 0.9f, 12.45f, 180);
            Add(h, "big_screen_tv", 2.36f, 0, 10.5f, 90);
            Add(h, "desk", 12f, 0, 12.58f, 180);
            Safe(h, 13.55f, 9.5f, 270, "deposit_bag", "cash_stack");

            h.Cameras.Add(CameraDef.Indoor("Shop", 85, new Vector3(2.1f, 2.45f, 2.6f), 90, new Vector3(8, 0.8f, 5)));
            h.Cameras.Add(CameraDef.Indoor("Counter", 70, new Vector3(13.9f, 2.45f, 7.6f), 270, new Vector3(9, 0.8f, 6)));
            h.Cameras.Add(CameraDef.Indoor("Workshop", 80, new Vector3(2.1f, 2.45f, 8.6f), 90, new Vector3(6, 0.6f, 11)));
            Panel(h, 8.5f, 2.1f);
            Lights(h, 2.4f, (5, 4.5f), (10, 4.5f), (5, 10.5f), (8, 11), (12, 10.5f));
            h.Business = Business.Find("tvrepair", true);
            return Shut(h, WallStyle.Brick, FenceStyle.Chain);
        }
    }
}
