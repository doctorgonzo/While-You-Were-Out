using System.Collections.Generic;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>Turns a van's wheels as far as it has rolled, whoever is moving it.</summary>
    public sealed class VanWheels : MonoBehaviour
    {
        readonly List<(Transform wheel, float radius)> _wheels = new List<(Transform, float)>();
        Vector3 _last;

        void Start()
        {
            foreach (var part in GetComponentsInChildren<Renderer>())
                if (part.name.StartsWith("van_wheel_")) _wheels.Add((part.transform, Mathf.Max(part.bounds.extents.y, 0.1f)));
            _last = transform.position;
        }

        void LateUpdate()
        {
            float rolled = Vector3.Dot(transform.position - _last, transform.forward);
            _last = transform.position;
            if (rolled == 0 || Mathf.Abs(rolled) > 5) return; // put somewhere else, not driven there
            foreach (var (wheel, radius) in _wheels) wheel.Rotate(transform.right, rolled / radius * Mathf.Rad2Deg, Space.World);
        }
    }
}
