using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>Plays the recorded sounds, or stand-ins made from noise and tones where there are none.</summary>
    [NoAutoStaticsCleanup] // cleared in Reset
    public static class Sounds
    {
        const int Rate = 22050;
        static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>();
        static readonly Dictionary<string, List<AudioClip>> Recorded = new Dictionary<string, List<AudioClip>>();
        static readonly Dictionary<string, AudioClip> Last = new Dictionary<string, AudioClip>();

        // Loops that are playing, so a turn of a slider is heard at once.
        static readonly List<(AudioSource source, string name, bool faded)> Loops = new List<(AudioSource, string, bool)>();
        static float _noises = 1, _surroundings = 1, _shows = 1, _radios = 1;

        /// <summary>How loud a sound is, after the player's had a say.</summary>
        public static float Level(string name) => Loud(name) * Share(name);

        /// <summary>Which slider a sound is under: what's going on around you is one, what's on a screen is another, every radio is the third, and the rest is the fourth.</summary>
        static float Share(string name) => name switch
        {
            "night_outside" or "day_outside" or "dog_far" or "house_inside" or "storage_inside" or "shop_diner_inside" or "shop_store_inside" or "shop_arcade_inside" or "shop_laundry_inside" or "shop_quiet_inside" or "shop_shut_inside" or "rain_outside" or "rain_roof" or "thunder_far" or "flag_flap_loop" or "flag_rope" or "station_inside" or "jail_block_inside" or "jail_hall_inside" or "jail_mess_inside" or "jail_yard_outside" or "cityhall_rotunda_inside" or "cityhall_office_inside" or "cityhall_records_inside" or "transformer_hum" => _surroundings,
            "tv_murmur" or "tv_static" or "arcade_game" or "tape_hiss" or "tape_static" or "music_start" or "music_job" or Stations.TvMusic => _shows,
            "music_radio" or "radio_tune" => _radios,
            _ when IsStation(name) => _radios,
            _ when name.StartsWith("music_") => _shows,
            _ => _noises,
        };

        /// <summary>A radio station, or the music channel on the TV.</summary>
        static bool IsStation(string name) => name switch
        {
            "radio_lite" or "radio_rock" or "radio_smooth" or "radio_power" or "radio_metal" or "radio_ballad" or "radio_retro" or "radio_rap" or "radio_edm" or "radio_alt" or "radio_alt2" or "radio_punk" or "radio_faith" or Stations.TvMusic => true,
            _ => false,
        };

        /// <summary>The sliders moved. Whatever's looping goes up or down with them.</summary>
        public static void Rescale()
        {
            Loops.RemoveAll(l => !l.source);
            var before = Loops.Select(l => Share(l.name)).ToList();
            (_noises, _surroundings, _shows, _radios) = (Settings.Noises, Settings.Surroundings, Settings.Shows, Settings.Radios);
            for (int i = 0; i < Loops.Count; i++)
            {
                var (source, name, faded) = Loops[i];
                if (before[i] > 0) source.volume *= Share(name) / before[i];
                else if (!faded) source.volume = Level(name); // the ones that fade find their own way back
            }
        }

        /// <summary>How loud each sound is. The files all peak at the same level, so the balance is here.</summary>
        static float Loud(string name) => Louds.TryGetValue(name, out float known) ? known : Louds[name] = Mathf.Min(1, HowLoud(name) * SoundMatch.Of(IsVersion(name, name.Substring(0, Mathf.Max(0, name.Length - 3))) ? name.Substring(0, name.Length - 3) : name));
        static readonly Dictionary<string, float> Louds = new Dictionary<string, float>(); // it's asked every frame, and never changes

        static float HowLoud(string name) => (IsVersion(name, name.Substring(0, Mathf.Max(0, name.Length - 3))) ? name.Substring(0, name.Length - 3) : name) switch
        {
            "step_wood" or "step_grass" or "step_path" or "step_wet" or "step_snow" => 0.5f,
            "grass_step_short" or "grass_step_long" => 0.45f,
            "step_stairs" => 0.45f,
            // Animals. The loud ones are recorded a good deal louder than the quiet ones. (0.8.9)
            "groundhog_whistle" or "parrot_wolf_whistle" => 0.12f,
            "parrot_squawk" => 0.22f,
            "crow_caw" or "pigeon_coo" or "parakeet_chirp" or "rat_squeak" => 0.16f,
            "raccoon_chitter" or "squirrel_chatter" or "skunk_stomp" or "skunk_spray" or "toad_croak" or "opossum_hiss" => 0.4f,
            "chicken_cluck" or "chicken_panic" or "bird_startle" or "wings_small" or "wings_big" or "grass_rustle" or "rabbit_thump" => 0.4f,
            "cat_meow" => 0.3f,
            "ball_bounce" or "ball_bounce_grass" or "ball_bounce_snow" or "ball_rim" or "ball_backboard" or "ball_swish" or "ball_catch" or "cone_down" or "cone_stack" => 0.5f,
            "trash_can_kick" or "trash_can_fall" or "trash_dump" => 0.65f,
            "cat_purr" or "snake_slither" => 0.35f,
            "snake_rattle" or "snake_rattle_start" or "snake_strike" => 0.9f,
            _ when name.StartsWith("snake_bitten") => 0.5f,
            _ when name.StartsWith("songbird_") => 0.14f,
            _ when name.StartsWith("parrot_talk_") => 0.4f,
            "step_carry" => 0.4f,
            "day_outside" => 0.22f,
            "music_start" => 0.4f,
            "music_job" => 0.22f,
            "music_radio" => 0.04f,
            "music_street" or "music_casing" or "music_alarm" or "music_home" => 0.2f,
            "music_inside" => 0.12f, // there's a house to hear
            "music_chase" => 0.3f,
            "music_spotted" or "music_sirens_gone" or "music_busted" or "music_dead" or "music_proved" => 0.3f,
            "dog_far" => 0.3f,
            "dog_snore" => 0.3f,
            "dog_pant" or "dog_sniff" or "dog_collar" or "dog_pet" => 0.4f,
            "dog_paws" => 0.35f,
            "steak_land" => 0.5f,
            "dog_bark" or "dog_bark_small" or "dog_bite" => 0.85f,
            "van_start" => 0.5f,
            "van_idle" => 0.28f,
            "van_drive" => 0.34f,
            "van_brake" => 0.35f,
            "car_horn" or "car_sports_horn" or "car_luxury_horn" or "car_pickup_horn" => 0.55f,
            "car_pickup_idle" => 0.28f,
            "car_pickup_drive" => 0.36f,
            "car_sports_idle" => 0.28f,
            "car_sports_drive" => 0.36f,
            "car_luxury_idle" => 0.2f, // you paid for quiet
            "car_luxury_drive" => 0.26f,
            "car_crash" => 0.9f,
            "van_bump" => 0.5f,
            _ when name.StartsWith("gate_") => 0.5f,
            "storage_door_up" or "storage_door_down" => 0.55f,
            "breath_hurry" => 0.3f,
            "build_place" or "build_remove" or "build_wall" or "build_wire" or "proved" or "fence_mumble" or "boss_grumble" or "tool_switch" => 0.5f,
            "phone_dial" or "phone_ringing" or "phone_busy" or "phone_out_of_service" => 0.22f,
            "phone_bell" or "payphone_bell" => 0.8f,
            "phone_book_page" or "dive_whoosh" => 0.45f,
            "dive_roll" => 0.6f,
            _ when name.StartsWith("call_") || name.StartsWith("resident_") || name.StartsWith("clerk_") || name.StartsWith("911_") => !name.StartsWith("call_breathing") ? 0.8f : name.EndsWith("_a") ? 0.65f : 0.5f,
            "cash_register" or "coins" or "flashlight" => 0.42f,
            "typing" or "ui_click" or "ui_back" => 0.35f,
            "ui_denied" => 0.28f,
            "ui_hover" => 0.16f,
            "tv_static" => 0.09f,
            "arcade_game" => 0.1f,
            "plate_click" => 0.6f,
            "electric_hum" => 0.35f,
            "vault_wheel" => 0.6f,
            "panel_beep" => 0.25f,
            "night_outside" => 0.25f,
            "house_inside" or "storage_inside" => 0.2f,
            // A shop with people in it is a little louder than a house. These weren't all recorded as loud as each other.
            "shop_diner_inside" => 0.4f,
            "shop_arcade_inside" => 0.32f,
            "shop_store_inside" or "shop_quiet_inside" => 0.25f,
            "shop_laundry_inside" => 0.2f,
            "shop_shut_inside" => 0.12f,
            "rain_outside" => 0.3f,
            "thunder_far" => 0.35f,
            "rain_roof" => 0.16f,
            "tape_hiss" => 0.06f,
            "tape_static" => 0.2f,
            "siren" => 0.5f,
            "drone_fly" or "drone_up" => 0.45f,
            "steel_door_slam" or "piano_crash" or "struggle" => 1,
            "alarm_called" => 0.4f,
            "sensor_beep" => 0.35f,
            "gasp" => 0.3f,
            "shove" or "grab" or "cough" => 0.55f,
            "cans_swing" or "plank_down" or "plank_up" or "toilet_open" or "toilet_shut" => 0.5f,
            "switch_flip" or "fridge_open" or "cash_register_open" or "cash_register_shut" or "tape_take" or "tape_put_back" or "pen_write" or "someone_outside" => 0.42f,
            "lock_picking" => 0.2f,
            "mask_breathing" => 0.22f, // in both ears, for up to a minute
            "mask_on" => 0.4f,
            "sprinkler" => 0.4f,
            "alarm_beep" or "police_radio" or "kid_laugh" => 0.4f,
            "photo_flip" => 0.35f,
            "shower_running" => 0.4f,
            "tap_running" => 0.25f,
            "microwave_hum" => 0.18f,
            "stove_on" => 0.12f,
            "light_hum_loop" => 0.14f,
            "strobe_loop" or "beacon_motor_loop" => 0.22f,
            "light_flood_on" or "light_off" or "searchlight_on" => 0.5f,
            "tv_murmur" => 0.1f,
            Stations.TvMusic => 0.14f,
            "radio_lite" or "radio_rock" or "radio_smooth" or "radio_power" or "radio_metal" or "radio_ballad" or "radio_retro" or "radio_rap" or "radio_edm" or "radio_alt" or "radio_alt2" or "radio_punk" or "radio_faith" => 1, // all the way up, so there's something worth turning down. At a third of that the van's own engine was louder
            "radio_tune" => 0.3f,
            // Krampus.
            "krampus_bells" => 0.6f,
            "krampus_chains" => 0.35f,
            "krampus_sniff" or "krampus_growl" or "krampus_swipe" => 0.55f,
            "hoof_snow" or "hoof_wood" => 0.5f,
            // Crews at work.
            "shovel_dig" or "dirt_toss" or "valve_turn" or "utility_box_open" or "utility_box_close" or "garbage_bag_grab" or "garbage_bag_toss" => 0.45f,
            "manhole_drag" => 0.55f,
            "meter_beep" => 0.12f,
            "transformer_hum" => 0.15f,
            // The neighbors' chores.
            "hose_spray_loop" => 0.25f,
            "hose_on" or "hose_off" => 0.35f,
            "broom_sweep" => 0.45f,
            _ when name.StartsWith("neighbor_") && name != "neighbor_shout" => name.StartsWith("neighbor_mm") ? 0.3f : 0.55f, // it's none of your business
            // A hand on a door. It's heard all the time, so it isn't loud until there's a shoulder in it.
            "door_handle_turn" or "shop_handle_pull" or "door_handle_back" => 0.35f,
            _ when name.StartsWith("door_handle_") || name.StartsWith("shop_handle_") => name.Contains("_shoulder") ? 0.7f : 0.5f,
            // The jail.
            "jail_block_inside" or "jail_hall_inside" or "jail_mess_inside" or "jail_yard_outside" => 0.14f,
            "jail_door_steel_open" or "jail_door_steel_shut" or "jail_gate_open" or "jail_gate_close" => 0.6f,
            "station_bell" => 0.4f,
            "jail_siren_loop" => 0.3f,
            "laundry_truck_idle" or "laundry_cart_roll_loop" => 0.4f,
            "crawl_move" or "crawl_dirt" or "spoon_scrape" => 0.5f,
            "wall_breach" => 1f, // the loudest thing there is
            "jail_all_cells_open" => 0.8f,
            "sheet_knot" or "sheet_climb" or "uniform_change" or "locker_open" or "locker_shut" => 0.5f,
            "power_off" or "power_on" or "breaker_throw" => 0.6f,
            "inmate_chant" or "inmate_in_for" or "inmate_take_me" => 0.4f,
            "cityhall_rotunda_inside" or "cityhall_office_inside" or "cityhall_records_inside" => 0.14f,
            "step_marble" => 0.5f,
            "station_inside" => 0.12f, // there's somebody to listen for
            "wagon_inside" => 0.3f,
            "officer_step" => 0.9f, // recorded quietly, and it's how you know to stop
            _ when name.StartsWith("desk_") || name.StartsWith("hall_") => 0.6f,
            "radio_click" => 0.5f,
            "toilet_flush" => 0.5f,
            "microwave_ding" => 0.4f,
            "crew_invite" or "left_behind" or "wheel_open" or "wheel_pick" or "ping_off" => 0.3f,
            "crew_join" or "crew_leave" or "job_off" or "flag_rope" => 0.35f,
            "left_behind_tick" => 0.25f, // there's a house to hear
            "wheel_tick" => 0.16f,
            "ping" => 0.4f,
            "card_pin" or "card_unpin" or "map_open" or "map_close" or "flag_flap_loop" => 0.45f,
            "cheer_a" or "cheer_b" or "cheer_c" or "cheer_d" => 0.45f, // as if it slipped out
            _ when name.StartsWith("chat_") => name.StartsWith("chat_shh") ? 0.7f : 0.75f,
            "clap" or "help_up" or "get_up" or "take_the_wheel" or "repair_done" => 0.6f,
            _ => 0.7f,
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            Clips.Clear();
            Recorded.Clear();
            Last.Clear();
            Loops.Clear();
            (_noises, _surroundings, _shows, _radios) = (1, 1, 1, 1);
            AudioListener.pause = false;
            if (Application.isBatchMode) AudioListener.volume = 0; // test runs with no window stay silent
        }

        public static void Play(string name, Vector3 at, float volume = 1)
        {
            if (Clip(name) is AudioClip clip) AudioSource.PlayClipAtPoint(clip, at, volume * Level(name));
        }

        /// <summary>
        /// The same, a little higher or lower and louder or softer each time, so that something heard over and over, like footsteps,
        /// doesn't sound like a machine.
        /// </summary>
        public static void PlayVaried(string name, Vector3 at, float volume = 1, float pitch = 0.06f, float loud = 0.1f)
        {
            if (!(Clip(name) is AudioClip clip)) return;
            var source = new GameObject("Sound " + name).AddComponent<AudioSource>();
            source.transform.position = at;
            source.clip = clip;
            source.spatialBlend = 1;
            source.pitch = 1 + Random.Range(-pitch, pitch);
            source.volume = volume * Level(name) * (1 + Random.Range(-loud, loud));
            source.Play();
            Object.Destroy(source.gameObject, clip.length / source.pitch + 0.1f);
        }

        /// <summary>Plays a sound that isn't anywhere in particular.</summary>
        public static void PlayFlat(string name, float delay = 0)
        {
            if (!(Clip(name) is AudioClip clip)) return;
            var source = new GameObject("Sound " + name).AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = Level(name);
            source.ignoreListenerPause = true; // a click on the pause screen is still heard
            source.PlayDelayed(delay);
            Object.Destroy(source.gameObject, delay + clip.length + 0.1f);
        }

        /// <summary>Nothing much above this many hertz gets through the microphone on a security camera.</summary>
        public const float MuffledAbove = 2400;

        /// <summary>Plays a sound the way a security camera would hear it.</summary>
        public static void PlayMuffled(string name, float volume)
        {
            if (!(Clip(name) is AudioClip clip)) return;
            var source = new GameObject("Sound " + name).AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = Level(name) * volume;
            source.gameObject.AddComponent<AudioLowPassFilter>().cutoffFrequency = MuffledAbove;
            source.Play();
            Object.Destroy(source.gameObject, clip.length + 0.1f);
        }

        /// <summary>What's heard at the worst moments. A sound's read in the first time it plays, and that's no time for a hitch.</summary>
        static readonly string[] Sudden =
        {
            "music_inside", "music_casing", "music_alarm", "music_chase", "music_spotted", "music_sirens_gone", "music_busted", "music_dead",
            "alarm_beep", "alarm_called", "siren", "breath_hurry", "smash_glass", "door_smash", "gasp", "grab", "struggle", "body_fall",
            "dog_bark", "dog_growl", "dog_bite", "police_radio", "officer_step", "handcuffs", "busted", "zap", "pit_fall",
        };

        /// <summary>Reads those in now, one a frame.</summary>
        public static IEnumerator LoadAhead()
        {
            if (Application.isBatchMode) yield break;
            foreach (string name in Sudden)
                foreach (var clip in Versions(name).ToArray())
                {
                    if (clip && clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
                    yield return null;
                }
        }

        /// <summary>A sound itself, and how loud it's meant to be before the player's had a say.</summary>
        public static (AudioClip clip, float loud) Take(string name) => (Clip(name), Loud(name));

        /// <summary>A loop heard the same everywhere, silent until its volume is turned up.</summary>
        public static AudioSource FlatLoop(string name, Transform parent)
        {
            var source = Loop(name, parent, Vector3.zero);
            Loops[Loops.Count - 1] = (source, name, true);
            source.spatialBlend = 0;
            source.volume = 0;
            source.Play();
            return source;
        }

        /// <summary>A loop for the score: heard the same everywhere, silent, and not started, so that they can all start together.</summary>
        public static AudioSource ScoreLoop(string name, Transform parent)
        {
            var source = Loop(name, parent, Vector3.zero);
            Loops[Loops.Count - 1] = (source, name, true);
            source.spatialBlend = 0;
            source.volume = 0;
            source.ignoreListenerPause = false;
            return source;
        }

        /// <summary>Moves a loop's volume toward on or off.</summary>
        public static void Fade(AudioSource loop, string name, bool on, float dt, float seconds = 0.6f) =>
            loop.volume = Mathf.MoveTowards(loop.volume, on ? Level(name) : 0, Level(name) * dt / seconds);

        /// <summary>The same, toward part of the way on.</summary>
        public static void Fade(AudioSource loop, string name, float part, float dt, float seconds) =>
            loop.volume = Mathf.MoveTowards(loop.volume, Level(name) * part, Level(name) * dt / seconds);

        public static AudioSource Loop(string name, Transform parent, Vector3 at)
        {
            var source = new GameObject("Loop " + name).AddComponent<AudioSource>();
            source.transform.SetParent(parent, false);
            source.transform.localPosition = at;
            source.playOnAwake = false;
            source.clip = Clip(name);
            source.loop = true;
            source.spatialBlend = 1;
            source.minDistance = 0.8f;
            source.maxDistance = 9;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.volume = Level(name);
            Loops.RemoveAll(l => !l.source);
            Loops.Add((source, name, false));
            return source;
        }

        /// <summary>One of the recorded versions, never the same one twice running. Null if there's nothing to play.</summary>
        /// <summary>How long a sound runs, in seconds, or 0 if there isn't one.</summary>
        public static float Length(string name) => Clip(name) is AudioClip clip ? clip.length : 0;

        /// <summary>Whether there's a recording of it, and not only something standing in for one.</summary>
        public static bool IsRecorded(string name) => Versions(name).Count > 0;

        static List<AudioClip> Versions(string name)
        {
            if (!Recorded.TryGetValue(name, out var versions))
            {
                var set = Resources.Load<SoundSet>("Prototype/Sounds");
                versions = set ? set.All.FindAll(c => c && (c.name == name || !IsStation(name) && IsVersion(c.name, name))) : new List<AudioClip>();
                // A station's numbered ones are its songs, and it's the whole hour that everybody hears the same bit of.
                if (versions.Count == 0 && set && name.StartsWith("rain_")) versions = set.All.FindAll(c => c && c.name == "shower_running"); // which is rain on a window, as it happens
                if (versions.Count == 0 && set && name.StartsWith("dog_bark")) versions = set.All.FindAll(c => c && IsVersion(c.name, "dog_far")); // far away, for now
                if (versions.Count == 0 && set && name == "step_wet") versions = set.All.FindAll(c => c && IsVersion(c.name, "step_path"));
                Recorded[name] = versions;
            }
            return versions;
        }

        static AudioClip Clip(string name)
        {
            var versions = Versions(name);
            if (versions.Count == 0) return StandIn(name);
            Last.TryGetValue(name, out var last);
            int pick = Random.Range(0, versions.Count);
            if (versions.Count > 1 && versions[pick] == last) pick = (pick + 1) % versions.Count;
            return Last[name] = versions[pick];
        }

        static bool IsVersion(string file, string name) =>
            file.Length == name.Length + 3 && file.StartsWith(name + "_") && char.IsDigit(file[file.Length - 1]);

        static AudioClip StandIn(string name)
        {
            if (Clips.TryGetValue(name, out var clip) && clip) return clip;
            return Clips[name] = name switch
            {
                "struggle" => Make(name, 2, noise: 0.25f, tone: 0, fade: 0, smooth: 0.8f),
                "grab" or "shove" => Make(name, 0.2f, noise: 0.5f, tone: 0, fade: 14, smooth: 0.8f),
                "body_fall" or "spill" => Make(name, 0.35f, noise: 0.7f, tone: 70, fade: 14, smooth: 0.93f),
                "siren" => Wail(name, 4),
                "car_horn" => Horn(name, 0.55f),
                "car_crash" => Make(name, 0.7f, noise: 1.2f, tone: 65, fade: 7, smooth: 0.45f),
                "steak_land" => Make(name, 0.18f, noise: 0.6f, tone: 80, fade: 22, smooth: 0.88f),
                "dog_paws" => Make(name, 0.05f, noise: 0.5f, tone: 420, fade: 60, smooth: 0.6f),
                "dog_bite" => Make(name, 0.3f, noise: 0.7f, tone: 110, fade: 10, smooth: 0.8f),
                // Not in git, so a fresh copy of the project still needs something to hear.
                "dog_growl" => Make(name, 1, noise: 0.45f, tone: 85, fade: 0, smooth: 0.92f),
                "dog_whine" or "dog_happy" => Make(name, 0.6f, noise: 0.05f, tone: 950, fade: 4, smooth: 0.3f),
                "dog_pant" or "dog_sniff" => Make(name, 0.5f, noise: 0.6f, tone: 0, fade: 2, smooth: 0.5f),
                "dog_snore" => Make(name, 2, noise: 0.35f, tone: 60, fade: 0, smooth: 0.95f),
                "dog_eat" or "dog_pet" => Make(name, 0.4f, noise: 0.5f, tone: 0, fade: 6, smooth: 0.7f),
                "dog_collar" => Make(name, 0.2f, noise: 0.3f, tone: 2600, fade: 20, smooth: 0.2f),
                _ when name.StartsWith("dog_") => Make(name, 0.25f, noise: 0.6f, tone: name.Contains("small") || name.Contains("terrier") ? 620 : 340, fade: 14, smooth: 0.6f), // a bark
                "arcade_game" => Bleeps(name, 8),
                "van_start" => Make(name, 1, noise: 0.6f, tone: 55, fade: 2, smooth: 0.9f),
                "van_idle" or "van_drive" or "wagon_inside" => Make(name, 1, noise: 0.3f, tone: name == "van_idle" ? 45 : 70, fade: 0, smooth: 0.9f),
                "van_bump" or "build_place" or "build_wall" or "build_remove" => Make(name, 0.2f, noise: 0.7f, tone: 90, fade: 20, smooth: 0.9f),
                "step_stairs" or "step_carry" or "officer_step" or "hoof_wood" or "hoof_snow" => Make(name, 0.12f, noise: 0.5f, tone: 75, fade: 34, smooth: 0.92f),
                "ui_click" or "ui_back" or "typing" or "flashlight" or "build_wire" => Make(name, 0.05f, noise: 0.5f, tone: name == "ui_back" ? 500 : 900, fade: 70, smooth: 0.3f),
                "ui_denied" => Make(name, 0.2f, noise: 0.1f, tone: 160, fade: 10, smooth: 0.4f),
                "shower_running" => Make(name, 4, noise: 0.8f, tone: 0, fade: 0, smooth: 0.25f),
                "tap_running" => Make(name, 3, noise: 0.6f, tone: 0, fade: 0, smooth: 0.5f),
                "toilet_flush" => Make(name, 5, noise: 1, tone: 0, fade: 0.6f, smooth: 0.8f),
                "microwave_hum" => Make(name, 1, noise: 0.1f, tone: 120, fade: 0, smooth: 0.8f),
                "stove_on" => Make(name, 1, noise: 0.3f, tone: 60, fade: 0, smooth: 0.9f),
                "tv_murmur" => Mumble(name, 8),
                "microwave_ding" => Make(name, 1.2f, noise: 0, tone: 2100, fade: 4, smooth: 0.2f),
                "vcr_insert" => Make(name, 0.6f, noise: 0.5f, tone: 70, fade: 5, smooth: 0.8f),
                "tape_take" or "tape_put_back" => Make(name, 0.18f, noise: 0.5f, tone: 240, fade: 18, smooth: 0.6f),
                "pen_write" => Make(name, 0.3f, noise: 0.4f, tone: 0, fade: 8, smooth: 0.2f),
                "tap_turn" => Make(name, 0.2f, noise: 0.3f, tone: 880, fade: 16, smooth: 0.3f),
                "cash_register_open" or "cash_register_shut" => Make(name, 0.3f, noise: 0.25f, tone: 1400, fade: 12, smooth: 0.3f),
                "fridge_open" or "fridge_shut" or "microwave_open" or "microwave_shut" => Make(name, 0.25f, noise: 0.6f, tone: 110, fade: 14, smooth: 0.85f),
                "stove_open" or "stove_shut" => Make(name, 0.6f, noise: 0.5f, tone: 310, fade: 8, smooth: 0.6f),
                "toilet_open" or "toilet_shut" => Make(name, 0.5f, noise: 0.4f, tone: 700, fade: 10, smooth: 0.4f),
                "sprinkler" => Make(name, 0.3f, noise: 0.8f, tone: 0, fade: 9, smooth: 0.1f),
                "blinds_shut" or "blinds_open" => Make(name, 0.4f, noise: 0.7f, tone: 0, fade: 7, smooth: 0.3f),
                "someone_outside" => Make(name, 0.4f, noise: 0, tone: 780, fade: 8, smooth: 0.2f),
                "drone_soaked" => Make(name, 0.7f, noise: 0.8f, tone: 140, fade: 5, smooth: 0.2f),
                "lens_wet" => Make(name, 0.25f, noise: 0.7f, tone: 0, fade: 14, smooth: 0.6f),
                "drone_fly" => Make(name, 1, noise: 0.25f, tone: 190, fade: 0, smooth: 0.6f),
                "drone_up" => Make(name, 0.5f, noise: 0.5f, tone: 240, fade: 4, smooth: 0.5f),
                "alarm_beep" => Make(name, 0.16f, noise: 0, tone: 1850, fade: 6, smooth: 0.2f),
                "station_bell" => Make(name, 1, noise: 0.05f, tone: 1250, fade: 0, smooth: 0.2f),
                "alarm_called" => Make(name, 1.2f, noise: 0, tone: 1500, fade: 1.5f, smooth: 0.2f),
                "police_radio" => Make(name, 0.7f, noise: 0.7f, tone: 1100, fade: 3, smooth: 0.35f),
                "busted" => Make(name, 0.5f, noise: 0.5f, tone: 700, fade: 11, smooth: 0.3f),
                "camera_shutter" or "photo_flip" => Make(name, 0.13f, noise: 0.8f, tone: 0, fade: 30, smooth: 0.4f),
                "step_wood" or "step_grass" or "step_path" or "window_climb" => Make(name, 0.12f, noise: 0.5f, tone: 85, fade: 38, smooth: 0.92f),
                "land" => Make(name, 0.25f, noise: 0.9f, tone: 60, fade: 18, smooth: 0.9f),
                "thud" or "pit_fall" or "storage_drop" or "brick_hit" or "saw_through" or "piano_crash" or "can_hit" or "cough" or "gassed" or "plank_down" or "plank_up" or "trapdoor_open" => Make(name, 0.35f, noise: 0.7f, tone: 70, fade: 14, smooth: 0.93f),
                "take" => Make(name, 0.16f, noise: 0.15f, tone: 620, fade: 24, smooth: 0.5f),
                "door_open" or "door_close" or "van_door" or "vault_open" or "storage_door_up" or "storage_door_down" or "steel_door_up" or "piano_creak" or "cans_swing" or "trapdoor_close" or "lock_open" => Make(name, 0.45f, noise: 0.35f, tone: 130, fade: 9, smooth: 0.85f),
                "swing" or "brick_throw" => Make(name, 0.2f, noise: 0.35f, tone: 0, fade: 14, smooth: 0.8f),
                "clank" or "steel_door_slam" or "cell_gate_open" or "cell_gate_close" or "doorstop_in" or "snare_snap" or "snare_struggle" or "snare_pry_open" => Make(name, 0.3f, noise: 0.25f, tone: 940, fade: 16, smooth: 0.3f),
                "smash_glass" or "smash_camera" => Make(name, 0.8f, noise: 1, tone: 2300, fade: 6, smooth: 0.05f),
                "plate_click" or "sensor_beep" or "light_flood_on" or "light_off" or "searchlight_on" or "switch_flip" or "tripwire_snap" or "wire_cut" or "power_off" or "power_on" or "phone_pickup" or "phone_hangup" => Make(name, 0.09f, noise: 0.4f, tone: 1300, fade: 45, smooth: 0.2f),
                "zap" => Make(name, 0.9f, noise: 0.9f, tone: 110, fade: 3, smooth: 0.1f),
                "tool_switch" or "mask_on" => Make(name, 0.14f, noise: 0.6f, tone: 0, fade: 26, smooth: 0.75f),
                "saw_cutting" or "lock_picking" => Make(name, 0.45f, noise: 0.8f, tone: 0, fade: 5, smooth: 0.35f),
                "gas_hiss" => Make(name, 3, noise: 0.5f, tone: 0, fade: 1, smooth: 0.1f),
                "mask_breathing" => Make(name, 2.4f, noise: 0.5f, tone: 0, fade: 1.6f, smooth: 0.8f),
                "music_start" or "music_job" or "music_radio" => Tunes.Make(name),
                "radio_lite" or "radio_rock" or "radio_smooth" or "radio_power" or "radio_metal" or "radio_ballad" or "radio_retro" or "radio_rap" or "radio_edm" or "radio_alt" or "radio_alt2" or "radio_punk" or "radio_faith" or Stations.TvMusic => Tunes.Make(name),
                _ when name.StartsWith("music_") => Tunes.Mood(name),
                "radio_tune" => Make(name, 0.7f, noise: 0.8f, tone: 900, fade: 3, smooth: 0.15f),
                "radio_click" => Make(name, 0.08f, noise: 0.4f, tone: 1600, fade: 50, smooth: 0.2f),
                "light_hum_loop" or "beacon_motor_loop" or "strobe_loop" => Make(name, 1, noise: 0.06f, tone: 100, fade: 0, smooth: 0.3f),
                "electric_hum" => Make(name, 1, noise: 0.06f, tone: 120, fade: 0, smooth: 0.2f),

                // The rest that are recorded but not in git, so nothing's silent in a fresh copy. Loops have no fade.
                "day_outside" => Make(name, 4, noise: 0.12f, tone: 0, fade: 0, smooth: 0.97f),
                "night_outside" => Make(name, 4, noise: 0.08f, tone: 0, fade: 0, smooth: 0.85f),
                _ when name is "house_inside" or "storage_inside" || name.StartsWith("shop_") => Make(name, 4, noise: 0.06f, tone: 50, fade: 0, smooth: 0.97f),
                "rain_outside" or "rain_roof" => Make(name, 4, noise: 0.6f, tone: 0, fade: 0, smooth: name == "rain_roof" ? 0.6f : 0.3f),
                "thunder_far" => Make(name, 3, noise: 1, tone: 40, fade: 1.2f, smooth: 0.97f),
                "breath_hurry" => Make(name, 1.5f, noise: 0.4f, tone: 0, fade: 0, smooth: 0.85f),
                "tape_hiss" => Make(name, 3, noise: 0.25f, tone: 0, fade: 0, smooth: 0.1f),
                "tape_static" or "tv_static" => Make(name, 2, noise: 0.7f, tone: 0, fade: 0, smooth: 0.05f),
                _ when name.StartsWith("gate_") => Make(name, 0.5f, noise: 0.35f, tone: 160, fade: 8, smooth: 0.8f),
                "tape_start" or "tape_stop" => Make(name, 0.4f, noise: 0.5f, tone: 90, fade: 8, smooth: 0.8f),
                "vault_wheel" => Make(name, 0.8f, noise: 0.4f, tone: 180, fade: 3, smooth: 0.7f),
                "van_brake" => Make(name, 0.6f, noise: 0.5f, tone: 0, fade: 5, smooth: 0.2f),
                "van_drive_off" => Make(name, 1.5f, noise: 0.5f, tone: 60, fade: 1.5f, smooth: 0.9f),
                "step_snow" => Make(name, 0.2f, noise: 0.6f, tone: 0, fade: 17, smooth: 0.45f), // a crunch
                "step_wet" => Make(name, 0.12f, noise: 0.5f, tone: 0, fade: 34, smooth: 0.7f),
                "handcuffs" => Make(name, 0.3f, noise: 0.3f, tone: 1800, fade: 18, smooth: 0.2f),
                "coins" => Make(name, 0.4f, noise: 0.5f, tone: 3000, fade: 10, smooth: 0.1f),
                "cash_register" => Make(name, 0.6f, noise: 0.25f, tone: 1500, fade: 5, smooth: 0.3f),
                "panel_beep" => Make(name, 0.08f, noise: 0, tone: 2400, fade: 30, smooth: 0.2f),
                "crew_invite" or "crew_join" or "ping" => Make(name, 0.4f, noise: 0, tone: 1050, fade: 8, smooth: 0.2f),
                "crew_leave" or "ping_off" or "left_behind" or "job_off" => Make(name, 0.5f, noise: 0, tone: 330, fade: 7, smooth: 0.3f),
                "wheel_open" or "wheel_pick" or "card_pin" or "card_unpin" => Make(name, 0.05f, noise: 0.5f, tone: 900, fade: 70, smooth: 0.3f),
                "wheel_tick" or "left_behind_tick" => Make(name, 0.03f, noise: 0.3f, tone: 1200, fade: 90, smooth: 0.3f),
                "map_open" or "map_close" => Make(name, 0.3f, noise: 0.5f, tone: 0, fade: 10, smooth: 0.2f),
                "help_up" or "get_up" or "take_the_wheel" => Make(name, 0.4f, noise: 0.5f, tone: 0, fade: 8, smooth: 0.8f),
                "van_back_door" => Make(name, 0.5f, noise: 0.35f, tone: 95, fade: 8, smooth: 0.85f),
                "hammer_nail" or "repair_done" => Make(name, 0.15f, noise: 0.5f, tone: 420, fade: 30, smooth: 0.5f),
                "clap" => Make(name, 0.1f, noise: 0.9f, tone: 0, fade: 45, smooth: 0.3f),
                "flag_rope" => Make(name, 0.4f, noise: 0.05f, tone: 1100, fade: 12, smooth: 0.2f),
                "flag_flap_loop" => Make(name, 4, noise: 0.15f, tone: 0, fade: 0, smooth: 0.95f),
                "ui_hover" => Make(name, 0.03f, noise: 0.3f, tone: 1200, fade: 90, smooth: 0.3f),
                "gasp" => Make(name, 0.4f, noise: 0.6f, tone: 0, fade: 8, smooth: 0.5f),
                "proved" => Make(name, 1.2f, noise: 0, tone: 1320, fade: 3, smooth: 0.2f),
                "phone_bell" => Make(name, 1.8f, noise: 0.12f, tone: 1450, fade: 1.2f, smooth: 0.2f),
                "payphone_bell" => Make(name, 1.8f, noise: 0.15f, tone: 1050, fade: 1.2f, smooth: 0.2f),
                "phone_busy" => Make(name, 1.6f, noise: 0, tone: 480, fade: 0.3f, smooth: 0.2f),
                "phone_out_of_service" => Make(name, 0.9f, noise: 0, tone: 950, fade: 1, smooth: 0.2f),
                "phone_dropped" => Make(name, 0.3f, noise: 0.6f, tone: 160, fade: 14, smooth: 0.7f),
                "phone_dial" => Make(name, 0.6f, noise: 0, tone: 425, fade: 2, smooth: 0.2f),
                "phone_ringing" => Make(name, 2, noise: 0.05f, tone: 480, fade: 0.8f, smooth: 0.2f),
                "krampus_bells" => Jingle(name, 4),
                "kid_laugh" => Mumble(name, 1),
                "boss_grumble" => Mumble(name, 2),
                _ when name.StartsWith("fence_mumble") => Mumble(name, 2),
                _ => null,
            };
        }

        /// <summary>Somebody talking in the next room, as far as anyone can tell.</summary>
        static AudioClip Mumble(string name, float seconds)
        {
            var random = new System.Random(7);
            var data = new float[(int)(seconds * Rate)];
            float phase = 0, pitch = 120, loud = 0, aim = 0;
            for (int i = 0; i < data.Length; i++)
            {
                if (i % (Rate / 7) == 0) (pitch, aim) = (95 + (float)random.NextDouble() * 70, random.NextDouble() < 0.25 ? 0 : 0.3f + (float)random.NextDouble() * 0.6f);
                if (i > data.Length - Rate / 7) aim = 0;
                loud = Mathf.Lerp(loud, aim, 0.002f);
                phase += pitch / Rate;
                data[i] = (Mathf.Sin(2 * Mathf.PI * phase) + 0.5f * Mathf.Sin(4 * Mathf.PI * phase) + 0.3f * Mathf.Sin(10 * Mathf.PI * phase)) * 0.5f * loud;
            }
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Old bells and a dragging chain, until there's a recording of him. The end of it's quiet, so that it loops.</summary>
        static AudioClip Jingle(string name, float seconds)
        {
            var random = new System.Random(12);
            var data = new float[(int)(seconds * Rate)];
            for (int strike = 0; strike < 26; strike++)
            {
                bool chain = strike % 3 == 2;
                int from = (int)((float)random.NextDouble() * (seconds - 0.7f) * Rate);
                float tone = chain ? 700 + (float)random.NextDouble() * 500 : 1500 + (float)random.NextDouble() * 900, loud = 0.05f + (float)random.NextDouble() * 0.12f, fade = chain ? 38 : 9;
                for (int i = from; i < Mathf.Min(data.Length, from + (int)(0.7f * Rate)); i++)
                {
                    float t = (i - from) / (float)Rate, turn = 2 * Mathf.PI * tone * t;
                    data[i] += loud * Mathf.Exp(-fade * t) * (Mathf.Sin(turn) + 0.6f * Mathf.Sin(turn * 2.76f) + 0.3f * Mathf.Sin(turn * 5.4f));
                }
            }
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(data[i], -1, 1);
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>An arcade machine trying to get somebody to put a coin in, for when the recording isn't there.</summary>
        static AudioClip Bleeps(string name, float seconds)
        {
            var random = new System.Random(3);
            var data = new float[(int)(seconds * Rate)];
            float phase = 0, pitch = 0, loud = 0;
            for (int i = 0; i < data.Length; i++)
            {
                if (i % (Rate / 9) == 0) (pitch, loud) = (220 * Mathf.Pow(2, new[] { 0, 3, 5, 7, 10, 12, 15 }[random.Next(7)] / 12f), random.NextDouble() < 0.4 ? 0 : 0.5f);
                loud *= 0.9996f;
                phase += pitch / Rate;
                data[i] = phase % 1 < 0.25f ? loud : -loud * 0.33f;
            }
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Up and down, once, so that it loops.</summary>
        static AudioClip Wail(string name, float seconds)
        {
            var data = new float[(int)(seconds * Rate)];
            float phase = 0;
            for (int i = 0; i < data.Length; i++)
            {
                phase += (900 - 350 * Mathf.Cos(2 * Mathf.PI * i / data.Length)) / Rate;
                data[i] = Mathf.Clamp(Mathf.Sin(2 * Mathf.PI * phase) * 1.6f, -0.8f, 0.8f);
            }
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Two notes at once, until there's a real one.</summary>
        static AudioClip Horn(string name, float seconds)
        {
            var data = new float[(int)(seconds * Rate)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate, edge = Mathf.Min(1, Mathf.Min(t, seconds - t) * 40);
                float Note(float pitch) => Mathf.Clamp(Mathf.Sin(2 * Mathf.PI * pitch * t) * 1.8f, -1, 1);
                data[i] = (Note(415) + Note(349)) * 0.35f * edge;
            }
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioClip Make(string name, float seconds, float noise, float tone, float fade, float smooth)
        {
            var random = new System.Random(name.GetHashCode());
            var data = new float[(int)(seconds * Rate)];
            float low = 0, gain = 1 / Mathf.Max(0.2f, 1 - smooth * 0.8f);
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)Rate;
                low = Mathf.Lerp((float)random.NextDouble() * 2 - 1, low, smooth);
                float wave = tone > 0 ? Mathf.Sin(2 * Mathf.PI * tone * t) * 0.4f : 0;
                data[i] = Mathf.Clamp((low * noise * gain + wave) * Mathf.Exp(-fade * t), -1, 1);
            }
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
