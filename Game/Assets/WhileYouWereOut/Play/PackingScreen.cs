using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>At the workbench: what comes along on the next job, and what stays here where it's safe.</summary>
    public sealed class PackingScreen : MonoBehaviour
    {
        const float RowHeight = 42, Top = 218;
        const int Shown = 9; // rows at once. The rest are a scroll away

        /// <summary>Under the last row there's room for.</summary>
        const float Below = Top + Shown * RowHeight + 6;

        OnlineHouse _home;
        Action _moved;
        string _trouble;
        bool _busy;
        int _pausedOn = -9;

        public bool Done { get; private set; }
        public void Back() => Done = true;

        // Tools, or snacks: only the kinds there are any of. (Issue 26)
        bool _onSnacks, _dragging;
        int _first; // the row at the top

        List<Tool> Rows
        {
            get
            {
                if (!_onSnacks) return new List<Tool>(Toolbelt.All);
                var purse = _home.Purse;
                return Toolbelt.Snacks.Where(t => Toolbelt.Count(purse.Bench, t.Id) + Toolbelt.Count(purse.Belt, t.Id) > 0).ToList();
            }
        }

        void Show(bool snacks) => (_onSnacks, _first) = (snacks, 0);

        static Rect Track => new Rect(Left + 610, Top, 10, Shown * RowHeight - 8);

        /// <summary>The part of the bar that slides, for this many rows.</summary>
        Rect Thumb(int rows)
        {
            float tall = Track.height * Shown / rows;
            return new Rect(Track.x, Track.y + (Track.height - tall) * _first / (rows - Shown), Track.width, tall);
        }

        /// <summary>The wheel, or dragging the bar. True while the bar has the pointer.</summary>
        bool Scroll()
        {
            int rows = Rows.Count, most = Math.Max(0, rows - Shown);
            _first = Mathf.Clamp(_first - Keys.Scroll, 0, most);
            if (most == 0 || !Keys.ClickHeld) _dragging = false;
            else if (Keys.Click && new Rect(Track.x - 6, Track.y, Track.width + 12, Track.height).Contains(Gui.Pointer)) _dragging = true;
            if (!_dragging) return false;
            float tall = Thumb(rows).height;
            _first = Mathf.Clamp(Mathf.RoundToInt((Gui.Pointer.y - Track.y - tall / 2) / (Track.height - tall) * most), 0, most);
            return true;
        }

        public static PackingScreen Open(OnlineHouse home, Action moved)
        {
            var screen = new GameObject("Packing").AddComponent<PackingScreen>();
            (screen._home, screen._moved) = (home, moved);
            return screen;
        }

        static float Left => Gui.Width / 2 - 300;

        IEnumerable<(Rect area, string label, bool works, Action press)> Buttons()
        {
            var purse = _home.Purse;
            yield return (new Rect(Left - 20, 172, 90, 30), "Tools", _onSnacks, () => Show(false));
            yield return (new Rect(Left + 76, 172, 90, 30), "Snacks", !_onSnacks, () => Show(true));
            var rows = Rows;
            for (int i = 0; i < Shown && _first + i < rows.Count; i++)
            {
                var tool = rows[_first + i];
                float y = Top + i * RowHeight;
                bool fits = tool.IsSnack ? Toolbelt.SnacksIn(purse.Belt) < Toolbelt.Pocket : Toolbelt.RoomTaken(purse.Belt) + tool.Room <= Toolbelt.Room;
                yield return (new Rect(Left + 392, y, 40, 34), "<", !_busy && Toolbelt.Count(purse.Belt, tool.Id) > 0, () => Move(tool, false));
                yield return (new Rect(Left + 438, y, 40, 34), ">", !_busy && fits && Toolbelt.Count(purse.Bench, tool.Id) > 0, () => Move(tool, true));
            }
            yield return (new Rect(Gui.Width / 2 - 70, Below + 52, 140, 32), "Done", true, () => Done = true);
        }

        async void Move(Tool tool, bool onBelt)
        {
            _busy = true;
            try
            {
                await _home.MoveMoney(onBelt ? "pack" : "unpack", tool.Id, 1);
                if (!this) return;
                _trouble = null;
                Sounds.PlayFlat("tool_switch");
                _moved();
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                _trouble = Online.Explain(e);
            }
            finally
            {
                _busy = false;
            }
        }

        void Update()
        {
            if (Done) return;
            if (Time.timeScale == 0)
            {
                _pausedOn = Time.frameCount;
                return;
            }
            if (Scroll()) return;
            if (!Keys.Click || Time.frameCount <= _pausedOn + 1) return;
            foreach (var b in Buttons())
            {
                if (!b.works || !b.area.Contains(Gui.Pointer)) continue;
                Sounds.PlayFlat("ui_click");
                b.press();
                return;
            }
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || Done) return;
            Gui.Begin();
            float w = Gui.Width, x = Left;
            var purse = _home.Purse;
            Gui.Fill(new Rect(x - 30, 90, 660, Below + 100 - 90), new Color(0.05f, 0.055f, 0.08f, 0.9f));
            Gui.Text(new Rect(0, 106, w, 34), "Pack for a job", 26, Gui.Ink, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(0, 140, w, 24), _trouble ?? "If you die, your tools stay in there. You get one trip back", 15, _trouble != null ? Gui.Bad : Gui.Dim, TextAnchor.MiddleCenter);
            Gui.Text(new Rect(x + 323, 176, 90, 24), "Bench", 15, Gui.Dim, TextAnchor.MiddleCenter);
            Gui.Text(new Rect(x + 480, 176, 120, 24), "Belt", 15, Gui.Dim, TextAnchor.MiddleCenter);
            var rows = Rows;
            if (_onSnacks && rows.Count == 0) Gui.Text(new Rect(x, 260, 600, 30), "Shops with food sell it over the counter", 17, Gui.Dim, TextAnchor.MiddleCenter);
            for (int i = 0; i < Shown && _first + i < rows.Count; i++)
            {
                var tool = rows[_first + i];
                float y = Top + i * RowHeight;
                ToolPictures.Draw(new Rect(x - 24, y - 2, 38, 38), tool.Id);
                Gui.Text(new Rect(x + 22, y - 6, 290, 24), tool.Name, 20, Gui.Ink, TextAnchor.MiddleLeft, true);
                Gui.Text(new Rect(x + 22, y + 17, 326, 24), tool.Blurb, 13, Gui.Dim);
                Gui.Text(new Rect(x + 343, y, 50, 34), Toolbelt.Count(purse.Bench, tool.Id).ToString(), 22, Gui.Ink, TextAnchor.MiddleCenter);
                Gui.Text(new Rect(x + 480, y, 120, 34), Toolbelt.Count(purse.Belt, tool.Id).ToString(), 22, Gui.Accent, TextAnchor.MiddleCenter, true);
            }
            if (rows.Count > Shown)
            {
                Gui.Fill(Track, new Color(1, 1, 1, 0.08f));
                Gui.Fill(Thumb(rows.Count), _dragging || Track.Contains(Gui.Pointer) ? Gui.Accent : new Color(1, 1, 1, 0.35f));
            }

            // Room on the belt, with everything taking as many places as it's big. The snack pocket's four of anything.
            int taken = _onSnacks ? Toolbelt.SnacksIn(purse.Belt) : Toolbelt.RoomTaken(purse.Belt), room = _onSnacks ? Toolbelt.Pocket : Toolbelt.Room;
            for (int i = 0; i < room; i++)
                Gui.Fill(new Rect(w / 2 - room * 24 + 3 + i * 48, Below, 42, 12), i < taken ? Gui.Accent : new Color(1, 1, 1, 0.14f));
            Gui.Text(new Rect(0, Below + 18, w, 24), _onSnacks ? "Your pocket holds four, of anything" : "Your crowbar always comes along, and it's free", 14, Gui.Dim, TextAnchor.MiddleCenter);
            foreach (var b in Buttons())
            {
                bool over = Gui.Over(b.area, b.label, !b.works);
                Gui.Fill(b.area, over ? Gui.Accent : new Color(1, 1, 1, b.works ? 0.12f : 0.04f));
                Gui.Text(b.area, b.label, 17, over ? Color.black : b.works ? Gui.Ink : Gui.Dim, TextAnchor.MiddleCenter, over);
            }
        }
    }
}
