using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Your body, wherever you are: your eyes, your feet, the light on your head, and your breath. What you can do where you are
    /// is a Part. For now there's a new one of these at every door. (docs/plan-one-body.md)
    /// </summary>
    public sealed class You : MonoBehaviour
    {
        const float Kneeling = 0.95f, Flat = 0.3f; // how high your eyes are

        AudioSource _breath, _air;
        float _eye = BreakIn.EyeHeight, _dip, _roll, _strideLeft;

        public Camera Eyes { get; private set; }
        public RobberMotor Motor { get; private set; }
        public Headlamp Light { get; private set; }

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
            you.Eyes.nearClipPlane = 0.04f;
            you.Eyes.clearFlags = CameraClearFlags.SolidColor;
            you.Eyes.gameObject.AddComponent<AudioListener>();
            you.Light = new Headlamp(you.Eyes.transform);
            you._breath = Sounds.FlatLoop("breath_hurry", you.transform);
            you._air = Sounds.FlatLoop("mask_breathing", you.transform);
            return you;
        }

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
            Sounds.Fade(_breath, "breath_hurry", hurried, dt, 2);
            Sounds.Fade(_air, "mask_breathing", masked, dt);
        }
    }

    /// <summary>What you can do where you are: out on the street, or in somebody's house.</summary>
    public abstract class Part : MonoBehaviour
    {
        public You You { get; protected set; }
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
    }
}
