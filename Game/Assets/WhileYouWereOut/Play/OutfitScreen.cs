using System;
using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>What you wear at home and on a job. Everybody sees it, and what you wore on a job stays on the tape. It goes over the pause screen, which waits until this is Done.</summary>
    public sealed class OutfitScreen : MonoBehaviour
    {
        const float Swatch = 28, Side = 112, Gap = 8, HomeTop = 122, JobTop = 520;
        const int Across = 10;

        OnlineHouse _online; // null when playing offline, and then it only lasts until the game's closed
        string _home, _job, _trouble;
        int _opened;
        bool _asking;

        public bool Done { get; private set; }

        public static OutfitScreen Open(OnlineHouse online)
        {
            var screen = new GameObject("Outfits").AddComponent<OutfitScreen>();
            (screen._online, screen._home, screen._job, screen._opened) = (online, Skins.AtHome, Skins.OnJob, Time.frameCount);
            screen.TakePictures();
            return screen;
        }

        void TakePictures() => ToolPictures.TakeOutfits(Outfits.Split(_home).hair, Outfits.Split(_job).hair);

        /// <summary>The first takes the mohawk off. They're to the right of what each half is called.</summary>
        static IEnumerable<(string hair, bool job, Rect area)> Hair()
        {
            foreach (bool job in new[] { false, true })
                for (int i = 0; i <= Outfits.Mohawks.Length; i++)
                    yield return (i == 0 ? "" : Outfits.Mohawks[i - 1], job, new Rect(Gui.Width / 2 + 170 + i * (Swatch + 6), (job ? JobTop : HomeTop) - 35, Swatch, Swatch));
        }

        static Rect BackAt => new Rect(Gui.Width / 2 - 80, 664, 160, 42);

        static IEnumerable<(string id, bool job, Rect area)> Choices()
        {
            float wide = Across * (Side + Gap) - Gap;
            for (int i = 0; i < Outfits.Home.Length; i++)
                yield return (Outfits.Home[i], false, new Rect(Gui.Width / 2 - wide / 2 + i % Across * (Side + Gap), HomeTop + i / Across * (Side + 58 + Gap), Side, Side + 58));
            wide = Outfits.Job.Length * (Side + Gap) - Gap;
            for (int i = 0; i < Outfits.Job.Length; i++)
                yield return (Outfits.Job[i], true, new Rect(Gui.Width / 2 - wide / 2 + i * (Side + Gap), JobTop, Side, Side + 22));
        }

        void Update()
        {
            if (Time.frameCount <= _opened) return;
            if (Keys.Pause || Keys.Click && BackAt.Contains(Gui.Pointer))
            {
                Done = true;
                return;
            }
            if (!Keys.Click || _asking) return;
            foreach (var (id, job, area) in Choices())
                if (area.Contains(Gui.Pointer)) Change(job, id, Outfits.Split(job ? _job : _home).hair);
            foreach (var (hair, job, area) in Hair())
                if (area.Contains(Gui.Pointer)) Change(job, Outfits.Split(job ? _job : _home).skin, hair);
        }

        void Change(bool job, string skin, string hair)
        {
            string outfit = Outfits.Join(skin, hair);
            Pick(job ? _home : outfit, job ? outfit : _job);
        }

        async void Pick(string home, string job)
        {
            if (home == _home && job == _job) return;
            var (oldHome, oldJob) = (_home, _job);
            (_home, _job, _trouble, _asking) = (home, job, null, true);
            TakePictures();
            try
            {
                if (_online != null) await _online.PickOutfits(home, job);
                Skins.Wear(home, job); // even if this was closed while it was asking
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                (_home, _job) = (oldHome, oldJob);
                _trouble = e is Online.Refused ? e.Message : "Can't reach the server.";
            }
            finally
            {
                _asking = false;
            }
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return; // the pause screen stops drawing until it's done
            Gui.Begin();
            float w = Gui.Width;
            Gui.Fill(new Rect(0, 0, w, 720), new Color(0.02f, 0.02f, 0.04f, 0.94f));
            Gui.Text(new Rect(0, 24, w, 50), "Outfits", 34, Gui.Ink, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(0, 86, w, 30), "At home", 20, Gui.Ink, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(0, JobTop - 36, w, 30), "On the job", 20, Gui.Ink, TextAnchor.MiddleCenter, true);
            foreach (var (id, job, area) in Choices())
            {
                var (skin, hair) = Outfits.Split(job ? _job : _home);
                Gui.Button(area, "", on: id == skin);
                ToolPictures.Draw(new Rect(area.center.x - area.height / 2 + 3, area.y + 3, area.height - 6, area.height - 6), Outfits.Join(id, hair));
            }
            foreach (var (hair, job, area) in Hair())
            {
                bool on = hair == Outfits.Split(job ? _job : _home).hair;
                if (on) Gui.Fill(new Rect(area.x - 3, area.y - 3, area.width + 6, area.height + 6), Gui.Accent);
                Gui.Button(area, hair == "" ? "X" : "", 15);
                if (hair != "") Gui.Fill(new Rect(area.x + 2, area.y + 2, area.width - 4, area.height - 4), RobberBody.ColorOf(hair));
            }
            foreach (float top in new[] { HomeTop, JobTop }) Gui.Text(new Rect(w / 2 + 40, top - 36, 120, 30), "Mohawk", 16, Gui.Dim, TextAnchor.MiddleRight);
            if (_trouble != null) Gui.Text(new Rect(0, 62, w, 24), _trouble, 15, Gui.Bad, TextAnchor.MiddleCenter, true);
            Gui.Button(BackAt, "Back", 18);
        }
    }
}
