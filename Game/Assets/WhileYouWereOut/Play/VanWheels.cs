using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Rolls the wheels on a van, or anything else that drives, as far as it has gone and steers the front ones the way it's turning,
    /// whoever is moving it. Trucks and police cars are all one piece, so theirs are cut off them first.
    /// </summary>
    public sealed class VanWheels : MonoBehaviour
    {
        const float MostSteer = 35;

        sealed class Wheel
        {
            public Transform Body;
            public Quaternion Straight; // compared with the van
            public float Radius, Rolled;
            public bool Steers;
        }

        /// <summary>One model with its wheels off, which every copy of it shares.</summary>
        sealed class Cut
        {
            public Mesh Body;
            public readonly List<(Mesh mesh, Vector3 middle, float radius, int material)> Wheels = new List<(Mesh, Vector3, float, int)>();
        }

        static readonly Dictionary<Mesh, Cut> Cuts = new Dictionary<Mesh, Cut>();

        readonly List<Wheel> _wheels = new List<Wheel>();
        Vector3 _last;
        float _lastYaw, _steer, _steerTo, _wheelbase = 2.7f;

        void Start()
        {
            foreach (var part in GetComponentsInChildren<Renderer>())
                if (part.name.Contains("_wheel_")) Add(part.transform, Mathf.Max(part.bounds.extents.y, 0.1f));
            if (_wheels.Count == 0)
                foreach (var filter in GetComponentsInChildren<MeshFilter>())
                    TakeOff(filter);
            if (_wheels.Count > 0)
            {
                var along = _wheels.Select(w => transform.InverseTransformPoint(w.Body.position).z).ToList();
                _wheelbase = Mathf.Max(along.Max() - along.Min(), 1);
            }
            _last = transform.position;
            _lastYaw = transform.eulerAngles.y;
        }

        void Add(Transform body, float radius) => _wheels.Add(new Wheel
        {
            Body = body, Straight = Quaternion.Inverse(transform.rotation) * body.rotation, Radius = radius,
            Steers = transform.InverseTransformPoint(body.position).z > 0,
        });

        void TakeOff(MeshFilter filter)
        {
            var mesh = filter.sharedMesh;
            var whole = filter.GetComponent<MeshRenderer>();
            if (!mesh || !whole || !whole.enabled || !mesh.isReadable || mesh.vertexCount < 200) return; // too plain to have any
            if (!Cuts.TryGetValue(mesh, out var cut)) Cuts[mesh] = cut = CutUp(mesh, transform.worldToLocalMatrix * filter.transform.localToWorldMatrix);
            if (cut.Wheels.Count == 0) return;
            filter.sharedMesh = cut.Body;
            var materials = whole.sharedMaterials;
            foreach (var (round, middle, radius, material) in cut.Wheels)
            {
                var wheel = new GameObject("Wheel") { layer = filter.gameObject.layer };
                wheel.transform.SetParent(transform, false);
                wheel.transform.localPosition = middle;
                wheel.AddComponent<MeshFilter>().sharedMesh = round;
                var renderer = wheel.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = materials[Mathf.Min(material, materials.Length - 1)];
                renderer.shadowCastingMode = whole.shadowCastingMode;
                Add(wheel.transform, radius);
            }
        }

        static Cut CutUp(Mesh mesh, Matrix4x4 toCar)
        {
            var cut = new Cut();
            var points = mesh.vertices.Select(v => toCar.MultiplyPoint3x4(v)).ToArray();
            var normals = mesh.normals.Select(n => toCar.MultiplyVector(n).normalized).ToArray();
            var uv = mesh.uv;
            if (normals.Length != points.Length || uv.Length != points.Length) return cut;
            var plain = points.Select(p => new System.Numerics.Vector3(p.x, p.y, p.z)).ToArray();
            for (int material = 0; material < mesh.subMeshCount; material++)
            {
                if (mesh.GetTopology(material) != MeshTopology.Triangles) continue;
                var triangles = mesh.GetTriangles(material);
                var found = WheelCut.Find(plain, triangles);
                if (found.Count == 0) continue;
                if (!cut.Body)
                {
                    cut.Body = Instantiate(mesh);
                    cut.Body.name = mesh.name + " without wheels";
                }
                var gone = new HashSet<int>(found.SelectMany(w => w.Triangles));
                cut.Body.SetTriangles(triangles.Where((_, i) => !gone.Contains(i / 3 * 3)).ToArray(), material);
                foreach (var wheel in found)
                {
                    var middle = new Vector3(wheel.Middle.X, wheel.Middle.Y, wheel.Middle.Z);
                    cut.Wheels.Add((Round(wheel, middle, triangles, points, normals, uv), middle, wheel.Radius, material));
                }
            }
            return cut;
        }

        static Mesh Round(WheelCut.Wheel wheel, Vector3 middle, int[] triangles, Vector3[] points, Vector3[] normals, Vector2[] uv)
        {
            var (at, facing, colors, sides) = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<int>());
            var used = new Dictionary<int, int>();
            foreach (int start in wheel.Triangles)
                for (int k = 0; k < 3; k++)
                {
                    int old = triangles[start + k];
                    if (!used.TryGetValue(old, out int now))
                    {
                        used[old] = now = at.Count;
                        at.Add(points[old] - middle);
                        facing.Add(normals[old]);
                        colors.Add(uv[old]);
                    }
                    sides.Add(now);
                }
            // The hubcaps are plain, and a plain one looks the same however fast it's going. Five holes, as black as the tire.
            const int holes = 5, corners = 8;
            float side = Mathf.Sign(middle.x), across = wheel.FaceRadius;
            var black = colors[0]; // the tire's always first
            for (int hole = 0; across > 0 && hole < holes; hole++)
            {
                float around = hole * Mathf.PI * 2 / holes;
                var center = new Vector3(wheel.FaceAt - middle.x + side * 0.004f, Mathf.Cos(around) * across * 0.68f, Mathf.Sin(around) * across * 0.68f);
                int first = at.Count;
                for (int i = 0; i < corners; i++)
                {
                    float turn = i * Mathf.PI * 2 / corners;
                    at.Add(center + new Vector3(0, Mathf.Cos(turn), Mathf.Sin(turn)) * (across * 0.17f));
                    facing.Add(Vector3.right * side);
                    colors.Add(black);
                }
                for (int i = 1; i < corners - 1; i++) sides.AddRange(side > 0 ? new[] { first, first + i, first + i + 1 } : new[] { first, first + i + 1, first + i });
            }
            var mesh = new Mesh { name = "Wheel" };
            mesh.SetVertices(at);
            mesh.SetNormals(facing);
            mesh.SetUVs(0, colors);
            mesh.SetTriangles(sides, 0);
            mesh.RecalculateBounds();
            return mesh;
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
                _steerTo = Mathf.Clamp(Mathf.Atan(turned * Mathf.Deg2Rad * _wheelbase / rolled) * Mathf.Rad2Deg, -MostSteer, MostSteer);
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
