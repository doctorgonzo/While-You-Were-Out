using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Your vault, your bank, what's in storage, and the day job. Opens over build mode.</summary>
    public sealed class MoneyScreen : MonoBehaviour
    {
        const int Rows = 15;
        const float RowHeight = 29;

        static readonly Color Back = new Color(0.05f, 0.055f, 0.08f, 0.96f);

        struct Button
        {
            public Rect Area;
            public string Label, Sure; // what to ask about first, if it takes a second click
            public bool Faded;
            public Action Press;
        }

        readonly List<Button> _buttons = new List<Button>();
        OnlineHouse _home;
        string _message = "", _sure; // and what the last click was, if it takes another one
        bool _bad, _busy;
        int _scroll, _pausedOn = -9;
        int _kind; // which kind of shop to build is showing

        /// <summary>The kinds you could build, leaving out any that's for sale up top already, so nothing's on here twice at two prices. (Issue 35)</summary>
        List<Business> Buildable
        {
            get
            {
                var forSale = _home.ShopsForSale.Take(ShopsShown).Select(lot => Business.On(lot)?.Id).ToHashSet();
                var kinds = Business.ToOpen.Where(k => !forSale.Contains(k.Id)).ToList();
                if (kinds.Count == 0) kinds = Business.ToOpen.ToList();
                _kind = Mathf.Clamp(_kind, 0, kinds.Count - 1);
                return kinds;
            }
        }

        // A shift at work
        List<(string question, string answer)> _tasks;
        List<string> _answers;
        DayJobKind _job;
        Texture2D _workplace;
        string _typed = "";
        float _began, _tryAgain;
        bool _hearing;

        public bool Done { get; private set; }

        /// <summary>Esc. False in the middle of a shift: walking out costs the pay, so that takes its own button.</summary>
        public bool PutAway()
        {
            if (_tasks != null) return false;
            return Done = true;
        }

        string _back;

        public static MoneyScreen Open(OnlineHouse home, string back = "Back to building")
        {
            var screen = new GameObject("Money").AddComponent<MoneyScreen>();
            (screen._home, screen._back) = (home, back);
            screen.Ask(async () =>
            {
                await home.RefreshPurse();
                await home.FindShops();
            });
            return screen;
        }

        void OnDestroy() => Listen(false);

        /// <summary>Does something with the server, one thing at a time, and says what went wrong if anything did.</summary>
        async void Ask(Func<System.Threading.Tasks.Task> what, string then = "", string sound = null, Func<string> after = null)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                await what();
                if (!this) return;
                if (sound != null) Sounds.PlayFlat(sound);
                _message = string.IsNullOrEmpty(_home.News) ? after?.Invoke() ?? then : _home.News;
                _bad = false;
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                _message = Online.Explain(e);
                _bad = true;
            }
            finally
            {
                _busy = false;
            }
        }

        void Move(string what, int amount) => Ask(() => _home.MoveMoney(what, null, amount), sound: "coins");

        // Work

        async System.Threading.Tasks.Task GoToWork(DayJobKind kind)
        {
            int seed = await _home.StartShift(kind);
            if (!this) return;
            _job = kind;
            _workplace = Resources.Load<Texture2D>("Jobs/" + (kind switch { DayJobKind.DataEntry => "job_data_entry", DayJobKind.Register => "job_register", _ => "job_filing" }));
            _tasks = DayJob.Shift(kind, seed);
            _answers = new List<string>();
            _typed = "";
            _began = Time.unscaledTime;
            Listen(true);
        }

        void Listen(bool on)
        {
            if (_hearing) Keys.Typed -= Type;
            _hearing = on;
            if (on) Keys.Typed += Type;
        }

        void Type(char c)
        {
            if (char.IsControl(c) || _typed.Length >= 60 || Time.timeScale == 0) return;
            _typed += c;
            Sounds.PlayFlat("typing");
        }

        void Work()
        {
            if (Keys.Backspace && _typed.Length > 0) _typed = _typed.Substring(0, _typed.Length - 1);
            if (_answers.Count == _tasks.Count)
            {
                // The server won't believe anyone's faster than this.
                if (_busy || Time.unscaledTime - _began < DayJob.FastestShift + 0.5f) return;
                if (Time.unscaledTime < _tryAgain) return;
                Ask(HandIn, $"That's ${DayJob.Pay:n0}. Same time tomorrow.", "cash_register");
                return;
            }
            if (!Keys.Enter || _typed.Trim() == "") return;
            if (DayJob.IsRight(_tasks[_answers.Count].answer, _typed))
            {
                _answers.Add(_typed.Trim());
                _message = "";
                Sounds.PlayFlat("plate_click");
            }
            else
            {
                _message = Grumble();
                _bad = true;
                Sounds.PlayFlat("boss_grumble");
            }
            _typed = "";
        }

        /// <summary>The answers are kept until the server's had them, and it tries again if it can't be reached.</summary>
        async System.Threading.Tasks.Task HandIn()
        {
            try
            {
                await _home.FinishShift(_answers.ToArray());
            }
            catch (Exception e) when (Online.Unreachable(e))
            {
                _tryAgain = Time.unscaledTime + 4;
                throw;
            }
            catch
            {
                if (this) EndShift(); // it won't have them, now or later
                throw;
            }
            if (this) EndShift();
        }

        static string Grumble()
        {
            var lines = new[]
            {
                "Wrong. Do it again.", "Is this how you did it at your last job?", "Corporate is going to hear about this.", "No. Again.",
                "My nephew could do this, and he's nine.", "We talked about this at your review.", "That's coming out of the pizza party.",
            };
            return lines[UnityEngine.Random.Range(0, lines.Length)];
        }

        void EndShift()
        {
            _tasks = null;
            Listen(false);
        }

        // Every frame

        void Update()
        {
            if (Time.timeScale == 0)
            {
                _pausedOn = Time.frameCount;
                return;
            }
            if (_tasks != null) Work();
            LayOut();
            int wheel = Keys.Scroll;
            if (wheel != 0) _scroll = Mathf.Clamp(_scroll - wheel * 2, 0, Mathf.Max(0, _home.Purse.Storage.Count - Rows));
            if (!Keys.Click || Time.frameCount <= _pausedOn + 1) return;
            string sure = _sure;
            _sure = null; // clicking anything else is a no
            foreach (var b in _buttons)
            {
                if (b.Faded || !b.Area.Contains(Gui.Pointer)) continue;
                if (b.Sure != null && b.Sure != sure) _sure = b.Sure;
                else b.Press();
                return;
            }
        }

        static float Left => Gui.Width / 2 - 560;

        void LayOut()
        {
            _buttons.Clear();
            void Add(float x, float y, float w, string label, Action press, bool faded = false, bool always = false, string sure = null) =>
                _buttons.Add(new Button { Area = new Rect(x, y, w, 26), Label = sure != null && sure == _sure ? "Sure?" : label, Sure = sure, Press = press, Faded = faded || _busy && !always });

            float x = Left;
            if (_tasks != null)
            {
                Add(Gui.Width / 2 - 70, 560, 140, "Walk out", () => { EndShift(); _message = "You told them where to stick it. No pay."; });
                return;
            }

            var purse = _home.Purse;
            Add(x, 640, 140, _back, () => Done = true, always: true);
            // Every button says where the money goes, so nobody sends it the wrong way. (Issue 36)
            void Amounts(float y, string what, string to, int most)
            {
                int i = 0;
                foreach (int amount in new[] { 100, 1000 })
                    Add(x + 108 * i++, y, 104, $"To {to} ${amount:n0}", () => Move(what, amount), amount > most);
                Add(x + 108 * i, y, 104, $"All to {to}", () => Move(what, most), most <= 0);
            }
            Amounts(246, "deposit", "bank", purse.Vault);
            Amounts(330, "withdraw", "vault", purse.Bank);
            if (purse.Debt > 0) Add(x, 448, 174, "Pay what you can", () => Move("repay", purse.Debt), purse.Cash <= 0);

            float row = 182;
            foreach (DayJobKind kind in Enum.GetValues(typeof(DayJobKind)))
            {
                Add(x + 800, row, 180, DayJob.NameOf(kind), () => Ask(() => GoToWork(kind)), _home.ShiftsLeft <= 0);
                row += 34;
            }
            for (int i = 0; i < Mathf.Min(ShopsShown, _home.ShopsForSale.Length); i++)
            {
                int lot = _home.ShopsForSale[i];
                var shop = Business.On(lot);
                Add(x + 1030, ShopRow + i * ShopApart, 90, $"${shop.Price:n0}", () => Ask(() => _home.BuyShop(lot), $"{shop.Name} is yours. Go by and have a look.", "cash_register"), purse.Cash < shop.Price, sure: "buy " + lot);
            }
            if (_home.Opened < 0)
            {
                // Twenty of them won't fit, so it's one at a time.
                var buildable = Buildable;
                var kind = buildable[_kind];
                int kinds = buildable.Count;
                // On the line under the name, so they never sit on it. (Issue 12)
                Add(x + 950, OpenRow + PayBelow, 36, "<", () => _kind = (_kind + kinds - 1) % kinds);
                Add(x + 990, OpenRow + PayBelow, 36, ">", () => _kind = (_kind + 1) % kinds);
                Add(x + 1030, OpenRow, 90, $"${kind.License:n0}", () => Ask(() => _home.OpenShop(kind.Id), "", "cash_register", () => $"The lot at {Neighborhood.AddressOfLot(_home.Opened)} is yours. Go and build a {kind.Name} on it."), purse.Cash < kind.License, sure: "build " + kind.Id);
            }
        }

        IEnumerable<(string id, int count)> Stored() =>
            _home.Purse.Storage.OrderByDescending(s => Shop.WorthOf(s.Key) * s.Value).ThenBy(s => s.Key).Skip(_scroll).Take(Rows).Select(s => (s.Key, s.Value));

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            Gui.Begin();
            float w = Gui.Width, x = Left;
            Gui.Fill(new Rect(0, 0, w, 720), Back);
            if (_tasks != null) DrawWork(w);
            else DrawMoney(x);
            foreach (var b in _buttons)
            {
                bool over = Gui.Over(b.Area, b.Label, b.Faded);
                Gui.Fill(b.Area, over ? Gui.Accent : new Color(1, 1, 1, b.Faded ? 0.04f : 0.12f));
                Gui.Text(b.Area, b.Label, 14, over ? Color.black : b.Faded ? Gui.Dim : Gui.Ink, TextAnchor.MiddleCenter, over);
            }
        }

        void DrawMoney(float x)
        {
            var purse = _home.Purse;
            void Title(float at, string text, float y = 138) => Gui.Text(new Rect(at, y, 400, 34), text, 24, Gui.Accent, bold: true);
            Gui.Text(new Rect(x, 60, 700, 50), "$" + purse.Cash.ToString("n0"), 44, Gui.Ink, bold: true);
            Gui.Text(new Rect(x + 320, 76, 800, 30), _message, 18, _bad ? Gui.Bad : Gui.Accent, bold: true);

            Title(x, "Money");
            Gui.Text(new Rect(x, 182, 300, 26), $"In your vault   ${purse.Vault:n0}", 18, Gui.Ink, bold: true);
            Gui.Text(new Rect(x, 208, 320, 22), "Burglars can take it", 14, Gui.Dim);
            Gui.Text(new Rect(x, 226, 320, 20), $"The bank keeps {Shop.BankFeePercent}%", 13, Gui.Dim);
            Gui.Text(new Rect(x, 292, 300, 26), $"In the bank   ${purse.Bank:n0}", 18, Gui.Ink, bold: true);
            Gui.Text(new Rect(x, 314, 320, 20), "Nobody can touch it", 14, Gui.Dim);
            if (purse.Debt > 0)
            {
                Gui.Text(new Rect(x, 392, 300, 26), $"You owe   ${purse.Debt:n0}", 18, Gui.Bad, bold: true);
                Gui.Text(new Rect(x, 418, 320, 20), $"It grows {Shop.DebtInterestPercent}% a real day. Half your pay goes on it", 14, Gui.Dim);
            }

            Title(x + 350, "Storage");
            Gui.Text(new Rect(x + 465, 138, 340, 34), "Sell it by phone", 14, Gui.Dim, TextAnchor.MiddleLeft);
            float row = 182;
            foreach (var (id, count) in Stored())
            {
                Gui.Text(new Rect(x + 350, row, 160, 26), $"{count} x {Shop.NameOf(id)}", 16, Gui.Ink, TextAnchor.MiddleLeft);
                Gui.Text(new Rect(x + 500, row, 86, 26), $"${Shop.WorthOf(id):n0} each", 14, Gui.Dim, TextAnchor.MiddleRight);
                row += RowHeight;
            }
            if (purse.Storage.Count == 0) Gui.Text(new Rect(x + 350, row, 330, 26), "Nothing in here. What you steal ends up here,", 15, Gui.Dim);
            if (purse.Storage.Count == 0) Gui.Text(new Rect(x + 350, row + 20, 330, 26), "once it's out of the van.", 15, Gui.Dim);
            else if (purse.Storage.Count > Rows) Gui.Text(new Rect(x + 350, row + 4, 330, 24), $"{purse.Storage.Count} kinds of thing. Scroll for the rest", 14, Gui.Dim);

            Title(x + 800, "Day job");
            Gui.Text(new Rect(x + 800, 292, 340, 24), _home.ShiftsLeft > 0 ? $"${DayJob.Pay:n0} a shift, {_home.ShiftsLeft} left today, real time" : "No more shifts today, real time", 16, Gui.Ink);
            Gui.Text(new Rect(x + 800, 316, 340, 24), "Easy, dull, and always hiring", 14, Gui.Dim);

            DrawShops(x + 800);
            Title(x + 800, "Paycheck", 372);
            Gui.Text(new Rect(x + 800, 416, 340, 26), $"${_home.Paycheck + _home.NicePay:n0} a real day", 18, Gui.Ink, bold: true);
            Gui.Text(new Rect(x + 800, 444, 340, 22), _home.NicePay > 0 ? $"${_home.NicePay:n0} of it is for your nice things" + (_home.PaintCosts > 0 ? $", after ${_home.PaintCosts:n0} for graffiti" : "") : "It's more with nice things in a house you've proved", 14, Gui.Dim);
            if (_home.NicePay > 0)
            {
                int days = _home.CleanDays, left = NiceThings.BonusEvery - days % NiceThings.BonusEvery;
                Gui.Text(new Rect(x + 800, 464, 340, 22), days == 0 ? "It grows every real day you aren't robbed" : $"{days} real {(days == 1 ? "day" : "days")} without a robbery{(days < NiceThings.MostCleanDays ? ", and growing" : "")}", 14, Gui.Dim);
                Gui.Text(new Rect(x + 800, 484, 340, 22), $"Bonus in {left} real {(left == 1 ? "day" : "days")}", 14, Gui.Accent);
            }
        }

        const int ShopsShown = 2;
        // Each one for sale is two lines, its name and then what it pays, with the price beside the name. (Issue 12)
        const float ShopRow = 552, ShopApart = 44, PayBelow = 20, NameWidth = 225;
        float OpenRow => ShopRow + ShopApart * (_home.MyShop >= 0 ? 1 : Mathf.Min(ShopsShown, _home.ShopsForSale.Length)) + 6;

        /// <summary>The shop you bought and the one you opened, or the ones you could.</summary>
        void DrawShops(float x)
        {
            Gui.Text(new Rect(x, 518, 340, 34), "Shops", 24, Gui.Accent, bold: true);
            void Row(float y, string what, Color color) => Gui.Text(new Rect(x, y, 340, 24), what, 15, color, TextAnchor.MiddleLeft);
            void Mine(float y, Business shop, int takings) =>
                Row(y, takings >= shop.MostTakings ? $"{shop.Name}: ${takings:n0} there, and it's full" : $"{shop.Name}: ${takings:n0} there, ${shop.PerDay:n0} a real day", takings >= shop.MostTakings ? Gui.Bad : Gui.Ink);
            if (_home.MyShop >= 0) Mine(ShopRow, Business.On(_home.MyShop), _home.Takings);
            else for (int i = 0; i < Mathf.Min(ShopsShown, _home.ShopsForSale.Length); i++)
            {
                var shop = Business.On(_home.ShopsForSale[i]);
                ForSale(ShopRow + i * ShopApart, "Buy " + shop.Name, shop.PerDay);
            }
            if (_home.Opened >= 0 && _home.OpenedIsOpen) Mine(OpenRow, _home.OpenedKind, _home.OpenedTakings);
            else if (_home.Opened >= 0) Row(OpenRow, $"{_home.OpenedKind.Name}: not open yet, at {Neighborhood.AddressOfLot(_home.Opened)}", Gui.Ink);
            else
            {
                var kind = Buildable[_kind];
                ForSale(OpenRow, "Build a " + kind.Name, kind.PerDay);
            }

            void ForSale(float y, string what, int perDay)
            {
                Gui.Text(new Rect(x, y, NameWidth, 24), what, 15, Gui.Ink, TextAnchor.MiddleLeft);
                Gui.Text(new Rect(x, y + PayBelow, 145, 26), $"${perDay:n0} a real day", 13, Gui.Dim, TextAnchor.MiddleLeft);
            }
        }

        void DrawWork(float w)
        {
            if (_workplace)
            {
                GUI.DrawTexture(new Rect(0, 0, w, 720), _workplace, ScaleMode.ScaleAndCrop);
                Gui.Fill(new Rect(w / 2 - 360, 90, 720, 400), new Color(0, 0, 0, 0.55f));
            }
            Gui.Text(new Rect(0, 110, w, 40), DayJob.NameOf(_job), 30, Gui.Accent, TextAnchor.MiddleCenter, true);
            bool over = _answers.Count == _tasks.Count;
            Gui.Text(new Rect(0, 152, w, 28), over ? "Waiting for the clock..." : DayJob.HowTo(_job), 17, Gui.Dim, TextAnchor.MiddleCenter);
            for (int i = 0; i < _tasks.Count; i++)
                Gui.Fill(new Rect(w / 2 - _tasks.Count * 15 + i * 30, 200, 24, 6), i < _answers.Count ? Gui.Accent : new Color(1, 1, 1, 0.15f));
            if (!over)
            {
                Gui.Text(new Rect(0, 250, w, 90), _tasks[_answers.Count].question, 28, Gui.Ink, TextAnchor.MiddleCenter, true);
                Gui.Fill(new Rect(w / 2 - 300, 370, 600, 48), new Color(1, 1, 1, 0.1f));
                Gui.Text(new Rect(w / 2 - 300, 370, 600, 48), _typed + (Time.unscaledTime % 1 < 0.5f ? "|" : " "), 24, Gui.Ink, TextAnchor.MiddleCenter);
            }
            Gui.Text(new Rect(0, 440, w, 30), _message, 18, Gui.Bad, TextAnchor.MiddleCenter, true);
        }
    }
}
