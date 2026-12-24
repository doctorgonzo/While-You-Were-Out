using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// What it sounds like outside: crickets by night, birds by day, and now and then somebody's dog. Rain sends them all in.
    /// There's one for the whole game, so it carries on when a job starts and whoever's listening is swapped for somebody else.
    /// </summary>
    [NoAutoStaticsCleanup] // cleared in Reset
    public sealed class Outdoors : MonoBehaviour
    {
        static Outdoors _only;

        AudioSource _night, _day, _rain, _roof;
        float _dogIn, _thunderIn;
        GameObject _listener;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => _only = null;

        /// <summary>What this player hears of it. Say so every frame.</summary>
        public static void Hear(Component listener, bool outside, bool dark, float dt)
        {
            if (!_only) _only = Open();
            _only._listener = listener.gameObject;
            _only.Run(outside, dark, dt);
        }

        static Outdoors Open()
        {
            var all = new GameObject("Outdoors").AddComponent<Outdoors>();
            var parent = all.transform;
            (all._night, all._day, all._rain, all._roof) =
                (Sounds.FlatLoop("night_outside", parent), Sounds.FlatLoop("day_outside", parent), Sounds.FlatLoop("rain_outside", parent), Sounds.FlatLoop("rain_roof", parent));
            (all._dogIn, all._thunderIn) = (Random.Range(12f, 50f), Random.Range(10f, 60f));
            return all;
        }

        void Run(bool outside, bool dark, float dt)
        {
            float quiet = 1 - Rain.Now;
            Sounds.Fade(_night, "night_outside", outside && dark ? quiet : 0, dt, 0.6f);
            Sounds.Fade(_day, "day_outside", outside && !dark ? quiet : 0, dt, 0.6f);
            bool covered = !outside || Rain.IsCovered;
            Sounds.Fade(_rain, "rain_outside", covered ? 0 : Rain.Now, dt, 0.6f);
            Sounds.Fade(_roof, "rain_roof", covered ? Rain.Now : 0, dt, 0.6f);
            if (Rain.Now > 0.75f && (_thunderIn -= dt) <= 0)
            {
                _thunderIn = Random.Range(40f, 150f);
                Sounds.PlayFlat("thunder_far");
            }
            if (!outside || Rain.Now > 0.2f || (_dogIn -= dt) > 0) return;
            _dogIn = Random.Range(25f, 90f);
            Sounds.PlayFlat("dog_far");
        }

        /// <summary>With nobody out there or in a house, like while building, it dies away.</summary>
        void LateUpdate()
        {
            if (_listener && _listener.activeInHierarchy) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            Sounds.Fade(_night, "night_outside", false, dt);
            Sounds.Fade(_day, "day_outside", false, dt);
            Sounds.Fade(_rain, "rain_outside", false, dt);
            Sounds.Fade(_roof, "rain_roof", false, dt);
        }
    }
}
