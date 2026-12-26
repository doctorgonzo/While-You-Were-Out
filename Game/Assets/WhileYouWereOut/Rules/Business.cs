using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
#pragma warning disable UAL0010, UAL0013 // the list never changes, so there's nothing to clean up
    /// <summary>
    /// Somewhere that isn't a house. Two lots on every block are kept for them, and nobody moves in on those. To a burglar they work just
    /// like a house does, so a business is a layout like any other, with a name and some things out front that are only for looks.
    /// </summary>
    public sealed partial class Business
    {
        /// <summary>Lots to a block, and which of them have a business.</summary>
        public const int Block = 8;

        public readonly string Id, Name;

        /// <summary>The wall with the glass front, as a Z.</summary>
        public readonly int Front;

        /// <summary>What stands outside: the model, where it is, and which way it's turned.</summary>
        public readonly IReadOnlyList<(string model, Vector3 at, float yaw)> Outside;

        /// <summary>How high its shutters go: up to the sign, or in under the awning. Any higher and their boxes cover the one and stick out of the other. (Issue 91)</summary>
        public float ShutterTop => Outside.Any(o => o.model.StartsWith("awning_")) ? 2.2f : 2.5f;

        /// <summary>Whether the shutter over a shop's front door or window has been forced up, because there's a way in there now.</summary>
        public static bool IsShutterUp(EntityKind kind, int state) =>
            kind == EntityKind.Door ? state is DoorState.Open or DoorState.Wedged or DoorState.Smashed : kind == EntityKind.Window && state != 0;

        /// <summary>What the bank wants for it, and what it takes in over a real day.</summary>
        public readonly int Price, PerDay;

        /// <summary>The hours on the sign. From 0 to 24 never shuts.</summary>
        public readonly int Opens, Closes;

        /// <summary>What the clerk does, and which way they'd face to keep an eye on the place.</summary>
        public readonly Shift Shift;
        public readonly float Faces;

        readonly Func<Vector3, bool> _forStaff;
        readonly Func<HouseLayout> _layout;

        public bool IsOpenAt(float hour) => hour % 24 >= Opens && hour % 24 < Closes;

        /// <summary>What it sounds like in there. A shop that's shut only has its coolers going.</summary>
        public string Inside(bool open) => !open ? "shop_shut_inside" : Id switch
        {
            "diner" or "donut" or "pizza" or "buzzys" => "shop_diner_inside",
            "grocery" or "gas" or "liquor" or "pharmacy" or "hardware" => "shop_store_inside",
            "arcade" => "shop_arcade_inside",
            "laundry" => "shop_laundry_inside",
            _ => "shop_quiet_inside",
        };

        /// <summary>Behind the counter and in the back, where a customer has no business being.</summary>
        public bool IsForStaff(Vector3 at) => _forStaff(at);

        public string Hours(float hour)
        {
            if (Closes - Opens >= 24) return "open all night";
            return IsOpenAt(hour) ? "open until " + OnTheHour(Closes) : "shut until " + OnTheHour(Opens);
        }

        static string OnTheHour(int hour) => $"{(hour + 11) % 12 + 1} {(hour % 24 < 12 ? "AM" : "PM")}";

        /// <summary>Who works here, if it's on this lot. The first three have three of each to choose from, and the rest have one.</summary>
        public string ClerkOn(int lot) =>
            $"{((lot / Block + (Id == "grocery" ? 0 : 1)) % 2 == 0 ? "female" : "male")}_{(Id == "buzzys" ? "burger" : Id)}_clerk_{Math.Max(0, lot) / Block % (Id is "grocery" or "gas" or "buzzys" ? 3 : 1) + 1}";

        Business(string id, string name, (int price, int perDay) money, int front, (int opens, int closes) hours, float faces, Shift shift, Func<Vector3, bool> forStaff, Func<Vector3, bool> back, Func<HouseLayout> layout, params (string, Vector3, float)[] outside) =>
            (Id, Name, Price, PerDay, _back, Front, Opens, Closes, Faces, Shift, _forStaff, _layout, Outside, _sign) = (id, name, money.price, money.perDay, back, front, hours.opens, hours.closes, faces, shift, forStaff, layout, outside, id switch { "grocery" => "sign_thrifty_basket", "gas" => "sign_starlite", _ => "sign_buzzys" });

        public static readonly Business Grocery = new Business("grocery", "Thrifty Basket", (6000, 300), 2, (7, 23), 290,
            new Shift(new[] { new Vector3(11.2f, 0, 5.85f), new Vector3(9.7f, 0, 6.2f), new Vector3(9.7f, 0, 9.45f), new Vector3(7.38f, 0, 9.45f), new Vector3(7.38f, 0, 6.8f) },
                (0, 225, 9), (0, 300, 7), (2, 90, 14), (4, 270, 18)),
            at => at.Z > 11, at => at.Z > 11, StandIns.Grocery,
            ("sign_thrifty_basket", new Vector3(7.5f, 3.05f, 1.88f), 180),
            ("shopping_cart", new Vector3(13.4f, 0, 1.1f), 90), ("shopping_cart", new Vector3(13.4f, 0, 0.3f), 94), ("shopping_cart", new Vector3(2.2f, 0, -1.2f), 35),
            ("trash_can", new Vector3(5, 0, 1.4f), 180));

        public static readonly Business Gas = new Business("gas", "Starlite", (8000, 400), 9, (0, 24), 190,
            new Shift(new[] { new Vector3(9, 0, 14), new Vector3(6.7f, 0, 13.9f), new Vector3(6.3f, 0, 12.75f), new Vector3(4.65f, 0, 12.65f) },
                (0, 180, 10), (0, 0, 7), (3, 270, 18), (1, 330, 8)),
            at => at.X > 11 || at.Z > 12.6f && at.X > 7.35f, at => at.X > 11, StandIns.Gas,
            ("gas_canopy", new Vector3(8, 0, 3.6f), 180), ("pump_island", new Vector3(8, 0, 3.6f), 180),
            ("gas_pump", new Vector3(7.1f, 0.15f, 3.6f), 180), ("gas_pump", new Vector3(8.9f, 0.15f, 3.6f), 180),
            ("gas_price_sign", new Vector3(0.6f, 0, -1.6f), 90), ("sign_starlite", new Vector3(6.2f, 3.05f, 8.88f), 180),
            ("ice_chest", new Vector3(12.2f, 0, 8.4f), 180), ("trash_can", new Vector3(3.4f, 0, 8.4f), 180));

        /// <summary>The bank never has one of these, so there's only the ones people build.</summary>
        public static readonly Business Buzzys = new Business("buzzys", "Buzzy's Burgers", (0, 350), -1, (10, 24), 0, null, at => false, at => false, () => new HouseLayout());

        // Worked out the first time they're asked for, so it doesn't matter which file's statics are set up first.
        static Business[] _all, _toOpen;
        static Business[] All => _all ??= new[] { Grocery, Gas }.Concat(Built).ToArray();

        /// <summary>Every kind somebody can open, with nothing built yet.</summary>
        public static IReadOnlyList<Business> ToOpen => _toOpen ??= new[] { Grocery, Gas, Buzzys }.Concat(Kinds).Select(b => b.BuiltAs(new HouseLayout())).ToArray();

        public static Business Find(string id, bool opened = false) => (opened ? ToOpen : All).FirstOrDefault(b => b.Id == id);

        /// <summary>The one on this lot, or null if it's for a house.</summary>
        /// <summary>How many blocks there are before anybody has moved in. Lots nobody has taken get houses of ours, so there's somebody to rob.</summary>
        public const int Blocks = 4;

        /// <summary>
        /// Two lots on a block are shops, and they take turns in one order that never changes. A kind that hasn't been built yet gives its
        /// turn to a grocery or a gas station.
        /// </summary>
        public static Business On(int lot)
        {
            int slot = (lot % Block) switch { 3 => 0, 6 => 1, _ => -1 };
            if (slot < 0) return null;
            string id = Turns[(lot / Block * 2 + slot) % Turns.Length];
            return All.FirstOrDefault(b => b.Id == id) ?? (slot == 0 ? Grocery : Gas);
        }

        public HouseLayout Layout() => _layout();
    }

    public static partial class StandIns
    {
        /// <summary>
        /// Aisles out front, and an office in the back corner with the safe in it. The office is locked, and the way around through
        /// the stockroom has a plate that can be walked around by anybody who's looking down.
        /// </summary>
        internal static HouseLayout Grocery()
        {
            var h = Start(1, 2, 15, 15);
            Line(h, 1, 11, 15, true);
            Line(h, 10, 11, 15, false);
            foreach (int x in new[] { 2, 3, 4, 5, 9, 10, 11, 12 }) Put(h, EdgeKind.Window, x, 2, true);
            Put(h, EdgeKind.FrontDoor, 7, 2, true);
            Put(h, EdgeKind.Doorway, 3, 11, true);
            Put(h, EdgeKind.LockedDoor, 12, 11, true);
            Put(h, EdgeKind.Doorway, 10, 13, false);
            Trap(h, new Tile(8, 13), new Tile(9, 13));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(6, 14), 2));

            foreach (float x in new[] { 4, 6.25f, 8.5f })
                foreach (float z in new[] { 6, 8 }) Add(h, "grocery_shelf_double", x, 0, z, 90);
            Add(h, "grocery_endcap_sale", 6.25f, 0, 4.7f, 180);
            foreach (float z in new[] { 4.8f, 7.9f }) Add(h, "cooler_wall", 1.57f, 0, z, 90);
            Add(h, "checkout_counter", 11.6f, 0, 4.8f, 180);
            Add(h, "produce_bin", 11.4f, 0, 8, 180);
            foreach (float z in new[] { 7.2f, 9.3f }) Add(h, "grocery_shelf_wall", 14.65f, 0, z, 270);
            Add(h, "freezer_chest", 7.5f, 0, 10.4f, 180);
            Add(h, "cash_register", 10.95f, 0.9f, 4.8f, 180);
            h.Store(h.Loot.Last(), Catalog.Find("till_cash"));

            foreach (float x in new[] { 2.2f, 6.5f }) Add(h, "grocery_shelf_wall", x, 0, 14.65f, 180);
            Add(h, "grocery_shelf_wall", 1.35f, 0, 12.6f, 90);
            Add(h, "cigarette_carton", 5.2f, 0, 12, 20);
            Add(h, "cigarette_carton", 5.6f, 0, 12.1f, 70);

            Add(h, "desk", 13.6f, 0, 14.58f, 180);
            Add(h, "computer_pc", 13.6f, 0.75f, 14.58f, 180);
            Add(h, "dining_chair", 13.6f, 0, 13.7f, 0);
            Add(h, "office_safe", 10.5f, 0, 11.75f, 0);
            h.Store(h.Loot.Last(), Catalog.Find("deposit_bag"));
            h.Store(h.Loot.Last(l => l.IsSafe), Catalog.Find("cash_stack"));

            h.Cameras.Add(CameraDef.Indoor("Aisles", 85, new Vector3(1.1f, 2.45f, 2.6f), 90, new Vector3(8, 0.8f, 7)));
            h.Cameras.Add(CameraDef.Indoor("Register", 70, new Vector3(14.9f, 2.45f, 2.6f), 270, new Vector3(10.5f, 0.8f, 5.5f)));
            h.Cameras.Add(CameraDef.Indoor("Office", 80, new Vector3(14.9f, 2.45f, 11.6f), 270, new Vector3(11, 0.6f, 13.5f)));
            Panel(h, 8.5f, 2.1f);
            Lights(h, 2.4f, (4.5f, 4.5f), (11.5f, 4.5f), (5, 8.5f), (11, 8.5f), (5, 13), (12.5f, 13));
            h.Walls = WallStyle.Brick;
            h.FlatRoof = true;
            h.Business = Business.Grocery;
            DemoHouse.FenceIn(h, FenceStyle.Chain);
            return Finish(h);
        }

        /// <summary>One room and an office, behind the pumps. The office has a lock on its door, and a window with paint cans waiting.</summary>
        internal static HouseLayout Gas()
        {
            var h = Start(3, 9, 14, 15);
            Line(h, 11, 9, 15, false);
            foreach (int x in new[] { 3, 4, 5, 6, 9 }) Put(h, EdgeKind.Window, x, 9, true);
            Put(h, EdgeKind.FrontDoor, 8, 9, true);
            Put(h, EdgeKind.LockedDoor, 11, 10, false);
            Put(h, EdgeKind.Window, 12, 15, true);
            var plate = new Tile(12, 13);
            var cans = new Hanging(HangingKind.Cans, new Tile(12, 12), 0);
            h.Plates.Add(plate);
            h.Hangings.Add(cans);
            h.Wires.Add(new Wire(plate, cans.Node));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(13, 12), 3));

            Add(h, "store_counter", 8.9f, 0, 13.1f, 180);
            Add(h, "cigarette_rack", 8.9f, 0, 14.74f, 180);
            Add(h, "cooler_wall", 3.57f, 0, 12.2f, 90);
            foreach (float x in new[] { 5.6f, 7 }) Add(h, "snack_rack", x, 0, 11.6f, 90);
            Add(h, "coffee_station", 5.4f, 0, 14.58f, 180);
            Add(h, "cash_register", 8, 1.05f, 13.1f, 180);
            h.Store(h.Loot.Last(), Catalog.Find("till_cash"));
            foreach (float x in new[] { 8.7f, 8.9f }) Add(h, "lottery_tickets", x, 1.05f, 13.2f, 180);
            foreach (float x in new[] { 9.2f, 9.5f }) Add(h, "cigarette_carton", x, 1.05f, 12.9f, 180);

            Add(h, "desk", 13.58f, 0, 13.9f, 270);
            Add(h, "boombox", 13.6f, 0.75f, 13.9f, 270);
            Add(h, "office_safe", 13.55f, 0, 9.6f, 270);
            h.Store(h.Loot.Last(), Catalog.Find("deposit_bag"));

            h.Cameras.Add(CameraDef.Indoor("Shop", 85, new Vector3(10.9f, 2.45f, 9.6f), 270, new Vector3(7, 0.8f, 13)));
            h.Cameras.Add(CameraDef.Indoor("Office", 80, new Vector3(11.1f, 2.45f, 14.4f), 90, new Vector3(13.2f, 0.6f, 10.5f)));
            Panel(h, 7.5f, 9.1f);
            Lights(h, 2.4f, (5.5f, 11.5f), (8.8f, 11.5f), (12.5f, 12));
            h.Walls = WallStyle.Siding;
            h.FlatRoof = true;
            h.Business = Business.Gas;
            DemoHouse.FenceIn(h, FenceStyle.Chain);
            return Finish(h);
        }
    }
}
