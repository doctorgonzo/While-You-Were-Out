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
    public sealed class TapeScreen : MonoBehaviour
    {
        const int PictureWidth = 800, PictureHeight = 600;

        HouseView _view;
        HouseLayout _house;
        EntityState[] _before;
        List<Tape> _tapes;
        List<LogLine> _log;
        List<LootDef> _stolen;
        string _headline;
        System.Func<float, string> _clock;
        bool _cameHome;

        /// <summary>Whether you've seen this one before.</summary>
        public string Who = "";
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
        public int Selected => _tape;
        public IReadOnlyList<Tape> Tapes => _tapes;

        public static TapeScreen Open(HouseView view, HouseLayout house, EntityState[] before,
            List<Tape> tapes, List<LogLine> log, List<LootDef> stolen, string headline,
            System.Func<float, string> clock = null, bool cameHome = false)
        {
            var screen = new GameObject("Tape screen").AddComponent<TapeScreen>();
            screen._view = view;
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
            var def = _house.Cameras[_tapes[tape].Camera];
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
        void Show()
        {
            var frames = _tapes[_tape].Frames;
            int target = FrameAt(_time);
            bool jumped = target < _shown || _shown < 0 || target > _shown + 30;
            if (target < _shown || _shown < 0)
            {
                _view.Show(_before);
                _shown = -1;
            }
            for (int i = _shown + 1; i <= target; i++)
                foreach (var seen in frames[i].Seen)
                    _view.Show(seen.Entity, seen.State);
            _view.ShowLog(_log, _time);
            _shown = target;
            _view.Robber.gameObject.SetActive(frames[target].SawRobber);
            if (jumped) _view.Settle();
        }

        void Update()
        {
            ReadControls();
            if (_live != null) RunLive(Time.deltaTime);
            else if (Playing)
            {
                float length = _tapes[_tape].Length;
                _time = Mathf.Min(_time + Time.deltaTime * _speed, length);
                if (_time >= length) Playing = false;
            }
            Show();
            if (Playing != _wasPlaying) Sounds.PlayFlat(Playing ? "tape_start" : "tape_stop");
            _wasPlaying = Playing;
            bool signal = _tapes[_tape].Frames[_shown].Signal;
            Sounds.Fade(_hiss, "tape_hiss", Playing && signal, Time.deltaTime, 0.1f);
            Sounds.Fade(_noise, "tape_static", Playing && !signal, Time.deltaTime, 0.1f);
            if (FilmedAt is { } filmed)
            {
                if (!_rain) _rain = Rain.Make(transform);
                var then = filmed.AddSeconds(_time);
                _rain.Run(_camera.transform.position, Weather.RainAt(then), Weather.WetAt(then), 0.3f);
            }
            LineUpMonitor();
            _cctv.SetFloat("_Static", signal ? 0 : 1);
            _cctv.SetFloat("_Clock", Time.unscaledTime);
            Graphics.Blit(_raw, _picture, _cctv);
        }

        void ReadControls()
        {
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
            if (_live == null && Keys.Down(Act.NextSighting))
            {
                Seek(FirstSighting(_time + 0.6f) - 0.5f);
                Playing = true;
            }
            _speed = Keys.Held(Act.Fast) ? 4 : 1;
            var p = Gui.Pointer;
            bool click = Keys.Click;
            // What to do next is written at the bottom right, and it's clicked like anything else.
            if (_cameHome) WantsOut |= Keys.Enter || click && NextAt(0).Contains(p);
            else if (keys != null && keys.rKey.wasPressedThisFrame || click && NextAt(0).Contains(p)) WantsAnotherGo = true;
            else if (keys != null && keys.bKey.wasPressedThisFrame || click && NextAt(1).Contains(p)) WantsToBuild = true;

            if (!Keys.ClickHeld) return;
            if (_live == null && _bar.Contains(p)) Seek((p.x - _bar.x) / _bar.width * _tapes[_tape].Length);
            if (!click) return;
            for (int i = 0; i < _tapes.Count; i++)
                if (TabAt(i).Contains(p)) Select(i);
        }

        static Rect NextAt(int which) => new Rect(775 + which * 190, 660, 180, 38);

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
            Gui.Fill(new Rect(_bar.x + _time / length * _bar.width - 1.5f, _bar.y - 4, 3, 28), Color.white);
            Gui.Text(new Rect(_bar.x, 654, 700, 24),
                Keys.OnPad ? $"LB RB camera    {Keys.Name(Act.Play)} play    {Keys.Name(Act.SkipBack)} {Keys.Name(Act.SkipAhead)} skip    {Keys.Name(Act.NextSighting)} next sighting    {Keys.Name(Act.Fast)} fast"
                : $"Number keys camera    {Keys.Name(Act.Play)} play    {Keys.Name(Act.SkipBack)} and {Keys.Name(Act.SkipAhead)} skip    {Keys.Name(Act.NextSighting)} next sighting    {Keys.Name(Act.Fast)} fast", 15, Gui.Dim);

            float x = 775, w = Gui.Width - x - 24, y = 40;
            Gui.Text(new Rect(x, y, w, 34), "While you were out", 26, Gui.Ink, bold: true);
            y += 36;
            Gui.Text(new Rect(x, y, w, 26), _headline, 17, Gui.Accent);
            Gui.Text(new Rect(x, y + 22, w, 24), Who, 15, Gui.Ink);
            y += 54;

            Gui.Text(new Rect(x, y, w, 24), "MISSING", 14, Gui.Dim, bold: true);
            y += 22;
            if (_stolen.Count == 0)
            {
                Gui.Text(new Rect(x, y, w, 24), "Nothing", 17, Gui.Ink);
                y += 22;
            }
            foreach (var loot in _stolen)
            {
                Gui.Text(new Rect(x, y, w, 24), loot.Name, 17, Gui.Ink);
                Gui.Text(new Rect(x, y, w, 24), $"${loot.Value:n0}", 17, Gui.Bad, TextAnchor.UpperRight);
                y += 22;
            }
            y += 22;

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
            Gui.Button(NextAt(0), _cameHome ? "Done" : "Rob it again", 18);
            if (!_cameHome) Gui.Button(NextAt(1), "Build", 18);
        }

        /// <summary>The right-hand side, and the light that says it's really happening.</summary>
        void DrawLive(Tape tape)
        {
            if (!_over && Time.unscaledTime % 1 < 0.6f) Gui.Fill(new Rect(Picture.x + 16, 586, 12, 12), Gui.Bad);
            Gui.Text(new Rect(Picture.x + 36, 578, 300, 28), _over ? "It's over" : "LIVE", 18, _over ? Gui.Dim : Gui.Bad, TextAnchor.MiddleLeft, true);
            Gui.Text(new Rect(Picture.x, 654, 700, 24), Keys.OnPad ? "LB RB camera" : "Number keys camera", 15, Gui.Dim);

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
            if (_raw) _raw.Release();
            if (_picture) _picture.Release();
        }
    }
}
