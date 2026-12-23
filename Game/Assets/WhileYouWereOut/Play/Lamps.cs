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
        static readonly List<bool> Unseen = new List<bool>(); // one for each lamp
        static readonly Dictionary<Camera, int> Limits = new Dictionary<Camera, int>();
        static int _lookedOver = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            All.Clear();
            Limits.Clear();
            _lookedOver = -1;
            RenderPipelineManager.beginCameraRendering -= Share;
            RenderPipelineManager.beginCameraRendering += Share;
        }

        public static void Add(Light light, bool indoors)
        {
            light.TryGetComponent(out UniversalAdditionalLightData more);
            All.Add(new Lamp { Light = light, More = more, Range = light.range, Indoors = indoors });
            _lookedOver = -1;
        }

        /// <summary>
        /// A camera that only takes a picture for a mirror or a TV gets this many lamps' shadows at most. Every one of them is the
        /// whole room drawn six more times, for a picture that's a small part of what's on the screen.
        /// </summary>
        public static void Limit(Camera camera, int most)
        {
            if (Limits.Count > 64 && !Limits.ContainsKey(camera)) Limits.Clear(); // the old ones are long gone, and the rest say so again
            Limits[camera] = most;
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

        /// <summary>Works out which lamps are out of sight, once for all the cameras, until what's in sight changes.</summary>
        static void LookOver()
        {
            if (All.RemoveAll(l => !l.Light) > 0) _lookedOver = -1; // their house is gone
            if (_lookedOver == Blinds.Changes && Unseen.Count == All.Count) return;
            _lookedOver = Blinds.Changes;
            Unseen.Clear();
            foreach (var lamp in All) Unseen.Add(IsOutOfSight(lamp));
        }

        static void Share(ScriptableRenderContext context, Camera eyes)
        {
            if (All.Count == 0) return;
            if (eyes.cameraType == CameraType.Reflection)
            {
                // The blurry picture that shiny glass reflects. Nobody could pick a shadow out of it.
                foreach (var lamp in All)
                    if (lamp.Light && lamp.Light.shadows != LightShadows.None) lamp.Light.shadows = LightShadows.None;
                return;
            }
            if (eyes.cameraType != CameraType.Game) return;
            var at = MirrorGlass.WatchedFrom(eyes); // or lamps next door would get a mirror's shadows, and yours would go dim
            int most = Limits.TryGetValue(eyes, out int limit) ? Mathf.Min(limit, Settings.ShadowLamps) : Settings.ShadowLamps;
            LookOver();
            Near.Clear();
            for (int i = 0; i < All.Count; i++)
                if (All[i].Light.isActiveAndEnabled && !Unseen[i]) Near.Add(Vector3.Distance(at, All[i].Light.transform.position));
            Near.Sort();
            // The first one that misses out says where shadows stop.
            float stop = most == 0 ? 0 : Near.Count > most ? Mathf.Min(Furthest, Near[most]) : Furthest;
            var soft = Settings.Quality == Settings.Detail.Ultra ? SoftShadowQuality.High : Settings.Quality == Settings.Detail.High ? SoftShadowQuality.Medium : SoftShadowQuality.Low;
            for (int i = 0; i < All.Count; i++)
            {
                var lamp = All[i];
                if (!lamp.Light.isActiveAndEnabled) continue;
                float strength = Unseen[i] ? 0 : Mathf.Clamp01((stop - Vector3.Distance(at, lamp.Light.transform.position)) / FadeOver);
                var shadows = strength > 0.01f ? LightShadows.Soft : LightShadows.None;
                if (lamp.Light.shadows != shadows) lamp.Light.shadows = shadows;
                if (shadows != LightShadows.None) lamp.Light.shadowStrength = strength;
                if (lamp.More && lamp.More.softShadowQuality != soft) lamp.More.softShadowQuality = soft;
                if (lamp.Indoors) lamp.Light.range = lamp.Range * Mathf.Lerp(Leaking, 1, strength);
            }
        }
    }
}
