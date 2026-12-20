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
        public const string Vault = "vault", Safe = "safe", Phone = "phone_wall", Board = "corkboard", OfficeSafe = "office_safe", TapeShelf = "tape_shelf";

        /// <summary>Stand in for a safe's slots when nothing's in them, and when a burglar hasn't seen inside.</summary>
        public const string EmptySlot = "empty", UnknownSlot = "unknown";
        const string Kitchen = "Kitchen and bath", Decor = "Decor";

        /// <summary>What shops are furnished with. Only for somebody building one.</summary>
        public const string ShopFittings = "Shop fittings";

        public readonly string Id, Name;

        /// <summary>The model it uses, which is almost always its own.</summary>
        public string Model { get; private set; }
        public readonly Vector3 Box;
        public readonly bool IsLoot;
        public bool OnWall { get; private set; }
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

        public bool FitsInSafe => IsLoot && Size == LootSize.Small && Box.X <= 0.2f && Box.Y <= 0.2f;

        /// <summary>Worth exactly what it says on it, and nobody's idea of a nice thing.</summary>
        public static bool IsCash(string id) => id == "cash_stack" || id == "till_cash" || id == "deposit_bag";

        public static bool IsSafe(string id) => id == Safe || id == OfficeSafe;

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
            new Catalog(Board, "Cork board", 0.9f, 0.6f, 0.04f) { Group = Decor, OnWall = true },

            new Catalog("lawn_gnome", "Garden gnome", 0.22f, 0.53f, 0.22f) { Group = Decor, Outdoors = true },
            new Catalog("lawn_flamingo", "Plastic flamingo", 0.2f, 1.05f, 0.46f) { Group = Decor, Outdoors = true },

            new Catalog(Dogs.Bed, "Dog bed", 0.9f, 0.15f, 0.7f) { Group = Dogs.Group },
            new Catalog(Dogs.House, "Doghouse", 0.9f, 0.9f, 1.1f) { Group = Dogs.Group, Outdoors = true },
            new Catalog(Dogs.Sign, "Beware of Dog sign", 0.5f, 0.9f, 0.06f) { Group = Dogs.Group, Outdoors = true },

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
            new Catalog("cash_stack", "Cash", LootSize.Small, 100, 0.16f, 0.04f, 0.07f),
            new Catalog("till_cash", "Till money", LootSize.Small, 250, 0.16f, 0.04f, 0.07f) { Model = "cash_stack" },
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
