using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// What a fridge, a tap or a lamp looks and sounds like while it's on or open. The open doors are boxes until there
    /// are models for them, which go by the same name with _open on the end.
    /// </summary>
    public sealed class ApplianceView : MonoBehaviour
    {
        static readonly Color White = new Color(0.8f, 0.8f, 0.77f), Chrome = new Color(0.6f, 0.62f, 0.65f), Warm = new Color(1f, 0.82f, 0.55f);

        Appliance _kind;
        Vector3 _size;
        GameObject _open, _running;
        readonly List<Transform> _drops = new List<Transform>();
        AudioSource _sound, _static, _music;
        string _playing; // what _sound is playing, since a radio's changes with the station
        int _channel;
        TvScreen _screen;
        Light _light;
        bool _on, _isOpen, _shown, _near = true;
        static readonly HashSet<ApplianceView> Sounding = new HashSet<ApplianceView>();

        /// <summary>A radio or TV is on somewhere, so the score keeps out of its way.</summary>
        public static bool AnyPlaying { get { Sounding.RemoveWhere(v => !v); return Sounding.Count > 0; } }

        Transform _drawer;
        Vector3 _pushedIn;
        Renderer[] _shut; // what there is to see of it while it's shut, if there's a whole other model for open

        public static ApplianceView Add(Transform body, Placed thing)
        {
            var view = body.gameObject.AddComponent<ApplianceView>();
            (view._kind, view._size) = (Appliance.Of(thing.Id), thing.Box.ToUnity());
            if (thing.Id == "bathtub") view.AddShowerHead();
            foreach (var part in body.GetComponentsInChildren<Transform>())
                if (part.name == "cash_register_drawer") (view._drawer, view._pushedIn) = (part, part.localPosition + Vector3.back * 0.004f); // its front is level with the case
            return view;
        }

        /// <summary>From far off, nobody can hear it and its light doesn't matter.</summary>
        public bool Near
        {
            set
            {
                if (_near == value) return;
                _near = value;
                Refresh();
            }
        }

        /// <summary>Which station a radio is on. A TV keeps its own, on its screen.</summary>
        public int Channel
        {
            set
            {
                if (_channel == value) return;
                _channel = value;
                if (!_kind.IsRadio || _playing == Loop) return;
                if (_shown && _on && _near) Sounds.Play("radio_tune", transform.position);
                if (_sound) Destroy(_sound.gameObject);
                (_sound, _playing) = (null, null);
                Refresh();
            }
        }

        string Loop => _kind.IsRadio ? Stations.Sound(_channel) : LoopOf(_kind.Id);

        public void Show(bool on, bool open)
        {
            if (_shown && on == _on && open == _isOpen) return;
            if (_shown && _near)
            {
                // Not for how it already was when you got here.
                if (open != _isOpen) Sounds.Play(_kind.Id + (open ? "_open" : "_shut"), transform.position);
                if (on != _on && Switching(on) is string sound) Sounds.Play(sound, transform.position);
            }
            (_shown, _on, _isOpen) = (true, on, open);
            if (on && (_kind.IsRadio || _kind.IsTv)) Sounding.Add(this); else Sounding.Remove(this);
            if (_drawer) _drawer.localPosition = _pushedIn + (open ? Vector3.back * 0.28f : Vector3.zero);
            if (open && !_open) _open = MakeOpen();
            if (_open) _open.SetActive(open);
            LetIn(open);
            if (_shut != null)
                foreach (var part in _shut) part.enabled = !open;
            if (_kind.Id == "stove") (TryGetComponent(out HotCoils coils) ? coils : gameObject.AddComponent<HotCoils>()).On = on; // the coils themselves glow
            if (_kind.Id.StartsWith("tree_")) Festive.Light(gameObject, on);
            if (on && !_running) _running = MakeRunning();
            if (_running) _running.SetActive(on);
            Refresh();
        }

        List<Collider> _ways; // the drawer or door that's come open, and what's in there

        /// <summary>
        /// The box around it is from when it was shut, so an open drawer or door has its own, and so does the place where things are
        /// hidden. They're only to point at, and nobody bumps into them.
        /// </summary>
        void LetIn(bool open)
        {
            if (_kind.Hides == null || !open && _ways == null) return;
            if (_ways == null)
            {
                _ways = new List<Collider>();
                foreach (var part in (_drawer ? _drawer : _open ? _open.transform : transform).GetComponentsInChildren<MeshFilter>(true))
                    if (_drawer || _open) AddWay(part.gameObject, part.sharedMesh.bounds.center, part.sharedMesh.bounds.size);
                AddWay(Part("Nook"), new Vector3(0, _kind.Nook.X, _kind.Nook.Y), Vector3.one * 0.24f);
            }
            foreach (var way in _ways)
                if (way) way.enabled = open;
        }

        void AddWay(GameObject part, Vector3 center, Vector3 size)
        {
            part.layer = Layers.Touchable;
            var way = part.AddComponent<BoxCollider>();
            (way.isTrigger, way.center, way.size) = (true, center, size);
            _ways.Add(way);
        }

        string Switching(bool on) => _kind.Id switch
        {
            "toilet" => on ? "toilet_flush" : null,
            "microwave" => on ? "switch_flip" : "microwave_ding",
            "bathtub" or "bathroom_sink" or "counter_sink" => "tap_turn",
            _ when _kind.IsRadio => "radio_click",
            _ => "switch_flip",
        };

        static string LoopOf(string id) => id switch
        {
            "bathtub" => "shower_running", "bathroom_sink" or "counter_sink" => "tap_running", "stove" => "stove_on",
            "microwave" => "microwave_hum", "tv_crt" or "big_screen_tv" => "tv_murmur", "arcade_cabinet" => "arcade_game", _ => null,
        };

        /// <summary>Whatever's in a house is put away while you're far from it, and that stops the sound. It starts again once it's back.</summary>
        void OnEnable() => Refresh();

        void Refresh()
        {
            bool heard = _on && _near && isActiveAndEnabled && Loop != null;
            if (heard && !_sound)
            {
                (_sound, _playing) = (Sounds.Loop(Loop, transform, Vector3.up * _size.y / 2), Loop);
                // Music fills the room, and the stereo carries further than a boombox. (Issue 20)
                if (_kind.IsRadio) (_sound.minDistance, _sound.maxDistance) = (2.5f, _kind.Noise >= 7 ? 16 : 12);
            }
            if (_sound && _sound.isPlaying != heard)
            {
                if (!heard) _sound.Stop();
                else if (_kind.IsRadio) Stations.Catch(_sound); // it's been on the air all along
                else _sound.Play();
            }
            if (_static && !heard) _static.Stop();
            if (_music && !heard) _music.Stop();
            if (_light) _light.enabled = _near;
        }

        GameObject Part(string name)
        {
            var part = new GameObject(name);
            part.transform.SetParent(transform, false);
            return part;
        }

        static Light Glow(Transform parent, Vector3 at, Color color, float bright, float range)
        {
            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.localPosition = at;
            (light.type, light.color, light.intensity, light.range, light.shadows) = (LightType.Point, color, bright, range, LightShadows.None);
            return light;
        }

        GameObject MakeOpen()
        {
            var model = HouseView.Model(_kind.Id + "_open");
            if (model) _shut = GetComponentsInChildren<Renderer>().Where(r => r.enabled && !(_running && r.transform.IsChildOf(_running.transform))).ToArray();
            var part = Part("Open");
            var root = part.transform;
            if (model)
            {
                HouseView.AddModel(model, root, Vector3.zero, White);
                return part;
            }
            void Box(string name, Vector3 at, Vector3 size, Color color, string look = "Solid", Quaternion? turn = null) =>
                Look.Box(name, root, at, size, color, 0, look, collides: false).transform.localRotation = turn ?? Quaternion.identity;
            var (w, h, front) = (_size.x, _size.y, _size.z / 2);
            switch (_kind.Id)
            {
                case "fridge":
                    Box("Inside", new Vector3(0, h * 0.5f, front + 0.004f), new Vector3(w * 0.86f, h * 0.86f, 0.01f), new Color(0.55f, 0.6f, 0.62f));
                    for (int i = 0; i < 3; i++) Box("Shelf", new Vector3(0, h * (0.3f + i * 0.2f), front + 0.02f), new Vector3(w * 0.84f, 0.02f, 0.05f), White);
                    Box("Door", new Vector3(-w / 2 - 0.1f, h * 0.5f, front + w / 2), new Vector3(0.06f, h * 0.96f, w), White, turn: Quaternion.Euler(0, -12, 0));
                    Glow(root, new Vector3(0, h * 0.6f, front + 0.25f), new Color(0.85f, 0.93f, 1), 0.25f, 2.2f);
                    break;
                case "stove":
                    Box("Inside", new Vector3(0, h * 0.42f, front + 0.004f), new Vector3(w * 0.8f, h * 0.45f, 0.01f), new Color(0.03f, 0.03f, 0.03f));
                    Box("Rack", new Vector3(0, h * 0.3f, front + 0.04f), new Vector3(w * 0.78f, 0.012f, 0.08f), Chrome);
                    Box("Door", new Vector3(0, h * 0.18f, front + h * 0.24f), new Vector3(w * 0.86f, 0.05f, h * 0.48f), White);
                    break;
                case "toilet":
                    Box("Inside", new Vector3(0, h + 0.003f, -front + 0.1f), new Vector3(w * 0.8f, 0.008f, 0.13f), new Color(0.1f, 0.2f, 0.25f));
                    Box("Lid", new Vector3(w / 2 + 0.08f, 0.22f, -front + 0.12f), new Vector3(0.03f, 0.44f, 0.2f), White, turn: Quaternion.Euler(0, 0, 14));
                    break;
                case "microwave":
                    Box("Inside", new Vector3(-w * 0.12f, h * 0.5f, front + 0.012f), new Vector3(w * 0.66f, h * 0.75f, 0.01f), new Color(0.3f, 0.29f, 0.26f));
                    Box("Door", new Vector3(-w / 2 - 0.02f, h * 0.5f, front + w * 0.36f), new Vector3(0.03f, h * 0.9f, w * 0.7f), new Color(0.12f, 0.12f, 0.13f), turn: Quaternion.Euler(0, -8, 0));
                    break;
            }
            return part;
        }

        GameObject MakeRunning()
        {
            var part = Part("Running");
            var root = part.transform;
            switch (_kind.Id)
            {
                case "bathtub":
                    Water(root, new Vector3(0, 1.98f, -0.42f), 1.75f, 14, 0.16f);
                    break;
                case "bathroom_sink":
                    Water(root, new Vector3(0, 0.9f, -0.04f), 0.14f, 1, 0);
                    break;
                case "counter_sink":
                    Water(root, new Vector3(0, 1.1f, -0.02f), 0.26f, 1, 0);
                    break;
                case "stove":
                    _light = Glow(root, new Vector3(0, _size.y + 0.25f, 0), new Color(1f, 0.4f, 0.15f), 0.25f, 1.8f);
                    break;
                case "microwave":
                    Look.Box("Window", root, new Vector3(-_size.x * 0.12f, _size.y * 0.5f, _size.z / 2 + 0.012f), new Vector3(_size.x * 0.55f, _size.y * 0.6f, 0.006f), new Color(0.75f, 0.55f, 0.25f), 0, "Glow", collides: false);
                    _light = Glow(root, new Vector3(0, _size.y / 2, _size.z / 2 + 0.2f), Warm, 0.3f, 1.6f);
                    break;
                case "tree_christmas":
                case "tree_aluminum":
                    _light = Glow(root, new Vector3(0, _size.y * 0.6f, 0), Warm, 1.6f, 5);
                    break;
                case "floor_lamp":
                    Look.Box("Bulb", root, new Vector3(0, _size.y + 0.01f, 0), new Vector3(0.12f, 0.02f, 0.12f), Warm, 0, "Glow", collides: false);
                    _light = Glow(root, new Vector3(0, _size.y + 0.12f, 0), Warm, 2.6f, 6);
                    break;
            }
            return part;
        }

        void AddShowerHead()
        {
            var root = Part("Shower").transform;
            if (HouseView.Model("shower_head") is GameObject model && model)
            {
                HouseView.AddModel(model, root, Vector3.zero, Chrome);
                return;
            }
            void Box(Vector3 at, Vector3 size) => Look.Box("Pipe", root, at, size, Chrome, 0, collides: false);
            Box(new Vector3(0, 1.25f, -0.74f), new Vector3(0.03f, 1.6f, 0.03f));
            Box(new Vector3(0, 2.04f, -0.58f), new Vector3(0.03f, 0.03f, 0.34f));
            Box(new Vector3(0, 2, -0.42f), new Vector3(0.15f, 0.03f, 0.15f));
        }

        void Water(Transform root, Vector3 from, float tall, int streams, float wide)
        {
            for (int i = 0; i < streams; i++)
            {
                var off = streams == 1 ? Vector3.zero : Quaternion.Euler(0, i * 137, 0) * Vector3.forward * wide * Mathf.Sqrt((i + 0.5f) / streams);
                var drop = Look.Box("Water", root, from + off + Vector3.down * tall / 2, new Vector3(streams == 1 ? 0.03f : 0.007f, tall, streams == 1 ? 0.03f : 0.007f), new Color(0.75f, 0.88f, 1, streams == 1 ? 0.75f : 0.45f), 0, "Glass", collides: false);
                _drops.Add(drop.transform);
            }
        }

        void Update()
        {
            if (!_on || !_near) return;
            if (_sound && LoopOf(_kind.Id) == "tv_murmur" && (_screen ? _screen : _screen = GetComponentInChildren<TvScreen>()))
            {
                bool fuzz = _screen.IsStatic, music = _screen.IsOnMusic;
                _sound.mute = fuzz || music;
                if (fuzz && !_static) _static = Sounds.Loop("tv_static", transform, Vector3.up * _size.y / 2);
                if (_static && _static.isPlaying != fuzz)
                {
                    if (fuzz) _static.Play();
                    else _static.Stop();
                }
                if (music && !_music) _music = Sounds.Loop(Stations.TvMusic, transform, Vector3.up * _size.y / 2);
                if (_music && _music.isPlaying != music)
                {
                    if (music) Stations.Catch(_music);
                    else _music.Stop();
                }
            }
            foreach (var drop in _drops) drop.localRotation = Quaternion.Euler(Random.value * 1.4f - 0.7f, 0, Random.value * 1.4f - 0.7f);
        }
    }
}
