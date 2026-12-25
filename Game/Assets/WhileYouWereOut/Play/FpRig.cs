using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The rigged first-person hands (hands_fp). The game still moves two empty targets around, the way it moved the old split hands, and
    /// each forearm is put where its hand lands on its target. Fingers close around whatever the hand's holding. (docs/plan-unused-models.md)
    /// </summary>
    public sealed class FpRig : MonoBehaviour
    {
        sealed class Side
        {
            public Transform Target, Arm, Hand, Thumb;
            public Vector3 HandAt, ArmAt; // the hand from the target, and the arm from the hand, as they were at rest
            public Quaternion HandTurn, ArmTurn;
            public readonly List<(Transform bone, Quaternion rest)> Fingers = new List<(Transform, Quaternion)>();
            public float Grip, Sign = 1;
            public bool Reaches; // see Reach
            public Vector3? Shoulder;
        }

        Side _right, _left;

        /// <summary>How closed each hand is, from open to a fist.</summary>
        public float RightGrip { get; set; }
        public float LeftGrip { get; set; }

        /// <summary>From the left target to its wrist, as they were at rest.</summary>
        public Vector3 LeftWrist => _left.HandAt;

        /// <summary>
        /// Has the left forearm come from here, however far that is, with the hand turned its own way at the end of it. There's only a
        /// forearm, and this far out you'd see where it stops. Null for the usual.
        /// </summary>
        public void Reach(Vector3? shoulder)
        {
            if (!_left.Reaches) _left.Hand.SetParent(_left.Arm.parent, true); // so it doesn't stretch along with the arm
            (_left.Reaches, _left.Shoulder) = (true, shoulder);
        }

        /// <summary>Puts the rig under the hands, lined up with the targets as they are now. Null if there's no model.</summary>
        public static FpRig Build(Transform hands, Transform right, Transform left)
        {
            var model = ModelSet.Current.Find("hands_fp");
            if (!model) return null;
            var copy = Instantiate(model, hands);
            copy.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (var part in copy.GetComponentsInChildren<Transform>()) part.gameObject.layer = Layers.Robber;
            foreach (var skin in copy.GetComponentsInChildren<SkinnedMeshRenderer>()) skin.updateWhenOffscreen = true;
            var rig = copy.AddComponent<FpRig>();
            var bones = copy.GetComponentsInChildren<Transform>();
            rig._right = rig.Find(bones, "Right", right);
            rig._left = rig.Find(bones, "Left", left);
            if (rig._right == null || rig._left == null)
            {
                Destroy(copy);
                return null;
            }
            return rig;
        }

        Side Find(Transform[] bones, string side, Transform target)
        {
            Transform Bone(string name) => bones.FirstOrDefault(b => b.name == side + name);
            var found = new Side { Target = target, Arm = Bone("LowerArm"), Hand = Bone("Hand"), Thumb = Bone("ThumbDistal") };
            if (!found.Arm || !found.Hand) return null;
            found.HandAt = target.InverseTransformPoint(found.Hand.position);
            found.HandTurn = Quaternion.Inverse(target.rotation) * found.Hand.rotation;
            found.ArmAt = found.Hand.InverseTransformPoint(found.Arm.position);
            found.ArmTurn = Quaternion.Inverse(found.Hand.rotation) * found.Arm.rotation;
            foreach (string finger in new[] { "Index", "Middle", "Ring", "Little" })
                foreach (string joint in new[] { "Proximal", "Intermediate", "Distal" })
                    if (Bone(finger + joint) is { } bone) found.Fingers.Add((bone, bone.localRotation));
            found.Sign = CurlsInward(found) ? 1 : -1;
            return found;
        }

        /// <summary>Which way a finger bends to close the hand: the way that brings the fingertips toward the thumb.</summary>
        static bool CurlsInward(Side side)
        {
            if (!side.Thumb || side.Fingers.Count < 3) return true;
            var (bone, rest) = side.Fingers[0];
            var tip = side.Fingers[2].bone;
            float Gap(float angle)
            {
                bone.localRotation = rest * Quaternion.AngleAxis(angle, Vector3.right);
                float gap = (tip.position - side.Thumb.position).sqrMagnitude;
                bone.localRotation = rest;
                return gap;
            }
            return Gap(40) <= Gap(-40);
        }

        void LateUpdate()
        {
            Pose(_right, RightGrip);
            Pose(_left, LeftGrip);
        }

        static void Pose(Side side, float grip)
        {
            if (side == null || !side.Target) return;
            // The hand where its target is, and the forearm behind it.
            var handTurn = side.Target.rotation * side.HandTurn;
            var handAt = side.Target.TransformPoint(side.HandAt);
            side.Arm.rotation = handTurn * side.ArmTurn;
            side.Arm.position = handAt + handTurn * side.ArmAt;
            if (side.Reaches)
            {
                var along = handAt - side.Arm.position;
                float longer = 1;
                if (side.Shoulder is { } from)
                {
                    longer = (handAt - from).magnitude / along.magnitude;
                    side.Arm.SetPositionAndRotation(from, Quaternion.FromToRotation(along, handAt - from) * side.Arm.rotation);
                }
                side.Arm.localScale = new Vector3(1, longer, 1);
                side.Hand.SetPositionAndRotation(handAt, handTurn);
            }
            side.Grip = Mathf.MoveTowards(side.Grip, grip, Time.deltaTime * 6);
            // Each joint a bit more than the one before, like a real hand closing.
            for (int i = 0; i < side.Fingers.Count; i++)
            {
                var (bone, rest) = side.Fingers[i];
                float bend = (i % 3 == 0 ? 70 : i % 3 == 1 ? 85 : 55) * side.Grip;
                bone.localRotation = rest * Quaternion.AngleAxis(bend * side.Sign, Vector3.right);
            }
        }
    }
}
