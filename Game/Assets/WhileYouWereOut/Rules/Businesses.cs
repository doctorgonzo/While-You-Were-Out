using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
#pragma warning disable UAL0010, UAL0013 // the lists never change, so there's nothing to clean up
    /// <summary>
    /// The other seventeen. Anybody can open any of them, and the bank has one of each kind it's built so far. Where the clerk goes, what's
    /// behind the counter and what's the back are worked out from the building, the same way they are for a shop somebody built.
    /// Prices, hours and values are all placeholders.
    /// </summary>
    public sealed partial class Business
    {
        public const string BankId = "bank";

        readonly string _sign, _awning, _goodsAre;
        readonly string[] _goods;
        readonly Func<HouseLayout> _build;

        /// <summary>What hangs outside besides the sign: the model, how far along the front from the door, how high, how far out, and which way it's turned.</summary>
        readonly (string model, float along, float y, float out_, float yaw)[] _dress;

        /// <summary>Goes on every window across the front.</summary>
        const string Bars = "window_bars";

        Business(string id, string name, string sign, (int price, int perDay) money, (int opens, int closes) hours, string awning, string[] goods, string goodsAre,
            Func<HouseLayout> build, params (string, float, float, float, float)[] dress)
        {
            (Id, Name, Price, PerDay, Opens, Closes, Front) = (id, name, money.price, money.perDay, hours.opens, hours.closes, -1);
            (_sign, _awning, _goods, _goodsAre, _build, _dress) = (sign, awning, goods, goodsAre, build, dress);
            _back = _forStaff = at => false;
            _layout = () => new HouseLayout();
            Outside = new (string, Vector3, float)[0];
        }

        static readonly (string, float, float, float, float) Open = ("neon_open_sign", 3f, 1.5f, -0.06f, 180), Mat = ("door_mat", 0, 0, 0.35f, 180),
            Easel = ("sidewalk_aframe_sign", -3.2f, 0, 1.1f, 160);

        static readonly Business[] Kinds =
        {
            new Business(BankId, "First Penny Savings", "sign_first_penny", (20000, 900), (9, 17), null,
                new[] { "atm_machine", "velvet_rope_post", "deposit_box_wall", "desk", "dining_chair" }, "an ATM, rope posts, a desk and chairs, or deposit boxes", StandIns.Bank, Mat),
            new Business("jeweler", "Golden Hour Jewelers", "sign_golden_hour", (12000, 500), (10, 19), "awning_brown",
                new[] { "jewelry_case", "watch_case", "ring_tower" }, "jewelry cases, watch cases or ring displays", StandIns.Jeweler, Mat, ("sidewalk_clock", -3.8f, 0, 1.2f, 180)),
            new Business("pawn", "Lucky Loan", "sign_lucky_loan", (7000, 350), (9, 21), "awning_yellow",
                new[] { "jewelry_case", "watch_case", "guitar_wall", "pawn_tv_stack", "grocery_shelf_wall" }, "cases, a guitar wall, TVs or shelves", StandIns.Pawn,
                Open, (Bars, 0, 0, 0, 180), ("pawn_balls_sign", 3.1f, 2.75f, 0.02f, 180)),
            new Business("liquor", "Corner Spirits", "sign_corner_spirits", (7000, 350), (10, 24), "awning_red",
                new[] { "liquor_shelf", "beer_case_stack", "cooler_wall", "snack_rack", "cigarette_rack" }, "liquor shelves, beer, coolers, snacks or cigarettes", StandIns.Liquor,
                Open, ("neon_liquor_sign", -1.8f, 1.6f, -0.06f, 180), (Bars, 0, 0, 0, 180)),
            new Business("pharmacy", "Mercy Drug", "sign_mercy_drug", (8000, 400), (8, 22), "awning_green",
                new[] { "pharmacy_shelf", "grocery_shelf_double", "grocery_endcap_sale", "cooler_wall", "coin_scale" }, "shelves, a sale display, a cooler or a scale", StandIns.Pharmacy, Easel),
            new Business("video", "Rewind Video", "sign_rewind_video", (5000, 250), (10, 24), "awning_blue",
                new[] { "video_shelf", "movie_standee", "video_return_box", "snack_rack" }, "video shelves, standees, a return box or snacks", StandIns.Video, Open, Easel),
            new Business("records", "Spin City Records", "sign_spin_city", (4500, 220), (11, 21), "awning_red",
                new[] { "record_bin", "listening_station", "poster_wall", "guitar_wall" }, "record bins, listening stations, posters or guitars", StandIns.Records, Open),
            new Business("arcade", "Pixel Palace", "sign_pixel_palace", (6000, 300), (12, 24), null,
                new[] { "pinball_machine", "skeeball_lane", "token_machine", "jukebox" }, "pinball, skee-ball, a token machine or a jukebox", StandIns.Arcade, Open),
            new Business("toys", "Toy Box", "sign_toy_box", (5000, 250), (9, 20), "awning_yellow",
                new[] { "toy_shelf", "rocking_horse", "grocery_shelf_double", "grocery_endcap_sale" }, "toy shelves, rocking horses or sale displays", StandIns.Toys, Easel),
            new Business("tvrepair", "Mr. Fix-It TV & VCR", "sign_mr_fix_it", (4500, 220), (9, 18), "awning_brown",
                new[] { "tv_wall", "pawn_tv_stack", "repair_bench" }, "a TV wall, a stack of TVs or a repair bench", StandIns.TvRepair, Open),
            new Business("pizza", "Tony's Pizza", "sign_tonys_pizza", (5500, 280), (11, 24), "awning_green",
                new[] { "pizza_table", "booth_seat", "soda_fountain", "condiment_station" }, "tables, booths, a soda fountain or condiments", StandIns.Pizza, Open, Easel),
            new Business("donut", "Holey Moley Donuts", "sign_holey_moley", (4500, 220), (5, 14), "awning_red",
                new[] { "donut_case", "coffee_urns", "pizza_table", "counter_with_stools" }, "a donut case, coffee urns, tables or a counter with stools", StandIns.Donut, Open),
            new Business("diner", "Moonlight Diner", "sign_moonlight_diner", (6000, 300), (0, 24), "awning_blue",
                new[] { "booth_seat", "jukebox", "pie_case", "pizza_table" }, "booths, a jukebox, a pie case or tables", StandIns.Diner, Open),
            new Business("florist", "Petal Pushers", "sign_petal_pushers", (4000, 200), (8, 18), "awning_green",
                new[] { "flower_buckets", "flower_cooler", "houseplant", "grocery_endcap_sale" }, "flower buckets, a flower cooler, plants or a sale display", StandIns.Florist,
                ("flower_buckets", 3.2f, 0, 0.9f, 180)),
            new Business("laundry", "Suds City", "sign_suds_city", (4000, 200), (6, 24), "awning_teal",
                new[] { "laundry_washer", "laundry_dryer_stack", "laundry_fold_table", "change_machine", "laundry_cart" }, "washers, dryers, folding tables, carts or a change machine", StandIns.Laundry, Open),
            new Business("barber", "Clip Joint", "sign_clip_joint", (3500, 180), (9, 19), "awning_blue",
                new[] { "barber_chair", "barber_station", "dining_chair" }, "barber chairs, stations or chairs to wait in", StandIns.Barber, ("barber_pole", 2.9f, 1.9f, 0.02f, 180)),
            new Business("hardware", "Nuts & Bolts Hardware", "sign_nuts_bolts", (5500, 280), (7, 19), "awning_brown",
                new[] { "bulk_nail_bins", "paint_mixer", "lumber_rack", "key_cutting_machine", "grocery_shelf_double", "grocery_shelf_wall" }, "nail bins, a paint mixer, lumber, a key cutter or shelves", StandIns.Hardware, Easel),
        };

        /// <summary>
        /// The order the bank's shops come in along the street, two to a block. It's set for good, so a block's pair never changes. It has once:
        /// the hardware store and the laundry traded places in 0.9, before anybody owned either, so there's one on every street.
        /// </summary>
        static readonly string[] Turns =
            { "grocery", "gas", "pawn", "liquor", "video", "pharmacy", "diner", "hardware", "jeweler", "pizza", "laundry", "records", BankId, "donut", "arcade", "barber", "toys", "florist", "tvrepair" };

        static Business[] _built;

        /// <summary>Every kind the bank has a shop of, for the tests and the street.</summary>
        public static IReadOnlyList<Business> TheBanks => All;

        /// <summary>The bank's own, for every kind that's been built by hand so far.</summary>
        static IEnumerable<Business> Built => _built ??= Kinds.Where(k => k._build != null).Select(Bank).ToArray();

        /// <summary>Things for behind the scenes, that any of the new ones can have though nobody buys them.</summary>
        static readonly string[] Backroom = { "bank_vault", "pizza_oven", "pizza_box_stack", "menu_board", "trash_station", "cigarette_rack", "coffee_station", "deposit_box_wall" };

        static HashSet<string> _newFittings;

        /// <summary>
        /// What somebody building one of these can pick from under Shop fittings: any counter, the safe, and what goes in this kind of shop.
        /// The first three can have everything they always could, which is all of it but what came with the seventeen.
        /// </summary>
        public bool Fits(string id)
        {
            if (IsCounter(id) || id == Catalog.OfficeSafe) return true;
            if (_goods != null) return _goods.Contains(id) || Backroom.Contains(id);
            _newFittings ??= new HashSet<string>(Catalog.All.SkipWhile(c => c.Id != "menu_board").Skip(1).Select(c => c.Id)); // the catalog lists them after the menu board
            return !_newFittings.Contains(id);
        }

        /// <summary>The awning, the bars and whatever else hangs out front of one of the new seventeen.</summary>
        void Dress(HouseLayout house, float middle, List<(string, Vector3, float)> outside, Action<string, float, float, float> put)
        {
            var front = house.Edges.Where(e => e.Y == 0 && e.AlongX && e.Z == Front && e.Kind is EdgeKind.Window or EdgeKind.FrontDoor).OrderBy(e => e.X).ToList();
            // Over the glass and under the sign, in one run from the first window to the last, so it's only open at the ends.
            if (_awning != null && front.Count > 0)
                for (int x = front[0].X; x <= front[^1].X; x++) outside.Add((_awning, new Vector3(x + 0.5f, 2.5f, Front - 0.08f), 180));
            foreach (var (model, along, y, out_, yaw) in _dress)
            {
                if (model == Bars)
                    foreach (var e in front.Where(e => e.Kind == EdgeKind.Window)) outside.Add((Bars, new Vector3(e.X + 0.5f, 0, Front), yaw));
                else if (y == 0) put(model, middle + along, Front - out_, yaw);
                else outside.Add((model, new Vector3(middle + along, y, Front - out_), yaw));
            }
        }
    }
}
