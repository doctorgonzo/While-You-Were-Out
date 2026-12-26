using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WhileYouWereOut.Play
{
    /// <summary>The first thing you see: pick a server, sign in, carry on as whoever you were, or play offline.</summary>
    public sealed class StartScreen : MonoBehaviour
    {
        const int LongestAddress = 200, LongestName = 24;
        const string NoAccount = "Without an account", BackUp = "Back up my key", Offline = "Play offline";
        const string Papers = "https://github.com/doctorgonzo/While-You-Were-Out/blob/main/docs/";

        /// <summary>What signing in to our own server means agreeing to, in pieces, since two of them are links.</summary>
        static readonly (string text, string page)[] Agreement =
        {
            ("By signing in, you agree to the", null), ("terms", "terms.md"), ("and", null), ("privacy policy", "privacy.md"),
        };

        /// <summary>What a button doesn't say itself, for whoever points at it.</summary>
        static string HintFor(string label) => label switch
        {
            Offline => "Just you, and a different house. Nothing carries over",
            NoAccount => "Your house is tied to this PC",
            BackUp => "Copy key.txt somewhere safe. Without it, your house is gone",
            _ => null,
        };

        readonly List<(string label, Action act)> _buttons = new List<(string, Action)>();
        Servers.Entry _at;
        Online _online;
        Online.Welcome _hello;
        CancellationTokenSource _signingIn;
        string _message = "";
        Updater _updater;
        bool _updating, _busy, _checking, _agreeing;
        string _lookedFor; // a version the server said it wants, once it's been looked into

        /// <summary>It's on screen, so nobody's playing yet.</summary>
        public static bool IsUp { get; private set; }
        Texture2D _street, _shade;
        MenuStreet _live; // the real street, over the picture of one
        string _looking; // whose street it is, or was asked for
        TitleNote _note;
        Texture2D _logo;

        // Something being typed: an address or a name.
        bool _hearing;
        SettingsScreen _settings;
        BugScreen _bug;
        string _typed, _typedNote;
        int _longest;
        Action<string> _then;

        /// <summary>Set once the player has picked how to play.</summary>
        public bool Done { get; private set; }
        /// <summary>The line to the server for whoever signed in, or null when offline. Whoever takes it has to close it.</summary>
        public Online SignedIn { get; private set; }

        public static StartScreen Open(Light moon)
        {
            var screen = new GameObject("Start screen").AddComponent<StartScreen>();
            IsUp = true;
            var eyes = screen.gameObject.AddComponent<Camera>();
            Look.Bloom(eyes);
            eyes.clearFlags = CameraClearFlags.SolidColor;
            eyes.backgroundColor = new Color(0.03f, 0.035f, 0.055f);
            eyes.cullingMask = 0;
            screen._live = MenuStreet.Behind(eyes, moon);
            screen._shade = MakeShade();
            screen.gameObject.AddComponent<AudioListener>();
            screen._music = Sounds.FlatLoop("music_start", screen.transform);
            screen._note = new TitleNote();
            screen._street = Resources.Load<Texture2D>("Title/title_background");
            screen._logo = Resources.Load<Texture2D>("Title/logo");
            screen.Connect(Servers.Current());
            return screen;
        }

        void Connect(Servers.Entry at)
        {
            _online?.Dispose();
            _updater?.Dispose();
            if (_at != null) BackBy = default; // it was another one that's restarting
            (_at, _hello, _updater) = (at, null, null);
            (_looking, _lookedFor) = (null, null);
            _live.Hide();
            _online = new Online(at);
            if (Updater.Possible) LookForUpdate();
            else Greet();
        }

        /// <summary>
        /// Puts the street behind the menu: the real one for whoever's signed in, and otherwise the one for playing offline. Whatever goes wrong,
        /// the offline one will do.
        /// </summary>
        async void ShowStreet()
        {
            var online = _online;
            // A full street has no room for anybody to look at it either.
            bool real = online.Name != null && !online.Full;
            string looking = real ? $"{_at.KnownAs} {online.Id}" : "offline";
            if (_looking == looking) return;
            _looking = looking;
            if (real)
            {
                try
                {
                    var (mine, plan, ahead) = await OnlineHouse.Peek(online);
                    if (this && _looking == looking) _live.Show(mine, plan, ahead, online.Van, online);
                    return;
                }
                catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate || e is FormatException || e is ArgumentException)
                {
                    if (!this || _looking != looking) return;
                }
            }
            _live.Show(Builder.Current(), null, TimeSpan.Zero, null);
        }

        /// <summary>Darker toward the left, so the menu can be read whatever's behind it.</summary>
        static Texture2D MakeShade()
        {
            const int wide = 64;
            var shade = new Texture2D(wide, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < wide; x++) shade.SetPixel(x, 0, new Color(0.02f, 0.03f, 0.05f, 0.72f * Mathf.SmoothStep(1, 0, x / (wide - 1f))));
            shade.Apply(false);
            return shade;
        }

        /// <summary>Shuts it now, street and all, since the next street goes up in the same place.</summary>
        public void Close()
        {
            _live.TakeDown();
            Destroy(gameObject);
        }

        async void LookForUpdate()
        {
            var at = _at;
            Show("Checking for a newer version...");
            _checking = true;
            _updater?.Dispose();
            _updater = new Updater(at.Address);
            bool newer = await _updater.Check();
            if (!this || at != _at) return;
            _checking = false;
            if (!newer) Greet();
            // Started with -update, it doesn't ask.
            else if (Environment.GetCommandLineArgs().Contains("-update")) GetUpdate();
            else OfferUpdate($"Version {_updater.NewVersion} is out. You need it to play here.");
        }

        void OfferUpdate(string message) => Show(message, ("Update", GetUpdate), (Offline, () => Done = true));

        async void GetUpdate()
        {
            Show("");
            _updating = true;
            if (!_heist) _heist = Score.Open(transform);
            try
            {
                await _updater.Install();
                if (!this) return;
                _updating = false;
                // Away clean: the music stops dead and the getaway piece plays out before the restart.
                Destroy(_heist.gameObject);
                Show("Got it. Restarting...");
                Sounds.PlayFlat("music_job");
                await Task.Delay(TimeSpan.FromSeconds(Sounds.Length("music_job")));
                if (!this) return;
                Prototype.Quit();
            }
            catch (Updater.Failed e)
            {
                if (_heist) Destroy(_heist.gameObject);
                OfferUpdate(e.Message);
            }
            catch (Exception e) when (Online.Unreachable(e))
            {
                if (_heist) Destroy(_heist.gameObject);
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
            StopTyping();
            _busy = buttons.Length == 0;
            _agreeing = false;
            _links.Clear();
            _message = message;
            _buttons.Clear();
            _buttons.AddRange(buttons);
        }

        /// <summary>Asks the server what it is and how to sign in, then carries on as whoever was signed in last time.</summary>
        async void Greet()
        {
            var at = _at;
            Show("Reaching the server...");
            try
            {
                _hello = await _online.Hello();
                if (!this || at != _at) return;
                if (_online.Remembered) Recall();
                else Offer();
            }
            catch (Online.Refused e)
            {
                if (this && at == _at) Show(e.Message, ("Try again", Greet), ("Another server", ChooseServer), (Offline, () => Done = true));
            }
            catch (Exception e) when (Online.Unreachable(e))
            {
                if (this && at == _at) CantReach(e);
            }
        }

        /// <summary>Until when a server that's restarting is worth trying again by itself. (ClosingBanner)</summary>
        public static DateTime BackBy { get; set; }

        const string Restarting = "The server's restarting...";

        async void TryAgainSoon()
        {
            var at = _at;
            Show(Restarting, (Offline, () => Done = true));
            await Task.Delay(2000);
            if (!this || at != _at || Done || _message != Restarting) return; // they've gone off to do something else
            if (Updater.Possible) LookForUpdate(); // it might be back as a newer one
            else Greet();
        }

        void CantReach(Exception e = null)
        {
            if (DateTime.UtcNow < BackBy)
            {
                TryAgainSoon();
                return;
            }
            var buttons = new List<(string, Action)> { ("Try again", Greet) };
            if (!_at.BuiltIn) buttons.Add(("It has a new address", AskNewAddress));
            buttons.Add((Offline, () => Done = true));
            Show(e == null ? "Can't reach the server." : Online.Explain(e), buttons.ToArray());
            ShowStreet();
        }

        void Offer(string message = "")
        {
            var buttons = new List<(string, Action)>();
            var ways = _hello?.signin ?? Array.Empty<string>();
            if (ways.Contains("discord")) buttons.Add(("Discord", () => SignIn("discord")));
            if (ways.Contains("google")) buttons.Add(("Google", () => SignIn("google")));
            if (ways.Contains("key")) buttons.Add((buttons.Count == 0 ? "Sign in" : NoAccount, () => SignInWithKey()));
            buttons.Add((Offline, () => Done = true));
            Show(message == "" && ways.Length > 0 ? "Sign in to play online" : message, buttons.ToArray());
            _agreeing = _at.BuiltIn && ways.Length > 0; // somebody else's server isn't ours to have terms for
            if (this) ShowStreet();
        }

        /// <summary>Google doesn't say what to call anybody, so whoever comes that way gets asked, once.</summary>
        void AskName(string prompt = "What should this street call you?", string start = "") => Type(prompt, start, LongestName, PickName, Welcome);

        async void PickName(string name)
        {
            var at = _at;
            Show("Signing in...");
            try
            {
                await _online.PickName(name);
                if (this && at == _at) Welcome();
            }
            catch (Online.Refused e)
            {
                if (this && at == _at) AskName(e.Message, name);
            }
            catch (Exception e) when (Online.Unreachable(e))
            {
                if (this && at == _at) CantReach(e);
            }
        }

        void Welcomed()
        {
            if (_online.Unnamed) AskName();
            else Welcome();
        }

        /// <summary>Takes a place on the street, which might have filled up while this screen was open.</summary>
        async void Play()
        {
            var at = _at;
            Show("Reaching the server...");
            try
            {
                await _online.Check(playing: true);
                if (!this || at != _at) return;
                if (Updater.Possible && ClosingBanner.Newer != null) LookForUpdate(); // it came out while this screen was open
                else if (_online.Name == null) Offer("Sign in again to keep playing online.");
                else if (_online.Full) Welcome();
                else
                {
                    SignedIn = _online;
                    _online = null;
                    Done = true;
                }
            }
            catch (Exception e) when (Online.Unreachable(e))
            {
                if (this && at == _at) CantReach(e);
            }
        }

        void Welcome()
        {
            var buttons = new List<(string, Action)>
            {
                (_online.Full ? "Try again" : "Play", Play),
                ("Sign out", SignOut),
            };
            // The key is the whole account. Losing it loses the house.
            if (_hello != null && _hello.signin.Contains("key") && Servers.HasKey) buttons.Add((BackUp, ShowKey));
            buttons.Add(("Delete account", ReallyDelete));
            if (_online.Full) buttons.Insert(1, (Offline, () => Done = true));
            Show(_online.Full ? "The street's full right now." : "Signed in as " + _online.Name, buttons.ToArray());
            if (this) ShowStreet();
        }

        /// <summary>Said once, and then they type their name, so it's never a slip of the mouse.</summary>
        void ReallyDelete() => Show("Your house, your money, and everything else here, gone for good.",
            ("Keep it", Welcome), ("Delete it", () => Type($"Type {_online.Name} to delete it", "", LongestName, Delete, Welcome)));

        async void Delete(string typed)
        {
            var at = _at;
            Show("Deleting it...");
            try
            {
                await _online.DeleteAccount(typed);
                if (this && at == _at) Offer("It's gone.");
            }
            catch (Online.Refused e)
            {
                if (this && at == _at) Show(e.Message, ("Back", Welcome));
            }
            catch (Exception e) when (Online.Unreachable(e))
            {
                if (this && at == _at) CantReach(e);
            }
        }

        /// <summary>Opens the folder with the key picked out, or just the folder.</summary>
        static void ShowKey()
        {
            try
            {
                System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{Servers.KeyPath.Replace('/', '\\')}\"");
            }
            catch (Exception)
            {
                Application.OpenURL("file:///" + Servers.Folder.Replace('\\', '/'));
            }
        }

        async void Recall()
        {
            var at = _at;
            Show("Signing in...", (Offline, () => Done = true));
            try
            {
                await _online.Check();
                if (!this || at != _at) return;
                if (_online.Name != null) Welcomed();
                else Offer("Sign in again to keep playing online.");
            }
            catch (Exception e) when (Online.Unreachable(e))
            {
                if (this && at == _at) CantReach(e);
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
                if (_online.Name != null) Welcomed();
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
                Offer(Online.Explain(e));
            }
            finally
            {
                if (_signingIn == signingIn) _signingIn = null;
                signingIn.Dispose();
            }
        }

        /// <summary>With the key this game keeps for this server. Somebody new here gets asked what to be called.</summary>
        async void SignInWithKey(string name = null)
        {
            var at = _at;
            Show("Signing in...");
            try
            {
                bool known = await _online.SignInWithKey(Servers.KeyFor(at), name);
                if (!this || at != _at) return;
                if (!known) Type("What should this street call you?", "", LongestName, typed => SignInWithKey(typed), () => Offer(), "Your house is tied to this PC. Back up key.txt to move it.");
                else if (_online.Name != null) Welcome();
                else Offer("That didn't work. Try again.");
            }
            catch (Online.Refused e)
            {
                if (this && at == _at) Offer(e.Message);
            }
            catch (Exception e) when (Online.Unreachable(e))
            {
                if (this && at == _at) Offer(Online.Explain(e));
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
            if (this) ShowStreet(); // not your house any more
        }

        // Servers

        void ChooseServer()
        {
            _signingIn?.Cancel();
            var buttons = new List<(string, Action)>();
            var all = Servers.All();
            // The one the game came with, and the last few added.
            foreach (var entry in all.Take(1).Concat(all.Skip(Math.Max(1, all.Count - 3))))
                buttons.Add(((entry.KnownAs == _at.KnownAs ? "> " : "") + entry.Host, () => Pick(entry)));
            buttons.Add(("Add a server", () => Type("Type or paste the server's address", "", LongestAddress, Add, ChooseServer)));
            if (!_at.BuiltIn) buttons.Add(("Forget " + Short(_at.Host, 18), () =>
            {
                Servers.Forget(_at);
                Connect(Servers.Current());
            }));
            buttons.Add(("Back", () => Connect(_at)));
            Show("Which server?", buttons.ToArray());
        }

        void Pick(Servers.Entry entry)
        {
            Servers.Choose(entry);
            Connect(entry);
        }

        void Add(string typed)
        {
            if (Servers.Add(typed) is { } entry) Connect(entry);
            else Type("That isn't an address. Type or paste the server's address", typed, LongestAddress, Add, ChooseServer);
        }

        void AskNewAddress() => Type("Its new address. It'll still know you", "", LongestAddress, typed =>
        {
            if (Servers.Move(_at, typed)) Connect(_at);
            else CantReach();
        }, () => CantReach());

        static string Short(string text, int length) => text.Length <= length ? text : text.Substring(0, length - 1) + "…";

        // Typing

        void Type(string prompt, string start, int longest, Action<string> then, Action back, string note = null)
        {
            Show(prompt, ("OK", Typed), ("Back", back));
            _typedNote = note;
            (_typed, _longest, _then, _hearing) = (start ?? "", longest, then, true);
            Keys.Typed += Hear;
        }

        void StopTyping()
        {
            if (_hearing) Keys.Typed -= Hear;
            (_hearing, _then, _typed) = (false, null, null);
        }

        void Hear(char c)
        {
            if (_typed != null && !char.IsControl(c) && _typed.Length < _longest) _typed += c;
        }

        void Typed()
        {
            var (then, typed) = (_then, (_typed ?? "").Trim());
            if (then == null || typed.Length == 0) return;
            StopTyping();
            then(typed);
        }

        bool Typing => _then != null;

        Rect ButtonAt(int i)
        {
            bool many = _buttons.Count > 5;
            return new Rect(Middle - 130, 350 + (Typing ? 58 : 0) + i * (many ? 46 : 58), 260, many ? 38 : 46);
        }

        /// <summary>The middle of the menu. It moves over to the left as the street comes up, so your house isn't behind it.</summary>
        float Middle => Mathf.Lerp(Gui.Width / 2, 320, _live.Shown);

        readonly List<(Rect at, string page)> _links = new List<(Rect, string)>(); // where they were last drawn, since only drawing can measure words

        /// <summary>One line under the buttons, with the links in it underlined.</summary>
        void DrawAgreement()
        {
            _links.Clear();
            if (!_agreeing) return;
            const int size = 15;
            string all = string.Join(" ", Agreement.Select(p => p.text)), soFar = "";
            float left = Middle - Gui.Measure(all, size).x / 2, y = ButtonAt(_buttons.Count - 1).yMax + 10;
            foreach (var (text, page) in Agreement)
            {
                soFar += (soFar == "" ? "" : " ") + text;
                var words = Gui.Measure(text, size);
                // Measured from the start of the line, so the spaces between count.
                var at = new Rect(left + Gui.Measure(soFar, size).x - words.x, y, words.x, words.y);
                var color = page != null && Gui.Over(at) ? Gui.Accent : Gui.Ink;
                Gui.Edged(new Rect(at.x, at.y, at.width + 4, at.height), text, size, color); // a hair wider, so it can't wrap
                if (page == null) continue;
                Gui.Fill(new Rect(at.x, at.yMax - 1, at.width, 1), color);
                _links.Add((at, page));
            }
        }

        static Rect QuitAt => new Rect(20, 672, 80, 32);
        static Rect BugAt => new Rect(20, 612, 160, 44);
        static Rect SettingsAt => new Rect(104, 672, 110, 32);
        static Rect ServerAt => new Rect(Gui.Width / 2 - 220, 674, 440, 28);
        /// <summary>Not while they're typing: both would hear it, and what they type is nobody else's business.</summary>
        bool CanReport => !_updating && !Typing;
        bool CanChange => !_updating && !Typing;

        AudioSource _music;
        Score _heist; // the game's own music, building with the download

        /// <summary>An update is a job: it starts on the street and ends in a chase, a step further every fifth of the way.</summary>
        static Score.Mood HeistFor(float done) => done switch
        {
            < 0.2f => Score.Mood.Street,
            < 0.4f => Score.Mood.Casing,
            < 0.6f => Score.Mood.Inside,
            < 0.8f => Score.Mood.Alarm,
            _ => Score.Mood.Chase,
        };

        void Update()
        {
            Sounds.Fade(_music, "music_start", _heist == null, Time.unscaledDeltaTime, _heist == null ? 4 : 1);
            if (_heist && _updating) _heist.Hear(HeistFor(_updater.Progress));
            if (_settings)
            {
                if (_settings.Done) Destroy(_settings.gameObject);
                return;
            }
            if (_bug)
            {
                if (_bug.Done) Destroy(_bug.gameObject);
                return;
            }
            if (Updater.Possible && !_updating && !_checking && !Typing && !Done && ClosingBanner.Newer is { } newer && newer != _lookedFor)
            {
                _lookedFor = newer;
                if (_updater?.NewVersion != newer) LookForUpdate();
            }
            if (Keys.Pause) _signingIn?.Cancel();
            if (Typing)
            {
                if (Keys.Backspace && _typed.Length > 0) _typed = _typed.Substring(0, _typed.Length - 1);
                if (Keys.Pasted is string pasted) _typed = (_typed + pasted).Substring(0, Mathf.Min(_longest, _typed.Length + pasted.Length));
                if (Keys.Enter)
                {
                    Typed();
                    return;
                }
            }
            if (!Keys.Click) return;
            for (int i = 0; i < _buttons.Count; i++)
            {
                if (!ButtonAt(i).Contains(Gui.Pointer)) continue;
                _buttons[i].act();
                return;
            }
            foreach (var (at, page) in _links)
            {
                if (!at.Contains(Gui.Pointer)) continue;
                Application.OpenURL(Papers + page);
                return;
            }
            if (QuitAt.Contains(Gui.Pointer)) Prototype.Quit();
            else if (SettingsAt.Contains(Gui.Pointer)) _settings = SettingsScreen.Open();
            else if (CanReport && BugAt.Contains(Gui.Pointer)) _bug = BugScreen.Open("The first screen", true);
            else if (ServerAt.Contains(Gui.Pointer) && CanChange) ChooseServer();
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || _settings || _bug && _bug.Ready) return; // a bug report wants a picture of this first
            Gui.Begin();
            float w = Gui.Width, middle = Middle, live = _live.Shown;
            if (_street && live < 1)
            {
                GUI.color = new Color(1, 1, 1, 1 - live);
                GUI.DrawTexture(new Rect(0, 0, w, 720), _street, ScaleMode.ScaleAndCrop);
                GUI.color = Color.white;
                Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, 0.12f * (1 - live)));
            }
            if (live > 0)
            {
                GUI.color = new Color(1, 1, 1, live);
                GUI.DrawTexture(new Rect(0, 0, 760, 720), _shade);
                GUI.color = Color.white;
            }
            if (_logo) GUI.DrawTexture(new Rect(middle - 250, 24, 500, 250), _logo, ScaleMode.ScaleToFit);
            // The slip's taped up in the corner, if the window's wide enough for both.
            if (w - 400 > middle + 235 && _note.Picture(_online?.Name) is { } note) GUI.DrawTexture(new Rect(w - 400, 14, 390, 195), note, ScaleMode.ScaleToFit);
            if (!_logo) Gui.Text(new Rect(middle - 320, 180, 640, 70), "While You Were Out", 54, Gui.Accent, TextAnchor.MiddleCenter, true);
            string message = _updating ? $"Getting version {_updater.NewVersion}: {Mathf.FloorToInt(_updater.Progress * 100)}%" : _message;
            Gui.Text(new Rect(middle - 320, 304, 640, 30), message, 20, Gui.Ink, TextAnchor.MiddleCenter);
            if (Typing)
            {
                var box = new Rect(middle - 260, 350, 520, 46);
                Gui.Fill(box, new Color(0.05f, 0.05f, 0.07f, 0.92f));
                string shown = _typed.Length > 44 ? "…" + _typed.Substring(_typed.Length - 43) : _typed;
                Gui.Text(box, shown + (Time.unscaledTime % 1 < 0.5f ? "|" : " "), 20, Gui.Accent, TextAnchor.MiddleCenter, true);
                if (_typedNote != null) Gui.Text(new Rect(middle - 320, ButtonAt(_buttons.Count - 1).yMax + 10, 640, 26), _typedNote, 17, Gui.Palette.Gold, TextAnchor.MiddleCenter, true);
            }
            for (int i = 0; i < _buttons.Count; i++)
            {
                var at = ButtonAt(i);
                bool over = Gui.Over(at, _buttons[i].label);
                Gui.Fill(at, over ? Gui.Accent : new Color(0.12f, 0.12f, 0.16f, 0.85f));
                Gui.Text(at, _buttons[i].label, _buttons.Count > 5 ? 17 : 20, over ? Color.black : Gui.Ink, TextAnchor.MiddleCenter, true);
                if (HintFor(_buttons[i].label) is { } hint) Gui.TipOver(at, hint);
            }
            DrawAgreement();
            DrawNotes(w);
            if (CanReport) Gui.Button(BugAt, BugScreen.Label, 16, main: true);
            Gui.Text(QuitAt, "Quit", 18, Gui.Over(QuitAt) ? Gui.Accent : Gui.Dim);
            Gui.Text(SettingsAt, "Settings", 18, Gui.Over(SettingsAt) ? Gui.Accent : Gui.Dim);
            if (_at != null)
                Gui.Text(ServerAt, (string.IsNullOrEmpty(_hello?.name) ? "" : _hello.name + "   ") + Short(_at.Host, 40) + (CanChange ? "   change" : ""), 15,
                    CanChange && Gui.Over(ServerAt) ? Gui.Accent : Gui.Dim, TextAnchor.MiddleCenter);
            Gui.Text(new Rect(0, 680, w - 24, 24), "Version " + Application.version, 15, Gui.Dim, TextAnchor.UpperRight);
            Gui.Tip();
        }

        /// <summary>What whoever runs this server has set that a player ought to know before moving in.</summary>
        void DrawNotes(float w)
        {
            if (_hello == null || _busy || _buttons.Count > 5) return;
            float y = 628;
            if (_hello.watched)
            {
                Gui.Text(new Rect(0, y, w, 22), "Whoever runs this server can see into every house on it.", 15, Gui.Palette.Gold, TextAnchor.MiddleCenter, true);
                y += 20;
            }
            if (_hello.HasOwnRules)
                Gui.Text(new Rect(0, y, w, 22), $"House rules: ${_hello.startingCash:n0} to start, ${_hello.paycheck:n0} a real day, police take {_hello.policePercent}% of the usual time.", 15, Gui.Dim, TextAnchor.MiddleCenter);
        }

        void OnDestroy()
        {
            IsUp = false;
            StopTyping();
            _signingIn?.Cancel();
            _online?.Dispose();
            _updater?.Dispose();
            _note.Throw();
            Destroy(_shade);
        }
    }
}
