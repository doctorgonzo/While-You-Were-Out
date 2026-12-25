using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>The doors in a big building. Nobody has to open them: they swing out of the way of whoever comes near, then shut behind them.</summary>
    sealed class AutoDoors
    {
        const float Near = 1.7f, Beside = 0.4f, OpenAngle = 95, Speed = 280;

        sealed class Door
        {
            public Vector3 At, Along;
            public float Half, Angle, Way = 1;
            public bool Open;
            public List<(Transform leaf, Quaternion shut, float turn)> Leaves;
        }

        readonly List<Door> _doors = new List<Door>();
        readonly string _sound;
        readonly Transform _in;

        public AutoDoors(Transform building, string sound) => (_in, _sound) = (building, sound);

        /// <summary>Along is the way its wall runs, in the building. Turn is which way each leaf opens.</summary>
        public void Add(Vector3 at, Vector3 along, float wide, params (Transform leaf, float turn)[] leaves) =>
            _doors.Add(new Door { At = at, Along = along, Half = wide / 2, Leaves = leaves.Where(l => l.leaf).Select(l => (l.leaf, l.leaf.localRotation, l.turn)).ToList() });

        public IEnumerable<Transform> Leaves => _doors.SelectMany(d => d.Leaves.Select(l => l.leaf));

        public void Run(float dt)
        {
            foreach (var door in _doors)
            {
                bool open = false;
                foreach (var walker in SwingGate.Walkers)
                {
                    var off = _in.InverseTransformPoint(walker.position) - door.At;
                    float along = Vector3.Dot(off, door.Along), across = Vector3.Dot(off, Vector3.Cross(door.Along, Vector3.up));
                    if (Mathf.Abs(across) > Near || Mathf.Abs(along) > door.Half + Beside) continue;
                    if (door.Angle == 0) door.Way = across > 0 ? 1 : -1; // away from them
                    open = true;
                    break;
                }
                if (open != door.Open) Sounds.PlayVaried(_sound + (open ? "_open" : "_shut"), _in.TransformPoint(door.At + Vector3.up * 1.4f));
                door.Open = open;
                float to = open ? OpenAngle : 0;
                if (door.Angle == to) continue;
                door.Angle = Mathf.MoveTowards(door.Angle, to, Speed * dt);
                foreach (var (leaf, shut, turn) in door.Leaves) leaf.localRotation = Quaternion.Euler(0, door.Angle * door.Way * turn, 0) * shut;
            }
        }
    }
}
