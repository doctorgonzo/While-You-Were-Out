using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Sound, picture, how fast you look around, and every key. It goes over whatever opened it, from the start screen or
    /// the pause screen, and that waits until this is Done. Everything takes hold as it's changed.
    /// </summary>
    public sealed class SettingsScreen : MonoBehaviour
    {
        enum Tab { Sound, Picture, Looking, Keys }

        sealed class Slider
        {
            public Rect Bar;
            public string Setting;
            public float Least, Most, Step, Now;
        }

        sealed class Choice
        {
            public Rect Area;
            public string Label;
            public bool On, Faded;
            public Action Pick;
        }

        sealed class Cell
        {
            public Rect Area;
            public Keys.Row Row;
            public int Which; // the key, the other key, or the controller's button
            public bool Fixed, Clashes;
            public string Label;
        }

        const float Wide = 680, RowHigh = 52, KeyRow = 30, ListTop = 196, ListBottom = 598;
        static readonly string[] Places = { "Everywhere", "Out and about", "Build mode", "Watching tapes" };

        readonly List<Slider> _sliders = new List<Slider>();
        readonly List<Choice> _choices = new List<Choice>();
        readonly List<Cell> _cells = new List<Cell>();
        readonly List<(Rect area, string text, int size, Color color, TextAnchor anchor)> _words = new List<(Rect, string, int, Color, TextAnchor)>();
        readonly List<string> _notes = new List<string>(); // under the rows, one after another
        float _notesTop;
        Tab _tab;
        Slider _dragging;
        (Keys.Row row, int which)? _waiting;
        int _waitingSince, _opened, _scroll;
        string _trouble;

        public bool Done { get; private set; }

        public static SettingsScreen Open()
        {
            var screen = new GameObject("Settings").AddComponent<SettingsScreen>();
            screen._opened = Time.frameCount;
            return screen;
        }

        static float Left => Gui.Width / 2 - Wide / 2;

        void Say(Rect area, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft) => _words.Add((area, text, size, color, anchor));

        void Update()
        {
            if (Time.frameCount <= _opened) return;
            if (_waiting != null)
            {
                Listen();
                LayOut();
                return;
            }
            if (Keys.Pause)
            {
                Done = true;
                return;
            }
            LayOut();
            if (_dragging != null)
            {
                _dragging = _sliders.Find(s => s.Setting == _dragging.Setting) ?? _dragging; // the one laid out just now knows what it's set to
                if (Keys.ClickHeld) Drag(_dragging);
                else
                {
                    Settings.Save();
                    _dragging = null;
                }
                return;
            }
            if (_tab == Tab.Keys && Keys.Scroll is int turn && turn != 0) _scroll -= turn * 2;
            if (!Keys.Click) return;
            var at = Gui.Pointer;
            if (_choices.Find(c => c.Area.Contains(at) && !c.Faded) is { } choice)
                choice.Pick();
            else if (_sliders.Find(s => new Rect(s.Bar.x - 10, s.Bar.y - 16, s.Bar.width + 20, s.Bar.height + 32).Contains(at)) is { } slider) Drag(_dragging = slider);
            else if (_cells.Find(c => c.Area.Contains(at) && !c.Fixed) is { } cell) (_waiting, _waitingSince) = ((cell.Row, cell.Which), Time.frameCount);
        }

        void Drag(Slider slider)
        {
            float value = Mathf.Lerp(slider.Least, slider.Most, Mathf.InverseLerp(slider.Bar.x, slider.Bar.xMax, Gui.Pointer.x));
            value = Mathf.Round(value / slider.Step) * slider.Step;
            if (!Mathf.Approximately(value, slider.Now)) Settings.Set(slider.Setting, value, keep: false);
        }

        /// <summary>Whatever's pressed next is the new key. Esc leaves it be, and Delete takes the key off.</summary>
        void Listen()
        {
            var (row, which) = _waiting.Value;
            if (Keys.Pause)
            {
                _waiting = null;
                return;
            }
            if (Time.frameCount <= _waitingSince) return;
            bool none = Keyboard.current != null && Keyboard.current.deleteKey.wasPressedThisFrame;
            if (which == 2)
            {
                if (none) Keys.Change(row, row.First, row.Second, null);
                else if (Keys.AnyButtonDown(out var button)) Keys.Change(row, row.First, row.Second, button);
                else return;
            }
            else
            {
                Press pressed = default;
                if (!none && !Keys.AnyKeyDown(out pressed)) return;
                if (which == 0) Keys.Change(row, pressed, row.Second.Equals(pressed) ? default : row.Second, row.Pad);
                else Keys.Change(row, row.First, row.First.Equals(pressed) ? default : pressed, row.Pad);
            }
            Sounds.PlayFlat("switch_flip");
            _waiting = null;
        }

        void LayOut()
        {
            _sliders.Clear();
            _choices.Clear();
            _cells.Clear();
            _words.Clear();
            _notes.Clear();
            _trouble = null;
            float w = Gui.Width, x = Left, y = 176;
            string[] tabs = { "Sound", "Picture", "Looking around", "Keys" };
            for (int i = 0; i < tabs.Length; i++)
            {
                var tab = (Tab)i;
                _choices.Add(new Choice { Area = new Rect(x + i * (Wide / 4), 96, Wide / 4 - 6, 40), Label = tabs[i], On = _tab == tab, Pick = () => (_tab, _scroll) = (tab, 0) });
            }

            void Slide(string name, string setting, float least, float most, float step, float now, string shown)
            {
                Say(new Rect(x, y, 250, RowHigh), name, 19, Gui.Ink);
                _sliders.Add(new Slider { Bar = new Rect(x + 270, y + RowHigh / 2 - 5, 300, 10), Setting = setting, Least = least, Most = most, Step = step, Now = now });
                Say(new Rect(x + 590, y, 90, RowHigh), shown, 18, Gui.Accent);
                y += RowHigh;
            }
            void Choose(string name, params (string label, bool on, Action pick)[] options)
            {
                Say(new Rect(x, y, 250, RowHigh), name, 19, Gui.Ink);
                float each = 410f / options.Length;
                for (int i = 0; i < options.Length; i++)
                    _choices.Add(new Choice { Area = new Rect(x + 270 + i * each, y + 7, each - 6, RowHigh - 14), Label = options[i].label, On = options[i].on, Pick = options[i].pick });
                y += RowHigh;
            }
            string Percent(float share) => Mathf.RoundToInt(share * 100) + "%";

            switch (_tab)
            {
                case Tab.Sound:
                    Slide("Everything", "volume", 0, 1, 0.05f, Settings.Volume, Percent(Settings.Volume));
                    Slide("What people do", "volume.noises", 0, 1, 0.05f, Settings.Noises, Percent(Settings.Noises));
                    Slide("Outdoors and indoors", "volume.surroundings", 0, 1, 0.05f, Settings.Surroundings, Percent(Settings.Surroundings));
                    Slide("TV, tapes, and music", "volume.shows", 0, 1, 0.05f, Settings.Shows, Percent(Settings.Shows));
                    Slide("Radios", "volume.radios", 0, 1, 0.05f, Settings.Radios, Percent(Settings.Radios));
                    _notes.Add("Footsteps, doors, and alarms are under \"What people do\". You'll want to hear those.");
                    break;
                case Tab.Picture:
                    Choose("Screen", ("Full screen", !Settings.Windowed, () => Settings.Set("window", null)), ("Window", Settings.Windowed, () => Settings.Set("window", "yes")));
                    Choose("Detail", Enumerable.Range(0, 4).Select(i => (((Settings.Detail)i).ToString(), (int)Settings.Quality == i, (Action)(() => Settings.Set("detail", i)))).ToArray());
                    Choose("Frame limit", new[] { 0, 30, 60, 120, Settings.AnyFrames }.Select(most => (most > 0 ? most.ToString() : most == 0 ? "Screen" : "None", Settings.MostFrames == most, (Action)(() => Settings.Set("fps", most != 0 ? most.ToString() : null)))).ToArray());
                    Slide("How wide you see", "view", 60, 100, 1, Settings.FieldOfView, Mathf.RoundToInt(Settings.FieldOfView) + "°");
                    Choose("Writing", new[] { ("Small", 0.9f), ("Usual", 1f), ("Large", 1.15f), ("Larger", 1.3f) }
                        .Select(size => (size.Item1, Mathf.Approximately(Settings.TextSize, size.Item2), (Action)(() => Settings.Set("text", size.Item2)))).ToArray());
                    Choose("Speed and connection", ("Hide", !ConnectionNote.IsOn, () => Settings.Set(ConnectionNote.Setting, null)), ("Show", ConnectionNote.IsOn, () => Settings.Set(ConnectionNote.Setting, "yes")));
                    Choose("If the game breaks", ("Tell the makers", !CrashReports.IsOff, () => CrashReports.Allow(true)), ("Keep quiet", CrashReports.IsOff, () => CrashReports.Allow(false)));
                    Choose("For bug reports", ("Keep last 10 s", !Replay.IsOff, () => Replay.Allow(true)), ("Keep nothing", Replay.IsOff, () => Replay.Allow(false)));
                    _notes.Add("If it breaks, we're told what broke and what sort of PC it was on. Never who you are.");
                    break;
                case Tab.Looking:
                    Slide("Mouse", "look.mouse", 0.2f, 3, 0.05f, Settings.MouseSpeed, Settings.MouseSpeed.ToString("0.00") + "×");
                    Slide("Controller stick", "look.stick", 0.2f, 3, 0.05f, Settings.StickSpeed, Settings.StickSpeed.ToString("0.00") + "×");
                    Choose("Up and down", ("Usual", !Settings.FlipsLook, () => Settings.Set("look.flip", null)), ("Flipped", Settings.FlipsLook, () => Settings.Set("look.flip", "yes")));
                    Choose("View while driving", ("Stays put", !Settings.Centers, () => Settings.Set("look.center", null)), ("Re-centers", Settings.Centers, () => Settings.Set("look.center", "yes")));
                    if (Settings.Centers) Slide("Re-center speed", "look.center.speed", 0.2f, 3, 0.05f, Settings.CenterSpeed, Settings.CenterSpeed.ToString("0.00") + "×");
                    break;
                case Tab.Keys:
                    LayOutKeys(x);
                    break;
            }

            _notesTop = y + 8;
            bool keys = _tab == Tab.Keys;
            _choices.Add(new Choice { Area = new Rect(x, 650, 220, 44), Label = keys ? "The usual keys" : "The usual settings", Pick = () =>
            {
                if (keys) Keys.AllUsual();
                else Settings.ForgetAllBut("key.");
            } });
            _choices.Add(new Choice { Area = new Rect(x + Wide - 160, 650, 160, 44), Label = "Back", Pick = () => Done = true });
        }

        void LayOutKeys(float x)
        {
            Say(new Rect(x + 262, 150, 130, 24), "Key", 14, Gui.Dim, TextAnchor.MiddleCenter);
            Say(new Rect(x + 398, 150, 110, 24), "Or", 14, Gui.Dim, TextAnchor.MiddleCenter);
            Say(new Rect(x + 514, 150, 166, 24), "Controller", 14, Gui.Dim, TextAnchor.MiddleCenter);
            // Each place's keys under its name.
            var lines = new List<Keys.Row>();
            foreach (Keys.Place place in Enum.GetValues(typeof(Keys.Place)))
            {
                lines.Add(null);
                lines.AddRange(Keys.Rows.Where(r => r.Place == place && !r.Hidden));
            }
            int shown = Mathf.FloorToInt((ListBottom - ListTop) / KeyRow);
            _scroll = Mathf.Clamp(_scroll, 0, Mathf.Max(0, lines.Count - shown));
            for (int i = 0, drawn = 0; i < lines.Count; i++)
            {
                var row = lines[i];
                if (i < _scroll || drawn >= shown) continue;
                float y = ListTop + drawn++ * KeyRow;
                if (row == null)
                {
                    var next = lines[i + 1].Place;
                    Say(new Rect(x, y, Wide, KeyRow), Places[(int)next], 15, Gui.Accent);
                    continue;
                }
                var clashes = Keys.Clashes(row).ToList();
                string taken = Keys.Taken(row);
                bool bad = clashes.Count > 0 || taken != null;
                if (bad && _trouble == null)
                    _trouble = taken != null ? $"{Keys.PadName(row)} is already for {taken} there, so \"{row.Name}\" won't work on it."
                        : $"\"{row.Name}\" and \"{clashes[0].Name}\" are on the same thing. Only one of them will work.";
                Say(new Rect(x + 14, y, 246, KeyRow), row.Name, 16, bad ? Gui.Bad : Gui.Ink);
                void Add(int which, float left, float wide, string label, bool isFixed)
                {
                    bool waiting = _waiting is { } w && w.row == row && w.which == which;
                    _cells.Add(new Cell { Area = new Rect(x + left, y + 2, wide, KeyRow - 4), Row = row, Which = which, Fixed = isFixed, Clashes = bad, Label = waiting ? "Press it now" : label });
                }
                Add(0, 262, 130, row.Fixed ?? row.First.Name, row.Fixed != null);
                Add(1, 398, 110, row.Fixed != null ? "" : row.Second.Name, row.Fixed != null);
                Add(2, 514, 166, Keys.PadName(row), row.Stick != null);
            }
            if (lines.Count > shown) Say(new Rect(x, ListBottom + 2, Wide, 20), _scroll + shown < lines.Count ? "More below. Scroll with the wheel, or the right stick." : "That's all of them.", 13, Gui.Dim, TextAnchor.MiddleCenter);
        }

        /// <summary>The biggest a label can be, up to this, without coming out the sides of its button. Larger writing needs it.</summary>
        static int Fits(string label, float wide, int size)
        {
            while (size > 9 && Gui.Measure(label, size, true).x > wide - 10) size--;
            return size;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return; // whoever opened it stops drawing until it's done
            Gui.Begin();
            float w = Gui.Width;
            Gui.Fill(new Rect(0, 0, w, 720), new Color(0.02f, 0.02f, 0.04f, 0.94f));
            Gui.Text(new Rect(0, 30, w, 50), "Settings", 34, Gui.Ink, TextAnchor.MiddleCenter, true);
            foreach (var (area, text, size, color, anchor) in _words) Gui.Text(area, text, size, color, anchor);
            float noteY = _notesTop;
            foreach (string note in _notes)
            {
                float tall = Gui.TallnessOf(note, Wide, 15); // two lines, with larger writing
                Gui.Plain(new Rect(Left, noteY, Wide, tall), note, 15, Gui.Dim, wrap: true);
                noteY += tall + 6;
            }
            foreach (var slider in _sliders)
            {
                float share = Mathf.InverseLerp(slider.Least, slider.Most, slider.Now);
                Gui.Fill(slider.Bar, new Color(1, 1, 1, 0.14f));
                Gui.Fill(new Rect(slider.Bar.x, slider.Bar.y, slider.Bar.width * share, slider.Bar.height), Gui.Accent);
                Gui.Fill(new Rect(slider.Bar.x + slider.Bar.width * share - 6, slider.Bar.y - 8, 12, slider.Bar.height + 16), slider == _dragging ? Color.white : Gui.Ink);
            }
            foreach (var choice in _choices) Gui.Button(choice.Area, choice.Label, Fits(choice.Label, choice.Area.width, choice.Area.height > 40 ? 18 : 16), choice.On, choice.Faded);
            foreach (var cell in _cells)
            {
                if (cell.Fixed) Gui.Text(cell.Area, cell.Label, 15, Gui.Dim, TextAnchor.MiddleCenter);
                else Gui.Button(cell.Area, cell.Label, Fits(cell.Label, cell.Area.width, 15), cell.Label == "Press it now");
            }
            if (_tab != Tab.Keys) return;
            string under = _waiting != null ? $"{Keys.PauseName} leaves it as it is.     Delete takes it off." : _trouble;
            if (under != null) Gui.Text(new Rect(0, 618, w, 24), under, 15, _waiting != null ? Gui.Ink : Gui.Bad, TextAnchor.MiddleCenter, true);
        }
    }
}
