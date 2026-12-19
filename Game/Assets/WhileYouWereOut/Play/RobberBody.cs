using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The burglar as other people see them, on tapes and out on the street. Each recorded moment moves the animation on by the
    /// same amount, so the burglar freezes when a tape is paused and keeps step when it's sped up.
    /// </summary>
    public sealed class RobberBody : MonoBehaviour
    {
        const float FadeTime = 0.15f, PitBottom = -3f;

        sealed class Pose
        {
            public AnimationClipPlayable Clip;
            public float Length, Time, Weight;
            public float Stride; // meters walked in one loop, or 0 for poses that play by the clock
            public bool Loops;
        }

        readonly Dictionary<string, Pose> _poses = new Dictionary<string, Pose>();
        PlayableGraph _graph;
        AnimationMixerPlayable _mixer;
        Pose _pose;
        Light _light;
        GameObject _crowbar;
        readonly Dictionary<RobberFlags, GameObject> _tools = new Dictionary<RobberFlags, GameObject>(); // the others
        Transform _headlamp;
        Renderer _lens;
        Material _lensOff;
        Vector3 _last;
        bool _dead, _sitting;

        /// <summary>Without the crowbar.</summary>
        public bool EmptyHanded { get; set; }

        public void Build()
        {
            var model = ModelSet.Current.Find("burglar");
            if (model)
            {
                var body = Instantiate(model, transform);
                body.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>()) skin.updateWhenOffscreen = true;
                var tool = body.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "tool");
                if (tool)
                {
                    _crowbar = AddTool("crowbar", tool);
                    foreach (var other in Toolbelt.All) (_tools[other.Flag] = AddTool(other.Id, tool)).SetActive(false);
                }
                var head = body.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Head");
                if (head) _headlamp = AddHeadlamp(head);
                if (_headlamp) _lens = _headlamp.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name.EndsWith("lens", System.StringComparison.OrdinalIgnoreCase));
                if (_lens) _lensOff = _lens.sharedMaterial;
                foreach (var part in body.GetComponentsInChildren<Transform>()) part.gameObject.layer = Layers.Robber;
                BuildPoses(body);
                // With the arms hanging, the crowbar points ahead and a little down, hook underneath.
                if (_crowbar && _poses.TryGetValue("idle", out _pose))
                {
                    _pose.Weight = 1;
                    LateUpdate();
                    _crowbar.transform.rotation = transform.rotation * Quaternion.LookRotation(new Vector3(0, -0.94f, -0.34f), new Vector3(0, -0.34f, 0.94f));
                    // The saw's blade runs along its -X, with the teeth underneath.
                    foreach (var other in _tools.Values) other.transform.rotation = transform.rotation * Quaternion.LookRotation(Vector3.right, new Vector3(0, 0.87f, 0.5f));
                }
            }
            else Look.Box("Body", transform, Vector3.up * 0.9f, new Vector3(0.45f, 1.8f, 0.3f), Color.black, Layers.Robber, collides: false);

            _light = new GameObject("Flashlight").AddComponent<Light>();
            _light.transform.SetParent(transform, false);
            Flashlight(_light);
            gameObject.SetActive(false);
        }

        void BuildPoses(GameObject body)
        {
            var animator = body.TryGetComponent<Animator>(out var had) ? had : body.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _graph = PlayableGraph.Create("Burglar");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var clips = ModelSet.Current.BurglarClips.Where(c => c).ToList();
            _mixer = AnimationMixerPlayable.Create(_graph, clips.Count);
            for (int i = 0; i < clips.Count; i++)
            {
                string name = clips[i].name.Substring(clips[i].name.IndexOf('|') + 1); // "burglar_rig|walk"
                var playable = AnimationClipPlayable.Create(_graph, clips[i]);
                _graph.Connect(playable, 0, _mixer, i);
                _poses[name] = new Pose
                {
                    Clip = playable, Length = clips[i].length, Loops = name.EndsWith("idle") || name.EndsWith("walk") || name == "run" || name == "sit_drive",
                    Stride = name == "run" ? 2.6f : name.EndsWith("walk") ? 1.6f : 0,
                };
            }
            AnimationPlayableOutput.Create(_graph, "Burglar", animator).SetSourcePlayable(_mixer);
        }

        void OnEnable() => SwingGate.Walkers.Add(transform);
        void OnDisable() => SwingGate.Walkers.Remove(transform);

        void OnDestroy()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }

        /// <summary>Puts a tool in a hand.</summary>
        public static GameObject AddTool(string id, Transform hand)
        {
            var model = ModelSet.Current.Find(id);
            var tool = model
                ? Instantiate(model, hand)
                : StandInTool(id, hand);
            tool.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (var part in tool.GetComponentsInChildren<Transform>()) part.gameObject.layer = Layers.Robber;
            return tool;
        }

        /// <summary>A few boxes in about the right shape, until there's a model.</summary>
        static GameObject StandInTool(string id, Transform hand)
        {
            var tool = new GameObject(id);
            tool.transform.SetParent(hand, false);
            var steel = new Color(0.55f, 0.57f, 0.6f);
            void Part(Vector3 at, Vector3 size, Color color, float lean = 0) =>
                Look.Box("Part", tool.transform, at, size, color, Layers.Robber, collides: false).transform.localRotation = Quaternion.Euler(0, 0, lean);
            switch (id)
            {
                case Toolbelt.Cutters:
                    foreach (int x in new[] { -1, 1 })
                    {
                        Part(new Vector3(x * 0.03f, 0, 0), new Vector3(0.024f, 0.16f, 0.024f), new Color(0.8f, 0.15f, 0.1f), x * -10);
                        Part(new Vector3(x * -0.01f, 0.12f, 0), new Vector3(0.02f, 0.08f, 0.014f), steel, x * 12);
                    }
                    break;
                case Toolbelt.Plank:
                    Part(new Vector3(0, 0.1f, 0), new Vector3(0.18f, 1.2f, 0.035f), new Color(0.68f, 0.5f, 0.3f));
                    break;
                case Toolbelt.Picks:
                    Part(new Vector3(0, -0.02f, 0), new Vector3(0.07f, 0.1f, 0.02f), new Color(0.2f, 0.14f, 0.1f));
                    for (int i = -1; i <= 1; i++) Part(new Vector3(i * 0.022f, 0.08f, 0), new Vector3(0.007f, 0.12f - i * 0.02f, 0.005f), steel, i * -8);
                    break;
                case Toolbelt.Doorstop:
                    for (int i = 0; i < 4; i++) Part(new Vector3(0, i * 0.035f - 0.05f, 0), new Vector3(0.07f, 0.036f, 0.07f - i * 0.016f), new Color(0.75f, 0.35f, 0.12f));
                    break;
                default:
                    Part(Vector3.zero, new Vector3(0.03f, 0.6f, 0.03f), Color.red);
                    break;
            }
            return tool;
        }

        /// <summary>The pivot is in the middle of the strap, so it goes around whatever head it's given.</summary>
        static Transform AddHeadlamp(Transform head)
        {
            var model = ModelSet.Current.Find("headlamp");
            var headlamp = model ? Instantiate(model, head) : new GameObject("Headlamp");
            headlamp.transform.SetParent(head, false);
            headlamp.transform.SetLocalPositionAndRotation(new Vector3(0, 0.11f, 0.01f), Quaternion.identity);
            if (model) return headlamp.transform;
            for (int i = 0; i < 10; i++)
            {
                var outward = Quaternion.Euler(0, i * 36, 0) * Vector3.forward;
                Look.Box("Strap", headlamp.transform, Vector3.Scale(outward, new Vector3(0.088f, 0, 0.102f)), new Vector3(0.064f, 0.028f, 0.006f), new Color(0.75f, 0.12f, 0.1f), Layers.Robber, collides: false)
                    .transform.localRotation = Quaternion.LookRotation(outward);
            }
            Look.Box("Lamp", headlamp.transform, new Vector3(0, 0.005f, 0.12f), new Vector3(0.065f, 0.055f, 0.04f), new Color(0.08f, 0.08f, 0.09f), Layers.Robber, collides: false);
            Look.Box("Lens", headlamp.transform, new Vector3(0, 0.005f, 0.141f), new Vector3(0.045f, 0.038f, 0.006f), new Color(1f, 0.95f, 0.8f), Layers.Robber, collides: false);
            return headlamp.transform;
        }

        public static void Flashlight(Light light)
        {
            light.type = LightType.Spot;
            light.spotAngle = 48;
            light.innerSpotAngle = 20;
            light.range = 14;
            light.intensity = 22;
            light.color = new Color(1f, 0.95f, 0.85f);
            light.shadows = LightShadows.Soft;
        }

        /// <summary>Puts them behind the wheel of whatever they've been made a part of, for good. False if the model can't sit.</summary>
        public bool Sit()
        {
            if (!_poses.TryGetValue("sit_drive", out var pose)) return false;
            _pose = pose;
            _sitting = true;
            _light.enabled = false;
            if (_crowbar) _crowbar.SetActive(false);
            Advance(0, 0, true);
            return true;
        }

        static string PoseFor(RobberFlags flags, float speed, float height)
        {
            bool Is(RobberFlags flag) => (flags & flag) != 0;
            if (Is(RobberFlags.Dead)) return height < -1 ? "fall" : "shocked";
            if (Is(RobberFlags.Airborne)) return Is(RobberFlags.Crouched) ? "climb" : "jump";
            if (Is(RobberFlags.Swinging)) return "swing";
            if (Is(RobberFlags.Carrying)) return "carry_walk"; // standing still, it just stops mid-step
            if (Is(RobberFlags.Crouched)) return speed > 0.2f ? "crouch_walk" : "crouch_idle";
            return speed > 3.2f ? "run" : speed > 0.2f ? "walk" : "idle";
        }

        public void Show(EntityState state) => Show(state, TapeDeck.Interval);

        /// <summary>Shows them as they are now, this long after the last time.</summary>
        public void Show(EntityState state, float time)
        {
            time = Mathf.Max(time, 0.001f);
            var flags = (RobberFlags)state.State;
            var position = state.Position.ToUnity();
            float moved = Vector3.Distance(new Vector3(position.x, 0, position.z), new Vector3(_last.x, 0, _last.z));
            bool jumped = moved > 1; // out of shot for a while, or a different part of the tape
            _last = position;
            _dead = (flags & RobberFlags.Dead) != 0;

            transform.SetPositionAndRotation(position, Quaternion.Euler(0, state.Yaw, 0));
            _light.enabled = (flags & RobberFlags.Light) != 0 && !_dead;
            if (_lens) _lens.sharedMaterial = _light.enabled ? Look.Material(new Color(1f, 0.95f, 0.85f), "Glow") : _lensOff;
            _light.transform.SetLocalPositionAndRotation(new Vector3(0, (flags & RobberFlags.Crouched) != 0 ? 1f : 1.55f, 0.25f), Quaternion.Euler(state.Pitch, 0, 0));
            bool free = !EmptyHanded && (flags & RobberFlags.Carrying) == 0, other = false;
            foreach (var tool in _tools)
            {
                bool held = free && (flags & tool.Key) != 0;
                tool.Value.SetActive(held);
                other |= held;
            }
            if (_crowbar) _crowbar.SetActive(free && !other);

            if (!_poses.TryGetValue(PoseFor(flags, jumped ? 0 : moved / time, position.y), out var pose)) return;
            if (pose != _pose && !pose.Loops) pose.Time = 0;
            _pose = pose;
            Advance(time, jumped ? 0 : moved, jumped);
        }

        void Advance(float time, float moved, bool atOnce)
        {
            _pose.Time += _pose.Stride > 0 ? moved / _pose.Stride * _pose.Length : time;
            _pose.Time = _pose.Loops ? Mathf.Repeat(_pose.Time, _pose.Length) : Mathf.Min(_pose.Time, _pose.Length);
            foreach (var pose in _poses.Values)
                pose.Weight = atOnce ? pose == _pose ? 1 : 0 : Mathf.MoveTowards(pose.Weight, pose == _pose ? 1 : 0, time / FadeTime);
        }

        void LateUpdate()
        {
            if (_pose == null) return;
            if (_dead)
            {
                // The recording stops at the moment of death, so the rest plays out by itself.
                Advance(Time.deltaTime, 0, false);
                if (_last.y < -1) transform.position = Vector3.MoveTowards(transform.position, new Vector3(_last.x, PitBottom, _last.z), 6 * Time.deltaTime);
            }
            if (_sitting) Advance(Time.deltaTime, 0, false);
            float total = _poses.Values.Sum(p => p.Weight);
            int input = 0;
            foreach (var pose in _poses.Values)
            {
                pose.Clip.SetTime(pose.Time);
                _mixer.SetInputWeight(input++, total > 0 ? pose.Weight / total : pose == _pose ? 1 : 0);
            }
            _graph.Evaluate();
            if (_headlamp && _light) _light.transform.position = _headlamp.position + _light.transform.forward * 0.17f;
        }
    }
}
