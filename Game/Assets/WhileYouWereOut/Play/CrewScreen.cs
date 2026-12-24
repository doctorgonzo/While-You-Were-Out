using System;
using System.Linq;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>Your crew: who's in it, the code that gets a friend into it, and for whoever leads, its name and color. (docs/plan-crews.md)</summary>
    public sealed class CrewScreen : DeskScreen
    {
        const int Ending = 99;
        const float LookEvery = 2, Wide = 560, Top = 120, Row = 40;

        /// <summary>What a crew can pick from. The server knows them by number.</summary>
        public static readonly Color[] Colors =
        {
            new Color32(0xf2, 0xc4, 0x6d, 255), new Color32(0xff, 0x7a, 0x7a, 255), new Color32(0x7f, 0xd6, 0xa4, 255), new Color32(0x6d, 0xb7, 0xf2, 255),
            new Color32(0xc4, 0x9a, 0xf5, 255), new Color32(0xf7, 0xb3, 0xc6, 255), new Color32(0xff, 0x9d, 0x4d, 255), new Color32(0xf4, 0xf4, 0xf0, 255),
        };

        public static Color ColorOf(int number) => Colors[Mathf.Clamp(number, 0, Colors.Length - 1)];

        OnlineHouse.CrewsText _now;
        float _nextLook, _copied = -9;
        int _opened, _sure = -1; // who's about to be kicked, 0 for leaving, or Ending
        string _sureOf; // and their name, in case the list moves up under the button
        bool _looking, _naming;

        public static CrewScreen Open(OnlineHouse home)
        {
            var screen = new GameObject("Crew").AddComponent<CrewScreen>();
            (screen.Home, screen._opened) = (home, Time.frameCount);
            return screen;
        }

        bool InCrew => _now?.crew?.members != null && _now.crew.members.Length > 0;
        static float Left => Gui.Width / 2 - Wide / 2;

        /// <summary>By itself, and not one of the things you can only do one of at a time, so it never eats a click.</summary>
        async void Look()
        {
            if (_looking) return;
            _looking = true;
            try
            {
                var now = await Home.ReadCrew();
                if (this) _now = now;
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

        void Do(Func<System.Threading.Tasks.Task> what)
        {
            _sure = -1;
            Ask(async () =>
            {
                await what();
                _now = await Home.ReadCrew();
            });
        }

        protected override void Scroll(int by) { }

        protected override void LayOut()
        {
            if (Time.unscaledTime >= _nextLook) Look();
            if (!Writing && Time.frameCount > _opened && Keys.Down(Act.Crew))
            {
                Done = true;
                return;
            }
            Add(Left, 640, 120, "Back", () =>
            {
                Sounds.PlayFlat("ui_back");
                Done = true;
            });
            if (_now == null) return;
            if (Writing)
            {
                Add(Left + 130, 640, 120, "Never mind", StopWriting);
                return;
            }
            Add(Left + Wide - 110, CodeTop, 110, Time.unscaledTime - _copied < 2 ? "Copied" : "Copy code", () =>
            {
                GUIUtility.systemCopyBuffer = _now.code;
                _copied = Time.unscaledTime;
                Sounds.PlayFlat("ui_click");
            });
            if (!InCrew)
            {
                Add(Left, CodeTop + 60, 160, "Type a friend's code", () =>
                {
                    _naming = false;
                    Write("", text => Do(() => Home.JoinCrew(text.Trim())));
                });
                return;
            }
            var crew = _now.crew;
            AddStyled(new Rect(Left + Wide - 130, 636, 130, 34), _sure == 0 ? "Sure?" : "Leave crew", "leave", () =>
            {
                if (_sure != 0) _sure = 0;
                else Do(Home.LeaveCrew);
            });
            if (!crew.leading) return;
            if (crew.job)
                Add(Left + Wide / 2 - 60, 640, 120, _sure == Ending ? "Sure?" : "End the job", () =>
                {
                    if (_sure != Ending) _sure = Ending;
                    else Do(Home.EndCrewJob);
                });
            Add(Left + Wide - 80, 72, 80, "Rename", () =>
            {
                _naming = true;
                Write(crew.name, text => Do(() => Home.NameCrew(text)));
            });
            for (int i = 1; i < crew.members.Length; i++)
            {
                int slot = i;
                string name = crew.members[i].name;
                bool sure = _sure == slot && _sureOf == name;
                AddStyled(new Rect(Left + Wide - 90, Top + i * Row + 2, 84, 32), sure ? "Sure?" : "Kick", "kick", () =>
                {
                    if (!sure) (_sure, _sureOf) = (slot, name);
                    else Do(() => Home.KickFromCrew(slot, name));
                });
            }
            for (int i = 0; i < Colors.Length; i++)
            {
                int color = i;
                AddColor(new Rect(Left + 44 + i * 44, CodeTop + 64, 32, 32), Colors[i], crew.color == i, () => Do(() => Home.ColorCrew(color)));
            }
        }

        float CodeTop => InCrew ? Top + Mathf.Max(_now.crew.most, 1) * Row + 28 : 200;

        protected override void Draw(float w)
        {
            Gui.Fill(new Rect(0, 0, w, 720), new Color(0.02f, 0.02f, 0.04f, 0.9f));
            Gui.Panel(new Rect(Left - 28, 44, Wide + 56, 634));
            if (_now == null) return;
            bool naming = Writing && _naming;
            var color = InCrew ? ColorOf(_now.crew.color) : Gui.Ink;
            Gui.Text(new Rect(Left, 66, Wide - 90, 40), naming ? Typing : InCrew ? _now.crew.name : "No crew yet", 28, naming ? Gui.Accent : color, TextAnchor.MiddleLeft, true);
            if (InCrew)
                for (int i = 0; i < _now.crew.most; i++)
                {
                    var line = new Rect(Left, Top + i * Row, Wide, Row - 4);
                    Gui.Fill(line, Gui.Palette.Panel2);
                    var who = _now.crew.members.ElementAtOrDefault(i);
                    if (who == null)
                    {
                        Gui.Text(new Rect(line.x + 34, line.y, 300, line.height), "Open", 17, Gui.Palette.Faint, TextAnchor.MiddleLeft);
                        continue;
                    }
                    Gui.Fill(new Rect(line.x + 12, line.center.y - 5, 10, 10), who.on ? color : Gui.Palette.Faint);
                    Gui.Text(new Rect(line.x + 34, line.y, 330, line.height), who.name + (who.you ? " (you)" : ""), 18, who.on ? Gui.Ink : Gui.Dim, TextAnchor.MiddleLeft, who.you);
                    if (who.leader) Gui.Draw(new Vector2(line.x + 440, line.center.y), 24, "icon_leader", color);
                    string note = who.leader || who.on ? "" : "Away";
                    Gui.Text(new Rect(line.x + 340, line.y, 120, line.height), note, 15, Gui.Dim, TextAnchor.MiddleRight);
                }
            else KeyCaps.Line(new Rect(Left, Top, Wide, 28), $"Walk up to somebody and press {KeyCaps.Of(Act.Other)}, or send them your code.", 17, Gui.Dim, TextAnchor.UpperLeft);
            Gui.Text(new Rect(Left, CodeTop, 90, 26), InCrew ? "Code" : "Your code", 17, Gui.Dim, TextAnchor.MiddleLeft);
            if (InCrew && _now.crew.leading) Gui.Draw(new Vector2(Left + 18, CodeTop + 80), 32, "icon_crew_color", Gui.Dim); // beside the colors
            Gui.Text(new Rect(Left + 96, CodeTop - 4, 260, 34), _now.code, 26, Gui.Accent, TextAnchor.MiddleLeft, true);
            if (Writing && !_naming)
            {
                Gui.Fill(new Rect(Left, CodeTop + 56, 260, 40), Gui.Palette.Bg);
                Gui.Text(new Rect(Left + 12, CodeTop + 56, 240, 40), Typing.ToUpperInvariant(), 24, Gui.Ink, TextAnchor.MiddleLeft, true);
                Gui.Text(new Rect(Left + 274, CodeTop + 56, 280, 40), "Their code, then Enter", 16, Gui.Dim, TextAnchor.MiddleLeft);
            }
        }
    }
}
