using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Gas and smoke you can stand in. It keeps a little 3D picture of how full each tile is, eased so it rolls in and thins away,
    /// and Fog.shader looks through it. Lit by the room lamps and the nearest flashlight, so a beam shows where it cuts through. (Issue 25)
    /// </summary>
    public sealed class Fog : MonoBehaviour
    {
        const int PerTile = 4, Layers = 2; // texels to a tile across, and to a story up
        const float Edge = 0.7f; // meters over which it thins out to nothing at its edge
        const float Fills = 1.4f, Clears = 0.3f; // how fast a tile thickens, and thins out, each second

        /// <summary>
        /// Something pushed through it: a capsule from a to b, emptied out and swirled, that fills back in over its life. Anyone walking leaves a
        /// wake, a swing or a slammed door shoves it away, and a thrown brick leaves a tunnel. In the world, for every fog there is.
        /// </summary>
        struct Stir { public Vector3 A, B; public float Radius, Strength, Born, Life; }

        const int MostStirs = 16;
        static readonly List<Stir> _stirs = new List<Stir>();

        public static void Push(Vector3 a, Vector3 b, float radius, float strength, float life)
        {
            if (_stirs.Count >= MostStirs) _stirs.RemoveAt(0);
            _stirs.Add(new Stir { A = a, B = b, Radius = radius, Strength = strength, Born = Time.time, Life = life });
        }

        public static void Puff(Vector3 at, float radius, float strength = 1, float life = 2) => Push(at, at, radius, strength, life);

        /// <summary>Something in the house made this noise here. The big ones shove the smoke about.</summary>
        public static void Heard(string sound, Vector3 at)
        {
            var (radius, strength, life) = sound switch
            {
                "piano_crash" => (2.8f, 2.4f, 3.5f), // a shockwave
                "steel_door_slam" => (1.5f, 1.8f, 2.5f),
                "trapdoor_open" or "trapdoor_close" => (1.3f, 1.4f, 2.5f),
                "smash_glass" => (1.1f, 1.4f, 3f),
                "saw_through" => (1.2f, 1.2f, 3f),
                "door_open" or "door_close" or "vault_open" => (0.9f, 1.1f, 2f),
                "cans_swing" or "thud" => (0.8f, 0.9f, 1.8f),
                _ => (0f, 0f, 0f),
            };
            if (radius > 0) Puff(at, radius, strength, life);
        }

        readonly Vector4[] _stirA = new Vector4[MostStirs], _stirB = new Vector4[MostStirs];

        void ShowStirs()
        {
            var space = transform;
            _stirs.RemoveAll(s => Time.time - s.Born > s.Life);
            for (int i = 0; i < MostStirs; i++)
            {
                if (i >= _stirs.Count)
                {
                    (_stirA[i], _stirB[i]) = (Vector4.zero, Vector4.zero);
                    continue;
                }
                var s = _stirs[i];
                float age = (Time.time - s.Born) / s.Life;
                // It spreads out as it fills back in.
                float radius = s.Radius * (1 + 0.5f * age), strength = s.Strength * Mathf.Pow(1 - age, 1.5f);
                var (a, b) = (space.InverseTransformPoint(s.A), space.InverseTransformPoint(s.B));
                (_stirA[i], _stirB[i]) = (new Vector4(a.x, a.y, a.z, radius), new Vector4(b.x, b.y, b.z, strength));
            }
            _material.SetVectorArray("_StirA", _stirA);
            _material.SetVectorArray("_StirB", _stirB);
        }

        /// <summary>Every flashlight there is. The one nearest the eye lights the fog.</summary>
        static readonly HashSet<Light> Flashlights = new HashSet<Light>();

        public static void AddFlashlight(Light light)
        {
            Flashlights.RemoveWhere(l => !l); // whoever had those has gone
            Flashlights.Add(light);
        }

        static Material _shared;
        Material _material;
        Texture3D _fill;
        Color32[] _texels;
        float[] _gas, _smoke, _inward;
        int _x0, _z0, _wide, _deep, _stories;
        MeshRenderer _renderer;
        Mesh _box;
        bool _any;
        readonly Vector4[] _lights = new Vector4[8], _lightColors = new Vector4[8];

        public static Fog Make(Transform inside, HouseLayout house)
        {
            int x0 = int.MaxValue, z0 = int.MaxValue, x1 = int.MinValue, z1 = int.MinValue, top = 0;
            foreach (var t in house.Rooms)
                (x0, z0, x1, z1, top) = (Mathf.Min(x0, t.X), Mathf.Min(z0, t.Z), Mathf.Max(x1, t.X), Mathf.Max(z1, t.Z), Mathf.Max(top, t.Y));
            if (x0 > x1) return null;
            var fog = new GameObject("Fog").AddComponent<Fog>();
            fog.transform.SetParent(inside, false);
            // A tile of room round the edge, so it fades at the walls instead of stopping.
            (fog._x0, fog._z0, fog._wide, fog._deep, fog._stories) = (x0 - 1, z0 - 1, x1 - x0 + 3, z1 - z0 + 3, top + 1);
            fog.Build();
            return fog;
        }

        void Build()
        {
            int w = _wide * PerTile, h = _stories * Layers, d = _deep * PerTile;
            _fill = new Texture3D(w, h, d, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Fog" };
            _texels = new Color32[w * h * d];
            _gas = new float[_wide * _stories * _deep];
            _smoke = new float[_gas.Length];
            _inward = new float[w * d];
            _fill.SetPixels32(_texels);
            _fill.Apply(false);

            if (!_shared) _shared = new Material(Resources.Load<Shader>("Prototype/Fog"));
            _material = new Material(_shared);
            float story = HouseLayout.StoryHeight;
            var low = new Vector3(_x0, 0, _z0);
            var size = new Vector3(_wide, _stories * story, _deep);
            _material.SetTexture("_Fill", _fill);
            _material.SetVector("_Low", low);
            _material.SetVector("_Size", size);
            _material.SetVector("_Stories", new Vector4(_stories, story, 0, 0));

            _box = MakeBox(low, low + size);
            gameObject.AddComponent<MeshFilter>().sharedMesh = _box;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
        }

        static Mesh MakeBox(Vector3 a, Vector3 b)
        {
            var mesh = new Mesh { name = "Fog" };
            var corners = new Vector3[8];
            for (int i = 0; i < 8; i++) corners[i] = new Vector3((i & 1) == 0 ? a.x : b.x, (i & 2) == 0 ? a.y : b.y, (i & 4) == 0 ? a.z : b.z);
            mesh.vertices = corners;
            // Facing out. The shader draws the far side, so it's there even from inside.
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };
            mesh.bounds = new Bounds((a + b) / 2, b - a + Vector3.one);
            return mesh;
        }

        int Cell(Tile t) => t.X - _x0 < 0 || t.X - _x0 >= _wide || t.Z - _z0 < 0 || t.Z - _z0 >= _deep || t.Y < 0 || t.Y >= _stories ? -1 : ((t.Y * _deep) + t.Z - _z0) * _wide + t.X - _x0;

        readonly HashSet<int> _gasNow = new HashSet<int>(), _smokeNow = new HashSet<int>();

        /// <summary>Where there's gas and smoke right now. Call it every frame, with nothing when there isn't any.</summary>
        public void Show(IEnumerable<Tile> gas, IEnumerable<Tile> smoke, float dt)
        {
            _gasNow.Clear();
            _smokeNow.Clear();
            foreach (var t in gas) if (Cell(t) is int c and >= 0) _gasNow.Add(c);
            foreach (var t in smoke) if (Cell(t) is int c and >= 0) _smokeNow.Add(c);
            if (!_any && _gasNow.Count == 0 && _smokeNow.Count == 0) return;

            bool any = false;
            for (int i = 0; i < _gas.Length; i++)
            {
                _gas[i] = Mathf.MoveTowards(_gas[i], _gasNow.Contains(i) ? 1 : 0, (_gasNow.Contains(i) ? Fills : Clears) * dt);
                _smoke[i] = Mathf.MoveTowards(_smoke[i], _smokeNow.Contains(i) ? 1 : 0, (_smokeNow.Contains(i) ? Fills : Clears) * dt);
                any |= _gas[i] > 0 || _smoke[i] > 0;
            }
            _any = any;
            _renderer.enabled = any;
            if (!any) return;

            int w = _wide * PerTile, h = _stories * Layers, d = _deep * PerTile;
            for (int y = 0; y < _stories; y++)
            {
                // How far in from its edge each spot is, so it thins out smoothly there instead of stopping at a tile's side.
                // Only ever measured inside it, so nothing leaks through a wall into the room next door.
                float cell = 1f / PerTile;
                for (int z = 0; z < d; z++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = (y * _deep + z / PerTile) * _wide + x / PerTile;
                        _inward[z * w + x] = _gas[i] > 0 || _smoke[i] > 0 ? 99 : 0;
                    }
                for (int z = 0; z < d; z++)
                    for (int x = 0; x < w; x++)
                    {
                        ref float v = ref _inward[z * w + x];
                        if (v == 0) continue;
                        if (x > 0) v = Mathf.Min(v, _inward[z * w + x - 1] + cell);
                        if (z > 0) v = Mathf.Min(v, _inward[(z - 1) * w + x] + cell);
                        if (x > 0 && z > 0) v = Mathf.Min(v, _inward[(z - 1) * w + x - 1] + cell * 1.414f);
                        if (x < w - 1 && z > 0) v = Mathf.Min(v, _inward[(z - 1) * w + x + 1] + cell * 1.414f);
                        if (x == 0 || z == 0) v = Mathf.Min(v, cell / 2);
                    }
                for (int z = d - 1; z >= 0; z--)
                    for (int x = w - 1; x >= 0; x--)
                    {
                        ref float v = ref _inward[z * w + x];
                        if (v == 0) continue;
                        if (x < w - 1) v = Mathf.Min(v, _inward[z * w + x + 1] + cell);
                        if (z < d - 1) v = Mathf.Min(v, _inward[(z + 1) * w + x] + cell);
                        if (x < w - 1 && z < d - 1) v = Mathf.Min(v, _inward[(z + 1) * w + x + 1] + cell * 1.414f);
                        if (x > 0 && z < d - 1) v = Mathf.Min(v, _inward[(z + 1) * w + x - 1] + cell * 1.414f);
                        if (x == w - 1 || z == d - 1) v = Mathf.Min(v, cell / 2);
                    }
                for (int z = 0; z < d; z++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = (y * _deep + z / PerTile) * _wide + x / PerTile;
                        // An empty spot right next to it reads half a cell in, so the edge is soft between the texels too.
                        float inward = _inward[z * w + x];
                        var c = new Color32((byte)(_gas[i] * 255), (byte)(_smoke[i] * 255), (byte)(Mathf.Clamp01((inward - cell / 2) / Edge) * 255), 0);
                        for (int ly = 0; ly < Layers; ly++) _texels[(z * h + y * Layers + ly) * w + x] = c;
                    }
            }
            _fill.SetPixels32(_texels);
            _fill.Apply(false);
            Light();
        }

        /// <summary>Is the fog anywhere at all.</summary>
        public bool Any => _any;

        void Light()
        {
            var space = transform;
            _material.SetFloat("_Clock", Time.time);
            _material.SetVector("_Ambient", RenderSettings.ambientLight);
            var eye = Camera.main ? Camera.main.transform.position : space.position;

            // The nearest lit flashlight.
            Light beam = null;
            float best = float.MaxValue;
            foreach (var torch in Flashlights)
            {
                if (!torch || !torch.isActiveAndEnabled || torch.intensity <= 0) continue;
                float far = (torch.transform.position - eye).sqrMagnitude;
                if (far < best) (beam, best) = (torch, far);
            }
            if (beam)
            {
                var at = space.InverseTransformPoint(beam.transform.position);
                var way = space.InverseTransformDirection(beam.transform.forward).normalized;
                _material.SetVector("_LampAt", new Vector4(at.x, at.y, at.z, 1));
                _material.SetVector("_LampWay", new Vector4(way.x, way.y, way.z, Mathf.Cos(beam.spotAngle * 0.5f * Mathf.Deg2Rad)));
                var c = beam.color * Mathf.Min(beam.intensity, 4) * 0.6f;
                _material.SetVector("_LampColor", new Vector4(c.r, c.g, c.b, 0));
            }
            else _material.SetVector("_LampAt", Vector4.zero);

            // The eight lit lamps nearest the eye.
            _near.Clear();
            foreach (var lamp in GetComponentsInParentLamps())
                if (lamp && lamp.isActiveAndEnabled && lamp.intensity > 0 && lamp.type != LightType.Directional && !Flashlights.Contains(lamp)) _near.Add(lamp);
            _near.Sort((a, b) => (a.transform.position - eye).sqrMagnitude.CompareTo((b.transform.position - eye).sqrMagnitude));
            for (int i = 0; i < 8; i++)
            {
                if (i < _near.Count)
                {
                    var at = space.InverseTransformPoint(_near[i].transform.position);
                    var c = _near[i].color * Mathf.Min(_near[i].intensity, 3) * 0.35f;
                    (_lights[i], _lightColors[i]) = (new Vector4(at.x, at.y, at.z, _near[i].range), new Vector4(c.r, c.g, c.b, 0));
                }
                else (_lights[i], _lightColors[i]) = (Vector4.zero, Vector4.zero);
            }
            _material.SetVectorArray("_Lights", _lights);
            ShowStirs();
            _material.SetVectorArray("_LightColors", _lightColors);
        }

        readonly List<Light> _near = new List<Light>();
        Light[] _lamps;
        float _lampsAt = -1;

        /// <summary>The house's own lamps. Looked for now and then, since lamps come and go when it's rebuilt.</summary>
        Light[] GetComponentsInParentLamps()
        {
            if (_lamps == null || Time.time - _lampsAt > 2)
            {
                _lamps = transform.parent ? transform.parent.parent ? transform.parent.parent.GetComponentsInChildren<Light>() : transform.parent.GetComponentsInChildren<Light>() : new Light[0];
                _lampsAt = Time.time;
            }
            return _lamps;
        }

        void OnDestroy()
        {
            if (_fill) Destroy(_fill);
            if (_material) Destroy(_material);
            if (_box) Destroy(_box);
        }
    }
}
