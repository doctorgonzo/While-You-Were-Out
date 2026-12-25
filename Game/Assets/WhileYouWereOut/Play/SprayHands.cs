using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>Your own hands out on the street, which are only ever seen with a can of spray paint in one of them. (0.8.10)</summary>
    public sealed class SprayHands : MonoBehaviour
    {
        static readonly Vector3 Rests = new Vector3(0.24f, -0.26f, 0.42f), Away = Vector3.down * 0.5f;
        Transform _right, _left, _can;
        FpRig _rig;
        string _color;
        float _pop;

        public static SprayHands Build(Transform eyes)
        {
            var hands = new GameObject("Hands").AddComponent<SprayHands>();
            hands.transform.SetParent(eyes, false);
            hands.transform.localPosition = Away;
            hands._right = Hand("hand_right", hands.transform, Rests);
            hands._left = Hand("hand_left", hands.transform, new Vector3(-0.24f, -0.28f, 0.42f));
            hands._rig = FpRig.Build(hands.transform, hands._right, hands._left);
            if (hands._rig)
                foreach (var hand in new[] { hands._right, hands._left })
                    foreach (Transform old in hand) Destroy(old.gameObject);
            hands._left.localPosition += Vector3.down; // it's got nothing to do, but the arms only line up if they're built where they'd normally be
            hands.gameObject.SetActive(false);
            return hands;
        }

        internal static Transform Hand(string name, Transform parent, Vector3 at)
        {
            var hand = new GameObject(name).transform;
            hand.SetParent(parent, false);
            hand.localPosition = at;
            if (ModelSet.Current.Find(name) is { } model && model) Instantiate(model, hand).transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            return hand;
        }

        /// <summary>Swaps the can in a hand for one in this color. The nozzle's on its -X side, like the saw's blade, so it's turned to face ahead.</summary>
        public static Transform MakeCan(string color, Transform hand)
        {
            string model = "spray_can_" + color;
            var can = RobberBody.AddTool(ModelSet.Current.Find(model) ? model : Rules.Toolbelt.Can, hand).transform;
            can.localRotation = Quaternion.Euler(0, 78, 0);
            foreach (var part in can.GetComponentsInChildren<Renderer>()) part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return can;
        }

        /// <summary>Where the hand goes: shaking the can up, or sweeping it back and forth over the wall.</summary>
        public static Vector3 Sweep(float progress) => progress <= 0
            ? Rests + new Vector3(-0.06f, 0.06f + Mathf.Sin(Time.time * 32) * 0.035f, 0.02f)
            : new Vector3(0.13f + Mathf.Sin(Time.time * 2.6f) * 0.06f, -0.17f + Mathf.Sin(Time.time * 4.1f) * 0.025f, 0.5f);

        public void Run(bool isOut, bool painting, float progress, string color, float dt)
        {
            if (isOut && !gameObject.activeSelf) gameObject.SetActive(true);
            if (!gameObject.activeSelf) return;
            if (isOut && color != _color)
            {
                if (_can) Destroy(_can.gameObject);
                (_can, _color, _pop) = (MakeCan(color, _right), color, 1);
                foreach (var part in GetComponentsInChildren<Renderer>()) part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _pop = Mathf.MoveTowards(_pop, 0, 5 * dt);
            transform.localPosition = Vector3.MoveTowards(transform.localPosition, isOut ? Vector3.zero : Away, 3 * dt);
            var to = (painting ? Sweep(progress) : Rests) + Vector3.down * _pop * 0.2f;
            _right.localPosition = Vector3.Lerp(_right.localPosition, to, 1 - Mathf.Exp(-18 * dt));
            _right.localRotation = Quaternion.Euler(painting ? -4 : -10, 0, 0);
            if (_rig) (_rig.RightGrip, _rig.LeftGrip) = (0.9f, 0.25f);
            if (!isOut && transform.localPosition == Away) gameObject.SetActive(false);
        }
    }

    /// <summary>The hand you pet a dog with, out on the street.</summary>
    public sealed class PettingHand : MonoBehaviour
    {
        const float Takes = 2.4f, Reach = 1.15f; // seconds, and meters from your eyes
        static readonly Vector3 Fingers = new Vector3(-0.013f, -0.024f, 0.094f), Shoulder = new Vector3(-0.22f, -0.4f, -0.05f); // the underside of them from the wrist, and yours from your eyes
        static readonly Vector3 Rests = new Vector3(-0.24f, -0.28f, 0.42f), Away = Vector3.down * 0.5f;
        Transform _left;
        FpRig _rig;
        float _petting; // seconds left

        public bool IsOut => _petting > 0;

        /// <summary>It's only just started, and the view's still turning to the dog.</summary>
        public bool IsNew => _petting > Takes - 0.7f;

        public static PettingHand Build(Transform eyes)
        {
            var hand = new GameObject("Petting hand").AddComponent<PettingHand>();
            hand.transform.SetParent(eyes, false);
            hand.transform.localPosition = Away;
            // Lined up from the middle, the same as the ones on a job, or it's too high to reach the dog.
            var right = SprayHands.Hand("hand_right", hand.transform, Vector3.zero);
            hand._left = SprayHands.Hand("hand_left", hand.transform, Vector3.zero);
            hand._rig = FpRig.Build(hand.transform, right, hand._left);
            if (hand._rig)
                foreach (var each in new[] { right, hand._left })
                    foreach (Transform old in each) Destroy(old.gameObject);
            right.localPosition = Vector3.down * 2; // the other one's got nothing to do
            hand._left.localPosition = Rests;
            foreach (var part in hand.GetComponentsInChildren<Renderer>()) part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            hand.gameObject.SetActive(false);
            return hand;
        }

        public void Begin()
        {
            _petting = Takes;
            gameObject.SetActive(true);
        }

        /// <summary>Flat on its head, and back along its neck. Null when there's no dog there any more.</summary>
        public void Run(Vector3? head, float dt)
        {
            if (!gameObject.activeSelf) return;
            _petting = head == null ? 0 : Mathf.Max(0, _petting - dt);
            var (to, turn) = (Rests, new Vector3(-10, 0, 0));
            bool close = false;
            if (_petting > 0)
            {
                float stroke = Mathf.Sin((Takes - _petting) * 7);
                close = _rig && (head.Value - transform.position).magnitude < Reach;
                if (close)
                {
                    // Flat, whichever way you're looking, with the fingers on its head and the wrist short of it.
                    var flat = Quaternion.Inverse(transform.rotation) * Quaternion.Euler(10 + stroke * 6, transform.eulerAngles.y + 8, 0);
                    to = transform.InverseTransformPoint(head.Value) - flat * (_rig.LeftWrist + Fingers + Vector3.forward * (0.03f * stroke));
                    turn = flat.eulerAngles;
                }
                else to = Vector3.ClampMagnitude(transform.InverseTransformPoint(head.Value), 0.85f) + new Vector3(0.09f, 0.24f, 0) + new Vector3(0, 0.05f, -0.02f) * stroke;
                if (!close) turn = new Vector3(18 + stroke * 8, 8, 0);
            }
            if (_rig) _rig.Reach(close ? transform.TransformPoint(Shoulder) : (Vector3?)null);
            float part = 1 - Mathf.Exp(-14 * dt);
            transform.localPosition = Vector3.MoveTowards(transform.localPosition, _petting > 0.25f ? Vector3.zero : Away, 3 * dt);
            _left.localPosition = Vector3.Lerp(_left.localPosition, to, part);
            _left.localRotation = Quaternion.Slerp(_left.localRotation, Quaternion.Euler(turn), part);
            if (_rig) _rig.LeftGrip = 0.08f;
            if (_petting <= 0 && transform.localPosition == Away) gameObject.SetActive(false);
        }
    }
}
