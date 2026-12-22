using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace WhileYouWereOut.Play
{
    /// <summary>Any animal but a dog. Whoever has it says what it's doing, by the name of the clip. (0.8.9)</summary>
    public sealed class CritterBody : MonoBehaviour
    {
        const float FadeTime = 0.15f;

        sealed class Pose
        {
            public string Name;
            public AnimationClipPlayable Clip;
            public float Length, Time, Weight;
            public bool Loops;
        }

        static readonly HashSet<string> Once = new HashSet<string>
        {
            "startle", "play_dead", "spray", "takeoff", "land", "squawk", "caw", "flap", "cluck", "croak", "hide", "come_out", "rise", "strike", "trip", "sit_down",
            "lie_down", "stretch", "meow", "pounce",
        };

        readonly List<Pose> _poses = new List<Pose>();
        PlayableGraph _graph;
        AnimationMixerPlayable _mixer;
        Pose _pose;
        SkinnedMeshRenderer[] _parts;

        /// <summary>What it is, and what it looks like: "songbird" and "songbird_robin".</summary>
        public string Kind { get; private set; }
        public string Coat { get; private set; }

        /// <summary>What it's doing.</summary>
        public string Clip => _pose?.Name;

        /// <summary>Whatever it was doing only happens once, and it has.</summary>
        public bool Done => _pose == null || !_pose.Loops && _pose.Time >= _pose.Length;
        public bool Seen => _parts != null && System.Array.Exists(_parts, p => p && p.isVisible);
        public IEnumerable<string> Clips => _poses.Select(p => p.Name);

        /// <summary>Null if nobody's made one.</summary>
        public static CritterBody Make(string coat, Transform parent, float size = 1)
        {
            string kind = coat.Substring(0, coat.IndexOf('_'));
            var model = ModelSet.Current.Find(kind);
            if (!model) return null;
            var critter = new GameObject(coat).AddComponent<CritterBody>();
            critter.transform.SetParent(parent, false);
            critter.transform.localScale = Vector3.one * size;
            (critter.Kind, critter.Coat) = (kind, coat);
            critter.Build(model);
            return critter;
        }

        void Build(GameObject model)
        {
            var body = Instantiate(model, transform);
            body.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            Skins.Dress(body, Coat);
            _parts = body.GetComponentsInChildren<SkinnedMeshRenderer>();
            foreach (var part in _parts) part.updateWhenOffscreen = true;
            foreach (var part in body.GetComponentsInChildren<Transform>()) part.gameObject.layer = Layers.Robber;
            var animator = body.TryGetComponent<Animator>(out var had) ? had : body.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _graph = PlayableGraph.Create("Critter");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var clips = ModelSet.Current.CritterClips.Where(c => c && c.name.StartsWith(Kind + "_")).ToList();
            _mixer = AnimationMixerPlayable.Create(_graph, clips.Count);
            for (int i = 0; i < clips.Count; i++)
            {
                string name = clips[i].name.Substring(clips[i].name.IndexOf('|') + 1);
                var playable = AnimationClipPlayable.Create(_graph, clips[i]);
                _graph.Connect(playable, 0, _mixer, i);
                _poses.Add(new Pose { Name = name, Clip = playable, Length = clips[i].length, Loops = !Once.Contains(name) && !(Kind == "toad" && name == "eat") });
            }
            AnimationPlayableOutput.Create(_graph, "Critter", animator).SetSourcePlayable(_mixer);
        }

        void OnDestroy()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }

        public bool Can(string clip) => _poses.Exists(p => p.Name == clip);

        /// <summary>Carries on with this for so long. Something it's already doing carries on from where it was, unless it's to start over.</summary>
        public void Show(string clip, float dt, bool again = false)
        {
            var pose = _poses.Find(p => p.Name == clip) ?? _poses.Find(p => p.Name == "idle");
            if (pose == null) return;
            bool first = _pose == null;
            if (pose != _pose || again) pose.Time = 0;
            _pose = pose;
            pose.Time += dt;
            pose.Time = pose.Loops ? pose.Time % pose.Length : Mathf.Min(pose.Time, pose.Length);
            for (int i = 0; i < _poses.Count; i++)
            {
                var each = _poses[i];
                each.Weight = first ? each == pose ? 1 : 0 : Mathf.MoveTowards(each.Weight, each == pose ? 1 : 0, Mathf.Min(Time.deltaTime, 0.1f) / FadeTime);
                each.Clip.SetTime(Mathf.Min(each.Time, each.Length - 0.001f));
                _mixer.SetInputWeight(i, each.Weight);
            }
            _graph.Evaluate(0);
        }
    }
}
