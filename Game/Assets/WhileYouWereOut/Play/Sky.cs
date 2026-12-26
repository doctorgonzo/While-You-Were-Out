using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>Sun, moon, fog and sky for any hour of the day.</summary>
    public static class Sky
    {
        static readonly Color Night = new Color(0.02f, 0.03f, 0.06f), Day = new Color(0.55f, 0.7f, 0.83f), Dusk = new Color(0.85f, 0.48f, 0.3f);

        /// <summary>How high the sun is: 1 at noon, 0 at six, -1 at midnight.</summary>
        static float SunHeight(float hour) => Mathf.Sin((hour - 6) / 12 * Mathf.PI);

        /// <summary>From 0 in the dark to 1 in full daylight.</summary>
        static float Brightness(float hour) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.1f, 0.3f, SunHeight(hour)));

        /// <summary>From 0 in the dark to 1 in full daylight.</summary>
        public static float Light(float hour) => Brightness(hour);

        public static bool IsDark(float hour) => Brightness(hour) < 0.5f;

        static Material _look;
        static readonly int Horizon = Shader.PropertyToID("_Horizon"), Zenith = Shader.PropertyToID("_Zenith"), CloudLit = Shader.PropertyToID("_CloudLit"),
            CloudShade = Shader.PropertyToID("_CloudShade"), SunDir = Shader.PropertyToID("_SunDir"), SunColor = Shader.PropertyToID("_SunColor"),
            Cover = Shader.PropertyToID("_Cover"), Stars = Shader.PropertyToID("_Stars");

        /// <summary>The sky behind everything, with its clouds, colored for the hour. The horizon is the fog's color, so the two meet.</summary>
        static void Paint(Color horizon, float day, float glow, float rain, Vector3 toSun)
        {
            if (!_look)
            {
                if (Resources.Load<Shader>("Prototype/Sky") is not { } shader) return;
                _look = new Material(shader) { name = "Sky" };
            }
            float dusk = glow * (1 - 0.8f * rain);
            var zenith = Color.Lerp(new Color(0.008f, 0.012f, 0.035f), new Color(0.27f, 0.44f, 0.72f), day);
            zenith = Color.Lerp(zenith, new Color(0.24f, 0.2f, 0.42f), dusk); // purple overhead while the horizon burns
            var lit = Color.Lerp(Color.Lerp(new Color(0.17f, 0.18f, 0.23f), new Color(0.97f, 0.97f, 0.98f), day), new Color(1f, 0.66f, 0.45f), dusk);
            var shade = Color.Lerp(Color.Lerp(new Color(0.04f, 0.045f, 0.07f), new Color(0.6f, 0.64f, 0.71f), day), new Color(0.5f, 0.36f, 0.42f), dusk);
            // Rain: overcast, and every cloud the same gray.
            float gray = Mathf.Lerp(0.05f, 0.5f, day);
            var overcast = new Color(gray * 0.94f, gray, gray * 1.06f);
            (zenith, lit, shade) = (Color.Lerp(zenith, overcast * 0.85f, rain), Color.Lerp(lit, overcast * 1.1f, rain * 0.8f), Color.Lerp(shade, overcast * 0.7f, rain * 0.8f));
            _look.SetColor(Horizon, horizon);
            _look.SetColor(Zenith, zenith);
            _look.SetColor(CloudLit, lit);
            _look.SetColor(CloudShade, shade);
            _look.SetVector(SunDir, toSun);
            _look.SetColor(SunColor, Color.Lerp(new Color(1f, 0.55f, 0.3f), new Color(1f, 0.95f, 0.85f), day) * day);
            _look.SetFloat(Cover, Mathf.Lerp(0.6f, 0.98f, rain));
            _look.SetFloat(Stars, (1 - day) * (1 - Mathf.Clamp01(glow * 2.5f)) * (1 - rain)); // not until the glow's gone
            RenderSettings.skybox = _look;
        }

        static (float hour, Light light, Camera eyes, float turn, float rain) _last;

        /// <summary>For drawing something under another sky. Call what it gives back, in the same frame, to have this one again.</summary>
        public static System.Action Keep()
        {
            var was = _last;
            return () =>
            {
                if (was.light) Set(was.hour, was.light, was.eyes, was.turn, was.rain);
            };
        }

        /// <summary>turn is how far the street has been turned, so the sun stays put over it.</summary>
        public static void Set(float hour, Light light, Camera eyes, float turn = 0, float rain = 0)
        {
            _last = (hour, light, eyes, turn, rain);
            float sun = SunHeight(hour), day = Brightness(hour);
            float glow = Mathf.Exp(-Mathf.Pow((sun - 0.05f) / 0.2f, 2)) * 0.6f;
            var sky = Color.Lerp(Color.Lerp(Night, Day, day), Dusk, glow * (1 - 0.8f * rain));
            // Under clouds everything is gray, and nearer.
            float gray = Mathf.Lerp(0.028f, 0.42f, day);
            sky = Color.Lerp(sky, new Color(gray * 0.94f, gray, gray * 1.07f), 0.85f * rain);

            RenderSettings.fog = true;
            RenderSettings.fogColor = sky;
            // Solid well before Neighborhood.PutUpWithin, so houses come up inside the haze instead of popping in.
            RenderSettings.fogStartDistance = Settings.Distance * Mathf.Lerp(16, 30, day) * (1 - 0.35f * rain);
            RenderSettings.fogEndDistance = Settings.Distance * Mathf.Lerp(52, 98, day) * (1 - 0.25f * rain);
            RenderSettings.ambientLight = Color.Lerp(new Color(0.13f, 0.15f, 0.2f), new Color(0.5f, 0.52f, 0.56f), day);

            // One light does both jobs, and swaps over when there's none of either.
            const float swap = -0.1f;
            if (sun > swap)
            {
                light.color = Color.Lerp(new Color(1f, 0.6f, 0.35f), new Color(1f, 0.96f, 0.88f), day);
                light.intensity = 1.1f * day;
                light.transform.rotation = Quaternion.Euler(Mathf.Max(12, sun * 62), Mathf.Lerp(80, 280, Mathf.InverseLerp(6, 18, hour)) + turn, 0);
            }
            else
            {
                light.color = new Color(0.55f, 0.65f, 0.9f);
                light.intensity = 0.35f * Mathf.InverseLerp(swap, swap - 0.2f, sun);
                light.transform.rotation = Quaternion.Euler(48, 35 + turn, 0);
            }

            light.intensity *= 1 - 0.65f * rain;

            Paint(sky, day, glow, rain, -light.transform.forward);

            if (!eyes) return;
            eyes.backgroundColor = sky;
            if (_look) eyes.clearFlags = CameraClearFlags.Skybox;
            eyes.farClipPlane = RenderSettings.fogEndDistance + 5;
        }
    }
}
