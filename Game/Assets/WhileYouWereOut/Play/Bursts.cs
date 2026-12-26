using System.Collections.Generic;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Something that goes off in your face: a skunk's cloud, or a glitter bomb. It's drawn like the mist off a spray can, one flat square
    /// to a bit, all in one mesh. Where each bit is comes straight from how long it's been, so there's nothing to keep track of.
    /// </summary>
    public sealed class Burst : MonoBehaviour
    {
        struct Bit
        {
            public Vector3 From, Way; // way is meters a second as it leaves
            public float Born, Life, Size, Turn, Spin, Reach; // reach is how far it can go sideways before there's a wall
            public Color Color;
        }

        const float GasDrag = 2.2f, GasRises = 0.07f, SprayedFor = 0.5f;
        const float GlitterDrag = 2.5f, GlitterFalls = 0.7f, GlitterLies = 25; // it gets everywhere, and it stays there

        static readonly Color[] Glitters =
        {
            new Color(1, 0.78f, 0.25f), new Color(0.9f, 0.92f, 1), new Color(1, 0.3f, 0.65f), new Color(0.3f, 0.75f, 1), new Color(0.6f, 0.4f, 1), new Color(0.35f, 1, 0.6f),
        };
        static readonly RaycastHit[] _hits = new RaycastHit[16];

        readonly List<Vector3> _corners = new List<Vector3>(), _normals = new List<Vector3>();
        readonly List<Vector2> _uvs = new List<Vector2>();
        readonly List<Color> _colors = new List<Color>();
        readonly List<int> _triangles = new List<int>();
        Bit[] _bits;
        Transform _with;
        Mesh _mesh;
        Material _material;
        float _floor, _began, _ends;
        bool _glitter;

        /// <summary>What a skunk does when you don't take the hint. It goes when what it's with does.</summary>
        public static void Skunk(Transform with, Vector3 at, Vector3 way)
        {
            var bits = new Bit[Settings.Quality == Settings.Detail.Low ? 18 : 36];
            for (int i = 0; i < bits.Length; i++)
                bits[i] = new Bit
                {
                    From = at + Random.insideUnitSphere * 0.03f,
                    Way = (way + Random.insideUnitSphere * 0.4f + Vector3.up * 0.25f) * Random.Range(2.2f, 6f),
                    Born = SprayedFor * i / bits.Length, Life = Random.Range(3.5f, 6f), Size = Random.Range(0.45f, 0.85f),
                    Turn = Random.value * 360, Spin = Random.Range(-25f, 25f), Reach = float.MaxValue,
                    Color = Color.Lerp(new Color(0.62f, 0.72f, 0.16f), new Color(0.42f, 0.55f, 0.1f), Random.value),
                };
            Make("Skunk spray", with, bits, false, at.y);
        }

        /// <summary>A wall that isn't there any more.</summary>
        public static void Dust(Transform with, Vector3 at, Vector3 way)
        {
            var bits = new Bit[Settings.Quality == Settings.Detail.Low ? 24 : 48];
            for (int i = 0; i < bits.Length; i++)
                bits[i] = new Bit
                {
                    From = at + Vector3.Scale(Random.insideUnitSphere, new Vector3(1.6f, 1.4f, 0.4f)),
                    Way = (way * (Random.value < 0.5f ? -1 : 1) + Random.insideUnitSphere * 0.7f + Vector3.up * 0.3f) * Random.Range(2f, 9f),
                    Born = Random.value * 0.15f, Life = Random.Range(4f, 8f), Size = Random.Range(0.9f, 2.2f),
                    Turn = Random.value * 360, Spin = Random.Range(-20f, 20f), Reach = float.MaxValue,
                    Color = Color.Lerp(new Color(0.55f, 0.52f, 0.48f), new Color(0.3f, 0.29f, 0.28f), Random.value),
                };
            Make("Dust", with, bits, false, 0);
        }

        /// <summary>A glitter bomb going off, over a floor that high up.</summary>
        public static void Glitter(Transform with, Vector3 at, Vector3 way, float floor)
        {
            var bits = new Bit[Settings.Quality == Settings.Detail.Low ? 160 : 420];
            for (int i = 0; i < bits.Length; i++)
            {
                var out_ = way * Random.Range(0.3f, 3f) + Random.insideUnitSphere * 1.8f + Vector3.up * Random.Range(0.8f, 3.6f);
                bits[i] = new Bit
                {
                    From = at + Random.insideUnitSphere * 0.05f, Way = out_, Born = Random.value * 0.06f, Life = GlitterLies * Random.Range(0.7f, 1f),
                    Size = Random.Range(0.004f, 0.009f), Turn = Random.value * 360, Spin = Random.Range(200f, 700f) * (Random.value < 0.5f ? -1 : 1),
                    Reach = Room(at, out_), Color = Glitters[Random.Range(0, Glitters.Length)],
                };
            }
            Make("Glitter", with, bits, true, floor);
        }

        /// <summary>How far it is to a wall that way. People don't stop glitter.</summary>
        static float Room(Vector3 at, Vector3 way)
        {
            way.y = 0;
            float far = way.magnitude / GlitterDrag, room = far;
            if (far < 0.01f) return far;
            int hit = Physics.RaycastNonAlloc(at, way, _hits, far, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hit; i++)
                if (!(_hits[i].collider is CharacterController)) room = Mathf.Min(room, Mathf.Max(0, _hits[i].distance - 0.02f));
            return room;
        }

        static void Make(string name, Transform with, Bit[] bits, bool glitter, float floor)
        {
            var shader = Resources.Load<Shader>("Prototype/Spray");
            if (!shader) return;
            var burst = new GameObject(name).AddComponent<Burst>();
            (burst._with, burst._bits, burst._glitter, burst._floor, burst._began) = (with, bits, glitter, floor, Time.time);
            foreach (var bit in bits) burst._ends = Mathf.Max(burst._ends, bit.Born + bit.Life);
            burst._mesh = new Mesh { name = name };
            burst._mesh.MarkDynamic();
            burst._material = new Material(shader) { name = name, renderQueue = 3010 };
            if (!glitter) burst._material.mainTexture = ModelSet.Current.Paint("spray_puff");
            burst.gameObject.AddComponent<MeshFilter>().sharedMesh = burst._mesh;
            var renderer = burst.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = burst._material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void LateUpdate()
        {
            float now = Time.time - _began;
            if (!_with || now > _ends)
            {
                Destroy(gameObject);
                return;
            }
            var eyes = Camera.main;
            if (!eyes) return;
            _corners.Clear(); _normals.Clear(); _uvs.Clear(); _colors.Clear(); _triangles.Clear();
            var eye = eyes.transform;
            foreach (var bit in _bits)
            {
                float t = now - bit.Born;
                if (t < 0 || t >= bit.Life) continue;
                if (_glitter) Flake(bit, t, eye);
                else Puff(bit, t, eye);
            }
            _mesh.Clear();
            _mesh.SetVertices(_corners);
            _mesh.SetNormals(_normals);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_triangles, 0);
        }

        /// <summary>A jet that slows right down, swells up, and hangs there.</summary>
        void Puff(in Bit bit, float t, Transform eye)
        {
            var at = bit.From + bit.Way * ((1 - Mathf.Exp(-GasDrag * t)) / GasDrag) + Vector3.up * GasRises * t;
            float half = Mathf.Lerp(0.05f, bit.Size, 1 - Mathf.Exp(-1.6f * t));
            at.y = Mathf.Max(at.y, _floor);
            var color = bit.Color;
            // It thins out as it goes, and never pops as it goes past your nose.
            color.a = 0.42f * Mathf.Clamp01(t / 0.08f) * Mathf.Pow(1 - t / bit.Life, 1.3f) * Mathf.InverseLerp(0.1f, 0.6f, Vector3.Distance(at, eye.position));
            var turn = Quaternion.AngleAxis(bit.Turn + bit.Spin * t, eye.forward);
            Square(at, turn * eye.right * half, turn * eye.up * half, ((eye.position - at).normalized + Vector3.up).normalized, color);
        }

        /// <summary>It bursts out, flutters down, and lies there catching the light.</summary>
        void Flake(in Bit bit, float t, Transform eye)
        {
            var at = At(bit, t);
            bool down = at.y <= _floor;
            if (down) at.y = _floor + 0.004f + 0.004f * (bit.Turn / 360); // not all quite level, so they don't flicker
            var toEye = (eye.position - at).normalized;
            float spin = bit.Turn + bit.Spin * t;
            float half = bit.Size * Mathf.Clamp01((bit.Life - t) / 2);
            Vector3 right, up;
            if (down)
            {
                var flat = Quaternion.Euler(0, bit.Turn, 0);
                (right, up) = (flat * Vector3.right, flat * Vector3.forward);
                // On the floor they only wink when you move.
                spin = bit.Turn + Vector3.Dot(eye.position, new Vector3(1, 0.6f, 0.8f)) * 260;
            }
            else
            {
                var tumble = Quaternion.AngleAxis(bit.Turn, eye.forward);
                (right, up) = (tumble * eye.right, tumble * eye.up * Mathf.Max(0.15f, Mathf.Abs(Mathf.Cos(spin * Mathf.Deg2Rad))));
            }
            float wink = Mathf.Pow(Mathf.Abs(Mathf.Sin(spin * Mathf.Deg2Rad)), 20);
            var color = Color.Lerp(bit.Color, Color.white, wink * 0.6f) * (0.7f + 5 * wink);
            color.a = 1;
            Square(at, right * half, up * half, (toEye + Vector3.up).normalized, color);
        }

        static Vector3 At(in Bit bit, float t)
        {
            float gone = (1 - Mathf.Exp(-GlitterDrag * t)) / GlitterDrag;
            var across = Vector3.ClampMagnitude(new Vector3(bit.Way.x, 0, bit.Way.z) * gone, bit.Reach);
            return bit.From + across + Vector3.up * ((bit.Way.y + GlitterFalls) * gone - GlitterFalls * t);
        }

        void Square(Vector3 at, Vector3 right, Vector3 up, Vector3 normal, Color color)
        {
            int first = _corners.Count;
            for (int i = 0; i < 4; i++)
            {
                _corners.Add(at + right * (i % 2 * 2 - 1) + up * (i / 2 * 2 - 1));
                _normals.Add(normal);
                _uvs.Add(new Vector2(i % 2, i / 2));
                _colors.Add(color);
            }
            _triangles.Add(first); _triangles.Add(first + 2); _triangles.Add(first + 1);
            _triangles.Add(first + 1); _triangles.Add(first + 2); _triangles.Add(first + 3);
        }

        void OnDestroy()
        {
            if (_mesh) Destroy(_mesh);
            if (_material) Destroy(_material);
        }
    }
}
