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

        /// <summary>How long you can do nothing at home before the house counts as empty.</summary>
        const float IdleLimit = 180;
        const float SayHomeEvery = 15;

        sealed class Lived
        {
            public bool Home, Asking;
            public float Idle, Next;
        }

        EntityState[] _before;
        AudioSource[] _buzz;
        float _ended = -1, _help = 14;
        bool _paused;
        int _logged;
        int[] _heard; // what state everything was in last frame
        Light _moon;
        HouseLayout _house;
        StartScreen _start;
        Neighborhood.Lot _robbing; // the neighbor being robbed, or null
        OnlineHouse _home; // your house on the server, or null offline
        string _who, _waitingFor, _notice;
        float _noticeLeft;
        System.Action _retry;
        OnlineJob _job; // the server's side of this break-in, or null offline
        HouseLayout _outside; // how the house being robbed looks to everyone else
        Lived _living = new Lived();
        List<(long id, bool seen)> _tapes = new List<(long, bool)>();
        GameObject _waitingEyes;

        public BreakIn BreakIn { get; private set; }
        public HouseView View { get; private set; }
        public RobberPlayer Player { get; private set; }
        public Surveillance Surveillance { get; private set; }
        public TapeScreen Tapes { get; private set; }
        public Builder Builder { get; private set; }
        public Neighborhood Street { get; private set; }
        public StreetPlayer Walker { get; private set; }

        /// <summary>The other people on the street, or null offline.</summary>
        public Passersby Passersby { get; private set; }

        /// <summary>The hour in the neighborhood. Tests can set it.</summary>
        public float? FixedHour { get; set; }
        float Hour => FixedHour ?? TownClock.HourAt(System.DateTime.UtcNow + (_home?.Ahead ?? System.TimeSpan.Zero));

        /// <summary>Set before Start to drive the burglar with something other than a person.</summary>
        public IRobberControls Controls;

        void Start()
        {
            SetMood();
            ToolPictures.Take();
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
            if (_home != null && wants == Builder.Wish.Prove)
            {
                ProveOnline();
                return;
            }
            SetDaylight(false);
            BeginBreakIn(wants == Builder.Wish.Prove);
        }

        /// <summary>A house only goes live if the server saw its owner get out of it.</summary>
        async void ProveOnline()
        {
            Wait("Locking up...");
            try
            {
                var (id, house) = await _home.Prove();
                if (!this || !_waitingEyes) return;
                StopWaiting();
                _house = house;
                SetDaylight(false);
                BeginBreakIn(true, id);
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                if (!this || !_waitingEyes) return;
                StopWaiting();
                Notify(Explain(e));
                OpenBuilder();
            }
        }

        static bool IsOnlineTrouble(System.Exception e) => Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate || e is System.FormatException;
        static string Explain(System.Exception e) => e is Online.Refused ? e.Message : e is System.FormatException ? "This version of the game can't read that. Is it up to date?" : "Can't reach the server.";

        /// <summary>Goes in to build. Online, that means making sure nobody's in there, and finding out what's gone.</summary>
        async void GoHome()
        {
            if (_home == null)
            {
                GoBuild();
                return;
            }
            var walker = Walker;
            try
            {
                var (burglar, robbed) = await _home.SayHome(true);
                if (!this || !walker || Walker != walker) return;
                if (burglar)
                {
                    Notify("Someone's in your house. You'll have to wait until they've gone.");
                    walker.NeverMind();
                    return;
                }
                if (robbed)
                {
                    await _home.Refresh();
                    if (!this || !walker || Walker != walker) return;
                    Notify("Someone's been in here. Check the tapes.");
                }
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                // With no server there are no burglars either, so there's no harm in building.
                if (!this || !walker || Walker != walker) return;
            }
            finally
            {
                _goingHome = false;
            }
            GoBuild();
        }

        /// <summary>Tells the server you're in, for as long as you're doing something there.</summary>
        void KeepHouse()
        {
            if (_home == null || _waitingEyes) return;
            bool home = !Walker && _robbing == null && (Builder || Player || Tapes && Surveillance); // testing counts
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            bool busy = keys != null && keys.anyKey.isPressed || mouse != null && (mouse.delta.ReadValue() != Vector2.zero || mouse.leftButton.isPressed || mouse.rightButton.isPressed);
            _living.Idle = busy || home && !_living.Home ? 0 : _living.Idle + Time.unscaledDeltaTime;
            if (home && !_living.Home) _living.Next = 0;
            bool left = _living.Home && !home;
            _living.Home = home;
            _living.Next -= Time.unscaledDeltaTime;
            if (_living.Asking || !left && (!home || _living.Next > 0)) return;
            _living.Next = SayHomeEvery;
            SayHome(home && _living.Idle < IdleLimit);
        }

        async void SayHome(bool home)
        {
            _living.Asking = true;
            try
            {
                var (burglar, robbed) = await _home.SayHome(home);
                if (!this || !Builder || !burglar && !robbed && !_home.Overtaken) return;
                // You nodded off, and somebody took their chance.
                ClearAway();
                Destroy(Builder.gameObject);
                Builder = null;
                Notify(burglar ? "You were away too long. Someone's in your house." : "You were away too long. Someone's been in your house.");
                GoOutside();
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                // The builder already says so if changes aren't getting through.
            }
            finally
            {
                _living.Asking = false;
            }
        }

        /// <summary>Opens the newest tapes you haven't seen, or the last ones again.</summary>
        async void WatchTapes()
        {
            var next = _tapes.Find(t => !t.seen);
            if (next.id == 0) next = _tapes[0];
            Destroy(Walker.gameObject);
            Walker = null;
            Destroy(Street.gameObject);
            Street = null;
            Wait("Rewinding the tapes...");
            try
            {
                var found = await _home.Watch(next.id);
                if (!this || !_waitingEyes) return;
                StopWaiting();
                SetDaylight(false);
                var job = new BreakIn(found.House) { StartHour = found.Hour };
                View = HouseView.Build(job);
                View.Show(job.States);
                Tapes = TapeScreen.Open(View, found.House, (EntityState[])job.States.Clone(), found.Tapes, found.Log, found.Stolen, found.Headline, job.ClockAt, true);
                SetPaused(false);
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                if (!this || !_waitingEyes) return;
                _waitingFor = Explain(e);
                _retry = GoOutside;
            }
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
                await _home.RefreshPurse();
                _tapes = await _home.ListTapes();
                if (!this || !_waitingEyes) return;
                StopWaiting();
                OpenStreet(_home.House, plan);
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                if (!this || !_waitingEyes) return;
                _waitingFor = Explain(e);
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
            Passersby = _home == null ? null : Passersby.Open(Street, _home); // it goes when the street does
            GoWalking(null);
        }

        /// <summary>Out on the street: at your own door, or in the van outside a house.</summary>
        void GoWalking(Neighborhood.Lot drivingFrom)
        {
            Walker = StreetPlayer.Open(Street, drivingFrom);
            if (Passersby) Passersby.You = Walker;
            (Walker.Home, Walker.Tell) = (_home, Notify);
            Walker.HasTapes = _tapes.Count > 0;
            Walker.Unwatched = _tapes.Count(t => !t.seen);
            if (Walker.Unwatched > 0 && drivingFrom == null) Notify("Someone's been in your house. The tapes are inside.");
            TellNews();
            _ended = -1;
            _help = 14;
            SetPaused(false);
        }

        /// <summary>From outside, only the outside of a neighbor's house is known. The rest comes once you're robbing it.</summary>
        async void BeginRobbing(Neighborhood.Lot lot)
        {
            var walker = Walker;
            _outside = lot.House;
            string id = null;
            if (_home != null)
            {
                _askingToRob = true;
                try
                {
                    var job = await _home.Rob(Street.NumberOf(lot));
                    if (!this || !walker || Walker != walker) return;
                    id = job.id;
                    lot.House = job.house;
                    Street.Rebuild(lot);
                    lot.Job.StartHour = job.hour;
                    Toolbelt.Read(job.tools, lot.Job.Tools);
                }
                catch (System.Exception e) when (IsOnlineTrouble(e))
                {
                    if (!this || !walker || Walker != walker) return;
                    Notify(Explain(e));
                    walker.NeverMind();
                    return;
                }
                finally
                {
                    _askingToRob = false;
                }
            }
            BeginRobbery(lot, id);
        }

        /// <summary>Says what's happened to your money, under anything else there is to say.</summary>
        void TellNews()
        {
            if (string.IsNullOrEmpty(_home?.News) || _home.News == _told) return;
            _told = _home.News;
            Notify(_noticeLeft > 0 ? _notice + "\n" + _told : _told);
            _noticeLeft = 9;
        }

        string _told;

        /// <summary>After a robbery, finds out what it made you or cost you.</summary>
        async void CountMoney()
        {
            if (_home == null) return;
            try
            {
                _told = null;
                await _home.RefreshPurse();
                if (this && Walker) TellNews();
            }
            catch (System.Exception e) when (IsOnlineTrouble(e))
            {
                // It'll still be there next time.
            }
        }

        bool _askingToRob, _onScreen;

        void Notify(string notice)
        {
            _notice = notice;
            _noticeLeft = 5;
        }

        void BeginRobbery(Neighborhood.Lot lot, string id)
        {
            Destroy(Walker.gameObject);
            Walker = null;
            _robbing = lot;
            _house = lot.House;
            _help = 14;
            Street.Center(lot);
            BreakIn = lot.Job;
            BreakIn.StartHour ??= Hour;
            View = lot.View;
            View.ParkVan();
            Sounds.PlayFlat("van_door");
            BeginPlaying(id);
        }

        void EndRobbery()
        {
            var lot = _robbing;
            bool died = BreakIn.Outcome == Outcome.Died;
            _robbing = null;
            StopFollowing();
            Destroy(Player.gameObject);
            if (Surveillance) Destroy(Surveillance.gameObject);
            View = null;
            Street.Center(null);
            lot.House = _outside;
            Street.Rebuild(lot);
            GoWalking(died ? null : lot);
            CountMoney();
        }

        void SetSky()
        {
            float hour = Hour;
            var eyes = Walker ? Walker.Eyes : Player.Eyes;
            bool dark = Sky.IsDark(hour);
            Sky.Set(hour, _moon, eyes, Street.Turn);
            Street.Look(eyes.transform.position, dark);
            if (Passersby) Passersby.Dark = dark;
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

        void BeginBreakIn(bool proving, string id = null)
        {
            BreakIn = new BreakIn(_house, proving);
            View = HouseView.Build(BreakIn);
            BeginPlaying(id);
        }

        void StopFollowing()
        {
            _job?.Dispose();
            _job = null;
        }

        /// <summary>Puts the burglar outside the house that's been set up. With an id, the server follows along.</summary>
        void BeginPlaying(string id = null)
        {
            if (id == null && !BreakIn.Proving) Toolbelt.Read("brick 3,saw 1,wire_cutters 2,plank 1,lock_picks 1,doorstop 1,gas_mask 1", BreakIn.Tools); // on the house, when nobody's counting
            _before = (EntityState[])BreakIn.States.Clone();
            View.Show(_before);
            View.Robber.gameObject.SetActive(false);
            Player = RobberPlayer.Create(BreakIn);
            if (Controls != null) Player.Controls = Controls;
            if (id == null) Surveillance = Surveillance.Watch(BreakIn);
            else
            {
                _job = _home.Follow(id, BreakIn);
                _job.PutBack += Player.PutBack;
                _job.Revealed += loot => View.Refit(BreakIn.Id(EntityKind.Loot, loot), BreakIn);
            }
            _buzz = BreakIn.House.ElectricFloors.Select(f => Sounds.Loop("electric_hum", View.transform, f.Center.ToUnity())).ToArray();
            _ended = -1;
            _heard = BreakIn.States.Select(s => s.State).ToArray();
            _logged = BreakIn.Log.Count();
            SetPaused(false);
        }

        void SetPaused(bool paused)
        {
            _paused = paused;
            bool playing = !paused && !(Walker && Walker.HasScreen) && Tapes == null && Builder == null && _ended < 0;
            if (Builder) Builder.enabled = !paused;
            Time.timeScale = paused && _job == null ? 0 : 1; // the server's clock doesn't stop
            AudioListener.pause = paused && _job == null;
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

            KeepHouse();
            if (!_waitingEyes) _noticeLeft -= Time.unscaledDeltaTime;
            var keys = Keyboard.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame) SetPaused(!_paused);
            if (_paused)
            {
                if (keys != null && keys.qKey.wasPressedThisFrame) Quit();
                else if (keys != null && keys.bKey.wasPressedThisFrame && CanGoBuild) GoBuild();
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
                if (Tapes.WantsOut)
                {
                    ClearAway();
                    GoOutside();
                }
                else if (Tapes.WantsToBuild && Controls == null) GoBuild();
                else if (Tapes.WantsAnotherGo) StartOver();
                return;
            }

            if (Street) SetSky();
            _help -= Time.deltaTime;
            if (Walker)
            {
                bool onScreen = Walker.HasScreen;
                if (_onScreen != onScreen)
                {
                    _onScreen = onScreen;
                    SetPaused(false); // the phone needs the pointer
                }
                if (Walker.Wants == StreetPlayer.Wish.Build && !_goingHome)
                {
                    _goingHome = true;
                    GoHome();
                }
                else if (Walker.Wants == StreetPlayer.Wish.Tapes) WatchTapes();
                else if (Walker.Wants == StreetPlayer.Wish.Rob && !_askingToRob) BeginRobbing(Walker.Target);
                return;
            }

            for (int id = 1; id < BreakIn.States.Length; id++) View.Show(id, BreakIn.States[id]);

            View.ShowLog(BreakIn.Log, BreakIn.Time);

            int logged = BreakIn.Log.Count();
            if (logged > _logged) Sounds.Play("panel_beep", BreakIn.House.AlarmPanel.ToUnity());
            _logged = logged;

            for (int id = 1; id < _heard.Length; id++)
            {
                int now = BreakIn.States[id].State;
                if (now == _heard[id]) continue;
                if (SoundOf(BreakIn.Entities[id], _heard[id], now) is string sound) Sounds.Play(sound, View.BodyOf(id).position);
                _heard[id] = now;
            }
            for (int i = 0; i < _buzz.Length; i++)
            {
                bool live = BreakIn.StateOf(EntityKind.ElectricFloor, i) == 1;
                if (live && !_buzz[i].isPlaying && !BreakIn.Over) _buzz[i].Play();
                else if (!live && _buzz[i].isPlaying) _buzz[i].Stop();
            }

            if (!BreakIn.Over)
            {
                _ended = -1;
                return;
            }
            if (_ended < 0)
            {
                _ended = 0;
                if (BreakIn.Outcome == Outcome.Died)
                {
                    string last = BreakIn.CauseOfDeath switch { "Electrocuted" => "zap", "Gassed" => "gassed", "Hit by a piano" => null, _ => "pit_fall" }; // the piano has made its own noise
                    if (last != null) Sounds.Play(last, Player.transform.position);
                }
                else if (!BreakIn.Proving)
                {
                    Sounds.PlayFlat("van_door");
                    Sounds.PlayFlat("van_drive_off", 0.6f);
                }
            }
            _ended += Time.deltaTime;
            if (_ended < EndPause || _job != null && !_job.Settled) return;
            if (_robbing != null) EndRobbery();
            else if (!BreakIn.Proving) OpenTapes();
            else
            {
                bool proved = BreakIn.Outcome == Outcome.Proved;
                GoBuild();
                if (proved) Builder.MarkProved();
            }
        }

        /// <summary>What a trap sounds like when it goes off by itself.</summary>
        string SoundOf(EntityInfo info, int before, int now)
        {
            bool on = (now & FloorState.On) != 0, was = (before & FloorState.On) != 0;
            return info.Kind switch
            {
                EntityKind.Plate when on && !was => "plate_click",
                EntityKind.Tripwire when now == FloorState.On => "tripwire_snap",
                EntityKind.Trapdoor when on != was => on ? "trapdoor_open" : "trapdoor_close",
                EntityKind.Door when BreakIn.Doors[info.Index].Kind == EdgeKind.SlamDoor => now == DoorState.Shut ? "steel_door_slam" : before == DoorState.Shut ? "steel_door_up" : null,
                EntityKind.Hanging when BreakIn.House.Hangings[info.Index].Kind == HangingKind.Piano => now == 1 ? "piano_creak" : now == 2 ? "piano_crash" : null,
                EntityKind.Hanging when now == 1 => "cans_swing",
                EntityKind.Gear when BreakIn.House.Gears[info.Index].Kind == GearKind.Gas => now == 1 ? "gas_hiss" : null,
                EntityKind.Gear when BreakIn.House.Gears[info.Index].Kind == GearKind.Sensor => now == 1 ? "sensor_beep" : null,
                EntityKind.Gear when BreakIn.House.Gears[info.Index].Kind == GearKind.Blackout => now == 1 ? "power_off" : "power_on",
                _ => null,
            };
        }

        void OpenTapes()
        {
            Player.gameObject.SetActive(false);
            foreach (var buzz in _buzz) buzz.Stop();

            // From here on, only what a server would send the owner.
            var tapes = Surveillance.Tapes;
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

        bool _goingHome;

        /// <summary>On the street, your house is somewhere you have to go. Offline it's only ever a key away.</summary>
        bool CanGoBuild => !Builder && !_waitingEyes && Controls == null && (_home == null || _robbing == null && !Walker && !(Tapes && Street == null && _job == null && Surveillance == null));

        void ClearAway()
        {
            StopFollowing();
            _goingHome = false;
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
            StopFollowing();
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
            if (_noticeLeft > 0 && !_waitingEyes) Gui.Text(new Rect(0, 280, w, 60), _notice, 20, Gui.Bad, TextAnchor.MiddleCenter, true);
            if (!_paused) return;
            Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, 0.7f));
            Gui.Text(new Rect(0, 300, w, 50), "Paused", 36, Gui.Ink, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(0, 355, w, 30), !CanGoBuild ? (_robbing != null && _job != null ? "They won't wait for you. Quitting counts as dying in there.     Click to go back     Q to quit" : "Click to go back     Q to quit") : "Click to go back     B to build     Q to quit", 18, Gui.Dim, TextAnchor.MiddleCenter);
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
            Gui.Text(new Rect(w - 328, 22, 300, 30), TownClock.Show(Hour), 22, Gui.Ink, TextAnchor.UpperRight, true);
            if (Walker.Nearby != null) Gui.Text(new Rect(w - 628, 52, 600, 26), Walker.Nearby.CanRob || Walker.Nearby.IsMine ? Walker.Nearby.Label : Walker.Nearby.Label + (Walker.Nearby.Neighbor?.Taped == true ? ", taped off by the police" : ", nothing to rob yet"), 17, Gui.Dim, TextAnchor.UpperRight);
            if (_home != null) Gui.Text(new Rect(w - 328, 78, 300, 26), $"${_home.Purse.Cash:n0}" + (_home.Purse.Debt > 0 ? $"   owe ${_home.Purse.Debt:n0}" : ""), 17, Gui.Accent, TextAnchor.UpperRight, true);
            if (Walker.AtStorage && _home != null) Gui.Text(new Rect(w - 628, 52, 600, 26), $"Self storage, yours is number {Street.Storage.Number}", 17, Gui.Dim, TextAnchor.UpperRight);
            if (_home?.Purse.InVan > 0) Gui.Text(new Rect(w - 328, 104, 300, 26), $"{_home.Purse.InVan} in the van", 17, Gui.Dim, TextAnchor.UpperRight);
            if (_home != null && !Walker.HasScreen)
            {
                // What's on their belt, smaller.
                float left = w - 28, top = _home.Purse.InVan > 0 ? 130 : 104;
                foreach (var tool in Toolbelt.All.Reverse())
                {
                    int count = Toolbelt.Count(_home.Purse.Belt, tool.Id);
                    if (count == 0) continue;
                    left -= 40;
                    Gui.Fill(new Rect(left, top, 40, 40), new Color(0.3f, 0.29f, 0.27f, 0.7f));
                    ToolPictures.Draw(new Rect(left + 3, top + 3, 34, 34), tool.Id);
                    if (count > 1) Gui.Text(new Rect(left, top + 22, 38, 18), "x" + count, 12, Gui.Ink, TextAnchor.LowerRight, true);
                    left -= 4;
                }
            }
            if (_home?.Bounty > 0) Gui.Text(new Rect(28, 680, 400, 24), $"Wanted: ${_home.Bounty:n0} for whoever stops you", 16, Gui.Bad);
            if (Walker.HasScreen) return;
            if (Walker.Looking != null)
            {
                Gui.Text(new Rect(0, 400, w, 30), Walker.Looking, 20, Gui.Ink, TextAnchor.MiddleCenter, true);
                Gui.Text(new Rect(0, 428, w, 30), Walker.LookingDetail, 17, Gui.Accent, TextAnchor.MiddleCenter);
            }
            if (!Walker.Driving) Gui.Fill(new Rect(w / 2 - 2, 358, 4, 4), new Color(1, 1, 1, 0.75f));
            float y = Walker.Driving ? 600 : 400;
            if (Walker.Prompt != null) Gui.Text(new Rect(0, y, w, 30), "E   " + Walker.Prompt, 20, Gui.Ink, TextAnchor.MiddleCenter, true);
            if (Walker.OtherPrompt != null) Gui.Text(new Rect(0, y + 28, w, 30), "R   " + Walker.OtherPrompt, 20, Gui.Accent, TextAnchor.MiddleCenter, true);
            if (_help <= 0) return;
            var ink = Gui.Ink;
            ink.a = Mathf.Clamp01(_help / 2);
            Gui.Text(new Rect(28, 26, 700, 34), "Look around on foot. To rob a house, pull up outside it in the van.", 22, ink, bold: true);
            Gui.Text(new Rect(28, 60, 900, 26), "WASD move or drive    Shift run    Space jump    Ctrl crouch    E use    F headlamp    Esc pause", 16, ink);
        }

        /// <summary>What's on the belt, with the one in hand lit up. Just a crowbar isn't worth mentioning.</summary>
        void DrawBelt(float w)
        {
            var belt = Player.Belt;
            if (belt.Count < 2 || BreakIn.HasBothHandsFull) return;
            const float size = 66, apart = 6, top = 636;
            float x = w / 2 - (belt.Count * (size + apart) - apart) / 2;
            for (int i = 0; i < belt.Count; i++, x += size + apart)
            {
                bool held = belt[i] == Player.Tool;
                var area = new Rect(x, top, size, size);
                Gui.Fill(area, held ? Gui.Accent : new Color(0, 0, 0, 0.45f));
                Gui.Fill(new Rect(x + 2, top + 2, size - 4, size - 4), held ? new Color(0.36f, 0.3f, 0.22f) : new Color(0.3f, 0.29f, 0.27f, 0.8f));
                ToolPictures.Draw(new Rect(x + 6, top + 6, size - 12, size - 12), belt[i], held ? 1 : 0.8f);
                Gui.Text(new Rect(x + 6, top + 3, 20, 18), (i + 1).ToString(), 13, held ? Gui.Accent : Gui.Ink, TextAnchor.UpperLeft, held);
                int count = Toolbelt.Count(BreakIn.Tools, belt[i]);
                if (count > 1) Gui.Text(new Rect(x, top + size - 22, size - 6, 18), "x" + count, 14, Gui.Ink, TextAnchor.LowerRight, true);
                if (held) Gui.Text(new Rect(x - 60, top - 24, size + 120, 20), Toolbelt.Find(belt[i])?.Name ?? "Crowbar", 15, Gui.Ink, TextAnchor.MiddleCenter, true);
            }
        }

        /// <summary>What gas does to you, what a mask does to your view, and how long you've got either way.</summary>
        void DrawBreath(float w)
        {
            if (BreakIn.InGas) Gui.Fill(new Rect(0, 0, w, 720), new Color(0.45f, 0.6f, 0.12f, BreakIn.MaskLeft > 0 ? 0.12f : 0.2f + 0.45f * (1 - BreakIn.Breath)));
            if (BreakIn.IsDown) Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, 0.35f));
            if (BreakIn.MaskLeft > 0)
            {
                var rubber = new Color(0.03f, 0.035f, 0.03f, 0.94f);
                const float side = 90, edge = 54, bridge = 34;
                Gui.Fill(new Rect(0, 0, w, edge), rubber);
                Gui.Fill(new Rect(0, 720 - edge / 2, w, edge / 2), rubber);
                Gui.Fill(new Rect(0, 0, side, 720), rubber);
                Gui.Fill(new Rect(w - side, 0, side, 720), rubber);
                for (int i = 0; i < 6; i++) Gui.Fill(new Rect(w / 2 - bridge * (6 - i) / 4, 720 - edge / 2 - (i + 1) * 22, bridge * (6 - i) / 2, 22), rubber); // the nose
                Gui.Text(new Rect(0, 14, w, 30), $"Mask  {Mathf.CeilToInt(BreakIn.MaskLeft)}", 20, BreakIn.MaskLeft < 10 ? Gui.Bad : Gui.Ink, TextAnchor.MiddleCenter, true);
            }
            else if (BreakIn.Breath < 1)
            {
                Gui.Text(new Rect(0, 246, w, 30), BreakIn.InGas ? "Can't breathe" : "Catching your breath", 22, BreakIn.InGas ? Gui.Bad : Gui.Ink, TextAnchor.MiddleCenter, true);
                Gui.Fill(new Rect(w / 2 - 102, 282, 204, 12), new Color(0, 0, 0, 0.5f));
                Gui.Fill(new Rect(w / 2 - 100, 284, 200 * BreakIn.Breath, 8), BreakIn.InGas ? Gui.Bad : Gui.Accent);
            }
        }

        void DrawPlaying(float w)
        {
            if (BreakIn.Over)
            {
                bool died = BreakIn.Outcome == Outcome.Died;
                Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, Mathf.Clamp01(_ended / (died ? 0.5f : 1.5f)) * 0.92f));
                bool known = _job == null || _job.Settled, cut = _job != null && _job.WasCut;
                string title = died ? BreakIn.CauseOfDeath : BreakIn.Proving ? "Proved" : "Got away";
                string detail = cut ? "You lost touch with the server. It may count that as walking out." : BreakIn.Proving ? died ? "Your house beat you. Change it or try again." : "Your house can go live." : died ? "They found your van. Everything you took goes back." : $"${BreakIn.StolenValue:n0} in the van.";
                if (known && BreakIn.Outcome == Outcome.Escaped && BreakIn.LockedSafes.Any())
                    detail += BreakIn.LockedValue > 0 ? $" The safe had ${BreakIn.LockedValue:n0} in it." : " The safe was empty.";
                Gui.Text(new Rect(0, 300, w, 60), title, 46, died ? Gui.Bad : Gui.Accent, TextAnchor.MiddleCenter, true);
                Gui.Text(new Rect(0, 362, w, 30), detail, 20, Gui.Ink, TextAnchor.MiddleCenter);
                return;
            }

            DrawBreath(w);
            Gui.Fill(new Rect(w / 2 - 2, 358, 4, 4), new Color(1, 1, 1, 0.75f));
            if (Player.Prompt != null) Gui.Text(new Rect(0, 400, w, 30), "E   " + Player.Prompt, 20, Gui.Ink, TextAnchor.MiddleCenter, true);
            if (Player.OtherPrompt != null) Gui.Text(new Rect(0, 428, w, 30), "R   " + Player.OtherPrompt, 20, Gui.Ink, TextAnchor.MiddleCenter, true);
            if (Player.HoldProgress > 0) Gui.Fill(new Rect(w / 2 - 80, 462, 160 * Player.HoldProgress, 5), Gui.Accent);

            if (BreakIn.Proving)
                Gui.Text(new Rect(w - 428, 676, 400, 26), BreakIn.Checked < BreakIn.House.Loot.Count ? $"{BreakIn.Checked} of {BreakIn.House.Loot.Count} reached" : "Now get out", 24, Gui.Accent, TextAnchor.UpperRight, true);

            if (!BreakIn.Proving) DrawBelt(w);
            if (Player.ToolPrompt != null) Gui.Text(new Rect(0, 428, w, 30), Player.ToolPrompt, 20, Gui.Ink, TextAnchor.MiddleCenter, true);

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
            Gui.Text(new Rect(28, 60, 900, 26), "WASD move    Shift run    Space jump    Ctrl crouch    E use    Click swing    1-8 or wheel switch tools    F headlamp    Esc pause", 16, ink);
        }
    }
}
