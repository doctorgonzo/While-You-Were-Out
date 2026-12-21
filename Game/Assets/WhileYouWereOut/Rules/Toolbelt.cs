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

        public Tool(string id, string name, string blurb, int price, int room, RobberFlags flag, string one, string many) =>
            (Id, Name, Blurb, Price, Room, Flag, One, Many) = (id, name, blurb, price, room, flag, one, many);
    }

#pragma warning disable UAL0010, UAL0013 // the list never changes, so there's nothing to clean up
    /// <summary>
    /// The tools there are, and how many fit on a belt. The crowbar isn't one of them: it's free, it doesn't
    /// take up room and there's always another, so nobody's ever too broke to rob a house.
    /// </summary>
    public static class Toolbelt
    {
        public const string Crowbar = "crowbar", Brick = "brick", Saw = "saw", Cutters = "wire_cutters", Plank = "plank", Picks = "lock_picks", Doorstop = "doorstop", Mask = "gas_mask", Steak = "drugged_steak";
        public const int Room = 6, MostOwned = 20; // of each, on the bench

        public static readonly Tool[] All =
        {
            new Tool(Brick, "Brick", "Throw it at windows, cameras, sensors or plates", 25, 1, RobberFlags.Brick, "a brick", "bricks"),
            new Tool(Saw, "Saw", "Cuts through one inside wall", 200, 2, RobberFlags.Saw, "a saw", "saws"),
            new Tool(Cutters, "Wire cutters", "One snip. Not on anything that's live", 60, 1, RobberFlags.Cutters, "a pair of wire cutters", "pairs of wire cutters"),
            new Tool(Plank, "Plank", "Crosses a pit. You can pick it up again", 150, 3, RobberFlags.Plank, "a plank", "planks"),
            new Tool(Picks, "Lock picks", "Opens a locked door, quietly", 100, 1, RobberFlags.Picks, "a set of lock picks", "sets of lock picks"),
            new Tool(Doorstop, "Doorstop", "Keeps a slamming door from slamming", 40, 1, RobberFlags.Doorstop, "a doorstop", "doorstops"),
            new Tool(Mask, "Gas mask", "Good for a minute in gas", 250, 2, RobberFlags.Mask, "a gas mask", "gas masks"),
            new Tool(Steak, "Drugged steak", "Throw it to a dog, and it'll sleep until you're gone", 75, 1, RobberFlags.Steak, "a drugged steak", "drugged steaks"),
        };

        public static Tool Find(string id) => All.FirstOrDefault(t => t.Id == id);

        /// <summary>What a shop sells over the counter, onto your bench: the hardware store has the tools, and a steak's in any grocery or gas station. (Issues 27 and 28)</summary>
        public static IEnumerable<Tool> SoldAt(Business shop) => shop?.Id switch
        {
            "hardware" => All.Where(t => t.Id != Steak),
            "grocery" or "gas" => All.Where(t => t.Id == Steak),
            _ => Enumerable.Empty<Tool>(),
        };

        /// <summary>A fifth off what he wants on the phone, for walking in and paying at the counter.</summary>
        public static int StorePrice(Tool tool) => tool.Price * 4 / 5;

        public static int RoomTaken(Dictionary<string, int> belt) => belt.Sum(t => Find(t.Key).Room * t.Value);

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

        public static int CountWorn(int state, int tool) => tool >= Wearable ? 0 : state >> WornShift + tool * 2 & MostWorn;

        public static void Add(Dictionary<string, int> tools, string id, int more)
        {
            int now = Math.Max(0, Count(tools, id) + more);
            if (now == 0) tools.Remove(id);
            else tools[id] = now;
        }

        /// <summary>As "brick 3,saw 1".</summary>
        public static string Write(Dictionary<string, int> tools) => string.Join(",", All.Where(t => Count(tools, t.Id) > 0).Select(t => t.Id + " " + tools[t.Id]));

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
            var parts = All.Where(t => Count(tools, t.Id) > 0).Select(t => tools[t.Id] == 1 ? t.One : $"{tools[t.Id]} {t.Many}").ToList();
            return parts.Count == 0 ? null : parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }
    }
}
