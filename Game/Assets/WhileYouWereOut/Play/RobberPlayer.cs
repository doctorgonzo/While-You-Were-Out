using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    public struct RobberInput
    {
        public MoveInput Move;
        public Vector2 Turn; // degrees this frame: x is yaw, y is pitch
        public bool Use, UseHeld, CrackHeld, Swing, Drop, Light;
    }

    public interface IRobberControls
    {
        RobberInput Read();
    }

    public sealed class KeyboardAndMouse : IRobberControls
    {
        const float Sensitivity = 0.09f;

        public RobberInput Read()
        {
            var input = new RobberInput();
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            if (keys == null || mouse == null || Cursor.lockState != CursorLockMode.Locked) return input;
            float Axis(UnityEngine.InputSystem.Controls.KeyControl minus, UnityEngine.InputSystem.Controls.KeyControl plus) =>
                (plus.isPressed ? 1 : 0) - (minus.isPressed ? 1 : 0);

            input.Move.Direction = new Vector2(Axis(keys.aKey, keys.dKey), Axis(keys.sKey, keys.wKey));
            input.Move.Sprint = keys.leftShiftKey.isPressed;
            input.Move.Crouch = keys.leftCtrlKey.isPressed || keys.cKey.isPressed;
            input.Move.Jump = keys.spaceKey.wasPressedThisFrame;
            input.Turn = new Vector2(mouse.delta.x.ReadValue(), -mouse.delta.y.ReadValue()) * Sensitivity;
            input.Use = keys.eKey.wasPressedThisFrame;
            input.UseHeld = keys.eKey.isPressed;
            input.CrackHeld = keys.rKey.isPressed;
            input.Swing = mouse.leftButton.wasPressedThisFrame;
            input.Drop = keys.gKey.wasPressedThisFrame;
            input.Light = keys.fKey.wasPressedThisFrame;
            return input;
        }
    }

    /// <summary>The first-person burglar. Asks the rules for everything it does, and reports where it is.</summary>
    public sealed class RobberPlayer : MonoBehaviour
    {
        const float UseDistance = 2.5f, SwingTime = 0.4f, ClimbTime = 0.8f, DropDistance = 1.9f;

        public IRobberControls Controls = new KeyboardAndMouse();

        BreakIn _breakIn;
        RobberMotor _motor;
        Light _light;
        Transform _hands, _rightHand, _leftHand, _carryHands, _crowbar;
        float _swingLeft, _holdTime, _crackTime, _climb = -1, _strideLeft, _eye = BreakIn.EyeHeight;
        Vector3 _climbFrom, _climbTo;
        AudioSource _wheel, _night, _indoors;

        public Camera Eyes { get; private set; }
        public float Yaw { get; private set; }
        public float Pitch { get; private set; }
        public RobberMotor Motor => _motor;

        /// <summary>Crickets only sing at night.</summary>
        public bool Dark = true;

        /// <summary>What pressing E would do right now, or null.</summary>
        public string Prompt { get; private set; }

        /// <summary>What holding R would do right now, or null.</summary>
        public string OtherPrompt { get; private set; }
        public float HoldProgress { get; private set; }

        public static RobberPlayer Create(BreakIn breakIn)
        {
            var motor = RobberMotor.Create(breakIn.House.Start.ToUnity());
            var player = motor.gameObject.AddComponent<RobberPlayer>();
            player._breakIn = breakIn;
            player._motor = motor;
            player.BuildView();
            return player;
        }

        void BuildView()
        {
            Eyes = new GameObject("Eyes").AddComponent<Camera>();
            Eyes.transform.SetParent(transform, false);
            Eyes.fieldOfView = 70;
            Eyes.nearClipPlane = 0.04f;
            Eyes.farClipPlane = 70;
            Eyes.backgroundColor = new Color(0.02f, 0.03f, 0.06f);
            Eyes.clearFlags = CameraClearFlags.SolidColor;
            Eyes.gameObject.AddComponent<AudioListener>();
            _wheel = Sounds.Loop("vault_wheel", Eyes.transform, Vector3.forward);
            _night = Sounds.FlatLoop("night_outside", transform);
            _indoors = Sounds.FlatLoop("house_inside", transform);

            _light = new GameObject("Flashlight").AddComponent<Light>();
            _light.transform.SetParent(Eyes.transform, false);
            _light.transform.localPosition = new Vector3(0, 0.1f, 0.05f); // the headlamp
            RobberBody.Flashlight(_light);
            _light.enabled = false;

            _hands = new GameObject("Hands").transform;
            _hands.SetParent(Eyes.transform, false);
            _hands.gameObject.SetActive(!_breakIn.Proving); // the owner goes in with no tools
            _rightHand = Hand("hand_right", _hands);
            _leftHand = Hand("hand_left", _hands);
            _crowbar = RobberBody.AddCrowbar(_rightHand, Vector3.zero, Quaternion.identity).transform;
            _carryHands = Hand("hands_carry", transform);
            AnimateHands(0);
            foreach (var part in GetComponentsInChildren<Renderer>()) part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Transform Hand(string name, Transform parent)
        {
            var hand = new GameObject(name).transform;
            hand.SetParent(parent, false);
            var model = ModelSet.Current.Find(name);
            if (model) Instantiate(model, hand).transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (var part in hand.GetComponentsInChildren<Transform>()) part.gameObject.layer = Layers.Robber;
            return hand;
        }

        void Update()
        {
            if (_breakIn == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            bool inside = _breakIn.House.IsInside(transform.position.ToRules());
            Sounds.Fade(_night, "night_outside", !inside && Dark, dt);
            Sounds.Fade(_indoors, "house_inside", inside, dt);
            if (_breakIn.Over)
            {
                _wheel.Stop();
                return;
            }
            var input = Controls.Read();
            Yaw = Mathf.Repeat(Yaw + input.Turn.x, 360);
            Pitch = Mathf.Clamp(Pitch + input.Turn.y, -85, 85);
            if (input.Light) _light.enabled = !_light.enabled;

            if (_climb >= 0) Climb(dt);
            else
            {
                _motor.IsBurdened = _breakIn.HasBothHandsFull;
                _motor.Step(input.Move, Yaw, dt);
                Footsteps(dt);
            }

            float eye = _motor.Crouched || _climb >= 0 ? 0.95f : BreakIn.EyeHeight;
            float room = _climb >= 0 ? eye : _motor.EyeRoom;
            _eye = room < _eye ? Mathf.MoveTowards(_eye, room, 9 * dt) : Mathf.MoveTowards(_eye, Mathf.Min(eye, room), 5 * dt);
            Eyes.transform.SetLocalPositionAndRotation(Vector3.up * _eye, Quaternion.Euler(Pitch, 0, 0));
            transform.rotation = Quaternion.Euler(0, Yaw, 0);

            var flags = RobberFlags.None;
            if (_motor.Crouched || _climb >= 0) flags |= RobberFlags.Crouched;
            if (!_motor.Grounded || _climb >= 0) flags |= RobberFlags.Airborne;
            if (_light.enabled) flags |= RobberFlags.Light;
            if (_swingLeft > 0) flags |= RobberFlags.Swinging;
            _breakIn.MoveRobber(transform.position.ToRules(), Yaw, Pitch, flags, dt);

            if (_climb < 0 && !_breakIn.Over) Act(input, dt);
            else Prompt = OtherPrompt = null;
            AnimateHands(dt);
        }

        Usable LookingAt(out RaycastHit hit)
        {
            if (!Physics.Raycast(Eyes.transform.position, Eyes.transform.forward, out hit, UseDistance, Layers.UseMask, QueryTriggerInteraction.Collide))
                return null;
            return hit.collider.GetComponentInParent<Usable>();
        }

        void Act(RobberInput input, float dt)
        {
            var target = LookingAt(out _);
            Prompt = OtherPrompt = null;
            float hold = 0;
            int safe = -1;
            bool turning = false;
            System.Action use = null;

            if (target && target.Entity == Usable.Van && _breakIn.NearVan && !_breakIn.Proving)
            {
                if (_breakIn.Held >= 0)
                {
                    Prompt = $"Load the {_breakIn.House.Loot[_breakIn.Held].Name}";
                    use = () => { if (_breakIn.TryLoadVan()) Sounds.Play("thud", transform.position); };
                }
                else
                {
                    Prompt = _breakIn.KnownValue > 0 ? $"Drive off with ${_breakIn.KnownValue:n0}" : "Drive off with nothing";
                    if (_breakIn.LockedSafes.Any()) Prompt += " and whatever's in the safe";
                    hold = 0.6f;
                    use = () => _breakIn.TryDriveOff();
                }
            }
            else if (target && target.Entity > 0)
            {
                var info = _breakIn.Entities[target.Entity];
                if (info.Kind == EntityKind.Loot && _breakIn.CanCrack(info.Index))
                {
                    safe = info.Index;
                    OtherPrompt = "Hold to crack it open";
                }
                switch (info.Kind)
                {
                    case EntityKind.Loot when _breakIn.House.Loot[info.Index].IsSafe && !_breakIn.Proving && _breakIn.IsCracked(info.Index) && _breakIn.Contents(info.Index).Any():
                        int inside = _breakIn.Contents(info.Index).First();
                        if (!_breakIn.CanTake(inside)) break;
                        Prompt = $"Take the {_breakIn.House.Loot[inside].Name} from the safe  ${_breakIn.House.Loot[inside].Value:n0}";
                        use = () => { if (_breakIn.TryTake(inside)) Sounds.Play("take", transform.position); };
                        break;
                    case EntityKind.Door:
                        Prompt = _breakIn.StateOf(EntityKind.Door, info.Index) == 1 ? "Close" : "Open";
                        use = () =>
                        {
                            bool wasOpen = _breakIn.StateOf(EntityKind.Door, info.Index) == 1;
                            if (_breakIn.TryUseDoor(info.Index)) Sounds.Play(wasOpen ? "door_close" : "door_open", target.transform.position);
                        };
                        break;
                    case EntityKind.Loot when _breakIn.Proving:
                        if (_breakIn.HasChecked(info.Index)) break;
                        Prompt = $"Touch the {_breakIn.House.Loot[info.Index].Name}";
                        use = () => { if (_breakIn.TryCheck(info.Index)) Sounds.Play("take", transform.position); };
                        break;
                    case EntityKind.Loot when _breakIn.CanTake(info.Index):
                        var loot = _breakIn.House.Loot[info.Index];
                        Prompt = $"{(loot.HoldSeconds > 0 ? "Hold to take" : "Take")} the {loot.Name}" + (loot.InVault && loot.Value == 0 ? "" : $"  ${loot.Value:n0}");
                        hold = loot.HoldSeconds;
                        turning = loot.InVault;
                        use = () =>
                        {
                            if (!_breakIn.TryTake(info.Index)) return;
                            if (loot.InVault) Sounds.Play("vault_open", target.transform.position);
                            Sounds.PlayFlat("take", loot.InVault ? HouseView.CashTime - 0.1f : 0);
                        };
                        break;
                    case EntityKind.Loot:
                        Prompt = "Hands full";
                        break;
                    case EntityKind.Window when _breakIn.CanClimb(info.Index):
                        Prompt = "Climb through";
                        use = () => { if (_breakIn.TryClimb(info.Index)) StartClimb(_breakIn.Windows[info.Index]); };
                        break;
                }
            }

            bool cracking = safe >= 0 && input.CrackHeld && !input.UseHeld;
            turning = turning && input.UseHeld || cracking;
            if (turning && !_wheel.isPlaying) _wheel.Play();
            else if (!turning && _wheel.isPlaying) _wheel.Stop();

            if (hold > 0 && input.UseHeld && use != null)
            {
                _holdTime += dt;
                HoldProgress = Mathf.Clamp01(_holdTime / hold);
                if (_holdTime >= hold)
                {
                    _holdTime = 0;
                    use();
                }
            }
            else
            {
                _holdTime = 0;
                HoldProgress = 0;
                if (hold <= 0 && input.Use) use?.Invoke();
            }

            _crackTime = cracking ? _crackTime + dt : 0;
            if (cracking)
            {
                HoldProgress = Mathf.Clamp01(_crackTime / BreakIn.CrackTime);
                if (_crackTime >= BreakIn.CrackTime && _breakIn.TryCrack(safe)) Sounds.Play("vault_open", target.transform.position);
            }

            if (input.Drop && _breakIn.Held >= 0) Drop();

            if (input.Swing && _swingLeft <= 0 && _breakIn.CanSwing)
            {
                _swingLeft = SwingTime;
                Sounds.Play("swing", transform.position);
            }
            else if (_swingLeft > 0)
            {
                bool before = _swingLeft > SwingTime * 0.6f;
                _swingLeft -= dt;
                if (before && _swingLeft <= SwingTime * 0.6f) Hit();
            }
        }

        void Hit()
        {
            var target = LookingAt(out var hit);
            if (target && target.Entity > 0)
            {
                var info = _breakIn.Entities[target.Entity];
                if (info.Kind == EntityKind.Window && _breakIn.TrySmashWindow(info.Index) ||
                    info.Kind == EntityKind.Camera && _breakIn.TrySmashCamera(info.Index))
                {
                    Sounds.Play(info.Kind == EntityKind.Window ? "smash_glass" : "smash_camera", hit.point);
                    return;
                }
            }
            if (hit.collider) Sounds.Play("clank", hit.point);
        }

        /// <summary>Drops what's in hand where the robber is looking, or as near as it will go.</summary>
        void Drop()
        {
            var forward = Quaternion.Euler(0, Yaw, 0) * Vector3.forward;
            float distance = DropDistance;
            if (Physics.Raycast(Eyes.transform.position, Eyes.transform.forward, out var seen, 6, Layers.SightMask))
                distance = Mathf.Min(distance, Vector3.ProjectOnPlane(seen.point - transform.position, Vector3.up).magnitude);
            var chest = transform.position + Vector3.up;
            if (Physics.SphereCast(chest, 0.2f, forward, out var wall, distance, Layers.SightMask))
                distance = Mathf.Min(distance, wall.distance);
            distance = Mathf.Max(distance, 0.1f);
            var landing = transform.position + forward * distance;
            if (Physics.Raycast(landing + Vector3.up * 1.2f, Vector3.down, out var ground, 6, Layers.SightMask)) landing = ground.point;
            if (_breakIn.TryDrop(landing.ToRules(), Yaw)) Sounds.Play("thud", landing);
        }

        /// <summary>Stands them somewhere else, whatever they were doing.</summary>
        public void PutBack(Vector3 at)
        {
            _climb = -1;
            _holdTime = _crackTime = 0;
            _motor.Teleport(at + Vector3.up * 0.02f);
        }

        void StartClimb(Edge window)
        {
            var center = window.Center.ToUnity();
            var normal = window.Normal.ToUnity();
            float side = Mathf.Sign(Vector3.Dot(transform.position - center, normal));
            _climbFrom = transform.position;
            _climbTo = center - normal * side * 0.65f;
            _climb = 0;
            Sounds.Play("window_climb", transform.position);
        }

        void Climb(float dt)
        {
            _climb += dt / ClimbTime;
            float t = Mathf.Clamp01(_climb);
            var at = Vector3.Lerp(_climbFrom, _climbTo, t);
            at.y = Mathf.Lerp(_climbFrom.y, _climbTo.y, t) + Mathf.Sin(t * Mathf.PI) * 0.98f;
            _motor.Teleport(at);
            if (_climb >= 1) _climb = -1;
        }

        void Footsteps(float dt)
        {
            if (_motor.Landed) Sounds.Play("land", transform.position);
            if (!_motor.Grounded || _motor.Speed < 0.5f) return;
            _strideLeft -= _motor.Speed * dt;
            if (_strideLeft > 0) return;
            _strideLeft = 1.5f;
            Sounds.Play(Underfoot(transform.position), transform.position, _motor.Crouched ? 0.3f : 1);
        }

        internal static string Underfoot(Vector3 at)
        {
            if (!Physics.Raycast(at + Vector3.up * 0.4f, Vector3.down, out var ground, 0.8f, 1 << Layers.Solid)) return "step_wood";
            string name = ground.collider.name;
            return name.StartsWith("Lawn") ? "step_grass" : name == "Path" || name == "Street" || name == "Sidewalk" ? "step_path" : "step_wood";
        }

        void AnimateHands(float dt)
        {
            bool big = _breakIn.HasBothHandsFull;
            float swing = _swingLeft > 0 ? Mathf.Sin((1 - _swingLeft / SwingTime) * Mathf.PI) : 0;
            var down = new Vector3(0, big ? -0.95f : 0, 0);
            _hands.localPosition = Vector3.MoveTowards(_hands.localPosition, down, 3.5f * dt);
            _rightHand.localRotation = Quaternion.Euler(-10 + swing * 18, -swing * 25, 0);
            // Leaned away from the fist, or it stands up in the middle of the view. Most of a swing is in the wrist.
            _crowbar.localRotation = Quaternion.Euler(38 + swing * 55, -12, 0);
            _rightHand.localPosition = new Vector3(0.24f - swing * 0.12f, -0.26f + swing * 0.12f, 0.42f + swing * 0.15f);

            if (_carryHands.gameObject.activeSelf != big) _carryHands.gameObject.SetActive(big);
            if (_breakIn.Held < 0)
            {
                _leftHand.SetLocalPositionAndRotation(new Vector3(-0.24f, -0.28f, 0.42f), Quaternion.Euler(-10, 0, 0));
                return;
            }
            // Hold on to the thing where it really is: by the sides if it's big, and by the top if not.
            var thing = _breakIn.States[_breakIn.Id(EntityKind.Loot, _breakIn.Held)].Position.ToUnity();
            float tall = _breakIn.House.Loot[_breakIn.Held].Box.Y;
            if (big) _carryHands.position = thing + Vector3.up * tall * 0.5f;
            else _leftHand.SetPositionAndRotation(thing + Vector3.up * tall, transform.rotation);
        }
    }
}
