using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>At the counter of a shop that's open, buying what it sells. It goes on your bench. (Issues 27 and 28)</summary>
    public sealed class StoreCounter : MonoBehaviour
    {
        const float Top = 170, Row = 46;

        static readonly string[] Thanks = { "Have a good one.", "Bag? No? Okay.", "Come back soon.", "That's everything? Great." };

        struct Button
        {
            public Rect Area;
            public string Label, Tip;
            public bool Faded;
            public Action Press;
        }

        readonly List<Button> _buttons = new List<Button>();
        OnlineHouse _home;
        Business _shop;
        int _lot, _pausedOn = -9;
        string _line = "";
        bool _busy, _bad;

        public bool Done { get; private set; }
        public void Back() => Done = true;

        public static StoreCounter Open(OnlineHouse home, Business shop, int lot)
        {
            var counter = new GameObject("Store counter").AddComponent<StoreCounter>();
            (counter._home, counter._shop, counter._lot) = (home, shop, lot);
            return counter;
        }

        async void Buy(Tool tool)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                await _home.MoveMoney("store", tool.Id, 1, _lot);
                if (!this) return;
                (_line, _bad) = (Thanks[UnityEngine.Random.Range(0, Thanks.Length)], false);
                Sounds.PlayFlat("cash_register");
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                (_line, _bad) = (Online.Explain(e), true);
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
            LayOut();
            if (!Keys.Click || Time.frameCount <= _pausedOn + 1) return;
            foreach (var b in _buttons)
            {
                if (b.Faded || !b.Area.Contains(Gui.Pointer)) continue;
                b.Press();
                return;
            }
        }

        static float Left => Gui.Width / 2 - 240;

        void LayOut()
        {
            _buttons.Clear();
            float row = Top;
            foreach (var tool in Toolbelt.SoldAt(_shop))
            {
                int price = Toolbelt.StorePrice(tool);
                _buttons.Add(new Button { Area = new Rect(Left + 400, row + 8, 74, 28), Label = "Buy", Tip = tool.Blurb, Press = () => Buy(tool), Faded = _busy || price > _home.Purse.Cash || Toolbelt.Count(_home.Purse.Bench, tool.Id) >= Toolbelt.MostOwned });
                row += Row;
            }
            _buttons.Add(new Button { Area = new Rect(Gui.Width / 2 - 70, row + 24, 140, 28), Label = "Done", Press = () => Done = true });
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || Done) return;
            Gui.Begin();
            float w = Gui.Width, x = Left;
            var sold = Toolbelt.SoldAt(_shop).ToList();
            Gui.Fill(new Rect(x - 40, 70, 560, Top - 70 + sold.Count * Row + 100), new Color(0.05f, 0.055f, 0.08f, 0.9f));
            Gui.Text(new Rect(0, 88, w, 34), _shop.Name, 24, Gui.Ink, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(0, 124, w, 26), _line != "" ? (_bad ? _line : $"\"{_line}\"") : $"${_home.Purse.Cash:n0}", 17, _bad ? Gui.Bad : _line != "" ? Gui.Ink : Gui.Accent, TextAnchor.MiddleCenter, true);
            float row = Top;
            foreach (var tool in sold)
            {
                int have = Toolbelt.Count(_home.Purse.Bench, tool.Id) + Toolbelt.Count(_home.Purse.Belt, tool.Id);
                ToolPictures.Draw(new Rect(x - 30, row, 42, 42), tool.Id);
                Gui.Text(new Rect(x + 26, row + 8, 260, 28), tool.Name + (have > 0 ? $"   ({have})" : ""), 17, Gui.Ink, TextAnchor.MiddleLeft);
                Gui.Text(new Rect(x + 290, row + 8, 100, 28), $"${Toolbelt.StorePrice(tool):n0}", 17, Gui.Accent, TextAnchor.MiddleRight);
                row += Row;
            }
            foreach (var b in _buttons)
            {
                bool over = Gui.Over(b.Area, b.Tip ?? b.Label, b.Faded);
                Gui.Fill(b.Area, over ? Gui.Accent : new Color(1, 1, 1, b.Faded ? 0.04f : 0.12f));
                Gui.Text(b.Area, b.Label, 14, over ? Color.black : b.Faded ? Gui.Dim : Gui.Ink, TextAnchor.MiddleCenter, over);
            }
        }
    }
}
