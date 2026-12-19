using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using V3 = System.Numerics.Vector3;

namespace WhileYouWereOut.Play
{
    public static class Layers
    {
        public const int Solid = 8;      // blocks movement and sight
        public const int Glass = 9;      // blocks movement only
        public const int Touchable = 10; // can be looked at and used
        public const int Robber = 11;

        public const int SightMask = 1 << Solid;
        public const int UseMask = 1 << Solid | 1 << Glass | 1 << Touchable;
    }

    public static class Convert
    {
        public static Vector3 ToUnity(this V3 v) => new Vector3(v.X, v.Y, v.Z);
        public static V3 ToRules(this Vector3 v) => new V3(v.x, v.y, v.z);
    }

    /// <summary>Gray-box building blocks: colored boxes sized like the real models will be.</summary>
    [NoAutoStaticsCleanup] // cleared in Reset
    public static class Look
    {
        static readonly Dictionary<(Color, string), Material> Materials = new Dictionary<(Color, string), Material>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Materials.Clear();

        /// <summary>kind is Solid, Glass or Glow: the names of the base materials in Resources.</summary>
        public static Material Material(Color color, string kind = "Solid")
        {
            if (Materials.TryGetValue((color, kind), out var found) && found) return found;
            var material = new Material(Resources.Load<Material>("Prototype/" + kind)) { color = color };
            if (kind == "Glow") material.SetColor("_EmissionColor", color * 2.5f);
            return Materials[(color, kind)] = material;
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
                Object.Destroy(collider);
            }
            return box;
        }
    }
}
