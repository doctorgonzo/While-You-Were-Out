using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// No step on snek. The picture is a photo of a real painted sign. It hangs on walls as a poster, and flies over the
    /// storage lot as a flag that's far too big.
    /// </summary>
    public sealed class SnekFlag : MonoBehaviour
    {
        public const float Wide = 5, Middle = PoleHeight - 0.3f - High / 2;
        const float High = 4, PoleHeight = 10, PoleThick = 0.14f;
        const int Across = 24, Up = 8;

        static Material Picture()
        {
            var picture = Resources.Load<Texture2D>("Prototype/snek");
            var plain = Look.Material(Color.white);
            return picture ? Look.Picture(picture, plain) : plain;
        }

        /// <summary>A poster on a wall, facing out from it.</summary>
        public static void Hang(Transform root, Vector3 size)
        {
            Look.Box("Paper", root, Vector3.forward * size.z / 2, size, new Color(0.9f, 0.88f, 0.82f), collides: false);
            var (wide, high) = (size.x / 2, size.y / 2);
            // Whoever's looking at it has the wall's right on their left.
            var mesh = new Mesh
            {
                name = "Snek",
                vertices = new[] { new Vector3(wide, -high), new Vector3(-wide, -high), new Vector3(wide, high), new Vector3(-wide, high) },
                normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one },
                triangles = new[] { 0, 2, 1, 1, 2, 3 },
            };
            Show("Snek", root, mesh).localPosition = Vector3.forward * (size.z + 0.002f);
        }

        /// <summary>A pole at this spot, with the flag flying east off the top of it.</summary>
        public static void Raise(Transform parent, Vector3 at)
        {
            var pole = new GameObject("Snek flag").transform;
            pole.SetParent(parent, false);
            pole.localPosition = at;
            // Boxes to bump into, that only show if there's no model.
            var steel = new Color(0.62f, 0.64f, 0.67f);
            bool boxes = !HouseView.Model("flagpole");
            if (!boxes) HouseView.AddModel(HouseView.Model("flagpole"), pole, Vector3.zero, steel);
            Look.Box("Base", pole, new Vector3(0, 0.15f, 0), new Vector3(0.6f, 0.3f, 0.6f), new Color(0.42f, 0.42f, 0.4f)).GetComponent<Renderer>().enabled = boxes;
            Look.Box("Pole", pole, new Vector3(0, PoleHeight / 2, 0), new Vector3(PoleThick, PoleHeight, PoleThick), steel).GetComponent<Renderer>().enabled = boxes;
            if (boxes) Look.Box("Knob", pole, new Vector3(0, PoleHeight + 0.1f, 0), Vector3.one * 0.26f, new Color(0.8f, 0.62f, 0.2f), collides: false);

            const int row = Across + 1, side = row * (Up + 1);
            var uv = new Vector2[side * 2];
            var triangles = new int[Across * Up * 12];
            for (int y = 0; y <= Up; y++)
                for (int x = 0; x <= Across; x++)
                {
                    // The words read the right way round from both sides, which a real flag's wouldn't.
                    uv[y * row + x] = new Vector2(x / (float)Across, y / (float)Up);
                    uv[side + y * row + x] = new Vector2(1 - x / (float)Across, y / (float)Up);
                }
            int t = 0;
            for (int y = 0; y < Up; y++)
                for (int x = 0; x < Across; x++)
                {
                    int a = y * row + x, b = a + 1, c = a + row, d = c + 1;
                    foreach (int corner in new[] { a, c, b, b, c, d }) triangles[t++] = corner;
                    foreach (int corner in new[] { a, b, c, b, d, c }) triangles[t++] = side + corner;
                }
            var points = new Vector3[side * 2];
            Wave(points, 0);
            var mesh = new Mesh { name = "Snek flag", vertices = points, uv = uv, triangles = triangles };
            mesh.MarkDynamic();
            mesh.RecalculateNormals();
            mesh.bounds = new Bounds(new Vector3(Wide / 2, 0, 0), new Vector3(Wide + 0.5f, High + 1.5f, 2));
            var cloth = Show("Flag", pole, mesh);
            cloth.localPosition = new Vector3(PoleThick / 2, Middle, 0);
            var flag = cloth.gameObject.AddComponent<SnekFlag>();
            (flag._mesh, flag._points, flag._renderer) = (mesh, points, cloth.GetComponent<Renderer>());
            // Loud enough to hear from the ground, and gone by the time you're down the street.
            var flapping = Sounds.Loop("flag_flap_loop", pole, new Vector3(Wide / 2, Middle, 0));
            (flapping.minDistance, flapping.maxDistance) = (6, 26);
            flapping.Play();
            flag.Swap(); // real cloth, starting from the ripple's shape
        }

        static Transform Show(string name, Transform parent, Mesh mesh)
        {
            var shown = new GameObject(name);
            shown.transform.SetParent(parent, false);
            shown.AddComponent<MeshFilter>().sharedMesh = mesh;
            shown.AddComponent<MeshRenderer>().sharedMaterial = Picture();
            return shown.transform;
        }

        Mesh _mesh;
        Vector3[] _points;
        Renderer _renderer;

        float _nextTap;

        void Update()
        {
            if (Time.time >= _nextTap)
            {
                if (_nextTap > 0) Sounds.PlayVaried("flag_rope", transform.parent.position + Vector3.up * 3);
                _nextTap = Time.time + Random.Range(4f, 13f);
            }
            if (_cloth)
            {
                Blow();
                return;
            }
            if (!_renderer.isVisible) return;
            Wave(_points, Time.time);
            _mesh.vertices = _points;
            _mesh.RecalculateNormals();
        }

        void OnDestroy()
        {
            Destroy(_mesh);
            DropCloth();
        }

        // How it flies: simulated cloth. The ripple is the shape it starts from, and a dev key in the editor goes back to it.

        Cloth _cloth;
        SkinnedMeshRenderer _skin;
        Mesh _front, _back;
        Vector3[] _backPoints;

        public bool IsCloth => _cloth;

        /// <summary>Between the ripple and real cloth, starting from the shape it's in.</summary>
        public void Swap()
        {
            if (_cloth) DropCloth();
            else MakeCloth();
            _renderer.enabled = !_cloth;
        }

        void MakeCloth()
        {
            int side = _points.Length / 2, half = _mesh.triangles.Length / 2;
            var (front, back) = (new int[half], new int[half]);
            // Each square is two triangles for one side, then two for the other.
            var both = _mesh.triangles;
            for (int i = 0; i < half; i++)
            {
                int square = i / 6 * 12 + i % 6;
                (front[i], back[i]) = (both[square], both[square + 6] - side);
            }
            var uv = _mesh.uv;
            _backPoints = _points[..side];
            _front = new Mesh { name = "Snek cloth", vertices = _backPoints, uv = uv[..side], triangles = front };
            _back = new Mesh { name = "Snek cloth back", vertices = _backPoints, uv = uv[side..], triangles = back };
            _back.MarkDynamic();
            _front.RecalculateNormals();
            _front.RecalculateBounds();
            // It can blow anywhere within its own length of the pole.
            var reach = new Bounds(Vector3.zero, new Vector3(Wide * 2 + 1, High + Wide * 2, Wide * 2 + 1));
            _back.bounds = reach;

            var skin = _skin = new GameObject("Cloth").AddComponent<SkinnedMeshRenderer>();
            skin.transform.SetParent(transform, false);
            (skin.sharedMesh, skin.sharedMaterial, skin.localBounds) = (_front, _renderer.sharedMaterial, reach);
            Show("Back", skin.transform, _back);

            _cloth = skin.gameObject.AddComponent<Cloth>();
            var held = _cloth.coefficients;
            var at = _cloth.vertices;
            for (int i = 0; i < held.Length; i++) held[i].maxDistance = at[i].x < 0.01f ? 0 : float.MaxValue; // only the edge at the pole is
            _cloth.coefficients = held;
            (_cloth.useGravity, _cloth.damping, _cloth.stretchingStiffness, _cloth.bendingStiffness) = (true, 0.12f, 1, 0.05f);
            (_cloth.clothSolverFrequency, _cloth.sleepThreshold) = (120, 0);
        }

        void DropCloth()
        {
            if (_cloth) Destroy(_cloth.gameObject);
            if (_front) Destroy(_front);
            if (_back) Destroy(_back);
            (_cloth, _front, _back) = (null, null, null);
        }

        /// <summary>The wind comes and goes, and wanders from side to side. That's what makes it flap.</summary>
        void Blow()
        {
            float t = Time.time, gust = Mathf.PerlinNoise(t * 0.35f, 3);
            float across = Mathf.Sin(t * 3.7f) * 9 + Mathf.Sin(t * 6.3f + 1) * 6 + (Mathf.PerlinNoise(t * 0.6f, 9) - 0.5f) * 14;
            _cloth.externalAcceleration = transform.TransformDirection(new Vector3(20 + gust * 22, 2, across));
            _cloth.randomAcceleration = new Vector3(3, 4, 12);
        }

        /// <summary>The back is a copy of wherever the cloth has got to.</summary>
        void LateUpdate()
        {
            if (!_cloth || !_skin.isVisible) return; // asking for the points makes a new list of them every time
            var now = _cloth.vertices;
            if (now.Length != _backPoints.Length) return;
            _back.vertices = now;
            _back.RecalculateNormals();
        }

        /// <summary>Held still at the pole, and flapping more the further out it goes. The far end sags a little.</summary>
        static void Wave(Vector3[] points, float time)
        {
            int side = points.Length / 2;
            for (int i = 0; i < side; i++)
            {
                float along = i % (Across + 1) / (float)Across, up = i / (Across + 1) / (float)Up;
                float sway = Mathf.Sin(along * 8 - time * 4.2f + up * 0.9f) * 0.34f + Mathf.Sin(along * 15 - time * 7.1f - up * 1.7f) * 0.09f;
                points[i] = points[side + i] = new Vector3(along * Wide, (up - 0.5f) * High - along * along * 0.35f, sway * Mathf.Sqrt(along));
            }
        }
    }
}
