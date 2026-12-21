using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// What a hit feels like: the view shakes and the screen flashes. Only for looking at: none of it touches the break-in's clock,
    /// which the server keeps too. Shake is "shake" in the settings file, from 0 to 1.
    /// </summary>
    public static class Jolt
    {
        const float ShakesFor = 0.35f, Hertz = 14;

        static float _shookAt = -10, _size, _flashedAt = -10, _flashFor = 0.25f;
        static Color _flash;

        /// <summary>Meters at the start. A bigger one takes over from a smaller one, never the other way round.</summary>
        public static void Shake(float meters)
        {
            if (meters * Settings.Shake < Size) return;
            (_shookAt, _size) = (Time.unscaledTime, meters * Settings.Shake);
        }

        public static void Flash(Color color, float seconds = 0.25f) => (_flashedAt, _flash, _flashFor) = (Time.unscaledTime, color, seconds);

        static float Size
        {
            get
            {
                float t = Time.unscaledTime - _shookAt;
                if (t >= ShakesFor) return 0;
                float left = 1 - t / ShakesFor;
                return _size * left * left;
            }
        }

        /// <summary>Add it to where the eyes are, this frame.</summary>
        public static Vector3 Offset
        {
            get
            {
                float size = Size;
                if (size <= 0) return Vector3.zero;
                float t = (Time.unscaledTime - _shookAt) * Hertz;
                return new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0) * (2 * size);
            }
        }

        /// <summary>Over the whole screen, under everything else that's drawn.</summary>
        public static void Draw(float w)
        {
            float t = (Time.unscaledTime - _flashedAt) / _flashFor;
            if (t >= 1) return;
            var color = _flash;
            color.a *= 1 - t;
            Gui.Fill(new Rect(0, 0, w, 720), color);
        }

        /// <summary>Nothing left over from the last time, when there's a new break-in.</summary>
        public static void Clear() => (_shookAt, _flashedAt) = (-10, -10);
    }
}
