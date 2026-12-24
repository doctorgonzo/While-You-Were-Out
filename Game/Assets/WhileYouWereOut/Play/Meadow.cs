using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// All the grass there is near whoever's looking. It comes in patches a meter across, planted the first time anybody's near and drawn
    /// hundreds at a time. Long grass stays trodden down for a while where people have been. (0.8.9)
    /// </summary>
    [NoAutoStaticsCleanup] // only names and numbers
    public sealed class Meadow : MonoBehaviour
    {
        const int Side = 8; // of a piece out in the wild, in meters
        const float Ground = -0.03f, LeavesATrail = 90, Close = 13;
        const int Feet = 8;

        static readonly int FarId = Shader.PropertyToID("_Far"), FeetId = Shader.PropertyToID("_GrassFeet");

        sealed class Patch
        {
            public Vector3 At;
            public float Yaw, Size, FlatUntil, FlatYaw, Wild;
            public Cover Cover;
            public bool Dry, Second;
            public bool Flat;
        }

        sealed class Piece
        {
            public Bounds Around; // on the street
            public readonly List<Patch> Patches = new List<Patch>();
            public readonly List<(Blade blade, Cover cover, Matrix4x4[] at)> Drawn = new List<(Blade, Cover, Matrix4x4[])>();
            public object Of; // the house it's around, if it is
            public bool Near, Stale = true, AnyFlat;
            public Bounds World;
        }

        sealed class Blade
        {
            public Mesh Mesh;
            public Matrix4x4 Within; // the model
        }

        readonly Dictionary<(int, int, int), Piece> _pieces = new Dictionary<(int, int, int), Piece>();
        readonly Dictionary<string, Blade> _blades = new Dictionary<string, Blade>();
        readonly Dictionary<Cover, MaterialPropertyBlock> _blocks = new Dictionary<Cover, MaterialPropertyBlock>();
        readonly Vector4[] _feet = new Vector4[Feet];
        Neighborhood _street;
        Material _grass;
        Matrix4x4 _was;
        int _planted;

        /// <summary>How many triangles there were to draw last time, before any were left out for being behind you.</summary>
        public int Triangles { get; private set; }

        public static Meadow Plant(Neighborhood street)
        {
            var meadow = new GameObject("Grass").AddComponent<Meadow>();
            meadow.transform.SetParent(street.transform, false);
            meadow._street = street;
            meadow._grass = Resources.Load<Material>("Prototype/Grass");
            return meadow;
        }

        static float ReachOf(Cover cover) => (cover == Cover.Lawn ? 15 : cover == Cover.Rough ? 21 : 32) * Settings.Reach;

        Blade Find(string name)
        {
            if (_blades.TryGetValue(name, out var known)) return known;
            var model = HouseView.Model(name);
            var filter = model ? model.GetComponentInChildren<MeshFilter>() : null;
            return _blades[name] = filter && filter.sharedMesh ? new Blade { Mesh = filter.sharedMesh, Within = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix } : null;
        }

        /// <summary>Draws what can be seen from here, with it leaning away from anybody standing in it.</summary>
        public void Run(Camera eyes, List<Vector3> people)
        {
            Triangles = 0;
            if (!_grass || !eyes) return;
            for (int i = 0; i < Feet; i++) _feet[i] = i < people.Count ? new Vector4(people[i].x, people[i].y, people[i].z, Mathf.Abs(people[i].y - Ground) < 1 ? 0.75f : 0) : Vector4.zero;
            Shader.SetGlobalVectorArray(FeetId, _feet);
            foreach (var who in people) if (who.y < 0.5f) Tread(transform.InverseTransformPoint(who));
            if (_was != transform.localToWorldMatrix)
            {
                _was = transform.localToWorldMatrix;
                foreach (var piece in _pieces.Values) piece.Stale = true;
            }
            var here = transform.InverseTransformPoint(eyes.transform.position);
            if (here.y > 60 || here.y < -20) return; // in the storage unit
            _planted = 0;
            float far = ReachOf(Cover.Long);
            for (int i = 0; i < _street.Lots.Count; i++)
            {
                var plot = _street.PlotOf(i);
                if (Away(plot, here) > ReachOf(Cover.Lawn)) continue;
                for (int part = 0; part < 4; part++) Draw((i, part, -1), here, eyes);
            }
            int x0 = Mathf.FloorToInt((here.x - far) / Side), x1 = Mathf.FloorToInt((here.x + far) / Side), z0 = Mathf.FloorToInt((here.z - far) / Side), z1 = Mathf.FloorToInt((here.z + far) / Side);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    if (Away(new Rect(x * Side, z * Side, Side, Side), here) < far) Draw((x, z, 0), here, eyes);
            if (_pieces.Count > 400) Clear(here, far);
        }

        /// <summary>Lets the farthest of it go. It's all the same when it grows back.</summary>
        void Clear(Vector3 here, float far)
        {
            float From((int a, int b, int c) p) => Away(p.c < 0 ? _street.PlotOf(p.a) : new Rect(p.a * Side, p.b * Side, Side, Side), here);
            foreach (var (piece, _) in _pieces.Keys.Select(p => (p, away: From(p))).Where(p => p.away > far).OrderByDescending(p => p.away).Take(_pieces.Count - 300).ToList()) _pieces.Remove(piece);
        }

        static float Away(Rect r, Vector3 p) => new Vector2(p.x - Mathf.Clamp(p.x, r.xMin, r.xMax), p.z - Mathf.Clamp(p.z, r.yMin, r.yMax)).magnitude;

        void Draw((int a, int b, int c) which, Vector3 here, Camera eyes)
        {
            var house = which.c < 0 ? _street.Lots[which.a].House : null;
            if (!_pieces.TryGetValue(which, out var piece) || piece.Of != house)
            {
                if (_planted >= 3) return; // the rest can wait for the next frame
                _planted++;
                _pieces[which] = piece = which.c < 0 ? PlantYard(which.a, which.b) : PlantWild(which.a, which.b);
                piece.Of = house;
            }
            if (piece.Patches.Count == 0) return;
            if (Blinds.Hides(piece.World, 1.5f)) return; // it's worked out after this, so it's from where you were just before
            float away = Mathf.Sqrt(piece.Around.SqrDistance(new Vector3(here.x, 0, here.z)));
            bool near = away < Close;
            if (piece.AnyFlat && piece.Patches.Exists(p => p.Flat && Time.time > p.FlatUntil)) piece.Stale = true;
            if (piece.Stale || near != piece.Near) Arrange(piece, near);
            foreach (var (blade, cover, at) in piece.Drawn)
            {
                float reach = ReachOf(cover);
                if (away > reach) continue;
                if (!_blocks.TryGetValue(cover, out var block)) _blocks[cover] = block = new MaterialPropertyBlock();
                block.SetFloat(FarId, reach);
                Graphics.RenderMeshInstanced(new RenderParams(_grass)
                {
                    camera = eyes, matProps = block, worldBounds = piece.World, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true,
                }, blade.Mesh, 0, at);
                Triangles += (int)blade.Mesh.GetIndexCount(0) / 3 * at.Length;
            }
        }

        readonly float[] _tall = new float[4]; // how high each kind of grass comes up as it was made

        float TallOf(Cover cover)
        {
            int i = cover - Cover.Lawn;
            if (_tall[i] > 0) return _tall[i];
            string name = "grass_" + (cover == Cover.Lawn ? "short" : cover == Cover.Rough ? "medium" : cover == Cover.Long ? "long" : "waist") + "_patch";
            if (Find(name) is not { } blade) return _tall[i] = 1;
            var size = blade.Mesh.bounds.size;
            var row = blade.Within.GetRow(1);
            return _tall[i] = Mathf.Max(0.01f, Mathf.Abs(row.x) * size.x + Mathf.Abs(row.y) * size.y + Mathf.Abs(row.z) * size.z);
        }

        /// <summary>How much to stretch a kind of grass, so it's as high as how wild it is there, and there's no step up to the next kind. (Issue 49)</summary>
        float Stretch(Cover cover, float wild)
        {
            var middles = Neighborhood.Middles;
            int over = 1;
            while (over < middles.Length - 1 && wild > middles[over]) over++;
            float part = Mathf.InverseLerp(middles[over - 1], middles[over], wild);
            float tall = Mathf.Lerp(TallOf(Cover.Lawn + over - 1), TallOf(Cover.Lawn + over), part);
            return Mathf.Clamp(tall / TallOf(cover), 0.5f, 2.5f);
        }

        /// <summary>Works out what goes where in a piece, by which model it is.</summary>
        void Arrange(Piece piece, bool near)
        {
            (piece.Near, piece.Stale, piece.AnyFlat) = (near, false, false);
            piece.Drawn.Clear();
            var here = transform.localToWorldMatrix;
            foreach (var patch in piece.Patches)
            {
                patch.Flat = Time.time < patch.FlatUntil;
                piece.AnyFlat |= patch.Flat;
            }
            foreach (var kind in piece.Patches.GroupBy(p => (p.Cover, p.Dry, p.Flat, p.Second)))
            {
                var (cover, dry, flat, second) = kind.Key;
                string name = "grass_" + (cover == Cover.Lawn ? "short" : cover == Cover.Rough ? "medium" : cover == Cover.Long ? "long" : "waist") + (dry ? "_dry" : "")
                    + (flat ? "_patch_flat" : near ? "_patch" : second ? "_b" : "_a"); // further off, a clump's enough to stand for a patch
                if (Find(name) is not { } blade) continue;
                var at = kind.Select(p => here * Matrix4x4.TRS(p.At, Quaternion.Euler(0, p.Flat ? p.FlatYaw : p.Yaw, 0), new Vector3(p.Size, p.Flat ? p.Size : p.Size * Stretch(p.Cover, p.Wild), p.Size)) * blade.Within).ToArray();
                piece.Drawn.Add((blade, cover, at));
            }
            var middle = here.MultiplyPoint3x4(piece.Around.center);
            piece.World = new Bounds(middle, Vector3.one * (piece.Around.size.magnitude + 1));
        }

        static float Any(int x, int z, int salt)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + z * 668265263 + salt * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65536f;
            }
        }

        /// <summary>The longest that doesn't show. Under snow, that's everything but what's up to your knees.</summary>
        static Cover Buried => Winter.IsHere ? Cover.Rough : Cover.Paved;

        static Patch Grow(Vector3 at, Cover cover, float wild)
        {
            int x = Mathf.FloorToInt(at.x * 2), z = Mathf.FloorToInt(at.z * 2);
            return new Patch
            {
                At = new Vector3(at.x, Ground, at.z), Cover = cover, Wild = wild, Yaw = Mathf.Floor(Any(x, z, 1) * 4) * 90, Size = 1, Second = Any(x, z, 2) > 0.5f,
                Dry = Winter.IsHere || Mathf.PerlinNoise(at.x * 0.045f + 11, at.z * 0.045f + 83) + (Any(x, z, 3) - 0.5f) * 0.16f > Mathf.Lerp(0.74f, 0.6f, Mathf.InverseLerp(Neighborhood.Middles[0], Neighborhood.Middles[2], wild)),
            };
        }

        /// <summary>A quarter of somebody's lot, lined up with their tiles so none of it comes up through the floor.</summary>
        Piece PlantYard(int number, int part)
        {
            const int from = -HouseLayout.Yard, half = (HouseLayout.LotSize + 2 * HouseLayout.Yard) / 2;
            var lot = _street.Lots[number];
            var piece = new Piece();
            int x0 = from + part % 2 * half, z0 = from + part / 2 * half;
            for (int x = x0; x < x0 + half; x++)
                for (int z = z0; z < z0 + half; z++)
                {
                    var on = new Vector3(x + 0.5f, 0, z + 0.5f);
                    var cover = _street.CoverOn(lot, on);
                    if (cover > Buried) piece.Patches.Add(Grow(lot.ToStreet(on), cover, Neighborhood.Middles[0]));
                }
            Vector3 a = lot.ToStreet(new Vector3(x0, 0, z0)), b = lot.ToStreet(new Vector3(x0 + half, 0, z0 + half));
            piece.Around.SetMinMax(Vector3.Min(a, b), Vector3.Max(a, b));
            return piece;
        }

        Piece PlantWild(int px, int pz)
        {
            var piece = new Piece();
            for (int x = px * Side; x < (px + 1) * Side; x++)
                for (int z = pz * Side; z < (pz + 1) * Side; z++)
                {
                    var at = new Vector3(x + 0.5f, 0, z + 0.5f);
                    if (IsYard(at)) continue;
                    var cover = _street.CoverAt(at, out float wild);
                    // A patch is a meter across, so its corners have to be on grass as well.
                    if (cover > Buried && Corners.All(c => _street.CoverAt(at + c) > Cover.Paved)) piece.Patches.Add(Grow(at, cover, wild));
                }
            piece.Around.SetMinMax(new Vector3(px * Side, 0, pz * Side), new Vector3((px + 1) * Side, 0, (pz + 1) * Side));
            return piece;
        }

        static readonly Vector3[] Corners = { new Vector3(-0.45f, 0, -0.45f), new Vector3(0.45f, 0, -0.45f), new Vector3(-0.45f, 0, 0.45f), new Vector3(0.45f, 0, 0.45f) };

        bool IsYard(Vector3 at)
        {
            for (int i = 0; i < _street.Lots.Count; i++) if (_street.PlotOf(i).Contains(new Vector2(at.x, at.z))) return true;
            return false;
        }

        /// <summary>Somebody's standing here, on the street. Long grass goes down the way they're going, and gets back up in its own time.</summary>
        void Tread(Vector3 at)
        {
            var key = (Mathf.FloorToInt(at.x / Side), Mathf.FloorToInt(at.z / Side), 0);
            if (!_pieces.TryGetValue(key, out var piece)) return;
            foreach (var patch in piece.Patches)
            {
                if (patch.Cover < Cover.Long || Mathf.Abs(patch.At.x - at.x) > 0.5f || Mathf.Abs(patch.At.z - at.z) > 0.5f) continue;
                var way = at - patch.At;
                if (!patch.Flat)
                {
                    patch.FlatYaw = Mathf.Atan2(-way.x, -way.z) * Mathf.Rad2Deg; // from whichever side they came in on
                    piece.Stale = true;
                }
                patch.FlatUntil = Time.time + LeavesATrail;
                return;
            }
        }
    }
}
