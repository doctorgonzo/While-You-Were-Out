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
        bool _answering;

        /// <summary>Every frame. Tell shows a line, and whether it's bad news.</summary>
        public void Run(Passersby street, OnlineHouse home, bool canAnswer, Action<string, bool> tell)
        {
            if (!street || home == null || street.Mates == null) return;
            var now = street.Mates.Select(m => m.name).ToList();
            if (_mates != null && !now.SequenceEqual(_mates))
            {
                var came = now.Except(_mates).ToList();
                var went = _mates.Except(now).ToList();
                if (came.Count > 0) tell($"You're in a crew with {string.Join(", ", came)}.", false);
                else if (now.Count == 0 && went.Count > 0) tell("You're not in a crew any more.", false);
                else if (went.Count > 0) tell($"{string.Join(", ", went)} left the crew.", false);
            }
            _mates = now;

            string from = street.Invite?.from;
            if (from != null && from != _asking) Sounds.PlayFlat("someone_outside");
            _asking = from;
            if (from == null || !canAnswer || _answering) return;
            bool yes = Keys.Down(Act.Yes);
            if (yes || Keys.Down(Act.No)) Answer(street, home, yes, tell);
        }

        async void Answer(Passersby street, OnlineHouse home, bool yes, Action<string, bool> tell)
        {
            _answering = true;
            street.DropInvite();
            Sounds.PlayFlat(yes ? "ui_click" : "ui_back");
            try
            {
                await home.AnswerInvite(yes);
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                tell(e is Online.Refused ? e.Message : "Can't reach the server.", true);
            }
            finally
            {
                _answering = false;
            }
        }

        public void Draw(float w, Passersby street, bool noticeUp)
        {
            if (!street || street.Mates == null) return;
            var color = CrewScreen.ColorOf(street.CrewColor);
            float y = 104;
            foreach (var mate in street.Mates)
            {
                bool away = string.IsNullOrEmpty(mate.how);
                Gui.Fill(new Rect(28, y + 7, 10, 10), away ? Gui.Palette.Faint : color);
                Gui.Text(new Rect(46, y, 320, 24), mate.name, 17, away ? Gui.Dim : Gui.Ink, TextAnchor.MiddleLeft, true);
                y += 26;
            }
            if (!(street.Invite is { } invite)) return;
            string asks = string.IsNullOrEmpty(invite.crew) ? $"{invite.from} wants to crew up" : $"{invite.from} wants you in {invite.crew}";
            string keys = Keys.OnPad ? $"{Keys.PauseName}, then Crew" : $"{Keys.Name(Act.Yes)}  join      {Keys.Name(Act.No)}  no thanks";
            float wide = Mathf.Max(Gui.Measure(asks, 20, true).x, Gui.Measure(keys, 17).x + 60) + 48;
            var box = new Rect((w - wide) / 2, noticeUp ? 190 : 86, wide, 70);
            Gui.Panel(box);
            Gui.Text(new Rect(box.x, box.y + 8, wide, 28), asks, 20, Gui.Ink, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(box.x, box.y + 37, wide, 24), keys, 17, Gui.Accent, TextAnchor.MiddleCenter);
            Gui.Text(new Rect(box.xMax - 50, box.y + 37, 40, 24), invite.seconds.ToString(), 14, Gui.Dim, TextAnchor.MiddleRight);
        }
    }
}
