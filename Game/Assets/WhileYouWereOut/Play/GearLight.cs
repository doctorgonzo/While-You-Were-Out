using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>A light that something else sets off: a floodlight, a strobe, a beacon going round, or a searchlight sweeping the room.</summary>
    public sealed class GearLight : MonoBehaviour
    {
        // The recording goes four times a second. More than three flashes a second can set off a seizure, so it's slowed down to this.
        const float Flashes = 2.5f, Recorded = 4;

        GearKind _kind;
        Light _light, _behind;
        GameObject _face;
        Transform _turns; // a beacon's dome or a searchlight's head
        AudioSource _loop;
        float _for;
        bool _on;

        public static GearLight Add(Transform body, GearKind kind, GameObject model)
        {
            var view = body.gameObject.AddComponent<GearLight>();
            view._kind = kind;
            var turns = model ? model.transform.Find(kind == GearKind.Beacon ? "beacon_light_dome" : "searchlight_head") : null;
            if (!turns && model)
                foreach (var part in model.GetComponentsInChildren<Transform>())
                    if (part.name == "beacon_light_dome" || part.name == "searchlight_head") turns = part;
            view._turns = turns;
            var (at, color, bright, face) = kind switch
            {
                GearKind.Floodlight => (new Vector3(0, -0.04f, 0.22f), new Color(1f, 0.96f, 0.86f), 40f, new Vector3(0.36f, 0.1f, 0.01f)),
                GearKind.Strobe => (new Vector3(0, 0, 0.12f), Color.white, 7f, new Vector3(0.1f, 0.12f, 0.01f)),
                GearKind.Beacon => (new Vector3(0, 0.13f, 0), new Color(1f, 0.12f, 0.06f), 26f, new Vector3(0.05f, 0.1f, 0.05f)),
                _ => (new Vector3(0, 1.35f, 0.23f), new Color(0.95f, 0.98f, 1f), 70f, new Vector3(0.28f, 0.28f, 0.01f)),
            };
            view._light = Make(body, at, color, bright, kind);
            if (kind == GearKind.Beacon) (view._behind = Make(body, at, color, bright, kind)).transform.localRotation = Quaternion.Euler(8, 180, 0);
            view._face = Look.Box("Face", kind == GearKind.Searchlight ? view._light.transform : body, kind == GearKind.Searchlight ? Vector3.zero : at, face, color, 0, "Glow", collides: false);
            if (kind == GearKind.Searchlight) view._face.GetComponent<MeshFilter>().sharedMesh = Round(); // the lamp is
            view.Show(false);
            return view;
        }

        static Mesh _round;

        /// <summary>A disc facing ahead, one across.</summary>
        static Mesh Round()
        {
            if (_round) return _round;
            const int sides = 12;
            var corners = new Vector3[sides + 1];
            var faces = new int[sides * 3];
            corners[0] = Vector3.forward * 0.5f;
            for (int i = 0; i < sides; i++)
            {
                float turn = i * Mathf.PI * 2 / sides;
                corners[i + 1] = new Vector3(Mathf.Cos(turn) * 0.5f, Mathf.Sin(turn) * 0.5f, 0.5f);
                (faces[i * 3], faces[i * 3 + 1], faces[i * 3 + 2]) = (0, i + 1, (i + 1) % sides + 1);
            }
            _round = new Mesh { name = "Lamp", vertices = corners, triangles = faces };
            _round.RecalculateNormals();
            _round.RecalculateBounds();
            return _round;
        }

        static Light Make(Transform body, Vector3 at, Color color, float bright, GearKind kind)
        {
            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(body, false);
            light.transform.localPosition = at;
            (light.color, light.intensity) = (color, bright);
            if (kind == GearKind.Strobe) (light.type, light.range, light.shadows) = (LightType.Point, 6, LightShadows.None);
            else (light.type, light.range, light.shadows) = (LightType.Spot, kind == GearKind.Beacon ? 7 : 12, LightShadows.Soft);
            light.spotAngle = kind == GearKind.Floodlight ? 110 : kind == GearKind.Beacon ? 55 : 32;
            light.innerSpotAngle = light.spotAngle * 0.6f;
            if (kind != GearKind.Strobe) light.transform.localRotation = Quaternion.Euler(kind == GearKind.Floodlight ? 28 : 8, 0, 0);
            return light;
        }

        static string LoopOf(GearKind kind) => kind switch { GearKind.Strobe => "strobe_loop", GearKind.Beacon => "beacon_motor_loop", _ => "light_hum_loop" };

        public void Show(bool on)
        {
            if (_on == on && _loop) return;
            if (_on != on) _for = 0;
            _on = on;
            Lit(on);
            if (on && !_loop)
            {
                _loop = Sounds.Loop(LoopOf(_kind), transform, _light.transform.localPosition);
                if (_kind == GearKind.Strobe) _loop.pitch = Flashes / Recorded;
            }
            if (!_loop) return;
            if (on) _loop.Play(); else _loop.Stop();
        }

        void Lit(bool lit)
        {
            if (_light.enabled != lit) _light.enabled = lit;
            if (_behind && _behind.enabled != lit) _behind.enabled = lit;
            if (_face.activeSelf != lit) _face.SetActive(lit);
        }

        void Update()
        {
            if (!_on) return;
            _for += Time.deltaTime;
            switch (_kind)
            {
                case GearKind.Strobe:
                    Lit(_for * Flashes % 1 < 0.3f);
                    break;
                case GearKind.Beacon:
                    float round = _for * 200;
                    _light.transform.localRotation = Quaternion.Euler(8, round, 0);
                    _behind.transform.localRotation = Quaternion.Euler(8, round + 180, 0);
                    if (_turns) _turns.localRotation = Quaternion.Euler(0, round, 0);
                    break;
                case GearKind.Searchlight:
                    // Slowly from one side to the other, and down a bit, where people are.
                    var way = Quaternion.Euler(10 + Mathf.Sin(_for * 0.9f) * 4, Mathf.Sin(_for * 0.7f) * 55, 0);
                    if (_turns) _turns.localRotation = way;
                    _light.transform.SetLocalPositionAndRotation(new Vector3(0, 1.35f, 0) + way * Vector3.forward * 0.24f, way);
                    break;
            }
        }
    }
}
