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
            // The ones that are borrowing somebody else's. (Sounds.Borrowed)
            ["snare_snap"] = 1.29f, ["snare_struggle"] = 0.41f, ["snare_pry_open"] = 0.85f, ["fake_safe_glove_punch"] = 1.64f, ["cutout_fall"] = 0.93f,
            ["cutout_knock"] = 0.73f, ["light_flood_on"] = 0.30f, ["light_off"] = 0.84f, ["light_hum_loop"] = 0.27f, ["strobe_loop"] = 0.58f,
            ["beacon_motor_loop"] = 0.70f, ["searchlight_on"] = 0.50f, ["searchlight_turn"] = 0.31f,
        };
    }
}
