using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhileYouWereOut.Play
{
    /// <summary>The two lights on the front of anything that drives, and the lamps that glow on both ends of it while they're on. (#94, #95)</summary>
    public sealed class Headlights : MonoBehaviour
    {
        Light _first, _other;
        GameObject _lamps;
        bool _byItself;

        /// <summary>Whether it's dark out, for the ones that see to themselves.</summary>
        public static bool Dark;

        /// <summary>For something that's there but can't be seen yet.</summary>
        public bool Hidden;

        /// <summary>For anything that comes to work here, police cars, the wagon, and crews' trucks: they're on whenever it's dark.</summary>
        public static Headlights WhenDark(Transform to, string model)
        {
            var (name, front, _) = Where.FirstOrDefault(w => model.StartsWith(w.model));
            var at = name == null ? new Vector3(0.6f, 0.64f, 2.38f) : (front[0] + front[1]) / 2 + Vector3.forward * 0.03f;
            Add(to, model, at, 6, 58, 22, 23, new Color(1, 0.95f, 0.8f));
            var both = to.GetComponent<Headlights>();
            both._byItself = true;
            both.LateUpdate();
            return both;
        }

        /// <summary>at is where the one on the right goes. Turn the one you get back on or off, and everything else goes with it.</summary>
        public static Light Add(Transform to, string model, Vector3 at, float down, float angle, float range, float bright, Color color)
        {
            Light One(float side)
            {
                var light = new GameObject("Headlight").AddComponent<Light>();
                light.transform.SetParent(to, false);
                // A little outward, so there are two pools of light on the road that run together farther off.
                light.transform.SetLocalPositionAndRotation(new Vector3(at.x * side, at.y, at.z), Quaternion.Euler(down, 3 * side, 0));
                (light.type, light.spotAngle, light.range, light.intensity, light.color) = (LightType.Spot, angle, range, bright, color);
                return light;
            }
            var both = to.gameObject.AddComponent<Headlights>();
            (both._first, both._other) = (One(1), One(-1));
            both._lamps = Lamps(to, model);
            return both._first;
        }

        void LateUpdate()
        {
            if (_byItself) _first.enabled = Dark && !Hidden;
            if (_other.enabled != _first.enabled) _other.enabled = _first.enabled;
            if (_lamps && _lamps.activeSelf != _first.enabled) _lamps.SetActive(_first.enabled);
        }

        // Where the lamps are on each model: from and to, for the ones on the right. The left's the same.
        static readonly (string model, Vector3[] front, Vector3[] back)[] Where =
        {
            ("van", At(0.49f, 0.68f, 1.95f, 0.75f, 0.88f, 1.97f), At(0.86f, 1.3f, -1.97f, 0.88f, 1.75f, -1.92f)),
            ("police_car", At(0.38f, 0.58f, 2.34f, 0.82f, 0.7f, 2.36f), At(0.42f, 0.64f, -2.36f, 0.82f, 0.82f, -2.34f)),
            ("unmarked_car", At(0.38f, 0.58f, 2.34f, 0.82f, 0.7f, 2.36f), At(0.42f, 0.64f, -2.36f, 0.82f, 0.82f, -2.34f)),
            ("police_wagon", At(0.56f, 0.8f, 2.7f, 0.84f, 0.92f, 2.71f), At(0.75f, 1, -2.76f, 0.95f, 1.4f, -2.73f)),
            ("cable_van", At(0.56f, 0.8f, 2.7f, 0.84f, 0.92f, 2.71f), At(0.7f, 1, -2.71f, 0.9f, 1.4f, -2.7f)),
            ("telecom_van", At(0.56f, 0.8f, 2.7f, 0.84f, 0.92f, 2.71f), At(0.7f, 1, -2.71f, 0.9f, 1.4f, -2.7f)),
            ("sewer_truck", At(0.7f, 0.7f, 4, 0.98f, 0.82f, 4.01f), At(0.95f, 0.55f, -4, 1.2f, 0.75f, -3.9f)),
            // These have nothing painted on the back, so they get some.
            ("bucket_truck", At(0.67f, 0.7f, 3.8f, 0.94f, 0.82f, 3.81f), At(0.9f, 0.7f, -3.77f, 1.1f, 0.95f, -3.74f)),
            ("garbage_truck", At(0.7f, 0.7f, 4, 0.98f, 0.82f, 4.01f), At(0.95f, 0.57f, -3.72f, 1.15f, 0.68f, -3.69f)),
            ("gas_truck", At(0.56f, 0.7f, 2.7f, 0.84f, 0.82f, 2.71f), At(0.76f, 0.75f, -2.67f, 0.94f, 1, -2.64f)),
            ("water_truck", At(0.56f, 0.7f, 2.7f, 0.84f, 0.82f, 2.71f), At(0.76f, 0.75f, -2.67f, 0.94f, 1, -2.64f)),
            ("oil_truck", At(0.67f, 0.7f, 3.4f, 0.94f, 0.82f, 3.41f), At(0.9f, 0.42f, -3.22f, 1.1f, 0.55f, -3.19f)),
            ("car_parked", At(0.4f, 0.56f, 2.14f, 0.8f, 0.68f, 2.16f), At(0.44f, 0.64f, -2.16f, 0.8f, 0.8f, -2.14f)),
            ("luxury_convertible", At(0.58f, 0.58f, 2.82f, 0.7f, 0.7f, 2.84f, 0.74f, 0.58f, 2.82f, 0.86f, 0.7f, 2.84f), At(0.84f, 0.58f, -2.91f, 0.92f, 0.66f, -2.81f, 0.84f, 0.7f, -2.91f, 0.92f, 0.78f, -2.81f)),
            ("luxury_sedan", At(0.41f, 0.62f, 2.69f, 0.61f, 0.8f, 2.71f, 0.63f, 0.62f, 2.69f, 0.82f, 0.8f, 2.71f), At(0.82f, 0.44f, -2.73f, 0.9f, 0.86f, -2.69f)),
            ("pickup_classic", At(0.52f, 0.69f, 2.53f, 0.68f, 0.86f, 2.54f), At(0.81f, 0.62f, -2.53f, 0.9f, 0.8f, -2.49f)),
            ("pickup_lifted", At(0.57f, 0.87f, 2.62f, 0.87f, 0.98f, 2.64f, 0.57f, 1, 2.62f, 0.87f, 1.1f, 2.64f), At(0.82f, 0.88f, -2.62f, 0.94f, 1.16f, -2.6f)),
            ("sports_coupe", At(0.48f, 0.52f, 2.04f, 0.64f, 0.69f, 2.06f), At(0.31f, 0.58f, -2.21f, 0.41f, 0.68f, -2.15f, 0.45f, 0.58f, -2.21f, 0.55f, 0.68f, -2.15f)),
            ("sports_wedge", At(0.46f, 0.62f, 1.8f, 0.71f, 0.74f, 1.84f), At(0.42f, 0.58f, -2.23f, 0.82f, 0.72f, -2.2f)), // they pop up out of the hood
        };

        static Vector3[] At(params float[] n) => Enumerable.Range(0, n.Length / 3).Select(i => new Vector3(n[i * 3], n[i * 3 + 1], n[i * 3 + 2])).ToArray();

        static readonly Dictionary<string, Mesh> Made = new Dictionary<string, Mesh>();

        static GameObject Lamps(Transform to, string model)
        {
            var (name, front, back) = Where.FirstOrDefault(w => model.StartsWith(w.model));
            if (name == null) return null;
            if (!Made.TryGetValue(name, out var mesh) || !mesh)
            {
                var points = new List<Vector3>();
                var order = new[] { new List<int>(), new List<int>() };
                for (int end = 0; end < 2; end++)
                {
                    var boxes = end == 0 ? front : back;
                    for (int i = 0; i < boxes.Length; i += 2)
                        foreach (int side in new[] { 1, -1 })
                        {
                            var half = (boxes[i + 1] - boxes[i]) / 2 + Vector3.one * 0.005f; // just over the painted ones
                            var middle = (boxes[i] + boxes[i + 1]) / 2;
                            middle.x *= side;
                            foreach (var way in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
                            {
                                Vector3 up = way.y != 0 ? Vector3.forward : Vector3.up, right = Vector3.Cross(up, way);
                                int first = points.Count;
                                foreach (var corner in new[] { way - right - up, way - right + up, way + right + up, way + right - up }) points.Add(middle + Vector3.Scale(corner, half));
                                foreach (int c in new[] { 0, 2, 1, 0, 3, 2 }) order[end].Add(first + c);
                            }
                        }
                }
                mesh = new Mesh { name = name + " lamps", vertices = points.ToArray(), subMeshCount = 2 };
                mesh.SetTriangles(order[0], 0);
                mesh.SetTriangles(order[1], 1);
                mesh.RecalculateNormals();
                Made[name] = mesh;
            }
            var lamps = new GameObject("Lamps");
            lamps.transform.SetParent(to, false);
            lamps.AddComponent<MeshFilter>().sharedMesh = mesh;
            var shown = lamps.AddComponent<MeshRenderer>();
            shown.sharedMaterials = new[] { Look.Material(new Color(1, 0.93f, 0.75f), "Glow"), Look.Material(new Color(0.55f, 0.015f, 0.01f), "Glow") };
            shown.shadowCastingMode = ShadowCastingMode.Off;
            return lamps;
        }
    }
}
