using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Draws the tools dead burglars dropped in a house, each where it landed.</summary>
    public sealed class ToolPilesView : MonoBehaviour
    {
        const int MostShown = 10;

        BreakIn _job;
        int _shown;
        readonly List<GameObject> _piles = new List<GameObject>();

        public static void Add(GameObject view, BreakIn job) => view.AddComponent<ToolPilesView>()._job = job;

        void Update()
        {
            if (_job == null || _job.PilesChanged == _shown) return;
            _shown = _job.PilesChanged;
            foreach (var old in _piles) Destroy(old);
            _piles.Clear();
            foreach (var pile in _job.Piles) _piles.Add(Lay(pile));
        }

        GameObject Lay(ToolPile pile)
        {
            var root = new GameObject("Dropped tools");
            root.transform.SetParent(transform, false);
            root.transform.SetLocalPositionAndRotation(pile.Position.ToUnity(), Quaternion.Euler(0, pile.Yaw, 0));
            var ids = Toolbelt.Every.SelectMany(t => Enumerable.Repeat(t.Id, Mathf.Min(3, Toolbelt.Count(pile.Tools, t.Id)))).Take(MostShown).ToList();
            for (int i = 0; i < ids.Count; i++)
            {
                float around = i * 360f / ids.Count;
                var tool = RobberBody.AddTool(ids[i], root.transform);
                foreach (var c in tool.GetComponentsInChildren<Collider>()) Destroy(c);
                tool.transform.localRotation = Quaternion.Euler(0, around, 0) * Quaternion.Euler(90, 0, 0);
                if (!tool.GetComponentInChildren<Renderer>()) Look.Box("Bundle", tool.transform, Vector3.zero, new Vector3(0.2f, 0.16f, 0.06f), new Color(0.1f, 0.1f, 0.12f), Layers.Touchable, collides: false);
                var parts = tool.GetComponentsInChildren<Renderer>();
                var bounds = parts[0].bounds;
                foreach (var part in parts) bounds.Encapsulate(part.bounds);
                // Its middle goes where it should be, lying on the floor, wherever it's held by.
                var at = root.transform.position + Quaternion.Euler(0, around, 0) * Vector3.forward * (ids.Count == 1 ? 0 : 0.2f);
                tool.transform.position += new Vector3(at.x - bounds.center.x, root.transform.position.y + 0.01f + i * 0.004f - bounds.min.y, at.z - bounds.center.z);
            }
            // Something to point at that nobody trips over.
            var box = root.AddComponent<BoxCollider>();
            (box.center, box.size, box.isTrigger) = (new Vector3(0, 0.12f, 0), new Vector3(0.45f, 0.24f, 0.45f), true);
            foreach (var part in root.GetComponentsInChildren<Transform>()) part.gameObject.layer = Layers.Touchable;
            var usable = root.AddComponent<Usable>();
            (usable.Entity, usable.Pile) = (Usable.Tools, pile.Id);
            return root;
        }
    }
}
