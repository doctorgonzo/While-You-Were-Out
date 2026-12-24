using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Going through your tapes. One for each break-in, stamped with when it was, and with whatever you've written on it.</summary>
    public sealed class TapeShelf : DeskScreen
    {
        const int Rows = 14;
        const float RowHeight = 37, Wide = 1000;

        static readonly Color Behind = new Color(0.1f, 0.07f, 0.05f, 0.97f), Spine = new Color(0.1f, 0.1f, 0.11f), Paper = new Color(0.93f, 0.91f, 0.83f);

        List<OnlineHouse.Taped> _tapes;
        Action<List<OnlineHouse.Taped>> _changed;
        int _scroll;
        long _writingOn, _sure;
        bool _byLabel;

        /// <summary>The one you took off the shelf, once you're done.</summary>
        public OnlineHouse.Taped Taken { get; private set; }

        /// <summary>The ones to cut a best-of from, if that's what they're after.</summary>
        public List<OnlineHouse.Taped> ForReel { get; private set; }

        const int MostInReel = 30;

        public static TapeShelf Open(OnlineHouse home, List<OnlineHouse.Taped> tapes, Action<List<OnlineHouse.Taped>> changed)
        {
            var screen = new GameObject("Tape shelf").AddComponent<TapeShelf>();
            (screen.Home, screen._tapes, screen._changed) = (home, tapes, changed);
            screen.Ask(screen.Look);
            return screen;
        }

        async System.Threading.Tasks.Task Look()
        {
            _tapes = await Home.ListTapes();
            if (!this) return;
            _changed(_tapes);
            Scroll(0);
        }

        IEnumerable<(OnlineHouse.Taped tape, float y)> Shown() =>
            (_byLabel ? _tapes.OrderBy(t => t.label == "").ThenBy(t => t.label, StringComparer.CurrentCultureIgnoreCase) : _tapes.AsEnumerable()).Skip(_scroll).Take(Rows).Select((t, i) => (t, 96 + i * RowHeight));

        static float Left => Gui.Width / 2 - Wide / 2;

        protected override void Scroll(int by) => _scroll = Mathf.Clamp(_scroll + by, 0, Mathf.Max(0, _tapes.Count - Rows));

        void Change(OnlineHouse.Taped tape, string label, bool binned) => Ask(async () =>
        {
            await Home.LabelTape(tape.id, label, binned);
            await Look();
        });

        protected override void LayOut()
        {
            Add(Left, 656, 120, "Step back", () => Done = true);
            if (_tapes.Count > 1) Add(Left + Wide - 130, 50, 130, _byLabel ? "By label" : "Newest first", () => (_byLabel, _scroll) = (!_byLabel, 0));
            if (Writing) return;
            // Only what they've kept and already seen, so it gives nothing away.
            var kept = _tapes.Where(t => t.kept && t.seen).Take(MostInReel).ToList();
            if (kept.Count > 0) Add(Left + Wide - 310, 50, 170, "Best of what you've kept", () => (ForReel, Done) = (kept, true));
            foreach (var (tape, y) in Shown())
            {
                Add(Left + 710, y + 4, 66, "Take it", () => (Taken, Done) = (tape, true));
                Add(Left + 780, y + 4, 60, tape.kept ? "Kept" : "Keep", () => Ask(async () =>
                {
                    await Home.KeepTape(tape.id, tape.label, !tape.kept);
                    await Look();
                }));
                Add(Left + 844, y + 4, 70, "Label it", () =>
                {
                    _writingOn = tape.id;
                    Write(tape.label, text => Change(tape, text, false));
                });
                Add(Left + 918, y + 4, 82, _sure == tape.id ? "Really?" : "Bin it", () =>
                {
                    if (_sure == tape.id) Change(tape, tape.label, true);
                    _sure = _sure == tape.id ? 0 : tape.id;
                });
            }
        }

        protected override void Draw(float w)
        {
            Gui.Fill(new Rect(0, 0, w, 720), Behind);
            Gui.Text(new Rect(Left, 40, 600, 40), "Your tapes", 28, Gui.Ink, bold: true);
            Gui.Text(new Rect(Left + 190, 40, 450, 40), Home.Tally, 17, Gui.Dim, TextAnchor.MiddleLeft);
            if (_tapes.Count == 0) Gui.Text(new Rect(0, 300, w, 40), "No tapes", 22, Gui.Ink, TextAnchor.MiddleCenter, true);
            foreach (var (tape, y) in Shown())
            {
                bool writing = Writing && _writingOn == tape.id;
                Gui.Fill(new Rect(Left, y, 700, RowHeight - 4), Spine);
                Gui.Fill(new Rect(Left + 10, y + 4, 620, RowHeight - 12), writing ? new Color(1, 0.86f, 0.5f) : Paper);
                // The stamp's printed on. The rest is up to them.
                Gui.Print(new Rect(Left + 20, y + 4, 210, RowHeight - 12), Stamp(tape.at), 14, TextAnchor.MiddleLeft);
                Gui.Print(new Rect(Left + 240, y + 4, 380, RowHeight - 12), writing ? Typing : tape.label, 17, TextAnchor.MiddleLeft);
                if (tape.kept) Gui.Fill(new Rect(Left + 3, y + 4, 4, RowHeight - 12), Gui.Accent);
                if (!tape.seen) Gui.Text(new Rect(Left + 634, y, 60, RowHeight - 4), "NEW", 15, Gui.Accent, TextAnchor.MiddleCenter, true);
            }
            if (_tapes.Count > Rows) Gui.Text(new Rect(Left + 140, 656, 600, 26), $"{_tapes.Count} tapes. Scroll for the rest", 15, Gui.Dim, TextAnchor.MiddleLeft);
        }
    }
}
