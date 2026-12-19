using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WhileYouWereOut.Play
{
    /// <summary>Something at home that's easier to read up close: the cork board, and the tape shelf. Esc still pauses.</summary>
    public abstract class DeskScreen : MonoBehaviour
    {
        const float BackspaceDelay = 0.35f, BackspaceEvery = 0.04f;

        struct Button
        {
            public Rect Area;
            public string Label;
            public Action Press;
        }

        readonly List<Button> _buttons = new List<Button>();
        Keyboard _listeningTo;
        Action<string> _written;
        float _backspace;
        int _pausedOn = -9;

        protected OnlineHouse Home;
        protected bool Busy { get; private set; }
        protected string Message = "";
        protected string Typed { get; private set; }
        protected bool Writing => _written != null;
        protected string Typing => Typed + (Time.unscaledTime % 1 < 0.5f ? "|" : " ");

        public bool Done { get; protected set; }

        void OnDestroy() => StopWriting();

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
                Message = e is Online.Refused ? e.Message : "Can't reach the server.";
            }
            finally
            {
                Busy = false;
            }
        }

        protected void Write(string now, Action<string> then)
        {
            StopWriting();
            (Typed, _written, _listeningTo) = (now ?? "", then, Keyboard.current);
            if (_listeningTo != null) _listeningTo.onTextInput += Type;
        }

        protected void StopWriting()
        {
            if (_listeningTo != null) _listeningTo.onTextInput -= Type;
            (_listeningTo, _written) = (null, null);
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
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            if (keys == null || mouse == null) return;
            if (Writing)
            {
                if (keys.backspaceKey.wasPressedThisFrame || keys.backspaceKey.isPressed && Time.unscaledTime > _backspace)
                {
                    _backspace = Time.unscaledTime + (keys.backspaceKey.wasPressedThisFrame ? BackspaceDelay : BackspaceEvery);
                    if (Typed.Length > 0) Typed = Typed.Substring(0, Typed.Length - 1);
                }
                if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)
                {
                    var (then, text) = (_written, Typed);
                    StopWriting();
                    Sounds.PlayFlat("pen_write");
                    then(text);
                }
            }
            _buttons.Clear();
            LayOut();
            float wheel = mouse.scroll.y.ReadValue();
            if (wheel != 0) Scroll(-(int)Mathf.Sign(wheel));
            if (!mouse.leftButton.wasPressedThisFrame || Time.frameCount <= _pausedOn + 1) return;
            foreach (var b in _buttons)
            {
                if (!b.Area.Contains(Gui.Pointer)) continue;
                if (!Busy) b.Press();
                return;
            }
        }

        protected void Add(float x, float y, float w, string label, Action press) => _buttons.Add(new Button { Area = new Rect(x, y, w, 26), Label = label, Press = press });

        /// <summary>Adds the buttons, every frame.</summary>
        protected abstract void LayOut();
        protected abstract void Draw(float w);
        protected abstract void Scroll(int by);

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            Gui.Begin();
            Draw(Gui.Width);
            foreach (var b in _buttons)
            {
                bool over = !Busy && b.Area.Contains(Gui.Pointer);
                Gui.Fill(b.Area, over ? Gui.Accent : new Color(0.16f, 0.14f, 0.12f, 0.92f));
                Gui.Text(b.Area, b.Label, 14, over ? Color.black : Gui.Ink, TextAnchor.MiddleCenter, over);
            }
            if (Message != "") Gui.Text(new Rect(0, 684, Gui.Width, 24), Message, 17, Gui.Bad, TextAnchor.MiddleCenter, true);
        }

        /// <summary>The day and time it was where you are.</summary>
        protected static string Stamp(long at) => DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime.ToString("ddd, MMM d, h:mm tt");
    }
}
