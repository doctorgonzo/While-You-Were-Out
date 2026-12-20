using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// What a controller needs that a mouse and keyboard already have: a pointer on every screen that's clicked, and a
    /// keyboard to click on wherever something has to be typed. It's also what looks at the keys first, every frame.
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    [NoAutoStaticsCleanup] // cleared in Reset
    public sealed class PadPointer : MonoBehaviour
    {
        const float KeyWide = 46, KeyHigh = 36, Gap = 4, Across = 10;
        static readonly string[] Letters = { "1234567890", "qwertyuiop", "asdfghjkl'", "zxcvbnm,.?", ":/-_@!$&()" };

        bool _capitals, _put, _hidOurs;

        /// <summary>The keyboard's on screen, so a click on it isn't a click on what's under it.</summary>
        public static bool KeyboardUp { get; private set; }
        public static Rect KeyboardArea { get; private set; }
        public static bool BackspaceDown { get; private set; }
        public static bool BackspaceHeld { get; private set; }
        public static bool EnterDown { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => (KeyboardUp, BackspaceDown, BackspaceHeld, EnterDown) = (false, false, false, false);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            var pointer = new GameObject("Pointer and keys").AddComponent<PadPointer>();
            DontDestroyOnLoad(pointer.gameObject);
        }

        static float Left => Gui.Width / 2 - (Across * (KeyWide + Gap) - Gap) / 2;
        static float Top => 720 - 6 * (KeyHigh + Gap) - 10;
        static Rect KeyAt(int row, float column, float wide = 1) => new Rect(Left + column * (KeyWide + Gap), Top + row * (KeyHigh + Gap), wide * (KeyWide + Gap) - Gap, KeyHigh);
        static Rect CapitalsAt => KeyAt(5, 0, 2);
        static Rect SpaceAt => KeyAt(5, 2, 4);
        static Rect DeleteAt => KeyAt(5, 6, 2);
        static Rect DoneAt => KeyAt(5, 8, 2);

        void Update()
        {
            (BackspaceDown, BackspaceHeld, EnterDown) = (false, false, false);
            bool wanted = Keys.OnPad && Keys.WantsText && Cursor.lockState != CursorLockMode.Locked;
            if (!wanted) _put = false;
            else if (Keys.PadDown(GamepadButton.North)) _put = !_put; // out of the way, to get at what's under it
            KeyboardUp = wanted && !_put;
            KeyboardArea = new Rect(Left - 10, Top - 30, Across * (KeyWide + Gap) + 16, 6 * (KeyHigh + Gap) + 36);
            if (KeyboardUp)
            {
                var at = Gui.Pointer;
                bool click = Keys.PadDown(GamepadButton.South);
                BackspaceDown = Keys.PadDown(GamepadButton.West) || click && DeleteAt.Contains(at);
                BackspaceHeld = Keys.PadHeld(GamepadButton.West) || Keys.PadHeld(GamepadButton.South) && DeleteAt.Contains(at);
                EnterDown = click && DoneAt.Contains(at);
                if (click && CapitalsAt.Contains(at)) _capitals = !_capitals;
                else if (click && SpaceAt.Contains(at)) Keys.Say(' ');
                else if (click)
                    for (int row = 0; row < Letters.Length; row++)
                        for (int column = 0; column < Letters[row].Length; column++)
                            if (KeyAt(row, column).Contains(at)) Keys.Say(_capitals ? char.ToUpperInvariant(Letters[row][column]) : Letters[row][column]);
            }
            Keys.Tick();
        }

        void LateUpdate()
        {
            Gui.HearClicks();
            // The controller's pointer is drawn here, so the mouse's is put away until the mouse moves again.
            bool ours = Keys.OnPad && Cursor.lockState != CursorLockMode.Locked;
            if (ours)
            {
                Cursor.visible = false;
                _hidOurs = true;
            }
            else if (_hidOurs)
            {
                _hidOurs = false;
                if (Cursor.lockState != CursorLockMode.Locked) Cursor.visible = true;
            }
        }

        void OnGUI()
        {
            GUI.depth = -1000; // over everything
            if (Event.current.type != EventType.Repaint) return;
            Gui.Begin();
            Gui.Tip();
            if (!Keys.OnPad || Cursor.lockState == CursorLockMode.Locked) return;
            var at = Gui.Pointer;
            if (KeyboardUp)
            {
                Gui.Fill(KeyboardArea, new Color(0.03f, 0.03f, 0.05f, 0.94f));
                Gui.Text(new Rect(KeyboardArea.x, KeyboardArea.y + 4, KeyboardArea.width, 20), $"{Keys.PadName(GamepadButton.West)}  delete        {Keys.PadName(GamepadButton.North)}  put this away", 13, Gui.Dim, TextAnchor.MiddleCenter);
                for (int row = 0; row < Letters.Length; row++)
                    for (int column = 0; column < Letters[row].Length; column++)
                        Gui.Button(KeyAt(row, column), (_capitals ? char.ToUpperInvariant(Letters[row][column]) : Letters[row][column]).ToString(), 18);
                Gui.Button(CapitalsAt, "ABC", 15, _capitals);
                Gui.Button(SpaceAt, "Space", 15);
                Gui.Button(DeleteAt, "Delete", 15);
                Gui.Button(DoneAt, "OK", 15);
            }
            else if (Keys.WantsText) Gui.Text(new Rect(0, 694, Gui.Width, 20), $"{Keys.PadName(GamepadButton.North)}  keyboard", 13, Gui.Dim, TextAnchor.MiddleCenter);
            // A ring with a dot in it, dark around the edge so it shows on anything.
            Gui.Fill(new Rect(at.x - 7, at.y - 7, 14, 14), new Color(0, 0, 0, 0.85f));
            Gui.Fill(new Rect(at.x - 5, at.y - 5, 10, 10), Gui.Accent);
            Gui.Fill(new Rect(at.x - 2, at.y - 2, 4, 4), new Color(0, 0, 0, 0.85f));
        }
    }
}
