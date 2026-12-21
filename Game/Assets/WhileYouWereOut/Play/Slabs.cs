using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// A lot of the same flat piece, laid all at once: one mesh for each material, and one box for each rectangle of it to stand on.
    /// It looks and stands the same as a piece and a box for every tile, which is what a house that's being built still gets, and is
    /// far quicker to put up.
    /// </summary>
    static class Slabs
    {
        sealed class Part
        {
            public Mesh Mesh;
            public Matrix4x4 Place; // from the model's own corner
            public Material[] Materials;
            public ShadowCastingMode Casting;
        }

        static readonly Dictionary<(GameObject, Color), List<Part>> Parts = new Dictionary<(GameObject, Color), List<Part>>();

        /// <summary>What a copy of the model would draw, as HouseView.AddModel would color it.</summary>
        static List<Part> PartsOf(GameObject model, Color color)
        {
            if (Parts.TryGetValue((model, color), out var known)) return known;
            var parts = new List<Part>();
            var corner = model.transform.worldToLocalMatrix;
            foreach (var part in model.GetComponentsInChildren<MeshRenderer>())
            {
                if (!part.enabled || !part.TryGetComponent(out MeshFilter filter) || !filter.sharedMesh) continue;
                var materials = part.sharedMaterials.ToArray();
                if (materials.Length > 0 && (!materials[0] || materials[0].name == "palette" && !materials[0].mainTexture)) materials[0] = Look.Material(color);
                parts.Add(new Part { Mesh = filter.sharedMesh, Place = corner * part.transform.localToWorldMatrix, Materials = materials, Casting = part.shadowCastingMode });
            }
            return Parts[(model, color)] = parts;
        }

        /// <summary>A copy of the model at every spot, in the given color, drawn as one.</summary>
        public static void Lay(Transform parent, string name, GameObject model, IEnumerable<(Vector3 at, Color color)> spots)
        {
            var upright = model.transform.parent ? Quaternion.identity : model.transform.localRotation;
            var kinds = new Dictionary<(Material, ShadowCastingMode), List<CombineInstance>>();
            foreach (var (at, color) in spots)
            {
                var copy = Matrix4x4.TRS(at, upright, model.transform.localScale);
                foreach (var part in PartsOf(model, color))
                    for (int i = 0; i < part.Mesh.subMeshCount && i < part.Materials.Length; i++)
                    {
                        if (!part.Materials[i]) continue;
                        var kind = (part.Materials[i], part.Casting);
                        if (!kinds.TryGetValue(kind, out var pieces)) kinds[kind] = pieces = new List<CombineInstance>();
                        pieces.Add(new CombineInstance { mesh = part.Mesh, subMeshIndex = i, transform = copy * part.Place });
                    }
            }
            if (kinds.Count == 0) return;
            if (!parent.TryGetComponent(out Owned owner)) owner = parent.gameObject.AddComponent<Owned>();
            foreach (var ((material, casting), pieces) in kinds)
            {
                var whole = new GameObject(name);
                whole.transform.SetParent(parent, false);
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(pieces.ToArray(), true, true);
                // Not readable afterward, which also keeps Merged from taking it in again: it's as merged as it gets.
                mesh.UploadMeshData(true);
                whole.AddComponent<MeshFilter>().sharedMesh = mesh;
                var shown = whole.AddComponent<MeshRenderer>();
                (shown.sharedMaterial, shown.shadowCastingMode) = (material, casting);
                owner.Meshes.Add(mesh);
            }
        }

        /// <summary>
        /// Something to stand on over every tile, as thick as a floor, with its top at the height the tile's story starts at.
        /// Each rectangle of tiles is one box.
        /// </summary>
        public static void Solid(Transform parent, string name, IEnumerable<Tile> tiles, float thick)
        {
            var holder = new GameObject(name) { layer = Layers.Solid };
            holder.transform.SetParent(parent, false);
            foreach (var story in tiles.GroupBy(t => t.Y))
            {
                var left = new HashSet<(int x, int z)>(story.Select(t => (t.X, t.Z)));
                foreach (var (x, z) in left.OrderBy(t => t.z).ThenBy(t => t.x).ToList())
                {
                    if (!left.Contains((x, z))) continue;
                    int wide = 1;
                    while (left.Contains((x + wide, z))) wide++;
                    int deep = 1;
                    while (Enumerable.Range(x, wide).All(across => left.Contains((across, z + deep)))) deep++;
                    for (int across = x; across < x + wide; across++)
                        for (int down = z; down < z + deep; down++) left.Remove((across, down));
                    var box = holder.AddComponent<BoxCollider>();
                    box.center = new Vector3(x + wide / 2f, story.Key * HouseLayout.StoryHeight - thick / 2, z + deep / 2f);
                    box.size = new Vector3(wide, thick, deep);
                }
            }
        }

        /// <summary>Made-up meshes aren't thrown out with the house by themselves.</summary>
        internal sealed class Owned : MonoBehaviour
        {
            public readonly List<Mesh> Meshes = new List<Mesh>();

            void OnDestroy()
            {
                foreach (var mesh in Meshes) Destroy(mesh);
            }
        }
    }
}
