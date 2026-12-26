using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    public struct MoveInput
    {
        public Vector2 Direction; // x is right, y is forward
        public bool Sprint, Crouch, Jump;
    }

    /// <summary>
    /// Moves the robber. Tuned so a running jump clears one tile but never two, which is what makes
    /// floor traps work: see docs/design.md. JumpTests checks it.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class RobberMotor : MonoBehaviour
    {
        public const float StandHeight = 1.8f, CrouchHeight = 1.1f, TuckHeight = 1.28f, Radius = 0.25f;
        const float Walk = 3.2f, Sprint = 6f, Crouch = 1.8f, Burdened = 2.3f, AirSpeed = 2.7f;
        const float Gravity = 25f, JumpHeight = 0.8f;
        const float Acceleration = 28f, AirControl = 5f;

        CharacterController _body;
        Vector3 _planar;
        float _rise;
        bool _jumping;

        public bool Grounded { get; private set; }
        public bool Crouched { get; private set; }
        public bool Landed { get; private set; }
        public float Speed => _planar.magnitude;

        /// <summary>How high the eyes can be without going through whatever's overhead, such as the top of a doorway in mid-jump.</summary>
        public float EyeRoom
        {
            get
            {
                if (Grounded || Flies) return StandHeight;
                // A little ahead, so there's time to duck.
                var from = transform.position + _planar * 0.12f + Vector3.up * 0.6f;
                return Physics.SphereCast(from, 0.22f, Vector3.up, out var hit, 1.4f, 1 << Layers.Solid, QueryTriggerInteraction.Ignore) ? hit.point.y - transform.position.y - 0.12f : StandHeight;
            }
        }

        /// <summary>No gravity, for whoever runs the server. Solid things are still solid.</summary>
        public bool Flies;

        /// <summary>While flying, walls and roofs don't stop you.</summary>
        public bool Ghost;

        /// <summary>Both hands full: slow, and no jumping.</summary>
        public bool IsBurdened;

        /// <summary>Holding something on a cord: where it's fixed, and how far across the floor they can get from there. (0.8.11)</summary>
        public (Vector3 at, float far)? Tether;

        /// <summary>From food: how much faster they run, and go with their hands full. (Issue 26)</summary>
        public float Boost = 1, LoadedBoost = 1;

        /// <summary>Somebody's got hold of you, or you're on the floor, so nobody's in your way and nobody pushes you.</summary>
        public bool IsHeld;

        readonly ElbowRoom _elbows = new ElbowRoom();
        readonly List<Bystander> _around = new List<Bystander>();

        public static RobberMotor Create(Vector3 at)
        {
            var robber = new GameObject("Robber") { layer = Layers.Robber };
            robber.transform.position = at;
            var body = robber.AddComponent<CharacterController>();
            body.radius = Radius;
            body.height = StandHeight;
            body.center = Vector3.up * StandHeight / 2;
            body.skinWidth = 0.02f;
            body.slopeLimit = 45;
            body.minMoveDistance = 0;
            return robber.AddComponent<RobberMotor>();
        }

        void OnEnable() => SwingGate.Walkers.Add(transform);
        void OnDisable() => SwingGate.Walkers.Remove(transform);

        void Awake() => _body = GetComponent<CharacterController>();

        const float FlySpeed = 7, FlyFast = 20, Ceiling = 40;

        public void Step(MoveInput input, float yaw, float dt, float climb = 0)
        {
            if (Flies)
            {
                SetCrouched(false);
                var way = Vector3.ClampMagnitude(Quaternion.Euler(0, yaw, 0) * new Vector3(input.Direction.x, climb, input.Direction.y), 1) * (input.Sprint ? FlyFast : FlySpeed);
                if (transform.position.y > Ceiling) way.y = Mathf.Min(way.y, 0);
                if (Ghost)
                {
                    var to = transform.position + way * dt;
                    Teleport(new Vector3(to.x, Mathf.Max(to.y, 0.05f), to.z));
                }
                else _body.Move(way * dt);
                (Grounded, Landed, _jumping, _rise, _planar) = (false, false, false, 0, Vector3.zero);
                return;
            }
            // Small steps keep the jump the same length at any frame rate.
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt / (1 / 60f)));
            Crowd.Around(transform.position, _around);
            bool landed = false;
            for (int i = 0; i < steps; i++)
            {
                var from = transform.position;
                StepOnce(input, yaw, dt / steps);
                if (_around.Count > 0 && !IsHeld) MindOthers(from, input.Direction != Vector2.zero, dt / steps);
                landed |= Landed;
                input.Jump = false;
            }
            Landed = landed;
        }

        /// <summary>Keeps you out of whoever's standing there. Walls still come first.</summary>
        void MindOthers(Vector3 from, bool walks, float dt)
        {
            var here = transform.position;
            var way = _elbows.Step(from.ToRules(), here.ToRules(), _around, walks, dt).ToUnity() - here;
            way.y = 0;
            if (way.sqrMagnitude < 1e-8f) return;
            // Nobody gets backed into a hole in the floor.
            if (Grounded && !Physics.Raycast(here + way + Vector3.up * 0.4f, Vector3.down, 0.8f, 1 << Layers.Solid | 1 << Layers.Touchable, QueryTriggerInteraction.Ignore)) return;
            _body.Move(way);
        }

        void StepOnce(MoveInput input, float yaw, float dt)
        {
            SetCrouched(input.Crouch);
            float top = IsBurdened ? Burdened * LoadedBoost : Crouched ? Crouch : (input.Sprint ? Sprint : Walk) * Boost;
            var wish = Quaternion.Euler(0, yaw, 0) * new Vector3(input.Direction.x, 0, input.Direction.y);
            wish = Vector3.ClampMagnitude(wish, 1);

            if (Grounded)
            {
                _planar = Vector3.MoveTowards(_planar, wish * top, Acceleration * dt);
                _rise = -4; // enough to stay on the stairs while running down them
                if (input.Jump && !IsBurdened && !Crouched)
                {
                    _rise = Mathf.Sqrt(2 * Gravity * JumpHeight);
                    _jumping = true;
                    Grounded = false;
                    SetCrouched(false);
                }
            }
            if (!Grounded)
            {
                _planar = Vector3.MoveTowards(_planar, wish * Mathf.Min(top, AirSpeed), AirControl * dt);
                _planar = Vector3.ClampMagnitude(_planar, AirSpeed);
            }

            _body.stepOffset = Grounded ? 0.25f : 0.01f;
            float fall = _rise * dt - (Grounded ? 0 : 0.5f * Gravity * dt * dt);
            var hit = _body.Move(_planar * dt + Vector3.up * fall);
            if (!Grounded) _rise -= Gravity * dt;
            if (Tether is { } cord)
            {
                var from = transform.position - cord.at;
                from.y = 0;
                if (from.magnitude > cord.far)
                {
                    var way = from.normalized;
                    hit |= _body.Move(way * (cord.far - from.magnitude));
                    _planar -= way * Mathf.Max(0, Vector3.Dot(_planar, way));
                }
            }
            if ((hit & CollisionFlags.Above) != 0 && _rise > 0) _rise = 0;

            bool was = Grounded;
            Grounded = (hit & CollisionFlags.Below) != 0 && (_rise <= 0 || !_jumping);
            if (Grounded && !HasFooting(out var away))
            {
                // Only the edge of a foot is on something. Slide off rather than hover over the drop.
                Grounded = false;
                _body.Move(away * 1.5f * dt);
            }
            if (was && !Grounded && !_jumping) _rise = 0;
            Landed = Grounded && !was;
            if (Grounded) _jumping = false;
        }

        /// <summary>True if there's ground under the robber's middle, give or take a toe.</summary>
        bool HasFooting(out Vector3 away)
        {
            away = Vector3.zero;
            const float toe = 0.1f;
            int mask = 1 << Layers.Solid | 1 << Layers.Touchable;
            var from = transform.position + Vector3.up * 0.4f;
            bool Under(Vector3 offset) => Physics.Raycast(from + offset, Vector3.down, 0.8f, mask, QueryTriggerInteraction.Ignore);
            if (Under(Vector3.zero)) return true;
            bool any = false;
            for (int i = 0; i < 8; i++)
            {
                var direction = Quaternion.Euler(0, i * 45, 0) * Vector3.forward;
                if (Under(direction * toe)) any = true;
                else away += direction;
            }
            away = away.normalized;
            return any;
        }

        void SetCrouched(bool crouch)
        {
            // A jump tucks in, just enough to fit through a doorway. Any lower and it would fit through windows too.
            float height = crouch ? CrouchHeight : _jumping ? TuckHeight : StandHeight;
            if (crouch == Crouched && height == _body.height) return;
            if (height > _body.height)
            {
                var low = transform.position + Vector3.up * (_body.height - Radius);
                if (Physics.SphereCast(low, Radius * 0.9f, Vector3.up, out _, height - _body.height,
                        1 << Layers.Solid | 1 << Layers.Glass, QueryTriggerInteraction.Ignore)) return;
            }
            Crouched = crouch;
            _body.height = height;
            _body.center = Vector3.up * _body.height / 2;
        }

        /// <summary>Pushed this far, or as far as there's room to go.</summary>
        public void Shove(Vector3 way) => _body.Move(way);

        /// <summary>On their own two feet, and not sitting in a van.</summary>
        public bool IsStanding => this && enabled;

        /// <summary>Nothing walks into them until they stand up again.</summary>
        public void Sit() => enabled = _body.enabled = false;

        /// <summary>Nothing's slowing them down, holding on to them, or helping them along. They keep going the way they were.</summary>
        public void LetGo() => (Flies, Ghost, IsBurdened, IsHeld, Tether, Boost, LoadedBoost) = (false, false, false, false, null, 1, 1);

        /// <summary>Up again somewhere, with nothing left over from before.</summary>
        public void Stand(Vector3 at)
        {
            LetGo();
            (Grounded, Crouched, Landed, _jumping) = (false, false, false, false);
            (_body.height, _body.center) = (StandHeight, Vector3.up * StandHeight / 2);
            enabled = true;
            Teleport(at);
        }

        /// <summary>Puts the robber somewhere directly, for climbing through windows.</summary>
        public void Teleport(Vector3 to)
        {
            _body.enabled = false;
            transform.position = to;
            _body.enabled = true;
            _planar = Vector3.zero;
            _rise = 0;
        }
    }
}
