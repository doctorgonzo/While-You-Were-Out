using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WhileYouWereOut.Play
{
    /// <summary>The first thing you see: sign in, carry on as whoever you were, or play offline.</summary>
    public sealed class StartScreen : MonoBehaviour
    {
        readonly List<(string label, Action act)> _buttons = new List<(string, Action)>();
        Online _online;
        CancellationTokenSource _signingIn;
        string _message = "";
        Updater _updater;
        bool _updating;
        Texture2D _logo, _street;

        /// <summary>Set once the player has picked how to play.</summary>
        public bool Done { get; private set; }
        /// <summary>The line to the server for whoever signed in, or null when offline. Whoever takes it has to close it.</summary>
        public Online SignedIn { get; private set; }

        public static StartScreen Open()
        {
            var screen = new GameObject("Start screen").AddComponent<StartScreen>();
            var eyes = screen.gameObject.AddComponent<Camera>();
            eyes.clearFlags = CameraClearFlags.SolidColor;
            eyes.backgroundColor = new Color(0.03f, 0.035f, 0.055f);
            eyes.cullingMask = 0;
            screen.gameObject.AddComponent<AudioListener>();
            screen._logo = Resources.Load<Texture2D>("Title/logo");
            screen._street = Resources.Load<Texture2D>("Title/title_background");
            screen._online = new Online(Online.Server, Online.TokenPath);
            if (Updater.Possible) screen.LookForUpdate();
            else screen.Begin();
            return screen;
        }

        void Begin()
        {
            if (_online.Remembered) Recall();
            else Offer();
        }

        async void LookForUpdate()
        {
            Show("Checking for a newer version...");
            _updater = new Updater();
            bool newer = await _updater.Check();
            if (!this) return;
            if (!newer) Begin();
            // Started with -update, it doesn't ask.
            else if (Environment.GetCommandLineArgs().Contains("-update")) GetUpdate();
            else OfferUpdate($"Version {_updater.NewVersion} is out. You need it to play online.");
        }

        void OfferUpdate(string message) => Show(message, ("Update", GetUpdate), ("Play offline", () => Done = true));

        async void GetUpdate()
        {
            Show("");
            _updating = true;
            try
            {
                await _updater.Install();
                if (!this) return;
                _updating = false;
                Show("Restarting...");
                Prototype.Quit();
            }
            catch (Updater.Failed e)
            {
                OfferUpdate(e.Message);
            }
            catch (Exception e) when (Online.Unreachable(e))
            {
                OfferUpdate("Lost the server partway. Try again.");
            }
            finally
            {
                _updating = false;
            }
        }

        void Show(string message, params (string, Action)[] buttons)
        {
            if (!this) return; // left while waiting for the server
            _message = message;
            _buttons.Clear();
            _buttons.AddRange(buttons);
        }

        void Offer(string message = "") => Show(message,
            ("Discord", () => SignIn("discord")), ("Google", () => SignIn("google")), ("Play offline", () => Done = true));

        void Welcome() => Show("Signed in as " + _online.Name, ("Play", () =>
        {
            SignedIn = _online;
            _online = null;
            Done = true;
        }), ("Sign out", SignOut));

        async void Recall()
        {
            Show("Signing in...", ("Play offline", () => Done = true));
            try
            {
                await _online.Check();
                if (_online.Name != null) Welcome();
                else Offer("Sign in again to keep playing online.");
            }
            catch (Exception e) when (Online.Unreachable(e))
            {
                Show("Can't reach the server.", ("Try again", Recall), ("Play offline", () => Done = true));
            }
        }

        async void SignIn(string provider)
        {
            Show("Reaching the server...");
            var signingIn = _signingIn = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            try
            {
                await _online.Check(); // so a server that's down says so here, not as a broken page in the browser
                if (!this) return;
                Show("Finish signing in in your browser.", ("Cancel", signingIn.Cancel));
                await _online.SignIn(provider, Application.OpenURL, signingIn.Token);
                if (_online.Name != null) Welcome();
                else Offer("That didn't work. Try again.");
            }
            catch (TaskCanceledException) when (signingIn.IsCancellationRequested)
            {
                Offer();
            }
            catch (OperationCanceledException) when (signingIn.IsCancellationRequested)
            {
                Offer();
            }
            catch (Exception e) when (Online.Unreachable(e))
            {
                Offer("Can't reach the server.");
            }
            finally
            {
                if (_signingIn == signingIn) _signingIn = null;
                signingIn.Dispose();
            }
        }

        async void SignOut()
        {
            Offer();
            try
            {
                await _online.SignOut();
            }
            catch (Exception e) when (Online.Unreachable(e))
            {
                // Forgotten on this computer, which is what was asked for.
            }
        }

        static Rect ButtonAt(int i) => new Rect(Gui.Width / 2 - 130, 350 + i * 58, 260, 46);

        void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) _signingIn?.Cancel();
            if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return;
            for (int i = 0; i < _buttons.Count; i++)
            {
                if (!ButtonAt(i).Contains(Gui.Pointer)) continue;
                _buttons[i].act();
                return;
            }
            if (QuitAt.Contains(Gui.Pointer)) Prototype.Quit();
        }

        static Rect QuitAt => new Rect(20, 672, 80, 32);

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            Gui.Begin();
            float w = Gui.Width;
            if (_street)
            {
                GUI.DrawTexture(new Rect(0, 0, w, 720), _street, ScaleMode.ScaleAndCrop);
                Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, 0.12f));
            }
            if (_logo) GUI.DrawTexture(new Rect(w / 2 - 290, 10, 580, 290), _logo, ScaleMode.ScaleToFit);
            else Gui.Text(new Rect(0, 180, w, 70), "While You Were Out", 54, Gui.Accent, TextAnchor.MiddleCenter, true);
            string message = _updating ? $"Getting version {_updater.NewVersion}: {Mathf.FloorToInt(_updater.Progress * 100)}%" : _message;
            Gui.Text(new Rect(0, 304, w, 30), message, 20, Gui.Ink, TextAnchor.MiddleCenter);
            for (int i = 0; i < _buttons.Count; i++)
            {
                var at = ButtonAt(i);
                bool over = at.Contains(Gui.Pointer);
                Gui.Fill(at, over ? Gui.Accent : new Color(0.12f, 0.12f, 0.16f, 0.85f));
                Gui.Text(at, _buttons[i].label, 20, over ? Color.black : Gui.Ink, TextAnchor.MiddleCenter, true);
            }
            Gui.Text(QuitAt, "Quit", 18, QuitAt.Contains(Gui.Pointer) ? Gui.Accent : Gui.Dim);
            Gui.Text(new Rect(0, 680, w - 24, 24), "Version " + Application.version, 15, Gui.Dim, TextAnchor.UpperRight);
        }

        void OnDestroy()
        {
            _signingIn?.Cancel();
            _online?.Dispose();
            _updater?.Dispose();
        }
    }
}
