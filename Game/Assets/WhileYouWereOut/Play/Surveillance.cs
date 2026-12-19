using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Records everything, and notes which camera could see which object at each moment.</summary>
    public sealed class Surveillance : MonoBehaviour
    {
        public const float Interval = 1 / 15f;
        public const float Range = 16, Aspect = 4 / 3f;
        static readonly float[] RobberHeights = { 1.6f, 1.1f, 0.5f };

        BreakIn _breakIn;
        uint[] _seenBy;
        float _next;

        public Recording Recording { get; } = new Recording();

        public static Surveillance Watch(BreakIn breakIn)
        {
            var s = new GameObject("Surveillance").AddComponent<Surveillance>();
            s._breakIn = breakIn;
            s._seenBy = new uint[breakIn.Entities.Length];
            return s;
        }

        void LateUpdate()
        {
            if (_breakIn.Time < _next && !_breakIn.Over) return;
            _next = _breakIn.Time + Interval;
            Sample();
            if (_breakIn.Over) enabled = false;
        }

        void Sample()
        {
            for (int id = 0; id < _seenBy.Length; id++)
            {
                _seenBy[id] = 0;
                for (int c = 0; c < _breakIn.House.Cameras.Count; c++)
                    if (Sees(c, id))
                        _seenBy[id] |= 1u << c;
            }
            Recording.Add(_breakIn, _seenBy);
        }

        bool Sees(int camera, int id)
        {
            var state = _breakIn.States[id];
            var at = state.Position.ToUnity();
            switch (_breakIn.Entities[id].Kind)
            {
                case EntityKind.Robber:
                    float squash = ((RobberFlags)state.State & RobberFlags.Crouched) != 0 ? 0.6f : 1;
                    foreach (float height in RobberHeights)
                        if (Sees(camera, at + Vector3.up * height * squash)) return true;
                    return false;
                case EntityKind.Loot:
                    if (state.State == LootState.Held) return Sees(camera, 0);
                    // Loot that vanished is noticed by whoever was watching the spot.
                    return Sees(camera, at + Vector3.up * 0.1f);
                default:
                    return Sees(camera, at);
            }
        }

        bool Sees(int camera, Vector3 point)
        {
            var def = _breakIn.House.Cameras[camera];
            var from = def.Position.ToUnity();
            var local = Quaternion.Inverse(Quaternion.LookRotation((def.LookAt - def.Position).ToUnity())) * (point - from);
            if (local.z < 0.05f || local.magnitude > Range) return false;
            float tall = Mathf.Tan(def.FieldOfView * 0.5f * Mathf.Deg2Rad) * local.z;
            if (Mathf.Abs(local.y) > tall || Mathf.Abs(local.x) > tall * Aspect) return false;
            // Stop just short, so an object's own collider doesn't hide it.
            var stop = Vector3.MoveTowards(point, from, 0.3f);
            return !Physics.Linecast(from, stop, Layers.SightMask, QueryTriggerInteraction.Ignore);
        }
    }
}
