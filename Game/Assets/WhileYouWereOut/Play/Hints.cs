using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The controls that matter right now, along the bottom of the screen: a picture of the key and a word or two each, and only the
    /// ones you can use. When they change, the new ones fade in.
    /// </summary>
    public static class Hints
    {
        const int Size = 15;
        const float CapTall = 26, Gap = 18, Bottom = 686, FadeIn = 5;

        static string _last;
        static float _seen;

        /// <summary>Draws a row of hints. Pass a key and its word in turn; a null word skips that key.</summary>
        public static void Row(float w, float alpha, params object[] pairs)
        {
            string now = string.Join("|", pairs);
            if (now != _last) (_last, _seen) = (now, 0);
            _seen = Mathf.MoveTowards(_seen, 1, FadeIn * Time.unscaledDeltaTime);
            alpha *= _seen;
            if (alpha <= 0.01f) return;

            float total = 0;
            for (int i = 0; i + 1 < pairs.Length; i += 2)
                if (pairs[i + 1] is string word) total += Wide(Keys.Name((Act)pairs[i]), word) + Gap;
            float x = w / 2 - (total - Gap) / 2;
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                if (!(pairs[i + 1] is string word)) continue;
                string key = Keys.Name((Act)pairs[i]);
                float cap = KeyCaps.Draw(new Vector2(x, Bottom), CapTall, key, new Color(1, 1, 1, alpha));
                var dim = Gui.Dim;
                dim.a *= alpha;
                Gui.Text(new Rect(x + cap + 6, Bottom - 12, 200, 24), word, Size, dim, TextAnchor.MiddleLeft);
                x += Wide(key, word) + Gap;
            }
        }

        static float Wide(string key, string word) => KeyCaps.Wide(key, CapTall) + 6 + Gui.Measure(word, Size).x;
    }
}
