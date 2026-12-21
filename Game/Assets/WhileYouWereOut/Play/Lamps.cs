using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Who gets to cast shadows. A lamp that does draws everything around it six more times, so only the nearest few do,
    /// worked out again for each camera. A lamp's shadows fade in as it's walked up to, so nothing pops.
    /// </summary>
    [NoAutoStaticsCleanup] // cleared in Reset
    public static class Lamps
    {
        struct Lamp
        {
            public Light Light;
            public UniversalAdditionalLightData More;
            public float Range;
            public bool Indoors;
        }

        const float FadeOver = 2, Furthest = 32;

        /// <summary>Light goes through walls without shadows, so an indoor lamp that has none doesn't reach as far.</summary>
        const float Leaking = 0.55f;

        static readonly List<Lamp> All = new List<Lamp>();
        static readonly List<float> Near = new List<float>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            All.Clear();
            RenderPipelineManager.beginCameraRendering -= Share;
            RenderPipelineManager.beginCameraRendering += Share;
        }

        public static void Add(Light light, bool indoors)
        {
            light.TryGetComponent(out UniversalAdditionalLightData more);
            All.Add(new Lamp { Light = light, More = more, Range = light.range, Indoors = indoors });
        }

        static void Share(ScriptableRenderContext context, Camera eyes)
        {
            if (eyes.cameraType != CameraType.Game || All.Count == 0) return;
            var at = eyes.transform.position;
            int most = Settings.ShadowLamps;
            Near.Clear();
            for (int i = All.Count - 1; i >= 0; i--)
            {
                if (!All[i].Light) All.RemoveAt(i); // its house is gone
                else if (All[i].Light.isActiveAndEnabled) Near.Add(Vector3.Distance(at, All[i].Light.transform.position));
            }
            Near.Sort();
            // The first one that misses out says where shadows stop.
            float stop = most == 0 ? 0 : Near.Count > most ? Mathf.Min(Furthest, Near[most]) : Furthest;
            var soft = Settings.Quality == Settings.Detail.Ultra ? SoftShadowQuality.High : Settings.Quality == Settings.Detail.High ? SoftShadowQuality.Medium : SoftShadowQuality.Low;
            foreach (var lamp in All)
            {
                if (!lamp.Light.isActiveAndEnabled) continue;
                float strength = Mathf.Clamp01((stop - Vector3.Distance(at, lamp.Light.transform.position)) / FadeOver);
                var shadows = strength > 0.01f ? LightShadows.Soft : LightShadows.None;
                if (lamp.Light.shadows != shadows) lamp.Light.shadows = shadows;
                if (shadows != LightShadows.None) lamp.Light.shadowStrength = strength;
                if (lamp.More && lamp.More.softShadowQuality != soft) lamp.More.softShadowQuality = soft;
                if (lamp.Indoors) lamp.Light.range = lamp.Range * Mathf.Lerp(Leaking, 1, strength);
            }
        }
    }
}
