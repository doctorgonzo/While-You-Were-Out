using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
#pragma warning disable UAL0010, UAL0013 // the list never changes, so there's nothing to clean up
    /// <summary>
    /// What a thing in the house does when somebody uses it. Some of them also have room to hide one small thing in.
    /// Its state is On and Open, and for a TV or a radio, which channel or station it's on.
    /// </summary>
    public sealed class Appliance
    {
        public const int On = 1, Open = 2, Channels = 16, Stations = 13;
        const int ChannelShift = 2;

        public readonly string Id;

        /// <summary>How far off it drowns out footsteps while it's running, in meters.</summary>
        public float Noise { get; private set; }

        /// <summary>Seconds it runs for once it's started, or 0 if it runs until somebody stops it.</summary>
        public float RunsFor { get; private set; }

        public bool Runs { get; private set; } = true;
        public bool Electric { get; private set; }
        public bool IsLamp { get; private set; }
        public bool IsTv { get; private set; }
        public bool IsRadio { get; private set; }

        /// <summary>How many channels or stations it can be turned to. Anything that isn't a TV or a radio only has the one.</summary>
        public int ChannelCount => IsTv ? Channels : IsRadio ? Stations : 1;

        /// <summary>What to call the part things can be hidden in, or null if it has nowhere for them.</summary>
        public string Hides { get; private set; }

        /// <summary>What you'd say to turn it on and off.</summary>
        public string TurnOn { get; private set; }
        public string TurnOff { get; private set; }

        /// <summary>Where something hidden in it is, from its middle: up, and toward the front.</summary>
        public Vector2 Nook { get; private set; }

        /// <summary>It stays how it was left, even with nobody home.</summary>
        public bool Stays => Runs && RunsFor == 0;

        Appliance(string id) => Id = id;

        static readonly Dictionary<string, Appliance> All = new[]
        {
            new Appliance("toilet") { RunsFor = 6, Noise = 4, TurnOn = "Flush", Hides = "toilet tank", Nook = new Vector2(0.8f, -0.22f) },
            new Appliance("bathtub") { Noise = 6, TurnOn = "Turn on the shower", TurnOff = "Turn off the shower" },
            new Appliance("bathroom_sink") { Noise = 3, TurnOn = "Turn on the tap", TurnOff = "Turn off the tap" },
            new Appliance("counter_sink") { Noise = 3, TurnOn = "Turn on the tap", TurnOff = "Turn off the tap" },
            new Appliance("stove") { Noise = 1.5f, Electric = true, TurnOn = "Turn on the stove", TurnOff = "Turn off the stove", Hides = "oven", Nook = new Vector2(0.3f, 0.36f) },
            new Appliance("fridge") { Runs = false, Hides = "fridge", Nook = new Vector2(0.95f, 0.38f) },
            new Appliance("microwave") { RunsFor = 10, Noise = 3, Electric = true, TurnOn = "Run the microwave", TurnOff = "Stop the microwave", Hides = "microwave", Nook = new Vector2(0.07f, 0.24f) },
            new Appliance("cash_register") { Runs = false, Hides = "cash register", Nook = new Vector2(0.07f, -0.3f) }, // it opens toward whoever works there
            new Appliance("floor_lamp") { Electric = true, IsLamp = true, TurnOn = "Turn on the lamp", TurnOff = "Turn off the lamp" },
            new Appliance("tree_christmas") { Electric = true, IsLamp = true, TurnOn = "Turn on the tree", TurnOff = "Turn off the tree" },
            new Appliance("tree_aluminum") { Electric = true, IsLamp = true, TurnOn = "Turn on the tree", TurnOff = "Turn off the tree" },
            new Appliance("tv_crt") { Noise = 5, Electric = true, IsTv = true, TurnOn = "Turn on the TV", TurnOff = "Turn off the TV" },
            new Appliance("big_screen_tv") { Noise = 7, Electric = true, IsTv = true, TurnOn = "Turn on the TV", TurnOff = "Turn off the TV" },
            // Knocked flat, a cutout stays down. (Issue 38)
            new Appliance("cutout_owner") { TurnOn = "Knock it over" },
            new Appliance("cutout_cop") { TurnOn = "Knock it over" },
            new Appliance("cutout_big_guy") { TurnOn = "Knock it over" },
            new Appliance("cutout_dog") { TurnOn = "Knock it over" },
            new Appliance("arcade_cabinet") { Noise = 4, Electric = true, TurnOn = "Turn on the arcade machine", TurnOff = "Turn off the arcade machine" },
            // A boombox runs on batteries, so cutting the power doesn't stop it.
            new Appliance("boombox") { Noise = 5, IsRadio = true, TurnOn = "Turn on the radio", TurnOff = "Turn off the radio" },
            new Appliance("stereo_system") { Noise = 7, Electric = true, IsRadio = true, TurnOn = "Turn on the stereo", TurnOff = "Turn off the stereo" },
        }.ToDictionary(a => a.Id);

        /// <summary>What this kind of thing does, or null if it only sits there.</summary>
        public static bool IsCutout(string id) => id != null && id.StartsWith("cutout_");

        public static Appliance Of(string id) => id != null && All.TryGetValue(id, out var found) ? found : null;

        public static int ChannelOf(int state) => state >> ChannelShift;
        public static int OnChannel(int channel) => On | channel << ChannelShift;

        /// <summary>How it is if nobody has touched it. Lamps and TVs are put in with the power on.</summary>
        public int AtFirst => IsLamp || IsTv ? On : 0;

        /// <summary>Whether something could have been left this way.</summary>
        public bool CanBe(int state) => Stays && (state & Open) == 0 && state >= 0 && ChannelOf(state) < ChannelCount;

        /// <summary>How somebody left it.</summary>
        public static int StateOf(Placed thing) => thing.Left ?? Of(thing.Id)?.AtFirst ?? 0;

        /// <summary>Which one it is, when there's more than one in the house. It only depends on what it is and where.</summary>
        public static string NameOf(Placed thing) => FormattableString.Invariant($"{thing.Id},{thing.Position.X:0.##},{thing.Position.Y:0.##},{thing.Position.Z:0.##}");

        /// <summary>Leaves something on or off. False if there's nothing there by that name, or it can't be left like that.</summary>
        public static bool Leave(HouseLayout house, string name, int state)
        {
            var thing = house.Appliances.FirstOrDefault(a => NameOf(a) == name);
            if (thing == null || !Of(thing.Id).CanBe(state)) return false;
            thing.Left = state;
            return true;
        }
    }

    /// <summary>The fridges, taps and TVs, and what somebody's hidden in them.</summary>
    public sealed partial class BreakIn
    {
        /// <summary>Seconds it takes a burglar to go through one, and how far off it can be heard.</summary>
        public const float SearchTime = 1.5f, SearchNoise = 8;

        /// <summary>How much of somebody's footsteps can be drowned out by what's running right beside them.</summary>
        const float MostCover = 0.85f;

        public List<Placed> Appliances { get; private set; }
        float[] _runsUntil;

        public Appliance KindOf(int appliance) => Appliance.Of(Appliances[appliance].Id);

        /// <summary>Which of the appliances this is, or -1.</summary>
        public int ApplianceOf(Placed thing) => Appliances.IndexOf(thing);

        /// <summary>The appliance that this thing in the house is, or -1.</summary>
        public int ApplianceAt(int entity) => entity <= 0 ? -1 : Entities[entity].Kind switch
        {
            EntityKind.Appliance => Entities[entity].Index,
            EntityKind.Loot => ApplianceOf(House.Loot[Entities[entity].Index]),
            _ => -1,
        };

        /// <summary>The thing with room in it that this is, or null.</summary>
        public Placed BoxAt(int entity)
        {
            if (entity <= 0) return null;
            var info = Entities[entity];
            Placed thing = info.Kind == EntityKind.Loot ? House.Loot[info.Index] : info.Kind == EntityKind.Appliance ? Appliances[info.Index] : null;
            return thing?.Room > 0 ? thing : null;
        }

        /// <summary>Plugged in, and where it's supposed to be.</summary>
        bool IsHookedUp(int appliance)
        {
            if (KindOf(appliance).Electric && !Powered) return false;
            if (!(Appliances[appliance] is LootDef loot)) return true;
            var state = States[Id(EntityKind.Loot, House.Loot.IndexOf(loot))];
            return state.State == LootState.Loose && state.Position == loot.Position;
        }

        public bool IsRunning(int appliance) => (StateOf(EntityKind.Appliance, appliance) & Appliance.On) != 0 && IsHookedUp(appliance);

        /// <summary>Whether what's inside can be seen and got at.</summary>
        public bool IsOpened(Placed box) =>
            box is LootDef { IsSafe: true } safe ? IsCracked(House.Loot.IndexOf(safe)) : ApplianceOf(box) is var i && i >= 0 && (StateOf(EntityKind.Appliance, i) & Appliance.Open) != 0;

        /// <summary>What's still in a safe, or hidden in something. The burglar shouldn't be told until it's been opened.</summary>
        public IEnumerable<int> Contents(Placed box) =>
            Enumerable.Range(0, House.Loot.Count).Where(i => House.Loot[i].Inside == box && StateOf(EntityKind.Loot, i) == LootState.InSafe);

        bool InReachOf(Placed box) => box is LootDef loot ? InReach(EntityKind.Loot, House.Loot.IndexOf(loot)) : ApplianceOf(box) is var i && i >= 0 && InReach(EntityKind.Appliance, i);

        bool Turn(int appliance)
        {
            var kind = KindOf(appliance);
            int state = StateOf(EntityKind.Appliance, appliance);
            bool on = (state & Appliance.On) != 0;
            if (!kind.Runs || !IsHookedUp(appliance) || on && kind.TurnOff == null) return false;
            Set(EntityKind.Appliance, appliance, state ^ Appliance.On);
            _runsUntil[appliance] = Time + kind.RunsFor;
            return true;
        }

        bool OpenOrShut(int appliance)
        {
            if (KindOf(appliance).Hides == null || Appliances[appliance] is LootDef loot && StateOf(EntityKind.Loot, House.Loot.IndexOf(loot)) != LootState.Loose) return false;
            Set(EntityKind.Appliance, appliance, StateOf(EntityKind.Appliance, appliance) ^ Appliance.Open);
            return true;
        }

        public bool CanUse(int appliance) => !Over && !IsStuck && InReach(EntityKind.Appliance, appliance);

        /// <summary>Turns it on or off, or flushes it.</summary>
        public bool TryUse(int appliance)
        {
            if (!CanUse(appliance) || !Turn(appliance)) return false;
            Did?.Invoke($"use {appliance}");
            return true;
        }

        /// <summary>Opens or shuts the part where things can be hidden. Anyone in a hurry makes a racket.</summary>
        public bool TryOpen(int appliance)
        {
            if (!CanUse(appliance) || !MayRob || !OpenOrShut(appliance)) return false;
            if (!Proving) _loud = Math.Max(_loud, SearchNoise);
            Crime(Appliances[appliance].Id == "cash_register" ? 3 : 0);
            Did?.Invoke($"open {appliance}");
            return true;
        }

        /// <summary>The owner picks a channel on a TV, or a station on a radio.</summary>
        public bool TryChangeChannel(int tv, int channel)
        {
            var kind = KindOf(tv);
            if (!Living || Visiting || !CanUse(tv) || !(kind.IsTv || kind.IsRadio) || channel < 0 || channel >= kind.ChannelCount || !IsHookedUp(tv)) return false;
            Set(EntityKind.Appliance, tv, Appliance.OnChannel(channel));
            return true;
        }

        public bool OtherUses(int appliance) => OtherReaches(EntityKind.Appliance, appliance) && Turn(appliance);

        public bool OtherOpens(int appliance)
        {
            if (!OtherReaches(EntityKind.Appliance, appliance) || !OpenOrShut(appliance)) return false;
            _otherLoud = Math.Max(_otherLoud, SearchNoise);
            return true;
        }

        /// <summary>
        /// Radios go in after everything else, since a boombox or a stereo on a tape from before they played was only something to steal.
        /// Everything else on those tapes keeps its number.
        /// </summary>
        void AddAppliances(Action<EntityKind, int, Vector3, float> add, bool radios)
        {
            if (!radios)
            {
                Appliances = House.Appliances.ToList();
                _runsUntil = new float[Appliances.Count];
            }
            for (int i = 0; i < Appliances.Count; i++)
                if (KindOf(i).IsRadio == radios) add(EntityKind.Appliance, i, Appliances[i].Position, Appliances[i].Yaw);
        }

        /// <summary>Microwaves finish, and cisterns fill up.</summary>
        void RunAppliances()
        {
            for (int i = 0; i < Appliances.Count; i++)
            {
                int state = StateOf(EntityKind.Appliance, i);
                if ((state & Appliance.On) != 0 && KindOf(i).RunsFor > 0 && (Time >= _runsUntil[i] || !IsHookedUp(i))) Set(EntityKind.Appliance, i, state & ~Appliance.On);
            }
        }

        /// <summary>How much of what there is to hear is drowned out here, from 0 to nearly 1.</summary>
        float CoverAt(Vector3 at)
        {
            float most = 0;
            for (int i = 0; i < Appliances.Count; i++)
            {
                float noise = KindOf(i).Noise;
                if (noise <= 0 || !IsRunning(i)) continue;
                var off = Appliances[i].Position - at;
                most = Math.Max(most, 1 - new Vector3(off.X, off.Y * 1.6f, off.Z).Length() / noise);
            }
            most *= MostCover;
            float rain = Rain;
            return rain <= 0 ? most : Math.Max(most, rain * (House.IsInside(at) ? Weather.CoverInside : Weather.CoverOutside));
        }

        /// <summary>A shower running beside either of them will do, and so will rain.</summary>
        float Heard(float loud) => loud <= 0 ? 0 : loud * (1 - Math.Max(CoverAt(States[Me.Id].Position), CoverAt(Other.Position)));
    }
}
