using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>What crews put on screen while you're out and about or at home: who's in yours, who's just come or gone, and somebody asking you to join theirs.</summary>
    public sealed class CrewHud
    {
        List<string> _mates; // null until the server's said who there are
        string _asking;
        readonly HashSet<string> _pinged = new HashSet<string>();
        bool _answering;

        // With no street there's nobody passing invites on, so while you're building or at your tapes the server's asked for them.
        const float AskEvery = 3;
        OnlineHouse.InviteText _invite;
        string _yesTo, _soon;
        float _nextAsk, _dropped = -9;
        bool _asks;

        /// <summary>An invite's up, so the key for no is its own. It's still true for the frame after, so one press never does two things.</summary>
        public static bool TakesNo => !Keys.OnPad && Time.frameCount - _askedOn <= 1;
        static int _askedOn = -9;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => _askedOn = -9;

        /// <summary>Every frame. CanCancel is false where that key's for something else. Tell shows a line, and whether it's bad news.</summary>
        public void Run(Passersby street, OnlineHouse home, bool canAnswer, bool canCancel, Action<string, bool> tell)
        {
            if (home == null)
            {
                (_invite, _yesTo, _soon) = (null, null, null);
                return;
            }
            if (street) Hear(street, tell);
            else if (Time.unscaledTime >= _nextAsk) AskServer(home);

            string from = _invite?.from;
            if (from != null && from != _asking) Sounds.PlayFlat("crew_invite");
            _asking = from;
            if (!canAnswer || _answering || from == null && string.IsNullOrEmpty(_yesTo)) return;
            if (from != null) _askedOn = Time.frameCount;
            bool yes = from != null && Keys.Down(Act.Yes) && !Keys.Down(Act.Redo);
            if (yes || (from != null || canCancel) && Keys.Down(Act.No)) Answer(street, home, yes, tell);
        }

        void Hear(Passersby street, Action<string, bool> tell)
        {
            if (street.Mates == null) return;
            (_invite, _yesTo, _soon) = (street.Invite, street.YesTo, street.Soon);
            var now = street.Mates.Select(m => m.name).ToList();
            if (_mates != null && !now.SequenceEqual(_mates))
            {
                var came = now.Except(_mates).ToList();
                var went = _mates.Except(now).ToList();
                if (came.Count > 0) tell($"You're in a crew with {string.Join(", ", came)}.", false);
                else if (now.Count == 0 && went.Count > 0) tell("You're not in a crew any more.", false);
                else if (went.Count > 0) tell($"{string.Join(", ", went)} left the crew.", false);
                Sounds.PlayFlat(came.Count > 0 ? "crew_join" : "crew_leave");
            }
            _mates = now;

            // Somebody's pointed a house out.
            foreach (var ping in street.Pings)
                if (_pinged.Add(ping.name + ping.lot) && !ping.mine)
                {
                    Sounds.PlayFlat("ping");
                    tell($"{ping.name} pointed out {Neighborhood.AddressOfLot(ping.lot)}", false);
                }
            _pinged.RemoveWhere(p => !street.Pings.Any(up => up.name + up.lot == p));
        }

        async void AskServer(OnlineHouse home)
        {
            if (_asks) return;
            _asks = true;
            try
            {
                var heard = await home.ReadCrew();
                if (Time.unscaledTime - _dropped > 1) _invite = string.IsNullOrEmpty(heard.invite?.from) ? null : heard.invite;
                (_yesTo, _soon) = (heard.yes, heard.soon);
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                _invite = null; // it says so elsewhere
            }
            finally
            {
                (_asks, _nextAsk) = (false, Time.unscaledTime + AskEvery);
            }
        }

        async void Answer(Passersby street, OnlineHouse home, bool yes, Action<string, bool> tell)
        {
            (_answering, _invite, _yesTo, _dropped) = (true, null, null, Time.unscaledTime);
            if (street) street.DropInvite();
            Sounds.PlayFlat(yes ? "ui_click" : "ui_back");
            try
            {
                await home.AnswerInvite(yes);
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                tell(Online.Explain(e), true);
            }
            finally
            {
                _answering = false;
            }
        }

        /// <summary>What an invite's asking.</summary>
        public static string Asks(OnlineHouse.InviteText invite) => invite.joining ? $"{invite.from} wants to join your crew"
            : string.IsNullOrEmpty(invite.crew) ? $"{invite.from} wants to crew up" : $"{invite.from} wants you in {invite.crew}";

        /// <summary>Who's in your crew, down the left.</summary>
        public void DrawMates(Passersby street, Vector3 you)
        {
            if (!street || street.Mates == null) return;
            var color = CrewScreen.ColorOf(street.CrewColor);
            float y = 104;
            foreach (var mate in street.Mates)
            {
                bool away = string.IsNullOrEmpty(mate.how);
                Gui.Fill(new Rect(28, y + 7, 10, 10), away ? Gui.Palette.Faint : color);
                Gui.Text(new Rect(46, y, 320, 24), mate.name, 17, away ? Gui.Dim : Gui.Ink, TextAnchor.MiddleLeft, true);
                if (mate.locked) Gui.Text(new Rect(54 + Gui.Measure(mate.name, 17, true).x, y, 120, 24), "Locked up", 13, Gui.Accent, TextAnchor.MiddleLeft);
                else if (!street.IsWithYou(mate) && street.WhereIs(mate) is { } at) Gui.Text(new Rect(54 + Gui.Measure(mate.name, 17, true).x, y, 120, 24), CrewFinder.Far(Vector3.Distance(at, you)), 13, Gui.Dim, TextAnchor.MiddleLeft);
                y += 26;
            }
        }

        /// <summary>Somebody asking, wherever you are, or a yes that's waiting for a job to be over. Middle is where it goes, across, and top is how far down.</summary>
        public void Draw(float middle, float top, bool canCancel)
        {
            const float pad = 18, gap = 22;
            if (!(_invite is { } invite))
            {
                bool mine = !string.IsNullOrEmpty(_yesTo);
                if (!mine && string.IsNullOrEmpty(_soon)) return;
                string waits = mine ? $"Crewing up with {_yesTo} after the job" : $"{_soon} said yes, after the job";
                bool canStop = mine && canCancel && !Keys.OnPad;
                float words = Gui.Measure(waits, 14, true).x, across = words + pad * 2 + (canStop ? gap + KeyWide(Act.No, "cancel") : 0);
                var strip = new Rect(middle - across / 2, top, across, 38);
                Gui.Shadow(strip);
                Gui.Bevel(strip, Gui.Palette.Panel);
                Gui.Plain(new Rect(strip.x + pad, strip.y, words + 4, strip.height), waits, 14, Gui.Ink, TextAnchor.MiddleLeft, true);
                if (canStop) DrawKey(new Vector2(strip.x + pad + words + gap, strip.center.y), Act.No, "cancel", false);
                return;
            }
            string asks = Asks(invite), join = invite.joining ? "let them in" : "join", onPad = $"{Keys.PauseName}, then Crew";
            float yes = KeyWide(Act.Yes, join), no = gap + KeyWide(Act.No, "no thanks"), keys = Keys.OnPad ? Gui.Measure(onPad, 14, true).x : yes + no;
            float wide = Mathf.Max(Gui.Measure(asks, 19, true).x, keys) + pad * 2;
            var box = new Rect(middle - wide / 2, top, wide, 80);
            Gui.Shadow(box, Gui.Drop + 2);
            Gui.Bevel(box, Gui.Palette.Panel);
            Gui.Plain(new Rect(box.x, box.y + 8, wide, 28), asks, 19, Gui.Ink, TextAnchor.MiddleCenter, true);
            var row = new Vector2(box.center.x - keys / 2, box.y + 53);
            if (Keys.OnPad) Gui.Plain(new Rect(box.x, row.y - 13, wide, 26), onPad, 14, Gui.Palette.Pink, TextAnchor.MiddleCenter, true);
            else
            {
                DrawKey(row, Act.Yes, join, true);
                DrawKey(row + Vector2.right * (yes + gap), Act.No, "no thanks", false);
            }
            // How long they'll wait.
            Gui.Fill(new Rect(box.x + Gui.Edge, box.yMax - Gui.Edge - 4, box.width - Gui.Edge * 2, 4), Gui.Palette.Bg);
            Gui.Fill(new Rect(box.x + Gui.Edge, box.yMax - Gui.Edge - 4, (box.width - Gui.Edge * 2) * Mathf.Clamp01(invite.seconds / 60f), 4), Gui.Palette.Pink);
        }

        const float CapTall = 30;
        static float CapWide(Act act) => KeyCaps.Wide(Keys.Name(act), CapTall);
        static float KeyWide(Act act, string does) => CapWide(act) + 8 + Gui.Measure(does, 14, true).x;

        /// <summary>A key, and what it does. Main is the one in pink.</summary>
        static void DrawKey(Vector2 left, Act act, string does, bool main)
        {
            var cap = new Rect(left.x, left.y - 13, CapWide(act), 26);
            KeyCaps.Draw(left, CapTall, Keys.Name(act), main ? Gui.Palette.Pink : Color.white);
            Gui.Plain(new Rect(cap.xMax + 8, cap.y, 300, cap.height), does, 14, main ? Gui.Palette.Pink : Gui.Dim, TextAnchor.MiddleLeft, true);
        }
    }
}
