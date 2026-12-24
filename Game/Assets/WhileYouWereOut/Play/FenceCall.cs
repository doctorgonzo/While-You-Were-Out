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
        const int Rows = 12, GoodSale = 200;
        const int ToolRows = 9; // as many as fit above Hang up, with the scroll hint under them
        const float Top = 200, ToolRow = 43, RowHeight = 30, DialTime = 1.6f, RingTime = 4;

        static readonly string[] Hello = { "Yeah?", "Who gave you this number? Never mind. What've you got?", "Talk.", "Make it quick. I'm eating.", "It's you again. Good. Go on." },
            Empty = { "You called me with nothing? Nothing?", "Call me when you've got something.", "I don't do small talk." },
            Cheap = { "That's garbage, but it's my kind of garbage.", "For that? Fine. I'm being nice.", "My mother has one of those. Hers works.", "Leave it by the door." },
            Good = { "Now we're talking.", "Very nice. I never saw it.", "Somebody's going to miss that. Not my problem.", "Pleasure. Don't write anything down." },
            Supplies = { "It's on your bench. Don't ask how.", "Never been used. Not by anyone you know.", "You didn't get that from me.", "Careful with that. Or don't be." };

        struct Button
        {
            public Rect Area;
            public string Label, Sure; // what to ask about first, if it takes a second click
            public bool Faded, Lit;
            public Action Press;
        }

        readonly List<Button> _buttons = new List<Button>();
        OnlineHouse _home;
        Action _sold;
        string _line = "";
        float _began;
        int _scroll, _toolScroll, _pausedOn = -9, _made;
        string _sure; // what the last click was, if it takes another one
        bool _busy, _answered, _bad, _rang, _buying;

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

        /// <summary>He has six noises: two interested, two not, one insulted, and goodbye.</summary>
        static void Mumble(int first, int last) => Sounds.PlayFlat("fence_mumble_0" + UnityEngine.Random.Range(first, last + 1));

        void Say(string line)
        {
            (_line, _bad) = (line, false);
            if (Array.IndexOf(Empty, line) >= 0) Mumble(5, 5);
            else if (Array.IndexOf(Cheap, line) >= 0) Mumble(3, 4);
            else Mumble(1, 2);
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
                Sounds.PlayFlat(worth >= GoodSale ? "cash_register" : "coins");
                _sold();
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                (_line, _bad) = (e is Online.Refused ? e.Message : "The line went dead. " + Online.Explain(e), true);
            }
            finally
            {
                _busy = false;
            }
        }

        int Worth => _home.Purse.Storage.Sum(s => Shop.WorthOf(s.Key) * s.Value);

        /// <summary>Everything in storage, once they've said they're sure.</summary>
        async void SellEverything()
        {
            if (_busy) return;
            _busy = true;
            int before = Worth;
            try
            {
                await _home.MoveMoney("sellall", null, 1);
                if (!this) return;
                int worth = before - Worth; // he leaves whatever's still in the house burglars see
                _made += worth;
                _scroll = 0;
                Say(_home.Purse.Storage.Count > 0 ? "The rest's still in your house. Prove the new one first." : Any(worth >= GoodSale ? Good : Cheap));
                Sounds.PlayFlat(worth >= GoodSale ? "cash_register" : "coins");
                _sold();
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                (_line, _bad) = (e is Online.Refused ? e.Message : "The line went dead. " + Online.Explain(e), true);
            }
            finally
            {
                _busy = false;
            }
        }

        async void Buy(Tool tool)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                await _home.MoveMoney("buy", tool.Id, 1);
                if (!this) return;
                _made -= tool.Price;
                Say(Any(Supplies));
                Sounds.PlayFlat("cash_register");
                _sold();
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                (_line, _bad) = (e is Online.Refused ? e.Message : "The line went dead. " + Online.Explain(e), true);
            }
            finally
            {
                _busy = false;
            }
        }

        async void BuyDrone() => await BuyForGood("drone", Shop.DronePrice, "Careful with that. I don't do refunds.");

        async void BuyDisguise() => await BuyForGood("disguise", Shop.DisguisePrice, "Look bored and carry a clipboard. Nobody ever asks.");

        /// <summary>It goes straight on the van. If that doesn't work out, it's there to pick with the rest of the paint.</summary>
        async void BuyPearl()
        {
            if (!await BuyForGood("pearl", Shop.PearlPrice, "It's on the van. Park it where people can see it.")) return;
            var (home, job, voice) = (Skins.AtHome, Skins.OnJob, Skins.PickedVoice);
            try
            {
                await _home.PickOutfits(home, job, Outfits.PearlVan, voice);
                Skins.Wear(home, job, Outfits.PearlVan, voice);
                StreetPlayer.Repaint();
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (this) Say("It's yours. Put it on with your outfits.");
            }
        }

        async void BuyRack() => await BuyForGood("rack", Shop.RackPrice, "Bolted in. Now you can bring the good stuff.");

        async System.Threading.Tasks.Task<bool> BuyForGood(string what, int price, string line)
        {
            if (_busy) return false;
            _busy = true;
            try
            {
                await _home.MoveMoney(what, null, 1);
                if (!this) return true;
                _made -= price;
                Say(line);
                Sounds.PlayFlat("cash_register");
                return true;
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                (_line, _bad) = (e is Online.Refused ? e.Message : "The line went dead. " + Online.Explain(e), true);
                return false;
            }
            finally
            {
                _busy = false;
            }
        }

        public void HangUp()
        {
            if (Done) return;
            if (_answered) Mumble(6, 6);
            Sounds.PlayFlat("phone_hangup", _answered ? 0.9f : 0);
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
                _buying = _home.Purse.Storage.Count == 0;
                Say(Any(_home.Purse.Storage.Count == 0 ? Empty : Hello));
            }
            LayOut();
            int wheel = Keys.Scroll;
            if (wheel != 0 && _buying) _toolScroll = Mathf.Clamp(_toolScroll - wheel, 0, Mathf.Max(0, ForSale().Count - ToolRows));
            else if (wheel != 0) _scroll = Mathf.Clamp(_scroll - wheel * 2, 0, Mathf.Max(0, _home.Purse.Storage.Count - Rows));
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

        const string All = "everything";

        static float Left => Gui.Width / 2 - 260;

        sealed class ForSaleRow
        {
            public string Picture, Name, Blurb, Sure;
            public int Price;
            public bool CantBuy;
            public Action Buy; // null if it's yours for good already
        }

        /// <summary>Everything on the Buy tools list, top to bottom.</summary>
        List<ForSaleRow> ForSale()
        {
            var rows = Toolbelt.All.Select(tool =>
            {
                int have = Toolbelt.Count(_home.Purse.Bench, tool.Id) + Toolbelt.Count(_home.Purse.Belt, tool.Id);
                return new ForSaleRow
                {
                    Picture = tool.Id, Name = tool.Name + (have > 0 ? $"   (you have {have})" : ""), Blurb = tool.Blurb, Price = tool.Price, Buy = () => Buy(tool),
                    CantBuy = tool.Price > _home.Purse.Cash || Toolbelt.Count(_home.Purse.Bench, tool.Id) >= Toolbelt.MostOwned,
                };
            }).ToList();
            rows.Add(new ForSaleRow { Picture = Shop.Drone, Name = "Drone", Blurb = "Looks in upstairs windows. Yours for good", Price = Shop.DronePrice, Sure = "drone",
                Buy = _home.Purse.HasDrone ? null : BuyDrone, CantBuy = Shop.DronePrice > _home.Purse.Cash });
            rows.Add(new ForSaleRow { Picture = Shop.Disguise, Name = "Utility uniform", Blurb = "Get let in while they're home. Good until you're caught in it", Price = Shop.DisguisePrice,
                Buy = _home.Purse.HasDisguise ? null : BuyDisguise, CantBuy = Shop.DisguisePrice > _home.Purse.Cash });
            // For whoever's got everything else. (0.9)
            rows.Add(new ForSaleRow { Picture = Outfits.PearlVan, Name = "Pearl paint for the van", Blurb = "Changes color as you walk around it. Yours for good", Price = Shop.PearlPrice, Sure = "pearl",
                Buy = _home.Purse.HasPearl ? null : BuyPearl, CantBuy = Shop.PearlPrice > _home.Purse.Cash });
            rows.Add(new ForSaleRow { Picture = ToolPictures.Rack, Name = "Tool rack for the van", Blurb = $"Room for {Toolbelt.RackRoom} on your belt, not {Toolbelt.Room}. Yours for good", Price = Shop.RackPrice, Sure = "rack",
                Buy = _home.Purse.HasRack ? null : BuyRack, CantBuy = Shop.RackPrice > _home.Purse.Cash });
            return rows;
        }

        IEnumerable<(string id, int count)> Offers() =>
            _home.Purse.Storage.OrderByDescending(s => Shop.WorthOf(s.Key)).ThenBy(s => s.Key).Skip(_scroll).Take(Rows).Select(s => (s.Key, s.Value));

        void LayOut()
        {
            _buttons.Clear();
            _buttons.Add(new Button { Area = new Rect(Gui.Width / 2 - 70, 648, 140, 28), Label = "Hang up", Press = HangUp });
            if (!_answered) return;
            _buttons.Add(new Button { Area = new Rect(Gui.Width / 2 - 146, 152, 140, 28), Label = "Sell", Press = () => _buying = false, Lit = !_buying });
            _buttons.Add(new Button { Area = new Rect(Gui.Width / 2 + 6, 152, 140, 28), Label = "Buy tools", Press = () => _buying = true, Lit = _buying });
            float row = Top;
            if (_buying)
            {
                foreach (var item in ForSale().Skip(_toolScroll).Take(ToolRows))
                {
                    if (item.Buy != null) _buttons.Add(new Button { Area = new Rect(Left + 446, row + 6, 74, 28), Label = item.Sure != null && item.Sure == _sure ? "Sure?" : "Buy", Press = item.Buy, Sure = item.Sure, Lit = item.Sure != null && item.Sure == _sure, Faded = _busy || item.CantBuy });
                    row += ToolRow;
                }
                return;
            }
            if (_home.Purse.Storage.Count > 0)
                _buttons.Add(new Button { Area = new Rect(Gui.Width / 2 - 110, 604, 220, 32), Label = _sure == All ? "Sure?" : $"Sell everything, ${Worth:n0}", Press = SellEverything, Sure = All, Faded = _busy, Lit = _sure == All });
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
                Gui.Text(new Rect(0, 124, w, 26), $"${_home.Purse.Cash:n0}" + (_made > 0 ? $"     ${_made:n0} from this call" : _made < 0 ? $"     ${-_made:n0} spent on this call" : ""), 17, Gui.Accent, TextAnchor.MiddleCenter, true);
                float row = Top;
                if (_buying)
                {
                    var all = ForSale();
                    foreach (var item in all.Skip(_toolScroll).Take(ToolRows))
                    {
                        ToolPictures.Draw(new Rect(x - 30, row, 42, 42), item.Picture);
                        Gui.Text(new Rect(x + 26, row, 300, 26), item.Name, 17, Gui.Ink, TextAnchor.MiddleLeft);
                        Gui.Text(new Rect(x + 26, row + 22, 380, 20), item.Blurb, 13, Gui.Dim, TextAnchor.MiddleLeft);
                        bool owned = item.Buy == null;
                        Gui.Text(new Rect(x + (owned ? 400 : 340), row + 6, owned ? 120 : 92, 28), owned ? "You have one" : $"${item.Price:n0}", 17, owned ? Gui.Dim : Gui.Accent, TextAnchor.MiddleRight);
                        row += ToolRow;
                    }
                    if (all.Count > ToolRows)
                        Gui.Text(new Rect(0, row + 2, w, 22), _toolScroll + ToolRows < all.Count ? "Scroll for more" : "Scroll back up for the rest", 14, Gui.Dim, TextAnchor.MiddleCenter);
                }
                else foreach (var (id, count) in Offers())
                {
                    Gui.Text(new Rect(x, row, 220, 26), $"{count} x {Shop.NameOf(id)}", 17, Gui.Ink, TextAnchor.MiddleLeft);
                    Gui.Text(new Rect(x + 220, row, 136, 26), $"${Shop.WorthOf(id):n0} each", 15, Gui.Dim, TextAnchor.MiddleRight);
                    row += RowHeight;
                }
                if (!_buying && _home.Purse.Storage.Count > Rows) Gui.Text(new Rect(0, row + 6, w, 24), $"{_home.Purse.Storage.Count} kinds of thing. Scroll for the rest", 14, Gui.Dim, TextAnchor.MiddleCenter);
            }
            foreach (var b in _buttons)
            {
                bool over = Gui.Over(b.Area, b.Label, b.Faded);
                Gui.Fill(b.Area, over || b.Lit ? Gui.Accent : new Color(1, 1, 1, b.Faded ? 0.04f : 0.12f));
                Gui.Text(b.Area, b.Label, 14, over || b.Lit ? Color.black : b.Faded ? Gui.Dim : Gui.Ink, TextAnchor.MiddleCenter, over || b.Lit);
            }
        }
    }
}
