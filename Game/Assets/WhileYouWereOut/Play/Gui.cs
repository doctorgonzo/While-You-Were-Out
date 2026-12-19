using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WhileYouWereOut.Play
{
    /// <summary>Simple on-screen drawing for the prototype, on a canvas 720 units tall at any resolution.</summary>
    [NoAutoStaticsCleanup]
    public static class Gui
    {
        public static readonly Color Ink = new Color(0.93f, 0.92f, 0.86f);
        public static readonly Color Dim = new Color(0.93f, 0.92f, 0.86f, 0.55f);
        public static readonly Color Accent = new Color(1f, 0.72f, 0.25f);
        public static readonly Color Bad = new Color(1f, 0.36f, 0.28f);

        static GUIStyle _style;

        public static float Width => 720f * Screen.width / Screen.height;

        public static void Begin()
        {
            float scale = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            _style ??= new GUIStyle { wordWrap = false, richText = false };
        }

        public static Vector2 Pointer
        {
            get
            {
                if (Mouse.current == null) return -Vector2.one;
                var p = Mouse.current.position.ReadValue();
                return new Vector2(p.x, Screen.height - p.y) * 720f / Screen.height;
            }
        }

        public static void Fill(Rect rect, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        /// <summary>Dark writing, for on paper.</summary>
        public static void Print(Rect rect, string text, int size, TextAnchor anchor)
        {
            (_style.fontSize, _style.alignment, _style.fontStyle) = (size, anchor, FontStyle.Italic);
            _style.normal.textColor = new Color(0.12f, 0.12f, 0.16f);
            GUI.Label(rect, text, _style);
        }

        public static void Text(Rect rect, string text, int size, Color color, TextAnchor anchor = TextAnchor.UpperLeft, bool bold = false)
        {
            _style.fontSize = size;
            _style.alignment = anchor;
            _style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            _style.normal.textColor = new Color(0, 0, 0, color.a * 0.7f);
            GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), text, _style);
            _style.normal.textColor = color;
            GUI.Label(rect, text, _style);
        }
    }
}
