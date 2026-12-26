using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>The light on your head. (docs/plan-one-body.md)</summary>
    public sealed class Headlamp
    {
        readonly Light _light;
        readonly float _bright;
        float _lit = 1; // how long it's been on

        public Headlamp(Transform eyes)
        {
            _light = new GameObject("Flashlight").AddComponent<Light>();
            _light.transform.SetParent(eyes, false);
            _light.transform.localPosition = new Vector3(0, 0.1f, 0.05f);
            Fog.AddFlashlight(_light); // it cuts a beam through smoke
            RobberBody.Flashlight(_light);
            _bright = _light.intensity;
            _light.enabled = false;
        }

        /// <summary>Set, it's on or off already. Toggle is for doing it.</summary>
        public bool On
        {
            get => _light.enabled;
            set => (_light.enabled, _lit) = (value, 1);
        }

        public void Toggle()
        {
            _light.enabled = !_light.enabled;
            _lit = 0;
            Sounds.PlayFlat("flashlight");
        }

        /// <summary>It comes on with a flicker and a quick rise, like a bulb, not all at once.</summary>
        public void Run(float dt)
        {
            if (!_light.enabled) return;
            _lit += dt;
            _light.intensity = _bright * (_lit < 0.02f ? 0.6f : _lit < 0.04f ? 0.1f : Mathf.Clamp01(_lit / 0.06f));
        }
    }
}
