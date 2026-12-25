using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>A dog, anywhere one can be seen. Like people, it only moves as much time as it's told has gone by.</summary>
    public sealed class DogBody : MonoBehaviour
    {
        const float FadeTime = 0.2f;

        sealed class Pose
        {
            public AnimationClipPlayable Clip;
            public float Length, Time, Weight;
            public bool Loops;
        }

        readonly Dictionary<string, Pose> _poses = new Dictionary<string, Pose>();
        PlayableGraph _graph;
        AnimationMixerPlayable _mixer;
        Pose _pose;
        DogMode? _was;
        Vector3 _last;
        float _small = 1, _stride, _sound;
        string _bark = "dog_bark";
        AudioSource _snore, _pant;

        /// <summary>On a tape, where the camera's microphone does the listening.</summary>
        public bool Muted;

        public static DogBody Make(string coat, Transform parent)
        {
            var dog = new GameObject(coat).AddComponent<DogBody>();
            dog.transform.SetParent(parent, false);
            dog.Build(coat);
            return dog;
        }

        void Build(string coat)
        {
            string breed = Dogs.BodyOf(coat);
            if (breed == "dog_terrier") (_small, _bark) = (0.5f, "dog_bark_small");
            var model = ModelSet.Current.Find(breed);
            if (!model)
            {
                Look.Box("Dog", transform, new Vector3(0, 0.35f, 0) * _small, new Vector3(0.25f, 0.4f, 0.9f) * _small, new Color(0.5f, 0.36f, 0.2f), Layers.Robber, collides: false);
                return;
            }
            var body = Instantiate(model, transform);
            body.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            Skins.Dress(body, coat);
            foreach (var part in body.GetComponentsInChildren<SkinnedMeshRenderer>()) part.updateWhenOffscreen = true;
            foreach (var part in body.GetComponentsInChildren<Transform>()) part.gameObject.layer = Layers.Robber;

            var animator = body.TryGetComponent<Animator>(out var had) ? had : body.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _graph = PlayableGraph.Create("Dog");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var clips = ModelSet.Current.DogClips.Where(c => c && c.name.StartsWith(breed)).ToList();
            _mixer = AnimationMixerPlayable.Create(_graph, clips.Count);
            for (int i = 0; i < clips.Count; i++)
            {
                string name = clips[i].name.Substring(clips[i].name.IndexOf('|') + 1);
                var playable = AnimationClipPlayable.Create(_graph, clips[i]);
                _graph.Connect(playable, 0, _mixer, i);
                _poses[name] = new Pose { Clip = playable, Length = clips[i].length, Loops = name != "sit" && name != "lie_down" && name != "bite" };
            }
            AnimationPlayableOutput.Create(_graph, "Dog", animator).SetSourcePlayable(_mixer);
        }

        public bool IsSmall => _small < 1;

        Transform _head;

        /// <summary>The top of its head, wherever that is just now.</summary>
        public Vector3 Head
        {
            get
            {
                if (!_head) _head = GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Head");
                if (!_head) return transform.TransformPoint(new Vector3(0, 0.75f, 0.28f) * _small);
                // The bone's at the bottom of the skull, level with the ears, and points along its nose.
                var (nose, up) = (_head.up, -_head.forward);
                if (Vector3.Dot(nose, transform.forward) < 0.3f) nose = transform.forward;
                if (up.y < 0.3f) up = Vector3.up;
                return _head.position + (up * 0.09f + nose * 0.06f) * _small;
            }
        }

        void OnEnable() => Crowd.Dogs.Add(this);

        void OnDestroy()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }

        string PoseFor(DogMode mode, float speed) => mode switch
        {
            DogMode.Asleep or DogMode.Drugged => _pose != null && _pose == Find("lie_down") && _pose.Time >= _pose.Length || _pose != null && _pose == Find("sleep") ? "sleep" : "lie_down",
            DogMode.Walking => speed < 0.1f ? "idle" : speed > 3 ? "run" : "walk",
            DogMode.Running => speed < 0.1f ? "idle" : "run",
            DogMode.Sitting => Happy ? "happy" : "sit",
            DogMode.Sniffing => "sniff",
            DogMode.Barking => "bark",
            DogMode.Biting => "bite",
            DogMode.Eating => Find("eat") != null ? "eat" : "sniff",
            _ => "idle",
        };

        /// <summary>The name of what it looks like it's doing.</summary>
        public string Doing => _poses.FirstOrDefault(p => p.Value == _pose).Key;

        Pose Find(string name) => _poses.TryGetValue(name, out var pose) ? pose : null;

        /// <summary>What one of these sounds like.</summary>
        public static string BarkOf(string coat) => Dogs.BodyOf(coat) == "dog_terrier" ? "dog_bark_small" : "dog_bark";

        /// <summary>It's barking at something while it carries on with whatever it's doing.</summary>
        public bool Barks;

        /// <summary>Whoever it belongs to is right here.</summary>
        public bool Happy;

        /// <summary>Puts it somewhere in whatever it's a part of.</summary>
        public void Show(Vector3 at, float yaw, DogMode mode, float dt)
        {
            bool isNew = _was == null;
            float moved = isNew ? 0 : Vector3.Distance(at, _last);
            if (moved > 1.5f) moved = 0;
            float speed = dt > 0 ? moved / dt : 0;
            _last = at;
            transform.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            float back = speed < 0.1f ? NoRoom() : 0;
            _back = isNew ? back : Mathf.MoveTowards(_back, back, BacksUp * dt);
            transform.position -= transform.forward * _back;

            string name = PoseFor(mode, dt > 0 ? speed : 1);
            var pose = Find(name) ?? Find(name == "sleep" ? "lie_down" : name == "happy" ? "idle" : "idle");
            if (pose != _pose && pose != null)
            {
                pose.Time = isNew && !pose.Loops ? pose.Length : 0; // it was already lying there
                _pose = pose;
            }
            if (_pose != null)
            {
                // Steps go by how far it's gone. Everything else goes by the clock.
                float walked = name == "walk" ? moved / (0.95f * _small) * _pose.Length : name == "run" ? moved / (2.4f * _small) * _pose.Length : dt;
                _pose.Time += walked;
                if (_pose == Find("sleep")) { }
                else if (_pose.Loops) _pose.Time %= _pose.Length;
                else _pose.Time = Mathf.Min(_pose.Time, _pose.Length);
                int i = 0;
                foreach (var each in _poses.Values)
                {
                    each.Weight = isNew ? each == _pose ? 1 : 0 : Mathf.MoveTowards(each.Weight, each == _pose ? 1 : 0, dt / FadeTime);
                    float time = each.Time;
                    // The clip looks up at the end of every time around. Asleep, it puts its head down once and then just breathes.
                    if (each == Find("sleep") && time > each.Length * 0.35f) time = each.Length * 0.35f + Mathf.PingPong(time - each.Length * 0.35f, each.Length * 0.2f);
                    each.Clip.SetTime(Mathf.Min(time, each.Length - 0.001f));
                    _mixer.SetInputWeight(i++, each.Weight);
                }
                _graph.Evaluate(0);
            }
            if (!Muted) MakeNoise(mode, moved, dt);
            _was = mode;
        }

        const float Nose = 0.85f, BacksUp = 1.5f;
        float _back;

        /// <summary>How far it has to back up so that its head isn't in the wall it's facing.</summary>
        float NoRoom()
        {
            float reach = Nose * (_small < 1 ? 0.6f : 1);
            var chest = transform.position + Vector3.up * 0.45f * (_small < 1 ? 0.6f : 1);
            return Physics.Raycast(chest, transform.forward, out var wall, reach, 1 << Layers.Solid, QueryTriggerInteraction.Ignore) ? reach - wall.distance : 0;
        }

        void MakeNoise(DogMode mode, float moved, float dt)
        {
            var here = transform.position + Vector3.up * 0.4f;
            bool changed = mode != _was;
            _sound -= dt;
            if (changed) _sound = 0;
            if ((mode == DogMode.Barking || Barks) && _sound <= 0)
            {
                Sounds.Play(_bark, here);
                _sound = Random.Range(0.6f, 1.1f);
            }
            else if (mode == DogMode.Sniffing && _sound <= 0)
            {
                Sounds.Play("dog_sniff", here);
                _sound = Random.Range(1.2f, 2.2f);
            }
            if (changed && _was != null)
            {
                if (mode == DogMode.Biting) Sounds.Play("dog_bite", here);
                else if (mode == DogMode.Eating) Sounds.Play("dog_eat", here);
                else if (_was == DogMode.Asleep) Sounds.Play("dog_collar", here);
            }
            _stride += moved;
            float step = mode == DogMode.Running ? 0.75f : 0.4f;
            if (_stride > step)
            {
                _stride = 0;
                Sounds.Play("dog_paws", here, mode == DogMode.Running ? 1 : 0.6f);
            }
            _snore = Keep(_snore, "dog_snore", mode == DogMode.Asleep || mode == DogMode.Drugged);
            _pant = Keep(_pant, "dog_pant", mode == DogMode.Running);
        }

        AudioSource Keep(AudioSource loop, string name, bool on)
        {
            if (on && !loop) loop = Sounds.Loop(name, transform, Vector3.up * 0.2f);
            if (!loop || !loop.clip || loop.isPlaying == on) return loop;
            if (on) loop.Play();
            else loop.Stop();
            return loop;
        }

        void OnDisable()
        {
            _was = null; // the next time it's seen, it was already doing whatever it's doing
            Crowd.Dogs.Remove(this);
        }
    }
}
