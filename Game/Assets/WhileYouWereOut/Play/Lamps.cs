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

        /// <summary>How much lamplight gets to a place and misses whatever's facing this way there, from every lamp that's on with nothing solid in between.</summary>
        public static Color Behind(Vector3 place, Vector3 facing)
        {
            var sum = Color.black;
            foreach (var lamp in All)
            {
                if (!lamp.Light || !lamp.Light.isActiveAndEnabled) continue;
                var from = lamp.Light.transform.position;
                float far = (from - place).sqrMagnitude, reach = lamp.Range * lamp.Range;
                if (far >= reach || Physics.Linecast(place, from, 1 << Layers.Solid, QueryTriggerInteraction.Ignore)) continue;
                float fades = 1 - far * far / (reach * reach);
                float missed = 1 - Mathf.Max(0, Vector3.Dot((from - place).normalized, facing));
                sum += lamp.Light.color * (lamp.Light.intensity * fades * fades * missed / Mathf.Max(far, 0.5f));
            }
            return sum;
        }

        /// <summary>One that lights nothing you can see from the room you're in. It doesn't need shadows, and one that does can have its turn.</summary>
        static bool IsOutOfSight(Lamp lamp) => Blinds.Hides(new Bounds(lamp.Light.transform.position, Vector3.one * (2 * lamp.Range)));

        static void Share(ScriptableRenderContext context, Camera eyes)
        {
            if (eyes.cameraType != CameraType.Game || All.Count == 0) return;
            var at = MirrorGlass.WatchedFrom(eyes); // or lamps next door would get a mirror's shadows, and yours would go dim
            int most = Settings.ShadowLamps;
            Near.Clear();
            for (int i = All.Count - 1; i >= 0; i--)
            {
                if (!All[i].Light) All.RemoveAt(i); // its house is gone
                else if (All[i].Light.isActiveAndEnabled && !IsOutOfSight(All[i])) Near.Add(Vector3.Distance(at, All[i].Light.transform.position));
            }
            Near.Sort();
            // The first one that misses out says where shadows stop.
            float stop = most == 0 ? 0 : Near.Count > most ? Mathf.Min(Furthest, Near[most]) : Furthest;
            var soft = Settings.Quality == Settings.Detail.Ultra ? SoftShadowQuality.High : Settings.Quality == Settings.Detail.High ? SoftShadowQuality.Medium : SoftShadowQuality.Low;
            foreach (var lamp in All)
            {
                if (!lamp.Light.isActiveAndEnabled) continue;
                float strength = IsOutOfSight(lamp) ? 0 : Mathf.Clamp01((stop - Vector3.Distance(at, lamp.Light.transform.position)) / FadeOver);
                var shadows = strength > 0.01f ? LightShadows.Soft : LightShadows.None;
                if (lamp.Light.shadows != shadows) lamp.Light.shadows = shadows;
                if (shadows != LightShadows.None) lamp.Light.shadowStrength = strength;
                if (lamp.More && lamp.More.softShadowQuality != soft) lamp.More.softShadowQuality = soft;
                if (lamp.Indoors) lamp.Light.range = lamp.Range * Mathf.Lerp(Leaking, 1, strength);
            }
        }
    }
}
