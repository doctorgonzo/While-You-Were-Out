using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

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

        static readonly Dictionary<string, Texture2D> Icons = new Dictionary<string, Texture2D>();
        static GUIStyle _style;
        static float _text = 1;
        static string _tip;
        static Rect _tipBy, _hover;
        static bool _hoverFaded, _hoverBack;
        static int _hoverOn = -9;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            Icons.Clear();
            _tip = null;
            _hoverOn = -9;
        }

        /// <summary>Whether the pointer's on a button that's being drawn. They're all heard, whoever draws them.</summary>
        public static bool Over(Rect area, string label = "", bool faded = false)
        {
            if (!area.Contains(Pointer)) return false;
            if (!faded && (_hover != area || Time.frameCount - _hoverOn > 2)) Sounds.PlayFlat("ui_hover");
            (_hover, _hoverFaded, _hoverBack, _hoverOn) = (area, faded, label.StartsWith("Back") || label == "Cancel" || label == "Done", Time.frameCount);
            return !faded;
        }

        /// <summary>Called once a frame. The buttons are the ones that were up when it was clicked, even if that took them away.</summary>
        public static void HearClicks()
        {
            if (Keys.Click && Time.frameCount - _hoverOn <= 1 && _hover.Contains(Pointer)) Sounds.PlayFlat(_hoverFaded ? "ui_denied" : _hoverBack ? "ui_back" : "ui_click");
        }

        public static float Width => 720f * Screen.width / Screen.height;

        public static void Begin()
        {
            float scale = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            _style ??= new GUIStyle { wordWrap = false, richText = false };
            _text = Settings.TextSize;
        }

        public static Vector2 Pointer
        {
            get
            {
                var p = Keys.Pointer;
                return p.x < 0 ? -Vector2.one : new Vector2(p.x, Screen.height - p.y) * 720f / Screen.height;
            }
        }

        public static void Fill(Rect rect, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        /// <summary>
        /// A button, the same on every menu. It lights up under the pointer. On is for the one that's chosen. If there's a
        /// picture for it in Resources/Menu, it shows that and says what it is only when pointed at. Until then, it's the word.
        /// </summary>
        public static void Button(Rect area, string label, int size = 20, bool on = false, bool faded = false, string icon = null)
        {
            bool over = Over(area, label, faded);
            Fill(area, over ? Accent : on ? new Color(0.45f, 0.33f, 0.12f, 0.95f) : new Color(0.12f, 0.12f, 0.16f, 0.85f));
            var ink = over ? Color.black : faded ? Dim : Ink;
            if (icon != null && !Icons.ContainsKey(icon)) Icons[icon] = Resources.Load<Texture2D>("Menu/icon_" + icon);
            if (icon == null || !Icons[icon])
            {
                Text(area, label, size, ink, TextAnchor.MiddleCenter, true);
                return;
            }
            float side = Mathf.Min(area.width, area.height) - 8;
            var old = GUI.color;
            GUI.color = ink;
            GUI.DrawTexture(new Rect(area.center.x - side / 2, area.center.y - side / 2, side, side), Icons[icon], ScaleMode.ScaleToFit);
            GUI.color = old;
            if (over) (_tip, _tipBy) = (label, area);
        }

        /// <summary>A tip for something that isn't a button, when the pointer's on it.</summary>
        public static void TipOver(Rect area, string text)
        {
            if (area.Contains(Pointer)) (_tip, _tipBy) = (text, area);
        }

        /// <summary>What the button under the pointer is, drawn over everything else. Whatever draws last calls this.</summary>
        public static void Tip()
        {
            if (_tip == null) return;
            float wide = _tip.Length * 9.5f * _text + 20;
            var at = new Rect(Mathf.Clamp(_tipBy.center.x - wide / 2, 4, Width - wide - 4), _tipBy.y > 40 ? _tipBy.y - 32 : _tipBy.yMax + 4, wide, 28);
            Fill(at, new Color(0.03f, 0.03f, 0.05f, 0.95f));
            Text(at, _tip, 16, Ink, TextAnchor.MiddleCenter);
            _tip = null;
        }

        /// <summary>Dark writing, for on paper.</summary>
        public static void Print(Rect rect, string text, int size, TextAnchor anchor)
        {
            (_style.fontSize, _style.alignment, _style.fontStyle) = (Mathf.RoundToInt(size * _text), anchor, FontStyle.Italic);
            _style.normal.textColor = new Color(0.12f, 0.12f, 0.16f);
            GUI.Label(rect, text, _style);
        }

        public static void Text(Rect rect, string text, int size, Color color, TextAnchor anchor = TextAnchor.UpperLeft, bool bold = false)
        {
            _style.fontSize = Mathf.RoundToInt(size * _text);
            _style.alignment = anchor;
            _style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            _style.normal.textColor = new Color(0, 0, 0, color.a * 0.7f);
            GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), text, _style);
            _style.normal.textColor = color;
            GUI.Label(rect, text, _style);
        }
    }
}
