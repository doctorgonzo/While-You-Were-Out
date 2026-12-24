using System.Collections.Generic;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Every sound was made again on 2026-12-23, and they didn't all come out as loud as the ones they replaced. This is how much louder or
    /// quieter to play each one so that the balance in Sounds.HowLoud still holds. Measured from the files. The rest were within 3 dB.
    /// The ones that needed more than all the way up had their files made louder, so a new copy of one of those needs measuring again.
    /// </summary>
    static class SoundMatch
    {
        public static float Of(string name) => Times.TryGetValue(name, out float times) ? times : 1;

        static readonly Dictionary<string, float> Times = new Dictionary<string, float>
        {
            ["alarm_beep"] = 2.46f, ["arcade_game"] = 1.97f, ["blinds_shut"] = 0.65f, ["breath_hurry"] = 1.41f, ["brick_hit"] = 1.43f, ["build_remove"] = 0.51f,
            ["busted"] = 0.19f, ["camera_shutter"] = 0.60f, ["can_hit"] = 1.51f, ["cans_swing"] = 1.91f, ["cardboard_box_lift"] = 1.81f, ["cash_register"] = 2.70f,
            ["cash_register_open"] = 1.50f, ["cell_gate_close"] = 1.57f, ["cell_gate_open"] = 1.28f, ["coins"] = 1.66f, ["cough"] = 1.46f, ["day_outside"] = 3.02f,
            ["dive_roll"] = 1.58f, ["dive_whoosh"] = 1.66f, ["dog_bark"] = 0.65f, ["dog_bark_small"] = 0.68f, ["dog_bite"] = 0.30f, ["dog_collar"] = 0.60f,
            ["dog_eat"] = 1.29f, ["dog_far"] = 0.66f, ["dog_happy"] = 1.43f, ["dog_paws"] = 2.16f, ["dog_pet"] = 0.58f, ["dog_whine"] = 1.39f,
            ["door_close"] = 1.60f, ["door_open"] = 2.20f, ["drone_fly"] = 2.37f, ["drone_up"] = 2.00f, ["fridge_open"] = 2.02f, ["garbage_bag_toss"] = 1.86f,
            ["get_up"] = 1.79f, ["handcuffs"] = 0.49f, ["house_inside"] = 0.54f, ["krampus_bells"] = 1.98f, ["krampus_breath"] = 1.27f, ["krampus_burned"] = 1.34f,
            ["krampus_chains"] = 1.68f, ["krampus_growl"] = 1.45f, ["krampus_hurt"] = 1.67f, ["krampus_laugh"] = 1.55f, ["krampus_roar"] = 1.36f, ["land"] = 1.58f,
            ["lock_open"] = 1.90f, ["lock_picking"] = 5.96f, ["manhole_drag"] = 1.50f, ["mask_on"] = 2.23f, ["meter_beep"] = 1.58f, ["microwave_ding"] = 3.04f,
            ["microwave_hum"] = 0.68f, ["microwave_open"] = 0.32f, ["mousetrap_snap"] = 0.33f, ["music_busted"] = 0.68f, ["music_sirens_gone"] = 0.71f,
            ["music_spotted"] = 1.48f, ["payphone_bell"] = 2.13f, ["payphone_coin"] = 1.27f, ["pen_write"] = 1.76f, ["phone_bell"] = 1.39f,
            ["phone_book_page"] = 2.19f, ["phone_dial"] = 4.95f, ["phone_dropped"] = 1.27f, ["phone_pickup"] = 0.68f, ["piano_crash"] = 1.05f,
            ["piano_creak"] = 1.41f, ["pit_fall"] = 1.49f, ["plank_down"] = 2.16f, ["plank_up"] = 1.78f, ["police_radio"] = 1.76f, ["power_off"] = 1.27f,
            ["power_on"] = 1.61f, ["radio_click"] = 0.47f, ["radio_tune"] = 1.82f, ["rain_outside"] = 2.99f, ["saw_through"] = 1.35f, ["sensor_beep"] = 0.64f,
            ["shove"] = 1.58f, ["shovel_dig"] = 1.43f, ["siren"] = 1.80f, ["sledge_hit"] = 1.46f, ["smash_camera"] = 1.33f, ["smoke_machine_loop"] = 1.40f,
            ["smoke_machine_start"] = 1.49f, ["smoke_machine_stop"] = 1.63f, ["snake_bitten"] = 3.02f, ["someone_outside"] = 0.60f, ["spill"] = 0.43f,
            ["sprinkler"] = 0.63f, ["steak_land"] = 1.97f, ["step_grass"] = 1.45f, ["storage_door_down"] = 1.66f, ["stove_on"] = 2.11f, ["stove_open"] = 0.49f,
            ["stove_shut"] = 0.62f, ["switch_flip"] = 1.88f, ["take"] = 1.45f, ["take_the_wheel"] = 1.78f, ["tap_running"] = 2.09f, ["tap_turn"] = 0.50f,
            ["tape_hiss"] = 3.13f, ["tape_put_back"] = 2.29f, ["tape_static"] = 4.17f, ["tape_take"] = 2.17f, ["thud"] = 1.27f, ["thunder_far"] = 1.46f,
            ["toilet_flush"] = 0.48f, ["toilet_open"] = 1.88f, ["toilet_shut"] = 1.64f, ["torch_cutting"] = 0.64f, ["transformer_hum"] = 0.69f,
            ["trapdoor_close"] = 1.47f, ["trapdoor_open"] = 1.83f, ["tripwire_snap"] = 1.62f, ["tv_murmur"] = 9.22f, ["typing"] = 2.16f, ["ui_back"] = 0.42f,
            ["ui_denied"] = 0.71f, ["ui_hover"] = 0.42f, ["utility_box_close"] = 0.46f, ["van_back_door"] = 1.47f, ["van_brake"] = 1.58f, ["van_drive_off"] = 1.39f,
            ["van_start"] = 1.94f, ["vault_open"] = 1.46f, ["wagon_inside"] = 2.16f, ["wire_cut"] = 0.70f, ["zap"] = 1.68f,
            // The third batch, 2026-12-24: animals, spray cans, chimes, and the traps that were borrowing somebody else's.
            ["beacon_motor_loop"] = 0.57f, ["cage_rattle"] = 1.43f, ["card_unpin"] = 2.22f, ["cat_hiss"] = 0.45f, ["cat_litter"] = 1.43f,
            ["crew_invite"] = 1.42f, ["crew_join"] = 0.66f, ["crow_caw"] = 1.46f, ["cutout_fall"] = 0.91f, ["cutout_knock"] = 1.41f,
            ["fake_safe_glove_punch"] = 1.39f, ["flag_flap_loop"] = 1.30f, ["grass_step_long"] = 1.78f, ["grass_step_short"] = 1.87f,
            ["groundhog_whistle"] = 1.60f, ["job_off"] = 1.51f, ["left_behind"] = 1.77f, ["light_flood_on"] = 0.59f, ["light_hum_loop"] = 1.44f,
            ["light_off"] = 0.57f, ["map_close"] = 1.62f, ["opossum_faint"] = 1.43f, ["parakeet_chirp"] = 1.79f, ["parrot_squawk"] = 1.78f,
            ["parrot_wolf_whistle"] = 1.75f, ["ping_off"] = 3.33f, ["raccoon_chitter"] = 1.67f, ["raccoon_rummage"] = 1.43f, ["rat_squeak"] = 2.45f,
            ["searchlight_on"] = 0.84f, ["searchlight_turn"] = 1.43f, ["skunk_stomp"] = 0.52f, ["snake_rattle_start"] = 0.61f, ["snake_trip"] = 1.43f,
            ["snare_pry_open"] = 1.14f, ["snare_struggle"] = 1.40f, ["songbird_blue_jay"] = 2.12f, ["songbird_cardinal"] = 1.81f,
            ["songbird_goldfinch"] = 1.66f, ["songbird_robin"] = 2.08f, ["songbird_sparrow"] = 2.53f, ["spray_can_drop"] = 1.43f,
            ["spray_empty"] = 1.43f, ["spray_shake"] = 1.43f, ["spray_shake_loop"] = 1.43f, ["spray_stop"] = 1.43f,
            ["step_snow"] = 1.41f, ["strobe_loop"] = 1.32f, ["turtle_hide"] = 1.43f, ["wheel_open"] = 2.07f, ["wheel_pick"] = 2.20f,
            ["wheel_tick"] = 0.66f, ["wings_big"] = 2.09f, ["wings_small"] = 2.07f,
            // The new voices, 2026-12-24. The ones that everybody has are all as loud as each other now, so theirs are in Sounds.HowLoud.
            ["fence_mumble"] = 0.65f, ["parrot_talk_burglar"] = 0.58f, ["parrot_talk_hello"] = 0.62f, ["parrot_talk_not_home"] = 0.67f,
            ["parrot_talk_pretty_bird"] = 0.52f, ["parrot_talk_whos_there"] = 0.65f, ["phone_out_of_service"] = 1.95f, ["hall_hands_off_a"] = 1.57f,
            ["hall_hands_off_b"] = 1.76f, ["hall_watching_a"] = 1.78f, ["hall_watching_b"] = 1.55f, ["hall_who_b"] = 2.09f, ["desk_quiet_night"] = 1.41f,
        };
    }
}
