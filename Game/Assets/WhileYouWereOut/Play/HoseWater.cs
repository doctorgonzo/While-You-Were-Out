using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>What comes out of a garden hose for as long as somebody's holding it. It goes on the nozzle.</summary>
    [DefaultExecutionOrder(50)] // after whoever's holding it has moved their hands
    public sealed class HoseWater : MonoBehaviour
    {
        const int Points = 12;
        const float Speed = 6, Up = 0.25f;
        static readonly Vector3 Mouth = new Vector3(0, 0, 0.13f); // Andy's, from the nozzle's pivot

        /// <summary>Whoever's holding it, who's standing on what it lands on.</summary>
        public Transform Ground;

        LineRenderer _jet;
        AudioSource _sound;

        void Awake()
        {
            _jet = new GameObject("Water").AddComponent<LineRenderer>();
            _jet.transform.SetParent(transform, false);
            (_jet.useWorldSpace, _jet.sharedMaterial, _jet.positionCount) = (true, Look.Material(new Color(0.85f, 0.93f, 1, 0.5f), "Glass"), Points);
            (_jet.startWidth, _jet.endWidth) = (0.02f, 0.16f);
            _jet.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _sound = Sounds.Loop("hose_spray_loop", transform, Mouth);
            (_sound.minDistance, _sound.maxDistance) = (1.5f, 16);
        }

        void OnEnable() => _sound.Play();

        void LateUpdate()
        {
            if (!Ground) return;
            var from = transform.TransformPoint(Mouth);
            var way = (transform.forward + Vector3.up * Up).normalized * Speed;
            // How long until it's fallen as far as the grass.
            float high = Mathf.Max(0, from.y - Ground.position.y), g = -Physics.gravity.y;
            float lands = (way.y + Mathf.Sqrt(Mathf.Max(0, way.y * way.y + 2 * g * high))) / g;
            for (int i = 0; i < Points; i++)
            {
                float t = lands * i / (Points - 1);
                _jet.SetPosition(i, from + way * t + Physics.gravity * (t * t / 2));
            }
        }
    }
}
