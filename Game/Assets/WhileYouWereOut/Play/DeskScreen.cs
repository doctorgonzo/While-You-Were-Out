using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WhileYouWereOut.Play
{
    /// <summary>Something at home that's easier to read up close: the cork board, and the tape shelf. Esc still pauses.</summary>
    public abstract class DeskScreen : MonoBehaviour
    {

        struct Button
        {
            public Rect Area;
            public string Label;
            public Action Press;
            public Color? Face; // instead of the usual one
            public bool On;
            public string Icon; // these two are for the build menu's kind of button
            public bool Styled, Main, Bare;
        }

        readonly List<Button> _buttons = new List<Button>();
        bool _hearing;
        Action<string> _written;
        int _pausedOn = -9;

        protected OnlineHouse Home;
        protected bool Busy { get; private set; }
        protected string Message = "";
        protected string Typed { get; private set; }
        protected bool Writing => _written != null;
        protected string Typing => Typed + (Time.unscaledTime % 1 < 0.5f ? "|" : " ");

        public bool Done { get; protected set; }

        /// <summary>Esc: puts the pen down, or steps back. False if it isn't having it.</summary>
        public virtual bool Back()
        {
            if (Writing) StopWriting();
            else Done = true;
            return true;
        }

        protected virtual void OnDestroy() => StopWriting();

        /// <summary>Another screen's over this one, so it doesn't draw or take clicks.</summary>
        protected virtual bool IsCovered => false;

        /// <summary>One thing at a time with the server.</summary>
        protected async void Ask(Func<System.Threading.Tasks.Task> what)
        {
            if (Busy) return;
            Busy = true;
            try
            {
                await what();
                Message = "";
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                Message = Online.Explain(e);
            }
            finally
            {
                Busy = false;
            }
        }

        protected void Write(string now, Action<string> then)
        {
            StopWriting();
            (Typed, _written, _hearing) = (now ?? "", then, true);
            Keys.Typed += Type;
        }

        protected void StopWriting()
        {
            if (_hearing) Keys.Typed -= Type;
            (_hearing, _written) = (false, null);
        }

        void Type(char c)
        {
            if (!char.IsControl(c) && Typed.Length < Rules.Grudges.LongestName && Time.timeScale > 0) Typed += c;
        }

        void Update()
        {
            if (Time.timeScale == 0)
            {
                _pausedOn = Time.frameCount;
                return;
            }
            if (IsCovered) return;
            if (Writing)
            {
                if (Keys.Pasted is string pasted)
                    foreach (char c in pasted) Type(c);
                if (Keys.Backspace && Typed.Length > 0) Typed = Typed.Substring(0, Typed.Length - 1);
                if (Keys.Enter)
                {
                    var (then, text) = (_written, Typed);
                    StopWriting();
                    Sounds.PlayFlat("pen_write");
                    then(text);
                }
            }
            _buttons.Clear();
            LayOut();
            int wheel = Keys.Scroll;
            if (wheel != 0) Scroll(-wheel);
            if (!Keys.Click || Time.frameCount <= _pausedOn + 1) return;
            foreach (var b in _buttons)
            {
                if (!b.Area.Contains(Gui.Pointer)) continue;
                if (!Busy) b.Press();
                return;
            }
        }

        /// <summary>A patch of a color to pick.</summary>
        protected void AddColor(Rect area, Color color, bool on, Action press) => _buttons.Add(new Button { Area = area, Label = "", Press = press, Face = color, On = on });

        protected void Add(float x, float y, float w, string label, Action press) => _buttons.Add(new Button { Area = new Rect(x, y, w, 26), Label = label, Press = press });

        /// <summary>A button like the build menu's, with a picture from Resources/Menu beside the words. Main is for the one thing the screen's for.</summary>
        protected void AddStyled(Rect area, string label, string icon, Action press, bool main = false) =>
            _buttons.Add(new Button { Area = area, Label = label, Press = press, Icon = icon, Styled = true, Main = main });

        /// <summary>Somewhere to click that's already drawn. It only lights up.</summary>
        protected void AddBare(Rect area, string label, Action press) => _buttons.Add(new Button { Area = area, Label = label, Press = press, Bare = true });

        // An invite reaches you here too

        static Rect InviteBox(OnlineHouse.InviteText invite)
        {
            float wide = Gui.Measure(CrewHud.Asks(invite), 17, true).x + 256;
            return new Rect((Gui.Width - wide) / 2, 8, wide, 46);
        }

        protected void AddInvite(Passersby street, Action<bool> answer)
        {
            if (!street || street.Invite is not { } invite) return;
            var box = InviteBox(invite);
            void Say(bool yes)
            {
                street.DropInvite();
                answer(yes);
            }
            AddStyled(new Rect(box.xMax - 212, box.y + 7, 96, 32), "Yes", "prove", () => Say(true), true);
            AddStyled(new Rect(box.xMax - 108, box.y + 7, 96, 32), "No", "no", () => Say(false));
        }

        protected static void DrawInvite(Passersby street)
        {
            if (!street || street.Invite is not { } invite) return;
            var box = InviteBox(invite);
            Gui.Shadow(box);
            Gui.Bevel(box, Gui.Palette.Panel);
            Gui.Plain(new Rect(box.x + 20, box.y, box.width, box.height), CrewHud.Asks(invite), 17, Gui.Ink, TextAnchor.MiddleLeft, true);
        }

        /// <summary>The size to write something at so that it fits: the one that's wanted, or as much smaller as it takes.</summary>
        protected static int Fit(string text, float room, int size, bool bold = false)
        {
            while (size > 9 && Gui.Measure(text, size, bold).x > room) size--;
            return size;
        }

        /// <summary>Adds the buttons, every frame.</summary>
        protected abstract void LayOut();
        protected abstract void Draw(float w);
        protected abstract void Scroll(int by);

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || IsCovered) return;
            Gui.Begin();
            Paint();
        }

        /// <summary>All of it. In-game checks draw it into a picture with this.</summary>
        internal void Paint()
        {
            Draw(Gui.Width);
            foreach (var b in _buttons)
            {
                bool over = Gui.Over(b.Area, b.Label, Busy);
                if (b.Bare)
                {
                    if (over) Gui.Fill(b.Area, new Color(Gui.Accent.r, Gui.Accent.g * 0.7f, Gui.Accent.b * 0.8f, 0.4f));
                    continue;
                }
                if (b.Face is { } face)
                {
                    if (b.On || over) Gui.Fill(new Rect(b.Area.x - 3, b.Area.y - 3, b.Area.width + 6, b.Area.height + 6), b.On ? Gui.Ink : Gui.Dim);
                    Gui.Fill(b.Area, face);
                    continue;
                }
                if (b.Styled)
                {
                    var look = Busy ? Gui.Look.Disabled : over && Keys.ClickHeld ? Gui.Look.Pressed : b.Main ? over ? Gui.Look.MainHover : Gui.Look.Main : over ? Gui.Look.Hover : Gui.Look.Normal;
                    Gui.Face(b.Area, b.Label, look, Fit(b.Label, b.Area.width - (b.Icon == null ? 16 : 46), 15, true), Gui.Icon(b.Icon), both: true);
                    continue;
                }
                Gui.Fill(b.Area, over ? Gui.Accent : new Color(0.16f, 0.14f, 0.12f, 0.92f));
                Gui.Text(b.Area, b.Label, 14, over ? Color.black : Gui.Ink, TextAnchor.MiddleCenter, over);
            }
            if (Message != "") Gui.Text(new Rect(0, 684, Gui.Width, 24), Message, 17, Gui.Bad, TextAnchor.MiddleCenter, true);
        }

        /// <summary>The day and time it was where you are.</summary>
        protected static string Stamp(long at) => DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime.ToString("ddd, MMM d, h:mm tt");
    }
}
