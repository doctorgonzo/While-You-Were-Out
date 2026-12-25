using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>What it sounds like when something in a house changes.</summary>
    public static class HouseSounds
    {
        /// <summary>A door going in with a sledgehammer.</summary>
        public static string Smash(BreakIn job, int door) => job.House.IsGlassDoor(job.Doors[door]) ? "smash_glass" : "door_smash";

        /// <summary>When somebody does it.</summary>
        public static string ByHand(BreakIn job, EntityInfo info, int before, int now) => info.Kind switch
        {
            EntityKind.Door => now == DoorState.Smashed ? Smash(job, info.Index) : now == DoorState.Open ? "door_open" : before == DoorState.Open ? "door_close" : "lock_open",
            EntityKind.Window => "smash_glass",
            EntityKind.Camera => "smash_camera",
            EntityKind.SafeDoor when Catalog.IsFakeId(job.House.Loot[info.Index].Id) => "fake_safe_glove_punch", // Issue 38
            EntityKind.SafeDoor => "vault_open",
            EntityKind.Appliance when Appliance.IsCutout(job.KindOf(info.Index).Id) => "cutout_fall",
            EntityKind.Wall => "saw_through",
            EntityKind.PhoneLine or EntityKind.AlarmWire => "wire_cut",
            EntityKind.Gear when job.House.Gears[info.Index].LooksLikeBreaker => now == 1 ? "power_off" : "power_on",
            EntityKind.Gear when job.House.Gears[info.Index].ByHand => "switch_flip",
            EntityKind.Loot => now == LootState.Loose ? "thud" : "take",
            _ => null,
        };

        /// <summary>When it goes off by itself.</summary>
        public static string ByItself(BreakIn job, EntityInfo info, int before, int now)
        {
            bool on = (now & FloorState.On) != 0, was = (before & FloorState.On) != 0;
            return info.Kind switch
            {
                EntityKind.Plate when on && !was => "plate_click",
                EntityKind.Tripwire when now == FloorState.On => "tripwire_snap",
                EntityKind.Snare when now == FloorState.On => "snare_snap",
                EntityKind.Trapdoor when on != was => on ? "trapdoor_open" : "trapdoor_close",
                EntityKind.Door when job.Doors[info.Index].Kind == EdgeKind.SlamDoor => now == DoorState.Shut ? "steel_door_slam" : before == DoorState.Shut ? "steel_door_up" : null,
                EntityKind.Hanging when job.House.Hangings[info.Index].Kind == HangingKind.Piano => now == 1 ? "piano_creak" : now == 2 ? "piano_crash" : null,
                EntityKind.Hanging when now == 1 => "cans_swing",
                EntityKind.Gear when job.House.Gears[info.Index].Kind == GearKind.Gas => now == 1 ? "gas_hiss" : null,
                EntityKind.Gear when job.House.Gears[info.Index].Kind == GearKind.Smoke => now == 1 ? "smoke_machine_start" : now == 2 ? "smoke_machine_stop" : null,
                EntityKind.Gear when job.House.Gears[info.Index].Kind == GearKind.Sensor => now == 1 ? "sensor_beep" : null,
                EntityKind.Gear when job.House.Gears[info.Index].Kind == GearKind.Blackout => now == 1 ? "power_off" : "power_on",
                EntityKind.Gear when job.House.Gears[info.Index].IsLight => now != 1 ? "light_off" : job.House.Gears[info.Index].Kind == GearKind.Searchlight ? "searchlight_on" : "light_flood_on",
                _ => null,
            };
        }

        /// <summary>On a tape, where all anybody knows is that it changed.</summary>
        public static string OnTape(BreakIn job, EntityInfo info, EntityState before, EntityState now)
        {
            if (before.State == now.State) return null;
            if (info.Kind == EntityKind.Robber || info.Kind == EntityKind.Other)
            {
                const int fallen = (int)(RobberFlags.Dead | RobberFlags.Down);
                return (now.State & fallen) != 0 && (before.State & fallen) == 0 ? "body_fall" : null;
            }
            if (info.Kind == EntityKind.Dog) return (now.State & (int)RobberFlags.Absent) != 0 ? null : (DogMode)now.State switch { DogMode.Barking => "dog_bark", DogMode.Biting => "dog_bite", DogMode.Eating => "dog_eat", _ => null };
            bool slams = info.Kind == EntityKind.Door && job.Doors[info.Index].Kind == EdgeKind.SlamDoor;
            return ByItself(job, info, before.State, now.State) ?? (slams ? null : ByHand(job, info, before.State, now.State));
        }

        /// <summary>How much somebody would want to see it, from nothing to 10.</summary>
        public static int Worth(string sound) => sound switch
        {
            "body_fall" => 10,
            "dog_bite" => 9,
            "dog_bark" => 6,
            "piano_crash" or "snare_snap" => 9,
            "trapdoor_open" or "steel_door_slam" or "cans_swing" => 7,
            "smash_camera" or "gas_hiss" => 6,
            "tripwire_snap" or "smash_glass" or "vault_open" or "saw_through" => 5,
            "power_off" => 4,
            _ => 0,
        };
    }
}
