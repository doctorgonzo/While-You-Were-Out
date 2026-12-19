using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Runs the prototype: rob the house, then watch the tape as its owner. Repeat.</summary>
    public sealed class Prototype : MonoBehaviour
    {
        const float EndPause = 2.8f;

        EntityState[] _before;
        AudioSource[] _buzz;
        float _ended = -1, _help = 14;
        bool _paused, _wasLive;

        public BreakIn BreakIn { get; private set; }
        public HouseView View { get; private set; }
        public RobberPlayer Player { get; private set; }
        public Surveillance Surveillance { get; private set; }
        public TapeScreen Tapes { get; private set; }

        /// <summary>Set before Start to drive the burglar with something other than a person.</summary>
        public IRobberControls Controls;

        void Start()
        {
            SetMood();
            Controls ??= Autopilot.FromEditor(this);
            BeginBreakIn();
        }

        void SetMood()
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.13f, 0.15f, 0.2f);
            RenderSettings.skybox = null;
            RenderSettings.reflectionIntensity = 0.2f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.02f, 0.03f, 0.06f);
            RenderSettings.fogStartDistance = 16;
            RenderSettings.fogEndDistance = 48;
            var moon = new GameObject("Moon").AddComponent<Light>();
            moon.transform.SetParent(transform);
            moon.type = LightType.Directional;
            moon.color = new Color(0.55f, 0.65f, 0.9f);
            moon.intensity = 0.35f;
            moon.shadows = LightShadows.Soft;
            moon.transform.rotation = Quaternion.Euler(48, 35, 0);
        }

        void BeginBreakIn()
        {
            BreakIn = new BreakIn(DemoHouse.Create());
            _before = (EntityState[])BreakIn.States.Clone();
            View = HouseView.Build(BreakIn);
            View.Show(_before);
            View.Robber.gameObject.SetActive(false);
            Player = RobberPlayer.Create(BreakIn);
            if (Controls != null) Player.Controls = Controls;
            Surveillance = Surveillance.Watch(BreakIn);
            _buzz = BreakIn.House.ElectricFloors.Select(f => Sounds.Loop("buzz", View.transform, f.Center.ToUnity(), 0.35f)).ToArray();
            _ended = -1;
            _wasLive = false;
            SetPaused(false);
        }

        void SetPaused(bool paused)
        {
            _paused = paused;
            bool playing = !paused && Tapes == null && _ended < 0;
            Time.timeScale = paused ? 0 : 1;
            Cursor.lockState = playing && Controls == null ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !playing;
        }

        void Update()
        {
            var keys = Keyboard.current;
            if (keys != null && keys.escapeKey.wasPressedThisFrame) SetPaused(!_paused);
            if (_paused)
            {
                if (keys != null && keys.qKey.wasPressedThisFrame) Quit();
                else if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) SetPaused(false);
                return;
            }

            if (Tapes)
            {
                if (Tapes.WantsAnotherGo) StartOver();
                return;
            }

            _help -= Time.deltaTime;
            for (int id = 1; id < BreakIn.States.Length; id++) View.Show(id, BreakIn.States[id]);

            bool live = BreakIn.StateOf(EntityKind.ElectricFloor, 0) == 1;
            if (live && !_wasLive)
            {
                Sounds.Play("click", Player.transform.position);
                foreach (var buzz in _buzz) buzz.Play();
            }
            _wasLive = live;

            if (!BreakIn.Over) return;
            if (_ended < 0)
            {
                _ended = 0;
                if (BreakIn.Outcome == Outcome.Died)
                    Sounds.Play(BreakIn.CauseOfDeath == "Electrocuted" ? "zap" : "thud", Player.transform.position);
            }
            _ended += Time.deltaTime;
            if (_ended >= EndPause) OpenTapes();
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

            var screen = new GameObject("Screen").AddComponent<Camera>();
            screen.transform.SetParent(Tapes.transform);
            screen.gameObject.AddComponent<AudioListener>();
            screen.cullingMask = 0;
            screen.clearFlags = CameraClearFlags.SolidColor;
            screen.backgroundColor = Color.black;
            SetPaused(false);
        }

        void StartOver()
        {
            Destroy(Tapes.gameObject);
            Destroy(View.gameObject);
            Destroy(Player.gameObject);
            Destroy(Surveillance.gameObject);
            Tapes = null;
            _help = 5;
            BeginBreakIn();
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void OnDestroy()
        {
            Time.timeScale = 1;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.depth = -1;
            Gui.Begin();
            float w = Gui.Width;
            if (!Tapes) DrawPlaying(w);
            if (!_paused) return;
            Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, 0.7f));
            Gui.Text(new Rect(0, 300, w, 50), "Paused", 36, Gui.Ink, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(0, 355, w, 30), "Click to go back     Q to quit", 18, Gui.Dim, TextAnchor.MiddleCenter);
        }

        void DrawPlaying(float w)
        {
            if (BreakIn.Over)
            {
                bool died = BreakIn.Outcome == Outcome.Died;
                Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, Mathf.Clamp01(_ended / (died ? 0.5f : 1.5f)) * 0.92f));
                string title = died ? BreakIn.CauseOfDeath : "Got away";
                string detail = died ? "Everything you were carrying stays here." : $"${BreakIn.StolenValue:n0} in the van.";
                Gui.Text(new Rect(0, 300, w, 60), title, 46, died ? Gui.Bad : Gui.Accent, TextAnchor.MiddleCenter, true);
                Gui.Text(new Rect(0, 362, w, 30), detail, 20, Gui.Ink, TextAnchor.MiddleCenter);
                return;
            }

            Gui.Fill(new Rect(w / 2 - 2, 358, 4, 4), new Color(1, 1, 1, 0.75f));
            if (Player.Prompt != null)
            {
                Gui.Text(new Rect(0, 400, w, 30), "E   " + Player.Prompt, 20, Gui.Ink, TextAnchor.MiddleCenter, true);
                if (Player.HoldProgress > 0)
                    Gui.Fill(new Rect(w / 2 - 80, 434, 160 * Player.HoldProgress, 5), Gui.Accent);
            }

            float y = 676;
            var pocketed = BreakIn.House.Loot.Where((_, i) => BreakIn.StateOf(EntityKind.Loot, i) == LootState.Pocketed).ToList();
            if (BreakIn.Held >= 0)
            {
                Gui.Text(new Rect(28, y, 600, 26), $"Carrying the {BreakIn.House.Loot[BreakIn.Held].Name}     G  Put down where you're looking", 18, Gui.Ink);
                y -= 26;
            }
            if (pocketed.Count > 0) Gui.Text(new Rect(28, y, 700, 26), "Pockets: " + string.Join(", ", pocketed.Select(l => l.Name)), 18, Gui.Ink);
            if (BreakIn.StolenValue > 0)
                Gui.Text(new Rect(w - 328, 676, 300, 26), $"${BreakIn.StolenValue:n0}", 24, Gui.Accent, TextAnchor.UpperRight, true);

            if (_help <= 0) return;
            var ink = Gui.Ink;
            ink.a = Mathf.Clamp01(_help / 2);
            Gui.Text(new Rect(28, 26, 600, 34), "Case the place, get in, carry it back to the van.", 22, ink, bold: true);
            Gui.Text(new Rect(28, 60, 900, 26), "WASD move    Shift run    Space jump    Ctrl crouch    E use    Click swing    F flashlight    Esc pause", 16, ink);
        }
    }
}
