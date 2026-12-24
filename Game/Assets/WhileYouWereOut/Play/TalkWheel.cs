using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Lines and emotes for people without a mic. Hold the key, flick the mouse, and let go: all the way out is a line, and a little is
    /// an emote. The mouse stops turning your head while it's up. (docs/plan-crews.md, stage 7)
    /// </summary>
    public sealed class TalkWheel
    {
        const float Dead = 0.22f, Inner = 0.62f, Reach = 130; // the first two are parts of the last, which is in mouse counts
        const float BetweenLines = 1.05f, ShownFor = 1.6f;

        // Clockwise from the top. The names are what the server and the briefs call them.
        static readonly (string id, string says)[] Lines =
        {
            ("chat_cops", "Cops!"), ("chat_here", "Over here."), ("chat_get_out", "Get out!"), ("chat_grab", "Grab that."),
            ("chat_wait", "Wait."), ("chat_go", "Go, go, go."), ("chat_shh", "Shh."), ("chat_nice", "Nice."),
        };
        static readonly (string id, string says)[] Emotes =
        {
            ("emote_wave", "Wave"), ("emote_thumbs_up", "Thumbs up"), ("emote_point", "Point"), ("emote_shrug", "Shrug"),
            ("emote_shh", "Shush"), ("emote_countdown", "3, 2, 1"), ("emote_cheer", "Cheer"), ("emote_slow_clap", "Slow clap"),
            ("emote_air_walk", "Air walk"), ("emote_heel_tap", "Heel tap"), // you can walk while you do these (Issue 81)
        };

        /// <summary>What a line says, or null if it's an emote, or something from a newer game.</summary>
        public static string Words(string id)
        {
            foreach (var line in Lines)
                if (line.id == id) return line.says;
            return null;
        }

        /// <summary>The recording of a line in one of the voices, "chat_cops_a", or a click until there is one.</summary>
        public static string Voiced(string id, string voice) => Sounds.IsRecorded(id + "_" + voice) ? id + "_" + voice : "ui_click";

        /// <summary>The one emote with a voice.</summary>
        public const string Cheer = "emote_cheer";
        public static string CheerIn(string voice) => "cheer_" + voice;

        static int _upOn = -9;

        /// <summary>The mouse is the wheel's. It's still true for the frame after, so whoever asks first doesn't matter.</summary>
        public static bool IsUp => Time.frameCount - _upOn <= 1;

        static int _couldOn = -9;

        /// <summary>There's somewhere to use it, as of this frame or the last.</summary>
        public static bool CanOpen => Time.frameCount - _couldOn <= 1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => _upOn = _couldOn = -9;

        bool _up;
        Vector2 _aim; // y is up, and 1 is all the way out
        int _over = -1; // 0 to 7 for a line, 8 to 17 for an emote
        string _said;

        /// <summary>You've just done an emote. True if you get to see it, so there's no need to say so.</summary>
        public Func<string, bool> Emoted;
        float _saidAt = -9;

        /// <summary>Every frame.</summary>
        public void Run(OnlineHouse home, bool can, Action<string, bool> tell)
        {
            if (!can || home == null)
            {
                _up = false;
                return;
            }
            _couldOn = Time.frameCount;
            if (!_up)
            {
                if (!Keys.Down(Act.Wheel)) return;
                (_up, _aim, _over) = (true, Vector2.zero, -1);
                Sounds.PlayFlat("wheel_open");
            }
            if (!Keys.Held(Act.Wheel))
            {
                _up = false;
                if (_over >= 0) Say(home, _over < 8 ? Lines[_over] : Emotes[_over - 8], tell);
                return;
            }
            _upOn = Time.frameCount;
            if (Mouse.current != null) _aim += Mouse.current.delta.ReadValue() * (Settings.MouseSpeed / Reach);
            _aim += Keys.Stick(true) * (4 * Time.unscaledDeltaTime);
            _aim = Vector2.ClampMagnitude(_aim, 1);
            int over = -1;
            if (_aim.magnitude > Dead)
            {
                float turn = Mathf.Repeat(Mathf.Atan2(_aim.x, _aim.y) * Mathf.Rad2Deg, 360);
                over = _aim.magnitude > Inner ? Mathf.RoundToInt(turn / 45) % 8 : 8 + Mathf.RoundToInt(turn / Slice) % Emotes.Length;
            }
            if (over != _over && over >= 0) Sounds.PlayFlat("wheel_tick");
            _over = over;
        }

        async void Say(OnlineHouse home, (string id, string says) what, Action<string, bool> tell)
        {
            if (Time.unscaledTime - _saidAt < BetweenLines) return;
            bool seen = Words(what.id) == null && (Emoted?.Invoke(what.id) ?? false);
            (_said, _saidAt) = (seen ? null : what.says, Time.unscaledTime);
            string line = what.id == Cheer ? CheerIn(Skins.Voice) : what.id + "_" + Skins.Voice;
            Sounds.PlayFlat(Sounds.IsRecorded(line) ? line : "wheel_pick");
            if (what.id == "emote_slow_clap" && !seen) // or their hands do it
                for (int i = 0; i < RobberBody.Claps; i++) Sounds.PlayFlat("clap", RobberBody.ClapAt(i));
            try
            {
                await home.Say(what.id);
            }
            catch (Online.Refused)
            {
                // Too soon after the last one, or the server's only just heard of them. It isn't worth a notice.
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.OutOfDate)
            {
                tell(Online.Explain(e), true);
            }
        }

        /// <summary>The hint for it is there whenever it can be used, on the left, just above what's in your hands and pockets.</summary>
        public void Draw(float w, bool can)
        {
            if (can && !_up && Keys.Name(Act.Wheel) is { Length: > 0 } key) KeyCaps.Line(new Rect(28, 618, 200, 26), KeyCaps.Of(key) + (Keys.OnPad && Keys.WheelSharesButton ? "hold to talk" : "talk"), 16, Gui.Dim);
            // What you just said, since you can't see yourself.
            if (_said != null && Time.unscaledTime - _saidAt < ShownFor && !_up) Bubble(new Vector2(w / 2, 560), _said, 17, Gui.Ink);
            if (!_up) return;
            var middle = new Vector2(w / 2, 360);
            Gui.Draw(middle, Half * 2, "wheel_ring", Color.white);
            if (_over >= 0) Gui.Turned(middle, _over < 8 ? _over * 45 : (_over - 8) * Slice, () => Gui.Draw(middle, Half * 2, _over < 8 ? "wheel_slice_outer" : "wheel_slice_inner", Color.white));
            static Vector2 Way(float turn) => new Vector2(Mathf.Sin(turn * Mathf.Deg2Rad), -Mathf.Cos(turn * Mathf.Deg2Rad));
            for (int i = 0; i < Lines.Length; i++) Slot(middle + Way(i * 45) * Half * (1 + Inner) / 2, 44, Lines[i], 15, _over == i);
            for (int i = 0; i < Emotes.Length; i++) Slot(middle + Way(i * Slice) * Half * (Inner + Dead) / 2 * 1.06f, 30, Emotes[i], 11, _over == i + 8);
            var dot = middle + new Vector2(_aim.x, -_aim.y) * Half;
            Gui.Fill(new Rect(dot.x - 5, dot.y - 5, 10, 10), Gui.Palette.Bg);
            Gui.Fill(new Rect(dot.x - 4, dot.y - 4, 8, 8), Gui.Palette.Pink);
        }

        static float Slice => 360f / Emotes.Length; // the pictures of the wheel are drawn for ten of these
        const float Half = 290; // from the middle of the wheel to its edge, on a screen 720 high

        /// <summary>The picture, with the words under it.</summary>
        static void Slot(Vector2 at, float side, (string id, string says) what, int letters, bool hot)
        {
            var ink = hot ? Gui.Palette.Bg : Gui.Ink;
            Gui.Draw(at + Vector2.down * (letters * 0.6f), side, what.id, ink);
            Gui.Plain(new Rect(at.x - 80, at.y + side / 2 - letters * 0.6f, 160, letters + 6), what.says, letters, ink, TextAnchor.MiddleCenter, true);
        }

        static void Bubble(Vector2 bottom, string says, int size, Color ink)
        {
            float wide = Gui.Measure(says, size, true).x + 22, tall = size + 14;
            var area = new Rect(bottom.x - wide / 2, bottom.y - tall, wide, tall);
            Gui.Shadow(area, 3);
            Gui.Bevel(area, Gui.Palette.Panel);
            Gui.Plain(area, says, size, ink, TextAnchor.MiddleCenter, true);
        }

        /// <summary>What everybody near you is saying, over their heads, and their name if it's up.</summary>
        public static void DrawSaid(float w, Passersby others, Camera eyes)
        {
            if (!others || !eyes) return;
            foreach (var saying in others.Sayings)
            {
                if (Words(saying.What) is not { } words) continue;
                var spot = eyes.WorldToViewportPoint(others.Over(saying));
                if (spot.z < 0.3f) continue;
                Bubble(new Vector2(spot.x * w, (1 - spot.y) * 720 - 26), words, spot.z < 25 ? 17 : 14, saying.Mate ? CrewScreen.ColorOf(others.CrewColor) : Gui.Ink);
            }
        }
    }
}
