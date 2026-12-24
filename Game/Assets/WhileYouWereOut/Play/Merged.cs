using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// A big house is thousands of floor tiles and lengths of wall, and drawing each by itself is most of the work of a street.
    /// This makes one piece of everything on a story that's the same material and never moves. The originals stay where they
    /// were, unseen, to be walked on and bumped into.
    /// </summary>
    sealed class Merged : MonoBehaviour
    {
        readonly Dictionary<int, List<MeshRenderer>> _stories = new Dictionary<int, List<MeshRenderer>>();
        readonly Dictionary<int, List<GameObject>> _made = new Dictionary<int, List<GameObject>>();

        /// <summary>Takes in everything under here that's showing and solid, except what's under any of these. A story at a time.</summary>
        public IEnumerable<int> TakeIn(HashSet<Transform> except)
        {
            var found = new List<MeshRenderer>();
            void Search(Transform at)
            {
                if (except.Contains(at) || !at.gameObject.activeSelf) return;
                if (at.TryGetComponent(out MeshRenderer part) && part.enabled && CanMerge(part)) found.Add(part);
                foreach (Transform child in at) Search(child);
            }
            foreach (Transform child in transform) Search(child);
            foreach (var story in found.GroupBy(p => HouseLayout.StoryOf(transform.InverseTransformPoint(p.bounds.center).y)))
            {
                _stories[story.Key] = story.ToList();
                Make(story.Key);
                yield return story.Key;
            }
        }

        /// <summary>Something in here is about to change after all, so it goes back to being drawn by itself.</summary>
        public void LetGo(Transform piece)
        {
            foreach (var story in _stories)
            {
                var parts = story.Value.Where(p => p && p.transform.IsChildOf(piece)).ToList();
                if (parts.Count == 0) continue;
                foreach (var part in parts)
                {
                    part.enabled = true;
                    story.Value.Remove(part);
                }
                Make(story.Key);
            }
        }

        static bool CanMerge(MeshRenderer part) => part.TryGetComponent(out MeshFilter filter) && filter.sharedMesh && filter.sharedMesh.isReadable && !part.TryGetComponent(out Flapping _)
            && part.sharedMaterials.All(m => m && m.renderQueue < (int)RenderQueue.Transparent);

        void Make(int story)
        {
            if (_made.TryGetValue(story, out var old)) foreach (var piece in old) Drop(piece);
            var made = _made[story] = new List<GameObject>();
            var kinds = new Dictionary<(Material, ShadowCastingMode), List<CombineInstance>>();
            foreach (var part in _stories[story])
            {
                var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                var place = transform.worldToLocalMatrix * part.transform.localToWorldMatrix;
                var materials = part.sharedMaterials;
                for (int i = 0; i < mesh.subMeshCount && i < materials.Length; i++)
                {
                    var kind = (materials[i], part.shadowCastingMode);
                    if (!kinds.TryGetValue(kind, out var pieces)) kinds[kind] = pieces = new List<CombineInstance>();
                    pieces.Add(new CombineInstance { mesh = mesh, subMeshIndex = i, transform = place });
                }
                part.enabled = false;
            }
            foreach (var ((material, casting), pieces) in kinds)
            {
                var whole = new GameObject("Merged " + story);
                whole.transform.SetParent(transform, false);
                var mesh = new Mesh { name = "Merged", indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(pieces.ToArray(), true, true);
                mesh.UploadMeshData(true);
                whole.AddComponent<MeshFilter>().sharedMesh = mesh;
                var shown = whole.AddComponent<MeshRenderer>();
                (shown.sharedMaterial, shown.shadowCastingMode) = (material, casting);
                made.Add(whole);
            }
        }

        static void Drop(GameObject piece)
        {
            if (!piece) return;
            Destroy(piece.GetComponent<MeshFilter>().sharedMesh);
            Destroy(piece);
        }

        // Made-up meshes aren't thrown out with the house by themselves.
        void OnDestroy()
        {
            foreach (var story in _made.Values)
                foreach (var piece in story) Drop(piece);
        }
    }
}
