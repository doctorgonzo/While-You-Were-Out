using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The other side of the admin panel, for trying things out: the time of day, the police, people and dogs on the street, and what's on
    /// your belt. The server does all of it, and only for whoever runs it.
    /// </summary>
    public sealed partial class AdminOptions
    {
        const float LeftWide = 340, RightWide = 580, Gap = 20, RowHigh = 34, Top = 92, Tall = 560, Least = 0.05f;

        readonly Queue<OnlineHouse.TestOrder> _orders = new Queue<OnlineHouse.TestOrder>();
        readonly Dictionary<string, int> _belt = new Dictionary<string, int>();
        OnlineHouse.TestText _state = new OnlineHouse.TestText();
        bool _sending, _sliding, _bad;
        float? _hour; // where the slider's been put, until the server's heard
        string _said = "";
        int _cop, _person, _coat, _snack;

        static readonly (string kind, string name)[] Cops = { ("foot", "On foot"), ("dog", "With a dog"), ("car", "In a car") };

        int ToolRoom => _home?.Purse?.ToolRoom ?? Toolbelt.Room;

        /// <summary>It was opened with its key, so shutting it goes back to the game and not the pause screen.</summary>
        public bool ByKey { get; private set; }

        public void Show(bool byKey)
        {
            (Open, ByKey, _people, _said, _hour, _sliding) = (true, byKey, null, "", null, false);
            Order("look");
        }

        static float LeftEdge(float w) => w / 2 - (LeftWide + Gap + RightWide) / 2;
        static float RightEdge(float w) => LeftEdge(w) + LeftWide + Gap;
        static Rect Whole(float w) => new Rect(LeftEdge(w) - 16, Top - 56, LeftWide + Gap + RightWide + 32, Tall + 72);
        static Rect Slider(float w) => new Rect(RightEdge(w) + 110, Top + 12, 330, 10);

        sealed class Thing
        {
            public Rect Area;
            public string Label, Why;
            public bool On, Off;
            public Action Act;
        }

        /// <summary>Every button on that side, and what goes next to each row of them.</summary>
        (List<Thing> buttons, List<(Rect at, string text)> labels) LayOut(float w)
        {
            var buttons = new List<Thing>();
            var labels = new List<(Rect, string)>();
            float x = RightEdge(w), y = Top;
            void Name(string text) => labels.Add((new Rect(x, y, 104, RowHigh - 4), text));
            void Add(float left, float wide, string label, Action act, bool on = false, bool off = false) =>
                buttons.Add(new Thing { Area = new Rect(x + left, y, wide, RowHigh - 5), Label = label, Act = act, On = on, Off = off });
            // One of a list, with a way back and a way on.
            void Pick(string shown, int count, int now, Action<int> pick)
            {
                Add(110, 28, "<", () => pick((now + count - 1) % count));
                labels.Add((new Rect(x + 142, y, 146, RowHigh - 4), shown));
                Add(292, 28, ">", () => pick((now + 1) % count));
            }

            Name(TownClock.Show(_hour ?? _game.TownHour));
            Add(460, 120, "Real time", () => { _hour = null; Order("real"); }, off: _state.shift == 0);
            y += RowHigh;

            Name("Cops");
            Pick(Cops[_cop].name, Cops.Length, _cop, i => _cop = i);
            Add(332, 120, "Friendly", () => Order("cop", Cops[_cop].kind));
            Add(460, 120, "Hostile", () => Order("cop", Cops[_cop].kind, on: true));
            y += RowHigh;
            Add(110, 100, "Call 911", () => Order("911"));
            Add(218, 102, _game.Passersby && _game.Passersby.Cell != null ? "Let me out" : "Lock me up", () => Order("station"));
            Add(332, 248, "Clear the street", () => Order("clear"));
            y += RowHigh;

            Name("People");
            Pick(Plain(Outfits.Home[_person]), Outfits.Home.Length, _person, i => _person = i);
            Add(332, 120, "Standing", () => Order(Extra.Person, Outfits.Home[_person]));
            Add(460, 120, "Walking", () => Order(Extra.Person, Outfits.Home[_person], on: true));
            y += RowHigh;

            Name("Dogs");
            Pick(Dogs.Coats[_coat].name, Dogs.Coats.Length, _coat, i => _coat = i);
            Add(332, 120, "Sitting", () => Order(Extra.Dog, Dogs.Coats[_coat].id));
            Add(460, 120, "Walking", () => Order(Extra.Dog, Dogs.Coats[_coat].id, on: true));
            y += RowHigh;

            Name("This job");
            Add(110, 470, "Somebody's home", () => Order("home"), off: !_state.job);
            y += RowHigh;
            Name("Next job");
            Add(110, 230, "Somebody's home", () => Order("nexthome", on: !_state.home), on: _state.home);
            Add(350, 230, "A guard dog", () => Order("nextdog", on: !_state.dog), on: _state.dog);
            y += RowHigh;

            Name("You");
            Add(110, 150, "$10,000", () => Order("money"));
            Add(270, 150, "Clean record", () => Order("record"));
            Add(430, 150, "Bad record", () => Order("record", on: true));
            y += RowHigh + 8;

            labels.Add((new Rect(x, y, RightWide, 24), $"Belt, {Toolbelt.RoomTaken(_belt)} of {ToolRoom}"));
            y += 28;
            const int across = 3;
            const float wide = (RightWide - 2 * 8) / across;
            void Tool(Tool tool, float left)
            {
                int had = Toolbelt.Count(_belt, tool.Id);
                Add(left, wide - 32, had > 0 ? $"{tool.Name}  {had}" : tool.Name, () => Order("tool", tool.Id, 1), on: had > 0, off: !Toolbelt.Fits(_belt, tool, ToolRoom));
                Add(left + wide - 28, 28, "-", () => Order("tool", tool.Id, -1), off: had == 0 || _state.job);
            }
            for (int i = 0; i < Toolbelt.All.Length; i++)
            {
                Tool(Toolbelt.All[i], i % across * (wide + 8));
                if (i % across == across - 1 || i == Toolbelt.All.Length - 1) y += RowHigh;
            }
            Name("Snacks");
            Pick(Toolbelt.Snacks[_snack].Name, Toolbelt.Snacks.Length, _snack, i => _snack = i);
            Tool(Toolbelt.Snacks[_snack], 2 * (wide + 8));
            return (buttons, labels);
        }

        /// <summary>"male_pizza_guy" as "Pizza guy".</summary>
        static string Plain(string skin)
        {
            string name = skin.Substring(skin.IndexOf('_') + 1).Replace('_', ' ');
            return char.ToUpperInvariant(name[0]) + name.Substring(1);
        }

        bool ClickTools(float w)
        {
            var bar = Slider(w);
            if (new Rect(bar.x - 10, bar.y - 12, bar.width + 20, bar.height + 24).Contains(Gui.Pointer))
            {
                _sliding = true;
                return true;
            }
            if (LayOut(w).buttons.Find(b => b.Area.Contains(Gui.Pointer)) is not { } button) return Whole(w).Contains(Gui.Pointer);
            if (button.Off) return true;
            button.Act();
            Sounds.PlayFlat("switch_flip");
            return true;
        }

        /// <summary>Every frame it's up. The sky follows the slider.</summary>
        public void Run(float w)
        {
            if (!_sliding) return;
            var bar = Slider(w);
            float hour = Mathf.Lerp(0, 23.99f, Mathf.InverseLerp(bar.x, bar.xMax, Gui.Pointer.x));
            bool moved = _hour is not { } was || Mathf.Abs(was - hour) > Least;
            if (moved) _hour = hour;
            if (!Keys.ClickHeld) _sliding = false;
            // Only the latest matters, so there's never more than one waiting.
            if (moved && _orders.All(o => o.what != "hour")) Order("hour", n: hour);
        }

        void Order(string what, string kind = null, float n = 0, bool on = false)
        {
            _orders.Enqueue(new OnlineHouse.TestOrder { what = what, kind = kind, n = n, on = on });
            if (!_sending) SendAll();
        }

        async void SendAll()
        {
            _sending = true;
            try
            {
                while (_orders.Count > 0)
                {
                    var order = _orders.Peek();
                    if (order.what == "hour" && _hour is { } latest) order.n = latest;
                    var sent = _home.Test(order);
                    _orders.Dequeue();
                    _state = await sent;
                    if (order.what != "look") (_said, _bad) = (_state.said, false);
                    // It's been moved again since.
                    if (order.what == "hour" && _hour is { } now && Mathf.Abs(now - order.n) > Least && _orders.All(o => o.what != "hour")) _orders.Enqueue(new OnlineHouse.TestOrder { what = "hour", n = now });
                    else if (order.what == "hour" && !_sliding && _orders.All(o => o.what != "hour")) _hour = null;
                    Toolbelt.Read(_state.belt, _belt);
                    if (order.what is "tool" or "money") _game.HearBelt(order.what == "tool" && _state.job ? _state.belt : null);
                }
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                _orders.Clear();
                (_said, _bad, _hour) = (e is Online.Refused ? "This server's too old for that. Restart it on the new version." : Online.Explain(e), true, null);
            }
            finally
            {
                _sending = false;
            }
        }

        void DrawTools(float w)
        {
            var (buttons, labels) = LayOut(w);
            foreach (var (at, text) in labels) Gui.Text(at, text, 16, Gui.Ink, TextAnchor.MiddleLeft);
            foreach (var b in buttons) Gui.Button(b.Area, b.Label, 15, b.On, b.Off);
            var bar = Slider(w);
            float share = (_hour ?? _game.TownHour) / 24;
            Gui.Fill(bar, new Color(1, 1, 1, 0.14f));
            Gui.Fill(new Rect(bar.x, bar.y, bar.width * share, bar.height), Gui.Accent);
            Gui.Fill(new Rect(bar.x + bar.width * share - 6, bar.y - 7, 12, bar.height + 14), _sliding ? Color.white : Gui.Ink);
            if (!string.IsNullOrEmpty(_said)) Gui.Text(new Rect(RightEdge(w), Top + Tall - 26, RightWide, 26), _said, 16, _bad ? Gui.Bad : Gui.Accent, TextAnchor.MiddleLeft);
        }
    }
}
