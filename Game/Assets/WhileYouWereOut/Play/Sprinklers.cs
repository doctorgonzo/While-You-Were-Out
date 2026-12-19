using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>One lot's lawn sprinklers while they're running. They go by themselves when the water stops.</summary>
    public sealed class Sprinklers : MonoBehaviour
    {
        const int Jets = 6, Points = 12;
        const float Reach = 5.5f, High = 1.7f, TurnsIn = 2.4f;
        static readonly Vector2[] Spots =
        {
            new Vector2(2.5f, -1.6f), new Vector2(13.5f, -1.6f), new Vector2(-1.6f, 5), new Vector2(17.6f, 5), new Vector2(-1.6f, 13), new Vector2(17.6f, 13), new Vector2(8, 17.6f),
        };

        readonly List<(Transform head, LineRenderer[] jets, float turn)> _heads = new List<(Transform, LineRenderer[], float)>();

        /// <summary>In unscaled time.</summary>
        public float Until;

        public static Sprinklers TurnOn(Transform street, Vector3 at, float yaw, float until)
        {
            var sprinklers = new GameObject("Sprinklers").AddComponent<Sprinklers>();
            sprinklers.transform.SetParent(street, false);
            sprinklers.transform.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            sprinklers.Until = until;
            return sprinklers;
        }

        void Start()
        {
            var water = Look.Material(new Color(0.85f, 0.93f, 1, 0.5f), "Glass");
            for (int i = 0; i < Spots.Length; i++)
            {
                var root = new GameObject("Sprinkler").transform;
                root.SetParent(transform, false);
                root.localPosition = new Vector3(Spots[i].x, -0.03f, Spots[i].y);
                Transform head = null;
                if (HouseView.Model("sprinkler"))
                {
                    HouseView.AddModel(HouseView.Model("sprinkler"), root, Vector3.zero, Color.gray);
                    foreach (var part in root.GetComponentsInChildren<Transform>())
                        if (part.name.StartsWith("sprinkler_head")) head = part;
                }
                var jets = new LineRenderer[Jets];
                for (int j = 0; j < Jets; j++)
                {
                    var jet = jets[j] = new GameObject("Water").AddComponent<LineRenderer>();
                    jet.transform.SetParent(root, false);
                    (jet.useWorldSpace, jet.sharedMaterial, jet.positionCount) = (false, water, Points);
                    (jet.startWidth, jet.endWidth) = (0.02f, 0.14f);
                    jet.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                _heads.Add((head, jets, i * 47));
                var sound = Sounds.Loop("sprinkler", root, Vector3.zero);
                (sound.minDistance, sound.maxDistance) = (1.5f, 22);
                sound.Play();
            }
        }

        void Update()
        {
            float left = Until - Time.unscaledTime;
            if (left <= 0)
            {
                Destroy(gameObject);
                return;
            }
            float push = Mathf.Clamp01(left); // the pressure drops at the end
            foreach (var (head, jets, start) in _heads)
            {
                float turn = start + Time.time * 360 / TurnsIn;
                if (head) head.Rotate(Vector3.up, Time.deltaTime * 360 / TurnsIn, Space.World);
                for (int j = 0; j < jets.Length; j++)
                    for (int i = 0; i < Points; i++)
                    {
                        // Further out, the water left the sprinkler longer ago, when it was pointing somewhere else.
                        float t = i / (Points - 1f);
                        var way = Quaternion.Euler(0, turn - t * 34 + j * 360f / Jets, 0) * Vector3.forward;
                        jets[j].SetPosition(i, way * (t * Reach * push) + Vector3.up * (0.15f * (1 - t) + 4 * High * push * t * (1 - t)));
                    }
            }
        }
    }
}
