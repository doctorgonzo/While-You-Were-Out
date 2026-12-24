using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>The cork board: a card for everyone you've seen robbing you. What to call them is up to you, and so is working out who they are.</summary>
    public sealed class GrudgeBoard : DeskScreen
    {
        const int Across = 4, Down = 2;
        const float CardWidth = 270, CardHeight = 270, Gap = 18;

        static readonly Color Wood = new Color(0.28f, 0.17f, 0.09f), Cork = new Color(0.62f, 0.44f, 0.27f), Pin = new Color(0.8f, 0.13f, 0.1f);

        OnlineHouse.Board _board;
        int _row, _writingOn;

        public static GrudgeBoard Open(OnlineHouse home)
        {
            var screen = new GameObject("Grudge board").AddComponent<GrudgeBoard>();
            screen.Home = home;
            screen.Ask(screen.Look);
            return screen;
        }

        async System.Threading.Tasks.Task Look() => _board = await Home.ReadBoard();

        static float Left => Gui.Width / 2 - (Across * (CardWidth + Gap) - Gap) / 2;

        IEnumerable<(OnlineHouse.Card card, Rect at)> Cards() => _board == null ? Enumerable.Empty<(OnlineHouse.Card, Rect)>()
            : _board.cards.Skip(_row * Across).Take(Across * Down).Select((c, i) => (c, new Rect(Left + i % Across * (CardWidth + Gap), 84 + i / Across * (CardHeight + Gap), CardWidth, CardHeight)));

        protected override void Scroll(int by)
        {
            if (_board != null) _row = Mathf.Clamp(_row + by, 0, Mathf.Max(0, (_board.cards.Length + Across - 1) / Across - Down));
        }

        protected override void LayOut()
        {
            Add(Left, 656, 120, "Step back", () => Done = true);
            if (Writing) return;
            foreach (var (card, at) in Cards())
                Add(at.xMax - 74, at.yMax - 32, 66, "Name", () =>
                {
                    _writingOn = card.number;
                    Write(card.name, text => Ask(async () =>
                    {
                        await Home.NameGrudge(card.number, text);
                        await Look();
                    }));
                });
        }

        protected override void Draw(float w)
        {
            Gui.Fill(new Rect(0, 0, w, 720), Wood);
            Gui.Fill(new Rect(14, 14, w - 28, 692), Cork);
            Gui.Text(new Rect(Left, 32, 600, 40), "Who keeps robbing you", 28, Gui.Ink, bold: true);
            Gui.Text(new Rect(w - Left - 500, 32, 500, 40), Home.Tally, 17, Gui.Ink, TextAnchor.MiddleRight, true);
            if (_board == null) return;
            if (_board.cards.Length == 0)
                Gui.Text(new Rect(0, 300, w, 40), _board.unwatched > 0 ? "Nothing up here yet. Watch your tapes" : "Nothing up here yet", 22, Gui.Ink, TextAnchor.MiddleCenter, true);
            foreach (var (card, at) in Cards()) Draw(card, at);
            var left = new List<string>();
            if (_board.unwatched > 0) left.Add($"{_board.unwatched} {(_board.unwatched == 1 ? "tape" : "tapes")} you haven't watched");
            if (_board.unknown > 0) left.Add($"{_board.unknown} {(_board.unknown == 1 ? "break-in" : "break-ins")} where nobody saw who it was");
            Gui.Text(new Rect(Left + 140, 656, 900, 26), string.Join("        ", left), 16, Gui.Ink, TextAnchor.MiddleLeft, true);
        }

        void Draw(OnlineHouse.Card card, Rect at)
        {
            Gui.Fill(new Rect(at.x + 4, at.y + 5, at.width, at.height), new Color(0, 0, 0, 0.3f));
            Gui.Fill(at, new Color(0.95f, 0.93f, 0.84f));
            Gui.Fill(new Rect(at.center.x - 6, at.y - 4, 12, 12), Pin);
            float x = at.x + 14, w = at.width - 28, y = at.y + 14;
            bool writing = Writing && _writingOn == card.number;
            if (writing) Gui.Fill(new Rect(x - 4, y, w + 8, 30), new Color(1, 0.86f, 0.5f));
            Gui.Print(new Rect(x, y, w, 30), writing ? Typing : Grudges.NameOf(card.number, card.name), 21, TextAnchor.MiddleLeft);
            y += 36;
            int took = card.visits.Sum(v => Worth(v.stolen));
            Gui.Print(new Rect(x, y, w, 20), $"{card.visits.Length} {(card.visits.Length == 1 ? "time" : "times")}{(took > 0 ? $", ${took:n0} gone" : "")}", 15, TextAnchor.MiddleLeft);
            y += 20;
            // What they carry, from every time they've been seen.
            var tools = card.visits.SelectMany(v => v.tools.Split(new[] { ", " }, System.StringSplitOptions.RemoveEmptyEntries)).Distinct().ToList();
            Gui.Print(new Rect(x, y, w, 20), tools.Count == 0 ? "Just a crowbar" : Cut("Carries " + string.Join(", ", tools), 38), 14, TextAnchor.MiddleLeft);
            y += 26;
            foreach (var visit in card.visits.Take(3))
            {
                Gui.Print(new Rect(x, y, w, 18), Stamp(visit.at), 13, TextAnchor.MiddleLeft);
                Gui.Print(new Rect(x + 10, y + 15, w - 10, 18), visit.met ? "You saw them yourself" : visit.entry, 12, TextAnchor.MiddleLeft);
                Gui.Print(new Rect(x + 10, y + 29, w - 10, 18), Cut(EndOf(visit), 42), 12, TextAnchor.MiddleLeft);
                y += 48;
            }
        }

        static string EndOf(OnlineHouse.Sighting visit) => visit.outcome switch
        {
            "Died" => "Died in there", "Busted" => "The police got them", "Left" => "Just left",
            _ => visit.stolen == "" ? "Took nothing" : "Took " + string.Join(", ", visit.stolen.Split('\n').Select(l => l.Substring(l.IndexOf(' ') + 1).ToLowerInvariant().Replace(Shop.Returned, " (came back)"))),
        };

        static int Worth(string stolen) => stolen.Split('\n').Sum(l => int.TryParse(l.Split(' ')[0], out int value) ? value : 0);
        static string Cut(string text, int most) => text.Length <= most ? text : text.Substring(0, most - 3).TrimEnd(',', ' ') + "...";
    }
}
