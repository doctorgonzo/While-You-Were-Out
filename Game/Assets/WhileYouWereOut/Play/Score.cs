using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The music that follows what you're doing: calm on the street, a pulse in somebody's house, worse once the police are coming, and
    /// the most there is when something's after you. Every mood is the same song, at the same tempo and in the same key, so they all play
    /// at once from the same moment, and the one that fits is faded up at the next bar line.
    /// </summary>
    public sealed class Score : MonoBehaviour
    {
        public enum Mood { Off, Street, Casing, Inside, Alarm, Chase, Home }

        /// <summary>96 beats a minute, four to the bar.</summary>
        public const float Beat = 60f / 96, Bar = Beat * 4;

        static readonly string[] Loops = { null, "music_street", "music_casing", "music_inside", "music_alarm", "music_chase", "music_home" };

        AudioSource[] _loops;
        double _began, _changeAt;
        Mood _wanted, _playing;

        public static Score Open(Transform parent)
        {
            var score = new GameObject("Score").AddComponent<Score>();
            score.transform.SetParent(parent, false);
            return score;
        }

        void Start()
        {
            // A moment from now, so that every loop starts on the same sample.
            _began = AudioSettings.dspTime + 0.2;
            _loops = new AudioSource[Loops.Length];
            for (int i = 1; i < Loops.Length; i++)
            {
                _loops[i] = Sounds.ScoreLoop(Loops[i], transform);
                if (_loops[i].clip) _loops[i].PlayScheduled(_began);
            }
        }

        /// <summary>What's going on now. It changes at the next bar, or the next beat if something's just come after you.</summary>
        public void Hear(Mood mood)
        {
            if (mood == _wanted) return;
            _wanted = mood;
            _changeAt = Next(mood == Mood.Chase ? Beat : Bar);
        }

        /// <summary>A short piece over the top, for something that's just happened.</summary>
        public static void Sting(string name) => Sounds.PlayFlat(name);

        double Next(float length)
        {
            double now = AudioSettings.dspTime;
            if (now < _began) return _began;
            return _began + System.Math.Ceiling((now - _began) / length) * length;
        }

        void Update()
        {
            if (_loops == null) return;
            if (_playing != _wanted && AudioSettings.dspTime >= _changeAt) _playing = _wanted;
            float dt = Time.unscaledDeltaTime;
            for (int i = 1; i < _loops.Length; i++)
            {
                if (!_loops[i] || !_loops[i].clip) continue;
                var mood = (Mood)i;
                bool on = mood == _playing;
                // Into a chase at once. Home comes and goes slowly, since it doesn't have to keep time with the others.
                float seconds = mood == Mood.Home ? 4 : on && mood == Mood.Chase ? Beat : Bar;
                Sounds.Fade(_loops[i], Loops[i], on, dt, seconds);
            }
        }
    }
}
