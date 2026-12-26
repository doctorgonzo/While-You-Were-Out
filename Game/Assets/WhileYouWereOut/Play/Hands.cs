using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Your own two hands, and whatever's in them. On a job the burglar says where they go. Out on the street they stay down
    /// until there's a can of spray paint, a dog, or something you're carrying. (docs/plan-one-body.md)
    /// </summary>
    public sealed class Hands : MonoBehaviour
    {
        public const string Hammer = "claw_hammer";
        public static readonly Vector3 RightRests = new Vector3(0.24f, -0.26f, 0.42f), LeftRests = new Vector3(-0.24f, -0.28f, 0.42f);
        static readonly Vector3 Away = Vector3.down * 0.5f, OutOfSight = Vector3.down * 2;

        /// <summary>How each thing sits in the fist.</summary>
        static readonly Dictionary<string, (Vector3 at, Vector3 turn)> Grips = new Dictionary<string, (Vector3, Vector3)>
        {
            [Toolbelt.Saw] = (Vector3.zero, new Vector3(0, 78, 0)), // the blade's on its -X side, so it's turned to face ahead
            [Toolbelt.Can] = (Vector3.zero, new Vector3(0, 78, 0)), // and so is the nozzle
            [Toolbelt.Brick] = (new Vector3(-0.02f, 0.06f, 0.06f), new Vector3(-12, 14, 0)),
            [Toolbelt.Cutters] = (new Vector3(-0.01f, 0.08f, 0.04f), new Vector3(40, -14, 0)),
            [Toolbelt.Picks] = (new Vector3(-0.01f, 0.07f, 0.04f), new Vector3(55, -20, 0)),
            [Toolbelt.Doorstop] = (new Vector3(-0.02f, 0.08f, 0.05f), new Vector3(10, 20, 0)),
            [Toolbelt.Steak] = (new Vector3(-0.05f, 0.1f, 0.05f), new Vector3(-50, 14, 0)),
            [Toolbelt.Mask] = (new Vector3(-0.04f, 0.12f, 0.04f), new Vector3(8, 205, 0)),
            [Toolbelt.Plank] = (new Vector3(0.06f, 0, 0.25f), new Vector3(78, -8, 0)),
        };

        readonly Dictionary<string, Transform> _tools = new Dictionary<string, Transform>();
        Transform _right, _left, _carrying;
        FpRig _rig; // the rigged hands, if there's a model for them
        Vector3 _rightAt = RightRests, _leftAt = LeftRests, _rightLow, _leftLow;
        Quaternion _rightTurn = Quaternion.Euler(-10, 0, 0), _leftTurn = Quaternion.Euler(-10, 0, 0);
        string _color;
        float _pop, _petting; // how far the hand has come up with a new can, and seconds left
        bool _carries, _full;

        /// <summary>What's in the right one, or null.</summary>
        public string Holding { get; private set; }

        public bool Up
        {
            get => gameObject.activeSelf;
            set
            {
                if (gameObject.activeSelf != value) gameObject.SetActive(value);
            }
        }

        /// <summary>For a job: both up, and lined up from the middle, which is what all of its poses were made for.</summary>
        public static Hands ForJob(Transform eyes, Transform body) => Build(eyes, body, Vector3.zero, Vector3.zero);

        /// <summary>For the street: both down, and lined up from where they rest.</summary>
        public static Hands ForStreet(Transform eyes, Transform body)
        {
            var hands = Build(eyes, body, RightRests, LeftRests);
            hands._rightLow = hands._leftLow = Away;
            hands.PlaceRight();
            hands.PlaceLeft();
            hands.Up = false;
            return hands;
        }

        static Hands Build(Transform eyes, Transform body, Vector3 right, Vector3 left)
        {
            var hands = new GameObject("Hands").AddComponent<Hands>();
            hands.transform.SetParent(eyes, false);
            (hands._right, hands._left) = (Hand("hand_right", hands.transform), Hand("hand_left", hands.transform));
            (hands._right.localPosition, hands._left.localPosition) = (right, left);
            hands._rig = FpRig.Build(hands.transform, hands._right, hands._left);
            // The rigged hands take over, and the two old ones are only somewhere for them to go.
            if (hands._rig)
                foreach (Transform old in new[] { hands._right, hands._left }.SelectMany(h => h.Cast<Transform>()).ToList()) Destroy(old.gameObject);
            hands._carrying = Hand("hands_carry", body);
            hands._carrying.gameObject.SetActive(false);
            NoShadows(hands.transform);
            NoShadows(hands._carrying);
            return hands;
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

        static void NoShadows(Transform of)
        {
            foreach (var part in of.GetComponentsInChildren<Renderer>(true)) part.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Whose sleeves they are.</summary>
        public void Wear(string skin)
        {
            Skins.Dress(gameObject, skin);
            Skins.Dress(_carrying.gameObject, skin);
        }

        /// <summary>The ones for both arms are on your body and not with the others, so they go too.</summary>
        void OnDestroy()
        {
            if (_carrying) Destroy(_carrying.gameObject);
        }

        // What's in the right one

        /// <summary>One of the tools, whether it's in your hand or not.</summary>
        public Transform Tool(string id)
        {
            if (_tools.TryGetValue(id, out var tool)) return tool;
            string model = id == Toolbelt.Can && _color != null && ModelSet.Current.Find("spray_can_" + _color) ? "spray_can_" + _color : id;
            tool = RobberBody.AddTool(model, _right).transform;
            if (Grips.TryGetValue(id, out var grip)) tool.SetLocalPositionAndRotation(grip.at, Quaternion.Euler(grip.turn));
            NoShadows(tool);
            tool.gameObject.SetActive(id == Holding);
            return _tools[id] = tool;
        }

        public void Hold(string tool)
        {
            if (tool == Holding) return;
            if (Holding != null) Tool(Holding).gameObject.SetActive(false);
            Holding = tool;
            if (tool != null) Tool(tool).gameObject.SetActive(true);
        }

        /// <summary>Swaps the can for one in this color. True if it wasn't already.</summary>
        public bool Color(string color)
        {
            if (color == _color) return false;
            _color = color;
            if (_tools.TryGetValue(Toolbelt.Can, out var old)) Destroy(old.gameObject);
            _tools.Remove(Toolbelt.Can);
            Tool(Toolbelt.Can);
            return true;
        }

        // On a job

        /// <summary>Both of them on their way to somewhere. They get there quickly, but they don't jump.</summary>
        public void Reach(Vector3 right, Vector3 rightTurn, Vector3 left, Vector3 leftTurn, float quick, float dt)
        {
            float part = dt <= 0 ? 1 : 1 - Mathf.Exp(-quick * dt);
            (_rightAt, _leftAt) = (Vector3.Lerp(_rightAt, right, part), Vector3.Lerp(_leftAt, left, part));
            (_rightTurn, _leftTurn) = (Quaternion.Slerp(_rightTurn, Quaternion.Euler(rightTurn), part), Quaternion.Slerp(_leftTurn, Quaternion.Euler(leftTurn), part));
            _left.SetLocalPositionAndRotation(_leftAt, _leftTurn);
        }

        /// <summary>The right one, partway through a swing, or this much lower while it brings something up.</summary>
        public void Swing(float swing, float low)
        {
            _right.localPosition = _rightAt + new Vector3(-swing * 0.12f, swing * 0.12f - low * 0.35f, swing * 0.15f);
            _right.localRotation = _rightTurn * Quaternion.Euler(swing * 18, -swing * 25, 0);
        }

        /// <summary>How closed they are, from open to a fist.</summary>
        public void Close(float right, float left)
        {
            if (_rig) (_rig.RightGrip, _rig.LeftGrip) = (right, left);
        }

        /// <summary>Whether it takes both arms, which are another pair altogether.</summary>
        public void Fill(bool full)
        {
            _full = full;
            if (_carrying.gameObject.activeSelf != full) _carrying.gameObject.SetActive(full);
            if (_rig && _rig.gameObject.activeSelf == full) _rig.gameObject.SetActive(!full);
        }

        /// <summary>Hold on to the thing where it really is: by the sides if it's big, and by the top if not.</summary>
        public void Grip(Vector3 thing, float tall, Quaternion facing)
        {
            if (_full) _carrying.SetPositionAndRotation(thing + Vector3.up * tall * 0.5f, facing);
            else _left.SetPositionAndRotation(thing + Vector3.up * tall, facing);
        }

        // Out on the street, where each one comes up by itself

        void PlaceRight() => _right.localPosition = _rightAt + _rightLow + (_rightLow == Away ? OutOfSight : Vector3.zero);
        void PlaceLeft() => _left.localPosition = _leftAt + _leftLow + (_leftLow == Away ? OutOfSight : Vector3.zero);

        void Tidy() => Up = _rightLow != Away || _leftLow != Away || _petting > 0 || _carries;

        /// <summary>Where the hand goes: shaking the can up, or sweeping it back and forth over the wall.</summary>
        public static Vector3 Sweep(float progress) => progress <= 0
            ? RightRests + new Vector3(-0.06f, 0.06f + Mathf.Sin(Time.time * 32) * 0.035f, 0.02f)
            : new Vector3(0.13f + Mathf.Sin(Time.time * 2.6f) * 0.06f, -0.17f + Mathf.Sin(Time.time * 4.1f) * 0.025f, 0.5f);

        /// <summary>The can of spray paint, in the right one.</summary>
        public void Spray(bool isOut, bool painting, float progress, string color, float dt)
        {
            if (isOut)
            {
                Up = true;
                if (Color(color)) _pop = 1;
                Hold(Toolbelt.Can);
            }
            if (!Up) return;
            _pop = Mathf.MoveTowards(_pop, 0, 5 * dt);
            _rightLow = Vector3.MoveTowards(_rightLow, isOut ? Vector3.zero : Away, 3 * dt);
            _rightAt = Vector3.Lerp(_rightAt, (painting ? Sweep(progress) : RightRests) + Vector3.down * _pop * 0.2f, 1 - Mathf.Exp(-18 * dt));
            _right.localRotation = Quaternion.Euler(painting ? -4 : -10, 0, 0);
            if (_rig) _rig.RightGrip = 0.9f;
            PlaceRight();
            Tidy();
        }

        const float Takes = 2.4f, ArmsLength = 1.15f; // seconds, and meters from your eyes
        static readonly Vector3 Fingers = new Vector3(-0.013f, -0.004f, 0.094f), Tilt = new Vector3(28, 8, 0); // the underside of them, from the wrist, and how the hand lies

        public bool IsPetting => _petting > 0;

        /// <summary>It's only just started, and the view's still turning to the dog.</summary>
        public bool IsNewToPetting => _petting > Takes - 0.7f;

        public void BeginPetting() => (_petting, Up) = (Takes, true);

        /// <summary>Flat on its head, and back along its neck, with the left one. Null when there's no dog there any more.</summary>
        public void Pet(Vector3? head, float dt)
        {
            _petting = head == null ? 0 : Mathf.Max(0, _petting - dt);
            if (!Up || _carries) return;
            var (to, turn) = (LeftRests, new Vector3(-10, 0, 0));
            if (_petting > 0)
            {
                float stroke = Mathf.Sin((Takes - _petting) * 7);
                var way = transform.InverseTransformPoint(head.Value) - _leftLow;
                if (_rig && way.magnitude < ArmsLength)
                {
                    // The same whichever way you're looking, with the fingers on its head, the wrist short of it, and the forearm level behind that.
                    var flat = Quaternion.Inverse(transform.rotation) * Quaternion.Euler(Tilt.x + stroke * 6, transform.eulerAngles.y + Tilt.y, 0);
                    to = way - flat * (_rig.LeftWrist + Fingers + Vector3.forward * (0.03f * stroke));
                    turn = flat.eulerAngles;
                }
                else
                {
                    turn = new Vector3(18 + stroke * 8, 8, 0);
                    to = Vector3.ClampMagnitude(way, 0.85f) + new Vector3(0.09f, 0.24f, 0) + new Vector3(0, 0.05f, -0.02f) * stroke;
                    if (_rig) to += Quaternion.Euler(turn) * LeftRests; // or it's too high to reach the dog
                }
            }
            float part = 1 - Mathf.Exp(-14 * dt);
            _leftLow = Vector3.MoveTowards(_leftLow, _petting > 0.25f ? Vector3.zero : Away, 3 * dt);
            _leftAt = Vector3.Lerp(_leftAt, to, part);
            _left.localRotation = Quaternion.Slerp(_left.localRotation, Quaternion.Euler(turn), part);
            if (_rig) _rig.LeftGrip = 0.08f;
            PlaceLeft();
            Tidy();
        }

        /// <summary>On a door's handle with the right one, turning it this far, from 0 to 1. A door opens from further off than an arm goes, and then it's held out to it.</summary>
        public void Turn(Vector3 handle, float turned, float dt)
        {
            var way = transform.InverseTransformPoint(handle);
            bool reaches = way.z > 0;
            way = Vector3.ClampMagnitude(way, HeldOut);
            if (reaches) Up = true;
            if (!Up) return;
            Hold(null);
            _pop = 0;
            var (to, turn) = (RightRests, Quaternion.Euler(-10, 0, 0));
            if (reaches)
            {
                turn = Quaternion.LookRotation(way - Shoulder) * Quaternion.Euler(0, 0, -HandleTurns * turned);
                var fingers = new Vector3(-Fingers.x, Fingers.y, Fingers.z);
                to = way - turn * ((_rig ? _rig.RightWrist : Vector3.zero) + fingers);
            }
            float part = 1 - Mathf.Exp(-32 * dt);
            _rightLow = Vector3.MoveTowards(_rightLow, reaches ? Vector3.zero : Away, 4 * dt);
            _rightAt = Vector3.Lerp(_rightAt, to, part);
            _right.localRotation = Quaternion.Slerp(_right.localRotation, turn, part);
            if (_rig) _rig.RightGrip = 0.7f;
            PlaceRight();
            Tidy();
        }

        const float HandleTurns = 48, HeldOut = 0.66f; // degrees, and meters from your eyes
        static readonly Vector3 Shoulder = new Vector3(0.24f, -0.42f, -0.05f); // so that the arm comes from there

        /// <summary>Something out of the van, in the left one, or in both if it's big.</summary>
        public void Carry(Vector3 thing, float tall, bool big, Quaternion facing)
        {
            (_carries, _petting) = (true, 0);
            Up = true;
            Fill(big);
            if (_rig) _rig.LeftGrip = 0.75f;
            Grip(thing, tall, facing);
        }

        /// <summary>Whatever that was, it's put down.</summary>
        public void PutDown()
        {
            if (!_carries) return;
            _carries = false;
            Fill(false);
            (_leftAt, _leftLow, _left.localRotation) = (LeftRests, Away, Quaternion.Euler(-10, 0, 0));
            PlaceLeft();
            Tidy();
        }
    }
}
