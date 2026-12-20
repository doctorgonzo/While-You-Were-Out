using System.Collections.Generic;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>The sound for a saved tape, mixed as it goes: hiss the whole way, and the house heard through a cheap microphone.</summary>
    public sealed class TapeSound
    {
        const float Boost = 2.2f; // the game plays tapes quietly. A video's on its own

        readonly Dictionary<AudioClip, float[]> _ready = new Dictionary<AudioClip, float[]>();
        readonly float[] _hiss, _noise;
        readonly float _hissLoud, _noiseLoud;
        readonly float[] _ahead = new float[Mp4.SoundRate * 8]; // a ring of what's been started and hasn't been heard yet
        float[] _piece = new float[0];
        long _at;
        float _hissNow, _noiseNow;

        public TapeSound()
        {
            (_hiss, _hissLoud) = Loop("tape_hiss");
            (_noise, _noiseLoud) = Loop("tape_static");
        }

        (float[], float) Loop(string name)
        {
            var (clip, loud) = Sounds.Take(name);
            return (clip ? Samples(clip, false) : null, loud);
        }

        /// <summary>One channel at the video's rate, with the top taken off if it came through the microphone.</summary>
        float[] Samples(AudioClip clip, bool muffled)
        {
            if (_ready.TryGetValue(clip, out var known)) return known;
            var all = new float[clip.samples * clip.channels];
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            clip.GetData(all, 0);
            var samples = new float[(int)((long)clip.samples * Mp4.SoundRate / clip.frequency)];
            float step = clip.frequency / (float)Mp4.SoundRate, keep = 1 - Mathf.Exp(-2 * Mathf.PI * Sounds.MuffledAbove / Mp4.SoundRate), one = 0, two = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                float from = i * step;
                int a = Mathf.Min((int)from, clip.samples - 1), b = Mathf.Min(a + 1, clip.samples - 1);
                float here = 0, next = 0;
                for (int c = 0; c < clip.channels; c++)
                {
                    here += all[a * clip.channels + c];
                    next += all[b * clip.channels + c];
                }
                float s = Mathf.Lerp(here, next, from - a) / clip.channels;
                one += (s - one) * keep;
                two += (one - two) * keep;
                samples[i] = muffled ? two : s;
            }
            return _ready[clip] = samples;
        }

        /// <summary>Starts a sound now.</summary>
        public void Add(string name, float volume, bool muffled = true)
        {
            var (clip, loud) = Sounds.Take(name);
            if (!clip) return;
            var samples = Samples(clip, muffled);
            int count = Mathf.Min(samples.Length, _ahead.Length);
            for (int i = 0; i < count; i++) _ahead[(int)((_at + i) % _ahead.Length)] += samples[i] * loud * volume;
        }

        /// <summary>The next stretch of it, up to this many seconds in.</summary>
        public (float[] sound, int count) Until(double seconds, bool hissing, bool noSignal)
        {
            int count = (int)((long)(seconds * Mp4.SoundRate) - _at);
            if (_piece.Length < count) _piece = new float[count];
            for (int i = 0; i < count; i++, _at++)
            {
                _hissNow = Mathf.MoveTowards(_hissNow, hissing && !noSignal ? _hissLoud : 0, 10 * _hissLoud / Mp4.SoundRate);
                _noiseNow = Mathf.MoveTowards(_noiseNow, hissing && noSignal ? _noiseLoud : 0, 10 * _noiseLoud / Mp4.SoundRate);
                int slot = (int)(_at % _ahead.Length);
                float s = _ahead[slot];
                _ahead[slot] = 0;
                if (_hiss != null) s += _hiss[_at % _hiss.Length] * _hissNow;
                if (_noise != null) s += _noise[_at % _noise.Length] * _noiseNow;
                s *= Boost;
                _piece[i] = s / Mathf.Sqrt(1 + s * s); // loud things round off instead of cracking
            }
            return (_piece, count);
        }
    }
}
