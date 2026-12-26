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
                case EntityKind.Hanging: // a piano on the floor stays on the floor (Step 3.4)
                case EntityKind.Trapdoor:
                    return now.State != start.State;
                case EntityKind.Appliance:
                    // If it was stolen, the next one there is another one. (Issue 73)
                    return now.State != start.State && !(job.Appliances[index] is LootDef thing && job.StateOf(EntityKind.Loot, job.House.Loot.IndexOf(thing)) != LootState.Loose);
                case EntityKind.Tripwire:
                    return now.State == FloorState.Spent;
                case EntityKind.Snare:
                    return now.State is FloorState.Spent or FloorState.Cut;
                case EntityKind.PhoneLine:
                case EntityKind.AlarmWire:
                    return now.State == FloorState.Cut;
                case EntityKind.Gear:
                    return job.House.Gears[index].ByHand && now.State != start.State;
                default:
                    return false;
            }
        }

        /// <summary>The kind of thing a leftover is about, from its key, or Other if the key makes no sense.</summary>
        public static EntityKind KindOf(string key) =>
            key.IndexOf(':') is int colon and > 0 && Enum.TryParse(key.Substring(0, colon), out EntityKind kind) ? kind : EntityKind.Other;

        /// <summary>
        /// Broken, rather than just left wrong. A door left open or a lamp left on puts itself right when the owner's home; this
        /// stays until the owner takes a hammer to it, and it's a way in for the next burglar until then.
        /// </summary>
        public static bool IsDamage(string key, EntityState state) => KindOf(key) switch
        {
            EntityKind.Door => state.State == DoorState.Smashed,
            EntityKind.Window or EntityKind.Wall or EntityKind.Camera or EntityKind.SafeDoor or EntityKind.Hanging or EntityKind.Trapdoor or EntityKind.PhoneLine or EntityKind.AlarmWire => true,
            _ => false,
        };

        /// <summary>What it costs in materials to put right.</summary>
        public static int RepairCost(EntityKind kind) => kind switch
        {
            EntityKind.Window => 20,
            EntityKind.Door => 40,
            EntityKind.Wall => 60,
            EntityKind.Camera => 30,
            EntityKind.SafeDoor => 50,
            EntityKind.Hanging => 25,
            EntityKind.Trapdoor => 15,
            EntityKind.PhoneLine => 30,
            EntityKind.AlarmWire => 30,
            _ => 0,
        };

        /// <summary>What you'd be doing, for the prompt: "Fix the window".</summary>
        public static string RepairPrompt(EntityKind kind) => kind switch
        {
            EntityKind.Window => "Fix the window",
            EntityKind.Door => "Fix the door",
            EntityKind.Wall => "Patch the wall",
            EntityKind.Camera => "Put up a new camera",
            EntityKind.SafeDoor => "Fix the safe's lock",
            EntityKind.Hanging => "Hang it back up",
            EntityKind.Trapdoor => "Reset the trapdoor",
            EntityKind.PhoneLine => "Fix the phone line",
            EntityKind.AlarmWire => "Fix the alarm wire",
            _ => "Fix it",
        };

        /// <summary>The same with the key to hold and the price: "Hold to fix the window, $20". A tap does nothing, so it has to say so.</summary>
        public static string HoldPrompt(EntityKind kind)
        {
            string what = RepairPrompt(kind);
            return $"Hold to {char.ToLowerInvariant(what[0])}{what.Substring(1)}, ${RepairCost(kind)}";
        }

        /// <summary>Only the damage, out of everything left.</summary>
        public static Dictionary<string, EntityState> DamageIn(IReadOnlyDictionary<string, EntityState> left) =>
            left.Where(l => IsDamage(l.Key, l.Value)).ToDictionary(l => l.Key, l => l.Value);

        /// <summary>Only what's about something in this house as it was built, so nobody's told about a thing they can't see.</summary>
        public static Dictionary<string, EntityState> In(BreakIn built, IReadOnlyDictionary<string, EntityState> left)
        {
            var known = new HashSet<string>(built.Everything().Select(e => KeyOf(e.kind, built.States[e.id])));
            return left.Where(l => known.Contains(l.Key)).ToDictionary(l => l.Key, l => l.Value);
        }

        /// <summary>For the owner's own game: "key|state" a line, the way the server keeps them.</summary>
        public static string Write(IReadOnlyDictionary<string, EntityState> left) => string.Join("\n", left.Select(l => l.Key + "|" + StateText.Write(l.Value)));

        public static Dictionary<string, EntityState> ReadLines(string text)
        {
            var left = new Dictionary<string, EntityState>();
            foreach (var line in (text ?? "").Split('\n'))
            {
                var parts = line.Split('|');
                if (parts.Length == 2) try { left[parts[0]] = StateText.Read(parts[1].Split(' '), 0); } catch (Exception e) when (e is FormatException || e is IndexOutOfRangeException) { }
            }
            return left;
        }

        /// <summary>
        /// Shows the owner's own house broken the way it's been left, from how each thing was built. Anything that isn't in the list
        /// any more goes back to how it was built: that's been fixed. Returns each broken thing's entity and key.
        /// </summary>
        public static Dictionary<int, string> Show(BreakIn job, EntityState[] built, IReadOnlyDictionary<string, EntityState> damage)
        {
            var broken = new Dictionary<int, string>();
            foreach (var (kind, index, id) in job.Everything())
            {
                if (id >= built.Length) continue;
                string key = KeyOf(kind, built[id]);
                if (damage.TryGetValue(key, out var was))
                {
                    job.States[id] = was;
                    broken[id] = key;
                }
                else if (IsDamage(key, job.States[id]) && job.States[id].State != built[id].State) job.States[id] = built[id];
            }
            return broken;
        }

        /// <summary>Which broken thing the owner's looking at, by its key, or null. A safe's lock is broken, but it's the safe they look at.</summary>
        public static string LookedAt(BreakIn job, IReadOnlyDictionary<int, string> broken, int entity)
        {
            if (entity <= 0) return null;
            if (broken.TryGetValue(entity, out string key)) return key;
            var info = job.Entities[entity];
            return info.Kind == EntityKind.Loot && job.House.Loot[info.Index].IsSafe && broken.TryGetValue(job.Id(EntityKind.SafeDoor, info.Index), out key) ? key : null;
        }

        /// <summary>
        /// Where to look to fix something that leaves only a gap once it's broken: an empty doorway, or the hole in a wall. Null for
        /// anything there's still enough of to look at.
        /// </summary>
        public static (System.Numerics.Vector3 center, System.Numerics.Vector3 size, float yaw)? GapOf(BreakIn job, int entity)
        {
            const float wide = 0.7f, tall = 2.1f, thick = 0.26f; // a doorway, a bit thicker than the wall
            var info = job.Entities[entity];
            switch (info.Kind)
            {
                case EntityKind.Door:
                case EntityKind.Wall:
                    var edge = info.Kind == EntityKind.Door ? job.Doors[info.Index] : job.Walls[info.Index];
                    return (edge.Center + Up(tall / 2), new System.Numerics.Vector3(wide, tall, thick), edge.AlongX ? 0 : 90);
                case EntityKind.Trapdoor:
                    return (job.House.Trapdoors[info.Index].Center, new System.Numerics.Vector3(0.96f, 0.06f, 0.96f), 0);
                case EntityKind.Hanging:
                    var hung = job.House.Hangings[info.Index];
                    return hung.Kind == HangingKind.Piano ? (hung.Tile.Center + Up(Hanging.Wreck.Y / 2), Hanging.Wreck, hung.Yaw)
                        : (hung.Tile.Center + Up(Hanging.Ceiling - Hanging.Rope), new System.Numerics.Vector3(0.6f, 0.4f, 0.3f), hung.Yaw);
                default:
                    return null;
            }
        }

        static System.Numerics.Vector3 Up(float y) => System.Numerics.Vector3.UnitY * y;

        /// <summary>What's different now from how the job started.</summary>
        public static Dictionary<string, EntityState> Take(BreakIn job, EntityState[] start)
        {
            var left = new Dictionary<string, EntityState>();
            foreach (var (kind, index, id) in job.Everything())
                if (id < start.Length && !job.IsMadeSafe(id) && Stays(job, kind, index, start[id], job.States[id])) left[KeyOf(kind, start[id])] = job.States[id];
            return left;
        }

        /// <summary>Whether this is about the thing that's there now. A register that went off in a van with its drawer open has been replaced since. (Issue 73)</summary>
        static bool IsAbout(Placed thing, EntityState was, IReadOnlyDictionary<string, EntityState> left)
        {
            if (!(thing is LootDef)) return true;
            var at = left.TryGetValue(KeyOf(EntityKind.Loot, new EntityState { Position = thing.Position }), out var moved) ? moved.Position : thing.Position;
            return (was.Position - at).Length() < 0.05f;
        }

        /// <summary>Whether somebody's left this safe or register open, before there's a job to ask.</summary>
        public static bool IsLeftOpen(LootDef box, IReadOnlyDictionary<string, EntityState> left) => box.IsSafe
            ? left.ContainsKey(KeyOf(EntityKind.SafeDoor, new EntityState { Position = box.Position + System.Numerics.Vector3.UnitY * 0.25f }))
            : left.TryGetValue(KeyOf(EntityKind.Appliance, new EntityState { Position = box.Position }), out var was) && (was.State & Appliance.Open) != 0 && IsAbout(box, was, left);

        /// <summary>Makes a new job's house the way it was left. Returns the same, to send to the burglar's game.</summary>
        public static string Put(BreakIn job, IReadOnlyDictionary<string, EntityState> left)
        {
            var told = new StringBuilder();
            if (left.Count == 0) return "";
            foreach (var (kind, index, id) in job.Everything().ToList())
            {
                if (!left.TryGetValue(KeyOf(kind, job.States[id]), out var was)) continue;
                if (kind == EntityKind.Appliance && !IsAbout(job.Appliances[index], was, left)) continue;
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
                if (line.StartsWith("piles ")) job.HearPiles(line.Substring(6)); // dead burglars' tools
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
