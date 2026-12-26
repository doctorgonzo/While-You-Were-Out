using System.Collections.Generic;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The lights on top of a police car or a work truck. The lamps on the model light up in turn, and a beam from each sweeps around the
    /// way a beacon's does. It leaves from the edge of the car, so it never burns out the roof or shines through to the road underneath.
    /// </summary>
    public sealed class FlashingLights : MonoBehaviour
    {
        static readonly Color Red = new Color(1, 0.08f, 0.05f), Blue = new Color(0.1f, 0.2f, 1), Amber = new Color(1, 0.45f, 0.05f);
        static readonly Dictionary<Color, Material> Lit = new Dictionary<Color, Material>();
        const float Wide = 150; // degrees. It fades out from the middle, so there's no edge to it on the road
        // How a lamp looks lit: bright enough to bloom, and purer than the light it casts, or it comes out pink.
        static Color Glow(Color color) => color == Red ? new Color(7, 0.02f, 0.02f) : color == Blue ? new Color(0.03f, 0.18f, 7) : new Color(2.4f, 0.45f, 0.01f);

        sealed class Kind
        {
            public (Vector3 at, Vector3 size, Color color)[] Lamps;
            public Vector2 Edge; // from the middle to the side, and to the front
            public float Turn, Range, Bright; // seconds to go around, meters, and how strong a beam is
        }

        static Kind Police(float side, float front, params (Vector3, Vector3, Color)[] lamps) =>
            new Kind { Lamps = lamps, Edge = new Vector2(side, front), Turn = 0.67f, Range = 26, Bright = 70 };

        static Kind Truck(float side, float front, float high, float forward, float across) => new Kind
        {
            Lamps = new[] { (new Vector3(0, high, forward), new Vector3(across, 0.1f, 0.2f), Amber) },
            Edge = new Vector2(side, front), Turn = 1.1f, Range = 16, Bright = 40,
        };

        // Where the lamps are on each model, in meters. The cable van hasn't got any.
        static readonly Dictionary<string, Kind> Kinds = new Dictionary<string, Kind>
        {
            ["police_car"] = Police(1, 2.6f, (new Vector3(-0.365f, 1.485f, 0.05f), new Vector3(0.63f, 0.13f, 0.26f), Red), (new Vector3(0.365f, 1.485f, 0.05f), new Vector3(0.63f, 0.13f, 0.26f), Blue)),
            ["police_wagon"] = Police(1.05f, 2.8f, (new Vector3(-0.39f, 2.5f, 1.15f), new Vector3(0.68f, 0.12f, 0.26f), Red), (new Vector3(0.39f, 2.5f, 1.15f), new Vector3(0.68f, 0.12f, 0.26f), Blue)),
            ["unmarked_car"] = Police(1, 2.45f, (new Vector3(-0.35f, 1.45f, 0.3f), new Vector3(0.134f, 0.12f, 0.14f), Red)),
            ["bucket_truck"] = Truck(1.35f, 3.9f, 2.6f, 2.4f, 1.61f),
            ["garbage_truck"] = Truck(1.45f, 4.1f, 2.6f, 2.7f, 1.68f),
            ["gas_truck"] = Truck(1.05f, 2.8f, 1.95f, 1.3f, 1.4f),
            ["oil_truck"] = Truck(1.2f, 3.6f, 2.55f, 2.1f, 1.61f),
            ["sewer_truck"] = Truck(1.3f, 4.1f, 2.65f, 2.7f, 1.68f),
            ["telecom_van"] = Truck(1.05f, 2.8f, 2.55f, 1.2f, 1.4f),
            ["water_truck"] = Truck(1.05f, 2.9f, 1.95f, 1.3f, 1.4f),
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Lit.Clear();

        Kind _kind;
        GameObject[] _lamps;

        /// <summary>A police car's, and not a work truck's.</summary>
        public bool IsPolice => _kind.Lamps[0].color != Amber;

        Light[] _beams;
        bool _on;

        /// <summary>Whether they're going. They start off.</summary>
        public bool On
        {
            get => _on;
            set
            {
                if (_on == value) return;
                _on = value;
                Show();
            }
        }

        /// <summary>For a car with this model, or null if it has no lights on top.</summary>
        public static FlashingLights Add(Transform car, string model)
        {
            if (!Kinds.TryGetValue(model, out var kind)) return null;
            var root = new GameObject("Flashing lights");
            root.transform.SetParent(car, false);
            var lights = root.AddComponent<FlashingLights>();
            lights._kind = kind;
            lights._lamps = new GameObject[kind.Lamps.Length];
            lights._beams = new Light[kind.Lamps.Length];
            for (int i = 0; i < kind.Lamps.Length; i++)
            {
                var (at, size, color) = kind.Lamps[i];
                // Just over the lamp that's part of the model, which is what it looks like when it's off.
                var lamp = Look.Box("Lamp", root.transform, at, size + Vector3.one * 0.012f, color, collides: false);
                var glass = lamp.GetComponent<Renderer>();
                glass.sharedMaterial = Glowing(color);
                glass.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var beam = new GameObject("Beam").AddComponent<Light>();
                beam.transform.SetParent(root.transform, false);
                (beam.type, beam.spotAngle, beam.innerSpotAngle, beam.range, beam.intensity, beam.color, beam.shadows) = (LightType.Spot, Wide, Wide * 0.1f, kind.Range, kind.Bright, color, LightShadows.None);
                (lights._lamps[i], lights._beams[i]) = (lamp, beam);
            }
            lights.Show();
            return lights;
        }

        void Update()
        {
            if (_on) Show();
        }

        void Show() => Show(Time.time);

        void Show(float time)
        {
            float turn = Mathf.Repeat(time / _kind.Turn, 1);
            for (int i = 0; i < _lamps.Length; i++)
            {
                // Two of them take turns, and point opposite ways.
                float mine = Mathf.Repeat(turn + (float)i / _lamps.Length, 1);
                bool lit = _on && mine < 0.5f;
                if (_lamps[i].activeSelf != lit) _lamps[i].SetActive(lit);
                _beams[i].enabled = _on;
                if (!_on) continue;
                float way = mine * 360;
                var out_ = Quaternion.Euler(0, way, 0) * Vector3.forward;
                // From where that way crosses the edge of the car, at the height of the lamp.
                float far = 1 / Mathf.Max(Mathf.Abs(out_.x) / _kind.Edge.x, Mathf.Abs(out_.z) / _kind.Edge.y);
                _beams[i].transform.SetLocalPositionAndRotation(new Vector3(out_.x * far, _kind.Lamps[i].at.y, out_.z * far), Quaternion.Euler(0, way, 0));
            }
        }

        static Material Glowing(Color color)
        {
            if (Lit.TryGetValue(color, out var found) && found) return found;
            var lit = new Material(Look.Material(color, "Glow")) { name = "Lamp" };
            lit.SetColor("_EmissionColor", Glow(color));
            return Lit[color] = lit;
        }
    }
}
