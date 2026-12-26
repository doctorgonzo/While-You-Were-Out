using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>Simple on-screen drawing for the prototype, on a canvas 720 units tall at any resolution.</summary>
    [NoAutoStaticsCleanup]
    public static class Gui
    {
        /// <summary>The game's colors, the same as the admin window and the itch page. Nothing on screen uses any others.</summary>
        public static class Palette
        {
            public static readonly Color Bg = new Color32(0x0f, 0x14, 0x20, 255); // behind panels, and the darkest edges
            public static readonly Color Panel = new Color32(0x17, 0x1d, 0x2b, 255);
            public static readonly Color Panel2 = new Color32(0x1d, 0x24, 0x36, 255); // buttons, and a panel inside a panel
            public static readonly Color Line = new Color32(0x26, 0x2f, 0x45, 255); // borders and dividers
            public static readonly Color Ink = new Color32(0xe8, 0xe4, 0xd4, 255);
            public static readonly Color Dim = new Color32(0x8b, 0x90, 0xa3, 255);
            public static readonly Color Faint = new Color32(0x5a, 0x60, 0x78, 255); // what can't be used, and hints
            public static readonly Color Pink = new Color32(0xf7, 0xb3, 0xc6, 255); // what's picked, the main button, what's pointed at
            public static readonly Color Green = new Color32(0x7f, 0xd6, 0xa4, 255); // good news, and money coming in
            public static readonly Color Red = new Color32(0xff, 0x7a, 0x7a, 255); // problems, danger, and money going out
            public static readonly Color Gold = new Color32(0xf2, 0xc4, 0x6d, 255); // money, and anything worth something
        }

        // The old names, until every screen has been redone in the new style.
        public static readonly Color Ink = Palette.Ink;
        public static readonly Color Dim = Palette.Dim;
        public static readonly Color Accent = Palette.Pink;
        public static readonly Color Bad = Palette.Red;

        /// <summary>How thick the edges are, and how far the shadows fall.</summary>
        public const float Edge = 2, Drop = 4;

        /// <summary>How tall the key on a button is.</summary>
        public const float KeyTall = 22;

        /// <summary>The ways a button can look.</summary>
        public enum Look { Normal, Hover, Pressed, Picked, Disabled, Main, MainHover }

        const float TipWait = 0.35f;

        static Font _heading;
        static string _headingName = "Bungee";

        /// <summary>The blocky face headings and buttons are written in, from Resources/Fonts. Body text stays plain.</summary>
        public static string HeadingFont
        {
            get => _headingName;
            set => (_headingName, _heading) = (value, null);
        }

        static Font Heading => _heading ? _heading : _heading = Resources.Load<Font>("Fonts/" + _headingName);

        /// <summary>Sets up the style for some writing: bold is in the heading face.</summary>
        const int SmallestText = 13;

        static void Dress(int size, bool bold)
        {
            _style ??= new GUIStyle { wordWrap = false, richText = false };
            var face = bold ? Heading : null;
            // Smaller text in the settings shrinks the big words, but never takes anything below what can still be read.
            float scaled = size * _text;
            if (_text < 1) scaled = Mathf.Max(scaled, Mathf.Min(size, SmallestText));
            (_style.font, _style.fontSize, _style.fontStyle) = (face, Mathf.RoundToInt(scaled * (face ? 0.92f : 1)), bold && !face ? FontStyle.Bold : FontStyle.Normal);
        }

        static readonly Dictionary<string, Texture2D> Icons = new Dictionary<string, Texture2D>();
        static GUIStyle _style;
        static float _text = 1;
        static string _tip;
        static Rect _tipBy, _tipFor, _hover;
        static float _tipSince;
        static int _tipSeen; // the last frame something wanted a tip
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

        // The pieces everything's made of

        /// <summary>A shadow straight down and to the right, with no blur.</summary>
        public static void Shadow(Rect area, float by = Drop) => Fill(new Rect(area.x + by, area.y + by, area.width, area.height), new Color(0, 0, 0, 0.55f));

        /// <summary>A face with thick edges, lit from the top left so it sticks out. Sunk, it's lit the other way and looks pushed in.</summary>
        public static void Bevel(Rect area, Color face, bool sunk = false)
        {
            Fill(area, face);
            Color light = Color.Lerp(face, Palette.Ink, 0.42f), dark = Palette.Bg;
            var (topLeft, bottomRight) = sunk ? (dark, light) : (light, dark);
            Fill(new Rect(area.x, area.y, area.width, Edge), topLeft);
            Fill(new Rect(area.x, area.y, Edge, area.height), topLeft);
            Fill(new Rect(area.x, area.yMax - Edge, area.width, Edge), bottomRight);
            Fill(new Rect(area.xMax - Edge, area.y, Edge, area.height), bottomRight);
        }

        /// <summary>A thin flat border, for something that doesn't stick out.</summary>
        public static void Outline(Rect area, Color color, float thick = Edge)
        {
            Fill(new Rect(area.x, area.y, area.width, thick), color);
            Fill(new Rect(area.x, area.yMax - thick, area.width, thick), color);
            Fill(new Rect(area.x, area.y, thick, area.height), color);
            Fill(new Rect(area.xMax - thick, area.y, thick, area.height), color);
        }

        /// <summary>A panel, with a title bar if it has a title. Gives back the space inside it.</summary>
        public static Rect Panel(Rect area, string title = null)
        {
            Shadow(area, Drop + 2);
            Bevel(area, Palette.Panel);
            var inside = new Rect(area.x + Edge + 8, area.y + Edge + 8, area.width - Edge * 2 - 16, area.height - Edge * 2 - 16);
            if (title == null) return inside;
            var bar = new Rect(area.x + Edge + 3, area.y + Edge + 3, area.width - Edge * 2 - 6, 26);
            Fill(bar, Palette.Line);
            for (float y = bar.y + 5; y < bar.yMax - 4; y += 4) Fill(new Rect(bar.x + 30, y, bar.width - 36, 1), Palette.Panel2); // the stripes on an old title bar
            Bevel(new Rect(bar.x + 6, bar.y + 6, 14, 14), Palette.Pink);
            float wide = Measure(title, 15, true).x + 16;
            Fill(new Rect(bar.x + 30, bar.y, wide, bar.height), Palette.Line);
            Text(new Rect(bar.x + 38, bar.y, wide, bar.height), title, 15, Palette.Ink, TextAnchor.MiddleLeft, true);
            return new Rect(inside.x, bar.yMax + 8, inside.width, inside.yMax - bar.yMax - 8);
        }

        /// <summary>
        /// A button, the same on every menu. It lights up under the pointer, and is pushed in while it's held down. On is for the one
        /// that's picked, and main is for the one thing a screen is for. A faded one says why when it's pointed at, if it's told. If
        /// there's a picture for it in Resources/Menu, it shows that and says what it is only when pointed at. Key is the key that
        /// does the same thing, shown on the button.
        /// </summary>
        public static void Button(Rect area, string label, int size = 20, bool on = false, bool faded = false, string icon = null, bool main = false, string why = null, string key = null)
        {
            bool over = Over(area, label, faded);
            var look = faded ? Look.Disabled : on ? Look.Picked : over && Keys.ClickHeld ? Look.Pressed : main ? over ? Look.MainHover : Look.Main : over ? Look.Hover : Look.Normal;
            var picture = Icon(icon);
            Face(area, label, look, size, picture, key);
            if (faded && why != null && area.Contains(Pointer)) (_tip, _tipBy) = (why, area);
            else if (over && picture) (_tip, _tipBy) = (label, area);
        }

        /// <summary>A picture from Resources/Menu, by the end of its name: "undo" for icon_undo. Null if there isn't one.</summary>
        public static Texture2D Icon(string name) => name == null ? null : Picture("icon_" + name);

        /// <summary>A picture from Resources/Menu, by its whole name. Null if there isn't one.</summary>
        public static Texture2D Picture(string name)
        {
            if (!Icons.ContainsKey(name)) Icons[name] = Resources.Load<Texture2D>("Menu/" + name);
            return Icons[name] ? Icons[name] : null;
        }

        /// <summary>Draws one of them, tinted.</summary>
        public static void Draw(Rect area, string name, Color tint)
        {
            if (!(Picture(name) is { } picture)) return;
            var was = GUI.color;
            GUI.color = tint * was;
            GUI.DrawTexture(area, picture);
            GUI.color = was;
        }

        /// <summary>The same, by the middle of it and how wide it is.</summary>
        public static void Draw(Vector2 middle, float side, string name, Color tint) => Draw(new Rect(middle.x - side / 2, middle.y - side / 2, side, side), name, tint);

        /// <summary>Draws something turned around a spot, clockwise. GUIUtility's own way of doing it gets lost when the screen's been scaled.</summary>
        public static void Turned(Vector2 about, float degrees, System.Action draw)
        {
            var was = GUI.matrix;
            GUI.matrix = was * Matrix4x4.Translate(about) * Matrix4x4.Rotate(Quaternion.Euler(0, 0, degrees)) * Matrix4x4.Translate(-about);
            draw();
            GUI.matrix = was;
        }

        /// <summary>
        /// How a button looks, whatever the pointer's doing. Buttons draw themselves with it. With both, a picture goes at the left
        /// with the word beside it; otherwise a picture stands in for the word. The tint is for one that isn't its look's usual color.
        /// </summary>
        public static void Face(Rect area, string label, Look look, int size = 20, Texture picture = null, string key = null, bool both = false, Color? tint = null)
        {
            Color ink = Palette.Ink;
            var at = area;
            switch (look)
            {
                case Look.Normal: Shadow(area, 3); Bevel(area, Palette.Panel2); break;
                case Look.Hover: Shadow(area, 3); Bevel(area, Palette.Line); ink = Palette.Pink; break;
                case Look.Pressed: Bevel(area, Palette.Bg, true); at.position += Vector2.one * 1.5f; break;
                case Look.Picked: Bevel(area, Palette.Pink, true); ink = Palette.Bg; at.position += Vector2.one; break;
                case Look.Disabled: Fill(area, Palette.Panel); Outline(area, Palette.Line); ink = Palette.Faint; break;
                case Look.Main: Shadow(area, 3); Bevel(area, Palette.Pink); ink = Palette.Bg; break;
                case Look.MainHover: Shadow(area, 3); Bevel(area, Color.Lerp(Palette.Pink, Palette.Ink, 0.4f)); ink = Palette.Bg; break;
            }
            ink = tint ?? ink;
            if (key != null)
            {
                float wide = KeyCaps.Wide(key, KeyTall);
                KeyCaps.Draw(new Vector2(at.xMax - wide - 6, at.center.y), KeyTall, key, new Color(1, 1, 1, look is Look.Disabled ? 0.3f : 1));
                at.width -= wide + 6;
            }
            if (!picture)
            {
                while (key != null && size > 11 && Measure(label, size, true).x > at.width - 12) size--; // the key takes some of the room
                Plain(at, label, size, ink, TextAnchor.MiddleCenter, true);
                return;
            }
            float side = Mathf.Min(at.width, at.height) - 14;
            var old = GUI.color;
            GUI.color = ink;
            if (both && !string.IsNullOrEmpty(label))
            {
                float wide = Measure(label, size, true).x, left = at.center.x - (side + 8 + wide) / 2;
                GUI.DrawTexture(new Rect(left, at.center.y - side / 2, side, side), picture, ScaleMode.ScaleToFit);
                GUI.color = old;
                Plain(new Rect(left + side + 8, at.y, wide + 4, at.height), label, size, ink, TextAnchor.MiddleLeft, true);
                return;
            }
            GUI.DrawTexture(new Rect(at.center.x - side / 2, at.center.y - side / 2, side, side), picture, ScaleMode.ScaleToFit);
            GUI.color = old;
        }

        /// <summary>A tab like a file folder's. The one that's on joins up with the panel under it.</summary>
        public static void Tab(Rect area, string label, bool on, int size = 15, Texture picture = null)
        {
            bool over = !on && Over(area, label);
            if (!on) area = new Rect(area.x, area.y + 4, area.width, area.height - 4);
            Fill(area, on ? Palette.Panel : Palette.Panel2);
            var light = Color.Lerp(on ? Palette.Panel : Palette.Panel2, Palette.Ink, 0.42f);
            Fill(new Rect(area.x, area.y, area.width, Edge), light);
            Fill(new Rect(area.x, area.y, Edge, area.height), light);
            Fill(new Rect(area.xMax - Edge, area.y, Edge, area.height), Palette.Bg);
            if (!on) Fill(new Rect(area.x, area.yMax - Edge, area.width, Edge), Color.Lerp(Palette.Panel, Palette.Ink, 0.42f)); // the panel's top edge, which the one that's on covers up
            if (on) Fill(new Rect(area.x + Edge, area.y + Edge, area.width - Edge * 2, 3), Palette.Pink);
            var ink = on ? Palette.Ink : over ? Palette.Pink : Palette.Dim;
            if (!picture)
            {
                Plain(area, label, size, ink, TextAnchor.MiddleCenter, true);
                return;
            }
            float side = Mathf.Min(area.width, area.height) - 12;
            var old = GUI.color;
            GUI.color = ink;
            GUI.DrawTexture(new Rect(area.center.x - side / 2, area.center.y - side / 2 + 1, side, side), picture, ScaleMode.ScaleToFit);
            GUI.color = old;
            if (over) (_tip, _tipBy) = (label, area);
        }

        /// <summary>A price on a tag, in gold, or in red if it can't be paid. Left is where it starts. Gives back how wide it was.</summary>
        public static float Price(Vector2 left, int dollars, bool cantPay = false, int size = 14) =>
            PriceTag(left, "$" + dollars.ToString("n0", System.Globalization.CultureInfo.InvariantCulture), cantPay ? Palette.Red : Palette.Gold, size);

        /// <summary>The same tag, with whatever else it says on it.</summary>
        public static float PriceTag(Vector2 left, string text, Color color, int size)
        {
            var tag = new Rect(left.x, left.y, Measure(text, size, true).x + 22, size + 10);
            Shadow(tag, 2);
            Fill(tag, color);
            Fill(new Rect(tag.x + 5, tag.center.y - 2, 4, 4), Palette.Bg); // where the string goes through
            Plain(new Rect(tag.x + 12, tag.y, tag.width - 12, tag.height), text, size, Palette.Bg, TextAnchor.MiddleCenter, true);
            return tag.width;
        }

        /// <summary>A problem, in a box. Gives back how tall it was.</summary>
        public static float Warning(Rect area, string text, int size = 15) => Note(area, text, Palette.Red, "!", size);

        /// <summary>A note in a box, with a colored mark down the side: red for a problem, green for good news. Gives back how tall it was.</summary>
        public static float Note(Rect area, string text, Color mark, string sign = null, int size = 15)
        {
            Dress(size, false);
            _style.wordWrap = true;
            float tall = Mathf.Max(area.height, _style.CalcHeight(new GUIContent(text), area.width - 48) + 12);
            _style.wordWrap = false;
            var box = new Rect(area.x, area.y, area.width, tall);
            Fill(box, Palette.Panel2);
            Outline(box, Palette.Line, 1);
            Fill(new Rect(box.x, box.y, 4, box.height), mark);
            if (sign != null)
            {
                var badge = new Rect(box.x + 12, box.y + 7, 20, 20);
                Bevel(badge, mark);
                Plain(badge, sign, 14, Palette.Bg, TextAnchor.MiddleCenter, true);
            }
            Plain(new Rect(box.x + (sign != null ? 40 : 14), box.y + 6, box.width - (sign != null ? 48 : 22), box.height - 12), text, size, Palette.Ink, TextAnchor.UpperLeft, false, true);
            return tall;
        }

        /// <summary>How big some words come out, at this size, with the text size in Settings.</summary>
        public static Vector2 Measure(string text, int size, bool bold = false)
        {
            Dress(size, bold);
            return _style.CalcSize(new GUIContent(text));
        }

        /// <summary>A tip for something that isn't a button, when the pointer's on it.</summary>
        public static void TipOver(Rect area, string text)
        {
            if (area.Contains(Pointer)) (_tip, _tipBy) = (text, area);
        }

        /// <summary>
        /// What the thing under the pointer is, drawn over everything else, once the pointer's stayed on it a moment. Whatever draws
        /// last calls this.
        /// </summary>
        public static void Tip()
        {
            if (_tip == null)
            {
                if (Time.frameCount - _tipSeen > 1) _tipFor = Rect.zero;
                return;
            }
            _tipSeen = Time.frameCount;
            if (_tipBy != _tipFor) (_tipFor, _tipSince) = (_tipBy, Time.unscaledTime);
            if (Time.unscaledTime - _tipSince >= TipWait) DrawTip(_tip, _tipBy);
            _tip = null;
        }

        /// <summary>Asks for a tip by something, which shows once the pointer's stayed on it a moment.</summary>
        public static void TipFor(Rect by, string text) => (_tip, _tipBy) = (text, by);

        /// <summary>A tip by something: cream, like a sticky note, with dark writing.</summary>
        public static void DrawTip(string text, Rect by)
        {
            float wide = Measure(text, 15).x + 22;
            var at = new Rect(Mathf.Clamp(by.center.x - wide / 2, 4, Width - wide - 8), by.y > 40 ? by.y - 34 : by.yMax + 6, wide, 28);
            Shadow(at, 3);
            Fill(at, Palette.Ink);
            Outline(at, Palette.Bg);
            Plain(at, text, 15, Palette.Bg, TextAnchor.MiddleCenter);
        }

        /// <summary>Dark writing, for on paper.</summary>
        public static void Print(Rect rect, string text, int size, TextAnchor anchor)
        {
            Dress(size, false);
            (_style.alignment, _style.fontStyle) = (anchor, FontStyle.Italic);
            _style.normal.textColor = new Color(0.12f, 0.12f, 0.16f);
            GUI.Label(rect, text, _style);
        }

        /// <summary>Writing with no shadow under it, for on a button or a tag.</summary>
        public static void Plain(Rect rect, string text, int size, Color color, TextAnchor anchor = TextAnchor.UpperLeft, bool bold = false, bool wrap = false)
        {
            Dress(size, bold);
            (_style.alignment, _style.wordWrap) = (anchor, wrap);
            _style.normal.textColor = color;
            GUI.Label(rect, text, _style);
            _style.wordWrap = false;
        }

        /// <summary>How tall some words come out when they wrap at this width.</summary>
        public static float TallnessOf(string text, float width, int size, bool bold = false)
        {
            Dress(size, bold);
            _style.wordWrap = true;
            float tall = _style.CalcHeight(new GUIContent(text), width);
            _style.wordWrap = false;
            return tall;
        }

        /// <summary>An arrow made of steps, like on an old screen. Way is 1 for up, -1 for down.</summary>
        public static void Arrow(Rect area, int way, Color color)
        {
            float step = Mathf.Max(2, Mathf.Round(area.height / 8));
            int rows = Mathf.Max(2, Mathf.FloorToInt(area.height / step / 1.6f));
            float top = area.center.y - rows * step / 2;
            for (int i = 0; i < rows; i++)
            {
                float wide = step * (2 * (way > 0 ? i : rows - 1 - i) + 2);
                Fill(new Rect(area.center.x - wide / 2, top + i * step, wide, step), color);
            }
        }

        public static void Text(Rect rect, string text, int size, Color color, TextAnchor anchor = TextAnchor.UpperLeft, bool bold = false)
        {
            Dress(size, bold);
            _style.alignment = anchor;
            _style.normal.textColor = new Color(0, 0, 0, color.a * 0.7f);
            // It falls less far from small writing, or it's a second copy next to the first.
            float by = Mathf.Min(1.5f, _style.fontSize * 0.06f);
            GUI.Label(new Rect(rect.x + by, rect.y + by, rect.width, rect.height), text, _style);
            _style.normal.textColor = color;
            GUI.Label(rect, text, _style);
        }

        /// <summary>Small writing right on top of the world, with a dark edge all the way around, so it can be read against snow or the sky.</summary>
        public static void Edged(Rect rect, string text, int size, Color color, TextAnchor anchor = TextAnchor.UpperLeft, bool bold = false)
        {
            Dress(size, bold);
            _style.alignment = anchor;
            _style.normal.textColor = new Color(0, 0, 0, color.a * 0.6f);
            const float by = 0.7f;
            for (int i = 0; i < 4; i++) GUI.Label(new Rect(rect.x + (i % 2 == 0 ? by : -by), rect.y + (i < 2 ? by : -by), rect.width, rect.height), text, _style);
            _style.normal.textColor = color;
            GUI.Label(rect, text, _style);
        }
    }
}
