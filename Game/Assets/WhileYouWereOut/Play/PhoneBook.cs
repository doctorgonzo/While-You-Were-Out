using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The book that's beside every phone, and the call you make from it. Every number there is, by street, and nobody's name. Picking
    /// a phone up while it's ringing answers it instead. The server runs the calls. (docs/plan-phones.md, 0.8.11)
    /// </summary>
    public sealed class PhoneBook : DeskScreen
    {
        const float Wide = 880, Tall = 580, Top = 60, Margin = 24, Row = 29, TabWide = 146, TabTall = 32;
        const float CallWide = 920, CallTall = 590, LineTall = 34, LineGap = 6;
        const int Rows = 16, MostTabs = 16, Across = 3, Heard = 5; // the last is how many lines of the call are up at once
        const float LostAfter = 4, NoteFor = 4;
        static readonly Color Paper = new Color(0.93f, 0.9f, 0.8f), Ink = new Color(0.13f, 0.12f, 0.12f), Faded = new Color(0.45f, 0.42f, 0.37f),
            Cover = new Color(0.62f, 0.48f, 0.13f), Pen = new Color(0.12f, 0.2f, 0.55f), Red = new Color(0.68f, 0.1f, 0.1f);

        enum Stage { Book, Dialing, Ringing, Talking, Over }

        /// <summary>One line on a page: a heading, or a place and its number.</summary>
        sealed class Entry
        {
            public string Heading;
            public OnlineHouse.ListingText Place;
        }

        Neighborhood _street;
        int _place;
        Action _sold;
        List<List<Entry>> _pages; // null until the server's sent it
        readonly List<(string name, int page)> _tabs = new List<(string, int)>();
        static int _leftOpen; // it falls open where you had it last

        Stage _stage;
        OnlineHouse.ListingText _to; // null if they called you
        int _id, _heardUpTo;
        string _why = "", _note = "";
        float _noteAt = -99, _lastHeard;
        AudioSource _ringing; // what you hear while it rings at the other end
        bool _person, _paid, _dropped;
        readonly List<(string words, bool mine)> _said = new List<(string, bool)>();
        FenceCall _man;
        MoneyScreen _desk;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => (_leftOpen, _upOn) = (0, -9);

        static int _upOn = -9;

        /// <summary>There's a phone in your hand, or a book in front of you, as of this frame or the last.</summary>
        public static bool IsUp => Time.frameCount - _upOn <= 1;

        /// <summary>Picks up the phone at a place, as the rules number them. Sold is for when the man's bought something.</summary>
        public static PhoneBook Open(OnlineHouse home, Neighborhood street, int place, Action sold = null)
        {
            var screen = new GameObject("Phone book").AddComponent<PhoneBook>();
            (screen.Home, screen._street, screen._place, screen._sold) = (home, street, place, sold ?? (() => { }));
            if (street.Passersby && street.Passersby.Rings(place)) screen.Answer();
            else
            {
                Turn();
                screen.Read();
            }
            return screen;
        }

        static void Turn() => Sounds.PlayFlat(Sounds.IsRecorded("phone_book_page") ? "phone_book_page" : "photo_flip");
        bool IsPayphone => _place is Phones.Booth or Phones.Storage;

        // The book

        void Read()
        {
            if (Home == null) return; // only while it's being checked
            Ask(async () =>
            {
                var book = await Home.ReadPhoneBook();
                if (this) Show(book);
            });
        }

        /// <summary>Sorts it into pages. Every part starts on a new one.</summary>
        internal void Show(OnlineHouse.ListingText[] book)
        {
            _pages = new List<List<Entry>>();
            _tabs.Clear();
            void Part(string name, IEnumerable<OnlineHouse.ListingText> places, bool hasTab = true)
            {
                var all = places.ToList();
                if (all.Count == 0) return;
                if (hasTab) _tabs.Add((name, _pages.Count));
                for (int i = 0; i < all.Count; i += Rows - 1)
                {
                    var page = new List<Entry> { new Entry { Heading = name } };
                    page.AddRange(all.Skip(i).Take(Rows - 1).Select(p => new Entry { Place = p }));
                    _pages.Add(page);
                }
            }
            Part("Useful numbers", book.Where(p => p.to < 0 && p.to != Phones.TheMan));
            Part("Shops", book.Where(p => IsShop(p)).OrderBy(p => p.name, StringComparer.OrdinalIgnoreCase));
            var streets = book.Where(p => p.to >= 0 && !IsShop(p)).GroupBy(p => Road.StreetOfHouse(p.to / 2)).OrderBy(s => s.Key).ToList();
            for (int i = 0; i < streets.Count; i++)
                Part(Road.NameOf(streets[i].Key), streets[i].OrderBy(NumberOn).ThenBy(p => p.to), i < MostTabs - 3);
            Part("Notes", book.Where(p => p.to == Phones.TheMan));
            _leftOpen = Mathf.Clamp(_leftOpen, 0, LastSpread);
        }

        /// <summary>"The Pawn Shop, 105 Larceny Lane", where a house is only the address.</summary>
        static bool IsShop(OnlineHouse.ListingText place) => place.to >= 0 && !char.IsDigit(place.name[0]);

        static int NumberOn(OnlineHouse.ListingText house) => int.TryParse(house.name.Split(' ')[0], out int number) ? number : 0;

        /// <summary>The left page of the last two.</summary>
        int LastSpread => _pages == null ? 0 : Mathf.Max(0, (_pages.Count - 1) / 2 * 2);

        void GoTo(int page)
        {
            int to = Mathf.Clamp(page / 2 * 2, 0, LastSpread);
            if (to == _leftOpen) return;
            _leftOpen = to;
            Turn();
        }

        protected override void Scroll(int by)
        {
            if (_stage == Stage.Book && _pages != null) GoTo(_leftOpen + by * 2);
        }

        static Rect Book => new Rect((Gui.Width - Wide - TabWide) / 2, Top, Wide, Tall);
        static Rect PageAt(int side) => new Rect(Book.x + side * Wide / 2 + (side == 0 ? Margin : Margin * 0.8f), Book.y + 26, Wide / 2 - Margin * 1.8f, Tall - 52);
        static Rect RowAt(int side, int row) => new Rect(PageAt(side).x, PageAt(side).y + row * Row, PageAt(side).width, Row);

        // Calling

        /// <summary>Whether to say so somewhere if it fails. Nothing here waits on anything else, so a line can be said while another's going.</summary>
        async void Send(Func<Task> what, Action failed = null)
        {
            try
            {
                await what();
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (!this) return;
                (_note, _noteAt) = (Online.Explain(e), Time.unscaledTime);
                failed?.Invoke();
            }
        }

        void Begin(Stage stage, OnlineHouse.ListingText to)
        {
            (_stage, _to, _id, _why, _note, _person, _heardUpTo) = (stage, to, 0, "", "", false, 0);
            _said.Clear();
            _lastHeard = Time.unscaledTime;
        }

        void Dial(OnlineHouse.ListingText to)
        {
            Begin(Stage.Dialing, to);
            if (to.to != Phones.TheMan) // he's got his own
            {
                Sounds.PlayFlat("phone_pickup");
                Sounds.PlayFlat("phone_dial", 0.3f);
            }
            Send(async () =>
            {
                var (id, state) = await Home.Dial(to.to);
                if (!this)
                {
                    if (id != 0) await Home.HangUpPhone(); // they'd put it down already
                    return;
                }
                _lastHeard = Time.unscaledTime;
                if (_stage != Stage.Dialing || _to != to)
                {
                    if (id != 0) await Home.HangUpPhone();
                    return;
                }
                if (id != 0) (_id, _stage) = (id, state == "talking" ? Stage.Talking : Stage.Ringing);
                else if (state == "talking")
                {
                    if (IsPayphone) Coin();
                    if (to.to == Phones.TheMan) _man = FenceCall.Open(Home, _sold);
                    else _desk = MoneyScreen.Open(Home, "Hang up");
                }
                else
                {
                    (_stage, _why) = (Stage.Over, state);
                    Sounds.PlayFlat(state == "busy" ? "phone_busy" : "phone_out_of_service", 1);
                }
            }, () =>
            {
                Sounds.PlayFlat("phone_hangup");
                _stage = Stage.Book;
            });
        }

        void Coin()
        {
            _paid = true;
            Sounds.PlayFlat(Sounds.IsRecorded("payphone_coin") ? "payphone_coin" : "coins");
        }

        void Answer()
        {
            Begin(Stage.Talking, null);
            Sounds.PlayFlat("phone_pickup");
            Send(async () =>
            {
                int id = await Home.AnswerPhone(_place);
                if (this) (_id, _lastHeard) = (id, Time.unscaledTime);
                else await Home.HangUpPhone();
            }, () => (_stage, _why) = (Stage.Over, "stopped"));
        }

        /// <summary>Hears how the call's going from /street/here, the same as everything else out there.</summary>
        void Follow()
        {
            if (_id == 0 || _stage == Stage.Over) return;
            var call = _street && _street.Passersby ? _street.Passersby.Call : null;
            if (call == null || call.id != _id)
            {
                if (Time.unscaledTime - _lastHeard > LostAfter) (_stage, _why) = (Stage.Over, "dead");
                return;
            }
            Hear(call);
        }

        internal void Hear(OnlineHouse.CallText call)
        {
            (_lastHeard, _person) = (Time.unscaledTime, call.person);
            foreach (var said in call.said ?? Array.Empty<OnlineHouse.SpokenText>())
            {
                if (said.n <= _heardUpTo) continue;
                _heardUpTo = said.n;
                if (Phones.Words(said.what) is not { } words) continue; // from a newer server
                _said.Add((words, said.mine));
                if (_said.Count > Heard) _said.RemoveAt(0);
                if (!said.mine) Sounds.PlayMuffled(Voiced(said), 1); // it's down a phone line
            }
            if (call.state == "talking")
            {
                if (_stage == Stage.Ringing) Sounds.PlayFlat("phone_pickup");
                if (!_paid && IsPayphone && call.calling) Coin();
                _stage = Stage.Talking;
            }
            else if (call.state == "over")
            {
                (_stage, _why) = (Stage.Over, call.why);
                Sounds.PlayFlat("phone_hangup");
            }
        }

        /// <summary>"call_hello_a", or for somebody who isn't a player one voice for each place. A mumble until it's recorded.</summary>
        string Voiced(OnlineHouse.SpokenText said)
        {
            if (said.what == "dropped") return "phone_dropped";
            string voice = string.IsNullOrEmpty(said.voice) ? "abc"[Mathf.Abs(_to?.to ?? 0) % 3].ToString() : said.voice;
            return Sounds.IsRecorded(said.what + "_" + voice) ? said.what + "_" + voice : "fence_mumble_0" + (1 + said.n % 5);
        }

        void Speak(string line)
        {
            string mine = line + "_" + Skins.Voice;
            Sounds.PlayFlat(Sounds.IsRecorded(mine) ? mine : "wheel_pick");
            Send(() => Home.SayOnPhone(line));
        }

        void PutDown()
        {
            Sounds.PlayFlat("phone_hangup");
            // OnDestroy tells the server.
            Done = true;
        }

        void BackToBook()
        {
            (_stage, _note) = (Stage.Book, "");
            Turn();
            if (_pages == null) Read();
        }

        /// <summary>It's out of your hand and you didn't hang it up, so whoever's on the other end still hears the room. (The server cuts it off.)</summary>
        public void Drop()
        {
            _dropped = true;
            Sounds.PlayFlat("phone_dropped");
        }

        public override bool Back()
        {
            if (_man) _man.HangUp();
            else if (_desk) return _desk.PutAway();
            else if (_stage == Stage.Book) Done = true;
            else if (_stage == Stage.Over && _to != null) BackToBook();
            else PutDown();
            return true;
        }

        protected override bool IsCovered => _man || _desk;

        void LateUpdate()
        {
            _upOn = Time.frameCount;
            if (_man && _man.Done || _desk && _desk.Done)
            {
                if (_desk) Sounds.PlayFlat("phone_hangup");
                Done = true;
            }
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (_man) Destroy(_man.gameObject);
            if (_desk) Destroy(_desk.gameObject);
            if (Home != null) Leave(Home, _id != 0 && !_dropped && _stage != Stage.Over, _paid);
        }

        static async void Leave(OnlineHouse home, bool hangUp, bool paid)
        {
            try
            {
                if (hangUp) await home.HangUpPhone();
                if (paid) await home.RefreshPurse(); // there's a quarter gone
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                // The server hangs up by itself once they've walked off.
            }
        }

        // What's on the screen

        static Rect CallBox => new Rect((Gui.Width - CallWide) / 2, 64, CallWide, CallTall);

        protected override void LayOut()
        {
            Follow();
            // A loop, so that it stops the moment somebody picks up.
            if (_stage == Stage.Ringing && !_ringing)
            {
                _ringing = Sounds.FlatLoop("phone_ringing", transform);
                _ringing.volume = Sounds.Level("phone_ringing");
            }
            else if (_stage != Stage.Ringing && _ringing)
            {
                Destroy(_ringing.gameObject);
                _ringing = null;
            }
            if (_street) AddInvite(_street.Passersby, yes => Send(() => Home.AnswerInvite(yes)));
            if (_stage == Stage.Book)
            {
                AddStyled(new Rect(Book.x, 662, 130, 40), "Back", "go_out", () => Back());
                if (_pages == null) return;
                if (_leftOpen > 0) AddStyled(new Rect(Book.xMax - 230, 662, 110, 40), "Previous", null, () => GoTo(_leftOpen - 2));
                if (_leftOpen < LastSpread) AddStyled(new Rect(Book.xMax - 110, 662, 110, 40), "Next", null, () => GoTo(_leftOpen + 2));
                for (int i = 0; i < _tabs.Count; i++)
                {
                    int page = _tabs[i].page;
                    AddBare(TabAt(i), _tabs[i].name, () => GoTo(page));
                }
                for (int side = 0; side < 2 && _leftOpen + side < _pages.Count; side++)
                    for (int row = 0; row < _pages[_leftOpen + side].Count; row++)
                        if (_pages[_leftOpen + side][row].Place is { } place) AddBare(RowAt(side, row), place.number, () => Dial(place));
                return;
            }
            var box = CallBox;
            if (_stage == Stage.Over)
            {
                if (_to != null) AddStyled(new Rect(box.center.x - 170, box.yMax - 60, 160, 40), "Phone book", null, BackToBook, true);
                AddStyled(new Rect(box.center.x + (_to != null ? 10 : -80), box.yMax - 60, 160, 40), "Put it down", null, () => Done = true);
                return;
            }
            AddStyled(new Rect(box.xMax - 184, box.yMax - 60, 160, 40), "Hang up", null, PutDown, true);
            if (_stage != Stage.Talking || _to?.to == Phones.Police) return;
            if (_person) AddStyled(new Rect(box.x + 24, box.yMax - 60, 160, 40), "Crew up", "invite", () => Send(async () =>
            {
                await Home.InviteByPhone();
                (_note, _noteAt) = ("Asked", Time.unscaledTime);
            }));
            float wide = (CallWide - 48 - (Across - 1) * LineGap) / Across;
            for (int i = 0; i < Phones.Lines.Count; i++)
            {
                string id = Phones.Lines[i].id;
                AddStyled(new Rect(box.x + 24 + i % Across * (wide + LineGap), box.y + 270 + i / Across * (LineTall + LineGap), wide, LineTall), Phones.Lines[i].line, null, () => Speak(id));
            }
        }

        static Rect TabAt(int i) => new Rect(Book.xMax, Book.y + 14 + i * (TabTall + 3), TabWide, TabTall);

        protected override void Draw(float w)
        {
            if (_stage == Stage.Book)
            {
                Gui.Fill(new Rect(0, 0, w, 720), new Color(0.02f, 0.02f, 0.04f, 0.8f));
                DrawBook();
            }
            else
            {
                Gui.Fill(new Rect(0, 0, w, 720), new Color(0.02f, 0.02f, 0.04f, 0.55f));
                DrawCall();
            }
            if (_street) DrawInvite(_street.Passersby);
            string note = Time.unscaledTime - _noteAt < NoteFor ? _note : "";
            if (note != "") Gui.Text(new Rect(0, _stage == Stage.Book ? 668 : CallBox.yMax - 54, w, 28), note, 17, note == "Asked" ? Gui.Palette.Green : Gui.Bad, TextAnchor.MiddleCenter, true);
            else if (_stage == Stage.Book && IsPayphone) Gui.Text(new Rect(0, 668, w, 28), $"25 cents a call   {Home?.Purse.CashText}", 16, Gui.Dim, TextAnchor.MiddleCenter);
        }

        void DrawBook()
        {
            var book = Book;
            int open = 0;
            for (int i = 0; i < _tabs.Count; i++) if (_tabs[i].page <= _leftOpen + 1) open = i;
            for (int i = 0; i < _tabs.Count; i++)
            {
                var tab = TabAt(i);
                Gui.Shadow(tab, 2);
                Gui.Fill(tab, i == open ? Paper : Cover);
                Gui.Plain(new Rect(tab.x + 10, tab.y, tab.width - 14, tab.height), _tabs[i].name, Fit(_tabs[i].name, tab.width - 16, 13, true), Ink, TextAnchor.MiddleLeft, true);
            }
            Gui.Shadow(book);
            Gui.Fill(new Rect(book.x - 7, book.y - 7, book.width + 14, book.height + 14), Cover);
            Gui.Fill(book, Paper);
            for (int i = 0; i < 6; i++) // where it folds
            {
                var shade = new Color(0, 0, 0, 0.13f - i * 0.02f);
                Gui.Fill(new Rect(book.center.x - (i + 1) * 4, book.y, 4, book.height), shade);
                Gui.Fill(new Rect(book.center.x + i * 4, book.y, 4, book.height), shade);
            }
            if (_pages == null) return;
            int mine = _street && _street.Mine != null ? _street.NumberOf(_street.Mine) : -99;
            for (int side = 0; side < 2 && _leftOpen + side < _pages.Count; side++)
            {
                var page = _pages[_leftOpen + side];
                for (int row = 0; row < page.Count; row++) DrawEntry(RowAt(side, row), page[row], mine);
                Gui.Plain(new Rect(PageAt(side).x, book.yMax - 34, PageAt(side).width, 20), (_leftOpen + side + 1).ToString(), 13, Faded, side == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
            }
        }

        static void DrawEntry(Rect at, Entry entry, int mine)
        {
            if (entry.Place is not { } place)
            {
                Gui.Plain(new Rect(at.x, at.y - 6, at.width, at.height), entry.Heading.ToUpperInvariant(), 20, Ink, TextAnchor.MiddleLeft, true);
                Gui.Fill(new Rect(at.x, at.yMax - 5, at.width, 2), Ink);
                return;
            }
            // Somebody's scribbled his in the back, and you've marked your own.
            bool scribbled = place.to == Phones.TheMan;
            var ink = scribbled ? Pen : place.to == Phones.Police ? Red : Ink;
            bool heavy = place.to < 0;
            int size = Fit(place.name, at.width - 104 - (place.to == mine ? 40 : 0), 15, heavy);
            Gui.Plain(new Rect(at.x + 6, at.y, at.width - 100, at.height), place.name, size, ink, TextAnchor.MiddleLeft, heavy);
            Gui.Plain(new Rect(at.x, at.y, at.width - 6, at.height), place.number, 15, ink, TextAnchor.MiddleRight, true);
            if (place.to == mine) Gui.Plain(new Rect(at.x + 14 + Gui.Measure(place.name, size).x, at.y, 60, at.height), "(me)", 14, Pen, TextAnchor.MiddleLeft, true);
            Gui.Fill(new Rect(at.x, at.yMax - 1, at.width, 1), new Color(Ink.r, Ink.g, Ink.b, 0.13f));
        }

        void DrawCall()
        {
            var box = CallBox;
            Gui.Panel(box, _to == null ? "Phone" : _to.name);
            string how = _stage switch
            {
                Stage.Dialing => "Dialing...",
                Stage.Ringing => "It's ringing...",
                Stage.Talking when _said.Count == 0 && _to?.to != Phones.Police => "Somebody's there",
                Stage.Over => _why switch
                {
                    "busy" => "It's busy",
                    "dead" when _id == 0 => "\"We're sorry. The number you have dialed is not in service.\"",
                    "noanswer" => "Nobody's answering",
                    "hungup" => "They hung up",
                    "stopped" => "It's stopped ringing",
                    _ => "The line went dead",
                },
                _ => "",
            };
            if (_to != null) Gui.Plain(new Rect(box.x + 24, box.y + 48, 300, 24), _to.number, 16, Gui.Palette.Gold, TextAnchor.MiddleLeft, true);
            float y = box.y + 84;
            foreach (var (words, mine) in _said)
            {
                Gui.Plain(new Rect(box.x + 30, y, box.width - 60, 30), mine ? words : $"\"{words}\"", mine ? 17 : 20, mine ? Gui.Dim : Gui.Ink, mine ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft, !mine);
                y += 32;
            }
            if (how != "") Gui.Plain(new Rect(box.x, _said.Count == 0 ? box.y + 150 : y + 8, box.width, 32), how, 20, Gui.Dim, TextAnchor.MiddleCenter, true);
        }
    }
}
