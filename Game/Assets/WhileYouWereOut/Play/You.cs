using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Your body, wherever you are: your eyes, your feet, the light on your head, and your breath. What you can do where you are
    /// is a Part. There's one of these for as long as there's a street, and a door only changes the part. (docs/plan-one-body.md)
    /// </summary>
    public sealed class You : MonoBehaviour
    {
        const float Kneeling = 0.95f, Flat = 0.3f; // how high your eyes are

        /// <summary>How near something can be to your eyes and still be drawn.</summary>
        public const float Nearest = 0.04f;

        AudioSource _breath, _air;
        float _eye = BreakIn.EyeHeight, _dip, _roll, _strideLeft;

        public Camera Eyes { get; private set; }
        public RobberMotor Motor { get; private set; }
        public Headlamp Light { get; private set; }

        /// <summary>For when you're in a van.</summary>
        public Cab Cab { get; private set; }

        /// <summary>Which way they're facing, in the world.</summary>
        public float Yaw;
        public float Pitch;

        /// <summary>How far up their eyes are just now.</summary>
        public float EyeHeight => _eye;

        public static You Create(Vector3 at)
        {
            var motor = RobberMotor.Create(at);
            motor.name = "You";
            var you = motor.gameObject.AddComponent<You>();
            you.Motor = motor;
            you.Eyes = new GameObject("Eyes").AddComponent<Camera>();
            Look.Bloom(you.Eyes);
            you.Eyes.transform.SetParent(you.transform, false);
            you.Eyes.fieldOfView = Settings.FieldOfView;
            you.Eyes.nearClipPlane = Nearest;
            you.Eyes.clearFlags = CameraClearFlags.SolidColor;
            you.Eyes.gameObject.AddComponent<AudioListener>();
            you.Light = new Headlamp(you.Eyes.transform);
            you._breath = Sounds.FlatLoop("breath_hurry", you.transform);
            you._air = Sounds.FlatLoop("mask_breathing", you.transform);
            you.Cab = Cab.Of(you);
            return you;
        }

        /// <summary>What you can do where you are now, or null.</summary>
        public Part Part { get; private set; }

        /// <summary>Through a door. You're the same, wherever you stand and however fast you're going. Only what you can do changes. (Step 3c)</summary>
        public T Become<T>() where T : Part
        {
            SelfView.Stop(); // it's looking through your eyes, and it's for wherever you were
            if (Part) Part.Leave();
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            (Eyes.fieldOfView, Eyes.cullingMask) = (Settings.FieldOfView, ~0);
            var part = gameObject.AddComponent<T>();
            part.You = this;
            Part = part;
            return part;
        }

        /// <summary>On your feet, and as good as at this spot already, so there's no need to put you there.</summary>
        public bool IsAt(Vector3 at) => Motor.IsStanding && (transform.position - at).sqrMagnitude < 0.3f * 0.3f;

        /// <summary>On your feet somewhere else, whatever you were doing.</summary>
        public void Stand(Vector3 at)
        {
            Motor.Stand(at);
            (_eye, _dip, _roll, Pitch) = (BreakIn.EyeHeight, 0, 0, 0);
        }

        public void Turn(Vector2 by, float lowest = -85, float highest = 85) =>
            (Yaw, Pitch) = (Mathf.Repeat(Yaw + by.x, 360), Mathf.Clamp(Pitch + by.y, lowest, highest));

        /// <summary>The view easing around to something, a frame at a time.</summary>
        public void TurnTo(Vector3 what, float dt)
        {
            var to = Quaternion.LookRotation(what - Eyes.transform.position).eulerAngles;
            float ease = 1 - Mathf.Exp(-7 * dt);
            (Yaw, Pitch) = (Mathf.Repeat(Mathf.LerpAngle(Yaw, to.y, ease), 360), Mathf.Clamp(Mathf.LerpAngle(Pitch, to.x, ease), -85, 85));
        }

        /// <summary>Puts the view where your head is.</summary>
        public void See(float dt, bool down = false, bool strung = false, bool climbing = false)
        {
            // Over quickly and slowing as it lands; back up slowly and steadily.
            _roll = down ? Mathf.Lerp(_roll, strung ? 180 : 70, 1 - Mathf.Exp(-12 * dt)) : Mathf.MoveTowards(_roll, 0, 110 * dt);
            float eye = strung ? SnareView.Height - BreakIn.EyeHeight : down ? Flat : Motor.Crouched || climbing ? Kneeling : BreakIn.EyeHeight;
            float room = climbing ? eye : Motor.EyeRoom;
            _eye = room < _eye ? Mathf.MoveTowards(_eye, room, 9 * dt) : Mathf.MoveTowards(_eye, Mathf.Min(eye, room), 5 * dt);
            _dip = Mathf.MoveTowards(_dip, 0, 0.08f / 0.25f * dt);
            transform.rotation = Quaternion.Euler(0, Yaw, 0);
            Eyes.transform.SetLocalPositionAndRotation(Vector3.up * (_eye - _dip) + Jolt.Offset, Quaternion.Euler(Pitch, 0, _roll + (strung ? Mathf.Sin(Time.time * 2.6f) * 9 : 0)));
        }

        /// <summary>The knees taking it.</summary>
        public void Dip(float far) => _dip = far;

        public void Footsteps(float dt, bool loaded = false)
        {
            if (Motor.Landed)
            {
                Sounds.Play("land", transform.position);
                Dip(0.08f);
            }
            if (!Motor.Grounded || Motor.Speed < 0.5f) return;
            _strideLeft -= Motor.Speed * dt;
            if (_strideLeft > 0) return;
            _strideLeft = RobberPlayer.Stride(Motor.Speed, Motor.Crouched);
            string step = RobberPlayer.Underfoot(transform.position);
            Sounds.PlayVaried(step == "step_wood" && loaded ? "step_carry" : step, transform.position, Motor.Crouched ? 0.3f : 1);
        }

        /// <summary>What you hear of yourself.</summary>
        public void Breathe(bool hurried, bool masked, float dt)
        {
            _breathed = Time.frameCount;
            Sounds.Fade(_breath, "breath_hurry", hurried, dt, 2);
            Sounds.Fade(_air, "mask_breathing", masked, dt);
        }
        int _breathed;

        /// <summary>You catch your breath, even where nothing's asking about it.</summary>
        void LateUpdate()
        {
            if (Time.frameCount - _breathed > 1) Breathe(false, false, Mathf.Min(Time.deltaTime, 0.1f));
        }
    }

    /// <summary>What you can do where you are: out on the street, or in somebody's house.</summary>
    public abstract class Part : MonoBehaviour
    {
        public You You { get; internal set; }
        public Camera Eyes => You.Eyes;

        public float Yaw { get => You.Yaw; protected set => You.Yaw = value; }
        public float Pitch { get => You.Pitch; protected set => You.Pitch = value; }

        public bool LightOn { get => You.Light.On; set => You.Light.On = value; }

        /// <summary>What pressing E would do right now, or null.</summary>
        public string Prompt { get; protected set; }

        /// <summary>The same for the other key.</summary>
        public string OtherPrompt { get; protected set; }

        /// <summary>What's in your hand would do, and how far along it is.</summary>
        public string ToolPrompt { get; protected set; }
        public float HoldProgress { get; protected set; }

        readonly List<Object> _brought = new List<Object>();
        Transform _body, _head;

        /// <summary>Something that's only here for this part, and goes when it does.</summary>
        protected T Bring<T>(T thing) where T : Object
        {
            _brought.Add(thing);
            return thing;
        }

        /// <summary>Where this part's sounds and such go, on your body and by your eyes, so that none of them outlive it.</summary>
        protected Transform OnBody => _body ? _body : _body = Hang(You.transform);
        protected Transform OnHead => _head ? _head : _head = Hang(Eyes.transform);

        Transform Hang(Transform on)
        {
            var spot = Bring(new GameObject(GetType().Name)).transform;
            spot.SetParent(on, false);
            return spot;
        }

        /// <summary>You've gone somewhere else. It takes everything it brought with it, and does nothing more, not even this frame.</summary>
        public virtual void Leave()
        {
            enabled = false;
            foreach (var thing in _brought)
            {
                if (thing is Behaviour works && works) works.enabled = false;
                if (thing) Destroy(thing);
            }
            _brought.Clear();
            Destroy(this);
        }
    }
}
