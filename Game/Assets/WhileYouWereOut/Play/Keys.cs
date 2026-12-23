using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Everything there's a key for, by what it does.</summary>
    public enum Act
    {
        Forward, Back, Left, Right,
        Run, Crouch, Jump, Use, Other, Lift, Swing, Camera, Light, Drone, Photos, NextTool, LastTool, Build,
        FloorUp, FloorDown, Turn, Move, Remove, WallHeight, Undo, Redo,
        Play, SkipBack, SkipAhead, NextSighting, Fast, Slow, GoodPart, Record,
        Eat, NextSnack, // the snack pocket, after everything else so nobody's saved keys move (Issue 26)
        Crew, Yes, No, Map, Ping, Wheel,
        Admin,
    }

    /// <summary>A key, a mouse button, or a turn of the wheel.</summary>
    public readonly struct Press : IEquatable<Press>
    {
        public const int LeftButton = 1, RightButton = 2, MiddleButton = 3, WheelUp = 4, WheelDown = 5;

        public readonly Key Key;
        public readonly int Mouse;

        public Press(Key key) => (Key, Mouse) = (key, 0);
        public Press(int mouse) => (Key, Mouse) = (Key.None, mouse);

        public bool IsNone => Key == Key.None && Mouse == 0;
        public bool Equals(Press other) => Key == other.Key && Mouse == other.Mouse;
        public override bool Equals(object other) => other is Press press && Equals(press);
        public override int GetHashCode() => (int)Key * 8 + Mouse;

        public bool Held
        {
            get
            {
                if (Mouse > 0) return Mouse >= WheelUp ? Down : Button(Mouse) is { isPressed: true };
                return Key != Key.None && Keyboard.current != null && Keyboard.current[Key].isPressed;
            }
        }

        public bool Down
        {
            get
            {
                if (Mouse >= WheelUp)
                {
                    float wheel = UnityEngine.InputSystem.Mouse.current != null ? UnityEngine.InputSystem.Mouse.current.scroll.y.ReadValue() : 0;
                    return Mouse == WheelUp ? wheel > 0 : wheel < 0;
                }
                if (Mouse > 0) return Button(Mouse) is { wasPressedThisFrame: true };
                return Key != Key.None && Keyboard.current != null && Keyboard.current[Key].wasPressedThisFrame;
            }
        }

        static UnityEngine.InputSystem.Controls.ButtonControl Button(int which)
        {
            var mouse = UnityEngine.InputSystem.Mouse.current;
            return mouse == null ? null : which == LeftButton ? mouse.leftButton : which == RightButton ? mouse.rightButton : mouse.middleButton;
        }

        /// <summary>What to call it on screen.</summary>
        public string Name
        {
            get
            {
                switch (Mouse)
                {
                    case LeftButton: return "Left mouse";
                    case RightButton: return "Right mouse";
                    case MiddleButton: return "Middle mouse";
                    case WheelUp: return "Wheel up";
                    case WheelDown: return "Wheel down";
                }
                switch (Key)
                {
                    case Key.None: return "";
                    case Key.LeftShift: return "Shift";
                    case Key.RightShift: return "Right Shift";
                    case Key.LeftCtrl: return "Ctrl";
                    case Key.RightCtrl: return "Right Ctrl";
                    case Key.LeftAlt: return "Alt";
                    case Key.RightAlt: return "Right Alt";
                    case Key.Space: return "Space";
                    case Key.Enter: return "Enter";
                    case Key.Tab: return "Tab";
                    case Key.Backspace: return "Backspace";
                    case Key.CapsLock: return "Caps Lock";
                    case Key.LeftArrow: return "Left arrow";
                    case Key.RightArrow: return "Right arrow";
                    case Key.UpArrow: return "Up arrow";
                    case Key.DownArrow: return "Down arrow";
                }
                // Whatever's printed on that key on this keyboard.
                string shown = Keyboard.current != null ? Keyboard.current[Key].displayName : null;
                return string.IsNullOrEmpty(shown) ? Key.ToString() : shown.Length == 1 ? shown.ToUpperInvariant() : shown;
            }
        }

        public string Write() => Mouse > 0 ? "mouse" + Mouse : Key.ToString();

        public static Press Read(string text) =>
            text != null && text.StartsWith("mouse") && int.TryParse(text.Substring(5), out int mouse) && mouse >= LeftButton && mouse <= WheelDown ? new Press(mouse)
            : Enum.TryParse(text, out Key key) ? new Press(key) : default;
    }

    /// <summary>
    /// Every key in the game, in one table that the player can change. Everything that wants to know whether something was
    /// pressed asks here, by what it does. A controller works the same way: the sticks walk and look, and off the street
    /// the left stick moves a pointer that A clicks.
    /// </summary>
    [NoAutoStaticsCleanup] // cleared in Reset
    public static class Keys
    {
        /// <summary>Two things can share a key if they're never wanted in the same place.</summary>
        public enum Place { Anywhere, Playing, Building, Tapes }

        public sealed class Row
        {
            public Act Act;
            public Place Place;
            public string Name;
            public Press First, Second;
            public GamepadButton? Pad;
            public Press UsualFirst, UsualSecond;
            public GamepadButton? UsualPad;

            /// <summary>If the keyboard's side of it can't be changed, what it is.</summary>
            public string Fixed;

            /// <summary>What the controller does it with, if that isn't a button.</summary>
            public string Stick;

            /// <summary>Not for this player, so it isn't in the settings and can't be in anything's way.</summary>
            public bool Hidden => Act == Act.Admin && !IsOperator;

            public bool IsUsual => First.Equals(UsualFirst) && Second.Equals(UsualSecond) && Pad == UsualPad;
        }

        const float DeadZone = 0.22f, BackspaceDelay = 0.35f, BackspaceEvery = 0.04f;

        static readonly List<Row> Table = new List<Row>();
        static Keyboard _heard;
        static Action<char> _typed;
        static Vector2 _pointer;
        static float _backspace, _scrolled;

        /// <summary>The controller was the last thing touched, so prompts name its buttons and the pointer is its own.</summary>
        public static bool OnPad { get; private set; }

        /// <summary>They run the server, so they've got the admin panel's key as well.</summary>
        public static bool IsOperator { get; set; }

        /// <summary>A letter was typed, on the keyboard or on the one drawn on screen for a controller.</summary>
        public static event Action<char> Typed
        {
            add => _typed += value;
            remove => _typed -= value;
        }

        /// <summary>Somebody's waiting for text.</summary>
        public static bool WantsText => _typed != null;

        /// <summary>One letter should go, this frame. Holding the key takes more.</summary>
        public static bool Backspace { get; private set; }
        public static bool Enter { get; private set; }

        /// <summary>What was pasted this frame, or null.</summary>
        public static string Pasted { get; private set; }

        /// <summary>Somebody's at the keys, the mouse or the controller right now.</summary>
        public static bool Busy { get; private set; }

        public static IReadOnlyList<Row> Rows
        {
            get
            {
                if (Table.Count == 0) Fill();
                return Table;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            Table.Clear();
            (_heard, _typed, OnPad, Backspace, Enter, Pasted, Busy, IsOperator) = (null, null, false, false, false, null, false, false);
        }

        static void Fill()
        {
            void Add(Act act, Place place, string name, Press first, GamepadButton? pad, Press second = default, string fixedAs = null, string stick = null) =>
                Table.Add(new Row { Act = act, Place = place, Name = name, UsualFirst = first, UsualSecond = second, UsualPad = pad, Fixed = fixedAs, Stick = stick });
            Press K(Key key) => new Press(key);

            Add(Act.Forward, Place.Anywhere, "Forward", K(Key.W), null, stick: "Left stick");
            Add(Act.Back, Place.Anywhere, "Back", K(Key.S), null, stick: "Left stick");
            Add(Act.Left, Place.Anywhere, "Left", K(Key.A), null, stick: "Left stick");
            Add(Act.Right, Place.Anywhere, "Right", K(Key.D), null, stick: "Left stick");

            Add(Act.Admin, Place.Anywhere, "Admin panel", K(Key.Backquote), null);

            Add(Act.Run, Place.Playing, "Run", K(Key.LeftShift), GamepadButton.LeftStick);
            Add(Act.Crouch, Place.Playing, "Crouch, or down in the air", K(Key.LeftCtrl), GamepadButton.East, K(Key.C));
            Add(Act.Jump, Place.Playing, "Jump, or up in the air", K(Key.Space), GamepadButton.South);
            Add(Act.Use, Place.Playing, "Use", K(Key.E), GamepadButton.West);
            Add(Act.Other, Place.Playing, "The second thing, held", K(Key.R), GamepadButton.North);
            Add(Act.Lift, Place.Playing, "Pick up or put down", K(Key.G), GamepadButton.DpadDown);
            Add(Act.Swing, Place.Playing, "Swing, or use what's in hand", new Press(Press.LeftButton), GamepadButton.RightTrigger);
            Add(Act.Camera, Place.Playing, "Hold up the camera", new Press(Press.RightButton), GamepadButton.LeftTrigger);
            Add(Act.Light, Place.Playing, "Headlamp", K(Key.F), GamepadButton.DpadUp);
            Add(Act.Drone, Place.Playing, "Drone", K(Key.Q), GamepadButton.DpadLeft);
            Add(Act.Photos, Place.Playing, "Photos, held", K(Key.Tab), GamepadButton.Select);
            Add(Act.NextTool, Place.Playing, "Next tool", new Press(Press.WheelDown), GamepadButton.RightShoulder);
            Add(Act.LastTool, Place.Playing, "Tool before", new Press(Press.WheelUp), GamepadButton.LeftShoulder);
            Add(Act.Build, Place.Playing, "Build, at home", K(Key.B), GamepadButton.DpadRight);
            Add(Act.Eat, Place.Playing, "Eat or drink, or throw it", K(Key.V), GamepadButton.RightStick);
            Add(Act.NextSnack, Place.Playing, "Next snack", K(Key.X), null);
            Add(Act.Crew, Place.Playing, "Your crew", K(Key.O), null);
            Add(Act.Yes, Place.Playing, "Say yes to a crew", K(Key.Y), null);
            Add(Act.No, Place.Playing, "Say no to a crew", K(Key.N), null);
            Add(Act.Map, Place.Playing, "Map", K(Key.M), null);
            Add(Act.Ping, Place.Playing, "Point out a house to your crew", new Press(Press.MiddleButton), null);
            Add(Act.Wheel, Place.Playing, "Say something, held", K(Key.T), GamepadButton.DpadUp); // a tap's the headlamp

            Add(Act.FloorUp, Place.Building, "Up a floor", K(Key.E), GamepadButton.RightShoulder);
            Add(Act.FloorDown, Place.Building, "Down a floor", K(Key.Q), GamepadButton.LeftShoulder);
            Add(Act.Turn, Place.Building, "Turn it", K(Key.R), GamepadButton.West);
            Add(Act.Move, Place.Building, "Move something", K(Key.M), null);
            Add(Act.Remove, Place.Building, "Remove", K(Key.X), GamepadButton.Select);
            Add(Act.WallHeight, Place.Building, "Walls up or down", K(Key.H), GamepadButton.North);
            Add(Act.Undo, Place.Building, "Undo", default, GamepadButton.LeftStick, fixedAs: "Ctrl+Z");
            Add(Act.Redo, Place.Building, "Redo", default, GamepadButton.RightStick, fixedAs: "Ctrl+Y");

            Add(Act.Play, Place.Tapes, "Play or stop", K(Key.Space), GamepadButton.West);
            Add(Act.SkipBack, Place.Tapes, "Back a bit", K(Key.LeftArrow), GamepadButton.DpadLeft);
            Add(Act.SkipAhead, Place.Tapes, "On a bit", K(Key.RightArrow), GamepadButton.DpadRight);
            Add(Act.NextSighting, Place.Tapes, "Next time they're seen", K(Key.N), GamepadButton.North);
            Add(Act.Fast, Place.Tapes, "Fast, held", K(Key.LeftShift), GamepadButton.RightTrigger);
            Add(Act.Slow, Place.Tapes, "Slow, held", K(Key.LeftCtrl), GamepadButton.LeftTrigger);
            Add(Act.GoodPart, Place.Tapes, "On to the good part", K(Key.G), GamepadButton.DpadUp);
            Add(Act.Record, Place.Tapes, "Record a video", K(Key.C), GamepadButton.Select);

            foreach (var row in Table)
            {
                (row.First, row.Second, row.Pad) = (row.UsualFirst, row.UsualSecond, row.UsualPad);
                if (Settings.Get("key." + row.Act) is not string kept) continue;
                string[] parts = kept.Split(';');
                if (parts.Length != 3) continue;
                if (row.Fixed == null) (row.First, row.Second) = (Press.Read(parts[0]), Press.Read(parts[1]));
                if (row.Stick == null) row.Pad = Enum.TryParse(parts[2], out GamepadButton button) ? button : (GamepadButton?)null;
            }
        }

        /// <summary>By name, not position: the rows aren't in the enum's order (Issue 40). It's asked dozens of times a frame, so it's a plain loop.</summary>
        static Row Of(Act act)
        {
            var rows = Rows;
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].Act == act) return rows[i];
            throw new InvalidOperationException("Nothing's set for " + act);
        }

        /// <summary>Changes a key and keeps it. The usual ones aren't written down, so they follow us if we change them.</summary>
        public static void Change(Row row, Press first, Press second, GamepadButton? pad)
        {
            (row.First, row.Second, row.Pad) = (first, second, pad);
            Settings.Set("key." + row.Act, row.IsUsual ? null : $"{first.Write()};{second.Write()};{(pad is { } button ? button.ToString() : "None")}");
        }

        public static void AllUsual()
        {
            foreach (var row in Rows)
                if (!row.IsUsual) Change(row, row.UsualFirst, row.UsualSecond, row.UsualPad);
        }

        /// <summary>The other things in the same place that are on one of the same keys or the same button.</summary>
        public static IEnumerable<Row> Clashes(Row row) => Rows.Where(other => other != row && !other.Hidden
            && (other.Place == row.Place || other.Place == Place.Anywhere || row.Place == Place.Anywhere)
            && (Same(row.First, other) || Same(row.Second, other) || row.Pad != null && row.Pad == other.Pad && !CanShare(row.Act, other.Act)));

        /// <summary>The headlamp and the wheel can be on one button of a controller: a tap's the headlamp, and holding it is the wheel.</summary>
        static bool CanShare(Act one, Act other) => one == Act.Light && other == Act.Wheel || one == Act.Wheel && other == Act.Light;
        static readonly TapOrHold LightOrWheel = new TapOrHold();

        public static bool WheelSharesButton => Of(Act.Wheel).Pad is { } button && button == Of(Act.Light).Pad;

        static bool Same(Press press, Row other) => !press.IsNone && (press.Equals(other.First) || press.Equals(other.Second));

        /// <summary>What a controller's button is for when it's pointing at things, which no key can take over. Null if it's free.</summary>
        public static string Taken(Row row) => row.Pad == null || row.Place != Place.Building && row.Place != Place.Tapes ? null
            : row.Pad == GamepadButton.South ? "choosing"
            : row.Place == Place.Tapes ? (row.Pad == GamepadButton.LeftShoulder || row.Pad == GamepadButton.RightShoulder ? "changing camera" : null)
            : row.Pad == GamepadButton.East ? "letting go"
            : row.Pad == GamepadButton.LeftTrigger || row.Pad == GamepadButton.RightTrigger ? "closer and further"
            : row.Pad == GamepadButton.DpadUp || row.Pad == GamepadButton.DpadDown || row.Pad == GamepadButton.DpadLeft || row.Pad == GamepadButton.DpadRight ? "turning the view" : null;

        // Asking

        static bool Ctrl => Keyboard.current != null && (Keyboard.current.leftCtrlKey.isPressed || Keyboard.current.rightCtrlKey.isPressed);

        /// <summary>It went down this frame.</summary>
        public static bool Down(Act act)
        {
            var row = Of(act);
            if (act == Act.Undo || act == Act.Redo)
                return Ctrl && Keyboard.current[act == Act.Undo ? Key.Z : Key.Y].wasPressedThisFrame || PadDown(row.Pad);
            bool pad = (act == Act.Light || act == Act.Wheel) && WheelSharesButton ? act == Act.Light ? LightOrWheel.Tapped : LightOrWheel.HoldBegan : PadDown(row.Pad);
            return row.First.Down || row.Second.Down || pad;
        }

        public static bool Held(Act act)
        {
            var row = Of(act);
            return row.First.Held || row.Second.Held || (act == Act.Wheel && WheelSharesButton ? LightOrWheel.Holding : PadHeld(row.Pad));
        }

        public static bool PadDown(GamepadButton? button) => button is { } b && Gamepad.current != null && Gamepad.current[b].wasPressedThisFrame;
        public static bool PadHeld(GamepadButton? button) => button is { } b && Gamepad.current != null && Gamepad.current[b].isPressed;
        public static bool PadUp(GamepadButton? button) => button is { } b && Gamepad.current != null && Gamepad.current[b].wasReleasedThisFrame;

        /// <summary>A stick, with the slack in the middle taken out.</summary>
        public static Vector2 Stick(bool right)
        {
            if (Gamepad.current == null) return Vector2.zero;
            var tilt = (right ? Gamepad.current.rightStick : Gamepad.current.leftStick).ReadValue();
            float far = tilt.magnitude;
            return far < DeadZone ? Vector2.zero : tilt / far * Mathf.InverseLerp(DeadZone, 1, far);
        }

        /// <summary>Which way to go: x is right, y is forward, each from -1 to 1.</summary>
        public static Vector2 Move
        {
            get
            {
                var way = MoveKeys + Stick(false);
                return new Vector2(Mathf.Clamp(way.x, -1, 1), Mathf.Clamp(way.y, -1, 1));
            }
        }

        /// <summary>The same, from the keys alone.</summary>
        public static Vector2 MoveKeys
        {
            get
            {
                return new Vector2((Of(Act.Right).First.Held || Of(Act.Right).Second.Held ? 1 : 0) - (Of(Act.Left).First.Held || Of(Act.Left).Second.Held ? 1 : 0),
                    (Of(Act.Forward).First.Held || Of(Act.Forward).Second.Held ? 1 : 0) - (Of(Act.Back).First.Held || Of(Act.Back).Second.Held ? 1 : 0));
            }
        }

        /// <summary>How far to turn this frame, in degrees: x is to the right, y is up.</summary>
        public static Vector2 Look
        {
            get
            {
                var turn = Vector2.zero;
                if (TalkWheel.IsUp) return turn;
                if (Mouse.current != null) turn += Mouse.current.delta.ReadValue() * (0.09f * Settings.MouseSpeed);
                var stick = Stick(true);
                // Slow near the middle, for aiming, and quick at the edge, for turning around.
                turn += stick * (stick.magnitude * 200 * Settings.StickSpeed * Time.unscaledDeltaTime) * new Vector2(1, 0.7f);
                return Settings.FlipsLook ? new Vector2(turn.x, -turn.y) : turn;
            }
        }

        // The pointer, off the street

        /// <summary>Where the pointer is, in pixels from the bottom left: the mouse's, or the controller's own.</summary>
        public static Vector2 Pointer => OnPad ? _pointer : Mouse.current != null ? Mouse.current.position.ReadValue() : new Vector2(-1, -1);

        static bool Pointing => Cursor.lockState != CursorLockMode.Locked;
        static bool OverKeyboard => PadPointer.KeyboardUp && PadPointer.KeyboardArea.Contains(Gui.Pointer);

        /// <summary>Chose whatever the pointer is on.</summary>
        public static bool Click => !OverKeyboard && (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame || OnPad && Pointing && PadDown(GamepadButton.South));
        public static bool ClickHeld => Mouse.current != null && Mouse.current.leftButton.isPressed || OnPad && Pointing && PadHeld(GamepadButton.South);
        public static bool ClickUp => Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame || OnPad && Pointing && PadUp(GamepadButton.South);

        /// <summary>The other button: letting go of something, or holding the view to turn it.</summary>
        public static bool OtherClick => Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame || OnPad && Pointing && PadDown(GamepadButton.East);

        /// <summary>Esc, or Start on a controller.</summary>
        public static bool Pause => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame || PadDown(GamepadButton.Start);

        /// <summary>One notch of the wheel, up or down, or the right stick held that way. 0 if neither.</summary>
        public static int Scroll
        {
            get
            {
                float wheel = Mouse.current != null ? Mouse.current.scroll.y.ReadValue() : 0;
                if (wheel != 0) return wheel > 0 ? 1 : -1;
                float tilt = OnPad && Pointing ? Stick(true).y : 0;
                if (Mathf.Abs(tilt) < 0.5f || Time.unscaledTime < _scrolled) return 0;
                _scrolled = Time.unscaledTime + 0.11f;
                return tilt > 0 ? 1 : -1;
            }
        }

        // What to call them

        public static string PadName(GamepadButton button)
        {
            if (Gamepad.current != null)
            {
                var control = Gamepad.current[button];
                string shown = string.IsNullOrEmpty(control.shortDisplayName) ? control.displayName : control.shortDisplayName;
                if (!string.IsNullOrEmpty(shown) && button != GamepadButton.LeftStick && button != GamepadButton.RightStick) return shown;
            }
            return button switch
            {
                GamepadButton.South => "A", GamepadButton.East => "B", GamepadButton.West => "X", GamepadButton.North => "Y",
                GamepadButton.LeftShoulder => "LB", GamepadButton.RightShoulder => "RB", GamepadButton.LeftTrigger => "LT", GamepadButton.RightTrigger => "RT",
                GamepadButton.LeftStick => "Left stick click", GamepadButton.RightStick => "Right stick click",
                GamepadButton.DpadUp => "D-pad up", GamepadButton.DpadDown => "D-pad down", GamepadButton.DpadLeft => "D-pad left", GamepadButton.DpadRight => "D-pad right",
                GamepadButton.Start => "Start", GamepadButton.Select => "Select", _ => button.ToString(),
            };
        }

        public static string PadName(Row row) => row.Stick ?? (row.Pad is { } button ? PadName(button) : "");
        public static string KeyName(Row row) => row.Fixed ?? (row.First.IsNone ? row.Second.Name : row.First.Name);

        /// <summary>What to press for it, on whatever's in the player's hands.</summary>
        public static string Name(Act act) => OnPad ? PadName(Of(act)) : KeyName(Of(act));

        /// <summary>The four that move you, as one name.</summary>
        public static string MoveName
        {
            get
            {
                if (OnPad) return "Left stick";
                string all = string.Concat(new[] { Act.Forward, Act.Left, Act.Back, Act.Right }.Select(Name));
                return all.Length == 4 ? all : "Your keys";
            }
        }

        public static string PauseName => OnPad ? PadName(GamepadButton.Start) : "Esc";
        public static string ClickName => OnPad ? PadName(GamepadButton.South) : "Click";

        // Changing them

        /// <summary>Any key or mouse button that went down this frame, for whoever's choosing a new one. Esc isn't one: it's how to back out.</summary>
        public static bool AnyKeyDown(out Press press)
        {
            press = default;
            var keys = Keyboard.current;
            if (keys != null)
                foreach (var key in keys.allKeys)
                    if (key.wasPressedThisFrame && key.keyCode != Key.Escape && key.keyCode != Key.None)
                    {
                        press = new Press(key.keyCode);
                        return true;
                    }
            for (int mouse = Press.LeftButton; mouse <= Press.WheelDown; mouse++)
                if (new Press(mouse).Down)
                {
                    press = new Press(mouse);
                    return true;
                }
            return false;
        }

        static readonly GamepadButton[] Buttons =
        {
            GamepadButton.South, GamepadButton.East, GamepadButton.West, GamepadButton.North, GamepadButton.LeftShoulder, GamepadButton.RightShoulder,
            GamepadButton.LeftTrigger, GamepadButton.RightTrigger, GamepadButton.LeftStick, GamepadButton.RightStick, GamepadButton.Select,
            GamepadButton.DpadUp, GamepadButton.DpadDown, GamepadButton.DpadLeft, GamepadButton.DpadRight,
        };

        /// <summary>Any button on the controller that went down this frame. Start isn't one: it's how to back out.</summary>
        public static bool AnyButtonDown(out GamepadButton button)
        {
            button = default;
            foreach (var each in Buttons)
                if (PadDown(each))
                {
                    button = each;
                    return true;
                }
            return false;
        }

        // Every frame, before anything asks

        public static void Tick()
        {
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            var pad = Gamepad.current;
            if (_heard != keys)
            {
                if (_heard != null) _heard.onTextInput -= Hear;
                _heard = keys;
                if (keys != null) keys.onTextInput += Hear;
            }

            bool padUsed = pad != null && (Stick(false) != Vector2.zero || Stick(true) != Vector2.zero || PadDown(GamepadButton.Start) || Buttons.Any(b => PadDown(b)));
            bool deskUsed = keys != null && keys.anyKey.wasPressedThisFrame
                || mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 9 || mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame || mouse.scroll.y.ReadValue() != 0);
            Busy = padUsed || pad != null && Buttons.Any(b => PadHeld(b)) || keys != null && keys.anyKey.isPressed
                || mouse != null && (mouse.delta.ReadValue() != Vector2.zero || mouse.leftButton.isPressed || mouse.rightButton.isPressed);
            if (padUsed && !OnPad)
            {
                OnPad = true;
                _pointer = mouse != null ? mouse.position.ReadValue() : new Vector2(Screen.width, Screen.height) / 2;
            }
            else if (deskUsed && !padUsed) OnPad = false;

            var shared = Of(Act.Light).Pad;
            LightOrWheel.Run(PadDown(shared), PadUp(shared) || !PadHeld(shared), TalkWheel.CanOpen, Time.unscaledTime);

            if (OnPad && Pointing)
            {
                // Slow for small things, quick across the screen.
                var tilt = Stick(false);
                _pointer += tilt * (Mathf.Lerp(0.25f, 1.1f, tilt.magnitude) * Screen.height * Time.unscaledDeltaTime);
                _pointer = new Vector2(Mathf.Clamp(_pointer.x, 0, Screen.width - 1), Mathf.Clamp(_pointer.y, 0, Screen.height - 1));
            }

            bool back = keys != null && keys.backspaceKey.isPressed || PadPointer.BackspaceHeld;
            bool backNow = keys != null && keys.backspaceKey.wasPressedThisFrame || PadPointer.BackspaceDown;
            Backspace = backNow || back && Time.unscaledTime > _backspace;
            if (Backspace) _backspace = Time.unscaledTime + (backNow ? BackspaceDelay : BackspaceEvery);
            Enter = keys != null && (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame) || PadPointer.EnterDown;
            Pasted = Ctrl && keys.vKey.wasPressedThisFrame ? new string((GUIUtility.systemCopyBuffer ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim() : null;
        }

        static void Hear(char c) => _typed?.Invoke(c);

        /// <summary>A letter from the keyboard drawn on screen.</summary>
        public static void Say(char c) => _typed?.Invoke(c);
    }
}
