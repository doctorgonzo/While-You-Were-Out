using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>What it sounds like outside: crickets by night, birds by day, and now and then somebody's dog.</summary>
    public sealed class Outdoors
    {
        readonly AudioSource _night, _day;
        float _dogIn = Random.Range(12f, 50f);

        public Outdoors(Transform parent) => (_night, _day) = (Sounds.FlatLoop("night_outside", parent), Sounds.FlatLoop("day_outside", parent));

        public void Hear(bool outside, bool dark, float dt)
        {
            Sounds.Fade(_night, "night_outside", outside && dark, dt);
            Sounds.Fade(_day, "day_outside", outside && !dark, dt);
            if (!outside || (_dogIn -= dt) > 0) return;
            _dogIn = Random.Range(25f, 90f);
            Sounds.PlayFlat("dog_far");
        }
    }
}
