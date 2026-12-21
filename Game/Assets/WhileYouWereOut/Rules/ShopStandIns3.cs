using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The last seven of the bank's shops (wave 3). All the same box as the video store: a sales floor out front with the counter across
    /// its back, a stockroom behind with a breaker and a plate wired to a dropping floor, and an office with the safe. Only what's on the
    /// sales floor and in the stockroom is theirs.
    /// </summary>
    public static partial class StandIns
    {
        static HouseLayout Wave3(string id, WallStyle walls, FenceStyle fence, Action<HouseLayout> floor, params (string id, float x, float z)[] stock)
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
            floor(h);
            foreach (var (thing, x, z) in stock) Add(h, thing, x, 0, z, 180);

            Add(h, "desk", 12.5f, 0, 13.58f, 180);
            Add(h, "dining_chair", 12.5f, 0, 12.8f, 0);
            Safe(h, 14.45f, 11f, 270, "deposit_bag", "cash_stack", "cash_stack");

            h.Cameras.Add(CameraDef.Indoor("Floor", 85, new Vector3(1.1f, 2.45f, 2.6f), 90, new Vector3(7, 0.8f, 6)));
            h.Cameras.Add(CameraDef.Indoor("Counter", 70, new Vector3(14.9f, 2.45f, 9.6f), 270, new Vector3(7.5f, 0.8f, 8)));
            h.Cameras.Add(CameraDef.Indoor("Stockroom", 80, new Vector3(1.1f, 2.45f, 13.6f), 90, new Vector3(6, 0.6f, 12)));
            Panel(h, 8.5f, 2.1f);
            Lights(h, 2.4f, (4, 4.5f), (11, 4.5f), (7.5f, 7.5f), (5, 12), (12.5f, 12));
            h.Business = Business.Find(id, true);
            return Shut(h, walls, fence);
        }

        /// <summary>Booths down both walls, tables in between, the fountain by the counter and the oven in back.</summary>
        internal static HouseLayout Pizza() => Wave3("pizza", WallStyle.Plain, FenceStyle.Chain, h =>
        {
            foreach (float z in new[] { 3.4f, 5.4f }) { Add(h, "booth_seat", 1.95f, 0, z, 90); Add(h, "booth_seat", 14.05f, 0, z, 270); }
            foreach (var (x, z) in new[] { (4.6f, 4.2f), (4.6f, 6.4f), (10.4f, 4.2f), (10.4f, 6.4f) }) Add(h, "pizza_table", x, 0, z, 0);
            Add(h, "soda_fountain", 12.5f, 0, 8.6f, 180);
            Add(h, "condiment_station", 2.6f, 0, 8.7f, 180);
            // Pies waiting to go, on the counter.
            Add(h, "food_whole_pizza", 8.3f, 1.05f, 8.4f, 0);
            Add(h, "food_whole_pizza", 8.75f, 1.11f, 8.4f, 20);
        }, ("pizza_oven", 3.2f, 13.2f), ("pizza_box_stack", 5f, 13.4f), ("pizza_box_stack", 5.6f, 13.4f), ("pizza_box_stack", 5.3f, 12.8f));

        /// <summary>The case and the coffee at the counter, a counter with stools down one wall and little tables.</summary>
        internal static HouseLayout Donut() => Wave3("donut", WallStyle.Plain, FenceStyle.Chain, h =>
        {
            Add(h, "donut_case", 10.2f, 0, 8.4f, 180);
            Add(h, "coffee_urns", 12.4f, 0, 8.6f, 180);
            Add(h, "counter_with_stools", 1.65f, 0, 5.2f, 90);
            foreach (var (x, z) in new[] { (5f, 4.4f), (5f, 6.6f), (10.4f, 4.4f), (12.8f, 4.4f), (10.4f, 6.4f) }) Add(h, "pizza_table", x, 0, z, 0);
        }, ("coffee_station", 3.2f, 13.2f), ("grocery_shelf_wall", 6.4f, 13.5f));

        /// <summary>A row of booths down each wall, a couple of tables, the jukebox in the corner and the pie case by the counter.</summary>
        internal static HouseLayout Diner() => Wave3("diner", WallStyle.Plain, FenceStyle.Chain, h =>
        {
            foreach (float z in new[] { 3.2f, 4.9f, 6.6f }) { Add(h, "booth_seat", 1.95f, 0, z, 90); Add(h, "booth_seat", 14.05f, 0, z, 270); }
            Add(h, "pizza_table", 5.2f, 0, 5f, 0);
            Add(h, "pizza_table", 10f, 0, 5f, 0);
            Add(h, "jukebox", 12.6f, 0, 8.7f, 180);
            Add(h, "pie_case", 9.6f, 0, 8.5f, 180);
        }, ("coffee_station", 3.2f, 13.2f), ("pizza_oven", 6f, 13.2f));

        /// <summary>Coolers down one wall, buckets down the other and in the middle, plants about.</summary>
        internal static HouseLayout Florist() => Wave3("florist", WallStyle.Plain, FenceStyle.Chain, h =>
        {
            Add(h, "flower_cooler", 14.5f, 0, 4.5f, 270);
            Add(h, "flower_cooler", 14.5f, 0, 7f, 270);
            Add(h, "flower_buckets", 1.5f, 0, 3.9f, 90);
            Add(h, "flower_buckets", 1.5f, 0, 6.2f, 90);
            Add(h, "flower_buckets", 5f, 0, 5.2f, 0);
            Add(h, "flower_buckets", 10.2f, 0, 5.2f, 0);
            foreach (var (x, z) in new[] { (4f, 3f), (11.2f, 3f), (12.4f, 8.7f), (2.6f, 8.7f) }) Add(h, "houseplant", x, 0, z, 0);
        }, ("flower_buckets", 3.4f, 13.2f), ("houseplant", 5.6f, 13.3f));

        /// <summary>Washers down one wall and dryers down the other, folding tables and carts between, the change machine by the counter.</summary>
        internal static HouseLayout Laundry() => Wave3("laundry", WallStyle.Plain, FenceStyle.Chain, h =>
        {
            for (int i = 0; i < 7; i++)
            {
                float z = 3f + i * 0.75f;
                Add(h, "laundry_washer", 1.45f, 0, z, 90);
                Add(h, "laundry_dryer_stack", 14.55f, 0, z, 270);
            }
            Add(h, "laundry_fold_table", 5f, 0, 5.6f, 0);
            Add(h, "laundry_fold_table", 10.2f, 0, 5.6f, 0);
            Add(h, "laundry_cart", 5f, 0, 4f, 0);
            Add(h, "laundry_cart", 10.2f, 0, 4f, 0);
            Add(h, "change_machine", 12.4f, 0, 8.8f, 180);
        }, ("laundry_cart", 3.2f, 13.2f), ("grocery_shelf_wall", 6f, 13.5f));

        /// <summary>Three chairs at their mirrors down one wall, and somewhere to wait down the other.</summary>
        internal static HouseLayout Barber() => Wave3("barber", WallStyle.Plain, FenceStyle.Chain, h =>
        {
            foreach (float z in new[] { 3.6f, 5.6f, 7.6f })
            {
                Add(h, "barber_station", 1.3f, 0, z, 90);
                Add(h, "barber_chair", 2.5f, 0, z, 270);
            }
            foreach (float z in new[] { 3.4f, 4.2f, 5f, 5.8f, 6.6f }) Add(h, "dining_chair", 14.4f, 0, z, 270);
            Add(h, "houseplant", 12.6f, 0, 8.7f, 0);
        }, ("laundry_cart", 3.2f, 13.2f), ("grocery_shelf_wall", 6f, 13.5f));

        /// <summary>Lumber down one wall, shelves down the other and two aisles between, nails in bins, and the paint mixer and key cutter by the counter.</summary>
        internal static HouseLayout Hardware() => Wave3("hardware", WallStyle.Plain, FenceStyle.Chain, h =>
        {
            Add(h, "lumber_rack", 14.65f, 0, 4.3f, 270);
            Add(h, "lumber_rack", 14.65f, 0, 7f, 270);
            foreach (float z in new[] { 3.4f, 5.6f }) Add(h, "grocery_shelf_wall", 1.36f, 0, z, 90);
            Add(h, "grocery_shelf_double", 4.8f, 0, 4.8f, 0);
            Add(h, "grocery_shelf_double", 10.4f, 0, 4.8f, 0);
            Add(h, "bulk_nail_bins", 4.8f, 0, 6.9f, 0);
            Add(h, "key_cutting_machine", 10.5f, 0, 8.6f, 180);
            Add(h, "paint_mixer", 11.9f, 0, 8.6f, 180);
        }, ("lumber_rack", 4f, 13.6f), ("grocery_shelf_wall", 7.2f, 13.5f));
    }
}
