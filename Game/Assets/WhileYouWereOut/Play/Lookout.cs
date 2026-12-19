using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// At home, looking out of your own windows at whoever's on the street. From here you can shut the blinds, or
    /// turn the sprinklers on them.
    /// </summary>
    public sealed class Lookout : MonoBehaviour
    {
        const float EyesUp = 1.5f, BehindGlass = 0.42f, BehindBlinds = 0.05f, MostTurn = 70;

        struct Spot
        {
            public Vector3 At; // in the middle of the window, as high as your eyes, in the lot's own terms
            public Vector3 Out;
            public bool Peephole;
        }

        readonly List<Spot> _spots = new List<Spot>();
        Neighborhood _street;
        OnlineHouse _home;
        int _spot;
        float _yaw, _pitch, _dryUntil, _sorryUntil;
        string _sorry;
        bool _asking;
        Texture2D _hole;
        HouseView _clean; // whose glass has been wiped

        public Camera Eyes { get; private set; }

        /// <summary>Back to building.</summary>
        public bool Done { get; private set; }

        /// <summary>For tests to press keys with.</summary>
        public Key? Pressed;

        Neighborhood.Lot Mine => _street.Mine;

        public static Lookout Open(Neighborhood street, OnlineHouse home)
        {
            var lookout = new GameObject("Lookout").AddComponent<Lookout>();
            (lookout._street, lookout._home) = (street, home);
            lookout.Setup();
            return lookout;
        }

        /// <summary>False if there's nothing to look out of.</summary>
        public static bool CanLook(HouseLayout house) => Find(house).Count > 0;

        static List<Spot> Find(HouseLayout house)
        {
            var enclosed = house.Enclosed();
            var found = new List<Spot>();
            foreach (var e in house.Edges)
            {
                bool front = enclosed.Contains(e.Front);
                if (front == enclosed.Contains(e.Back) || e.Kind != EdgeKind.Window && e.Kind != EdgeKind.FrontDoor) continue;
                found.Add(new Spot { At = e.Center.ToUnity() + Vector3.up * EyesUp, Out = (front ? -e.Normal : e.Normal).ToUnity(), Peephole = e.Kind == EdgeKind.FrontDoor });
            }
            // Around the house in order, starting at the left end of the front.
            var middle = new Vector3(HouseLayout.LotSize / 2f, 0, HouseLayout.LotSize / 2f);
            return found.OrderBy(s => s.At.y).ThenBy(s => -s.Out.z * 1 + Mathf.Abs(s.Out.x) * 2 + Mathf.Max(0, s.Out.z) * 4).ThenBy(s => Vector3.Dot(s.At - middle, Quaternion.Euler(0, 90, 0) * -s.Out)).ToList();
        }

        void Setup()
        {
            Eyes = new GameObject("Eyes").AddComponent<Camera>();
            Eyes.transform.SetParent(transform, false);
            Eyes.nearClipPlane = 0.03f;
            Eyes.clearFlags = CameraClearFlags.SolidColor;
            Eyes.gameObject.AddComponent<AudioListener>();
            _spots.AddRange(Find(Mine.House));
            GoTo(Mathf.Max(0, _spots.FindIndex(s => !s.Peephole && s.Out.z < -0.5f)));

            _hole = new Texture2D(128, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 128; x++)
                for (int y = 0; y < 128; y++)
                    _hole.SetPixel(x, y, new Color(0.02f, 0.02f, 0.02f, Mathf.InverseLerp(0.84f, 0.98f, new Vector2(x - 63.5f, y - 63.5f).magnitude / 64)));
            _hole.Apply();
        }

        void OnDestroy() => Destroy(_hole);

        void GoTo(int spot)
        {
            if (_spots.Count == 0) return;
            _spot = (spot + _spots.Count) % _spots.Count;
            (_yaw, _pitch) = (0, 4);
        }

        void Update()
        {
            if (Done || _spots.Count == 0)
            {
                Done = true;
                return;
            }
            if (Time.timeScale == 0) return;
            var keys = Keyboard.current;
            bool Hit(Key key) => Pressed == key || keys != null && keys[key].wasPressedThisFrame;
            if (Mouse.current != null && Pressed == null && Cursor.lockState == CursorLockMode.Locked)
            {
                var turn = Mouse.current.delta.ReadValue() * 0.1f;
                _yaw = Mathf.Clamp(_yaw + turn.x, -MostTurn, MostTurn);
                _pitch = Mathf.Clamp(_pitch - turn.y, -50, 70);
            }
            if (Hit(Key.A)) GoTo(_spot - 1);
            else if (Hit(Key.D)) GoTo(_spot + 1);
            else if (Hit(Key.B)) Change("blinds", !Mine.BlindsShut);
            else if (Hit(Key.R)) Change("sprinklers", true);
            else if (Hit(Key.E)) Done = true;
            Pressed = null;

            if (_clean != Mine.View)
            {
                // Right up against it the glass would only be a haze over everything.
                _clean = Mine.View;
                foreach (var part in _clean.GetComponentsInChildren<Renderer>(true))
                    if (part.gameObject.layer == Layers.Glass || part.sharedMaterial && part.sharedMaterial.renderQueue >= 3000) part.enabled = false;
            }

            var spot = _spots[_spot];
            bool peeking = Mine.BlindsShut && !spot.Peephole;
            var at = spot.At + (spot.Peephole ? spot.Out * 0.1f : -spot.Out * (peeking ? BehindBlinds : BehindGlass));
            Eyes.fieldOfView = spot.Peephole ? 100 : 62;
            Eyes.transform.SetPositionAndRotation(_street.transform.TransformPoint(Mine.ToStreet(at)),
                Quaternion.LookRotation(_street.transform.TransformDirection(Quaternion.Euler(0, Mine.Yaw, 0) * spot.Out)) * Quaternion.Euler(0, _yaw, 0) * Quaternion.Euler(_pitch, 0, 0));
        }

        async void Change(string what, bool on)
        {
            if (_asking || what == "sprinklers" && Time.unscaledTime < _dryUntil) return;
            _asking = true;
            try
            {
                float rest = await _home.ChangeFront(what, on);
                if (!this) return;
                _sorry = null;
                _dryUntil = Time.unscaledTime + rest;
                if (what == "blinds") Sounds.PlayFlat(on ? "blinds_shut" : "blinds_open"); // the street says how they are now
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                (_sorry, _sorryUntil) = (e is Online.Refused ? e.Message : "Can't reach the server.", Time.unscaledTime + 3);
            }
            finally
            {
                _asking = false;
            }
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || Done || _spots.Count == 0) return;
            Gui.Begin();
            float w = Gui.Width;
            bool peephole = _spots[_spot].Peephole;
            if (peephole)
            {
                var dark = new Color(0.02f, 0.02f, 0.02f);
                var round = new Rect(w / 2 - 360, 0, 720, 720);
                GUI.DrawTexture(round, _hole);
                Gui.Fill(new Rect(0, 0, round.x + 1, 720), dark);
                Gui.Fill(new Rect(round.xMax - 1, 0, w - round.xMax + 1, 720), dark);
            }
            else if (Mine.BlindsShut)
            {
                // Two fingers between the slats.
                for (float y = -20; y < 720; y += 58)
                {
                    float gap = Mathf.Abs(y + 24 - 350);
                    if (gap < 90) continue;
                    float thick = gap < 150 ? 38 : 52;
                    Gui.Fill(new Rect(0, y, w, thick), new Color(0.2f, 0.19f, 0.17f));
                    Gui.Fill(new Rect(0, y, w, 4), new Color(0.32f, 0.31f, 0.28f));
                }
            }
            if (_sorry != null && Time.unscaledTime < _sorryUntil) Gui.Text(new Rect(0, 610, w, 28), _sorry, 20, Gui.Bad, TextAnchor.MiddleCenter, true);
            int rest = Mathf.CeilToInt(_dryUntil - Time.unscaledTime);
            string water = Mine.SprinklersOn ? "Sprinklers on" : rest > 0 ? $"Sprinklers in {rest}" : "R  Sprinklers";
            Gui.Text(new Rect(0, 672, w, 26), $"A D  {(peephole ? "Windows" : "Other windows")}      B  {(Mine.BlindsShut ? "Open the blinds" : "Shut the blinds")}      {water}      E  Back to building", 17, Gui.Ink, TextAnchor.MiddleCenter, true);
        }
    }
}
