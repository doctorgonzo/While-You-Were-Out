using System;
using System.Net.Http;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// "Saving..." at the top of whatever screen you're on, while something you asked for waits for your house to be saved first. It only
    /// draws. Most saves are over before it would show, so it doesn't flicker at you. (Polish 5.2)
    /// </summary>
    public sealed class SavingNote : MonoBehaviour
    {
        const float ShowAfter = 0.4f, AtLeast = 0.6f; // seconds

        /// <summary>The save's taking too long to wait for. It's still on its way, and nothing that was waiting for it has happened.</summary>
        public sealed class StillSaving : HttpRequestException
        {
            public StillSaving() : base("The house is still being saved") { }
        }

        static int _waiting;
        static float _since;
        float _shownAt = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => _waiting = 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin() => DontDestroyOnLoad(new GameObject("Saving note").AddComponent<SavingNote>().gameObject);

        /// <summary>Something's waiting for a save, until this is disposed of.</summary>
        public static IDisposable Waiting()
        {
            if (_waiting++ == 0) _since = Time.realtimeSinceStartup;
            return new Wait();
        }

        sealed class Wait : IDisposable
        {
            bool _over;

            public void Dispose()
            {
                if (_over) return;
                _over = true;
                _waiting = Math.Max(0, _waiting - 1);
            }
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            float now = Time.realtimeSinceStartup;
            if (_waiting > 0 && now - _since > ShowAfter)
            {
                if (_shownAt < 0) _shownAt = now;
            }
            else if (_shownAt >= 0 && now - _shownAt > AtLeast) _shownAt = -1;
            if (_shownAt < 0) return;
            GUI.depth = -800; // over the screens, and under the server's countdown
            Gui.Begin();
            var box = new Rect(Gui.Width / 2 - 75, 10, 150, 36);
            Gui.Shadow(box);
            Gui.Bevel(box, Gui.Palette.Panel2);
            Gui.Text(box, "Saving...", 18, Gui.Palette.Gold, TextAnchor.MiddleCenter, true);
        }
    }
}
