using System.Collections.Generic;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// A stove's coils glowing while it's on. The coils are the only thing on the stove in their palette color, so the stove's own
    /// material gets a copy that lights up just that color. They take a couple of seconds to come up to heat, and a few to cool.
    /// </summary>
    public sealed class HotCoils : MonoBehaviour
    {
        const float HeatUp = 2, CoolDown = 3;
        static readonly Vector2 Coil = new Vector2(0.5625f, 0.9375f); // where the coil color is on the palette
        static readonly Color Heat = new Color(1, 0.2f, 0.02f) * 1.5f; // red-orange at its hottest, never yellow
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        static readonly Dictionary<Material, Material> Hot = new Dictionary<Material, Material>();
        static Texture2D _mask;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Hot.Clear();

        /// <summary>Whether it's switched on. The glow follows in its own time.</summary>
        public bool On;

        readonly List<(Renderer part, Material plain)> _parts = new List<(Renderer, Material)>();
        MaterialPropertyBlock _block;
        float _heat = -1;

        void Update()
        {
            float heat = Mathf.MoveTowards(Mathf.Max(0, _heat), On ? 1 : 0, Time.deltaTime / (On ? HeatUp : CoolDown));
            if (heat != _heat) Show(heat);
        }

        /// <summary>How hot the coils look, from cold at 0 to glowing at 1.</summary>
        public void Show(float heat)
        {
            _heat = heat;
            if (_parts.Count == 0)
                foreach (var part in GetComponentsInChildren<Renderer>(true))
                    if (part.sharedMaterial is { } m && m.name.StartsWith("palette") && !m.name.StartsWith("palette_glass")) _parts.Add((part, m));
            _block ??= new MaterialPropertyBlock();
            // Ease in, so they're dull red for a moment before they're bright.
            var glow = Heat * (heat * heat);
            foreach (var (part, plain) in _parts)
            {
                if (!part) continue;
                part.sharedMaterial = heat > 0 ? Glowing(plain) : plain;
                part.GetPropertyBlock(_block);
                _block.SetColor(EmissionColor, glow);
                part.SetPropertyBlock(heat > 0 ? _block : null);
            }
        }

        static Material Glowing(Material plain)
        {
            if (Hot.TryGetValue(plain, out var hot) && hot) return hot;
            hot = new Material(plain) { name = plain.name + " (hot)" };
            hot.EnableKeyword("_EMISSION");
            hot.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            hot.SetTexture("_EmissionMap", Mask());
            hot.SetColor("_EmissionColor", Heat);
            return Hot[plain] = hot;
        }

        /// <summary>Black everywhere but the coil color's square of the palette.</summary>
        static Texture2D Mask()
        {
            if (_mask) return _mask;
            const int size = 64;
            _mask = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Coil mask" };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var at = new Vector2((x + 0.5f) / size, (y + 0.5f) / size) - Coil;
                    pixels[y * size + x] = Mathf.Abs(at.x) < 0.03f && Mathf.Abs(at.y) < 0.03f ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 255);
                }
            _mask.SetPixels32(pixels);
            _mask.Apply(false, true);
            return _mask;
        }
    }
}
