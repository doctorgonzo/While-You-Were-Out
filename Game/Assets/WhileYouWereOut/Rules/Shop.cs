using System;
using System.Collections.Generic;
using System.Linq;

namespace WhileYouWereOut.Rules
{
#pragma warning disable UAL0010, UAL0013 // the list never changes, so there's nothing to clean up
    /// <summary>What everything costs. Both the game and the server go by this, so the price you see is the price you pay.</summary>
    public static class Shop
    {
        public const int StartingCash = 5000, Paycheck = 150;
        public const int HospitalPercent = 10, ImpoundFee = 250;
        public const int Fine = 150; // for getting busted the first time, or for painting
        public const int FineShare = 4; // and one part in this many of what the haul was worth
        public const int ShoveFine = 150; // on top, for laying hands on a cop. It's two busts on their record, too
        public const int RecordFades = 3; // days they play without another bust, till it's gone

        /// <summary>What a bust costs: half as much again for each one on their record, which counts for less every day they stay out of trouble. (docs/plan-cops.md)</summary>
        public static int BustFine(int haul, int record, int cleanDays, bool first, bool shoved = false) =>
            (shoved ? ShoveFine : 0) + (first ? Fine : (int)Math.Round((Fine + Math.Max(0, haul) / FineShare) * (1 + 0.5 * record * Math.Clamp(RecordFades - cleanDays, 0, RecordFades) / RecordFades)));

        public const int OwnHospital = 25; // for getting caught in your own traps
        public const int InsuredDays = 3; // how long a new player's starting cash, and what they buy, is no good to a burglar
        public const string Returned = " (insured)"; // goes after the name of something a burglar took that went straight back
        public const int DronePrice = 7500; // one is all anybody needs, and it never wears out
        public const string Drone = "drone";

        // Something to save up for. Both are for good, whatever happens to the van. (0.9)
        public const int PearlPrice = 10000, RackPrice = 25000;

        /// <summary>Uniforms, a clipboard, and an afternoon of how to talk to people. It's no use to anybody once they've been caught in it.</summary>
        public const int DisguisePrice = 1000;
        public const string Disguise = "hard_hat"; // the picture of it
        public const int DebtInterestPercent = 10, MostDebt = 1000; // a day, and where it stops growing
        public const int BankFeePercent = 10; // for paying in. Taking out is free
        public const int BountyPercent = 20, MostBounty = 2000; // of what's stolen from real people, for whoever stops the burglar
        public const int TakenBackPercent = 25; // of what your own things are worth, for stealing them back
        public const int TapedPercent = 50, TapedHours = 24; // losing this much of a house in that long brings the police, and they stay that long
        public const int StandInCash = 300; // in the vaults of the houses that aren't anybody's

        static readonly Dictionary<string, (string name, int price)> Pieces = new Dictionary<string, (string, int)>
        {
            ["floor"] = ("Floor", 5), ["wall"] = ("Wall", 10), ["window"] = ("Window", 25), ["doorway"] = ("Doorway", 10), ["door"] = ("Door", 40),
            ["front_door"] = ("Front door", 60), ["stairs"] = ("Stairs", 100),
            ["fence_wood"] = ("Wood fence", 15), ["fence_chain"] = ("Chain link fence", 20), ["fence_picket"] = ("Picket fence", 10), ["fence_hedge"] = ("Hedge", 30), ["fence_gate"] = ("Gate", 50),
            ["pit"] = ("Pit", 150), ["plate"] = ("Pressure plate", 50), ["electric"] = ("Electric floor", 100),
            ["trapdoor"] = ("Trapdoor", 250), ["tripwire"] = ("Tripwire", 30), ["snare"] = ("Snare", 120), ["locked_door"] = ("Locked door", 120), ["slam_door"] = ("Slamming door", 300), ["steel_wall"] = ("Steel wall", 60),
            ["gear_switch"] = ("Switch", 40), ["gear_timer"] = ("Timer", 60), ["gear_both"] = ("Only if all", 40), ["gear_not"] = ("Opposite", 40), ["gear_blackout"] = ("Blackout", 80), ["gear_breaker"] = ("Breaker box", 100), ["gear_decoy"] = ("Decoy breaker box", 50),
            ["gear_gas"] = ("Gas", 350), ["gear_smoke"] = ("Smoke machine", 250), ["gear_sensor"] = ("Motion sensor", 150), ["hang_piano"] = ("Falling piano", 500), ["hang_cans"] = ("Paint cans", 150),
            ["gear_floodlight"] = ("Floodlight", 90), ["gear_strobe"] = ("Strobe light", 70), ["gear_beacon"] = ("Beacon", 60), ["gear_searchlight"] = ("Searchlight", 180),
            ["camera"] = ("Camera", 200), ["panel"] = ("Alarm panel", 100), ["panel_watched"] = ("Monitored alarm", 400), ["light"] = ("Ceiling light", 20),
        };

        static readonly Dictionary<string, int> Furniture = new Dictionary<string, int>
        {
            [Catalog.Vault] = 500, [Dogs.Bed] = 1000, [Dogs.House] = 1000, [Dogs.Sign] = 25, // the dog comes with the bed or the doghouse
            [Catalog.OfficeSafe] = 400,
            [Pets.CatBed] = 150, [Pets.CatTree] = 250, [Pets.Stand] = 400, [Pets.Cage] = 300, [Pets.Tank] = 350, [Pets.Feeder] = 40, // whoever lives there comes with it
            ["scratching_post"] = 25, ["litter_box"] = 15, ["pet_bowl"] = 10, ["beware_snake_sign"] = 25,
            ["cutout_owner"] = 60, ["cutout_cop"] = 60, ["cutout_big_guy"] = 60, ["cutout_dog"] = 50, // Issue 38
            ["cardboard_tv"] = 40, ["cardboard_vcr"] = 25, ["cardboard_stereo"] = 35, ["cardboard_painting"] = 40, [Catalog.FakeSafe] = 300, [Catalog.FakeSafeMousetrap] = 300, ["checkout_counter"] = 250, ["store_counter"] = 250, ["fastfood_counter"] = 350, ["grocery_shelf_double"] = 150, ["grocery_shelf_wall"] = 90, ["grocery_endcap_sale"] = 60,
            ["produce_bin"] = 80, ["freezer_chest"] = 250, ["cooler_wall"] = 400, ["cigarette_rack"] = 120, ["snack_rack"] = 60, ["coffee_station"] = 120,
            ["flat_grill"] = 300, ["deep_fryer"] = 250, ["soda_fountain"] = 200, ["condiment_station"] = 60, ["booth_seat"] = 120, ["trash_station"] = 50, ["menu_board"] = 80,
            ["bank_teller_counter"] = 600, ["bank_vault"] = 2000, ["deposit_box_wall"] = 500, ["atm_machine"] = 800, ["velvet_rope_post"] = 30, ["jewelry_case"] = 300, ["watch_case"] = 350,
            ["ring_tower"] = 80, ["guitar_wall"] = 120, ["pawn_tv_stack"] = 200, ["plexi_counter"] = 450, ["liquor_shelf"] = 150, ["beer_case_stack"] = 60, ["pharmacy_counter"] = 350,
            ["pharmacy_shelf"] = 150, ["coin_scale"] = 100, ["video_shelf"] = 120, ["video_return_box"] = 80, ["movie_standee"] = 30, ["record_bin"] = 90, ["listening_station"] = 150,
            ["poster_wall"] = 40, ["pinball_machine"] = 700, ["skeeball_lane"] = 600, ["token_machine"] = 250, ["arcade_prize_counter"] = 300, ["toy_shelf"] = 120, ["rocking_horse"] = 60,
            ["tv_wall"] = 400, ["repair_bench"] = 150, ["pizza_oven"] = 500, ["pizza_table"] = 60, ["pizza_box_stack"] = 15, ["donut_case"] = 300, ["coffee_urns"] = 150,
            ["counter_with_stools"] = 350, ["jukebox"] = 400, ["pie_case"] = 150, ["flower_buckets"] = 80, ["flower_cooler"] = 400, ["laundry_washer"] = 200, ["laundry_dryer_stack"] = 300,
            ["laundry_fold_table"] = 60, ["change_machine"] = 250, ["laundry_cart"] = 30, ["barber_chair"] = 250, ["barber_station"] = 150, ["bulk_nail_bins"] = 100, ["paint_mixer"] = 200,
            ["lumber_rack"] = 100, ["key_cutting_machine"] = 200,
            ["flag_yard_snek"] = 60, ["flag_yard_snek_drawing"] = 60, ["flag_yard_usa"] = 60, ["flag_yard_pirate"] = 60, ["flag_yard_checkered"] = 60, ["flag_yard_peace"] = 60, ["flag_yard_flamingo"] = 60, ["flag_yard_pumpkin"] = 60, ["flag_yard_christmas"] = 60,
            ["flag_wall_snek"] = 25, ["flag_wall_snek_drawing"] = 25, ["flag_wall_usa"] = 25, ["flag_wall_pirate"] = 25, ["flag_wall_checkered"] = 25, ["flag_wall_peace"] = 25, ["flag_wall_flamingo"] = 25, ["flag_wall_pumpkin"] = 25, ["flag_wall_christmas"] = 25,
            ["flag_flat_snek"] = 20, ["flag_flat_snek_drawing"] = 20, ["flag_flat_usa"] = 20, ["flag_flat_pirate"] = 20, ["flag_flat_checkered"] = 20, ["flag_flat_peace"] = 20, ["flag_flat_flamingo"] = 20, ["flag_flat_pumpkin"] = 20, ["flag_flat_christmas"] = 20,
            ["flag_yard_gang_01"] = 60, ["flag_yard_gang_02"] = 60, ["flag_yard_gang_03"] = 60, ["flag_yard_gang_04"] = 60, ["flag_yard_gang_05"] = 60, ["flag_yard_gang_06"] = 60, ["flag_yard_gang_07"] = 60, ["flag_yard_gang_08"] = 60,
            ["flag_wall_gang_01"] = 25, ["flag_wall_gang_02"] = 25, ["flag_wall_gang_03"] = 25, ["flag_wall_gang_04"] = 25, ["flag_wall_gang_05"] = 25, ["flag_wall_gang_06"] = 25, ["flag_wall_gang_07"] = 25, ["flag_wall_gang_08"] = 25,
            ["flag_flat_gang_01"] = 20, ["flag_flat_gang_02"] = 20, ["flag_flat_gang_03"] = 20, ["flag_flat_gang_04"] = 20, ["flag_flat_gang_05"] = 20, ["flag_flat_gang_06"] = 20, ["flag_flat_gang_07"] = 20, ["flag_flat_gang_08"] = 20,
            ["bar_counter"] = 120, ["bar_counter_corner"] = 120, ["bar_stool"] = 30, ["bar_back"] = 300, ["pool_table"] = 400, ["hall_table"] = 120, ["hall_throne"] = 250, ["beer_taps"] = 80, ["drink_beer_mug"] = 3, ["dartboard"] = 30,
            ["poster_almost_friday"] = 10, ["poster_anywhere_but_here"] = 10, ["poster_tripwires"] = 10, ["poster_trust"] = 10, ["poster_breakfast_from_beyond"] = 10, ["poster_mellow_out"] = 10,
            ["poster_he_owes_me"] = 10, ["poster_karate_and_tax_prep"] = 10, ["poster_wedge"] = 10, ["poster_my_room"] = 10, ["poster_my_stuff"] = 10, ["poster_sweat_it_out"] = 10,
            ["tree_christmas"] = 80, ["tree_aluminum"] = 60, ["stocking_red"] = 10, ["stocking_green"] = 10, ["stocking_coal"] = 10, ["wreath"] = 20, ["candy_cane"] = 5, ["sleigh"] = 200,
            ["lawn_nativity"] = 150, ["lawn_santa_light_up"] = 60, ["lawn_deer_light_up"] = 70, ["lawn_sign_peace"] = 25, ["lawn_santa_passed_out"] = 75, ["lawn_snowman_mooning"] = 45, ["lawn_gingerbread_crime"] = 40,
            ["lawn_sign_naughty"] = 25, ["lawn_sign_santa_owes"] = 25, ["coal_pile"] = 5,
            [Catalog.KrampusBasket] = 0, // nobody sells it
            ["couch"] = 120, ["armchair"] = 70, ["coffee_table"] = 40, ["tv_stand"] = 40, ["dining_table"] = 80, ["dining_chair"] = 20, ["bed"] = 150,
            ["dresser"] = 80, ["bookshelf"] = 60, ["floor_lamp"] = 25, ["nightstand"] = 30, ["desk"] = 70,
            ["fridge"] = 200, ["stove"] = 150, ["counter"] = 50, ["counter_sink"] = 70, ["washing_machine"] = 150, ["toilet"] = 60, ["bathtub"] = 100, ["bathroom_sink"] = 50,
            ["rug_large"] = 40, ["rug_small"] = 20, ["curtain_open"] = 15, ["curtain_closed"] = 15, ["blinds_open"] = 25, ["blinds_closed"] = 25, ["houseplant"] = 15, ["clock_wall"] = 15, [Catalog.Mirror] = 45, ["lawn_gnome"] = 15, ["lawn_flamingo"] = 10, ["garden_hose"] = 15, ["satellite_dish"] = 60, ["newspaper"] = 2, ["drive_thru_speaker"] = 80, ["mop_bucket"] = 20, ["wet_floor_sign"] = 10, ["shopping_basket"] = 8, [Catalog.Board] = 20, [Catalog.Frame] = 15, [Catalog.Snek] = 20, [Catalog.TapeShelf] = 40,
        };

        public static string PieceOf(EdgeKind kind) => kind switch
        {
            EdgeKind.Window => "window", EdgeKind.Doorway => "doorway", EdgeKind.Door => "door", EdgeKind.FrontDoor => "front_door",
            EdgeKind.LockedDoor => "locked_door", EdgeKind.SlamDoor => "slam_door", EdgeKind.SteelWall => "steel_wall", _ => "wall",
        };

        public static string PanelOf(HouseLayout house) => house.AlarmWatched ? "panel_watched" : "panel";

        public static string PieceOf(FenceStyle style) => "fence_" + style.ToString().ToLowerInvariant();

        public static string PieceOf(GearKind kind) => "gear_" + kind.ToString().ToLowerInvariant();

        public static string PieceOf(HangingKind kind) => "hang_" + kind.ToString().ToLowerInvariant();

        /// <summary>False for anything that isn't sold.</summary>
        public static bool Sells(string id) => id != null && (Pieces.ContainsKey(id) || Catalog.Find(id) != null);

        public static int PriceOf(string id) => Pieces.TryGetValue(id, out var piece) ? piece.price : Furniture.TryGetValue(id, out int price) ? price : Catalog.Find(id).Value;

        /// <summary>What you get for one by phone. Half for valuables, except that cash is cash. Nobody steals walls or couches, so those fetch what they cost.</summary>
        public static int WorthOf(string id) => !Catalog.IsCash(id) && IsLoot(id) ? PriceOf(id) / 2 : PriceOf(id);

        public static bool IsLoot(string id) => Catalog.Find(id) is { IsLoot: true };

        public static string NameOf(string id) => Pieces.TryGetValue(id, out var piece) ? piece.name : Catalog.Find(id)?.Name ?? id;

        /// <summary>Everything in a house that had to be bought. The front door camera and the vault's cash come by themselves.</summary>
        public static Dictionary<string, int> Count(HouseLayout house)
        {
            var found = new Dictionary<string, int>();
            void Add(string id, int count = 1)
            {
                if (count == 0) return;
                found.TryGetValue(id, out int had);
                found[id] = had + count;
            }
            if (house == null) return found;
            Add("floor", house.Floors.Count);
            Add("pit", house.Pits.Count);
            Add("plate", house.Plates.Count);
            Add("electric", house.ElectricFloors.Count);
            Add("trapdoor", house.Trapdoors.Count);
            Add("tripwire", house.Tripwires.Count);
            Add("snare", house.Snares.Count);
            foreach (var g in house.Gears) Add(PieceOf(g.Kind));
            foreach (var h in house.Hangings) Add(PieceOf(h.Kind));
            Add("stairs", house.Stairs.Count);
            Add("light", house.Lights.Count);
            Add("camera", house.Cameras.Count(c => c.Smashable));
            if (house.HasAlarmPanel) Add(PanelOf(house));
            foreach (var e in house.Edges) Add(PieceOf(e.Kind));
            foreach (var f in house.Fences) Add(PieceOf(f.Style));
            foreach (var f in house.Furniture) Add(Catalog.Open(f.Id));
            foreach (var l in house.Loot.Where(l => !l.InVault)) Add(l.Id);
            return found;
        }
    }

    /// <summary>
    /// Having nice things pays, as long as a burglar could get at them. A house only goes live once its owner has
    /// touched everything in it and walked out again, so everything in a live house counts.
    /// </summary>
    public static class NiceThings
    {
        public const int DailyPercent = 5, PercentPerCleanDay = 10, MostCleanDays = 10; // ten days without a robbery doubles it
        public const int BonusEvery = 7, BonusDays = 5; // each week without one pays five days' worth on top
        public const int YardDays = 3, YardValue = 1000; // what it takes to get the sign

        /// <summary>The second of anything counts half as much as the first, the third half of that, and so on. Cash isn't nice, it's cash.</summary>
        public static int Value(HouseLayout live)
        {
            if (live == null) return 0;
            var seen = new Dictionary<string, int>();
            float total = 0;
            foreach (var item in live.Loot.Where(l => !l.InVault && !Catalog.IsCash(l.Id)))
            {
                seen.TryGetValue(item.Id, out int before);
                seen[item.Id] = before + 1;
                total += item.Value * (float)Math.Pow(0.5, before);
            }
            return (int)total;
        }

        /// <summary>How well off a house looks from the street, 0 to 3, by what's in it: a porch light, then a car, then a shiny one. (0.8)</summary>
        public static int Tier(int value) => value >= RichAt[2] ? 3 : value >= RichAt[1] ? 2 : value >= RichAt[0] ? 1 : 0;

        static readonly int[] RichAt = { 1000, 5000, 15000 };

        /// <summary>How much more they pay for having gone this long without a robbery: 1.0 to 2.0.</summary>
        public static float Streak(int cleanDays) => (100 + PercentPerCleanDay * Math.Min(Math.Max(cleanDays, 0), MostCleanDays)) / 100f;

        /// <summary>What they add to a day's paycheck.</summary>
        public static int Pay(int value, int cleanDays) => value * DailyPercent * (100 + PercentPerCleanDay * Math.Min(Math.Max(cleanDays, 0), MostCleanDays)) / 10000;
    }

    /// <summary>
    /// What somebody has apart from their house. Anything they take out of the house is refunded in full if they bought
    /// it, so moving a wall never costs a thing. What they stole goes into storage, and comes back out before anything new is bought.
    /// </summary>
    public sealed class Purse
    {
        public int Vault, Bank, Debt;
        public bool HasDrone, HasDisguise, HasPearl, HasRack;

        /// <summary>How much goes on their belt: more with a rack in the van.</summary>
        public int ToolRoom => HasRack ? Toolbelt.RackRoom : Toolbelt.Room;
        public readonly Dictionary<string, int> Storage = new Dictionary<string, int>();

        /// <summary>How many of the valuables in the house were paid for. The rest are somebody else's, so they can't be handed back for the full price.</summary>
        readonly Dictionary<string, int> _bought = new Dictionary<string, int>();
        bool _knowsBought = true; // false for a purse from before anybody kept track

        /// <summary>Stolen, and not unloaded yet. It can't be used or sold until it is.</summary>
        public readonly Dictionary<string, int> Van = new Dictionary<string, int>();
        public int InVan => Van.Values.Sum();

        /// <summary>Tools on the bench in the storage unit, where they're safe, and on the belt, where they aren't.</summary>
        public readonly Dictionary<string, int> Bench = new Dictionary<string, int>(), Belt = new Dictionary<string, int>();

        /// <summary>Moves one tool to the belt, or back to the bench. False if it isn't there or doesn't fit.</summary>
        public bool TryPack(string id, bool onBelt)
        {
            var (from, to) = onBelt ? (Bench, Belt) : (Belt, Bench);
            if (Toolbelt.Find(id) is not { } tool || Toolbelt.Count(from, id) == 0 || onBelt && !Toolbelt.Fits(Belt, tool, ToolRoom)) return false;
            Toolbelt.Add(from, id, -1);
            Toolbelt.Add(to, id, 1);
            return true;
        }

        public void Load(string id)
        {
            Van.TryGetValue(id, out int had);
            Van[id] = had + 1;
        }

        /// <summary>One thing out of the van, carried in by hand. It's in storage until the house it's in has been saved. False if it isn't in there.</summary>
        public bool TryCarryIn(string id)
        {
            if (id == null || !Van.TryGetValue(id, out int had)) return false;
            if (had > 1) Van[id] = had - 1;
            else Van.Remove(id);
            Store(id, 1);
            return true;
        }

        public void Unload()
        {
            foreach (var item in Van) Store(item.Key, item.Value);
            Van.Clear();
        }

        public int Cash => Vault + Bank;

        /// <summary>Loose change, in cents, and always less than a dollar. Payphones are all that take it.</summary>
        public int Change;

        /// <summary>"$1,234", with the cents if there are any.</summary>
        public string CashText => $"${Cash:n0}" + (Change > 0 ? $".{Change:00}" : "");

        public bool HasCoin(int cents) => Change >= cents || Cash > 0;

        /// <summary>Puts a coin in something, and breaks a dollar first if there isn't one. False, and nothing changes, if they're flat broke.</summary>
        public bool PayCoin(int cents)
        {
            if (!HasCoin(cents)) return false;
            if (Change < cents) Change += 100 * Pay(1);
            Change -= cents;
            return true;
        }

        public int Stored(string id) => Storage.TryGetValue(id, out int count) ? count : 0;

        public void Store(string id, int more)
        {
            int now = Math.Max(0, Stored(id) + more);
            if (now == 0) Storage.Remove(id);
            else Storage[id] = now;
        }

        /// <summary>Takes cash from the vault first, and then the bank. Returns how much there was.</summary>
        public int Pay(int amount)
        {
            int paid = Math.Min(Math.Max(amount, 0), Cash), fromVault = Math.Min(paid, Vault);
            Vault -= fromVault;
            Bank -= paid - fromVault;
            return paid;
        }

        /// <summary>Wages and sales. While you owe money, half of it goes on that.</summary>
        public void Earn(int amount)
        {
            int back = Math.Min(Debt, amount / 2);
            Debt -= back;
            Vault += amount - back;
        }

        /// <summary>
        /// Changes a house from one thing to another. Buys what isn't in storage, and refunds what was bought. The bill is what it
        /// comes to, so it's below zero if there's money back. If there isn't enough cash, nothing changes.
        /// </summary>
        public bool TryRebuild(Dictionary<string, int> before, Dictionary<string, int> after, out int bill)
        {
            bill = 0;
            var changes = new List<(string id, int stored, int bought)>();
            foreach (string id in before.Keys.Union(after.Keys))
            {
                before.TryGetValue(id, out int had);
                after.TryGetValue(id, out int wants);
                if (had == wants) continue;
                int bought = Catalog.IsTrophyId(id) ? 0 : !_knowsBought || !Shop.IsLoot(id) ? had : _bought.TryGetValue(id, out int paidFor) ? Math.Min(paidFor, had) : 0;
                int fromStorage = Math.Min(Math.Max(wants - had, 0), Stored(id)), buys = Math.Max(wants - had, 0) - fromStorage;
                int refunds = Math.Min(Math.Max(had - wants, 0), bought), toStorage = Math.Max(had - wants, 0) - refunds;
                if (buys > 0 && Catalog.IsTrophyId(id)) return false; // there's only one way to get those
                bill += (buys - refunds) * Shop.PriceOf(id);
                changes.Add((id, toStorage - fromStorage, bought + buys - refunds));
            }
            if (bill > Cash) return false;
            if (!_knowsBought)
            {
                // Everything that's there already counts as paid for.
                foreach (var thing in before.Where(t => Shop.IsLoot(t.Key))) _bought[thing.Key] = thing.Value;
                _knowsBought = true;
            }
            Pay(bill);
            if (bill < 0) Vault -= bill;
            foreach (var (id, stored, bought) in changes)
            {
                Store(id, stored);
                if (!Shop.IsLoot(id) || bought == 0) _bought.Remove(id);
                else _bought[id] = bought;
            }
            return true;
        }

        /// <summary>How many of these they paid for, out of the ones they've got.</summary>
        public int Bought(string id) => _bought.TryGetValue(id, out int count) ? count : 0;

        /// <summary>As "tv_crt 1", or a question mark if nobody's been keeping track.</summary>
        public string WriteBought() => _knowsBought ? Write(_bought) : "?";

        public void ReadBought(string text)
        {
            _knowsBought = text != null && text != "?";
            Read(text, _bought);
        }

        /// <summary>As "couch 1,floor 12".</summary>
        public string WriteStorage() => Write(Storage);
        public string WriteVan() => Write(Van);

        static string Write(Dictionary<string, int> things) => string.Join(",", things.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => s.Key + " " + s.Value));

        public void ReadStorage(string text) => Read(text, Storage);
        public void ReadVan(string text) => Read(text, Van);

        static void Read(string text, Dictionary<string, int> things)
        {
            things.Clear();
            foreach (string entry in (text ?? "").Split(','))
            {
                var words = entry.Split(' ');
                if (words.Length != 2 || !Shop.Sells(words[0]) || !int.TryParse(words[1], out int count) || count <= 0) continue;
                string id = Catalog.Open(words[0]); // closed curtains used to be something of their own
                things.TryGetValue(id, out int had);
                things[id] = had + count;
            }
        }
    }
}
