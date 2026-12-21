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
                if (i % 2 == 1) foreach (int up in new[] { 12, root % 12 is 2 or 4 or 9 ? 15 : 16, 19 }) // minor on D, E and A Add(data, i * beat, beat * 0.55f, root + up, 0.1f, 0.01f, 8, keys, true);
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
