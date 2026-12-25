using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// What the owner comes home to: the tapes, the alarm log, and a list of what's gone. It is given
    /// only the tapes and the log, never the full recording.
    /// </summary>
    public sealed partial class TapeScreen : MonoBehaviour
    {
        const int PictureWidth = 800, PictureHeight = 600;

        HouseView _view;
        HouseLayout _house;
        EntityState[] _before;
        List<Tape> _tapes;
        List<LogLine> _log;
        List<LootDef> _stolen;
        string _headline;

        /// <summary>Whose house this is, by its number and street. Only ever on this screen: never in a video that's saved.</summary>
        public string Address { get; set; }
        System.Func<float, string> _clock;
        bool _cameHome;

        /// <summary>Whether you've seen this one before.</summary>
        public string Who = "";

        /// <summary>Whether you saw their face, and how the house has done so far. Empty if there's nothing to say.</summary>
        public string Face = "", Tally = "";

        /// <summary>Which of your tapes this is, newest first, and how many there are. None, if it isn't one of those.</summary>
        public int Which, OutOf;

        /// <summary>The one they want to watch instead.</summary>
        public int? WantsWhich { get; private set; }

        bool HasOlder => _cameHome && Which >= 0 && Which + 1 < OutOf;
        bool HasNewer => _cameHome && Which > 0 && OutOf > 0;
        static readonly Rect OlderAt = new Rect(965, 660, 88, 38), NewerAt = new Rect(1061, 660, 88, 38);

        List<TrapLog.Did> _traps;
        Camera _camera, _eyes;
        Transform _monitorScreen;
        RenderTexture _raw, _picture;
        Material _cctv;
        Texture2D[] _activity;
        int _tape, _shown = -1;
        /// <summary>When it was filmed, for the weather.</summary>
        public System.DateTime? FilmedAt;

        Rain _rain;
        float _time, _speed = 1;
        Rect _bar;
        AudioSource _hiss, _noise;
        bool _wasPlaying;

        public bool Playing = true;
        public bool WantsAnotherGo { get; private set; }
        public bool WantsToBuild { get; private set; }

        /// <summary>Done watching what the server recorded. There's no going again on that one.</summary>
        public bool WantsOut { get; private set; }

        /// <summary>Esc. False if it can't just be put away: while it's saving, or when what's next is up to you.</summary>
        public bool Back() => _cameHome && !Saving && !_recording && (WantsOut = true);
        public int Selected => _tape;
        public IReadOnlyList<Tape> Tapes => _tapes;

        public static TapeScreen Open(HouseView view, HouseLayout house, EntityState[] before,
            List<Tape> tapes, List<LogLine> log, List<LootDef> stolen, string headline,
            System.Func<float, string> clock = null, bool cameHome = false)
        {
            var screen = new GameObject("Tape screen").AddComponent<TapeScreen>();
            screen._view = view;
            view.DogIsMuted = true;
            screen._house = house;
            screen._before = before;
            screen._tapes = tapes;
            screen._log = log;
            screen._stolen = stolen;
            screen._headline = headline;
            screen._clock = clock ?? BreakIn.Clock;
            screen._cameHome = cameHome;
            screen.Setup();
            return screen;
        }

        // Watching it happen

        const float AskEvery = 0.35f, LiveDelay = 0.7f;
        OnlineHouse _live; // where the rest of it comes from, or null for a tape
        float _heardTo, _nextAsk, _police = -1;
        bool _asking, _over;

        /// <summary>The same cameras, while the burglar's still in there.</summary>
        public static TapeScreen OpenLive(HouseView view, HouseLayout house, EntityState[] before, OnlineHouse.Live first, OnlineHouse home, System.Func<float, string> clock)
        {
            var screen = new GameObject("Live cameras").AddComponent<TapeScreen>();
            (screen._view, screen._house, screen._before, screen._tapes, screen._log, screen._stolen) = (view, house, before, first.Tapes, first.Log, new List<LootDef>());
            (screen._headline, screen._clock, screen._cameHome, screen._live) = ("Someone's in there right now.", clock, true, home);
            (screen._heardTo, screen._police, screen._over) = (first.Time, first.Police, first.Over);
            screen.Setup();
            screen._time = Mathf.Max(0, first.Time - LiveDelay);
            screen.Show();
            return screen;
        }

        async void AskForMore()
        {
            _asking = true;
            _nextAsk = Time.unscaledTime + AskEvery;
            try
            {
                var more = await _live.WatchLive(_heardTo);
                if (!this) return;
                for (int i = 0; i < _tapes.Count && i < more.Tapes.Count; i++) _tapes[i].Frames.AddRange(more.Tapes[i].Frames);
                _log.AddRange(more.Log);
                (_heardTo, _police) = (Mathf.Max(_heardTo, more.Time), more.Police);
                if (more.Over) End(more.Outcome);
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate || e is System.FormatException)
            {
                if (!this) return;
                if (e is Online.Refused) End(null);
                else _nextAsk = Time.unscaledTime + 2;
            }
            finally
            {
                _asking = false;
            }
        }

        void End(string outcome)
        {
            _over = true;
            _police = -1;
            _headline = outcome == nameof(Outcome.Busted) ? "The police got them." : outcome == nameof(Outcome.Died) && _log.All(l => l.Text != BreakIn.JustLeft) ? "Your house got them." : "They've gone.";
        }

        void RunLive(float dt)
        {
            if (!_over && !_asking && Time.unscaledTime > _nextAsk) AskForMore();
            float aim = Mathf.Max(0, _heardTo - (_over ? 0 : LiveDelay));
            _time += _time < _heardTo ? dt : 0;
            _time = Mathf.Abs(aim - _time) > 2 ? aim : _time + (aim - _time) * (1 - Mathf.Exp(-1.5f * dt));
            if (_police > 0) _police = Mathf.Max(0, _police - dt);
        }

        void Setup()
        {
            _raw = new RenderTexture(PictureWidth, PictureHeight, 24);
            _picture = new RenderTexture(PictureWidth, PictureHeight, 0);
            _cctv = new Material(Resources.Load<Shader>("Prototype/Cctv"));
            _camera = new GameObject("Security camera").AddComponent<Camera>();
            _camera.transform.SetParent(transform, false);
            _camera.targetTexture = _raw;
            _camera.nearClipPlane = 0.2f;
            _camera.farClipPlane = 40;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.02f, 0.03f, 0.05f);
            _states = (EntityState[])_before.Clone();
            if (_live == null) _moments = BestBits.Find(_view.Plan, _before, _tapes);
            _activity = _tapes.Select(DrawActivity).ToArray();
            BuildMonitor();
            _hiss = Sounds.FlatLoop("tape_hiss", transform);
            _noise = Sounds.FlatLoop("tape_static", transform);

            // Start on the camera that saw the most, just before anything happens.
            int best = 0;
            for (int i = 1; i < _tapes.Count; i++)
                if (Sightings(i) > Sightings(best)) best = i;
            Select(best);
            Seek(FirstSighting(0) - 1);
        }

        /// <summary>The owner's monitor, set up far below the house, with the picture on its screen.</summary>
        void BuildMonitor()
        {
            _eyes = new GameObject("Owner's eyes").AddComponent<Camera>();
            _eyes.transform.SetParent(transform, false);
            _eyes.gameObject.AddComponent<AudioListener>();
            _eyes.fieldOfView = 30;
            _eyes.nearClipPlane = 0.1f;
            _eyes.farClipPlane = 3;
            _eyes.clearFlags = CameraClearFlags.SolidColor;
            _eyes.backgroundColor = Background;

            var model = ModelSet.Current.Find("monitor_crt");
            if (!model) return;
            var monitor = Instantiate(model, transform);
            monitor.transform.localPosition = Vector3.down * 300;
            _monitorScreen = monitor.transform.Find("monitor_crt_screen");
            _monitorScreen.GetComponent<Renderer>().sharedMaterial =
                new Material(Resources.Load<Material>("Prototype/Picture")) { mainTexture = _picture };
            var lamp = new GameObject("Desk lamp").AddComponent<Light>();
            lamp.transform.SetParent(monitor.transform, false);
            lamp.transform.localPosition = new Vector3(0.9f, 1.1f, 1.2f);
            lamp.color = new Color(1f, 0.85f, 0.65f);
            lamp.intensity = 2.2f;
            lamp.range = 5;
        }

        /// <summary>Stands the owner so the monitor's screen lands exactly on the picture area.</summary>
        void LineUpMonitor()
        {
            if (!_monitorScreen) return;
            float distance = 720 / Scale / (2 * Mathf.Tan(_eyes.fieldOfView * 0.5f * Mathf.Deg2Rad));
            var rotation = Quaternion.Euler(0, 180, 0);
            var aside = rotation * new Vector3(Gui.Width / 2 - Picture.center.x, Picture.center.y - 360, 0) / Scale;
            _eyes.transform.SetPositionAndRotation(_monitorScreen.position + Vector3.forward * distance + aside, rotation);
        }

        int Sightings(int tape) => _tapes[tape].Frames.Count(f => f.SawRobber);

        /// <summary>A strip showing when the burglar was on camera, and when the signal was gone.</summary>
        static Texture2D DrawActivity(Tape tape)
        {
            var strip = new Texture2D(400, 1) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var colors = Enumerable.Repeat(new Color(0.25f, 0.26f, 0.25f), strip.width).ToArray();
            foreach (var frame in tape.Frames)
            {
                int x = Mathf.Min(strip.width - 1, (int)(frame.Time / Mathf.Max(0.01f, tape.Length) * strip.width));
                if (!frame.Signal) colors[x] = new Color(0.45f, 0.12f, 0.1f);
                else if (frame.SawRobber) colors[x] = Gui.Accent;
            }
            strip.SetPixels(colors);
            strip.Apply();
            return strip;
        }

        public void Select(int tape)
        {
            _tape = tape;
            var def = _tapes[tape].PoseAt(_house, _time); // a bodycam moves with its officer (Issue 34)
            _camera.transform.SetPositionAndRotation(def.Position.ToUnity(), Quaternion.LookRotation((def.LookAt - def.Position).ToUnity()));
            _camera.fieldOfView = def.FieldOfView;
            _camera.aspect = TapeDeck.Aspect;
            _cctv.SetFloat("_Gain", _house.IsInside(def.Position) ? 1.3f : 4); // night mode outdoors
            _shown = -1;
            Show();
        }

        public void Seek(float time)
        {
            _time = Mathf.Clamp(time, 0, _tapes[_tape].Length);
            Show();
        }

        // The parts worth watching

        const float LeadIn = 1.5f;
        List<BestBits.Moment> _moments = new List<BestBits.Moment>();

        /// <summary>Whether there's anything on these tapes worth saving: a trap, something breaking, somebody on the floor.</summary>
        public bool HasBestBits => _moments.Count > 0;

        /// <summary>Something they took went straight back, because it was insured.</summary>
        public bool HasInsured => _stolen.Any(l => l.Name.EndsWith(Shop.Returned));

        /// <summary>On to the next good part, on whichever camera saw it best. After the last one, it's the first again.</summary>
        void GoToGoodPart()
        {
            if (_moments.Count == 0) return;
            int next = _moments.FindIndex(m => m.Time > _time + LeadIn + 0.4f);
            var m = _moments[Mathf.Max(0, next)];
            if (m.Tape != _tape) Select(m.Tape);
            Seek(m.Time - LeadIn);
            Playing = true;
        }

        /// <summary>The next time the burglar walks into shot, or the end.</summary>
        float FirstSighting(float after)
        {
            var frames = _tapes[_tape].Frames;
            for (int i = 1; i < frames.Count; i++)
                if (frames[i].Time > after && frames[i].SawRobber && !frames[i - 1].SawRobber)
                    return frames[i].Time;
            return after <= 0 ? 0 : _tapes[_tape].Length;
        }

        int FrameAt(float time)
        {
            var frames = _tapes[_tape].Frames;
            int low = 0, high = frames.Count - 1;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (frames[mid].Time <= time) low = mid;
                else high = mid - 1;
            }
            return low;
        }

        /// <summary>Puts the house as this camera last saw it. Things it never saw move stay put.</summary>
        void Show(float moved = 0)
        {
            if (_tape >= 0 && _tape < _tapes.Count && _tapes[_tape].IsBodycam)
            {
                var eye = _tapes[_tape].PoseAt(_house, _time);
                _camera.transform.SetPositionAndRotation(eye.Position.ToUnity(), Quaternion.LookRotation((eye.LookAt - eye.Position).ToUnity()));
            }
            var frames = _tapes[_tape].Frames;
            int target = FrameAt(_time);
            bool jumped = target < _shown || _shown < 0 || target > _shown + 30;
            if (target < _shown || _shown < 0)
            {
                _view.Show(_before);
                _before.CopyTo(_states, 0);
                _shown = -1;
            }
            // Slowed down, people move smoothly from one picture to the next. At any other speed it's as jerky as the camera was.
            bool smooth = !jumped && moved > 0 && moved < Mathf.Max(Time.deltaTime, 0.001f) * 0.9f && target + 1 < frames.Count;
            for (int i = _shown + 1; i <= target; i++)
                foreach (var seen in frames[i].Seen)
                {
                    if (!jumped) Hear(seen.Entity, _states[seen.Entity], seen.State);
                    _states[seen.Entity] = seen.State;
                    if (!smooth || !IsPerson(seen.Entity)) _view.Show(seen.Entity, seen.State);
                }
            if (smooth)
                foreach (var seen in frames[target].Seen)
                {
                    if (!IsPerson(seen.Entity)) continue;
                    var from = seen.State;
                    float span = frames[target + 1].Time - frames[target].Time;
                    foreach (var after in frames[target + 1].Seen)
                    {
                        var to = after.State;
                        if (after.Entity != seen.Entity || span > 0.3f || System.Numerics.Vector3.Distance(from.Position, to.Position) > 1) continue;
                        float part = Mathf.Clamp01((_time - frames[target].Time) / Mathf.Max(0.001f, span));
                        from.Position = System.Numerics.Vector3.Lerp(from.Position, to.Position, part);
                        from.Yaw = Mathf.LerpAngle(from.Yaw, to.Yaw, part);
                        from.Pitch = Mathf.LerpAngle(from.Pitch, to.Pitch, part);
                    }
                    _view.ShowPerson(seen.Entity, from, moved);
                }
            _view.ShowLog(_log, _time);
            _shown = target;
            _view.Robber.gameObject.SetActive(frames[target].Seen.Exists(s => s.Entity == 0)); // it could be somebody else it saw
            if (jumped) _view.Settle();
        }

        EntityState[] _states;
        readonly Dictionary<int, float> _walked = new Dictionary<int, float>();

        bool IsPerson(int id) => _view.Plan.Entities[id].Kind is EntityKind.Robber or EntityKind.Other;

        /// <summary>What the camera's microphone made of something it saw.</summary>
        void Hear(int id, EntityState before, EntityState now)
        {
            if (_view.Plan.Entities[id].Kind == EntityKind.Robber && _view.Robber.IsKrampus) HearKrampus(before, now);
            string sound = HouseSounds.OnTape(_view.Plan, _view.Plan.Entities[id], before, now);
            if (sound == null && IsPerson(id))
            {
                const int quiet = (int)(RobberFlags.Absent | RobberFlags.Dead | RobberFlags.Down | RobberFlags.Airborne);
                float step = System.Numerics.Vector3.Distance(before.Position, now.Position);
                if (((before.State | now.State) & quiet) != 0 || step > 1) return;
                _walked.TryGetValue(id, out float walked);
                bool steps = (walked += step) > 0.8f;
                _walked[id] = steps ? 0 : walked;
                if (!steps) return;
                bool inside = _house.IsInside(now.Position);
                sound = inside ? "step_wood" : "step_path";
                if (_view.Plan.Entities[id].Kind == EntityKind.Robber && _view.Robber.IsKrampus)
                {
                    sound = inside || !Winter.IsHere ? "hoof_wood" : "hoof_snow";
                    if (Random.value < 0.25f) Make("krampus_chains", Loudness(now));
                }
            }
            if (sound == null) return;
            var at = IsPerson(id) || id == _view.Plan.DogId ? now.Position.ToUnity() : _view.BodyOf(id).position;
            float volume = 1 / (1 + Vector3.Distance(at, _camera.transform.position) / 5);
            if (sound.StartsWith("step_") || sound.StartsWith("hoof_")) volume *= (now.State & (int)RobberFlags.Crouched) != 0 ? 0.25f : 0.7f;
            Make(sound, volume);
            if ((now.State & (int)RobberFlags.Dead) == 0 || sound != "body_fall") return;
            // It shows what got them, so it can be heard too.
            if (now.Position.Y < -1) Make("pit_fall", volume);
            else if (_house.ElectricFloors.Any(f => System.Numerics.Vector3.Distance(f.Center, now.Position) < 1)) Make("zap", volume);
        }

        RobberFlags _upTo; // what Krampus was last heard doing

        float Loudness(EntityState who) => 1 / (1 + Vector3.Distance(who.Position.ToUnity(), _camera.transform.position) / 5);

        /// <summary>He's got a voice, and he uses it. (Burglar.Sniffs)</summary>
        void HearKrampus(EntityState before, EntityState now)
        {
            const RobberFlags fallen = RobberFlags.Dead | RobberFlags.Down;
            var (was, flags) = ((RobberFlags)before.State, (RobberFlags)now.State);
            float volume = Loudness(now);
            if ((flags & RobberFlags.Dead) != 0 && (was & RobberFlags.Dead) == 0) Make(_house.ElectricFloors.Any(f => System.Numerics.Vector3.Distance(f.Center, now.Position) < 1) ? "krampus_burned" : "krampus_roar", volume);
            else if ((flags & fallen) != 0 && (was & fallen) == 0) Make("krampus_hurt", volume);
            if ((flags & fallen) != 0) return;
            if ((flags & RobberFlags.Swinging) != 0 && (was & RobberFlags.Swinging) == 0) Make("krampus_swipe", volume);
            bool still = System.Numerics.Vector3.Distance(before.Position, now.Position) < 0.01f;
            var doing = still ? flags & Burglar.Laughs : RobberFlags.None; // which is both of the others
            if (doing == _upTo) return;
            _upTo = doing;
            if (doing == Burglar.Laughs) Make("krampus_laugh", volume);
            else if (doing == Burglar.StuffsBasket) Make("basket_stuff", volume);
            else if (doing == Burglar.Sniffs) Make("krampus_sniff", volume);
        }

        void Make(string sound, float volume)
        {
            if (Saving) _making.Mix.Add(sound, volume);
            else Sounds.PlayMuffled(sound, volume);
        }

        void RainOnIt()
        {
            if (!(FilmedAt is { } filmed)) return;
            if (!_rain) _rain = Rain.Make(transform);
            var then = filmed.AddSeconds(_time);
            _rain.Run(_camera.transform.position, Weather.RainAt(then), Weather.WetAt(then), 0.3f, Weather.SnowAt(then));
        }

        void SetLook(bool signal, float clock)
        {
            _cctv.SetFloat("_Static", signal ? 0 : 1);
            _cctv.SetFloat("_Clock", clock);
            _cctv.SetFloat("_Tracking", _live == null ? 1 : 0); // what's live was never on a tape
        }

        void Update()
        {
            ReadControls();
            if (Saving)
            {
                LineUpMonitor();
                RunSaving();
                return;
            }
            float was = _time;
            if (_live != null) RunLive(Time.deltaTime);
            else if (Playing)
            {
                float length = _tapes[_tape].Length;
                _time = Mathf.Min(_time + Time.deltaTime * _speed, length);
                if (_time >= length) Playing = false;
            }
            Show(_time - was);
            RunRecording(Time.deltaTime);
            if (Saving) return;
            if (Playing != _wasPlaying) Sounds.PlayFlat(Playing ? "tape_start" : "tape_stop");
            _wasPlaying = Playing;
            bool signal = _tapes[_tape].Frames[_shown].Signal;
            Sounds.Fade(_hiss, "tape_hiss", Playing && signal, Time.deltaTime, 0.1f);
            Sounds.Fade(_noise, "tape_static", Playing && !signal, Time.deltaTime, 0.1f);
            RainOnIt();
            LineUpMonitor();
            SetLook(signal, Time.unscaledTime);
            Graphics.Blit(_raw, _picture, _cctv);
        }

        void ReadControls()
        {
            if (Saving)
            {
                if (Keys.Click && NextAt(0).Contains(Gui.Pointer))
                {
                    CloseVideo();
                    Say("Stopped. Nothing was saved.");
                }
                return;
            }
            var keys = Keyboard.current;
            for (int i = 0; keys != null && i < _tapes.Count && i < 9; i++)
                if (keys[Key.Digit1 + i].wasPressedThisFrame) Select(i);
            // On a controller, the shoulders go from one camera to the next.
            int along = (Keys.PadDown(GamepadButton.RightShoulder) ? 1 : 0) - (Keys.PadDown(GamepadButton.LeftShoulder) ? 1 : 0);
            if (along != 0 && _tapes.Count > 1) Select((_tape + along + _tapes.Count) % _tapes.Count);
            if (_live == null && Keys.Down(Act.Play))
            {
                if (_time >= _tapes[_tape].Length) Seek(0);
                Playing = !Playing;
            }
            if (_live == null && Keys.Down(Act.SkipBack)) Seek(_time - 3);
            if (_live == null && Keys.Down(Act.SkipAhead)) Seek(_time + 3);
            if (_live == null && Keys.Down(Act.NextSighting) && !CrewHud.TakesNo)
            {
                Seek(FirstSighting(_time + 0.6f) - 0.5f);
                Playing = true;
            }
            _speed = Keys.Held(Act.Fast) ? 4 : Keys.Held(Act.Slow) ? 0.25f : 1;
            if (_live == null && Keys.Down(Act.GoodPart)) GoToGoodPart();
            var p = Gui.Pointer;
            bool click = Keys.Click;
            if (_live == null && (Keys.Down(Act.Record) || click && RecordAt.Contains(p)))
            {
                ToggleRecording();
                if (Saving) return;
            }
            else if (_live == null && click && !_recording && BestAt.Contains(p))
            {
                SaveBest();
                if (Saving) return;
            }
            else if (click && !_recording && SavedTo != null && ShowItAt.Contains(p)) ShowInFolder();
            if (_recording && (NextAt(0).Contains(p) || NextAt(1).Contains(p))) click = false; // stop it first
            if (click && HasOlder && OlderAt.Contains(p)) WantsWhich = Which + 1;
            else if (click && HasNewer && NewerAt.Contains(p)) WantsWhich = Which - 1;
            // What to do next is written at the bottom right, and it's clicked like anything else.
            if (_cameHome) WantsOut |= Keys.Enter && !_recording || click && NextAt(0).Contains(p);
            else if (keys != null && keys.rKey.wasPressedThisFrame && !_recording || click && NextAt(0).Contains(p)) WantsAnotherGo = true;
            else if (keys != null && keys.bKey.wasPressedThisFrame && !_recording || click && NextAt(1).Contains(p)) WantsToBuild = true;

            if (!Keys.ClickHeld) return;
            if (_live == null && _bar.Contains(p)) Seek((p.x - _bar.x) / _bar.width * _tapes[_tape].Length);
            if (!click) return;
            for (int i = 0; i < _tapes.Count; i++)
                if (TabAt(i).Contains(p)) Select(i);
        }

        static Rect NextAt(int which) => new Rect(775 + which * 190, 660, 180, 38);

        const int MostMissing = 9, MostTraps = 6;
        const float Scale = 1355; // screen units per meter of monitor
        static readonly Color Background = new Color(0.07f, 0.07f, 0.08f);
        static readonly Rect Picture = new Rect(375 - 0.2f * Scale, 262 - 0.155f * Scale, 0.4f * Scale, 0.31f * Scale);
        Rect TabAt(int i)
        {
            float width = Picture.width / Mathf.Max(3, _tapes.Count);
            return new Rect(Picture.x + i * width, 612, width - 4, 30);
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            Gui.Begin();
            Gui.Fill(new Rect(0, 566, 750, 160), Background); // the desk, where the buttons are
            var tape = _tapes[_tape];

            for (int i = 0; i < _tapes.Count; i++)
            {
                var tab = TabAt(i);
                Gui.Fill(tab, i == _tape ? new Color(0.55f, 0.36f, 0.08f) : new Color(0.2f, 0.2f, 0.2f));
                Gui.Text(tab, _tapes.Count > 4 ? (i == 0 ? "Door" : (i + 1).ToString()) : $"{i + 1}  {_tapes[i].Name}", 16, i == _tape ? Color.white : Gui.Dim, TextAnchor.MiddleCenter, true);
            }

            if (!_monitorScreen) GUI.DrawTexture(Picture, _picture);
            if (!tape.Frames[_shown].Signal) Gui.Text(Picture, "NO SIGNAL", 44, Gui.Ink, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(Picture.x + 14, Picture.y + 10, 400, 30), tape.Name.ToUpperInvariant(), 20, Gui.Ink, bold: true);
            Gui.Text(new Rect(Picture.xMax - 214, Picture.y + 10, 200, 30), _clock(_time), 20, Gui.Ink, TextAnchor.UpperRight, true);

            _bar = new Rect(Picture.x, 582, Picture.width, 20);
            if (_live != null)
            {
                DrawLive(tape);
                return;
            }
            GUI.DrawTexture(_bar, _activity[_tape]);
            float length = Mathf.Max(0.01f, tape.Length);
            foreach (var m in _moments) Gui.Fill(new Rect(_bar.x + m.Time / length * _bar.width - 1, _bar.y - 8, 3, 6), Gui.Bad);
            Gui.Fill(new Rect(_bar.x + _time / length * _bar.width - 1.5f, _bar.y - 4, 3, 28), Color.white);
            KeyCaps.Line(new Rect(_bar.x, 652, 700, 28), (Keys.OnPad ? CameraCaps + "camera    " : "")
                + $"{KeyCaps.Of(Act.Play)}play    {KeyCaps.Of(Act.SkipBack)}{KeyCaps.Of(Act.SkipAhead)}skip    {KeyCaps.Of(Act.GoodPart)}good part    {KeyCaps.Of(Act.Fast)}fast    {KeyCaps.Of(Act.Slow)}slow", 15, Gui.Dim);
            DrawRecording();

            float x = 775, w = Gui.Width - x - 24, y = 40;
            Gui.Text(new Rect(x, y, w, 34), "While you were out", 26, Gui.Ink, bold: true);
            Gui.Text(new Rect(x, y + 6, w, 24), Tally, 14, Gui.Dim, TextAnchor.UpperRight);
            y += 36;
            if (!string.IsNullOrEmpty(Address))
            {
                Gui.Text(new Rect(x, y - 4, w, 24), Address, 16, Gui.Dim);
                y += 24;
            }
            if (_cameHome && FilmedAt is { } filmed)
            {
                Gui.Text(new Rect(x, y - 4, w, 24), System.DateTime.SpecifyKind(filmed, System.DateTimeKind.Utc).ToLocalTime().ToString("ddd, MMM d, h:mm tt"), 16, Gui.Dim);
                if (OutOf > 1 && Which >= 0) Gui.Text(new Rect(x, y - 4, w, 24), $"{Which + 1} of {OutOf}", 16, Gui.Dim, TextAnchor.UpperRight);
                y += 24;
            }
            Gui.Text(new Rect(x, y, w, 26), _headline, 17, Gui.Accent);
            Gui.Text(new Rect(x, y + 22, w, 24), Who, 15, Gui.Ink);
            y += 54;
            if (Face != "")
            {
                Gui.Text(new Rect(x, y - 12, w, 24), Face, 15, Gui.Bad, bold: true);
                y += 20;
            }

            Gui.Text(new Rect(x, y, w, 24), "MISSING", 14, Gui.Dim, bold: true);
            y += 22;
            if (_stolen.Count == 0)
            {
                Gui.Text(new Rect(x, y, w, 24), "Nothing", 17, Gui.Ink);
                y += 22;
            }
            int listed = _stolen.Count > MostMissing ? MostMissing - 1 : _stolen.Count; // there's the rest of it to fit in as well
            foreach (var loot in _stolen.Take(listed))
            {
                bool back = loot.Name.EndsWith(Shop.Returned);
                Gui.Text(new Rect(x, y, w, 24), back ? loot.Name.Substring(0, loot.Name.Length - Shop.Returned.Length) : loot.Name, 17, Gui.Ink);
                Gui.Text(new Rect(x, y, w, 24), back ? "Came back, insured" : $"${loot.Value:n0}", 17, back ? Gui.Accent : Gui.Bad, TextAnchor.UpperRight);
                y += 22;
            }
            if (listed < _stolen.Count)
            {
                Gui.Text(new Rect(x, y, w, 24), $"And {_stolen.Count - listed} more", 17, Gui.Ink);
                Gui.Text(new Rect(x, y, w, 24), $"${_stolen.Skip(listed).Sum(l => l.Value):n0}", 17, Gui.Bad, TextAnchor.UpperRight);
                y += 22;
            }
            y += 14;

            _traps ??= TrapLog.Read(_log);
            if (_traps.Count > 0)
            {
                Gui.Text(new Rect(x, y, w, 24), "YOUR TRAPS", 14, Gui.Dim, bold: true);
                y += 22;
                foreach (var trap in _traps.Take(MostTraps))
                {
                    Gui.Text(new Rect(x, y, w, 22), trap.Trap, 15, Gui.Ink);
                    Gui.Text(new Rect(x, y, w, 22), trap.What + (trap.Times > 1 ? $" x{trap.Times}" : ""), 15, trap.Hit ? Gui.Accent : Gui.Dim, TextAnchor.UpperRight);
                    y += 19;
                }
                y += 14;
            }

            Gui.Text(new Rect(x, y, w, 24), "ALARM LOG", 14, Gui.Dim, bold: true);
            y += 22;
            foreach (var line in _log)
            {
                if (y > 630) break;
                bool past = line.Time <= _time;
                Gui.Text(new Rect(x, y, w, 20), _clock(line.Time), 13, Gui.Dim);
                Gui.Text(new Rect(x + 86, y, w - 86, 20), line.Text, 13, past ? Gui.Ink : Gui.Dim);
                y += 19;
            }
            Gui.Button(NextAt(0), Saving ? "Cancel" : _cameHome ? "Done" : "Rob it again", 18, faded: _recording);
            if (!_cameHome && !Saving) Gui.Button(NextAt(1), "Build", 18);
            if (HasOlder && !Saving) Gui.Button(OlderAt, "Older", 18, faded: _recording);
            if (HasNewer && !Saving) Gui.Button(NewerAt, "Newer", 18, faded: _recording);
        }

        /// <summary>The keys that switch from one camera to another: the shoulders, or the number keys for as many as there are.</summary>
        string CameraCaps => Keys.OnPad ? KeyCaps.Of("LB") + KeyCaps.Of("RB") : _tapes.Count <= 1 ? KeyCaps.Of("1") : KeyCaps.Of($"1-{Mathf.Min(_tapes.Count, 9)}");

        /// <summary>The right-hand side, and the light that says it's really happening.</summary>
        void DrawLive(Tape tape)
        {
            if (!_over && Time.unscaledTime % 1 < 0.6f) Gui.Fill(new Rect(Picture.x + 16, 586, 12, 12), Gui.Bad);
            Gui.Text(new Rect(Picture.x + 36, 578, 300, 28), _over ? "It's over" : "LIVE", 18, _over ? Gui.Dim : Gui.Bad, TextAnchor.MiddleLeft, true);
            KeyCaps.Line(new Rect(Picture.x, 652, 700, 28), CameraCaps + "camera", 15, Gui.Dim);

            float x = 775, w = Gui.Width - x - 24, y = 40;
            Gui.Text(new Rect(x, y, w, 34), "Your cameras", 26, Gui.Ink, bold: true);
            Gui.Text(new Rect(x, y += 36, w, 26), _headline, 17, Gui.Accent);
            y += 44;
            if (!_over)
            {
                Gui.Text(new Rect(x, y, w, 26), _police >= 0 ? $"Police in {(int)_police / 60}:{(int)_police % 60:00}" : "Nobody's called the police", 17, _police >= 0 ? Gui.Ink : Gui.Dim, bold: true);
                y += 40;
            }
            Gui.Text(new Rect(x, y, w, 24), "ALARM LOG", 14, Gui.Dim, bold: true);
            y += 22;
            foreach (var line in _log.Where(l => l.Time <= _time + 0.1f).Reverse().Take(24).Reverse())
            {
                Gui.Text(new Rect(x, y, w, 20), _clock(line.Time), 13, Gui.Dim);
                Gui.Text(new Rect(x + 86, y, w - 86, 20), line.Text, 13, Gui.Ink);
                y += 19;
            }
            Gui.Button(NextAt(0), _over ? "Go and see" : "Stop watching", 18);
        }

        void OnDestroy()
        {
            CloseVideo();
            if (_raw) _raw.Release();
            if (_picture) _picture.Release();
        }
    }
}
