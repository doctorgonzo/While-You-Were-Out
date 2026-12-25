using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;
using V2 = System.Numerics.Vector2;

namespace WhileYouWereOut.Play
{
    /// <summary>Something the police or a crew stood in the way, that goes over when a van hits it. Every game knocks over its own. (Issue 112)</summary>
    public sealed class Barricade : MonoBehaviour
    {
        const float Deep = 0.3f; // how far one sticks out in front and behind

        Neighborhood _street;
        Toppled _fall;
        V2 _along; // from its middle to one end, on the map
        Quaternion _stood;
        float _wide, _high, _ground, _over;
        bool _down; // it's the model of one that's down now

        /// <summary>For something that's already standing where it goes, with its long side along its own x.</summary>
        public static void Open(Transform thing)
        {
            var parts = thing.GetComponentsInChildren<MeshFilter>();
            if (parts.Length == 0 || !parts[0].sharedMesh) return;
            var one = thing.gameObject.AddComponent<Barricade>();
            var size = parts[0].sharedMesh.bounds;
            (one._wide, one._high) = (Mathf.Min(size.extents.x, size.extents.z), size.size.y);
            one._along = new V2(size.extents.x, 0);
        }

        void Start()
        {
            _street = GetComponentInParent<Neighborhood>();
            if (!_street)
            {
                enabled = false; // at home, with no street around it
                return;
            }
            var map = _street.transform;
            var at = map.InverseTransformPoint(transform.position);
            var end = map.InverseTransformVector(transform.right) * _along.X;
            (_fall, _along, _ground, _stood) = (new Toppled(new V2(at.x, at.z)), new V2(end.x, end.z), at.y, Quaternion.Inverse(map.rotation) * transform.rotation);
        }

        void LateUpdate()
        {
            if (Time.deltaTime <= 0) return;
            bool stood = !_fall.IsHit;
            if (_street.Traffic.Topple(_fall, Deep, Time.deltaTime, _along, _high)) Sounds.Play(stood && _fall.IsBroken && Broken ? "door_smash" : "cans_swing", transform.position);
            if (!_fall.IsHit) return;
            // Onto its front or its back, whichever's nearer to the way it was hit. It's too long to go over its end.
            var way = _stood * Vector3.forward;
            if (Vector3.Dot(way, new Vector3(_fall.Way.X, 0, _fall.Way.Y)) < 0) way = -way;
            var here = new Vector3(_fall.At.X, _ground, _fall.At.Y);
            var (at, turn) = Lie(here, way, _fall.Down, _wide, _high, _stood);
            if (!_down && (_fall.IsBroken && Broken || _fall.Down >= 1))
            {
                _over = _fall.IsBroken && Broken ? 0 : Vector3.Dot(at + turn * Vector3.up * _high / 2 - here, way); // where the middle of it ended up
                _down = Become(_fall.IsBroken && Broken ? Broken : HouseView.Model(name + "_tipped"));
            }
            if (_down) (at, turn) = (here + way * _over, Quaternion.LookRotation(-way)); // the models lie on their backs
            transform.SetPositionAndRotation(_street.transform.TransformPoint(at), _street.transform.rotation * turn);
        }

        /// <summary>What's left of one that was hit hard. Only the wooden ones break. (Issue 113)</summary>
        GameObject Broken => HouseView.Model(name + "_broken");

        bool Become(GameObject model)
        {
            if (!model) return false;
            foreach (Transform old in transform) Destroy(old.gameObject);
            HouseView.AddModel(model, transform, Vector3.zero, Color.white);
            return true;
        }

        /// <summary>Over the edge of its base, until the top's on the ground.</summary>
        internal static (Vector3 at, Quaternion turn) Lie(Vector3 at, Vector3 way, float down, float wide, float high, Quaternion stood)
        {
            float rest = 90 + Mathf.Atan2(wide * 0.8f, high) * Mathf.Rad2Deg;
            var tip = Quaternion.AngleAxis(rest * down * down, Vector3.Cross(Vector3.up, way));
            return (at + way * wide - tip * (way * wide), tip * stood);
        }
    }
}
