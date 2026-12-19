using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>A homemade drone, yours or somebody else's: the model, its propellers, its light and its noise.</summary>
    public sealed class Drone : MonoBehaviour
    {
        const float Spin = 1400;

        readonly List<Transform> _props = new List<Transform>();
        readonly List<Renderer> _parts = new List<Renderer>();
        AudioSource _motors;
        Light _light;
        Vector3 _last;
        float _lean;
        bool _shown = true;

        public static Drone Build(Transform parent)
        {
            var drone = new GameObject("Drone").AddComponent<Drone>();
            drone.transform.SetParent(parent, false);
            var body = new GameObject("Body").transform;
            body.SetParent(drone.transform, false);
            var model = HouseView.Model("drone");
            if (model) HouseView.AddModel(model, body, Vector3.zero, Color.gray);
            else Look.Box("Frame", body, Vector3.zero, new Vector3(0.45f, 0.1f, 0.45f), new Color(0.2f, 0.2f, 0.22f), Layers.Robber, collides: false);
            foreach (var part in body.GetComponentsInChildren<Transform>()) part.gameObject.layer = Layers.Robber;
            foreach (var solid in body.GetComponentsInChildren<Collider>()) Destroy(solid);
            drone._props.AddRange(body.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("drone_prop_")));
            drone._parts.AddRange(body.GetComponentsInChildren<Renderer>());
            drone._light = new GameObject("Light").AddComponent<Light>();
            drone._light.transform.SetParent(drone.transform, false);
            drone._light.transform.localPosition = Vector3.down * 0.15f;
            (drone._light.type, drone._light.range, drone._light.intensity, drone._light.color) = (LightType.Point, 2, 1, new Color(1, 0.1f, 0.05f));
            drone._motors = Sounds.Loop("drone_fly", drone.transform, Vector3.zero);
            (drone._motors.minDistance, drone._motors.maxDistance) = (2, 40); // the whole street can hear it
            drone._motors.Play();
            return drone;
        }

        /// <summary>Its own pilot sees out of it, not the inside of it or its light on everything.</summary>
        public void ShowBody(bool show)
        {
            _shown = show;
            foreach (var part in _parts)
                if (part) part.enabled = show;
        }

        void Start() => _last = transform.position;

        void Update()
        {
            float dt = Mathf.Max(Time.deltaTime, 0.001f), speed = Vector3.Distance(transform.position, _last) / dt;
            _last = transform.position;
            _lean = Mathf.Lerp(_lean, Mathf.Min(speed, 8) / 8, 1 - Mathf.Exp(-6 * dt));
            _motors.pitch = 0.9f + _lean * 0.35f;
            _light.enabled = _shown && Time.time % 1 < 0.2f;
            for (int i = 0; i < _props.Count; i++) _props[i].Rotate(transform.up, (i % 2 == 0 ? Spin : -Spin) * dt, Space.World);
        }
    }
}
