using System;
using System.Collections.Generic;
using System.Linq;

namespace WhileYouWereOut.Rules
{
    /// <summary>Something a burglar can bring along. Each one is good for a single use.</summary>
    public sealed class Tool
    {
        public readonly string Id, Name, Blurb, One, Many; // "a brick", "bricks"
        public readonly int Price, Room;

        /// <summary>How the cameras can tell it's in hand.</summary>
        public readonly RobberFlags Flag;

        /// <summary>Food or a drink, for the snack pocket rather than the belt. (Issue 26)</summary>
        public readonly bool IsSnack;

        public Tool(string id, string name, string blurb, int price, int room, RobberFlags flag, string one, string many, bool snack = false) =>
            (Id, Name, Blurb, Price, Room, Flag, One, Many, IsSnack) = (id, name, blurb, price, room, flag, one, many, snack);
    }

#pragma warning disable UAL0010, UAL0013 // the list never changes, so there's nothing to clean up
    /// <summary>
    /// The tools there are, and how many fit on a belt. The crowbar isn't one of them: it's free, it doesn't
    /// take up room and there's always another, so nobody's ever too broke to rob a house.
    /// </summary>
    public static class Toolbelt
    {
        public const string Charge = "charge", Crowbar = "crowbar", Brick = "brick", Saw = "saw", Cutters = "wire_cutters", Plank = "plank", Picks = "lock_picks", Doorstop = "doorstop", Mask = "gas_mask", Steak = "drugged_steak", Sledge = "sledgehammer", Torch = "welding_torch", SkiMask = "ski_mask", Can = "spray_can";
        public const int Room = 6, RackRoom = 9, MostOwned = 20; // room on the belt, with a rack in the van to load it from, and the most of each on the bench

        public static readonly Tool[] All =
        {
            new Tool(Brick, "Brick", "Throw it at windows, cameras, sensors or plates", 25, 1, RobberFlags.Brick, "a brick", "bricks"),
            new Tool(Saw, "Saw", "Cuts through one inside wall", 200, 2, RobberFlags.Saw, "a saw", "saws"),
            new Tool(Cutters, "Wire cutters", "One snip. Not on anything that's live", 60, 1, RobberFlags.Cutters, "a pair of wire cutters", "pairs of wire cutters"),
            new Tool(Plank, "Plank", "Crosses a pit. You can pick it up again", 150, 3, RobberFlags.Plank, "a plank", "planks"),
            new Tool(Picks, "Lock picks", "Opens a locked door, quietly", 100, 1, RobberFlags.Picks, "a set of lock picks", "sets of lock picks"),
            new Tool(Doorstop, "Doorstop", "Keeps a slamming door from slamming", 40, 1, RobberFlags.Doorstop, "a doorstop", "doorstops"),
            new Tool(Mask, "Gas mask", "Good for a minute in gas", 250, 2, RobberFlags.Mask, "a gas mask", "gas masks"),
            // Breaking through (docs/plan-unused-models.md). There are no flags left, so each is the saw's plus another: anything watching for a saw
            // notices them too, and InHand tells them apart.
            new Tool(Sledge, "Sledgehammer", "Smashes a door in. Loud", 150, 3, RobberFlags.Saw | RobberFlags.Cutters, "a sledgehammer", "sledgehammers"),
            new Tool(Torch, "Welding torch", "Cuts through one steel wall. Slow and heavy", 600, 4, RobberFlags.Saw | RobberFlags.Picks, "a welding torch", "welding torches"),
            new Tool(Steak, "Drugged steak", "Throw it to a dog, and it'll sleep until you're gone", 75, 1, RobberFlags.Steak, "a drugged steak", "drugged steaks"),
            // Not held, just worn: on the belt, it's on your face. Without one, whoever sees you can find you. (0.8)
            new Tool(SkiMask, "Ski mask", "Keeps your face off their tapes. Wear it or they'll find you", 30, 1, RobberFlags.None, "a ski mask", "ski masks"),
            // Only on the phone, and only good for one wall. (docs/plan-jailbreak.md, step 4)
            new Tool(Charge, "Charge", "Blows the weak wall behind the jail. Once", 500, 2, RobberFlags.None, "a charge", "charges"),
            // The store takes a fifth off, so it's $15 there. (0.8.10)
            new Tool(Can, "Spray paint", "One can, one piece. Any wall you can reach", 19, 1, RobberFlags.Saw | RobberFlags.Doorstop, "a can of spray paint", "cans of spray paint"),
        };

        /// <summary>
        /// Food and drink, which go in the snack pocket and give a short buff when eaten or drunk, or keep a dog busy when thrown. Only shops
        /// sell them, and they take none of the belt's room: the pocket holds four, whatever they are. (Issue 26)
        /// </summary>
        public static readonly Tool[] Snacks =
        {
            Snack("drink_coffee_cup", "Coffee", "Run faster for 30 seconds", 3, "a coffee", "coffees"),
            Snack("drink_soda_can", "Soda", "Run a little faster for 20 seconds", 1, "a can of soda", "cans of soda"),
            Snack("drink_soda_cup", "Fountain soda", "Run a little faster for 25 seconds", 2, "a fountain soda", "fountain sodas"),
            Snack("drink_water_bottle", "Water", "Hold your breath in gas 5 seconds longer, for a minute", 1, "a bottle of water", "bottles of water"),
            Snack("drink_milkshake", "Milkshake", "Walk without a sound for 40 seconds", 4, "a milkshake", "milkshakes"),
            Snack("food_apple", "Apple", "See in the dark for a minute", 1, "an apple", "apples"),
            Snack("food_candy_bar", "Candy bar", "Pick locks and saw quicker for 45 seconds", 1, "a candy bar", "candy bars"),
            Snack("food_chips_bag", "Chips", "Throw them to keep a dog busy for a few seconds", 2, "a bag of chips", "bags of chips"),
            Snack("food_hotdog", "Hot dog", "Throw it to keep a dog busy for a while", 3, "a hot dog", "hot dogs"),
            Snack("food_donut", "Donut", "The police take 10 seconds longer to come, this job", 2, "a donut", "donuts"),
            Snack("food_burger", "Burger", "Carry things faster for 45 seconds", 5, "a burger", "burgers"),
            Snack("food_burger_wrapped", "Wrapped burger", "Carry things faster for 45 seconds", 4, "a wrapped burger", "wrapped burgers"),
            Snack("food_fries", "Fries", "Get your breath back quicker after gas, for a minute", 3, "some fries", "fries"),
            Snack("food_pizza_slice", "Pizza slice", "Patrols have to be closer to spot you, for a minute", 3, "a slice of pizza", "slices of pizza"),
            Snack("food_pie_slice", "Pie", "Get up quicker when you're knocked down, for a minute", 3, "a slice of pie", "slices of pie"),
            Snack("food_tray_meal", "Tray meal", "A little faster on your feet and with tools, for 20 seconds", 6, "a tray meal", "tray meals"),
        };

        static Tool Snack(string id, string name, string blurb, int price, string one, string many) => new Tool(id, name, blurb, price, 0, RobberFlags.None, one, many, true);

        /// <summary>Snacks in the pocket at once, of whatever kinds.</summary>
        public const int Pocket = 4;

        /// <summary>Tools, then snacks.</summary>
        public static readonly Tool[] Every = All.Concat(Snacks).ToArray();

        public static Tool Find(string id)
        {
            foreach (var tool in Every)
                if (tool.Id == id) return tool;
            return null;
        }

        public static int SnacksIn(Dictionary<string, int> belt) => Snacks.Sum(s => Count(belt, s.Id));

        /// <summary>
        /// What a shop sells over the counter, onto your bench: the hardware store has the tools, and a steak's in any grocery or gas station
        /// (Issues 27 and 28). Anywhere with food has its own. (Issue 26)
        /// </summary>
        public static IEnumerable<Tool> SoldAt(Business shop)
        {
            var tools = shop?.Id switch
            {
                "hardware" => All.Where(t => t.Id is not (Steak or Charge)),
                "grocery" or "gas" => All.Where(t => t.Id == Steak),
                _ => Enumerable.Empty<Tool>(),
            };
            string[] food = shop?.Id switch
            {
                "grocery" => new[] { "drink_soda_can", "drink_water_bottle", "food_apple", "food_candy_bar", "food_chips_bag" },
                "gas" => new[] { "drink_coffee_cup", "drink_soda_can", "drink_water_bottle", "food_candy_bar", "food_chips_bag", "food_hotdog", "food_burger_wrapped" },
                "pizza" => new[] { "food_pizza_slice", "drink_soda_cup", "drink_soda_can" },
                "donut" => new[] { "food_donut", "drink_coffee_cup" },
                "diner" => new[] { "food_burger", "food_fries", "food_pie_slice", "drink_milkshake", "food_tray_meal", "drink_coffee_cup", "drink_soda_cup" },
                "buzzys" => new[] { "food_burger", "food_burger_wrapped", "food_fries", "drink_milkshake", "drink_soda_cup" },
                _ => new string[0],
            };
            return tools.Concat(food.Select(Find));
        }

        /// <summary>A fifth off what he wants on the phone, for walking in and paying at the counter. Food's only ever sold over one.</summary>
        public static int StorePrice(Tool tool) => tool.IsSnack ? tool.Price : tool.Price * 4 / 5;

        public static int RoomTaken(Dictionary<string, int> belt) => belt.Sum(t => Find(t.Key).Room * t.Value);

        /// <summary>Whether there's room for one more of these.</summary>
        public static bool Fits(Dictionary<string, int> belt, Tool tool, int room = Room) => tool.IsSnack ? SnacksIn(belt) < Pocket : RoomTaken(belt) + tool.Room <= room;

        public static int Count(Dictionary<string, int> tools, string id) => id != null && tools.TryGetValue(id, out int count) ? count : 0;

        // What's on a belt also fits in a burglar's state, after the flags, so that anyone who sees them sees it too.
        const int WornShift = 15, MostWorn = 3, Wearable = 7; // two bits for each kind of tool. Nobody hangs a steak on their belt, and there's no room left for it

        public static readonly int WornMask = ((1 << Wearable * 2) - 1) << WornShift;

        /// <summary>What anyone looking could see on them: up to three of each.</summary>
        public static int Worn(Dictionary<string, int> tools)
        {
            int worn = 0;
            for (int i = 0; i < Wearable; i++) worn |= Math.Min(MostWorn, Count(tools, All[i].Id)) << WornShift + i * 2;
            return worn;
        }

        /// <summary>Nobody's got a good reason to walk around holding one of these, so the police don't wait to see what it's for. (docs/plan-cops.md)</summary>
        public static bool IsBurglars(string id) => id is Saw or Cutters or Picks or Sledge or Torch or Charge;

        /// <summary>The tool these flags say is in hand: the one whose flags are all there, and the most of them. Null for the crowbar.</summary>
        public static Tool InHand(RobberFlags flags)
        {
            Tool best = null;
            int most = 0;
            foreach (var tool in All)
            {
                if (tool.Flag == RobberFlags.None || (flags & tool.Flag) != tool.Flag) continue;
                int bits = 0;
                for (uint f = (uint)tool.Flag; f != 0; f &= f - 1) bits++;
                if (bits > most) (best, most) = (tool, bits);
            }
            return best;
        }

        public static int CountWorn(int state, int tool) => tool >= Wearable ? 0 : state >> WornShift + tool * 2 & MostWorn;

        public static void Add(Dictionary<string, int> tools, string id, int more)
        {
            int now = Math.Max(0, Count(tools, id) + more);
            if (now == 0) tools.Remove(id);
            else tools[id] = now;
        }

        /// <summary>As "brick 3,saw 1".</summary>
        public static string Write(Dictionary<string, int> tools) => string.Join(",", Every.Where(t => Count(tools, t.Id) > 0).Select(t => t.Id + " " + tools[t.Id]));

        public static void Read(string text, Dictionary<string, int> tools)
        {
            tools.Clear();
            foreach (string entry in (text ?? "").Split(','))
            {
                var words = entry.Split(' ');
                if (words.Length == 2 && Find(words[0]) != null && int.TryParse(words[1], out int count) && count > 0) tools[words[0]] = count;
            }
        }

        /// <summary>As "2 bricks and a saw", or null for nothing.</summary>
        public static string Describe(Dictionary<string, int> tools)
        {
            var parts = Every.Where(t => Count(tools, t.Id) > 0).Select(t => tools[t.Id] == 1 ? t.One : $"{tools[t.Id]} {t.Many}").ToList();
            return parts.Count == 0 ? null : parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }
    }
}
