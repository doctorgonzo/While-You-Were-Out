using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>What you wear at home and on a job, and what you sound like, and on the other tab, how your van's painted. Everybody sees it, and what you wore on a job stays on the tape. It goes over the pause screen, which waits until this is Done.</summary>
    public sealed class OutfitScreen : MonoBehaviour
    {
        const float Swatch = 28, Side = 112, Gap = 8, HomeTop = 122, JobTop = 520;
        const int Across = 10;

        OnlineHouse _online; // null when playing offline, and then it only lasts until the game's closed
        string _home, _job, _van, _voice, _trouble; // the voice is empty until it's picked
        bool _vans, _hats, _hatsForJob; // which tab it's on, and whose hat it's picking
        int _opened;
        bool _asking;

        public bool Done { get; private set; }

        public static OutfitScreen Open(OnlineHouse online)
        {
            var screen = new GameObject("Outfits").AddComponent<OutfitScreen>();
            (screen._online, screen._home, screen._job, screen._van, screen._voice, screen._opened) = (online, Skins.AtHome, Skins.OnJob, Skins.Van, Skins.PickedVoice, Time.frameCount);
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
        static Rect UnlockAt => new Rect(Gui.Width / 2 + 100, 664, 160, 42);

        bool CanUnlock => Locked && _online.CanBuy;
        float _checkUntil, _nextCheck; // after the browser's opened, it keeps asking whether premium came through

        static Rect TabAt(int tab) => new Rect(Gui.Width / 2 - 248 + tab * 168, 18, 160, 40);
        static readonly string[] Tabs = { "You", "Hats", "Van" };
        int Tab => _vans ? 2 : _hats ? 1 : 0;

        static Rect ForAt(bool job) => new Rect(Gui.Width / 2 + (job ? 4 : -164), 84, 160, 34);

        /// <summary>The first is no hat at all.</summary>
        static IEnumerable<(string hat, Rect area)> Hats()
        {
            const int across = 7;
            const float wide = 150, tall = 164, gap = 10;
            for (int i = 0; i <= Outfits.Hats.Length; i++)
                yield return (i == 0 ? "" : Outfits.Hats[i - 1], new Rect(Gui.Width / 2 - (across * (wide + gap) - gap) / 2 + i % across * (wide + gap), 132 + i / across * (tall + gap), wide, tall));
        }

        string HatOn(string hat) => _hatsForJob ? ToolPictures.ForJob(Outfits.Split(_job).skin, hat) : Outfits.Join(Outfits.Split(_home).skin, hat);

        void TakeHats() => ToolPictures.TakeHeads(Hats().Select(h => HatOn(h.hat)));

        const int VansAcross = 5, VanRows = 2;
        int _vanRow; // the first one showing

        static int LastVanRow => Mathf.Max(0, (Outfits.Vans.Length + VansAcross - 1) / VansAcross - VanRows);

        /// <summary>The ones that are scrolled into view.</summary>
        IEnumerable<(string id, Rect area)> Vans()
        {
            const float wide = 216, tall = 200, gap = 14;
            int first = _vanRow * VansAcross;
            for (int i = 0; i < VansAcross * VanRows && first + i < Outfits.Vans.Length; i++)
                yield return (Outfits.Vans[first + i], new Rect(Gui.Width / 2 - (VansAcross * (wide + gap) - gap) / 2 + i % VansAcross * (wide + gap), 140 + i / VansAcross * (tall + gap), wide, tall));
        }

        static IEnumerable<(string id, bool job, Rect area)> Choices()
        {
            float wide = Across * (Side + Gap) - Gap;
            for (int i = 0; i < Outfits.Home.Length; i++)
                yield return (Outfits.Home[i], false, new Rect(Gui.Width / 2 - wide / 2 + i % Across * (Side + Gap), HomeTop + i / Across * (Side + 58 + Gap), Side, Side + 58));
            wide = Outfits.Job.Length * (Side + Gap) - Gap;
            for (int i = 0; i < Outfits.Job.Length; i++)
                yield return (Outfits.Job[i], true, new Rect(Gui.Width / 2 - wide / 2 + i * (Side + Gap), JobTop, Side, Side + 22));
        }

        /// <summary>To the left of the job outfits, and free for everybody.</summary>
        static Rect VoiceAt(int which) => new Rect(Gui.Width / 2 - 596 + which % 2 * 111, JobTop + which / 2 * 48, 105, 42);
        static readonly string[] VoiceNames = { "Low man", "High man", "Low woman", "High woman" };

        bool Locked => _online != null && _online.Locked;

        bool IsShut(string id, bool job) => Locked && Array.IndexOf(job ? Outfits.FreeJob : Outfits.FreeHome, id) < 0;
        bool IsShut(string hair) => Locked && hair != "";
        bool IsShutVan(string id) => id == Outfits.PearlVan ? _online != null && !_online.Purse.HasPearl : Locked && id != Outfits.Vans[0];

        /// <summary>Dimmed, with a tip saying why.</summary>
        static void Shut(Rect area, string why = "Premium")
        {
            Gui.Fill(area, new Color(0, 0, 0, 0.6f));
            Gui.TipOver(area, why);
        }

        void Update()
        {
            if (Time.frameCount <= _opened) return;
            if (Keys.Pause || Keys.Click && BackAt.Contains(Gui.Pointer))
            {
                Sounds.PlayFlat("ui_back");
                Done = true;
                return;
            }
            if (Locked && Time.unscaledTime < _checkUntil && Time.unscaledTime >= _nextCheck) CheckPremium();
            if (_vans) _vanRow = Mathf.Clamp(_vanRow - Keys.Scroll, 0, LastVanRow);
            if (!Keys.Click) return;
            if (CanUnlock && UnlockAt.Contains(Gui.Pointer))
            {
                Unlock();
                return;
            }
            for (int tab = 0; tab < Tabs.Length; tab++)
                if (TabAt(tab).Contains(Gui.Pointer))
                {
                    (_hats, _vans) = (tab == 1, tab == 2);
                    Sounds.PlayFlat("ui_click");
                    if (_vans)
                    {
                        ToolPictures.TakeVans();
                        _vanRow = Mathf.Clamp(Array.IndexOf(Outfits.Vans, _van) / VansAcross, 0, LastVanRow); // so theirs is showing
                    }
                    if (_hats) TakeHats();
                    return;
                }
            if (_asking) return;
            if (_hats)
            {
                foreach (bool job in new[] { false, true })
                    if (ForAt(job).Contains(Gui.Pointer))
                    {
                        _hatsForJob = job;
                        Sounds.PlayFlat("ui_click");
                        TakeHats();
                    }
                foreach (var (hat, area) in Hats())
                    if (area.Contains(Gui.Pointer) && !IsShut(hat))
                    {
                        Sounds.PlayFlat("ui_click");
                        Change(_hatsForJob, Outfits.Split(_hatsForJob ? _job : _home).skin, hat);
                    }
                return;
            }
            if (_vans)
            {
                foreach (var (id, area) in Vans())
                    if (area.Contains(Gui.Pointer) && !IsShutVan(id))
                    {
                        Sounds.PlayFlat("ui_click");
                        Pick(_home, _job, id, _voice);
                    }
                return;
            }
            for (int i = 0; i < VoiceNames.Length; i++)
                if (VoiceAt(i).Contains(Gui.Pointer))
                {
                    Sounds.PlayFlat(TalkWheel.Voiced("chat_here", Outfits.Voices[i])); // so they know what they're picking
                    Pick(_home, _job, _van, Outfits.Voices[i]);
                }
            foreach (var (id, job, area) in Choices())
                if (area.Contains(Gui.Pointer) && !IsShut(id, job))
                {
                    Sounds.PlayFlat("ui_click");
                    Change(job, id, Outfits.Split(job ? _job : _home).hair);
                }
            foreach (var (hair, job, area) in Hair())
                if (area.Contains(Gui.Pointer) && !IsShut(hair))
                {
                    Sounds.PlayFlat("ui_click");
                    Change(job, Outfits.Split(job ? _job : _home).skin, hair);
                }
        }

        async void Unlock()
        {
            if (_asking) return;
            (_asking, _trouble) = (true, null);
            try
            {
                Application.OpenURL(await _online.PremiumLink());
                (_checkUntil, _nextCheck) = (Time.unscaledTime + 600, Time.unscaledTime + 5);
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused)
            {
                _trouble = Online.Explain(e);
            }
            finally
            {
                _asking = false;
            }
        }

        async void CheckPremium()
        {
            _nextCheck = Time.unscaledTime + 3;
            try
            {
                await _online.CheckPremium();
            }
            catch (Exception e) when (Online.Unreachable(e))
            {
            }
        }

        void Change(bool job, string skin, string hair)
        {
            string outfit = Outfits.Join(skin, hair);
            Pick(job ? _home : outfit, job ? outfit : _job, _van, _voice);
        }

        async void Pick(string home, string job, string van, string voice)
        {
            if (home == _home && job == _job && van == _van && voice == _voice) return;
            var (oldHome, oldJob, oldVan, oldVoice) = (_home, _job, _van, _voice);
            (_home, _job, _van, _voice, _trouble, _asking) = (home, job, van, voice, null, true);
            TakePictures();
            try
            {
                if (_online != null) await _online.PickOutfits(home, job, van, voice);
                Skins.Wear(home, job, van, voice); // even if this was closed while it was asking
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                (_home, _job, _van, _voice) = (oldHome, oldJob, oldVan, oldVoice);
                _trouble = Online.Explain(e);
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
            for (int tab = 0; tab < Tabs.Length; tab++) Gui.Button(TabAt(tab), Tabs[tab], 20, on: tab == Tab);
            if (_trouble != null) Gui.Text(new Rect(0, 62, w, 24), _trouble, 15, Gui.Bad, TextAnchor.MiddleCenter, true);
            Gui.Button(BackAt, "Back", 18);
            if (CanUnlock)
            {
                Gui.Button(UnlockAt, Time.unscaledTime < _checkUntil ? "Waiting..." : "Premium", 18);
                Gui.TipOver(UnlockAt, "Bought it on itch.io? Unlock everything");
            }
            if (_hats)
            {
                foreach (bool job in new[] { false, true }) Gui.Button(ForAt(job), job ? "On the job" : "At home", 16, on: job == _hatsForJob);
                string now = Outfits.Split(_hatsForJob ? _job : _home).hair;
                foreach (var (hat, area) in Hats())
                {
                    Gui.Button(area, "", on: hat == now || hat == "" && !Outfits.IsHat(now));
                    ToolPictures.Draw(new Rect(area.x + 4, area.y + 10, area.width - 8, area.width - 8), ToolPictures.Head + HatOn(hat));
                    if (IsShut(hat)) Shut(area);
                }
                Gui.Tip();
                return;
            }
            if (_vans)
            {
                foreach (var (id, area) in Vans())
                {
                    Gui.Button(area, "", on: id == _van);
                    ToolPictures.Draw(new Rect(area.x + 6, area.y + 2, area.width - 12, area.height - 4), id);
                    if (IsShutVan(id)) Shut(area, id == Outfits.PearlVan ? $"Pearl paint. ${Shop.PearlPrice:n0} from the man on the phone" : "Premium");
                }
                if (LastVanRow > 0) Gui.Text(new Rect(0, 580, w, 24), _vanRow < LastVanRow ? "Scroll for more" : "Scroll back up for the rest", 15, Gui.Dim, TextAnchor.MiddleCenter);
                Gui.Tip();
                return;
            }
            Gui.Text(new Rect(0, 86, w, 30), "At home", 20, Gui.Ink, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(0, JobTop - 36, w, 30), "On the job", 20, Gui.Ink, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(VoiceAt(0).x, JobTop - 36, VoiceAt(1).xMax - VoiceAt(0).x, 30), "Voice", 20, Gui.Ink, TextAnchor.MiddleCenter, true);
            for (int i = 0; i < VoiceNames.Length; i++) Gui.Button(VoiceAt(i), VoiceNames[i], 13, on: Outfits.Voices[i] == Outfits.Voice(_voice, _home));
            foreach (var (id, job, area) in Choices())
            {
                var (skin, hair) = Outfits.Split(job ? _job : _home);
                Gui.Button(area, "", on: id == skin);
                ToolPictures.Draw(new Rect(area.center.x - area.height / 2 + 3, area.y + 3, area.height - 6, area.height - 6), job ? ToolPictures.ForJob(id, hair) : Outfits.Join(id, hair));
                if (IsShut(id, job)) Shut(area);
            }
            foreach (var (hair, job, area) in Hair())
            {
                bool on = hair == Outfits.Split(job ? _job : _home).hair;
                if (on) Gui.Fill(new Rect(area.x - 3, area.y - 3, area.width + 6, area.height + 6), Gui.Accent);
                Gui.Button(area, hair == "" ? "X" : "", 15);
                if (hair != "") Gui.Fill(new Rect(area.x + 2, area.y + 2, area.width - 4, area.height - 4), RobberBody.ColorOf(hair));
                if (IsShut(hair)) Shut(area);
            }
            foreach (float top in new[] { HomeTop, JobTop }) Gui.Text(new Rect(w / 2 + 40, top - 36, 120, 30), "Mohawk", 16, Gui.Dim, TextAnchor.MiddleRight);
            Gui.Tip();
        }
    }
}
