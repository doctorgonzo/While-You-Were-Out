using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The controls that matter right now, along the bottom of the screen: a key cap and a word or two each, and only the
    /// ones you can use. When they change, the new ones fade in.
    /// </summary>
    public static class Hints
    {
        const int Size = 15, CapSize = 12;
        const float Gap = 18, Bottom = 686, FadeIn = 5;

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
                float cap = CapWide(key);
                var box = new Rect(x, Bottom - 10, cap, 20);
                Gui.Fill(box, new Color(0, 0, 0, 0.45f * alpha));
                var edge = Gui.Palette.Faint;
                edge.a *= alpha;
                Gui.Outline(box, edge, 1);
                var ink = Gui.Ink;
                ink.a *= alpha;
                Gui.Text(box, key, CapSize, ink, TextAnchor.MiddleCenter, true);
                var dim = Gui.Dim;
                dim.a *= alpha;
                Gui.Text(new Rect(x + cap + 6, Bottom - 12, 200, 24), word, Size, dim, TextAnchor.MiddleLeft);
                x += Wide(key, word) + Gap;
            }
        }

        static float CapWide(string key) => Mathf.Max(20, Gui.Measure(key, CapSize, true).x + 10);
        static float Wide(string key, string word) => CapWide(key) + 6 + Gui.Measure(word, Size).x;
    }
}
