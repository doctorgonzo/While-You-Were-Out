using System.Collections.Generic;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>A garden gate. Nobody can lock it: it swings out of the way of whoever comes near, then shuts behind them.</summary>
    public sealed class SwingGate : MonoBehaviour
    {
        const float Near = 1.1f, OpenAngle = 95, Speed = 260;

        /// <summary>Everybody on foot: you, and anyone else there's a body for.</summary>
        public static readonly HashSet<Transform> Walkers = new HashSet<Transform>();

        Transform _door;

        /// <summary>The part that moves.</summary>
        public Transform Door => _door;

        Quaternion _shut;
        float _angle, _way = 1;
        bool _open;
        string _sound;

        /// <summary>sound is what it starts with: opening and closing are _open and _close.</summary>
        public static void Add(GameObject model, string sound)
        {
            var door = model.transform.Find("fence_gate_door");
            if (!door) return;
            var gate = model.AddComponent<SwingGate>();
            (gate._door, gate._sound) = (door, sound);
            gate._shut = door.localRotation;
        }

        void Update()
        {
            bool open = false;
            foreach (var walker in Walkers)
            {
                var off = walker.position - transform.position;
                if (off.sqrMagnitude > Near * Near) continue;
                if (_angle == 0) _way = Vector3.Dot(off, transform.forward) > 0 ? -1 : 1; // away from them
                open = true;
                break;
            }
            if (open != _open) Sounds.Play(_sound + (open ? "_open" : "_close"), transform.position);
            _open = open;
            float to = open ? OpenAngle : 0;
            if (_angle == to) return;
            _angle = Mathf.MoveTowards(_angle, to, Speed * Time.deltaTime);
            _door.localRotation = Quaternion.Euler(0, _angle * _way, 0) * _shut;
        }
    }
}
