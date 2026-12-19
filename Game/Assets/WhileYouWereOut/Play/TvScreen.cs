using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// A TV that was left on. Shows come as sheets of 16 pictures, named tv_something. Until there are any,
    /// it makes its own out of a few fat pixels. It goes dark once somebody picks it up, since that unplugs it.
    /// </summary>
    [NoAutoStaticsCleanup] // every picture is made again if it's gone
    public sealed class TvScreen : MonoBehaviour
    {
        const int Across = 4, Frames = Across * Across, Wide = 32, High = 24, HomeMade = 3;
        const float PerSecond = 6, Brightness = 1.4f;

        static readonly Dictionary<int, Material> Shows = new Dictionary<int, Material>();
        static readonly Dictionary<int, int> Shown = new Dictionary<int, int>();
        static readonly Color32[] Pixels = new Color32[Wide * High];

        Renderer _screen;
        Material _off;
        Light _light;
        int _show;

        public static TvScreen Add(Renderer screen, Transform body, int index)
        {
            var tv = screen.gameObject.AddComponent<TvScreen>();
            tv._screen = screen;
            tv._off = screen.sharedMaterial;
            tv._show = index;
            tv._light = new GameObject("TV light").AddComponent<Light>();
            tv._light.transform.SetParent(body, false);
            tv._light.transform.localPosition = body.InverseTransformPoint(screen.bounds.center) + Vector3.forward * 0.45f; // models face forward
            tv._light.type = LightType.Point;
            tv._light.range = 3.5f;
            tv._light.shadows = LightShadows.None;
            tv.On = false;
            return tv;
        }

        /// <summary>Turns to the next channel. It comes back around to the first.</summary>
        public void Flip() => _show++;

        public bool On
        {
            get => enabled;
            set
            {
                enabled = _light.enabled = value;
                _screen.sharedMaterial = value ? Play() : _off;
            }
        }

        void Update()
        {
            _screen.sharedMaterial = Play();
            float t = Time.time * 1.7f + _show * 10;
            _light.intensity = 0.5f + Mathf.PerlinNoise(t, 0.5f);
            _light.color = Color.Lerp(new Color(0.55f, 0.7f, 1f), new Color(1f, 0.85f, 0.75f), Mathf.PerlinNoise(0.5f, t * 0.4f));
        }

        Material Play()
        {
            var sheets = ModelSet.Current.Art.Where(a => a && a.name.StartsWith("tv_")).ToList();
            int show = _show % (sheets.Count > 0 ? sheets.Count : HomeMade), frame = (int)(Time.time * PerSecond);
            if (!Shows.TryGetValue(show, out var material) || !material || !material.GetTexture("_EmissionMap"))
            {
                Shown.Remove(show);
                Texture picture = sheets.Count > 0 ? sheets[show] : new Texture2D(Wide, High, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                material = Shows[show] = new Material(Look.Material(Color.black, "Glow")) { name = "TV" };
                material.SetColor("_EmissionColor", Color.white * Brightness);
                material.SetFloat("_Smoothness", 0); // or its own light washes out the picture
                material.SetTexture("_EmissionMap", picture);
                if (sheets.Count > 0) material.SetTextureScale("_BaseMap", Vector2.one / Across);
            }
            // Every TV with the same show on is showing the same moment of it.
            if (Shown.TryGetValue(show, out int last) && last == frame) return material;
            Shown[show] = frame;
            if (sheets.Count > 0) material.SetTextureOffset("_BaseMap", new Vector2(frame % Across, Across - 1 - frame % Frames / Across) / Across);
            else Draw((Texture2D)material.GetTexture("_EmissionMap"), show, frame);
            return material;
        }

        // The homemade shows

        static void Fill(int x, int y, int w, int h, Color32 color)
        {
            for (int i = Mathf.Max(x, 0); i < Mathf.Min(x + w, Wide); i++)
                for (int j = Mathf.Max(y, 0); j < Mathf.Min(y + h, High); j++) Pixels[j * Wide + i] = color;
        }

        static int Bounce(int t, int within) => within - Mathf.Abs(t % (within * 2) - within);

        static void Draw(Texture2D picture, int show, int frame)
        {
            var white = new Color32(235, 235, 220, 255);
            if (show == 0) Chase(frame);
            else if (show == 1)
            {
                // Two paddles and a ball, which nobody is playing.
                Fill(0, 0, Wide, High, new Color32(12, 40, 24, 255));
                for (int y = 1; y < High; y += 4) Fill(Wide / 2, y, 1, 2, new Color32(60, 110, 80, 255));
                int x = Bounce(frame, Wide - 5) + 2, at = Bounce(frame * 2 / 3 + 5, High - 2);
                Fill(1, Mathf.Clamp(at - 2, 0, High - 5), 1, 5, white);
                Fill(Wide - 2, Mathf.Clamp(at - 3, 0, High - 5), 1, 5, white);
                Fill(x, at, 2, 2, white);
            }
            else
                for (int i = 0; i < Pixels.Length; i++)
                {
                    byte grain = (byte)(Random.value * 200 + (i / Wide + frame * 2) % High * 2);
                    Pixels[i] = new Color32(grain, grain, grain, 255);
                }
            picture.SetPixels32(Pixels);
            picture.Apply();
        }

        /// <summary>A burglar with a sack, and a policeman who never catches up.</summary>
        static void Chase(int frame)
        {
            Fill(0, 0, Wide, High, new Color32(24, 26, 70, 255));
            Fill(25, 18, 3, 3, new Color32(240, 235, 190, 255));
            for (int i = 0; i < 6; i++)
            {
                int x = (i * 8 + 48 - frame / 2 % 48) % 48 - 8, tall = 7 + i * 5 % 6;
                Fill(x, 4, 7, tall, new Color32(60, 50, 90, 255));
                Fill(x + 2, 6 + i % 3, 1, 2, new Color32(250, 210, 90, 255));
                Fill(x + 4, 6 + i % 2, 1, 2, new Color32(250, 210, 90, 255));
            }
            Fill(0, 0, Wide, 4, new Color32(50, 110, 50, 255));
            int step = frame % 2, gap = frame / 8 % 2;
            void Runner(int x, Color32 coat, Color32 hat)
            {
                Fill(x, 4 + step, 1, 2, coat);
                Fill(x + 2, 5 - step, 1, 2, coat);
                Fill(x, 6, 3, 3, coat);
                Fill(x, 9, 3, 2, new Color32(230, 180, 140, 255));
                Fill(x, 11, 3, 1, hat);
            }
            Runner(20 + gap, new Color32(25, 25, 30, 255), new Color32(25, 25, 30, 255));
            Fill(16 + gap, 7 + step, 4, 4, new Color32(190, 150, 90, 255));
            Runner(6 - gap, new Color32(60, 100, 220, 255), new Color32(40, 70, 180, 255));
        }
    }
}
