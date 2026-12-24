using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The music that follows what you're doing: calm on the street, a pulse in somebody's house, worse once the police are coming, and
    /// the most there is when something's after you. Every mood is a song of its own, so one fades out while the next one starts from the
    /// top. One that's only been gone for a moment picks up where it was.
    /// </summary>
    public sealed class Score : MonoBehaviour
    {
        public enum Mood { Off, Street, Casing, Inside, Alarm, Chase, Home }

        const float Crossfade = 2.5f, Sudden = 0.6f, Forgets = 20; // seconds, and the last one is how long until a song starts over

        static readonly string[] Loops = { null, "music_street", "music_casing", "music_inside", "music_alarm", "music_chase", "music_home" };

        AudioSource[] _loops;
        float[] _left; // when each was last heard
        Mood _playing;

        public static Score Open(Transform parent)
        {
            var score = new GameObject("Score").AddComponent<Score>();
            score.transform.SetParent(parent, false);
            return score;
        }

        void Start()
        {
            _loops = new AudioSource[Loops.Length];
            _left = new float[Loops.Length];
            for (int i = 1; i < Loops.Length; i++) _loops[i] = Sounds.ScoreLoop(Loops[i], transform);
        }

        /// <summary>What's going on now.</summary>
        public void Hear(Mood mood) => _playing = mood;

        /// <summary>A short piece over the top, for something that's just happened.</summary>
        public static void Sting(string name) => Sounds.PlayFlat(name);

        void Update()
        {
            if (_loops == null) return;
            float dt = Time.unscaledDeltaTime;
            for (int i = 1; i < _loops.Length; i++)
            {
                if (!_loops[i] || !_loops[i].clip) continue;
                var mood = (Mood)i;
                bool on = mood == _playing;
                if (on && !_loops[i].isPlaying)
                {
                    if (Time.unscaledTime - _left[i] > Forgets) _loops[i].time = 0;
                    _loops[i].Play();
                }
                // Into a chase at once, and everything else gets out of its way.
                float seconds = _playing == Mood.Chase ? Sudden : mood == Mood.Home ? 4 : Crossfade;
                Sounds.Fade(_loops[i], Loops[i], on, dt, seconds);
                if (on) _left[i] = Time.unscaledTime;
                else if (_loops[i].isPlaying && _loops[i].volume <= 0) _loops[i].Pause();
            }
        }
    }
}
