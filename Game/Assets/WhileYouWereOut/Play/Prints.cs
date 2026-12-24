using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Flags and posters. There's one model for each way to fly a flag and none for posters, and the rest is which picture's on it.
    /// Each is put together the first time it's needed, and after that it's copied like any other model. (Issues 64 and 66)
    /// </summary>
    [NoAutoStaticsCleanup] // made again if they're gone
    public static class Prints
    {
        const string Flag = "flag_";
        static readonly string[] Ways = { "flag_yard_", "flag_wall_", "flag_flat_" };
        static readonly Dictionary<string, GameObject> Made = new Dictionary<string, GameObject>();
        static Transform _shelf; // switched off, so what's on it is never seen

        /// <summary>The one with this id, or null if it isn't a flag or a poster, or its picture's missing.</summary>
        public static GameObject Model(string id)
        {
            string way = Ways.FirstOrDefault(id.StartsWith);
            if (way == null && id != Catalog.Snek && !id.StartsWith(Catalog.PosterStart)) return null;
            if (Made.TryGetValue(id, out var known) && known) return known;
            var kind = Catalog.Find(id);
            if (kind == null || kind.Group == Catalog.ShopFittings) return null;
            var picture = id == Catalog.Snek ? Resources.Load<Texture2D>("Prototype/snek") : ModelSet.Current.Drawing(way == null ? id : Flag + id.Substring(way.Length));
            var plain = way == null ? null : ModelSet.Current.Find(way.TrimEnd('_'));
            if (!picture || way != null && !plain) return null;
            if (!_shelf)
            {
                _shelf = new GameObject("Flags and posters").transform;
                _shelf.gameObject.SetActive(false);
                if (Application.isPlaying) Object.DontDestroyOnLoad(_shelf.gameObject);
            }
            var made = new GameObject(id);
            made.transform.SetParent(_shelf, false);
            var printed = Look.Picture(picture, Look.Material(Color.white));
            if (way == null) Paper(made.transform, kind.Box.ToUnity(), printed);
            else
                foreach (var part in HouseView.AddModel(plain, made.transform, Vector3.zero, Color.white).GetComponentsInChildren<Renderer>())
                {
                    if (!part.name.EndsWith("_cloth")) continue;
                    part.sharedMaterial = printed;
                    if (way != "flag_flat_") part.gameObject.AddComponent<Flapping>().OnPole = way == "flag_yard_";
                }
            return Made[id] = made;
        }

        /// <summary>A sheet on a wall, facing out from it.</summary>
        static void Paper(Transform root, Vector3 size, Material printed)
        {
            Look.Box("Paper", root, Vector3.forward * size.z / 2, size, new Color(0.9f, 0.88f, 0.82f), collides: false);
            var (wide, high) = (size.x / 2, size.y / 2);
            // Whoever's looking at it has the wall's right on their left.
            var mesh = new Mesh
            {
                name = "Poster",
                vertices = new[] { new Vector3(wide, -high), new Vector3(-wide, -high), new Vector3(wide, high), new Vector3(-wide, high) },
                normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one },
                triangles = new[] { 0, 2, 1, 1, 2, 3 },
            };
            var front = new GameObject("Picture");
            front.transform.SetParent(root, false);
            front.transform.localPosition = Vector3.forward * (size.z + 0.002f);
            front.AddComponent<MeshFilter>().sharedMesh = mesh;
            front.AddComponent<MeshRenderer>().sharedMaterial = printed;
        }
    }

    /// <summary>A flag in the wind. It's held at the pole, and moves more the further out it goes.</summary>
    sealed class Flapping : MonoBehaviour
    {
        public bool OnPole; // out in the yard, where there's more wind than by the door

        Mesh _mesh;
        Vector3[] _still, _now;
        Renderer _renderer;
        float _off;

        void Start()
        {
            var filter = GetComponent<MeshFilter>();
            _renderer = GetComponent<Renderer>();
            if (!filter.sharedMesh || !filter.sharedMesh.isReadable)
            {
                enabled = false;
                return;
            }
            _mesh = filter.mesh; // one of its own
            _mesh.MarkDynamic();
            _still = _mesh.vertices;
            _now = new Vector3[_still.Length];
            _off = transform.position.x + transform.position.z; // two side by side shouldn't move as one
            var room = _mesh.bounds;
            room.Expand(0.3f);
            _mesh.bounds = room;
        }

        void Update()
        {
            if (!_renderer.isVisible) return;
            float t = Time.time + _off;
            for (int i = 0; i < _still.Length; i++)
            {
                var p = _still[i];
                float along = Mathf.Abs(OnPole ? p.x : p.z), sway = Mathf.Sin(along * 7 - t * 4.2f + p.y) + Mathf.Sin(along * 13 - t * 7.1f - p.y * 2) * 0.3f;
                if (OnPole) p.z += sway * 0.07f * along;
                else p.x += sway * 0.025f * along;
                _now[i] = p;
            }
            _mesh.vertices = _now;
            _mesh.RecalculateNormals();
        }

        void OnDestroy()
        {
            if (_mesh) Destroy(_mesh);
        }
    }
}
