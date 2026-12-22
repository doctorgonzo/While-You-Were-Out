using System;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>Stand-ins for music, until there's some. Each comes around to where it began without a seam.</summary>
    static class Tunes
    {
        const int Rate = 22050;

        static float Pitch(int note) => 440 * Mathf.Pow(2, (note - 69) / 12f);

        /// <summary>Adds a note that runs on past the end into the beginning, so a loop has no join.</summary>
        static void Add(float[] data, float at, float seconds, int note, float loud, float attack, float fade, Func<float, float> wave, bool around)
        {
            int first = (int)(at * Rate), count = (int)(seconds * Rate);
            float step = Pitch(note) / Rate;
            for (int i = 0; i < count; i++)
            {
                int to = first + i;
                if (to >= data.Length)
                {
                    if (!around) return;
                    to %= data.Length;
                }
                float t = i / (float)Rate;
                data[to] += wave(step * i) * loud * Mathf.Min(1, t / attack) * Mathf.Exp(-fade * t) * Mathf.Min(1, (seconds - t) * 8);
            }
        }

        static float Sine(float p) => Mathf.Sin(2 * Mathf.PI * p);
        static float Soft(float p) => Sine(p) + 0.25f * Sine(2 * p) + 0.1f * Sine(3 * p);
        static float Bell(float p) => Sine(p) + 0.3f * Sine(4 * p);
        static float Reed(float p) => Sine(p) + 0.5f * Sine(2 * p) + 0.33f * Sine(3 * p) + 0.2f * Sine(4 * p);

        static float Buzz(float p) => Mathf.Clamp(Reed(p) * 1.8f, -1, 1);

        /// <summary>
        /// A station's stand-in: a bass note on every beat, chords on the off-beats, a tune over the top, and a snare. A rest in the
        /// tune is a 0. Through a small speaker, so the lows and highs are taken off.
        /// </summary>
        static float[] Band(float beat, int[] roots, int[] tune, Func<float, float> keys, Func<float, float> lead, float snare, int seed)
        {
            var data = new float[(int)(64 * beat * Rate)];
            var random = new System.Random(seed);
            for (int i = 0; i < 64; i++)
            {
                int root = roots[i / 4 % roots.Length];
                Add(data, i * beat, beat * 0.9f, root, 0.3f, 0.01f, 4, keys, true);
                if (i % 2 == 1) foreach (int up in new[] { 12, root % 12 is 2 or 4 or 9 ? 15 : 16, 19 }) // minor on D, E and A
                    Add(data, i * beat, beat * 0.55f, root + up, 0.1f, 0.01f, 8, keys, true);
                int note = tune[i % tune.Length];
                if (note > 0 && (i / 16 % 2 == 1 || i % 4 < 3)) Add(data, (i + (i % 4 == 2 ? 0.5f : 0)) * beat, beat * 0.9f, note, 0.17f, 0.02f, 3, lead, true);
                int hit = (int)((i + 0.5f) * beat * Rate);
                for (int n = 0; n < Rate / 20 && hit + n < data.Length; n++) data[hit + n] += ((float)random.NextDouble() - 0.5f) * snare * Mathf.Exp(-n * 0.006f);
            }
            float low = 0, lower = 0;
            for (int i = 0; i < data.Length; i++)
            {
                low += (data[i] - low) * 0.5f;
                lower += (low - lower) * 0.12f;
                data[i] = low - lower;
            }
            return data;
        }

        /// <summary>A burst of noise, for drums. Smooth takes the top off it.</summary>
        static void Hit(float[] data, float at, float seconds, float loud, float smooth, System.Random random)
        {
            int first = (int)(at * Rate), count = (int)(seconds * Rate);
            float last = 0;
            for (int i = 0; i < count; i++)
            {
                last += ((float)random.NextDouble() * 2 - 1 - last) * (1 - smooth);
                data[(first + i) % data.Length] += last * loud * Mathf.Exp(-6f * i / count);
            }
        }

        /// <summary>Takes off everything above about this many hertz, so a sound sits under the footsteps.</summary>
        static void Dull(float[] data, float hertz)
        {
            float k = 1 - Mathf.Exp(-2 * Mathf.PI * hertz / Rate), low = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < data.Length; i++) data[i] = low += (data[i] - low) * k;
        }

        /// <summary>
        /// Stand-ins for the score: every mood is the same song, 16 bars of A minor, F, C and G at 96 beats a minute, so the game can
        /// fade from any one to any other at a bar line. The short ones don't have to keep time.
        /// </summary>
        public static AudioClip Mood(string name)
        {
            const float beat = Score.Beat, bar = Score.Bar;
            const int bars = 16;
            int[] roots = name == "music_home" ? new[] { 48, 45, 41, 43 } : new[] { 45, 41, 48, 43 };
            int Third(int root) => root % 12 is 2 or 4 or 9 ? 3 : 4;
            var random = new System.Random(name.Length * 31 + name[6]);
            bool loop = name is "music_street" or "music_casing" or "music_inside" or "music_alarm" or "music_chase" or "music_home";
            float[] data = new float[(int)((loop ? bars * bar : 5) * Rate)];
            switch (name)
            {
                case "music_street":
                    for (int b = 0; b < bars; b++)
                    {
                        int root = roots[b % 4];
                        float at = b * bar;
                        Add(data, at, beat * 1.8f, root - 12, 0.3f, 0.01f, 2, Reed, true);
                        Add(data, at + beat * 2, beat * 1.8f, root - 12 + 7, 0.24f, 0.01f, 2, Reed, true);
                        foreach (int up in new[] { 12, 12 + Third(root), 19 })
                        {
                            Add(data, at + beat, beat * 0.8f, root + up, 0.07f, 0.02f, 3, Soft, true);
                            Add(data, at + beat * 3, beat * 0.8f, root + up, 0.07f, 0.02f, 3, Soft, true);
                        }
                        for (int e = 0; e < 8; e++) Hit(data, at + e * beat / 2, 0.05f, 0.05f, 0.1f, random);
                        Hit(data, at + beat, 0.12f, 0.12f, 0.5f, random);
                        Hit(data, at + beat * 3, 0.12f, 0.12f, 0.5f, random);
                        if (b % 4 == 3) Add(data, at + beat * 2.5f, beat * 2, root + 24 + Third(root), 0.08f, 0.01f, 2, Bell, true);
                    }
                    break;
                case "music_casing":
                    for (int b = 0; b < bars; b++)
                    {
                        int root = roots[b % 4];
                        float at = b * bar;
                        Add(data, at, bar + 0.5f, root - 12, 0.22f, 0.3f, 0.5f, Soft, true);
                        foreach (int up in new[] { 12 + Third(root), 19 }) Add(data, at, bar + 0.5f, root + up, 0.05f, 0.6f, 0.4f, Soft, true);
                        for (int e = 0; e < 8; e++) Hit(data, at + e * beat / 2, 0.02f, e % 2 == 0 ? 0.08f : 0.04f, 0, random); // a clock
                    }
                    break;
                case "music_inside":
                    for (int b = 0; b < bars; b++)
                    {
                        int root = roots[b % 4];
                        float at = b * bar;
                        for (int q = 0; q < 4; q++) Add(data, at + q * beat, beat * 0.7f, root - 12, 0.3f, 0.02f, 5, Sine, true);
                        Add(data, at, bar + 0.5f, root, 0.06f, 0.8f, 0.3f, Sine, true);
                    }
                    Dull(data, 700);
                    break;
                case "music_alarm":
                    for (int b = 0; b < bars; b++)
                    {
                        int root = roots[b % 4];
                        float at = b * bar;
                        for (int e = 0; e < 8; e++) Add(data, at + e * beat / 2, beat * 0.4f, root - 12, 0.26f, 0.01f, 6, Reed, true);
                        Add(data, at, bar + 0.5f, root + Third(root), 0.06f, 0.4f, 0.3f, Soft, true);
                        Add(data, at, bar, b % 2 == 0 ? 76 : 77, 0.03f, 0.5f, 0.2f, Sine, true);
                        Hit(data, at, 0.1f, 0.12f, 0.7f, random);
                        Hit(data, at + beat * 2, 0.1f, 0.12f, 0.7f, random);
                    }
                    Dull(data, 1100);
                    break;
                case "music_chase":
                    for (int b = 0; b < bars; b++)
                    {
                        int root = roots[b % 4];
                        float at = b * bar;
                        for (int q = 0; q < 4; q++) Add(data, at + q * beat, 0.18f, 33, 0.5f, 0.002f, 16, Sine, true); // the kick
                        Hit(data, at + beat, 0.18f, 0.3f, 0.3f, random);
                        Hit(data, at + beat * 3, 0.18f, 0.3f, 0.3f, random);
                        for (int e = 0; e < 8; e++)
                        {
                            Add(data, at + e * beat / 2, beat * 0.45f, root - 12 + (e % 4 == 3 ? 7 : 0), 0.3f, 0.005f, 5, Buzz, true);
                            Hit(data, at + e * beat / 2, 0.04f, 0.06f, 0, random);
                        }
                        foreach (int up in new[] { 12, 12 + Third(root), 19 }) Add(data, at, beat * 0.5f, root + up, 0.1f, 0.003f, 6, Buzz, true);
                    }
                    break;
                case "music_home":
                    for (int b = 0; b < bars; b++)
                    {
                        int root = roots[b % 4];
                        float at = b * bar;
                        Add(data, at, bar, root - 12, 0.22f, 0.05f, 0.8f, Soft, true);
                        foreach (int up in new[] { 12, 12 + Third(root), 19 }) Add(data, at, bar + 0.3f, root + up, 0.06f, 0.2f, 0.6f, Soft, true);
                        int[] tune = { 0, 4, 7, 12, 7, 4 };
                        if (b % 2 == 0) for (int n = 0; n < 3; n++) Add(data, at + (1 + n) * beat, beat * 2, root + 24 + tune[(b + n) % tune.Length], 0.07f, 0.01f, 2, Bell, true);
                    }
                    break;
                case "music_spotted":
                    Array.Resize(ref data, (int)(1.6f * Rate));
                    Add(data, 0, 1.4f, 69, 0.3f, 0.003f, 2, Buzz, false);
                    Add(data, 0.2f, 1.3f, 70, 0.3f, 0.003f, 2, Buzz, false);
                    break;
                case "music_sirens_gone":
                    foreach (var (at, chord) in new[] { (0f, new[] { 53, 57, 60 }), (1.2f, new[] { 48, 52, 55 }), (2.4f, new[] { 45, 48, 52, 57 }) })
                        foreach (int note in chord) Add(data, at, at > 2 ? 2.6f : 1.3f, note, 0.12f, 0.08f, at > 2 ? 1 : 0.5f, Soft, false);
                    break;
                case "music_busted":
                    foreach (var (at, note) in new[] { (0f, 64), (0.45f, 63), (0.9f, 62), (1.35f, 61) }) Add(data, at, 0.5f, note - 12, 0.3f, 0.02f, 2, Reed, false);
                    Add(data, 1.8f, 2.2f, 40, 0.35f, 0.02f, 1.2f, Reed, false);
                    break;
                case "music_dead":
                    foreach (int note in new[] { 33, 45, 46, 52 }) Add(data, 0, 4.5f, note, 0.18f, 0.01f, 0.8f, Soft, false);
                    break;
                case "music_proved":
                    foreach (var (at, note) in new[] { (0f, 60), (0.18f, 64), (0.36f, 67), (0.54f, 72) }) Add(data, at, 3.5f, note, 0.15f, 0.005f, 1.2f, Bell, false);
                    break;
                default:
                    return null;
            }
            float most = 0.01f;
            foreach (float v in data) most = Mathf.Max(most, Mathf.Abs(v));
            for (int i = 0; i < data.Length; i++) data[i] *= 0.7f / most;
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public static AudioClip Make(string name)
        {
            float[] data;
            switch (name)
            {
                case "music_start":
                {
                    // Four long chords, and somebody picking at a keyboard two rooms away.
                    const float bar = 4.8f;
                    var chords = new[] { new[] { 45, 52, 57, 60, 64 }, new[] { 41, 53, 57, 60, 64 }, new[] { 38, 50, 57, 60, 65 }, new[] { 40, 52, 56, 59, 62 } };
                    var tune = new[] { (0, 2f, 76), (0, 3f, 72), (1, 1f, 69), (1, 3f, 72), (2, 2f, 77), (2, 3f, 76), (3, 1f, 71), (3, 2.5f, 68), (4, 2f, 76), (4, 3f, 79), (5, 1f, 81), (6, 2f, 77), (6, 3f, 74), (7, 2f, 71) };
                    data = new float[(int)(8 * bar * Rate)];
                    for (int i = 0; i < 8; i++)
                        foreach (int note in chords[i % 4]) Add(data, i * bar, bar + 2, note, note < 48 ? 0.16f : 0.07f, 1.4f, 0.12f, Soft, true);
                    foreach (var (at, beat, note) in tune) Add(data, (at + beat / 4) * bar, 4, note, 0.1f, 0.01f, 1.3f, Bell, true);
                    break;
                }
                case "music_job":
                {
                    data = new float[(int)(6.5f * Rate)];
                    var line = new[] { (0f, 45), (0.28f, 48), (0.56f, 52), (0.84f, 57), (1.4f, 55), (1.68f, 57), (2.24f, 60) };
                    foreach (var (at, note) in line) Add(data, at, 2.2f, note, 0.28f, 0.008f, 2.4f, Reed, false);
                    foreach (int note in new[] { 57, 60, 64, 69 }) Add(data, 2.8f, 3.6f, note, 0.12f, 0.03f, 0.9f, Soft, false);
                    break;
                }
                case "radio_rock":
                    data = Band(0.42f, new[] { 40, 40, 43, 45 }, new[] { 64, 64, 67, 69, 67, 64, 62, 64, 64, 67, 71, 69, 67, 64, 62, 59 }, Buzz, Buzz, 0.3f, 3);
                    break;
                case "radio_metal":
                    data = Band(0.27f, new[] { 28, 28, 29, 34 }, new[] { 40, 40, 41, 40, 46, 45, 40, 40, 41, 40, 47, 46, 40, 41, 40, 39 }, Buzz, Buzz, 0.4f, 29);
                    break;
                case "radio_smooth":
                    data = Band(0.7f, new[] { 50, 55, 48, 53 }, new[] { 69, 72, 76, 74, 72, 69, 67, 69, 72, 74, 77, 76, 74, 72, 71, 67 }, Soft, Reed, 0.06f, 11);
                    break;
                case "radio_power":
                    data = Band(0.48f, new[] { 45, 45, 48, 43 }, new[] { 69, 0, 72, 69, 0, 76, 74, 0, 72, 0, 69, 67, 0, 69, 72, 0 }, Reed, Bell, 0.24f, 17);
                    break;
                case Stations.TvMusic:
                    data = Band(0.5f, new[] { 48, 43, 45, 41 }, new[] { 72, 76, 79, 76, 74, 71, 72, 74, 76, 79, 84, 81, 79, 76, 74, 71 }, Soft, Bell, 0.14f, 23);
                    break;
                default:
                    // music_radio and radio_lite: the sort of thing that's always on, through a speaker the size of a saucer.
                    data = Band(0.55f, new[] { 48, 45, 41, 43 }, new[] { 64, 67, 72, 71, 67, 64, 69, 72, 69, 65, 69, 72, 74, 71, 67, 71 }, Reed, Reed, 0.16f, 5);
                    break;
            }
            float most = 0.01f;
            foreach (float s in data) most = Mathf.Max(most, Mathf.Abs(s));
            for (int i = 0; i < data.Length; i++) data[i] *= 0.7f / most;
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
