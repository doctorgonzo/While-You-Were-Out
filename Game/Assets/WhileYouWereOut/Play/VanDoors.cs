using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The back doors of a van parked on the street. They're the only way to what's in it. Yours stay open for as long as it's parked
    /// where you opened them, in and out of the house, and what you've got shows inside.
    /// </summary>
    public sealed class VanDoors : MonoBehaviour
    {
        const float Swing = 165, Speed = 4;
        const int MostShown = 20;

        // Your own van's, whichever copy of it is being drawn. Where it's parked is compared with the street.
        static Vector3? _leftOpen;
        static List<string> _cargo = new List<string>();

        /// <summary>Somebody else's: whether they've left theirs open.</summary>
        public bool Theirs;

        float _held;

        /// <summary>Somebody's climbing through them, so they're open for now, whoever's they are.</summary>
        public void Hold() => _held = Time.time + 0.25f;

        readonly List<(Transform door, float turn)> _doors = new List<(Transform, float)>();
        readonly List<(string id, GameObject thing)> _inside = new List<(string, GameObject)>();
        float _open = -1;

        /// <summary>Whether yours are open, if this is where it's parked.</summary>
        public static bool AreOpen(float x, float z) => _leftOpen is { } at && Mathf.Abs(at.x - x) < 0.1f && Mathf.Abs(at.z - z) < 0.1f;

        public static void Open(Transform van) => _leftOpen = van.localPosition;
        public static void Shut() => _leftOpen = null;

        /// <summary>What's in yours.</summary>
        public static void Hold(List<string> cargo) => _cargo = cargo;

        void Start()
        {
            foreach (var part in GetComponentsInChildren<Transform>())
                if (part.name == "van_door_left") _doors.Add((part, Swing));
                else if (part.name == "van_door_right") _doors.Add((part, -Swing));
        }

        void Update()
        {
            bool mine = name == StreetPlayer.Yours;
            float to = (mine ? AreOpen(transform.localPosition.x, transform.localPosition.z) : Theirs) || Time.time < _held ? 1 : 0;
            if (_open != to)
            {
                _open = _open < 0 ? to : Mathf.MoveTowards(_open, to, Speed * Time.deltaTime); // already however they were left, to begin with
                foreach (var (door, turn) in _doors) door.localRotation = Quaternion.Euler(0, turn * Mathf.SmoothStep(0, 1, _open), 0);
            }
            if (mine && (_open > 0 || _inside.Count > 0)) Stock(_open > 0);
        }

        /// <summary>Whatever's gone comes out, whatever's new goes in, and it's all stacked again, so nothing's left hanging in the air.</summary>
        void Stock(bool seen)
        {
            var missing = new List<string>(seen ? _cargo.Take(MostShown) : Enumerable.Empty<string>());
            bool changed = false;
            for (int i = _inside.Count - 1; i >= 0; i--)
            {
                if (missing.Remove(_inside[i].id)) continue;
                if (_inside[i].thing) Destroy(_inside[i].thing);
                _inside.RemoveAt(i);
                changed = true;
            }
            foreach (string id in missing) _inside.Add((id, Catalog.Find(id) is { } kind ? HouseView.Ghost(kind.Model) : null));
            if (!changed && missing.Count == 0) return;
            var taken = new List<Bounds>();
            foreach (var (_, thing) in _inside)
            {
                if (!thing) continue;
                bool fits = HouseView.FindRoom(taken, thing.transform, out var room, out var at, out var turned);
                thing.SetActive(fits); // or it's in there somewhere, under the rest
                if (!fits) continue;
                taken.Add(room);
                thing.transform.SetParent(transform, false);
                thing.transform.SetLocalPositionAndRotation(at, turned);
            }
        }
    }
}
