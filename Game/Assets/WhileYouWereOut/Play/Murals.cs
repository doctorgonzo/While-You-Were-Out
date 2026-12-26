using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Whoever keeps track of the graffiti. In the game, that's the server.</summary>
    public interface IPaintServer
    {
        System.Threading.Tasks.Task<(int version, List<Tag> tags)> ReadGraffiti();
        System.Threading.Tasks.Task<(Tag tag, float takes)> StartGraffiti(Tag want);
        System.Threading.Tasks.Task StopGraffiti();
        System.Threading.Tasks.Task<(Tag tag, long[] covered)> FinishGraffiti();
        System.Threading.Tasks.Task CleanGraffiti(long id);
        System.Threading.Tasks.Task RefreshPurse();
    }

    /// <summary>One piece on a wall, all of it or as much as there is so far.</summary>
    public sealed class Mural
    {
        const float Off = 0.012f; // out from the wall
        static readonly int Progress = Shader.PropertyToID("_Progress"), Reveal = Shader.PropertyToID("_Reveal"), Tint = Shader.PropertyToID("_Color");

        public readonly Tag Tag;
        public readonly GameObject Root;
        readonly Material _material;

        public Mural(Tag tag, Transform street, Neighborhood.Lot lot, Mesh sheet, Shader shader)
        {
            Tag = tag;
            var what = Graffiti.Pieces[tag.Piece];
            Root = new GameObject("Graffiti, " + what.Name);
            Root.transform.SetParent(street, false);
            var turn = Quaternion.Euler(0, tag.Yaw, 0);
            var at = tag.At.ToUnity() + turn * Vector3.forward * Off;
            if (lot != null) (at, turn) = (lot.ToStreet(at), Quaternion.Euler(0, lot.Yaw, 0) * turn);
            else at += new Vector3(StorageLot.Middle(Graffiti.Storage - tag.Lot).X, 0, StorageLot.Middle(Graffiti.Storage - tag.Lot).Y);
            Root.transform.SetLocalPositionAndRotation(at, turn);
            Root.transform.localScale = new Vector3(tag.Width, tag.Height, 1);
            Root.AddComponent<MeshFilter>().sharedMesh = sheet;
            _material = new Material(shader) { name = "Graffiti", mainTexture = ModelSet.Current.Paint(what.Model) };
            if (ModelSet.Current.Paint(what.Model + "_reveal") is { } order) _material.SetTexture(Reveal, order);
            var renderer = Root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public float Done { set => _material.SetFloat(Progress, value); }
        public Color Color { set => _material.SetColor(Tint, value); }
        public bool On { set { if (Root && Root.activeSelf != value) Root.SetActive(value); } }

        public void Remove()
        {
            if (Root) UnityEngine.Object.Destroy(Root);
            if (_material) UnityEngine.Object.Destroy(_material);
        }
    }

    /// <summary>The mist where the paint meets the wall.</summary>
    public sealed class SprayMist
    {
        const int Most = 14;
        const float Lives = 0.55f;
        readonly (Vector3 at, Vector3 way, float born)[] _puffs = new (Vector3, Vector3, float)[Most];
        readonly GameObject _root;
        readonly Mesh _mesh = new Mesh { name = "Spray mist" };
        readonly Material _material;
        readonly List<Vector3> _corners = new List<Vector3>(), _normals = new List<Vector3>();
        readonly List<Vector2> _uvs = new List<Vector2>();
        readonly List<Color> _colors = new List<Color>();
        readonly List<int> _triangles = new List<int>();
        float _next;
        int _last;

        public SprayMist(Shader shader)
        {
            for (int i = 0; i < Most; i++) _puffs[i].born = -99;
            _root = new GameObject("Spray mist");
            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _material = new Material(shader) { name = "Spray mist", mainTexture = ModelSet.Current.Paint("spray_puff"), renderQueue = 3010 };
            var renderer = _root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>At is where the paint's landing, in the world, or null to let what's in the air settle.</summary>
        public void Run(Vector3? at, Vector3 outward, Color color, Camera eyes)
        {
            if (!_root) return;
            if (at is { } landing && Time.time >= _next)
            {
                _next = Time.time + Lives / Most;
                _last = (_last + 1) % Most;
                _puffs[_last] = (landing + UnityEngine.Random.insideUnitSphere * 0.05f, outward * 0.25f + UnityEngine.Random.insideUnitSphere * 0.15f + Vector3.up * 0.05f, Time.time);
            }
            _corners.Clear(); _normals.Clear(); _uvs.Clear(); _colors.Clear(); _triangles.Clear();
            Vector3 right = eyes ? eyes.transform.right : Vector3.right, up = eyes ? eyes.transform.up : Vector3.up;
            foreach (var (from, way, born) in _puffs)
            {
                float age = (Time.time - born) / Lives;
                if (age is < 0 or >= 1) continue;
                float half = Mathf.Lerp(0.05f, 0.19f, age);
                var middle = from + way * age * Lives;
                int first = _corners.Count;
                color.a = 0.4f * (1 - age);
                for (int i = 0; i < 4; i++)
                {
                    float x = i % 2 * 2 - 1, y = i / 2 * 2 - 1;
                    _corners.Add(middle + (right * x + up * y) * half);
                    _normals.Add(outward);
                    _uvs.Add(new Vector2(i % 2, i / 2));
                    _colors.Add(color);
                }
                foreach (int corner in new[] { 0, 2, 1, 1, 2, 3 }) _triangles.Add(first + corner);
            }
            _mesh.Clear();
            _mesh.SetVertices(_corners);
            _mesh.SetNormals(_normals);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_triangles, 0);
        }

        public void Remove()
        {
            if (_root) UnityEngine.Object.Destroy(_root);
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_material);
        }
    }

    /// <summary>Everything that's been sprayed on the street, as the server has it, and whoever else is spraying something right now. (0.8.10)</summary>
    public sealed class Murals : MonoBehaviour
    {
        const float LookEvery = 0.25f, Far = 90;

        readonly Dictionary<long, Mural> _up = new Dictionary<long, Mural>();

        /// <summary>Somebody else with their can going.</summary>
        sealed class Going
        {
            public Mural Mural;
            public SprayMist Mist;
            public AudioSource Hiss;
            public float So, Takes, Heard;
        }

        readonly Dictionary<int, Going> _going = new Dictionary<int, Going>();
        Neighborhood _street;

        /// <summary>Stands still through a bad connection, so half a tag isn't gone because nothing was heard about it.</summary>
        float Told => _street.Passersby ? _street.Passersby.News.Now : Time.unscaledTime;
        IPaintServer _home;
        Mesh _sheet;
        Shader _shader;
        int _version = -1, _wanted;
        float _nextLook, _again = -1;
        bool _reading;
        Neighborhood.Lot _within;

        public Camera Eyes { get; set; }

        /// <summary>Your own can.</summary>
        public SprayCan Can { get; private set; }

        public IEnumerable<Tag> Tags => _up.Values.Select(m => m.Tag);

        public static Murals Open(Neighborhood street, IPaintServer home)
        {
            var murals = new GameObject("Graffiti").AddComponent<Murals>();
            murals.transform.SetParent(street.transform, false);
            (murals._street, murals._home) = (street, home);
            murals._shader = Resources.Load<Shader>("Prototype/Spray");
            murals._sheet = new Mesh { name = "Graffiti" };
            // It faces +Z, so whoever's looking at it has +X on their left.
            murals._sheet.SetVertices(new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f) });
            murals._sheet.SetUVs(0, new[] { new Vector2(1, 0), new Vector2(0, 0), new Vector2(1, 1), new Vector2(0, 1) });
            murals._sheet.SetNormals(Enumerable.Repeat(Vector3.forward, 4).ToArray());
            murals._sheet.SetColors(Enumerable.Repeat(Color.white, 4).ToArray());
            murals._sheet.SetTriangles(new[] { 0, 1, 2, 1, 3, 2 }, 0);
            murals._sheet.RecalculateBounds();
            murals.Can = new SprayCan(street, home, murals);
            return murals;
        }

        void OnDestroy()
        {
            Can?.Dispose();
            foreach (var mural in _up.Values) mural.Remove();
            foreach (var going in _going.Values) Drop(going);
            if (_sheet) Destroy(_sheet);
        }

        public Mural Make(Tag tag) => new Mural(tag, _street.transform, LotOf(tag), _sheet, _shader);
        public SprayMist MakeMist() => new SprayMist(_shader);
        public Neighborhood.Lot LotOf(Tag tag) => tag.Lot >= 0 && tag.Lot < _street.Lots.Count ? _street.Lots[tag.Lot] : null;

        /// <summary>What the paint in a can looks like.</summary>
        public static Color ColorOf(string can) => can switch
        {
            "red" => new Color(0.85f, 0.12f, 0.1f),
            "orange" => new Color(0.95f, 0.45f, 0.1f),
            "yellow" => new Color(0.95f, 0.8f, 0.15f),
            "green" => new Color(0.25f, 0.7f, 0.2f),
            "teal" => new Color(0.1f, 0.65f, 0.65f),
            "blue" => new Color(0.15f, 0.35f, 0.85f),
            "pink" => new Color(0.95f, 0.35f, 0.65f),
            "black" => new Color(0.08f, 0.08f, 0.09f),
            "chrome" => new Color(0.7f, 0.72f, 0.75f),
            _ => new Color(0.92f, 0.92f, 0.9f),
        };

        /// <summary>One of yours that's just been finished, before the whole list comes round again.</summary>
        public void Put(Tag tag, IEnumerable<long> covered)
        {
            foreach (long id in covered) Take(id);
            Take(tag.Id);
            _up[tag.Id] = Make(tag);
            _nextLook = 0;
        }

        public void Take(long id)
        {
            if (!_up.TryGetValue(id, out var old)) return;
            old.Remove();
            _up.Remove(id);
        }

        /// <summary>What came with everybody's whereabouts.</summary>
        public void Hear(int version, OnlineHouse.SprayText[] sprays)
        {
            _wanted = version;
            foreach (var spray in sprays ?? Array.Empty<OnlineHouse.SprayText>())
            {
                var tag = spray.tag?.Read();
                if (tag == null || tag.Lot >= _street.Lots.Count) continue;
                if (_going.TryGetValue(spray.key, out var going) && (going.Mural.Tag.At != tag.At || going.Mural.Tag.Piece != tag.Piece || going.Mural.Tag.Lot != tag.Lot || spray.so < going.So - 1))
                {
                    Drop(going);
                    _going.Remove(spray.key);
                    going = null;
                }
                if (going == null)
                {
                    _going[spray.key] = going = new Going { Mural = Make(tag), Mist = MakeMist(), So = spray.so };
                    going.Hiss = Sounds.Loop("spray_loop", going.Mural.Root.transform, Vector3.zero);
                    (going.Hiss.minDistance, going.Hiss.maxDistance) = (2, 30);
                    going.Hiss.Play();
                    Sounds.PlayVaried("spray_shake", going.Mural.Root.transform.position);
                }
                (going.Heard, going.Takes) = (Told, spray.takes);
                if (Mathf.Abs(going.So - spray.so) > 0.6f) going.So = spray.so;
            }
        }

        static void Drop(Going going)
        {
            going.Mural.Remove();
            going.Mist.Remove();
        }

        async void Read()
        {
            _reading = true;
            int wanted = _wanted;
            try
            {
                var (version, tags) = await _home.ReadGraffiti();
                if (!this) return;
                (_version, _wanted) = (version, _wanted == wanted ? version : _wanted);
                foreach (long gone in _up.Keys.Except(tags.Select(t => t.Id)).ToList()) Take(gone);
                foreach (var tag in tags)
                    if (!_up.ContainsKey(tag.Id) && tag.Lot < _street.Lots.Count) _up[tag.Id] = Make(tag);
                _nextLook = 0;
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate || e is ArgumentException)
            {
                if (this) _again = Time.unscaledTime + 5;
            }
            finally
            {
                _reading = false;
            }
        }

        void Update()
        {
            Neighborhood.Lot within = null;
            for (int i = 0; i < _street.Lots.Count && within == null; i++)
                if (_street.IsWithin(_street.Lots[i])) within = _street.Lots[i];
            if (within != _within)
            {
                // The pieces on the walls indoors are only told to whoever's in there, once the server knows they are.
                _within = within;
                _version = -1;
                _again = Time.unscaledTime + 2;
            }
            if (_again > 0 && Time.unscaledTime > _again) (_again, _version) = (-1, -1);
            if (_version != _wanted && !_reading && (_again < 0 || _version == -1)) Read();

            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (_going.Count > 0) foreach (int key in _going.Keys.ToList())
            {
                var going = _going[key];
                if (Told - going.Heard > 1)
                {
                    Sounds.Play("spray_stop", going.Mural.Root.transform.position);
                    Drop(going);
                    _going.Remove(key);
                    continue;
                }
                going.So += dt;
                float done = Mathf.Clamp01(going.So / Mathf.Max(going.Takes, 0.1f));
                going.Mural.Done = done;
                var face = going.Mural.Root.transform;
                // Back and forth across it, working up.
                var at = face.TransformPoint(new Vector3(Mathf.Sin(going.So * 2.4f) * 0.4f, done * 0.8f - 0.4f, 0));
                going.Mist.Run(at, face.forward, ColorOf(Graffiti.Pieces[going.Mural.Tag.Piece].Can), Eyes);
            }
            Can.Tick(dt);

            if (Time.time < _nextLook) return;
            _nextLook = Time.time + LookEvery;
            foreach (var mural in _up.Values) mural.On = IsUp(mural);
        }

        /// <summary>Whether the wall it's on is there to see.</summary>
        bool IsUp(Mural mural)
        {
            if (Eyes && Vector3.Distance(Eyes.transform.position, mural.Root.transform.position) > Far) return false;
            var lot = LotOf(mural.Tag);
            if (lot == null) return Graffiti.IsStorage(mural.Tag.Lot);
            if (!lot.View || !lot.View.gameObject.activeInHierarchy) return false;
            if (!_street.IsWithin(lot)) return !mural.Tag.Inside && Graffiti.Stands(lot.House, mural.Tag);
            // In there, walls can be sawn through.
            var face = mural.Root.transform;
            return Physics.CheckSphere(face.position - face.forward * 0.1f, 0.04f, 1 << Layers.Solid, QueryTriggerInteraction.Ignore);
        }
    }
}
