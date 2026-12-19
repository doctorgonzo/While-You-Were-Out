using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Runs the game: walk the neighborhood, build and prove your house, rob the others, watch the tapes.</summary>
    public sealed class Prototype : MonoBehaviour
    {
        const float EndPause = 2.8f;

        EntityState[] _before;
        AudioSource[] _buzz;
        float _ended = -1, _help = 14;
        bool _paused;
        int _pressed, _logged;
        Light _moon;
        HouseLayout _house;
        StartScreen _start;
        Neighborhood.Lot _robbing; // the neighbor being robbed, or null
        OnlineHouse _home; // your house on the server, or null offline
        string _who, _waitingFor, _notice;
        float _noticeLeft;
        System.Action _retry;
        GameObject _waitingEyes;

        public BreakIn BreakIn { get; private set; }
        public HouseView View { get; private set; }
        public RobberPlayer Player { get; private set; }
        public Surveillance Surveillance { get; private set; }
        public TapeScreen Tapes { get; private set; }
        public Builder Builder { get; private set; }
        public Neighborhood Street { get; private set; }
        public StreetPlayer Walker { get; private set; }

        /// <summary>The hour in the neighborhood. Tests can set it.</summary>
        public float? FixedHour { get; set; }
        float Hour => FixedHour ?? TownClock.HourAt(System.DateTime.UtcNow + (_home?.Ahead ?? System.TimeSpan.Zero));

        /// <summary>Set before Start to drive the burglar with something other than a person.</summary>
        public IRobberControls Controls;

        void Start()
        {
            SetMood();
            Controls ??= Autopilot.FromEditor(this);
            if (Controls == null)
            {
                _start = StartScreen.Open();
                return;
            }
            _house = DemoHouse.Create();
            BeginBreakIn(false);
        }

        void OpenBuilder()
        {
            Builder = Builder.Open(_home);
            SetDaylight(true);
            SetPaused(false);
        }

        void CloseBuilder()
        {
            var wants = Builder.Wants;
            _house = Builder.House;
            Destroy(Builder.gameObject);
            Builder = null;
            _help = 14;
            if (wants == Builder.Wish.Outside)
            {
                GoOutside();
                return;
            }
            SetDaylight(false);
            BeginBreakIn(wants == Builder.Wish.Prove);
        }

        /// <summary>Opens the street, after asking the server who lives on it.</summary>
        async void GoOutside()
        {
            if (_home == null)
            {
                OpenStreet(Builder.Current());
                return;
            }
            Wait("Finding your street...");
            try
            {
                var plan = await _home.FindStreet();
                if (!this || !_waitingEyes) return;
                StopWaiting();
                OpenStreet(_home.House, plan);
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is System.FormatException)
            {
                if (!this || !_waitingEyes) return;
                _waitingFor = e is Online.Refused ? e.Message : e is System.FormatException ? "This version of the game can't read the street. Is it up to date?" : "Can't reach the server.";
                _retry = GoOutside;
            }
        }

        void Wait(string forWhat)
        {
            _waitingFor = forWhat;
            _retry = null;
            if (_waitingEyes) return;
            _waitingEyes = new GameObject("Waiting");
            var eyes = _waitingEyes.AddComponent<Camera>();
            eyes.clearFlags = CameraClearFlags.SolidColor;
            eyes.backgroundColor = new Color(0.03f, 0.035f, 0.055f);
            eyes.cullingMask = 0;
            _waitingEyes.AddComponent<AudioListener>();
        }

        void StopWaiting()
        {
            DestroyImmediate(_waitingEyes);
            _waitingEyes = null;
            _retry = null;
        }

        void GoOffline()
        {
            _home.Dispose();
            _home = null;
            _who = null;
            StopWaiting();
            GoOutside();
        }

        void OpenStreet(HouseLayout mine, OnlineHouse.StreetPlan plan = null)
        {
            Street = Neighborhood.Open(mine, plan);
            GoWalking(null);
        }

        /// <summary>Out on the street: at your own door, or in the van outside a house.</summary>
        void GoWalking(Neighborhood.Lot drivingFrom)
        {
            Walker = StreetPlayer.Open(Street, drivingFrom);
            _ended = -1;
            _help = 14;
            SetPaused(false);
        }

        /// <summary>From outside, only the outside of a neighbor's house is known. The rest comes once you're robbing it.</summary>
        async void BeginRobbing(Neighborhood.Lot lot)
        {
            var walker = Walker;
            if (lot.Neighbor != null)
            {
                _askingToRob = true;
                try
                {
                    var house = await _home.Rob(lot.Neighbor.Lot);
                    if (!this || !walker || Walker != walker) return;
                    lot.House = house;
                    Street.Rebuild(lot);
                }
                catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is System.FormatException)
                {
                    if (!this || !walker || Walker != walker) return;
                    Notify(e is Online.Refused ? e.Message : "Can't reach the server.");
                    walker.NeverMind();
                    return;
                }
                finally
                {
                    _askingToRob = false;
                }
            }
            BeginRobbery(lot);
        }

        bool _askingToRob;

        void Notify(string notice)
        {
            _notice = notice;
            _noticeLeft = 5;
        }

        void BeginRobbery(Neighborhood.Lot lot)
        {
            Destroy(Walker.gameObject);
            Walker = null;
            _robbing = lot;
            _house = lot.House;
            _help = 14;
            Street.Center(lot);
            BreakIn = lot.Job;
            BreakIn.StartHour = Hour;
            View = lot.View;
            View.ParkVan();
            Sounds.PlayFlat("van_door");
            BeginPlaying();
        }

        void EndRobbery()
        {
            var lot = _robbing;
            bool died = BreakIn.Outcome == Outcome.Died;
            _robbing = null;
            Destroy(Player.gameObject);
            Destroy(Surveillance.gameObject);
            View = null;
            Street.Center(null);
            if (lot.Neighbor != null) lot.House = lot.Neighbor.House;
            Street.Rebuild(lot);
            GoWalking(died ? null : lot);
        }

        void SetSky()
        {
            float hour = Hour;
            var eyes = Walker ? Walker.Eyes : Player.Eyes;
            bool dark = Sky.IsDark(hour);
            Sky.Set(hour, _moon, eyes, Street.Turn);
            Street.Look(eyes.transform.position, dark);
            if (Walker) Walker.Dark = dark;
            else Player.Dark = dark;
        }

        /// <summary>Building happens in plain daylight, and robbing at night.</summary>
        void SetDaylight(bool day)
        {
            RenderSettings.fog = !day;
            RenderSettings.fogColor = new Color(0.02f, 0.03f, 0.06f);
            RenderSettings.fogStartDistance = 16;
            RenderSettings.fogEndDistance = 48;
            _moon.transform.rotation = Quaternion.Euler(48, 35, 0);
            RenderSettings.ambientLight = day ? new Color(0.5f, 0.52f, 0.56f) : new Color(0.13f, 0.15f, 0.2f);
            _moon.color = day ? new Color(1f, 0.96f, 0.88f) : new Color(0.55f, 0.65f, 0.9f);
            _moon.intensity = day ? 1.1f : 0.35f;
        }

        void SetMood()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.skybox = null;
            RenderSettings.reflectionIntensity = 0.2f;
            RenderSettings.fogMode = FogMode.Linear;
            _moon = new GameObject("Moon").AddComponent<Light>();
            _moon.transform.SetParent(transform);
            _moon.type = LightType.Directional;
            _moon.shadows = LightShadows.Soft;
            SetDaylight(false);
        }

        void BeginBreakIn(bool proving)
        {
            BreakIn = new BreakIn(_house, proving);
            View = HouseView.Build(BreakIn);
            BeginPlaying();
        }

        /// <summary>Puts the burglar outside the house that's been set up.</summary>
        void BeginPlaying()
        {
            _before = (EntityState[])BreakIn.States.Clone();
            View.Show(_before);
            View.Robber.gameObject.SetActive(false);
            Player = RobberPlayer.Create(BreakIn);
            if (Controls != null) Player.Controls = Controls;
            Surveillance = Surveillance.Watch(BreakIn);
            _buzz = BreakIn.House.ElectricFloors.Select(f => Sounds.Loop("electric_hum", View.transform, f.Center.ToUnity())).ToArray();
            _ended = -1;
            _pressed = 0;
            _logged = BreakIn.Log.Count();
            SetPaused(false);
        }

        void SetPaused(bool paused)
        {
            _paused = paused;
            bool playing = !paused && Tapes == null && Builder == null && _ended < 0;
            if (Builder) Builder.enabled = !paused;
            Time.timeScale = paused ? 0 : 1;
            AudioListener.pause = paused;
            Cursor.lockState = playing && Controls == null ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !playing;
        }

        void Update()
        {
            if (_start)
            {
                if (!_start.Done) return;
                if (_start.SignedIn != null)
                {
                    _who = _start.SignedIn.Name;
                    _home = new OnlineHouse(_start.SignedIn);
                }
                Destroy(_start.gameObject);
                _start = null;
                GoOutside();
                return;
            }

            var keys = Keyboard.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame) SetPaused(!_paused);
            if (_paused)
            {
                if (keys != null && keys.qKey.wasPressedThisFrame) Quit();
                else if (keys != null && keys.bKey.wasPressedThisFrame && !Builder && !_waitingEyes && Controls == null) GoBuild();
                else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) SetPaused(false);
                return;
            }

            if (_waitingEyes)
            {
                if (_retry == null) return;
                if (keys != null && keys.oKey.wasPressedThisFrame) GoOffline();
                else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) _retry();
                return;
            }

            if (Builder)
            {
                if (Builder.Wants != Builder.Wish.None) CloseBuilder();
                return;
            }

            if (Tapes)
            {
                if (Tapes.WantsToBuild && Controls == null) GoBuild();
                else if (Tapes.WantsAnotherGo) StartOver();
                return;
            }

            if (Street) SetSky();
            _help -= Time.deltaTime;
            _noticeLeft -= Time.deltaTime;
            if (Walker)
            {
                if (Walker.Wants == StreetPlayer.Wish.Build) GoBuild();
                else if (Walker.Wants == StreetPlayer.Wish.Rob && !_askingToRob) BeginRobbing(Walker.Target);
                return;
            }

            for (int id = 1; id < BreakIn.States.Length; id++) View.Show(id, BreakIn.States[id]);

            View.ShowLog(BreakIn.Log, BreakIn.Time);

            int logged = BreakIn.Log.Count();
            if (logged > _logged) Sounds.Play("panel_beep", BreakIn.House.AlarmPanel.ToUnity());
            _logged = logged;

            int pressed = Enumerable.Range(0, BreakIn.House.Plates.Count).Count(i => BreakIn.StateOf(EntityKind.Plate, i) == 1);
            if (pressed > _pressed) Sounds.Play("plate_click", Player.transform.position);
            _pressed = pressed;
            for (int i = 0; i < _buzz.Length; i++)
                if (BreakIn.StateOf(EntityKind.ElectricFloor, i) == 1 && !_buzz[i].isPlaying && !BreakIn.Over) _buzz[i].Play();

            if (!BreakIn.Over) return;
            if (_ended < 0)
            {
                _ended = 0;
                if (BreakIn.Outcome == Outcome.Died)
                    Sounds.Play(BreakIn.CauseOfDeath == "Electrocuted" ? "zap" : "pit_fall", Player.transform.position);
                else if (!BreakIn.Proving)
                {
                    Sounds.PlayFlat("van_door");
                    Sounds.PlayFlat("van_drive_off", 0.6f);
                }
            }
            _ended += Time.deltaTime;
            if (_ended < EndPause) return;
            if (_robbing != null) EndRobbery();
            else if (!BreakIn.Proving) OpenTapes();
            else
            {
                bool proved = BreakIn.Outcome == Outcome.Proved;
                GoBuild();
                if (proved) Builder.MarkProved();
            }
        }

        void OpenTapes()
        {
            Player.gameObject.SetActive(false);
            foreach (var buzz in _buzz) buzz.Stop();

            // From here on, only what a server would send the owner.
            var tapes = new List<Tape>();
            for (int i = 0; i < BreakIn.House.Cameras.Count; i++)
                tapes.Add(Tape.Cut(Surveillance.Recording, BreakIn, i));
            bool died = BreakIn.Outcome == Outcome.Died;
            string headline = died ? "Your house got one." : BreakIn.StolenValue > 0 ? "Someone's been here." : "Someone had a look around.";
            Tapes = TapeScreen.Open(View, BreakIn.House, _before, tapes, BreakIn.Log.ToList(), BreakIn.Stolen.ToList(), headline);

            SetPaused(false);
        }

        void StartOver()
        {
            ClearAway();
            _help = 5;
            BeginBreakIn(false);
        }

        void GoBuild()
        {
            ClearAway();
            _ended = -1;
            OpenBuilder();
        }

        void ClearAway()
        {
            if (Tapes) Destroy(Tapes.gameObject);
            if (View) Destroy(View.gameObject);
            if (Player) Destroy(Player.gameObject);
            if (Surveillance) Destroy(Surveillance.gameObject);
            if (Walker) Destroy(Walker.gameObject);
            if (Street) Destroy(Street.gameObject);
            Tapes = null;
            Walker = null;
            Street = null;
            _robbing = null;
        }

        public static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void OnDestroy()
        {
            _home?.Dispose();
            Time.timeScale = 1;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || _start) return;
            GUI.depth = -1;
            Gui.Begin();
            float w = Gui.Width;
            if (_waitingEyes) DrawWaiting(w);
            else if (Walker) DrawStreet(w);
            else if (!Tapes && !Builder) DrawPlaying(w);
            if (!_paused) return;
            Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, 0.7f));
            Gui.Text(new Rect(0, 300, w, 50), "Paused", 36, Gui.Ink, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(0, 355, w, 30), Builder || _waitingEyes || Controls != null ? "Click to go back     Q to quit" : "Click to go back     B to build     Q to quit", 18, Gui.Dim, TextAnchor.MiddleCenter);
            Gui.Text(new Rect(24, 680, 600, 24), _who != null ? "Signed in as " + _who : "Offline", 15, Gui.Dim);
            Gui.Text(new Rect(0, 680, w - 24, 24), "Version " + Application.version, 15, Gui.Dim, TextAnchor.UpperRight);
        }

        void DrawWaiting(float w)
        {
            Gui.Text(new Rect(0, 320, w, 34), _waitingFor, 22, Gui.Ink, TextAnchor.MiddleCenter, true);
            if (_retry != null) Gui.Text(new Rect(0, 360, w, 28), "Click to try again     O to play offline", 18, Gui.Dim, TextAnchor.MiddleCenter);
        }

        void DrawStreet(float w)
        {
            if (_noticeLeft > 0) Gui.Text(new Rect(0, 300, w, 30), _notice, 20, Gui.Bad, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(w - 328, 22, 300, 30), TownClock.Show(Hour), 22, Gui.Ink, TextAnchor.UpperRight, true);
            if (Walker.Nearby != null) Gui.Text(new Rect(w - 628, 52, 600, 26), Walker.Nearby.CanRob || Walker.Nearby.IsMine ? Walker.Nearby.Label : Walker.Nearby.Label + ", nothing to rob yet", 17, Gui.Dim, TextAnchor.UpperRight);
            if (!Walker.Driving) Gui.Fill(new Rect(w / 2 - 2, 358, 4, 4), new Color(1, 1, 1, 0.75f));
            float y = Walker.Driving ? 600 : 400;
            if (Walker.Prompt != null) Gui.Text(new Rect(0, y, w, 30), "E   " + Walker.Prompt, 20, Gui.Ink, TextAnchor.MiddleCenter, true);
            if (Walker.OtherPrompt != null) Gui.Text(new Rect(0, y + 28, w, 30), "R   " + Walker.OtherPrompt, 20, Gui.Accent, TextAnchor.MiddleCenter, true);
            if (_help <= 0) return;
            var ink = Gui.Ink;
            ink.a = Mathf.Clamp01(_help / 2);
            Gui.Text(new Rect(28, 26, 700, 34), "Look around on foot. To rob a house, pull up outside it in the van.", 22, ink, bold: true);
            Gui.Text(new Rect(28, 60, 900, 26), "WASD move or drive    Shift run    Space jump    Ctrl crouch    E use    F flashlight    Esc pause", 16, ink);
        }

        void DrawPlaying(float w)
        {
            if (BreakIn.Over)
            {
                bool died = BreakIn.Outcome == Outcome.Died;
                Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, Mathf.Clamp01(_ended / (died ? 0.5f : 1.5f)) * 0.92f));
                string title = died ? BreakIn.CauseOfDeath : BreakIn.Proving ? "Proved" : "Got away";
                string detail = BreakIn.Proving ? died ? "Your house beat you. Change it or try again." : "Your house can go live." : died ? "Everything you were carrying stays here." : $"${BreakIn.StolenValue:n0} in the van.";
                if (BreakIn.Outcome == Outcome.Escaped && BreakIn.LockedSafes.Any())
                    detail += BreakIn.LockedValue > 0 ? $" The safe had ${BreakIn.LockedValue:n0} in it." : " The safe was empty.";
                Gui.Text(new Rect(0, 300, w, 60), title, 46, died ? Gui.Bad : Gui.Accent, TextAnchor.MiddleCenter, true);
                Gui.Text(new Rect(0, 362, w, 30), detail, 20, Gui.Ink, TextAnchor.MiddleCenter);
                return;
            }

            Gui.Fill(new Rect(w / 2 - 2, 358, 4, 4), new Color(1, 1, 1, 0.75f));
            if (Player.Prompt != null) Gui.Text(new Rect(0, 400, w, 30), "E   " + Player.Prompt, 20, Gui.Ink, TextAnchor.MiddleCenter, true);
            if (Player.OtherPrompt != null) Gui.Text(new Rect(0, 428, w, 30), "R   " + Player.OtherPrompt, 20, Gui.Ink, TextAnchor.MiddleCenter, true);
            if (Player.HoldProgress > 0) Gui.Fill(new Rect(w / 2 - 80, 462, 160 * Player.HoldProgress, 5), Gui.Accent);

            if (BreakIn.Proving)
                Gui.Text(new Rect(w - 428, 676, 400, 26), BreakIn.Checked < BreakIn.House.Loot.Count ? $"{BreakIn.Checked} of {BreakIn.House.Loot.Count} reached" : "Now get out", 24, Gui.Accent, TextAnchor.UpperRight, true);

            float y = 676;
            var pocketed = BreakIn.House.Loot.Where((_, i) => BreakIn.StateOf(EntityKind.Loot, i) == LootState.Pocketed).ToList();
            if (BreakIn.Held >= 0)
            {
                Gui.Text(new Rect(28, y, 600, 26), $"Carrying the {BreakIn.House.Loot[BreakIn.Held].Name}     G  Put down where you're looking", 18, Gui.Ink);
                y -= 26;
            }
            if (pocketed.Count > 0) Gui.Text(new Rect(28, y, 700, 26), "Pockets: " + string.Join(", ", pocketed.Select(l => l.Name)), 18, Gui.Ink);
            if (BreakIn.KnownValue > 0)
                Gui.Text(new Rect(w - 328, 676, 300, 26), $"${BreakIn.KnownValue:n0}", 24, Gui.Accent, TextAnchor.UpperRight, true);

            if (_help <= 0) return;
            var ink = Gui.Ink;
            ink.a = Mathf.Clamp01(_help / 2);
            Gui.Text(new Rect(28, 26, 600, 34), BreakIn.Proving ? "Prove it: touch everything worth stealing, then get out alive." : "Case the place, get in, carry it back to the van.", 22, ink, bold: true);
            Gui.Text(new Rect(28, 60, 900, 26), "WASD move    Shift run    Space jump    Ctrl crouch    E use    Click swing    F flashlight    Esc pause", 16, ink);
        }
    }
}
