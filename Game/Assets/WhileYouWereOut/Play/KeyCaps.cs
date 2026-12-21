using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Keys as pictures: a keycap or a mouse for each, in Resources/Keys (art/ui/key_icons.ps1 draws them). They go in the
    /// middle of a line of words like a letter would. A key with no picture gets a plain cap with its name on it, and so does
    /// everything on a controller.
    /// </summary>
    [NoAutoStaticsCleanup] // only pictures
    public static class KeyCaps
    {
        const char Open = '\u0002', Close = '\u0003';
        const float Beside = 6, Lip = 0.055f;
        const string Cluster = "wasd";

        static readonly Dictionary<string, Texture2D> Pictures = new Dictionary<string, Texture2D>();
        static readonly Color Letters = Gui.Palette.Bg;

        /// <summary>A key's picture, to put in the words given to Line.</summary>
        public static string Of(string name) => string.IsNullOrEmpty(name) ? "" : Open + name + Close;
        public static string Of(Act act) => Of(Keys.Name(act));

        /// <summary>The four that move you: the way they sit on the keyboard, if they're the usual ones.</summary>
        public static string Move => Keys.OnPad ? Of(Keys.MoveName) : Keys.MoveName == "WASD" ? Of(Cluster) : MoveInARow;

        /// <summary>The four, side by side, for where there isn't the height.</summary>
        public static string MoveInARow => Keys.OnPad ? Of(Keys.MoveName) : string.Concat(new[] { Act.Forward, Act.Left, Act.Back, Act.Right }.Select(Of));

        public static string Pause => Of(Keys.PauseName);
        public static string Click => Of(Keys.ClickName);

        static Texture2D Picture(string name)
        {
            if (Keys.OnPad) return null; // its A isn't the keyboard's
            if (Pictures.TryGetValue(name, out var known)) return known;
            string file = name switch
            {
                "Click" => "left_mouse", "Right-click" => "right_mouse",
                _ => new string(name.ToLowerInvariant().Select(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' ? c : '_').ToArray()),
            };
            var found = Resources.Load<Texture2D>("Keys/" + file);
            return Pictures[name] = found ? found : null;
        }

        static float Tall(string name, float tall) => name == Cluster ? tall * 1.7f : tall;

        /// <summary>How wide a key comes out, this tall.</summary>
        public static float Wide(string name, float tall)
        {
            if (Both(name, out string first, out string second)) return Wide(first, tall) + 2 + Wide(second, tall);
            var picture = Picture(name);
            return picture ? Tall(name, tall) * picture.width / picture.height : Mathf.Max(tall, Gui.Measure(name, Written(tall), true).x + tall * 0.5f);
        }

        /// <summary>Draws a key from its left edge, halfway down. The color washes over it, so white leaves it as it is. Says how wide it was.</summary>
        public static float Draw(Vector2 left, float tall, string name, Color color)
        {
            if (Both(name, out string first, out string second))
            {
                float one = Draw(left, tall, first, color) + 2;
                return one + Draw(left + Vector2.right * one, tall, second, color);
            }
            float wide = Wide(name, tall), high = Tall(name, tall);
            var at = new Rect(left.x, left.y - high / 2, wide, high);
            var was = GUI.color;
            GUI.color = color;
            if (Picture(name) is { } picture && picture) GUI.DrawTexture(at, picture);
            else
            {
                Blank(at);
                GUI.color = was;
                var ink = Letters;
                ink.a *= color.a;
                Gui.Plain(new Rect(at.x, at.y - high * Lip, at.width, at.height), name, Written(tall), ink, TextAnchor.MiddleCenter, true);
            }
            GUI.color = was;
            return wide;
        }

        static int Written(float tall) => Mathf.RoundToInt(tall * 0.5f);

        /// <summary>Ctrl+Z is two keys.</summary>
        static bool Both(string name, out string first, out string second)
        {
            int plus = name.StartsWith("Ctrl+") ? 4 : -1;
            (first, second) = plus < 0 ? (null, null) : (name.Substring(0, plus), name.Substring(plus + 1));
            return plus >= 0;
        }

        /// <summary>An empty cap, any width, without stretching its corners.</summary>
        static void Blank(Rect at)
        {
            if (!Pictures.TryGetValue("", out var cap) || !cap) Pictures[""] = cap = Resources.Load<Texture2D>("Keys/blank");
            if (!cap) return;
            float end = at.height / 4;
            GUI.DrawTextureWithTexCoords(new Rect(at.x, at.y, end, at.height), cap, new Rect(0, 0, 0.25f, 1));
            GUI.DrawTextureWithTexCoords(new Rect(at.x + end, at.y, at.width - end * 2, at.height), cap, new Rect(0.25f, 0, 0.5f, 1));
            GUI.DrawTextureWithTexCoords(new Rect(at.xMax - end, at.y, end, at.height), cap, new Rect(0.75f, 0, 0.25f, 1));
        }

        /// <summary>How tall a key goes beside words this size.</summary>
        static float HighBeside(int size, bool bold) => Mathf.Min(Gui.Measure("X", size, bold).y * 1.45f, 29);

        /// <summary>A line of words with keys in it. The words are drawn the way Gui.Text does, and the keys fade when they do.</summary>
        public static void Line(Rect rect, string text, int size, Color color, TextAnchor anchor = TextAnchor.UpperLeft, bool bold = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (text.IndexOf(Open) < 0)
            {
                Gui.Text(rect, text, size, color, anchor, bold);
                return;
            }
            float tall = HighBeside(size, bold);
            float x = anchor is TextAnchor.UpperCenter or TextAnchor.MiddleCenter or TextAnchor.LowerCenter ? rect.center.x - Run(0, false) / 2
                : anchor is TextAnchor.UpperRight or TextAnchor.MiddleRight or TextAnchor.LowerRight ? rect.xMax - Run(0, false) : rect.x;
            Run(x, true);

            float Run(float from, bool draws)
            {
                float at = from;
                for (int i = 0; i < text.Length;)
                {
                    if (text[i] == Open)
                    {
                        int end = text.IndexOf(Close, i);
                        string key = text.Substring(i + 1, end - i - 1);
                        at += draws ? Draw(new Vector2(at, rect.center.y), tall, key, new Color(1, 1, 1, color.a)) : Wide(key, tall);
                        i = end + 1;
                        if (i < text.Length) at += text[i] == Open ? 2 : Beside;
                        continue;
                    }
                    int next = text.IndexOf(Open, i);
                    string words = text.Substring(i, (next < 0 ? text.Length : next) - i);
                    // Spaces at the end aren't measured, so they're counted here. One between a word and a key is about as wide as the gap after it.
                    string said = words.TrimEnd(' ');
                    float wide = said.Length == 0 ? 0 : Gui.Measure(said, size, bold).x;
                    if (draws && said.Length > 0) Gui.Text(new Rect(at, rect.y, wide + 4, rect.height), said, size, color, TextAnchor.MiddleLeft, bold);
                    at += wide + (words.Length - said.Length) * size * 0.3f;
                    i += words.Length;
                }
                return at - from;
            }
        }
    }
}
