using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>At the workbench: what comes along on the next job, and what stays here where it's safe.</summary>
    public sealed class PackingScreen : MonoBehaviour
    {
        const float RowHeight = 42;

        /// <summary>Under the last tool, however many there are.</summary>
        static float Below => 218 + Toolbelt.All.Length * RowHeight + 6;

        OnlineHouse _home;
        Action _moved;
        string _trouble;
        bool _busy;
        int _pausedOn = -9;

        public bool Done { get; private set; }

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
            for (int i = 0; i < Toolbelt.All.Length; i++)
            {
                var tool = Toolbelt.All[i];
                float y = 218 + i * RowHeight;
                bool fits = Toolbelt.RoomTaken(purse.Belt) + tool.Room <= Toolbelt.Room;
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
                _trouble = e is Online.Refused ? e.Message : "Can't reach the server.";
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
            Gui.Text(new Rect(0, 140, w, 24), _trouble ?? "If you die, the homeowner keeps what's on your belt", 15, _trouble != null ? Gui.Bad : Gui.Dim, TextAnchor.MiddleCenter);
            Gui.Text(new Rect(x + 300, 176, 90, 24), "Bench", 15, Gui.Dim, TextAnchor.MiddleCenter);
            Gui.Text(new Rect(x + 480, 176, 120, 24), "Belt", 15, Gui.Dim, TextAnchor.MiddleCenter);
            for (int i = 0; i < Toolbelt.All.Length; i++)
            {
                var tool = Toolbelt.All[i];
                float y = 218 + i * RowHeight;
                ToolPictures.Draw(new Rect(x - 24, y - 2, 38, 38), tool.Id);
                Gui.Text(new Rect(x + 22, y - 6, 290, 24), tool.Name, 20, Gui.Ink, TextAnchor.MiddleLeft, true);
                Gui.Text(new Rect(x + 22, y + 17, 310, 24), tool.Blurb, 13, Gui.Dim);
                Gui.Text(new Rect(x + 320, y, 50, 34), Toolbelt.Count(purse.Bench, tool.Id).ToString(), 22, Gui.Ink, TextAnchor.MiddleCenter);
                Gui.Text(new Rect(x + 480, y, 120, 34), Toolbelt.Count(purse.Belt, tool.Id).ToString(), 22, Gui.Accent, TextAnchor.MiddleCenter, true);
            }

            // Room on the belt, with everything taking as many places as it's big.
            int taken = Toolbelt.RoomTaken(purse.Belt);
            for (int i = 0; i < Toolbelt.Room; i++)
                Gui.Fill(new Rect(w / 2 - 141 + i * 48, Below, 42, 12), i < taken ? Gui.Accent : new Color(1, 1, 1, 0.14f));
            Gui.Text(new Rect(0, Below + 18, w, 24), "Your crowbar always comes along, and it's free", 14, Gui.Dim, TextAnchor.MiddleCenter);
            foreach (var b in Buttons())
            {
                bool over = Gui.Over(b.area, b.label, !b.works);
                Gui.Fill(b.area, over ? Gui.Accent : new Color(1, 1, 1, b.works ? 0.12f : 0.04f));
                Gui.Text(b.area, b.label, 17, over ? Color.black : b.works ? Gui.Ink : Gui.Dim, TextAnchor.MiddleCenter, over);
            }
        }
    }
}
