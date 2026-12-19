using System;
using System.Collections.Generic;
using System.Linq;

namespace WhileYouWereOut.Rules
{
    /// <summary>Something a burglar can bring along. Each one is good for a single use.</summary>
    public sealed class Tool
    {
        public readonly string Id, Name, Blurb;
        public readonly int Price, Room;

        /// <summary>How the cameras can tell it's in hand.</summary>
        public readonly RobberFlags Flag;

        public Tool(string id, string name, string blurb, int price, int room, RobberFlags flag) =>
            (Id, Name, Blurb, Price, Room, Flag) = (id, name, blurb, price, room, flag);
    }

#pragma warning disable UAL0010, UAL0013 // the list never changes, so there's nothing to clean up
    /// <summary>
    /// The tools there are, and how many fit on a belt. The crowbar isn't one of them: it's free, it doesn't
    /// take up room and there's always another, so nobody's ever too broke to rob a house.
    /// </summary>
    public static class Toolbelt
    {
        public const string Crowbar = "crowbar", Brick = "brick", Saw = "saw";
        public const int Room = 6, MostOwned = 20; // of each, on the bench

        public static readonly Tool[] All =
        {
            new Tool(Brick, "Brick", "Throw it at windows, cameras or plates", 25, 1, RobberFlags.Brick),
            new Tool(Saw, "Saw", "Cuts through one inside wall", 200, 2, RobberFlags.Saw),
        };

        public static Tool Find(string id) => All.FirstOrDefault(t => t.Id == id);

        public static int RoomTaken(Dictionary<string, int> belt) => belt.Sum(t => Find(t.Key).Room * t.Value);

        public static int Count(Dictionary<string, int> tools, string id) => id != null && tools.TryGetValue(id, out int count) ? count : 0;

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
            var parts = All.Where(t => Count(tools, t.Id) > 0).Select(t => tools[t.Id] == 1 ? "a " + t.Name.ToLowerInvariant() : $"{tools[t.Id]} {t.Name.ToLowerInvariant()}s").ToList();
            return parts.Count == 0 ? null : string.Join(" and ", parts);
        }
    }
}
