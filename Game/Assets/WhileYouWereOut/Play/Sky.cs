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

        /// <summary>turn is how far the street has been turned, so the sun stays put over it.</summary>
        public static void Set(float hour, Light light, Camera eyes, float turn = 0, float rain = 0)
        {
            float sun = SunHeight(hour), day = Brightness(hour);
            float glow = Mathf.Exp(-Mathf.Pow((sun - 0.05f) / 0.2f, 2)) * 0.6f;
            var sky = Color.Lerp(Color.Lerp(Night, Day, day), Dusk, glow * (1 - 0.8f * rain));
            // Under clouds everything is gray, and nearer.
            float gray = Mathf.Lerp(0.028f, 0.42f, day);
            sky = Color.Lerp(sky, new Color(gray * 0.94f, gray, gray * 1.07f), 0.85f * rain);

            RenderSettings.fog = true;
            RenderSettings.fogColor = sky;
            RenderSettings.fogStartDistance = Mathf.Lerp(16, 50, day) * (1 - 0.35f * rain);
            RenderSettings.fogEndDistance = Mathf.Lerp(52, 130, day) * (1 - 0.25f * rain);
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

            if (!eyes) return;
            eyes.backgroundColor = sky;
            eyes.farClipPlane = RenderSettings.fogEndDistance + 5;
        }
    }
}
