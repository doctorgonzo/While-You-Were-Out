using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>The crew board at storage, up close: who's looking for a crew, which crews are looking for people, and your own card. (docs/plan-crews.md)</summary>
    public sealed class BoardScreen : DeskScreen
    {
        const float LookEvery = 3, CardWide = 352, CardTall = 150, Gap = 12, Top = 148, Picture = 92;
        const int Across = 3, Down = 3;

        OnlineHouse.BoardText _now;
        Passersby _street;
        float _nextLook;
        int _first; // the row at the top
        bool _looking;
        int _reporting; // the card they've pressed Report on once
        readonly HashSet<int> _reported = new HashSet<int>();

        public static BoardScreen Open(OnlineHouse home, Passersby street)
        {
            var screen = new GameObject("Crew board").AddComponent<BoardScreen>();
            (screen.Home, screen._street) = (home, street);
            Sounds.PlayFlat("ui_click");
            return screen;
        }

        static float Left => Gui.Width / 2 - (Across * (CardWide + Gap) - Gap) / 2;
        static float Right => Gui.Width - Left;
        int Last => _now == null ? 0 : Mathf.Max(0, (_now.cards.Length + Across - 1) / Across - Down);
        static Rect At(int place) => new Rect(Left + place % Across * (CardWide + Gap), Top + place / Across * (CardTall + Gap), CardWide, CardTall);
        static Rect Whole => new Rect(Left - 22, 62, Right - Left + 44, 584);

        /// <summary>By itself, and not one of the things you can only do one of at a time, so it never eats a click.</summary>
        async void Look()
        {
            if (_looking) return;
            _looking = true;
            try
            {
                Show(await Home.ReadCrewBoard());
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (this && _now == null) Message = Online.Explain(e);
            }
            finally
            {
                (_looking, _nextLook) = (false, Time.unscaledTime + LookEvery);
            }
        }

        void Show(OnlineHouse.BoardText now)
        {
            if (!this) return;
            _now = now;
            _first = Mathf.Min(_first, Last);
            ToolPictures.TakePeople(now.cards.Select(c => c.outfit));
        }

        void Do(Func<System.Threading.Tasks.Task> what, string sound = "ui_click")
        {
            Sounds.PlayFlat(sound);
            Ask(async () =>
            {
                await what();
                Show(await Home.ReadCrewBoard());
            });
        }

        protected override void Scroll(int by) => _first = Mathf.Clamp(_first + by, 0, Last);

        protected override void LayOut()
        {
            if (Time.unscaledTime >= _nextLook) Look();
            AddInvite(_street, yes => Do(() => Home.AnswerInvite(yes)));
            AddStyled(new Rect(Whole.x, 660, 130, 40), "Back", "go_out", () =>
            {
                Sounds.PlayFlat("ui_back");
                Done = true;
            });
            if (_now == null) return;
            var post = new Rect(Right - 230, 100, 230, 38);
            if (_now.posted) AddStyled(post, "Take it down", "no", () => Do(() => Home.PostOnBoard(false), "card_unpin"));
            else if (!_now.inCrew || _now.leading) AddStyled(post, _now.inCrew ? "Post your crew" : "Post your card", "post", () => Do(() => Home.PostOnBoard(true), "card_pin"), true);
            for (int i = 0; i < Across * Down && _first * Across + i < _now.cards.Length; i++)
            {
                var card = _now.cards[_first * Across + i];
                bool isCrew = !string.IsNullOrEmpty(card.crew);
                if (!card.mine) AddReport(At(i), card.card);
                if (card.mine || card.asked || isCrew && _now.inCrew) continue;
                AddStyled(Under(At(i)), isCrew ? "Ask to join" : "Invite", isCrew ? "go_in" : "invite", () => Do(() => Home.AskFromBoard(card.card)));
            }
        }

        /// <summary>All there is to report on a card is the name. It takes a second press.</summary>
        void AddReport(Rect card, int which)
        {
            bool sent = _reported.Contains(which);
            AddStyled(new Rect(card.xMax - 112, card.y - 14, 100, 24), sent ? "Sent" : _reporting == which ? "Rude name?" : "Report", null, () => // over the edge, clear of a long name
            {
                if (sent) return;
                if (_reporting != which)
                {
                    _reporting = which;
                    return;
                }
                _reporting = 0;
                Do(async () =>
                {
                    await Home.Complain(new OnlineHouse.ComplaintText { why = "name", card = which });
                    _reported.Add(which);
                });
            });
        }

        /// <summary>Where a card's button goes, or what it says instead.</summary>
        static Rect Under(Rect card) => new Rect(card.x + Picture + 24, card.yMax - 46, card.width - Picture - 38, 34);

        protected override void Draw(float w)
        {
            Gui.Fill(new Rect(0, 0, w, 720), new Color(0.02f, 0.02f, 0.04f, 0.8f));
            DrawInvite(_street);
            Gui.Panel(Whole, "Crew board");
            if (_now == null) return;
            int people = _now.cards.Count(c => string.IsNullOrEmpty(c.crew)), crews = _now.cards.Length - people;
            float x = Left;
            if (people > 0) x += Tag(new Vector2(x, 107), $"{people} looking", Gui.Palette.Gold) + 10;
            if (crews > 0) Tag(new Vector2(x, 107), crews == 1 ? "1 crew hiring" : $"{crews} crews hiring", Gui.Palette.Pink);
            if (_now.cards.Length == 0) Gui.Plain(new Rect(0, 340, w, 40), "Nobody's looking right now", 20, Gui.Dim, TextAnchor.MiddleCenter, true);
            for (int i = 0; i < Across * Down && _first * Across + i < _now.cards.Length; i++) DrawCard(At(i), _now.cards[_first * Across + i]);
            if (Last == 0) return;
            float tall = Down * (CardTall + Gap) - Gap, thumb = tall * Down / (Last + Down);
            Gui.Fill(new Rect(Right + 7, Top, 8, tall), Gui.Palette.Bg);
            Gui.Fill(new Rect(Right + 7, Top + (tall - thumb) * _first / Last, 8, thumb), Gui.Palette.Pink);
        }

        /// <summary>A few words on a tag, like the prices in the build menu. Gives back how wide it was.</summary>
        static float Tag(Vector2 left, string text, Color color)
        {
            var tag = new Rect(left.x, left.y, Gui.Measure(text, 13, true).x + 16, 24);
            Gui.Shadow(tag, 2);
            Gui.Fill(tag, color);
            Gui.Plain(tag, text, 13, Gui.Palette.Bg, TextAnchor.MiddleCenter, true);
            return tag.width;
        }

        static void DrawCard(Rect at, OnlineHouse.CardText card)
        {
            bool isCrew = !string.IsNullOrEmpty(card.crew);
            Gui.Shadow(at);
            Gui.Bevel(at, Gui.Palette.Panel2);
            if (card.mine) Gui.Outline(at, Gui.Palette.Pink);
            var frame = new Rect(at.x + 10, at.y + 10, Picture, at.height - 20);
            Gui.Bevel(frame, Gui.Palette.Bg, true);
            if (!string.IsNullOrEmpty(card.outfit))
            {
                // The picture's square with somebody thin in the middle, so only the middle's shown.
                GUI.BeginGroup(frame);
                ToolPictures.Draw(new Rect((frame.width - frame.height) / 2, 0, frame.height, frame.height), card.outfit);
                GUI.EndGroup();
            }
            if (isCrew) Gui.Fill(new Rect(frame.x + Gui.Edge, frame.yMax - 8, frame.width - Gui.Edge * 2, 6), CrewScreen.ColorOf(card.color));
            float x = frame.xMax + 14, wide = at.xMax - x - 10;
            Gui.Plain(new Rect(x, at.y + 10, wide, 26), isCrew ? card.crew : card.name, Fit(isCrew ? card.crew : card.name, wide, 18, true), Gui.Ink, TextAnchor.MiddleLeft, true);
            if (isCrew)
            {
                // A square for everybody in it, and an empty one for everybody it needs.
                for (int i = 0; i < card.most; i++)
                {
                    var spot = new Rect(x + i * 24, at.y + 45, 18, 18);
                    if (i < card.members) Gui.Bevel(spot, CrewScreen.ColorOf(card.color));
                    else Gui.Outline(spot, Gui.Palette.Faint);
                }
                Tag(new Vector2(x + card.most * 24 + 6, at.y + 42), $"Need {card.most - card.members}", Gui.Palette.Gold);
                Gui.Plain(new Rect(x, at.y + 72, wide, 20), $"{card.name} leads", 14, Gui.Dim, TextAnchor.MiddleLeft);
            }
            else
            {
                float after = Tag(new Vector2(x, at.y + 44), $"{card.jobs} {(card.jobs == 1 ? "job" : "jobs")}", Gui.Palette.Gold) + 8;
                Tag(new Vector2(x + after, at.y + 44), card.busted == 0 ? "Never busted" : $"Busted {card.busted}x", card.busted == 0 ? Gui.Palette.Green : Gui.Palette.Red);
            }
            if (card.mine || card.asked) Gui.Plain(Under(at), card.mine ? "Yours" : "Asked", 15, card.mine ? Gui.Palette.Pink : Gui.Dim, TextAnchor.MiddleCenter, true);
        }
    }
}
