using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using V3 = System.Numerics.Vector3;

namespace WhileYouWereOut.Play
{
    public static class Layers
    {
        public const int Solid = 8;      // blocks movement and sight
        public const int Glass = 9;      // blocks movement only
        public const int Touchable = 10; // can be looked at and used
        public const int Robber = 11;
        public const int Yours = 12;     // your own hands, which only you see

        public const int SightMask = 1 << Solid;
        public const int UseMask = 1 << Solid | 1 << Glass | 1 << Touchable;
    }

    public static class Convert
    {
        public static Vector3 ToUnity(this V3 v) => new Vector3(v.X, v.Y, v.Z);
        public static V3 ToRules(this Vector3 v) => new V3(v.x, v.y, v.z);

        /// <summary>A spot in a house, in the world. (HouseFrame)</summary>
        public static Vector3 InWorld(this Rules.HouseFrame at, V3 spot) => at.World(spot).ToUnity();

        /// <summary>A spot in the world, in a house.</summary>
        public static V3 InHouse(this Rules.HouseFrame at, Vector3 spot) => at.House(spot.ToRules());
    }

    /// <summary>Gray-box building blocks: colored boxes sized like the real models will be.</summary>
    [NoAutoStaticsCleanup] // cleared in Reset
    public static class Look
    {
        static readonly Dictionary<(Color, string), Material> Materials = new Dictionary<(Color, string), Material>();

        static readonly Dictionary<Texture2D, Material> Pictures = new Dictionary<Texture2D, Material>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            Materials.Clear();
            Pictures.Clear();
            Eyes.Clear();
        }

        static readonly List<Camera> Eyes = new List<Camera>();

        /// <summary>
        /// Has bright things glow for somebody looking through this. Not for security cameras, which aren't that good. It's also what makes it
        /// Camera.main, which is how everything on the street knows where somebody's looking from. (Issue 106)
        /// </summary>
        public static void Bloom(Camera eyes)
        {
            eyes.tag = "MainCamera";
            Eyes.Add(eyes);
            Bloom();
        }

        /// <summary>Not on low detail. For when that's changed, too.</summary>
        internal static void Bloom()
        {
            Eyes.RemoveAll(e => !e);
            foreach (var eyes in Eyes)
            {
                var more = eyes.GetUniversalAdditionalCameraData();
                more.renderPostProcessing = Settings.Quality != Settings.Detail.Low;
                // Smooth edges. Ultra has a better way of its own, in Settings.
                more.antialiasing = Settings.Quality == Settings.Detail.High ? AntialiasingMode.SubpixelMorphologicalAntiAliasing
                    : Settings.Quality == Settings.Detail.Medium ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.None;
                more.antialiasingQuality = AntialiasingQuality.Medium;
            }
        }

        /// <summary>kind is Solid, Glass or Glow: the names of the base materials in Resources.</summary>
        public static Material Material(Color color, string kind = "Solid")
        {
            if (Materials.TryGetValue((color, kind), out var found) && found) return found;
            var material = new Material(Resources.Load<Material>("Prototype/" + kind)) { color = kind == "Solid" ? Winter.Ground(color) : color };
            if (kind == "Glow") material.SetColor("_EmissionColor", color * 2.5f);
            return Materials[(color, kind)] = material;
        }

        /// <summary>A copy of a canvas's material with a picture on it.</summary>
        public static Material Picture(Texture2D picture, Material canvas)
        {
            if (Pictures.TryGetValue(picture, out var found) && found) return found;
            return Pictures[picture] = new Material(canvas) { mainTexture = picture, color = Color.white };
        }

        public static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, Color color,
            int layer = Layers.Solid, string kind = "Solid", bool collides = true)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.layer = layer;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = center;
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = Material(color, kind);
            if (!collides)
            {
                var collider = box.GetComponent<Collider>();
                collider.enabled = false;
                if (Application.isPlaying) Object.Destroy(collider);
                else Object.DestroyImmediate(collider); // for looking at things in the editor
            }
            return box;
        }
    }
}
