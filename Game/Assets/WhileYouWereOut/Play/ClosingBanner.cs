using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The server's about to stop or restart: a countdown in huge letters over everything, on every screen. Also whatever
    /// whoever runs it types to everybody (Server/Shout.cs), the same size and just as hard to miss. Every reply from a
    /// server that's counting down says how many seconds are left (see Server/Closing.cs), so it shows up within a moment of
    /// being asked for. Clicks and keys go through to the game under it. When the time's up, it's back to the start screen,
    /// unless that's still up. Nobody's in the middle of anything there, except maybe an update.
    /// Somebody who's been kicked or banned gets it over the whole screen right away, and then the game closes.
    /// </summary>
    public sealed class ClosingBanner : MonoBehaviour
    {
        const string Header = "X-WYWO-Closing", SayHeader = "X-WYWO-Say", OutHeader = "X-WYWO-Out";
        public const string VersionHeader = "X-WYWO-Version";
        const int BehindFor = 7; // seconds of countdown for a game that's behind

        /// <summary>
        /// Seconds from the end of the countdown to the start screen. By then the server's gone, so nobody in the middle of a
        /// job can be heard leaving it, which would count as dying in there. Jobs are only in its memory, so they're just off.
        /// </summary>
        const double Lingers = 3;
        const int RestartsWithin = 90; // seconds the start screen keeps trying for

        /// <summary>What closes the game, and what goes back to the start screen. The tests put something else here.</summary>
        public static Action Close = Prototype.Quit, Leave = Prototype.BackToMenu;

        static readonly object Gate = new();
        static DateTime? _endsAt; // on this computer's clock, so the two clocks never have to agree
        static bool _restart;
        static string _said;
        static DateTime _saidUntil;
        static int _saidNumber;
        static bool _closed, _behind;
        static float _saidSince;
        static string _out; // why they're out: "kicked", "banned", or empty if the server didn't say
        static DateTime _outAt;
        static string _newer;

        /// <summary>The version the server wants, if it's newer than this one. The start screen offers it.</summary>
        public static string Newer
        {
            get
            {
                lock (Gate) return _newer;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget()
        {
            lock (Gate) (_endsAt, _said, _saidNumber, _closed, _behind, _newer, _out, Close, Leave) = (null, null, 0, false, false, null, null, Prototype.Quit, Prototype.BackToMenu);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin() => DontDestroyOnLoad(new GameObject("Closing banner").AddComponent<ClosingBanner>().gameObject);

        /// <summary>Every reply from the server comes through here. One without the countdown means it was called off, unless its time was up: then it's restarted already.</summary>
        public static void Heard(HttpResponseMessage reply)
        {
            HearVersion(reply.Headers.TryGetValues(VersionHeader, out var wanted) ? wanted.FirstOrDefault() : null);
            string said = reply.Headers.TryGetValues(Header, out var values) ? values.FirstOrDefault() : null;
            HearSaid(reply.Headers.TryGetValues(SayHeader, out var shouted) ? shouted.FirstOrDefault() : null);
            lock (Gate)
            {
                if (_behind) return; // that's closing whatever the server does
                if (said == null)
                {
                    if (!IsPast) _endsAt = null;
                    return;
                }
                string[] parts = said.Split(';');
                if (!int.TryParse(parts[0], out int seconds)) return;
                _endsAt = DateTime.UtcNow.AddSeconds(seconds);
                _restart = parts.Length < 2 || parts[1] != "stop";
            }
        }

        static bool IsPast => _endsAt is { } ends && DateTime.UtcNow >= ends;

        /// <summary>They've left that server, for another one or to play offline, so its countdown isn't theirs.</summary>
        public static void NeverMind()
        {
            lock (Gate) (_endsAt, _behind) = (null, false);
        }

        /// <summary>They're not signed in any more, in the middle of playing. Nothing calls that off.</summary>
        public static void ShowOut(HttpResponseMessage reply)
        {
            lock (Gate)
            {
                if (_out != null || StartScreen.IsUp) return;
                (_out, _outAt, _closed) = (reply.Headers.TryGetValues(OutHeader, out var why) ? why.FirstOrDefault() ?? "" : "", DateTime.UtcNow, false);
            }
        }

        /// <summary>The server only lets the newest version play. If this isn't it, it's back to the start screen, which updates it.</summary>
        static void HearVersion(string wanted)
        {
            lock (Gate)
            {
                bool behind = Version.TryParse(wanted, out var newest) && Version.TryParse(Online.Version, out var mine) && mine < newest;
                _newer = behind ? wanted : null;
                if (_behind || !behind || StartScreen.IsUp || IsPast) return; // they're on their way to the start screen, which updates it
                (_behind, _endsAt) = (true, DateTime.UtcNow.AddSeconds(BehindFor));
            }
        }

        static void HearSaid(string said)
        {
            lock (Gate)
            {
                if (said == null)
                {
                    _said = null;
                    return;
                }
                string[] parts = said.Split(';');
                if (parts.Length < 3 || !int.TryParse(parts[0], out int number) || !int.TryParse(parts[1], out int seconds)) return;
                try
                {
                    string text = Encoding.UTF8.GetString(System.Convert.FromBase64String(parts[2]));
                    if (number != _saidNumber) _saidSince = -1; // a new one: it slams in when it's next drawn
                    (_said, _saidNumber, _saidUntil) = (text, number, DateTime.UtcNow.AddSeconds(seconds));
                }
                catch (FormatException)
                {
                }
            }
        }

        void Update()
        {
            lock (Gate)
            {
                if (_out != null)
                {
                    if (_closed || (DateTime.UtcNow - _outAt).TotalSeconds < Lingers) return;
                    _closed = true;
                }
                else
                {
                    if (_endsAt is not { } ends || (DateTime.UtcNow - ends).TotalSeconds < Lingers) return;
                    bool back = _restart || _behind;
                    (_endsAt, _behind) = (null, false);
                    if (StartScreen.IsUp) return;
                    if (back) StartScreen.BackBy = DateTime.UtcNow.AddSeconds(RestartsWithin);
                }
            }
            (_out != null ? Close : Leave)();
        }

        void OnGUI()
        {
            GUI.depth = -900; // over everything but the controller's pointer
            if (Event.current.type != EventType.Repaint) return;
            DateTime? endsAt;
            bool restart, behind;
            string shownOut;
            lock (Gate) (endsAt, restart, behind, shownOut) = (_endsAt, _restart, _behind, _out);
            if (shownOut != null)
            {
                Gui.Begin();
                Gui.Fill(new Rect(0, 0, Gui.Width, 720), new Color(0.05f, 0.02f, 0.03f));
                Gui.Text(new Rect(0, 300, Gui.Width, 120), shownOut == "kicked" ? "YOU'VE BEEN KICKED" : shownOut == "banned" ? "YOU'VE BEEN BANNED" : "YOU'VE BEEN SIGNED OUT", 72, Gui.Palette.Red, TextAnchor.MiddleCenter, bold: true);
                return;
            }
            DrawSaid(endsAt != null);
            if (endsAt is not { } ends) return;
            int left = Math.Max(0, (int)Math.Ceiling((ends - DateTime.UtcNow).TotalSeconds));
            Gui.Begin();
            float wide = Gui.Width;
            double remaining = (ends - DateTime.UtcNow).TotalSeconds;
            float beat = left > 0 ? (float)(remaining - Math.Floor(remaining)) : 0; // a flash as each second starts
            var band = new Rect(0, 150, wide, 300);
            Gui.Fill(band, new Color(0.05f, 0.02f, 0.03f, 0.82f));
            var edge = Color.Lerp(Gui.Palette.Red, Color.white, left <= 5 ? beat * 0.6f : 0);
            Gui.Fill(new Rect(0, band.y, wide, 8), edge);
            Gui.Fill(new Rect(0, band.yMax - 8, wide, 8), edge);

            string what = (behind ? "NEW VERSION" : restart ? "SERVER RESTARTING" : "SERVER SHUTTING DOWN") + (StartScreen.IsUp ? "" : ". BACK TO THE MENU");
            Gui.Text(new Rect(0, band.y + 22, wide, 70), what, 44, Gui.Palette.Ink, TextAnchor.MiddleCenter, bold: true);
            string count = left > 0 ? $"IN {left}" : behind ? "UPDATE IT THERE" : restart ? "BACK IN A MINUTE" : "NOW";
            int size = left > 0 ? 150 : 72;
            var number = new Rect(0, band.y + 92, wide, 190);
            Gui.Text(new Rect(number.x + 6, number.y + 6, number.width, number.height), count, size, new Color(0, 0, 0, 0.7f), TextAnchor.MiddleCenter, bold: true);
            Gui.Text(number, count, size, left <= 5 ? Color.Lerp(Gui.Palette.Red, Color.white, beat * 0.5f) : Gui.Palette.Gold, TextAnchor.MiddleCenter, bold: true);
        }

        /// <summary>What was said to everybody: huge, shaking as it lands, and gone when its time's up.</summary>
        static float DrawSaid(bool countdownToo)
        {
            string said;
            DateTime until;
            lock (Gate) (said, until) = (_said, _saidUntil);
            if (said == null || DateTime.UtcNow > until) return 0;
            if (_saidSince < 0) _saidSince = Time.unscaledTime;
            float age = Time.unscaledTime - _saidSince;

            Gui.Begin();
            float wide = Gui.Width;
            int size = said.Length <= 24 ? 72 : said.Length <= 50 ? 52 : 36;
            // It wraps by itself, so it's measured a line at a time.
            var lines = Wrap(said, size, wide - 80);
            float lineHigh = size * 1.25f, high = lines.Count * lineHigh + 90;
            float top = countdownToo ? 470 : 150;
            float shake = age < 0.6f ? (0.6f - age) * 30 : 0;
            var jolt = new Vector2(UnityEngine.Random.Range(-shake, shake), UnityEngine.Random.Range(-shake, shake));
            var band = new Rect(jolt.x, top + jolt.y, wide, high);
            Gui.Fill(band, new Color(0.04f, 0.03f, 0.08f, 0.86f));
            var edge = Color.Lerp(Gui.Palette.Pink, Gui.Palette.Gold, Mathf.PingPong(Time.unscaledTime * 3, 1));
            Gui.Fill(new Rect(band.x, band.y, wide, 8), edge);
            Gui.Fill(new Rect(band.x, band.yMax - 8, wide, 8), edge);
            Gui.Text(new Rect(band.x, band.y + 16, wide, 30), "FROM THE SERVER", 22, edge, TextAnchor.MiddleCenter, bold: true);
            for (int i = 0; i < lines.Count; i++)
                Gui.Text(new Rect(band.x, band.y + 58 + i * lineHigh, wide, lineHigh), lines[i], size, Gui.Palette.Ink, TextAnchor.MiddleCenter, bold: true);
            return band.yMax;
        }

        static System.Collections.Generic.List<string> Wrap(string text, int size, float wide)
        {
            var lines = new System.Collections.Generic.List<string>();
            string line = "";
            foreach (string word in text.Split(' '))
            {
                string longer = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && Gui.Measure(longer, size, bold: true).x > wide)
                {
                    lines.Add(line);
                    line = word;
                }
                else line = longer;
            }
            if (line.Length > 0) lines.Add(line);
            return lines;
        }
    }
}
