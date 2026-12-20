using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>What it sounds like outside: crickets by night, birds by day, and now and then somebody's dog. Rain sends them all in.</summary>
    public sealed class Outdoors
    {
        readonly AudioSource _night, _day, _rain, _roof;
        float _dogIn = Random.Range(12f, 50f), _thunderIn = Random.Range(10f, 60f);

        public Outdoors(Transform parent) => (_night, _day, _rain, _roof) =
            (Sounds.FlatLoop("night_outside", parent), Sounds.FlatLoop("day_outside", parent), Sounds.FlatLoop("rain_outside", parent), Sounds.FlatLoop("rain_roof", parent));

        public void Hear(bool outside, bool dark, float dt)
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
    }
}
