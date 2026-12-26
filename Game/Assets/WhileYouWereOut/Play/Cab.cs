using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Being in a van: the view from behind it, the engine, and the radio. It's part of you, so it's the same van all the way from outside the
    /// house you robbed to wherever you're going. (docs/plan-seamless.md, step 4)
    /// </summary>
    public sealed class Cab : MonoBehaviour
    {
        const float ChaseNear = 7, ChaseFarthest = 8.5f, ChaseWider = 6, ChaseBack = 4, ChaseFrom = 2.8f, ClimbInTime = 0.5f, ChasePitch = 14, CenterAfter = 1.5f;
        const float RadioLevel = 1; // of a radio's usual level: right beside you, and well over the engine and the score (Issue 19)

        You _you;
        AudioSource _idle, _engine;
        VanRadio _radio; // all around you
        bool _settled;
        Vector3 _cameFrom;
        Quaternion _cameTurn;
        float _chaseYaw, _climbIn = 1, _chaseFar, _lookedAt;
        int _heard;

        public static Cab Of(You you)
        {
            var cab = you.gameObject.AddComponent<Cab>();
            cab._you = you;
            cab._idle = Sounds.FlatLoop("van_idle", you.transform);
            cab._engine = Sounds.FlatLoop("van_drive", you.transform);
            cab._radio = new VanRadio(you.transform, true);
            return cab;
        }

        /// <summary>In a van they weren't in. The view backs out of their head to behind it, or it starts there.</summary>
        public void GetIn(bool climbing = true)
        {
            _settled = false;
            (_gettingOut, _hands) = (1, null);
            (_cameFrom, _cameTurn, _climbIn) = (_you.Eyes.transform.position, _you.Eyes.transform.rotation, climbing ? 0 : 1);
        }

        float _gettingOut = 1;
        GameObject _hands;

        /// <summary>
        /// Out of it, and on your feet already: the view comes in from behind the van to your own eyes. Hands are what's in them, which would
        /// hang in the air till then.
        /// </summary>
        public void GetOut(GameObject hands = null)
        {
            var eyes = _you.Eyes.transform;
            (_cameFrom, _cameTurn, _gettingOut, _hands) = (eyes.position, eyes.rotation, 0, hands);
            if (hands) hands.SetActive(false);
        }

        /// <summary>After everything else has had its say about where your eyes are this frame.</summary>
        void ComeBack()
        {
            var eyes = _you.Eyes.transform;
            _gettingOut = Mathf.Min(1, _gettingOut + Time.deltaTime / ClimbInTime);
            // Put somewhere else altogether since, or in the back of a police car.
            if (!_you.Motor.IsStanding || Vector3.Distance(_cameFrom, eyes.position) > ChaseFarthest * 2) _gettingOut = 1;
            if (_gettingOut < 1)
            {
                float k = Mathf.SmoothStep(0, 1, _gettingOut);
                eyes.SetPositionAndRotation(Vector3.Lerp(_cameFrom, eyes.position, k), Quaternion.Slerp(_cameTurn, eyes.rotation, k));
                return;
            }
            if (_hands) _hands.SetActive(true);
            _hands = null;
        }

        /// <summary>What it sounds like in there. A station below 0 is off. True if the radio's just been turned to another one.</summary>
        public bool Hear(bool running, float speed, int station, float dt)
        {
            _heard = Time.frameCount;
            float going = Mathf.InverseLerp(0.3f, 3, Mathf.Abs(speed));
            Sounds.Fade(_idle, "van_idle", running ? 1 - going : 0, dt, 0.4f);
            Sounds.Fade(_engine, "van_drive", running ? going : 0, dt, 0.4f);
            _engine.pitch = 0.75f + 0.65f * Mathf.Abs(speed) / YourVan.TopSpeed;
            return _radio.Play(station, RadioLevel, dt);
        }

        /// <summary>It dies away behind you once you're somewhere else.</summary>
        void LateUpdate()
        {
            if (_gettingOut < 1) ComeBack();
            if (Time.frameCount - _heard > 1) Hear(false, 0, -1, Mathf.Min(Time.deltaTime, 0.1f));
        }

        /// <summary>
        /// Looking around from behind a van, whether you're driving it or not. The view turns when the van does, and otherwise stays where
        /// you put it. It starts out right behind.
        /// </summary>
        public void LookAround(float van, RobberInput input)
        {
            if (!_settled) (_you.Yaw, _you.Pitch, _chaseYaw, _chaseFar) = (van, ChasePitch, van, ChaseFar(0));
            _settled = true;
            if (input.Turn != Vector2.zero) _lookedAt = Time.time;
            _you.Yaw = Mathf.Repeat(_you.Yaw + Mathf.DeltaAngle(_chaseYaw, van) + input.Turn.x, 360);
            _you.Pitch = Mathf.Clamp(_you.Pitch + input.Turn.y, -5, 50);
            _chaseYaw = van;
        }

        /// <summary>At the wheel: the view comes back to right behind if they want it to, and shakes when they hit something.</summary>
        public void Drive(YourVan van, RobberInput input, float dt)
        {
            LookAround(van.Yaw, input);
            // Only going forward: stopped or backing up, they're looking somewhere else on purpose.
            if (Settings.Centers && van.Speed > 1 && Time.time > _lookedAt + CenterAfter)
            {
                // At the usual speed it's most of the way there in under a second.
                float k = 1 - Mathf.Exp(-3 * Settings.CenterSpeed * dt);
                (_you.Yaw, _you.Pitch) = (Mathf.Repeat(Mathf.LerpAngle(_you.Yaw, van.Yaw, k), 360), Mathf.Lerp(_you.Pitch, ChasePitch, k));
            }
            float jolt = van.Jolt;
            Follow(dt, van.transform.position, van.Speed, Quaternion.Euler(_you.Pitch + jolt * 2.5f, _you.Yaw, jolt * 1.5f));
        }

        /// <summary>Riding along: the same view as whoever's driving.</summary>
        public void Ride(Transform van, RobberInput input, float dt)
        {
            LookAround(van.eulerAngles.y, input);
            Follow(dt, van.position, 0, Quaternion.Euler(_you.Pitch, _you.Yaw, 0));
        }

        /// <summary>Further back, and a little wider, the faster it goes.</summary>
        static float ChaseFar(float speed) => Mathf.Lerp(ChaseNear, ChaseFarthest, Mathf.Abs(speed) / YourVan.TopSpeed);

        /// <summary>
        /// Behind the van, but never through a house or a wall: it comes in to whatever's in the way, and backs out again slowly once
        /// it's clear. Getting in, it eases there from where your eyes were.
        /// </summary>
        void Follow(float dt, Vector3 van, float speed, Quaternion look)
        {
            var eyes = _you.Eyes;
            var middle = van + Vector3.up * 1.7f;
            var back = -(look * Vector3.forward);
            float want = ChaseFar(speed), far = want;
            // From behind the van's own back end, so it doesn't find the van.
            if (Physics.SphereCast(middle + back * ChaseFrom, 0.3f, back, out var hit, want - ChaseFrom, Layers.SightMask, QueryTriggerInteraction.Ignore))
                far = ChaseFrom + hit.distance;
            _chaseFar = far < _chaseFar ? far : Mathf.MoveTowards(_chaseFar, far, ChaseBack * dt);
            var at = middle + back * _chaseFar;
            float fov = Settings.FieldOfView + ChaseWider * Mathf.Clamp01(speed / YourVan.TopSpeed);
            _climbIn = Mathf.Min(1, _climbIn + dt / ClimbInTime);
            float k = Mathf.SmoothStep(0, 1, _climbIn);
            eyes.transform.SetPositionAndRotation(Vector3.Lerp(_cameFrom, at, k), Quaternion.Slerp(_cameTurn, look, k));
            eyes.fieldOfView = Mathf.Lerp(Settings.FieldOfView, fov, k);
        }
    }
}
