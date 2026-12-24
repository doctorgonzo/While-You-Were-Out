using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
#pragma warning disable UAL0010, UAL0013 // the list never changes, so there's nothing to clean up
    /// <summary>
    /// Everything you can put in a house that isn't part of the building. A saved house holds only the id,
    /// so nobody can save themselves a more valuable TV. Ids are the models' file names.
    /// </summary>
    public sealed class Catalog
    {
        /// <summary>Any phone you can call somebody on.</summary>
        public static bool IsPhone(string id) => id == Phone || id != null && id.StartsWith("phone_rotary_");

        public const string Mirror = "mirror_wall", Vault = "vault", Safe = "safe", Phone = "phone_wall", Board = "corkboard", Frame = "photo_frame", Snek = "snek_poster", OfficeSafe = "office_safe", TapeShelf = "tape_shelf";

        /// <summary>Stand in for a safe's slots when nothing's in them, and when a burglar hasn't seen inside.</summary>
        public const string EmptySlot = "empty", UnknownSlot = "unknown";
        const string Kitchen = "Kitchen and bath", Decor = "Decor", Decoys = "Decoys";
        public const string Flags = "Flags", Posters = "Posters", PosterStart = "poster_";

        /// <summary>Only sold while it's Christmas. (Season)</summary>
        public const string Christmas = "Christmas";

        /// <summary>Can't be bought or sold. It's only on the list for somebody who's won one.</summary>
        public const string Trophies = "Trophies", KrampusBasket = "krampus_basket";
        public bool IsTrophy => Group == Trophies;
        public static bool IsTrophyId(string id) => Find(id) is { IsTrophy: true };

        /// <summary>What shops are furnished with. Only for somebody building one.</summary>
        public const string ShopFittings = "Shop fittings";

        public readonly string Id, Name;

        /// <summary>The model it uses, which is almost always its own.</summary>
        public string Model { get; private set; }
        public readonly Vector3 Box;
        public readonly bool IsLoot;
        public bool OnWall { get; private set; }

        /// <summary>How high up a wall its middle goes.</summary>
        public float HangsAt { get; private set; } = 1.5f;
        public readonly LootSize Size;
        public readonly int Value;
        public readonly float Surface; // how high things stand on it, or 0 if they can't

        /// <summary>Hangs inside a window, and can be pulled open or shut. Each way is an item of its own, and they're hung open.</summary>
        public bool OnWindow { get; private set; }

        /// <summary>Blinds or curtains that nobody can see through.</summary>
        public bool IsShut { get; private set; }

        /// <summary>The same thing hanging open, for counting what somebody has. Anything else is just itself.</summary>
        public static string Open(string id) => Find(id) is { IsShut: true } ? Pulled(id, false) : id;

        /// <summary>Blinds or curtains, pulled one way or the other.</summary>
        public static string Pulled(string id, bool shut) => id.Substring(0, id.IndexOf('_')) + (shut ? "_closed" : "_open");

        /// <summary>Lies on the floor, and everything else can stand on it.</summary>
        public bool Flat { get; private set; }

        /// <summary>Goes on the grass, anywhere on the property.</summary>
        public bool Outdoors { get; private set; }

        /// <summary>Which list it's in while building.</summary>
        public string Group { get; private set; } = "Furniture";

        /// <summary>What the owner calls it in build mode, when that isn't what a burglar would take it for. (Issue 38)</summary>
        public string Shown => _shown ?? Name;
        string _shown;

        /// <summary>Cardboard, or a safe with a glove in it: it looks like the real thing, and isn't. (Issue 38)</summary>
        public bool IsFake { get; private set; }

        public static bool IsFakeId(string id) => Find(id) is { IsFake: true };

        public bool FitsInSafe => IsLoot && Size == LootSize.Small && Box.X <= 0.2f && Box.Y <= 0.2f;

        /// <summary>Worth exactly what it says on it, and nobody's idea of a nice thing.</summary>
        public static bool IsCash(string id) => id == "cash_stack" || id == "till_cash" || id == "deposit_bag";

        public const string FakeSafe = "fake_safe", FakeSafeMousetrap = "fake_safe_mousetrap";

        public static bool IsSafe(string id) => id == Safe || id == OfficeSafe || id == FakeSafe || id == FakeSafeMousetrap;

        Catalog(string id, string name, float w, float h, float d, float surface = 0)
        {
            Surface = surface;
            Id = Model = id;
            Name = name;
            Box = new Vector3(w, h, d);
        }

        Catalog(string id, string name, LootSize size, int value, float w, float h, float d, bool onWall = false) : this(id, name, w, h, d)
        {
            IsLoot = true;
            Group = "Valuables";
            Size = size;
            Value = value;
            OnWall = onWall;
        }

        public static readonly IReadOnlyList<Catalog> All = new[]
        {
            new Catalog(Vault, "Vault", 0.9f, 1.3f, 0.8f) { Group = "Vault" },
            new Catalog("couch", "Couch", 2f, 0.86f, 0.9f),
            new Catalog("armchair", "Armchair", 0.9f, 0.86f, 0.9f),
            new Catalog("coffee_table", "Coffee table", 1.1f, 0.42f, 0.6f, 0.42f),
            new Catalog("tv_stand", "TV stand", 1f, 0.5f, 0.44f, 0.5f),
            new Catalog("dining_table", "Table", 1.2f, 0.75f, 0.8f, 0.75f),
            new Catalog("dining_chair", "Chair", 0.44f, 0.92f, 0.44f),
            new Catalog("bed", "Bed", 1.44f, 1.05f, 2.1f),
            new Catalog("dresser", "Dresser", 1f, 0.85f, 0.5f, 0.85f),
            new Catalog("bookshelf", "Bookshelf", 0.9f, 1.8f, 0.34f, 1.8f),
            new Catalog(TapeShelf, "Tape shelf", 0.6f, 1.1f, 0.2f),
            new Catalog("floor_lamp", "Lamp", 0.42f, 1.7f, 0.42f),
            new Catalog("nightstand", "Nightstand", 0.45f, 0.55f, 0.4f, 0.55f),
            new Catalog("desk", "Desk", 1.2f, 0.75f, 0.6f, 0.75f),
            new Catalog("bar_counter", "Bar", 1f, 1.1f, 0.7f, 1.1f), // they join end to end
            new Catalog("bar_counter_corner", "Bar corner", 0.7f, 1.1f, 0.7f, 1.1f),
            new Catalog("bar_stool", "Bar stool", 0.4f, 0.75f, 0.4f),
            new Catalog("bar_back", "Shelves of bottles", 2f, 2.2f, 0.44f),
            new Catalog("pool_table", "Pool table", 2.4f, 0.85f, 1.3f),
            new Catalog("hall_table", "Carved-up table", 3f, 1.02f, 1.2f, 0.8f),
            new Catalog("hall_throne", "Antler recliner", 0.84f, 1.6f, 0.78f),

            new Catalog("fridge", "Fridge", 0.75f, 1.75f, 0.7f) { Group = Kitchen },
            new Catalog("stove", "Stove", 0.75f, 0.95f, 0.65f) { Group = Kitchen },
            new Catalog("counter", "Counter", 1f, 0.9f, 0.6f, 0.9f) { Group = Kitchen },
            new Catalog("counter_sink", "Kitchen sink", 1f, 0.9f, 0.6f) { Group = Kitchen },
            new Catalog("washing_machine", "Washing machine", 0.7f, 1.05f, 0.7f) { Group = Kitchen },
            new Catalog("toilet", "Toilet", 0.45f, 0.8f, 0.7f) { Group = Kitchen },
            new Catalog("bathtub", "Bathtub", 0.8f, 0.55f, 1.6f) { Group = Kitchen },
            new Catalog("bathroom_sink", "Bathroom sink", 0.55f, 0.85f, 0.45f) { Group = Kitchen },

            new Catalog("rug_large", "Large rug", 2f, 0.015f, 1.4f) { Group = Decor, Flat = true },
            new Catalog("rug_small", "Small rug", 1f, 0.015f, 0.7f) { Group = Decor, Flat = true },
            new Catalog("curtain_open", "Curtains", 1f, 1.5f, 0.12f) { Group = Decor, OnWindow = true },
            new Catalog("curtain_closed", "Curtains", 1f, 1.5f, 0.12f) { Group = Decor, OnWindow = true, IsShut = true },
            new Catalog("blinds_open", "Blinds", 1f, 1.5f, 0.06f) { Group = Decor, OnWindow = true },
            new Catalog("blinds_closed", "Blinds", 1f, 1.5f, 0.06f) { Group = Decor, OnWindow = true, IsShut = true },
            new Catalog("houseplant", "Houseplant", 0.5f, 1.1f, 0.5f) { Group = Decor },
            new Catalog("clock_wall", "Clock", 0.3f, 0.3f, 0.05f) { Group = Decor, OnWall = true },
            new Catalog(Phone, "Phone", LootSize.Small, 20, 0.2f, 0.25f, 0.1f, onWall: true) { Group = Decor }, // everyone starts with one, and it can be stolen like anything else
            // Desk phones in period colors. They work like the wall one.
            new Catalog("phone_rotary_almond", "Rotary phone, almond", LootSize.Small, 35, 0.22f, 0.13f, 0.24f) { Group = Decor },
            new Catalog("phone_rotary_avocado", "Rotary phone, avocado", LootSize.Small, 35, 0.22f, 0.13f, 0.24f) { Group = Decor },
            new Catalog("phone_rotary_brown", "Rotary phone, brown", LootSize.Small, 35, 0.22f, 0.13f, 0.24f) { Group = Decor },
            new Catalog("phone_rotary_gold", "Rotary phone, gold", LootSize.Small, 35, 0.22f, 0.13f, 0.24f) { Group = Decor },
            new Catalog("phone_rotary_orange", "Rotary phone, orange", LootSize.Small, 35, 0.22f, 0.13f, 0.24f) { Group = Decor },
            new Catalog(Board, "Cork board", 0.9f, 0.6f, 0.04f) { Group = Decor, OnWall = true },
            new Catalog(Mirror, "Mirror", 0.6f, 1f, 0.04f) { Group = Decor, OnWall = true }, // cameras see what it sees
            new Catalog(Frame, "Photo frame", 0.5f, 0.32f, 0.04f) { Group = Decor, OnWall = true }, // one of your photos, for anybody who comes in to see

            new Catalog("lawn_gnome", "Garden gnome", 0.22f, 0.53f, 0.22f) { Group = Decor, Outdoors = true },
            // Models that were sitting unused (docs/plan-unused-models.md)
            new Catalog("garden_hose", "Garden hose", 0.5f, 0.3f, 0.5f) { Group = Decor, Outdoors = true },
            new Catalog("satellite_dish", "Satellite dish", 0.7f, 0.8f, 0.5f) { Group = Decor, Outdoors = true },
            new Catalog("newspaper", "Newspaper", 0.3f, 0.05f, 0.12f) { Group = Decor, Outdoors = true },
            new Catalog("drive_thru_speaker", "Drive-thru speaker", 0.5f, 1.6f, 0.17f) { Group = Decor, Outdoors = true },
            new Catalog("beer_taps", "Beer taps", 0.6f, 0.45f, 0.3f) { Group = Decor },
            new Catalog("drink_beer_mug", "Beer", 0.13f, 0.15f, 0.1f) { Group = Decor },
            new Catalog("dartboard", "Dartboard", 0.86f, 0.58f, 0.19f) { Group = Decor, OnWall = true },
            new Catalog("mop_bucket", "Mop bucket", 0.45f, 0.9f, 0.4f) { Group = Decor },
            new Catalog("wet_floor_sign", "Wet floor sign", 0.3f, 0.6f, 0.25f) { Group = Decor },
            new Catalog("shopping_basket", "Shopping basket", 0.45f, 0.25f, 0.3f) { Group = Decor },
            new Catalog("lawn_flamingo", "Plastic flamingo", 0.2f, 1.05f, 0.46f) { Group = Decor, Outdoors = true },

            // Bluffs and decoys (Issue 38). The cutouts look like somebody's there, till you're close or off to one side. The fakes look like the
            // real thing, and are what a burglar sees them as, but they're cardboard, or a safe with a boxing glove in it.
            new Catalog("cutout_owner", "Cutout", 0.62f, 1.8f, 0.35f) { Group = Decoys, _shown = "Cutout: you, with a bat" },
            new Catalog("cutout_cop", "Cutout", 0.62f, 1.85f, 0.35f) { Group = Decoys, _shown = "Cutout: a cop" },
            new Catalog("cutout_big_guy", "Cutout", 0.8f, 1.95f, 0.35f) { Group = Decoys, _shown = "Cutout: a big guy" },
            new Catalog("cutout_dog", "Cutout", 0.8f, 0.7f, 0.3f) { Group = Decoys, _shown = "Cutout: a dog" },
            new Catalog("cardboard_tv", "TV", LootSize.Big, 600, 0.6f, 0.5f, 0.5f) { Group = Decoys, _shown = "Cardboard TV", IsFake = true },
            new Catalog("cardboard_vcr", "VCR", LootSize.Medium, 250, 0.43f, 0.09f, 0.3f) { Group = Decoys, _shown = "Cardboard VCR", IsFake = true },
            new Catalog("cardboard_stereo", "Stereo", LootSize.Big, 500, 0.45f, 0.5f, 0.35f) { Group = Decoys, _shown = "Cardboard stereo", IsFake = true },
            new Catalog("cardboard_painting", "Painting", LootSize.Big, 800, 0.8f, 1.3f, 0.45f) { Group = Decoys, _shown = "Cardboard painting", IsFake = true },
            new Catalog(FakeSafe, "Safe", LootSize.Big, 1000, 0.5f, 0.55f, 0.5f) { Group = Decoys, _shown = "Fake safe: glove and glitter", IsFake = true },
            new Catalog(FakeSafeMousetrap, "Safe", LootSize.Big, 1000, 0.5f, 0.55f, 0.5f) { Group = Decoys, _shown = "Fake safe: glove and mousetrap", IsFake = true, Model = FakeSafe },

            new Catalog(Dogs.Bed, "Dog bed", 0.9f, 0.15f, 0.7f) { Group = Dogs.Group },
            new Catalog(Dogs.House, "Doghouse", 0.9f, 0.9f, 1.1f) { Group = Dogs.Group, Outdoors = true },
            new Catalog(Dogs.Sign, "Beware of Dog sign", 0.5f, 0.9f, 0.06f) { Group = Dogs.Group, Outdoors = true },

            new Catalog(Pets.CatBed, "Cat bed", 0.56f, 0.16f, 0.46f) { Group = Pets.Group, _shown = "Cat bed, with a cat" },
            new Catalog(Pets.CatTree, "Cat tree", 0.6f, 1.42f, 0.5f) { Group = Pets.Group, _shown = "Cat tree, with a cat" },
            new Catalog(Pets.Stand, "Parrot stand", 0.62f, 1.04f, 0.44f) { Group = Pets.Group, _shown = "Parrot on a stand" },
            new Catalog(Pets.Cage, "Bird cage", 0.54f, 1.6f, 0.54f) { Group = Pets.Group, _shown = "Bird in a cage" },
            new Catalog(Pets.Tank, "Snake tank", 0.9f, 0.55f, 0.45f) { Group = Pets.Group, _shown = "Snake in a tank" },
            new Catalog("scratching_post", "Scratching post", 0.4f, 0.65f, 0.4f) { Group = Pets.Group },
            new Catalog("litter_box", "Litter box", 0.5f, 0.15f, 0.4f) { Group = Pets.Group },
            new Catalog("pet_bowl", "Pet bowl", 0.2f, 0.08f, 0.2f) { Group = Pets.Group },
            new Catalog(Pets.Feeder, "Bird feeder", 0.4f, 1.66f, 0.4f) { Group = Pets.Group, Outdoors = true },
            new Catalog("beware_snake_sign", "Beware of Snake sign", 0.5f, 0.9f, 0.06f) { Group = Pets.Group, Outdoors = true },

            // One model for each way to fly a flag, and the rest of the id is the picture on it. (Prints, issues 64 and 66)
            new Catalog("flag_yard_snek", "Snek flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_snek_drawing", "Snek drawing flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_usa", "American flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_pirate", "Pirate flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_checkered", "Checkered flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_peace", "Peace flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_flamingo", "Flamingo flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_pumpkin", "Pumpkin flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_christmas", "Christmas flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_gang_01", "Crowbar and rose flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_gang_02", "Masked raccoon flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_gang_03", "Ski mask skull flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_gang_04", "Snake and key flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_gang_05", "Black cat flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_gang_06", "Flaming hubcap flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_gang_07", "Moth flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_yard_gang_08", "Lock pick crown flag on a pole", 0.32f, 4.1f, 0.32f) { Group = Flags, Outdoors = true },
            new Catalog("flag_wall_snek", "Snek flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_snek_drawing", "Snek drawing flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_usa", "American flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_pirate", "Pirate flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_checkered", "Checkered flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_peace", "Peace flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_flamingo", "Flamingo flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_pumpkin", "Pumpkin flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_christmas", "Christmas flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_gang_01", "Crowbar and rose flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_gang_02", "Masked raccoon flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_gang_03", "Ski mask skull flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_gang_04", "Snake and key flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_gang_05", "Black cat flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_gang_06", "Flaming hubcap flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_gang_07", "Moth flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_wall_gang_08", "Lock pick crown flag by the door", 0.1f, 1f, 1.07f) { Group = Flags, OnWall = true, HangsAt = 2.1f },
            new Catalog("flag_flat_snek", "Snek flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_snek_drawing", "Snek drawing flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_usa", "American flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_pirate", "Pirate flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_checkered", "Checkered flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_peace", "Peace flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_flamingo", "Flamingo flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_pumpkin", "Pumpkin flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_christmas", "Christmas flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_gang_01", "Crowbar and rose flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_gang_02", "Masked raccoon flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_gang_03", "Ski mask skull flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_gang_04", "Snake and key flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_gang_05", "Black cat flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_gang_06", "Flaming hubcap flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_gang_07", "Moth flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog("flag_flat_gang_08", "Lock pick crown flag on a wall", 1.18f, 0.86f, 0.05f) { Group = Flags, OnWall = true },
            new Catalog(Snek, "Snek poster", 1f, 0.8f, 0.02f) { Group = Posters, OnWall = true }, // no step
            new Catalog(PosterStart + "almost_friday", "Almost Friday poster", 0.6f, 0.84f, 0.02f) { Group = Posters, OnWall = true },
            new Catalog(PosterStart + "anywhere_but_here", "Anywhere but Here poster", 0.6f, 0.84f, 0.02f) { Group = Posters, OnWall = true },
            new Catalog(PosterStart + "tripwires", "Tripwires poster", 0.6f, 0.84f, 0.02f) { Group = Posters, OnWall = true },
            new Catalog(PosterStart + "trust", "Trust poster", 0.6f, 0.84f, 0.02f) { Group = Posters, OnWall = true },
            new Catalog(PosterStart + "breakfast_from_beyond", "Breakfast from Beyond poster", 0.6f, 0.84f, 0.02f) { Group = Posters, OnWall = true },
            new Catalog(PosterStart + "mellow_out", "Mellow Out poster", 0.6f, 0.84f, 0.02f) { Group = Posters, OnWall = true },
            new Catalog(PosterStart + "he_owes_me", "He Owes Me Twenty Bucks poster", 0.6f, 0.84f, 0.02f) { Group = Posters, OnWall = true },
            new Catalog(PosterStart + "karate_and_tax_prep", "Karate and Tax Prep poster", 0.6f, 0.84f, 0.02f) { Group = Posters, OnWall = true },
            new Catalog(PosterStart + "wedge", "Wedge poster", 0.6f, 0.84f, 0.02f) { Group = Posters, OnWall = true },
            new Catalog(PosterStart + "my_room", "My Room poster", 0.6f, 0.84f, 0.02f) { Group = Posters, OnWall = true },
            new Catalog(PosterStart + "my_stuff", "Have You Seen My Stuff poster", 0.6f, 0.84f, 0.02f) { Group = Posters, OnWall = true },
            new Catalog(PosterStart + "sweat_it_out", "Sweat It Out poster", 0.6f, 0.84f, 0.02f) { Group = Posters, OnWall = true },

            // Only sold in December, and it's yours for as long as you want it up. The trees switch on and off like a lamp, and anybody can walk off with the presents.
            new Catalog("tree_christmas", "Christmas tree", 1.3f, 2.35f, 1.3f) { Group = Christmas },
            new Catalog("tree_aluminum", "Aluminum tree", 1.25f, 2.1f, 1.25f) { Group = Christmas },
            new Catalog("present_1", "Present", LootSize.Medium, 60, 0.4f, 0.3f, 0.3f) { Group = Christmas, _shown = "Present 1" },
            new Catalog("present_2", "Present", LootSize.Medium, 75, 0.28f, 0.38f, 0.28f) { Group = Christmas, _shown = "Present 2" },
            new Catalog("present_3", "Present", LootSize.Medium, 90, 0.6f, 0.2f, 0.4f) { Group = Christmas, _shown = "Present 3" },
            new Catalog("present_4", "Present", LootSize.Small, 120, 0.2f, 0.28f, 0.2f) { Group = Christmas, _shown = "Present 4" },
            new Catalog("present_5", "Present", LootSize.Medium, 100, 0.9f, 0.22f, 0.2f) { Group = Christmas, _shown = "Present 5" },
            new Catalog("nutcracker", "Nutcracker", LootSize.Medium, 45, 0.26f, 0.66f, 0.16f) { Group = Christmas },
            new Catalog("milk_and_cookies", "Milk and cookies", LootSize.Small, 5, 0.34f, 0.12f, 0.26f) { Group = Christmas },
            new Catalog("stocking_red", "Red stocking", 0.25f, 0.44f, 0.06f) { Group = Christmas, OnWall = true },
            new Catalog("stocking_green", "Green stocking", 0.25f, 0.44f, 0.06f) { Group = Christmas, OnWall = true },
            new Catalog("stocking_coal", "Stocking full of coal", 0.25f, 0.47f, 0.06f) { Group = Christmas, OnWall = true },
            new Catalog("wreath", "Wreath", 0.5f, 0.63f, 0.16f) { Group = Christmas, OnWall = true },
            new Catalog("candy_cane", "Candy cane", 0.34f, 0.9f, 0.08f) { Group = Christmas, Outdoors = true },
            new Catalog("sleigh", "Sleigh", 1.04f, 1.55f, 2.6f) { Group = Christmas, Outdoors = true },
            new Catalog("lawn_nativity", "Nativity scene", 2.84f, 2.7f, 1.75f) { Group = Christmas, Outdoors = true },
            new Catalog("lawn_santa_light_up", "Light-up Santa", 0.92f, 1.49f, 0.68f) { Group = Christmas, Outdoors = true },
            new Catalog("lawn_deer_light_up", "Light-up reindeer", 0.64f, 1.87f, 1.57f) { Group = Christmas, Outdoors = true },
            new Catalog("lawn_sign_peace", "Peace on Earth sign", 1.4f, 1.08f, 0.06f) { Group = Christmas, Outdoors = true },
            new Catalog("lawn_santa_passed_out", "Passed-out Santa", 1.63f, 1.15f, 2.15f) { Group = Christmas, Outdoors = true },
            new Catalog("lawn_snowman_mooning", "Mooning snowman", 0.86f, 0.79f, 1.46f) { Group = Christmas, Outdoors = true },
            new Catalog("lawn_gingerbread_crime", "Gingerbread crime scene", 1.34f, 0.54f, 1.56f) { Group = Christmas, Outdoors = true },
            new Catalog("lawn_sign_naughty", "Naughty and Proud sign", 1.4f, 1.08f, 0.06f) { Group = Christmas, Outdoors = true },
            new Catalog("lawn_sign_santa_owes", "Santa Owes Me sign", 1.4f, 1.08f, 0.06f) { Group = Christmas, Outdoors = true },
            new Catalog(KrampusBasket, "Krampus's basket", 0.64f, 1.2f, 1.2f) { Group = Trophies },
            new Catalog("coal_pile", "Pile of coal", 0.45f, 0.2f, 0.56f) { Group = Christmas, Outdoors = true },

            new Catalog("tv_crt", "TV", LootSize.Big, 600, 0.6f, 0.5f, 0.5f),
            new Catalog(Safe, "Safe", LootSize.Big, 1000, 0.5f, 0.55f, 0.5f),
            new Catalog("painting_large", "Painting", LootSize.Big, 800, 1f, 0.7f, 0.05f, onWall: true),
            new Catalog("painting_small", "Small painting", LootSize.Medium, 350, 0.5f, 0.4f, 0.05f, onWall: true),
            new Catalog("family_photo", "Family photo", LootSize.Medium, 25, 0.5f, 0.4f, 0.05f, onWall: true),
            new Catalog("vcr", "VCR", LootSize.Medium, 250, 0.43f, 0.09f, 0.3f),
            new Catalog("boombox", "Boombox", LootSize.Medium, 300, 0.48f, 0.33f, 0.15f),
            new Catalog("game_console", "Game console", LootSize.Medium, 200, 0.26f, 0.11f, 0.2f),
            new Catalog("jewelry_box", "Jewelry box", LootSize.Small, 400, 0.18f, 0.09f, 0.12f),
            new Catalog("watch", "Watch", LootSize.Small, 150, 0.05f, 0.02f, 0.2f),
            new Catalog("computer_pc", "Computer", LootSize.Big, 900, 0.45f, 0.45f, 0.45f),
            new Catalog("stereo_system", "Stereo", LootSize.Big, 500, 0.45f, 0.5f, 0.35f),
            new Catalog("microwave", "Microwave", LootSize.Big, 150, 0.5f, 0.3f, 0.38f),
            new Catalog("camcorder", "Camcorder", LootSize.Medium, 450, 0.14f, 0.2f, 0.35f),
            new Catalog("guitar", "Guitar", LootSize.Medium, 500, 0.4f, 1f, 0.12f),
            new Catalog("trophy", "Trophy", LootSize.Medium, 50, 0.15f, 0.35f, 0.15f),
            new Catalog("coin_collection", "Coin collection", LootSize.Small, 300, 0.25f, 0.04f, 0.2f),
            new Catalog("silverware", "Silverware", LootSize.Small, 250, 0.3f, 0.08f, 0.2f),
            new Catalog("big_screen_tv", "Big-screen TV", LootSize.Big, 2000, 1.3f, 1.3f, 0.61f),
            new Catalog("arcade_cabinet", "Arcade machine", LootSize.Big, 1800, 0.7f, 1.75f, 0.82f),
            new Catalog("porcelain_cat", "Porcelain cat", LootSize.Medium, 1500, 0.19f, 0.34f, 0.21f),
            new Catalog("fur_coat", "Fur coat", LootSize.Big, 1200, 0.54f, 1.6f, 0.4f),
            new Catalog("wine_rack", "Wine rack", LootSize.Big, 700, 0.6f, 0.6f, 0.3f),
            new Catalog("cell_phone", "Cell phone", LootSize.Small, 600, 0.08f, 0.3f, 0.06f),
            new Catalog("baseball_cards", "Baseball cards", LootSize.Small, 450, 0.3f, 0.04f, 0.2f),
            new Catalog("telescope", "Telescope", LootSize.Big, 400, 0.51f, 1.37f, 0.63f),
            new Catalog("golf_clubs", "Golf clubs", LootSize.Medium, 350, 0.26f, 1.2f, 0.3f),
            new Catalog("accordion", "Accordion", LootSize.Medium, 300, 0.45f, 0.4f, 0.24f),
            new Catalog("tape_collection", "Movie collection", LootSize.Medium, 60, 0.4f, 0.3f, 0.2f),
            new Catalog("gold_bar", "Gold bar", LootSize.Small, 2500, 0.18f, 0.05f, 0.08f),
            new Catalog("money_bag", "Money bag", LootSize.Medium, 1500, 0.27f, 0.36f, 0.28f),
            new Catalog("necklace_box", "Necklace", LootSize.Small, 800, 0.16f, 0.12f, 0.1f),
            new Catalog("pill_bottle", "Pills", LootSize.Small, 120, 0.05f, 0.09f, 0.05f),
            new Catalog("liquor_bottle", "Bottle of whiskey", LootSize.Small, 40, 0.07f, 0.3f, 0.08f),
            new Catalog("giant_teddy", "Giant teddy bear", LootSize.Big, 60, 0.72f, 0.98f, 0.56f),
            new Catalog("flower_bouquet", "Bouquet", LootSize.Small, 30, 0.16f, 0.29f, 0.18f),
            new Catalog("cash_stack", "Cash", LootSize.Small, 100, 0.16f, 0.04f, 0.07f),
            new Catalog("till_cash", "Till money", LootSize.Small, 250, 0.16f, 0.04f, 0.07f) { Model = "cash_stack" },
            new Catalog("food_whole_pizza", "Whole pizza", LootSize.Small, 15, 0.42f, 0.06f, 0.42f), // the pizza place's, to take (Issue 26)
            new Catalog("deposit_bag", "Deposit bag", LootSize.Small, 600, 0.2f, 0.2f, 0.14f),
            new Catalog("cash_register", "Cash register", LootSize.Big, 200, 0.44f, 0.38f, 0.42f),
            new Catalog("cigarette_carton", "Carton of cigarettes", LootSize.Small, 60, 0.26f, 0.06f, 0.1f),
            new Catalog("lottery_tickets", "Roll of lottery tickets", LootSize.Small, 150, 0.1f, 0.1f, 0.21f),
            new Catalog(OfficeSafe, "Office safe", LootSize.Big, 0, 0.6f, 0.8f, 0.7f) { Group = ShopFittings }, // nobody's carrying this one anywhere

            new Catalog("grocery_shelf_double", "Shelves", 2f, 1.6f, 0.91f) { Group = ShopFittings },
            new Catalog("grocery_shelf_wall", "Wall shelves", 2f, 1.6f, 0.45f) { Group = ShopFittings },
            new Catalog("grocery_endcap_sale", "Sale display", 0.92f, 1.5f, 0.5f) { Group = ShopFittings },
            new Catalog("produce_bin", "Produce bin", 1.5f, 0.89f, 0.92f) { Group = ShopFittings },
            new Catalog("freezer_chest", "Freezer", 2f, 0.89f, 0.91f) { Group = ShopFittings },
            new Catalog("cooler_wall", "Drink coolers", 3f, 2.5f, 0.87f) { Group = ShopFittings },
            new Catalog("checkout_counter", "Checkout", 2.7f, 0.9f, 0.91f, 0.9f) { Group = ShopFittings },
            new Catalog("store_counter", "Shop counter", 3.1f, 1.05f, 0.85f, 1.05f) { Group = ShopFittings },
            new Catalog("cigarette_rack", "Cigarette rack", 2.4f, 2.4f, 0.3f) { Group = ShopFittings },
            new Catalog("snack_rack", "Snack rack", 0.8f, 1.6f, 0.5f) { Group = ShopFittings },
            new Catalog("coffee_station", "Coffee machine", 1.2f, 1.4f, 0.6f) { Group = ShopFittings },
            new Catalog("fastfood_counter", "Burger counter", 4.1f, 1.04f, 0.8f, 1.04f) { Group = ShopFittings },
            new Catalog("flat_grill", "Grill", 1.4f, 1.1f, 0.81f) { Group = ShopFittings },
            new Catalog("deep_fryer", "Deep fryer", 0.9f, 1.4f, 0.77f) { Group = ShopFittings },
            new Catalog("soda_fountain", "Soda fountain", 1.2f, 1.6f, 0.6f) { Group = ShopFittings },
            new Catalog("condiment_station", "Condiments", 1.2f, 1.1f, 0.5f) { Group = ShopFittings },
            new Catalog("booth_seat", "Booth", 1.2f, 1.12f, 1.56f) { Group = ShopFittings },
            new Catalog("trash_station", "Trash and trays", 0.8f, 1.22f, 0.64f) { Group = ShopFittings },
            new Catalog("menu_board", "Menu board", 3f, 0.9f, 0.1f) { Group = ShopFittings, OnWall = true },

            // For the other seventeen. The tall counters are as high as the top people put things on: the glass above is for looks.
            new Catalog("bank_teller_counter", "Teller counter", 4.3f, 1.16f, 0.84f, 1.16f) { Group = ShopFittings },
            new Catalog("bank_vault", "Vault door", 2.4f, 3f, 0.78f) { Group = ShopFittings },
            new Catalog("deposit_box_wall", "Deposit boxes", 2f, 2.2f, 0.47f) { Group = ShopFittings },
            new Catalog("atm_machine", "ATM", 0.84f, 1.9f, 0.83f) { Group = ShopFittings },
            new Catalog("velvet_rope_post", "Rope post", 0.32f, 1.03f, 1.16f) { Group = ShopFittings },
            new Catalog("jewelry_case", "Jewelry case", 1.2f, 1f, 0.6f, 1f) { Group = ShopFittings },
            new Catalog("watch_case", "Watch case", 1.6f, 1f, 0.6f, 1f) { Group = ShopFittings },
            new Catalog("ring_tower", "Ring display", 0.5f, 1.7f, 0.5f) { Group = ShopFittings },
            new Catalog("guitar_wall", "Guitar wall", 2.4f, 1.8f, 0.11f) { Group = ShopFittings, OnWall = true },
            new Catalog("pawn_tv_stack", "Stack of TVs", 1.4f, 1f, 0.8f, 1f) { Group = ShopFittings },
            new Catalog("plexi_counter", "Counter behind glass", 2.5f, 1.04f, 0.8f, 1.04f) { Group = ShopFittings },
            new Catalog("liquor_shelf", "Liquor shelves", 2f, 2f, 0.4f) { Group = ShopFittings },
            new Catalog("beer_case_stack", "Beer cases", 0.78f, 0.99f, 0.4f, 1f) { Group = ShopFittings },
            new Catalog("pharmacy_counter", "Pharmacy counter", 3.1f, 1.08f, 0.8f, 1.08f) { Group = ShopFittings },
            new Catalog("pharmacy_shelf", "Pharmacy shelves", 2f, 2f, 0.4f) { Group = ShopFittings },
            new Catalog("coin_scale", "Scale", 0.5f, 1.7f, 0.6f) { Group = ShopFittings },
            new Catalog("video_shelf", "Video shelves", 2f, 2f, 0.4f) { Group = ShopFittings },
            new Catalog("video_return_box", "Return box", 0.64f, 1.06f, 0.54f) { Group = ShopFittings },
            new Catalog("movie_standee", "Movie standee", 1.3f, 2f, 0.1f) { Group = ShopFittings },
            new Catalog("record_bin", "Record bin", 1.6f, 0.9f, 0.7f) { Group = ShopFittings },
            new Catalog("listening_station", "Listening station", 0.8f, 1.47f, 0.62f) { Group = ShopFittings },
            new Catalog("poster_wall", "Posters", 3f, 2f, 0.05f) { Group = ShopFittings, OnWall = true },
            new Catalog("pinball_machine", "Pinball", 0.6f, 1.75f, 1.23f) { Group = ShopFittings },
            new Catalog("skeeball_lane", "Skee-ball", 0.8f, 2f, 3f) { Group = ShopFittings },
            new Catalog("token_machine", "Token machine", 0.5f, 1.6f, 0.5f) { Group = ShopFittings },
            new Catalog("arcade_prize_counter", "Prize counter", 2.4f, 1.04f, 0.65f, 1.04f) { Group = ShopFittings },
            new Catalog("toy_shelf", "Toy shelves", 2f, 2f, 0.4f) { Group = ShopFittings },
            new Catalog("rocking_horse", "Rocking horse", 0.34f, 0.9f, 1.05f) { Group = ShopFittings },
            new Catalog("tv_wall", "TV wall", 3f, 2f, 0.45f) { Group = ShopFittings },
            new Catalog("repair_bench", "Repair bench", 2f, 1.6f, 0.8f, 0.9f) { Group = ShopFittings },
            new Catalog("pizza_oven", "Pizza oven", 1.6f, 1.9f, 0.75f) { Group = ShopFittings },
            new Catalog("pizza_table", "Café table", 0.8f, 0.88f, 0.8f, 0.76f) { Group = ShopFittings },
            new Catalog("pizza_box_stack", "Pizza boxes", 0.46f, 0.35f, 0.46f) { Group = ShopFittings },
            new Catalog("donut_case", "Donut case", 1.6f, 1.3f, 0.6f, 1.3f) { Group = ShopFittings },
            new Catalog("coffee_urns", "Coffee urns", 1.2f, 1.44f, 0.6f) { Group = ShopFittings },
            new Catalog("counter_with_stools", "Counter and stools", 3.1f, 1.04f, 1.03f, 1.04f) { Group = ShopFittings },
            new Catalog("jukebox", "Jukebox", 0.8f, 1.6f, 0.62f) { Group = ShopFittings },
            new Catalog("pie_case", "Pie case", 0.6f, 0.96f, 0.62f, 0.96f) { Group = ShopFittings },
            new Catalog("flower_buckets", "Flower buckets", 1.6f, 1.37f, 0.75f) { Group = ShopFittings },
            new Catalog("flower_cooler", "Flower cooler", 2f, 2.2f, 0.71f) { Group = ShopFittings },
            new Catalog("laundry_washer", "Washer", 0.66f, 0.9f, 0.71f) { Group = ShopFittings },
            new Catalog("laundry_dryer_stack", "Dryers", 0.7f, 1.9f, 0.72f) { Group = ShopFittings },
            new Catalog("laundry_fold_table", "Folding table", 1.8f, 0.96f, 0.8f, 0.84f) { Group = ShopFittings },
            new Catalog("change_machine", "Change machine", 0.5f, 1.6f, 0.5f) { Group = ShopFittings },
            new Catalog("laundry_cart", "Laundry cart", 0.6f, 0.71f, 0.5f) { Group = ShopFittings },
            new Catalog("barber_chair", "Barber chair", 0.64f, 1.45f, 0.85f) { Group = ShopFittings },
            new Catalog("barber_station", "Barber station", 1.24f, 2f, 0.42f, 0.94f) { Group = ShopFittings },
            new Catalog("bulk_nail_bins", "Nail bins", 1.8f, 0.96f, 0.8f) { Group = ShopFittings },
            new Catalog("paint_mixer", "Paint mixer", 0.78f, 1.72f, 0.61f) { Group = ShopFittings },
            new Catalog("lumber_rack", "Lumber rack", 2.5f, 2f, 0.54f) { Group = ShopFittings },
            new Catalog("key_cutting_machine", "Key cutter", 0.8f, 1.8f, 0.6f) { Group = ShopFittings },
        };

        public static Catalog Find(string id) => All.FirstOrDefault(c => c.Id == id);

        /// <summary>Puts one in a house.</summary>
        public void Place(HouseLayout house, Vector3 at, float yaw)
        {
            if (IsLoot)
                house.Loot.Add(new LootDef
                {
                    Id = Id, Name = Name, Model = Model, Size = Size, Value = Value, OnWall = OnWall, Position = at, Yaw = yaw, Box = Box,
                });
            else
                house.Furniture.Add(new FurnitureDef { Id = Id, Name = Name, Model = Model, Position = at, Yaw = yaw, Box = Box });
        }
    }
}
