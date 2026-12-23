using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// At home, right up against one of your own windows, or the peephole in the front door. From here you can shut the
    /// blinds, or turn the sprinklers on whoever's out there.
    /// </summary>
    public sealed class Lookout : MonoBehaviour
    {
        const float EyesUp = 1.5f, BehindGlass = 0.42f, BehindBlinds = 0.05f, MostTurn = 70;

        Neighborhood _street;
        OnlineHouse _home;
        Homebody _who;
        Edge _opening;
        Vector3 _at, _out; // the middle of the window, as high as your eyes, in the lot's own terms
        float _yaw, _pitch, _dryUntil, _sorryUntil;
        string _sorry;
        bool _asking;
        Texture2D _hole;
        readonly List<Renderer> _glass = new List<Renderer>(); // right up against it, it would only be a haze over everything

        public Camera Eyes { get; private set; }

        /// <summary>Back to the room.</summary>
        public bool Done { get; private set; }
        public void Back() => Done = true;

        /// <summary>For tests to press keys with.</summary>
        public Key? Pressed;

        Neighborhood.Lot Mine => _street.Mine;

        bool IsPeephole => _opening.Kind == EdgeKind.FrontDoor;

        /// <summary>At a window, or the front door.</summary>
        public static Lookout Open(Neighborhood street, OnlineHouse home, Homebody who, Edge opening)
        {
            var lookout = new GameObject("Lookout").AddComponent<Lookout>();
            (lookout._street, lookout._home, lookout._who, lookout._opening) = (street, home, who, opening);
            lookout.Setup();
            return lookout;
        }

        void Setup()
        {
            Eyes = new GameObject("Eyes").AddComponent<Camera>();
            Play.Look.Bloom(Eyes);
            Eyes.transform.SetParent(transform, false);
            Eyes.nearClipPlane = 0.03f;
            Eyes.clearFlags = CameraClearFlags.SolidColor;
            Eyes.gameObject.AddComponent<AudioListener>();
            _at = _opening.Center.ToUnity() + Vector3.up * EyesUp;
            _out = -_who.Inward(_opening);
            _pitch = 4;
            foreach (var part in Mine.View.GetComponentsInChildren<Renderer>())
                if (part.enabled && (part.gameObject.layer == Layers.Glass || part.sharedMaterial && part.sharedMaterial.renderQueue >= 3000)) _glass.Add(part);
            foreach (var part in _glass) part.enabled = false;

            _hole = new Texture2D(128, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 128; x++)
                for (int y = 0; y < 128; y++)
                    _hole.SetPixel(x, y, new Color(0.02f, 0.02f, 0.02f, Mathf.InverseLerp(0.84f, 0.98f, new Vector2(x - 63.5f, y - 63.5f).magnitude / 64)));
            _hole.Apply();
        }

        void OnDestroy()
        {
            Destroy(_hole);
            foreach (var part in _glass)
                if (part) part.enabled = true;
        }

        void Update()
        {
            if (Done || Time.timeScale == 0) return;
            bool Hit(Key key, Act act) => Pressed == key || Keys.Down(act);
            if (Pressed == null && Cursor.lockState == CursorLockMode.Locked)
            {
                var turn = Keys.Look;
                _yaw = Mathf.Clamp(_yaw + turn.x, -MostTurn, MostTurn);
                _pitch = Mathf.Clamp(_pitch - turn.y, -50, 70);
            }
            if (Hit(Key.R, Act.Other) && !IsPeephole && _who.CoveringName(_opening) != null) _who.TurnBlinds(_opening);
            else if (Hit(Key.Q, Act.Drone) && _home != null) TurnOnSprinklers();
            else if (Hit(Key.E, Act.Use))
            {
                Sounds.PlayFlat("ui_back");
                Done = true;
            }
            Pressed = null;

            var at = _at + _out * (IsPeephole ? 0.1f : _who.IsCovered(_opening) ? -BehindBlinds : -BehindGlass);
            Eyes.fieldOfView = IsPeephole ? 100 : 62;
            Eyes.transform.SetPositionAndRotation(_street.transform.TransformPoint(Mine.ToStreet(at)),
                Quaternion.LookRotation(_street.transform.TransformDirection(Quaternion.Euler(0, Mine.Yaw, 0) * _out)) * Quaternion.Euler(0, _yaw, 0) * Quaternion.Euler(_pitch, 0, 0));
        }

        async void TurnOnSprinklers()
        {
            if (_asking || Time.unscaledTime < _dryUntil) return;
            _asking = true;
            try
            {
                float rest = await _home.ChangeFront("sprinklers", true);
                if (!this) return;
                _sorry = null;
                _dryUntil = Time.unscaledTime + rest;
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                (_sorry, _sorryUntil) = (Online.Explain(e), Time.unscaledTime + 3);
            }
            finally
            {
                _asking = false;
            }
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || Done) return;
            Gui.Begin();
            float w = Gui.Width;
            if (IsPeephole)
            {
                var dark = new Color(0.02f, 0.02f, 0.02f);
                var round = new Rect(w / 2 - 360, 0, 720, 720);
                GUI.DrawTexture(round, _hole);
                Gui.Fill(new Rect(0, 0, round.x + 1, 720), dark);
                Gui.Fill(new Rect(round.xMax - 1, 0, w - round.xMax + 1, 720), dark);
            }
            else if (_who.IsCovered(_opening) && _who.CoveringName(_opening) == "curtains")
            {
                // Held open a hand's width, with the folds running down either side.
                for (int side = 0; side < 2; side++)
                    for (int i = 0; i * 46 < w / 2 - 120; i++)
                    {
                        float x = side == 0 ? w / 2 - 120 - (i + 1) * 46 : w / 2 + 120 + i * 46;
                        Gui.Fill(new Rect(x, 0, 46, 720), new Color(0.2f, 0.05f, 0.08f));
                        Gui.Fill(new Rect(side == 0 ? x + 30 : x, 0, 16, 720), new Color(0.13f, 0.03f, 0.05f));
                    }
            }
            else if (_who.IsCovered(_opening))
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
            string water = Mine.SprinklersOn ? "Sprinklers on" : rest > 0 ? $"Sprinklers in {rest}" : KeyCaps.Of(Act.Drone) + "Turn on the sprinklers";
            KeyCaps.Line(new Rect(0, 672, w, 26), (IsPeephole || _who.CoveringName(_opening) is not string hung ? "" : $"{KeyCaps.Of(Act.Other)}{(_who.IsCovered(_opening) ? "Open" : "Shut")} the {hung}      ") + (_home == null ? "" : water + "      ") + KeyCaps.Of(Act.Use) + "Step back", 17, Gui.Ink, TextAnchor.MiddleCenter, true);
        }
    }
}
