using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    public struct RobberInput
    {
        public MoveInput Move;
        public Vector2 Turn; // degrees this frame: x is yaw, y is pitch
        public bool Use, UseHeld, Swing, Drop, Light;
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
        Transform _hands, _rightHand, _leftHand;
        float _swingLeft, _holdTime, _climb = -1, _strideLeft, _eye = BreakIn.EyeHeight;
        Vector3 _climbFrom, _climbTo;

        public Camera Eyes { get; private set; }
        public float Yaw { get; private set; }
        public float Pitch { get; private set; }
        public RobberMotor Motor => _motor;

        /// <summary>What pressing E would do right now, or null.</summary>
        public string Prompt { get; private set; }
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

            _light = new GameObject("Flashlight").AddComponent<Light>();
            _light.transform.SetParent(Eyes.transform, false);
            _light.transform.localPosition = new Vector3(-0.15f, -0.2f, 0.1f);
            RobberBody.Flashlight(_light);
            _light.enabled = false;

            var glove = new Color(0.12f, 0.12f, 0.14f);
            var sleeve = new Color(0.6f, 0.6f, 0.58f);
            _hands = new GameObject("Hands").transform;
            _hands.SetParent(Eyes.transform, false);
            Transform Hand(float x)
            {
                var hand = new GameObject("Hand").transform;
                hand.SetParent(_hands, false);
                hand.localPosition = new Vector3(x, -0.26f, 0.42f);
                Look.Box("Glove", hand, Vector3.zero, new Vector3(0.08f, 0.07f, 0.11f), glove, Layers.Robber, collides: false);
                Look.Box("Sleeve", hand, new Vector3(0, -0.015f, -0.19f), new Vector3(0.085f, 0.085f, 0.28f), sleeve, Layers.Robber, collides: false);
                return hand;
            }
            _rightHand = Hand(0.24f);
            _leftHand = Hand(-0.24f);
            var crowbar = new Color(0.5f, 0.12f, 0.1f);
            Look.Box("Crowbar", _rightHand, new Vector3(0, 0.2f, 0.03f), new Vector3(0.025f, 0.5f, 0.025f), crowbar, Layers.Robber, collides: false);
            Look.Box("Hook", _rightHand, new Vector3(0, 0.44f, 0.065f), new Vector3(0.025f, 0.025f, 0.09f), crowbar, Layers.Robber, collides: false);
        }

        void Update()
        {
            if (_breakIn == null || _breakIn.Over) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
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
            _eye = Mathf.MoveTowards(_eye, eye, 5 * dt);
            Eyes.transform.SetLocalPositionAndRotation(Vector3.up * _eye, Quaternion.Euler(Pitch, 0, 0));
            transform.rotation = Quaternion.Euler(0, Yaw, 0);

            var flags = RobberFlags.None;
            if (_motor.Crouched || _climb >= 0) flags |= RobberFlags.Crouched;
            if (!_motor.Grounded || _climb >= 0) flags |= RobberFlags.Airborne;
            if (_light.enabled) flags |= RobberFlags.Light;
            if (_swingLeft > 0) flags |= RobberFlags.Swinging;
            _breakIn.MoveRobber(transform.position.ToRules(), Yaw, Pitch, flags, dt);

            if (_climb < 0 && !_breakIn.Over) Act(input, dt);
            else Prompt = null;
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
            Prompt = null;
            float hold = 0;
            System.Action use = null;

            if (target && target.Entity == Usable.Van && _breakIn.NearVan)
            {
                if (_breakIn.Held >= 0)
                {
                    Prompt = $"Load the {_breakIn.House.Loot[_breakIn.Held].Name}";
                    use = () => { if (_breakIn.TryLoadVan()) Sounds.Play("thud", transform.position); };
                }
                else
                {
                    Prompt = _breakIn.StolenValue > 0 ? $"Drive off with ${_breakIn.StolenValue:n0}" : "Drive off with nothing";
                    hold = 0.6f;
                    use = () => _breakIn.TryDriveOff();
                }
            }
            else if (target && target.Entity > 0)
            {
                var info = _breakIn.Entities[target.Entity];
                switch (info.Kind)
                {
                    case EntityKind.Door:
                        Prompt = _breakIn.StateOf(EntityKind.Door, info.Index) == 1 ? "Close" : "Open";
                        use = () => { if (_breakIn.TryUseDoor(info.Index)) Sounds.Play("door", target.transform.position); };
                        break;
                    case EntityKind.Loot when _breakIn.CanTake(info.Index):
                        var loot = _breakIn.House.Loot[info.Index];
                        Prompt = $"{(loot.HoldSeconds > 0 ? "Hold to take" : "Take")} the {loot.Name}  ${loot.Value:n0}";
                        hold = loot.HoldSeconds;
                        use = () => { if (_breakIn.TryTake(info.Index)) Sounds.Play("take", transform.position); };
                        break;
                    case EntityKind.Loot:
                        Prompt = "Hands full";
                        break;
                    case EntityKind.Window when _breakIn.CanClimb(info.Index):
                        Prompt = "Climb through";
                        use = () => StartClimb(_breakIn.Windows[info.Index]);
                        break;
                }
            }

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
                    Sounds.Play("smash", hit.point);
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

        void StartClimb(Edge window)
        {
            var center = window.Center.ToUnity();
            var normal = window.Normal.ToUnity();
            float side = Mathf.Sign(Vector3.Dot(transform.position - center, normal));
            _climbFrom = transform.position;
            _climbTo = center - normal * side * 0.65f;
            _climb = 0;
            Sounds.Play("step", transform.position);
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
            Sounds.Play("step", transform.position, _motor.Crouched ? 0.15f : 0.5f);
        }

        void AnimateHands(float dt)
        {
            bool big = _breakIn.HasBothHandsFull;
            float swing = _swingLeft > 0 ? Mathf.Sin((1 - _swingLeft / SwingTime) * Mathf.PI) : 0;
            var down = new Vector3(0, big ? -0.5f : 0, 0);
            _hands.localPosition = Vector3.MoveTowards(_hands.localPosition, down, 2 * dt);
            _rightHand.localRotation = Quaternion.Euler(-10 + swing * 75, -swing * 25, 0);
            _rightHand.localPosition = new Vector3(0.24f - swing * 0.12f, -0.26f + swing * 0.12f, 0.42f + swing * 0.15f);
        }
    }
}
