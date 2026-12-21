using System;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The frame rate, the ping, how strong the connection is, and how fast the server's answering, small in the top corner. Off unless it's
    /// turned on in the settings. It only draws, and asks the server something small now and then if the game's gone quiet. With it off, there's
    /// still a warning in the same corner when the connection's really bad, so nobody thinks it's the game that's broken.
    /// </summary>
    public sealed class ConnectionNote : MonoBehaviour
    {
        public const string Setting = "connection";
        const float AskEvery = 2, LookEvery = 0.5f, SettlesIn = 2; // seconds

        public static bool IsOn => Settings.Get(Setting) == "yes";

        Connection.Reading _now;
        float _nextLook, _lastLook, _lastSame;
        int _frames;
        double? _rate;
        bool _asking, _warning;
        string _rateSaid = "- FPS", _pingSaid, _serverSaid; // only put together when it looks, not every frame

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin() => DontDestroyOnLoad(new GameObject("Connection note").AddComponent<ConnectionNote>().gameObject);

        void Update()
        {
            _frames++;
            float now = Time.unscaledTime;
            if (now < _nextLook) return;
            _rate = _lastLook > 0 && now > _lastLook ? _frames / (now - _lastLook) : (double?)null;
            (_frames, _lastLook, _nextLook) = (0, now, now + LookEvery);
            _now = Online.Current?.Link.Read() ?? default;
            if (IsOn) (_rateSaid, _pingSaid, _serverSaid) = (_rate is { } r ? $"{r:0} FPS" : "- FPS", "Ping " + Say(_now.Ping), "Server " + Say(_now.Server));
            // It has to be bad for a moment before it says so, and better for a moment before it stops.
            bool bad = _now.Sure && _now.Strength == Connection.Grade.Poor;
            if (bad == _warning) _lastSame = now;
            else if (now - _lastSame >= SettlesIn) (_warning, _lastSame) = (bad, now);
            if (IsOn && !_asking && Online.Current is { } online && online.Link.Quiet > AskEvery) Ask(online);
        }

        async void Ask(Online online)
        {
            _asking = true;
            try
            {
                await online.Hello();
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused)
            {
                // It's been counted already.
            }
            finally
            {
                _asking = false;
            }
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || !IsOn && !_warning) return;
            GUI.depth = -700; // over the screens, and under anything the server says
            Gui.Begin();
            var back = new Color(0, 0, 0, 0.45f);
            if (!IsOn)
            {
                var small = new Rect(Gui.Width - 156, 2, 150, 20);
                Gui.Fill(small, back);
                Bars(small.x + 8, small.yMax - 5, Connection.Grade.Poor);
                Gui.Text(new Rect(small.x + 32, small.y, 112, small.height), "Bad connection", 13, Gui.Palette.Red, TextAnchor.MiddleRight);
                return;
            }
            var rate = new Rect(Gui.Width - (Online.Current == null ? 78 : 344), 2, 72, 20);
            Gui.Fill(rate, back);
            Gui.Text(rate, _rateSaid, 13, ColorOf(JudgeRate(_rate)), TextAnchor.MiddleCenter);
            if (Online.Current == null) return; // on your own, there's no server to talk about
            var box = new Rect(Gui.Width - 268, 2, 262, 20);
            Gui.Fill(box, back);
            Gui.Text(new Rect(box.x + 8, box.y, 100, box.height), _pingSaid, 13, ColorOf(_now.PingGrade), TextAnchor.MiddleLeft);
            Bars(box.x + 112, box.yMax - 5, _now.Strength);
            Gui.Text(new Rect(box.x + 146, box.y, 110, box.height), _serverSaid, 13, ColorOf(_now.ServerGrade), TextAnchor.MiddleRight);
        }

        /// <summary>Three bars, two or one, so it doesn't take telling red from green.</summary>
        static void Bars(float x, float bottom, Connection.Grade strength)
        {
            int bars = strength == Connection.Grade.Unknown ? 0 : 4 - (int)strength;
            for (int i = 0; i < 3; i++)
            {
                float high = 5 + i * 4;
                Gui.Fill(new Rect(x + i * 7, bottom - high, 5, high), i < bars ? ColorOf(strength) : Gui.Palette.Faint);
            }
        }

        static Connection.Grade JudgeRate(double? rate) => rate is not { } r ? Connection.Grade.Unknown
            : r >= 50 ? Connection.Grade.Good : r >= 30 ? Connection.Grade.Fair : Connection.Grade.Poor;

        static string Say(double? time) => time is not { } t ? "-" : t < 1 ? "<1 ms" : $"{t:0} ms";

        static Color ColorOf(Connection.Grade grade) => grade switch
        {
            Connection.Grade.Good => Gui.Palette.Green,
            Connection.Grade.Fair => Gui.Palette.Gold,
            Connection.Grade.Poor => Gui.Palette.Red,
            _ => Gui.Dim,
        };
    }
}
