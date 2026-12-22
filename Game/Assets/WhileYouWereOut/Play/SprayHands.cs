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

        static Transform Hand(string name, Transform parent, Vector3 at)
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
}
