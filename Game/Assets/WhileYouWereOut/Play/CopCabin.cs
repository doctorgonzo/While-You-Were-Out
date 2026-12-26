using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>A police car you can see into, and out of: its windows are holes with glass in them, there are seats behind those, and people in the seats. (CopCar)</summary>
    public sealed class CopCabin : MonoBehaviour
    {
        // The same for every one of them.
        static readonly Dictionary<Mesh, Mesh> Opened = new Dictionary<Mesh, Mesh>();
        static Mesh _inside;

        readonly RobberBody[] _people = new RobberBody[CopCar.Seats.Length];
        Light _lamp;

        /// <summary>Does it to one of these, before it's been anywhere. Null if there's no model for it.</summary>
        public static CopCabin Open(Transform car)
        {
            var body = car.GetComponentsInChildren<MeshFilter>().FirstOrDefault(f => f.sharedMesh && f.sharedMesh.isReadable && f.sharedMesh.vertexCount > 400);
            if (!body || !body.TryGetComponent<MeshRenderer>(out var paint)) return null;
            var cabin = new GameObject("Cabin").AddComponent<CopCabin>();
            cabin.transform.SetParent(car, false);
            var materials = paint.sharedMaterials;
            if (!Opened.TryGetValue(body.sharedMesh, out var open) || !open) Opened[body.sharedMesh] = open = OpenUp(body.sharedMesh, car.worldToLocalMatrix * body.transform.localToWorldMatrix);
            body.sharedMesh = open;
            if (materials.Length > 1 && Reflections.Clear(materials[0]) is { } glass) (materials[1], paint.sharedMaterials) = (glass, new[] { materials[0], glass });
            if (!_inside) _inside = Furnish();
            var inside = new GameObject("Inside");
            inside.transform.SetParent(cabin.transform, false);
            inside.AddComponent<MeshFilter>().sharedMesh = _inside;
            inside.AddComponent<MeshRenderer>().sharedMaterial = materials[0];
            // Barely on, so that there's somebody to see in there at night.
            cabin._lamp = new GameObject("Dome light").AddComponent<Light>();
            cabin._lamp.transform.SetParent(cabin.transform, false);
            cabin._lamp.transform.localPosition = new Vector3(0, 1.28f, -0.3f);
            (cabin._lamp.type, cabin._lamp.range, cabin._lamp.intensity, cabin._lamp.color, cabin._lamp.shadows) = (LightType.Point, 1.6f, 0.5f, new Color(1, 0.86f, 0.62f), LightShadows.None);
            return cabin;
        }

        /// <summary>Puts somebody in a seat, or nobody if there's no skin.</summary>
        public void Seat(int seat, string skin)
        {
            var was = _people[seat];
            if (was ? was.Skin == skin : skin == null) return;
            if (was) Destroy(was.gameObject);
            _people[seat] = null;
            if (skin == null) return;
            var body = new GameObject(seat == CopCar.Driver ? "Officer" : "Under arrest").AddComponent<RobberBody>();
            body.transform.SetParent(transform, false);
            body.transform.localPosition = CopCar.Seats[seat].ToUnity();
            body.transform.localScale = Vector3.one * (seat == CopCar.Driver ? CopCar.DriverFits : CopCar.Fits);
            body.LowRoof = true;
            body.Build(skin);
            if (body.Sit(seat == CopCar.Driver ? "sit_drive" : "sit_back"))
            {
                _people[seat] = body;
                body.gameObject.SetActive(true);
            }
            else Destroy(body.gameObject);
        }

        /// <summary>The dome light, which goes off once there's nobody in the back.</summary>
        public bool LampOn { set => _lamp.enabled = value; }

        static Vector2 Paint(int color) => new Vector2(CopCar.Paint(color).X, CopCar.Paint(color).Y);

        /// <summary>The same car, with its solid sides swapped for the ones with holes in them.</summary>
        static Mesh OpenUp(Mesh mesh, Matrix4x4 toCar)
        {
            var fromCar = toCar.inverse;
            var at = mesh.vertices.ToList();
            var normals = mesh.normals.ToList();
            var uv = mesh.uv.ToList();
            var on = at.Select(p => toCar.MultiplyPoint3x4(p).ToRules()).ToArray();
            var old = mesh.GetTriangles(0);
            var sides = new List<int>(old.Length);
            for (int i = 0; i < old.Length; i += 3)
                if (!CopCar.IsSide(on[old[i]], on[old[i + 1]], on[old[i + 2]])) sides.AddRange(new[] { old[i], old[i + 1], old[i + 2] });
            Vector2 outer = Paint(CopCar.Black), inner = Paint(CopCar.Roof);
            foreach (int side in new[] { -1, 1 })
                foreach (var p in CopCar.Panels())
                {
                    float x = side * CopCar.Side;
                    var corners = new[] { new Vector3(x, p.LowBack, p.Back), new Vector3(x, p.LowFront, p.Front), new Vector3(x, p.HighFront, p.Front), new Vector3(x, p.HighBack, p.Back) };
                    Quad(corners, Vector3.right * side, outer);
                    Quad(corners.Select(c => c - Vector3.right * side * 0.004f).ToArray(), Vector3.left * side, inner);
                }
            int[] glass = null;
            if (mesh.subMeshCount > 1)
            {
                // Whatever's only there to be seen from inside faces that way too, or it'd be a mirror.
                int count = mesh.GetTriangles(1).Length;
                glass = CopCar.BothSides(mesh.GetTriangles(1), i => on[i]);
                for (int i = count; i < glass.Length; i++)
                {
                    int was = glass[i];
                    glass[i] = at.Count;
                    at.Add(at[was]);
                    normals.Add(-normals[was]);
                    uv.Add(uv[was]);
                }
            }
            var open = Instantiate(mesh);
            open.name = mesh.name + " with an inside";
            open.SetVertices(at);
            open.SetNormals(normals);
            open.SetUVs(0, uv);
            open.SetTriangles(sides, 0);
            if (glass != null) open.SetTriangles(glass, 1);
            open.RecalculateBounds();
            return open;

            void Quad(Vector3[] corners, Vector3 way, Vector2 color)
            {
                int first = at.Count;
                foreach (var corner in corners)
                {
                    at.Add(fromCar.MultiplyPoint3x4(corner));
                    normals.Add(fromCar.MultiplyVector(way).normalized);
                    uv.Add(color);
                }
                Face(sides, at, normals, first);
            }
        }

        /// <summary>Two triangles that can be seen from the side the normal's on.</summary>
        static void Face(List<int> triangles, List<Vector3> at, List<Vector3> normals, int first)
        {
            bool turned = Vector3.Dot(Vector3.Cross(at[first + 1] - at[first], at[first + 2] - at[first]), normals[first]) < 0;
            triangles.AddRange(turned ? new[] { first, first + 2, first + 1, first, first + 3, first + 2 } : new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
        }

        static Mesh Furnish()
        {
            var (at, normals, uv, triangles) = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<int>());
            foreach (var block in CopCar.Inside)
                for (int axis = 0; axis < 3; axis++)
                    foreach (int side in new[] { -1, 1 })
                    {
                        Vector3 half = block.Size.ToUnity() / 2, way = Vector3.zero, up = Vector3.zero, across = Vector3.zero;
                        (way[axis], up[(axis + 1) % 3], across[(axis + 2) % 3]) = (side, half[(axis + 1) % 3], half[(axis + 2) % 3]);
                        var middle = block.Middle.ToUnity() + way * half[axis];
                        int first = at.Count;
                        at.AddRange(new[] { middle - up - across, middle + up - across, middle + up + across, middle - up + across });
                        for (int i = 0; i < 4; i++)
                        {
                            normals.Add(way);
                            uv.Add(Paint(block.Color));
                        }
                        Face(triangles, at, normals, first);
                    }
            var mesh = new Mesh { name = "Inside of a police car" };
            mesh.SetVertices(at);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
