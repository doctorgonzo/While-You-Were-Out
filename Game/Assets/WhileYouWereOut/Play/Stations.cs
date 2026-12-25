using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// What's on the radio. Each station is one long loop that's always playing, so a radio turned on is partway through whatever's on,
    /// and every radio on the same station, in every house and every van, plays the same moment of it.
    /// </summary>
    public static class Stations
    {
        static readonly (string sound, string name)[] All =
        {
            ("radio_lite", "WYWO 104.3, Lite Hits"),
            ("radio_rock", "K-ROCK 98"),
            ("radio_smooth", "Smooth 101"),
            ("radio_power", "Power 92"),
            ("radio_metal", "KDTH 66.6, The Pit"),
            ("radio_ballad", "WHRT 96.9, The Heart"),
            ("radio_retro", "Retro 88.1"), // the old songs, from before every station was made again
            ("radio_rap", "The Block 88.7"),
            ("radio_edm", "Pulse 107.9"),
            ("radio_alt", "91.3 The Basement"),
            ("radio_alt2", "Static 96.5"),
            ("radio_punk", "Spit 94.9"),
            ("radio_faith", "The Quiet Hour 90.1"),
        };

        /// <summary>As many as the rules allow a radio to be turned to.</summary>
        public static int Count => Mathf.Min(All.Length, Rules.Appliance.Stations);

        public static string Sound(int station) => All[Mathf.Clamp(station, 0, Count - 1)].sound;
        const string Kept = "Radio.Station"; // by its sound, so adding one doesn't move everybody's dial

        /// <summary>What your van's radio was on last, whenever that was.</summary>
        public static int Last
        {
            get
            {
                string was = PlayerPrefs.GetString(Kept, "");
                for (int i = 0; i < Count; i++)
                    if (Sound(i) == was) return i;
                return 0;
            }
            set => PlayerPrefs.SetString(Kept, Sound(value));
        }

        public static string Name(int station) => All[Mathf.Clamp(station, 0, Count - 1)].name;

        /// <summary>The music channel on the TV plays the same way.</summary>
        public const string TvMusic = "tv_music";

        /// <summary>How far into a loop it is right now, by the clock everybody shares.</summary>
        public static float Into(AudioClip clip) =>
            clip && clip.length > 0 ? (float)((System.DateTime.UtcNow.Ticks / (double)System.TimeSpan.TicksPerSecond + _ahead) % clip.length) : 0;

        static double _ahead, _took = double.MaxValue; // seconds the server's clock is ahead of this computer's, and how long the answer that said so took

        /// <summary>
        /// The server's said what time it is, in milliseconds. Two computers' clocks can be seconds apart, and then so would their radios be.
        /// The quickest answer is the one to go by, though not forever.
        /// </summary>
        public static void HearClock(long clock, System.DateTime asked)
        {
            if (clock <= 0) return;
            var now = System.DateTime.UtcNow;
            double took = (now - asked).TotalSeconds;
            _took += 0.0001;
            if (took < 0 || took > _took) return;
            _took = took;
            _ahead = (System.DateTimeOffset.FromUnixTimeMilliseconds(clock).UtcDateTime - now).TotalSeconds + took / 2;
        }

        /// <summary>Whether a loop's drifted further than that from where it should be.</summary>
        public static bool IsOff(AudioSource source, float seconds)
        {
            if (!source.clip || source.clip.length < 1) return false;
            float apart = Mathf.Abs(source.time - Into(source.clip));
            return Mathf.Min(apart, source.clip.length - apart) > seconds;
        }

        /// <summary>Starts a loop where it would have got to by now.</summary>
        public static void Catch(AudioSource source)
        {
            if (!source || !source.clip) return;
            if (!source.isPlaying) source.Play();
            source.time = Mathf.Min(Into(source.clip), source.clip.length - 0.01f);
        }
    }
}
