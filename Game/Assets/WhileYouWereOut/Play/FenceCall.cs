using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>On the phone with the man who buys things and never gives his name.</summary>
    public sealed class FenceCall : MonoBehaviour
    {
        const int Rows = 13, GoodSale = 200;
        const float RowHeight = 30, DialTime = 1.2f, RingTime = 3;

        static readonly string[] Hello = { "Yeah?", "Who gave you this number? Never mind. What've you got?", "Talk.", "Make it quick. I'm eating.", "It's you again. Good. Go on." },
            Empty = { "You called me with nothing? Nothing?", "Call me when you've got something.", "I don't do small talk." },
            Cheap = { "That's garbage, but it's my kind of garbage.", "For that? Fine. I'm being nice.", "My mother has one of those. Hers works.", "Leave it by the door." },
            Good = { "Now we're talking.", "Very nice. I never saw it.", "Somebody's going to miss that. Not my problem.", "Pleasure. Don't write anything down." };

        struct Button
        {
            public Rect Area;
            public string Label;
            public bool Faded;
            public Action Press;
        }

        readonly List<Button> _buttons = new List<Button>();
        OnlineHouse _home;
        Action _sold;
        string _line = "";
        float _began;
        int _scroll, _pausedOn = -9, _made;
        bool _busy, _answered, _bad, _rang;

        public bool Done { get; private set; }

        public static FenceCall Open(OnlineHouse home, Action sold)
        {
            var call = new GameObject("Phone call").AddComponent<FenceCall>();
            (call._home, call._sold, call._began) = (home, sold, Time.unscaledTime);
            Sounds.PlayFlat("phone_pickup");
            Sounds.PlayFlat("phone_dial", 0.3f);
            return call;
        }

        static string Any(string[] lines) => lines[UnityEngine.Random.Range(0, lines.Length)];

        void Say(string line)
        {
            (_line, _bad) = (line, false);
            Sounds.PlayFlat("fence_mumble");
        }

        async void Sell(string id, int count)
        {
            if (_busy) return;
            _busy = true;
            int worth = Shop.WorthOf(id) * count;
            try
            {
                await _home.MoveMoney("sell", id, count);
                if (!this) return;
                _made += worth;
                _scroll = Mathf.Clamp(_scroll, 0, Mathf.Max(0, _home.Purse.Storage.Count - Rows));
                Say(Any(worth >= GoodSale ? Good : Cheap));
                Sounds.PlayFlat("cash_register");
                _sold();
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                (_line, _bad) = (e is Online.Refused ? e.Message : "The line went dead. Can't reach the server.", true);
            }
            finally
            {
                _busy = false;
            }
        }

        void HangUp()
        {
            Sounds.PlayFlat("phone_hangup");
            Done = true;
        }

        void Update()
        {
            if (Done) return;
            if (Time.timeScale == 0)
            {
                _pausedOn = Time.frameCount;
                return;
            }
            float since = Time.unscaledTime - _began;
            if (!_rang && since > DialTime)
            {
                _rang = true;
                Sounds.PlayFlat("phone_ringing");
            }
            if (!_answered && since > DialTime + RingTime)
            {
                _answered = true;
                Say(Any(_home.Purse.Storage.Count == 0 ? Empty : Hello));
            }
            LayOut();
            var mouse = Mouse.current;
            if (mouse == null) return;
            float wheel = mouse.scroll.y.ReadValue();
            if (wheel != 0) _scroll = Mathf.Clamp(_scroll - (int)Mathf.Sign(wheel) * 2, 0, Mathf.Max(0, _home.Purse.Storage.Count - Rows));
            if (!mouse.leftButton.wasPressedThisFrame || Time.frameCount <= _pausedOn + 1) return;
            foreach (var b in _buttons)
            {
                if (b.Faded || !b.Area.Contains(Gui.Pointer)) continue;
                b.Press();
                return;
            }
        }

        static float Left => Gui.Width / 2 - 260;

        IEnumerable<(string id, int count)> Offers() =>
            _home.Purse.Storage.OrderByDescending(s => Shop.WorthOf(s.Key)).ThenBy(s => s.Key).Skip(_scroll).Take(Rows).Select(s => (s.Key, s.Value));

        void LayOut()
        {
            _buttons.Clear();
            _buttons.Add(new Button { Area = new Rect(Gui.Width / 2 - 70, 640, 140, 28), Label = "Hang up", Press = HangUp });
            if (!_answered) return;
            float row = 190;
            foreach (var (id, count) in Offers())
            {
                _buttons.Add(new Button { Area = new Rect(Left + 370, row, 70, 26), Label = "Sell 1", Press = () => Sell(id, 1), Faded = _busy });
                _buttons.Add(new Button { Area = new Rect(Left + 446, row, 74, 26), Label = "Sell all", Press = () => Sell(id, count), Faded = _busy });
                row += RowHeight;
            }
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || Done) return;
            Gui.Begin();
            float w = Gui.Width, x = Left;
            Gui.Fill(new Rect(x - 40, 60, 600, 630), new Color(0.05f, 0.055f, 0.08f, 0.9f));
            string line = _bad ? _line : _answered ? $"\"{_line}\"" : _rang ? "It's ringing..." : "Dialing...";
            Gui.Text(new Rect(0, 84, w, 34), line, 22, _bad ? Gui.Bad : _answered ? Gui.Ink : Gui.Dim, TextAnchor.MiddleCenter, true);
            if (_answered)
            {
                Gui.Text(new Rect(0, 124, w, 26), $"${_home.Purse.Cash:n0}" + (_made > 0 ? $"     ${_made:n0} from this call" : ""), 17, Gui.Accent, TextAnchor.MiddleCenter, true);
                float row = 190;
                foreach (var (id, count) in Offers())
                {
                    Gui.Text(new Rect(x, row, 220, 26), $"{count} x {Shop.NameOf(id)}", 17, Gui.Ink, TextAnchor.MiddleLeft);
                    Gui.Text(new Rect(x + 220, row, 136, 26), $"${Shop.WorthOf(id):n0} each", 15, Gui.Dim, TextAnchor.MiddleRight);
                    row += RowHeight;
                }
                if (_home.Purse.Storage.Count > Rows) Gui.Text(new Rect(0, row + 6, w, 24), $"{_home.Purse.Storage.Count} kinds of thing. Scroll for the rest", 14, Gui.Dim, TextAnchor.MiddleCenter);
            }
            foreach (var b in _buttons)
            {
                bool over = !b.Faded && b.Area.Contains(Gui.Pointer);
                Gui.Fill(b.Area, over ? Gui.Accent : new Color(1, 1, 1, b.Faded ? 0.04f : 0.12f));
                Gui.Text(b.Area, b.Label, 14, over ? Color.black : b.Faded ? Gui.Dim : Gui.Ink, TextAnchor.MiddleCenter, over);
            }
        }
    }
}
