using System.Collections.Generic;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Rolls a van's wheels as far as it has gone and steers the front ones the way it's turning, whoever is moving it.
    /// </summary>
    public sealed class VanWheels : MonoBehaviour
    {
        const float Wheelbase = 2.7f, MostSteer = 35;

        sealed class Wheel
        {
            public Transform Body;
            public Quaternion Straight; // compared with the van
            public float Radius, Rolled;
            public bool Steers;
        }

        readonly List<Wheel> _wheels = new List<Wheel>();
        Vector3 _last;
        float _lastYaw, _steer, _steerTo;

        void Start()
        {
            foreach (var part in GetComponentsInChildren<Renderer>())
                if (part.name.StartsWith("van_wheel_"))
                    _wheels.Add(new Wheel
                    {
                        Body = part.transform, Straight = Quaternion.Inverse(transform.rotation) * part.transform.rotation,
                        Radius = Mathf.Max(part.bounds.extents.y, 0.1f), Steers = part.name.StartsWith("van_wheel_f"),
                    });
            _last = transform.position;
            _lastYaw = transform.eulerAngles.y;
        }

        void LateUpdate()
        {
            float rolled = Vector3.Dot(transform.position - _last, transform.forward), yaw = transform.eulerAngles.y;
            float turned = Mathf.DeltaAngle(_lastYaw, yaw);
            _last = transform.position;
            _lastYaw = yaw;
            if (Mathf.Abs(rolled) > 5) return; // put somewhere else, not driven there
            // Standing still, they stay how they were left.
            if (Mathf.Abs(rolled) > 0.001f)
                _steerTo = Mathf.Clamp(Mathf.Atan(turned * Mathf.Deg2Rad * Wheelbase / rolled) * Mathf.Rad2Deg, -MostSteer, MostSteer);
            float steer = Mathf.MoveTowards(_steer, _steerTo, 120 * Time.deltaTime);
            if (rolled == 0 && steer == _steer) return;
            _steer = steer;
            foreach (var wheel in _wheels)
            {
                wheel.Rolled = Mathf.Repeat(wheel.Rolled + rolled / wheel.Radius * Mathf.Rad2Deg, 360);
                wheel.Body.rotation = transform.rotation * Quaternion.Euler(0, wheel.Steers ? _steer : 0, 0) * Quaternion.Euler(wheel.Rolled, 0, 0) * wheel.Straight;
            }
        }
    }
}
