using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Telling whoever runs the server about somebody. Nobody has a name out here, so it's whoever's near you, your crew, the house you're at, or
    /// whoever's on the last tape you watched. It goes over the pause screen, like the settings. (0.9)
    /// </summary>
    public sealed class ReportScreen : MonoBehaviour
    {
        const float Wide = 700, Half = 340, Tall = 40, Apart = 46, Top = 180, NearEnough = 40, Feet = 3.28f;
        const int MostNear = 4, MostListed = 8;
        static readonly (string why, string label)[] Reasons = { ("cheating", "Cheating"), ("harassing", "Harassing"), ("name", "Rude name"), ("house", "Rude house"), ("kids", "Not OK for kids"), ("illegal", "Illegal") };

        readonly List<(string label, OnlineHouse.ComplaintText who)> _who = new List<(string, OnlineHouse.ComplaintText)>();
        OnlineHouse _home;
        int _picked = -1, _why = -1, _opened;
        bool _busy, _sent;
        string _trouble = "";

        public bool Done { get; private set; }

        /// <param name="inside">The lot they're robbing or a guest at, or -1.</param>
        public static ReportScreen Open(OnlineHouse home, Passersby others, Neighborhood street, Camera eyes, int inside)
        {
            var screen = new GameObject("Report").AddComponent<ReportScreen>();
            (screen._home, screen._opened) = (home, Time.frameCount);
            if (others)
            {
                foreach (var mate in others.Mates ?? Array.Empty<OnlineHouse.MateText>())
                    if (mate.key != 0) screen.Add(mate.name, new OnlineHouse.ComplaintText { key = mate.key });
                if (eyes)
                    foreach (var (key, at) in others.Strangers().OrderBy(p => Vector3.Distance(p.at, eyes.transform.position)).Take(MostNear))
                        if (Vector3.Distance(at, eyes.transform.position) < NearEnough) screen.Add(Where(eyes.transform, at), new OnlineHouse.ComplaintText { key = key });
            }
            if (inside >= 0) screen.Add("This house", new OnlineHouse.ComplaintText { lot = inside });
            else if (street && eyes && Nearest(street, eyes) is { } lot) screen.Add(lot.Address, new OnlineHouse.ComplaintText { lot = street.NumberOf(lot) });
            if (home.LastTape != 0) screen.Add("On the last tape", new OnlineHouse.ComplaintText { tape = home.LastTape });
            return screen;
        }

        void Add(string label, OnlineHouse.ComplaintText who)
        {
            if (_who.Count < MostListed) _who.Add((label, who));
        }

        /// <summary>Which way they are, and how far.</summary>
        static string Where(Transform eyes, Vector3 at)
        {
            var to = at - eyes.position;
            float side = Vector3.SignedAngle(Vector3.ProjectOnPlane(eyes.forward, Vector3.up), Vector3.ProjectOnPlane(to, Vector3.up), Vector3.up);
            string way = Mathf.Abs(side) < 40 ? "ahead" : Mathf.Abs(side) > 140 ? "behind you" : side < 0 ? "to your left" : "to your right";
            return $"{Mathf.Max(1, Mathf.RoundToInt(to.magnitude * Feet))} ft {way}";
        }

        /// <summary>The nearest house that isn't theirs, if it's close.</summary>
        static Neighborhood.Lot Nearest(Neighborhood street, Camera eyes)
        {
            Neighborhood.Lot found = null;
            float nearest = NearEnough;
            var here = street.transform.InverseTransformPoint(eyes.transform.position);
            var middle = new Vector3(Rules.HouseLayout.LotSize / 2f, 0, Rules.HouseLayout.LotSize / 2f);
            foreach (var lot in street.Lots)
            {
                if (lot.IsMine || lot.IsMyShop || lot.House.Business != null || lot.House.Rooms.Count == 0) continue;
                var from = lot.FromStreet(here) - middle;
                from.y = 0;
                if (from.magnitude < nearest) (found, nearest) = (lot, from.magnitude);
            }
            return found;
        }

        static float Left => Gui.Width / 2 - Wide / 2;
        static Rect WhoAt(int i) => new Rect(Left, Top + i * Apart, Half, Tall);
        static Rect WhyAt(int i) => new Rect(Left + Wide - Half, Top + i * Apart, Half, Tall);
        static Rect BackAt => new Rect(Left, 590, 160, 46);
        static Rect SendAt => new Rect(Left + Wide - 200, 590, 200, 46);
        bool CanSend => !_busy && !_sent && _picked >= 0 && _why >= 0;

        void Update()
        {
            if (Time.frameCount <= _opened) return;
            if (Keys.Pause)
            {
                Done = true;
                return;
            }
            if (!Keys.Click) return;
            var at = Gui.Pointer;
            if (BackAt.Contains(at))
            {
                Sounds.PlayFlat("ui_back");
                Done = true;
            }
            else if (CanSend && SendAt.Contains(at)) Send();
            else if (!_busy && !_sent)
            {
                for (int i = 0; i < _who.Count; i++)
                    if (WhoAt(i).Contains(at)) Pick(ref _picked, i);
                for (int i = 0; i < Reasons.Length; i++)
                    if (WhyAt(i).Contains(at)) Pick(ref _why, i);
            }
        }

        static void Pick(ref int which, int i)
        {
            which = i;
            Sounds.PlayFlat("ui_click");
        }

        async void Send()
        {
            Sounds.PlayFlat("ui_click");
            (_busy, _trouble) = (true, "");
            var about = _who[_picked].who;
            about.why = Reasons[_why].why;
            try
            {
                await _home.Complain(about);
                if (this) _sent = true;
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (this) _trouble = Online.Explain(e);
            }
            finally
            {
                _busy = false;
            }
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return; // the pause screen doesn't draw until it's done
            Gui.Begin();
            float w = Gui.Width;
            Gui.Fill(new Rect(0, 0, w, 720), new Color(0.02f, 0.02f, 0.04f, 0.94f));
            Gui.Text(new Rect(0, 60, w, 50), "Report", 34, Gui.Ink, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(Left, 140, Half, 30), "Who", 18, Gui.Dim, TextAnchor.MiddleLeft, true);
            Gui.Text(new Rect(Left + Wide - Half, 140, Half, 30), "What for", 18, Gui.Dim, TextAnchor.MiddleLeft, true);
            if (_who.Count == 0) Gui.Text(WhoAt(0), "Nobody's near you", 18, Gui.Dim, TextAnchor.MiddleLeft);
            for (int i = 0; i < _who.Count; i++) Gui.Button(WhoAt(i), _who[i].label, 17, _picked == i, _sent);
            for (int i = 0; i < Reasons.Length; i++) Gui.Button(WhyAt(i), Reasons[i].label, 17, _why == i, _sent);
            string under = _sent ? "Sent" : _trouble;
            if (under != "") Gui.Text(new Rect(0, 548, w, 28), under, 18, _sent ? Gui.Ink : Gui.Bad, TextAnchor.MiddleCenter, true);
            Gui.Button(BackAt, "Back", 18);
            if (!_sent) Gui.Button(SendAt, "Send", 18, faded: !CanSend, main: true);
        }
    }
}
