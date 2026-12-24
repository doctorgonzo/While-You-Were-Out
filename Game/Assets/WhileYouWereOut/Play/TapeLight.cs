using System.Linq;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>A little red light that blinks on your TVs while there's a tape you haven't watched. It doesn't say what's on it. (0.9)</summary>
    public sealed class TapeLight : MonoBehaviour
    {
        const float Every = 1.4f, LitFor = 0.7f, Side = 0.022f;

        Homebody _home;
        System.Func<bool> _powered;
        GameObject[] _lights;

        public static void Open(HouseView view, Homebody home, System.Func<bool> powered)
        {
            var light = home.gameObject.AddComponent<TapeLight>();
            (light._home, light._powered) = (home, powered);
            light._lights = view.GetComponentsInChildren<TvScreen>(true).Where(tv => !tv.IsGame).Select(Add).ToArray();
        }

        static GameObject Add(TvScreen tv)
        {
            var dot = Look.Box("New tape light", tv.Body, tv.Corner, Vector3.one * Side, new Color(1, 0.05f, 0.03f), Layers.Touchable, "Glow", collides: false);
            var glow = new GameObject("Glow").AddComponent<Light>();
            glow.transform.SetParent(tv.Body, false);
            glow.transform.localPosition = tv.Corner + Vector3.forward * 0.08f;
            glow.transform.SetParent(dot.transform, true);
            (glow.type, glow.color, glow.intensity, glow.range, glow.shadows) = (LightType.Point, Color.red, 0.5f, 0.8f, LightShadows.None);
            dot.SetActive(false);
            return dot;
        }

        void Update()
        {
            bool lit = _home.HasNewTape && _powered() && Time.time % Every < LitFor;
            foreach (var light in _lights)
                if (light && light.activeSelf != lit) light.SetActive(lit);
        }
    }
}
