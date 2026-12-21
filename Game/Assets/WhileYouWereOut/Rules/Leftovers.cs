using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What a break-in left different in a house, for whoever comes in next: doors and windows, cameras, safes, walls, spent
    /// tripwires, switches, appliances and things put down somewhere else. Each thing goes by where it started out, so a house with
    /// something missing from it still finds the rest. (Issue 34, step 2 of docs/plan-shared-world.md)
    /// </summary>
    public static class Leftovers
    {
        public static string KeyOf(EntityKind kind, EntityState start) => FormattableString.Invariant(
            $"{kind}:{start.Position.X:0.0},{start.Position.Y:0.0},{start.Position.Z:0.0}");

        /// <summary>Whether this is something that stays how it's left. Things that time out by themselves don't.</summary>
        static bool Stays(BreakIn job, EntityKind kind, int index, EntityState start, EntityState now)
        {
            switch (kind)
            {
                case EntityKind.Loot:
                    // Put down somewhere else. Anything taken is gone some other way.
                    return start.State == LootState.Loose && now.State == LootState.Loose && (now.Position - start.Position).Length() > 0.05f;
                case EntityKind.Door:
                case EntityKind.Window:
                case EntityKind.Camera:
                case EntityKind.SafeDoor:
                case EntityKind.Wall:
                case EntityKind.Appliance:
                case EntityKind.Hanging: // a piano on the floor stays on the floor (Step 3.4)
                case EntityKind.Trapdoor:
                    return now.State != start.State;
                case EntityKind.Tripwire:
                    return now.State == FloorState.Spent;
                case EntityKind.Gear:
                    return job.House.Gears[index].ByHand && now.State != start.State;
                default:
                    return false;
            }
        }

        /// <summary>What's different now from how the job started.</summary>
        public static Dictionary<string, EntityState> Take(BreakIn job, EntityState[] start)
        {
            var left = new Dictionary<string, EntityState>();
            foreach (var (kind, index, id) in job.Everything())
                if (id < start.Length && Stays(job, kind, index, start[id], job.States[id])) left[KeyOf(kind, start[id])] = job.States[id];
            return left;
        }

        /// <summary>Makes a new job's house the way it was left. Returns the same, to send to the burglar's game.</summary>
        public static string Put(BreakIn job, IReadOnlyDictionary<string, EntityState> left)
        {
            var told = new StringBuilder();
            if (left.Count == 0) return "";
            foreach (var (kind, index, id) in job.Everything().ToList())
            {
                if (!left.TryGetValue(KeyOf(kind, job.States[id]), out var was)) continue;
                job.States[id] = was;
                told.Append((int)kind).Append(' ').Append(index).Append(' ').Append(StateText.Write(was)).Append('\n');
            }
            return told.ToString();
        }

        /// <summary>The burglar's game does the same from what the server said.</summary>
        public static void Read(BreakIn job, string told)
        {
            if (string.IsNullOrEmpty(told)) return;
            foreach (var line in told.Split('\n'))
            {
                var words = line.Split(' ');
                if (words.Length < 8 || !int.TryParse(words[0], out int kind) || !int.TryParse(words[1], out int index)) continue;
                try
                {
                    int id = job.Id((EntityKind)kind, index);
                    if (id > 0 && id < job.States.Length) job.States[id] = StateText.Read(words, 2);
                }
                catch (Exception e) when (e is FormatException || e is KeyNotFoundException || e is IndexOutOfRangeException)
                {
                    // Somebody else's server, or a house that's changed since. It just stays as it was built.
                }
            }
        }
    }
}
