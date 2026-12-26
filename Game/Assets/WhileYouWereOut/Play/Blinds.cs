using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Leaves out the part of the street that can't be seen from the room you're in. Walls don't stop the whole street from being drawn by
    /// themselves, and that's most of the work of drawing a house from inside. Mirrors, and anything else with a camera, count as eyes too.
    /// </summary>
    [DefaultExecutionOrder(200)] // once everybody's moved, and the mirrors know what they're looking at
    public sealed class Blinds : MonoBehaviour
    {
        /// <summary>Something that's either drawn or not: a piece of the street, or a house with everything in it.</summary>
        sealed class Piece
        {
            public Transform Of;
            public bool IsPlace; // a house, where things come and go
            public readonly List<Renderer> Parts = new List<Renderer>();
            public System.Numerics.Vector3 Center, Half; // with its shadow
            public bool Hidden;
            public Square In;
        }

        /// <summary>A square of the street, and all the pieces in it. If none of it shows, none of them have to be looked at.</summary>
        sealed class Square
        {
            public readonly List<Piece> Pieces = new List<Piece>();
            public System.Numerics.Vector3 Low = new System.Numerics.Vector3(float.MaxValue), High = new System.Numerics.Vector3(float.MinValue);
            public bool Hidden; // all of them

            public void Fit(Piece piece)
            {
                Low = System.Numerics.Vector3.Min(Low, piece.Center - piece.Half);
                High = System.Numerics.Vector3.Max(High, piece.Center + piece.Half);
            }
        }

        const float Across = 24;
        const float Lingers = 0.5f; // a mirror or a TV's camera that only draws now and then still counts in between

        const float LongestShadow = 20;

        static Blinds _only;

        readonly List<Piece> _pieces = new List<Piece>(), _places = new List<Piece>();
        readonly Dictionary<(int, int), Square> _squares = new Dictionary<(int, int), Square>();
        readonly HashSet<Renderer> _off = new HashSet<Renderer>();
        Outlook.View[] _views = new Outlook.View[32];
        int _seen; // how many of those there are
        readonly List<Vector3> _eyes = new List<Vector3>(), _were = new List<Vector3>();
        readonly List<(System.Numerics.Vector3 At, System.Numerics.Vector3 Outward)?> _glass = new List<(System.Numerics.Vector3, System.Numerics.Vector3)?>(); // for each of the eyes that's a mirror's
        readonly List<Camera> _free = new List<Camera>(); // for each of the eyes that's a camera out in the open
        readonly List<Vector3> _facing = new List<Vector3>(), _faced = new List<Vector3>(); // which way those look
        readonly List<Camera> _known = new List<Camera>(), _gone = new List<Camera>();
        readonly Dictionary<Camera, (Vector3 At, float Until)> _lately = new Dictionary<Camera, (Vector3 At, float Until)>();
        Camera[] _cameras = new Camera[16];
        Neighborhood _street;
        BreakIn _job;
        Outlook _outlook;
        readonly HashSet<Tile> _rooms = new HashSet<Tile>(); // that anybody's eyes might see into
        HouseFrame _frame; // everything here is worked out in the house you're in
        HouseView _within;
        int _children = -1, _next;
        float _again, _nextPlace;
        bool _drawn;

        /// <summary>What shines in from outside.</summary>
        public Light Moon { get; set; }

        /// <summary>How many things aren't being drawn.</summary>
        public int Hiding => _off.Count;

        /// <summary>Goes up whenever what's hidden might have changed.</summary>
        public static int Changes { get; private set; }

        public static Blinds Hang(Neighborhood street)
        {
            var blinds = street.gameObject.AddComponent<Blinds>();
            blinds._street = street;
            return _only = blinds;
        }

        void OnEnable() => RenderPipelineManager.beginCameraRendering += Begin;

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            Open();
        }

        /// <summary>True if this is outside, and can't be seen from where you are. Nothing that reaches into the house is.</summary>
        public static bool Hides(Bounds box, float slack = 0)
        {
            if (!_only || !_only._drawn) return false;
            System.Numerics.Vector3 center = _only._frame.InHouse(box.center), half = _only._frame.HouseBox(box.extents.ToRules()) + new System.Numerics.Vector3(slack);
            return !_only.IsInside(center, half) && !_only.Sees(center, half);
        }

        bool IsInside(System.Numerics.Vector3 center, System.Numerics.Vector3 half)
        {
            System.Numerics.Vector3 low = center - half, high = center + half, from = _outlook.Low, to = _outlook.High;
            return low.X < to.X && high.X > from.X && low.Y < to.Y && high.Y > from.Y && low.Z < to.Z && high.Z > from.Z;
        }

        bool Sees(in System.Numerics.Vector3 center, in System.Numerics.Vector3 half)
        {
            for (int i = 0; i < _seen; i++)
                if (_views[i].Sees(center, half)) return true;
            return false;
        }

        void LateUpdate()
        {
            if (!FindEyes() || !FindViews())
            {
                Open();
                return;
            }
            bool changed = !_drawn;
            if (_children != transform.childCount || _within != _street.Within?.View || _pieces.Exists(p => !p.Of))
            {
                Gather();
                changed = true;
            }
            else if (_places.Count > 0 && Time.unscaledTime > _nextPlace)
            {
                _nextPlace = Time.unscaledTime + 0.1f;
                Measure(_places[_next = (_next + 1) % _places.Count]); // people come and go, and houses get built
            }
            _drawn = true;
            if (!changed && Time.unscaledTime < _again && SameEyes()) return;
            _again = Time.unscaledTime + 0.25f; // doors open, and the moon moves
            _were.Clear();
            _were.AddRange(_eyes);
            _faced.Clear();
            _faced.AddRange(_facing);
            Changes++;
            foreach (var square in _squares.Values)
            {
                bool none = !Sees((square.Low + square.High) / 2, (square.High - square.Low) / 2);
                if (none && square.Hidden) continue;
                square.Hidden = true;
                foreach (var piece in square.Pieces)
                {
                    bool hide = none || !Sees(piece.Center, piece.Half);
                    square.Hidden &= hide;
                    if (hide == piece.Hidden) continue;
                    piece.Hidden = hide;
                    foreach (var part in piece.Parts) Hide(part, hide);
                }
            }
        }

        void Put(Piece piece)
        {
            var key = (Mathf.FloorToInt(piece.Center.X / Across), Mathf.FloorToInt(piece.Center.Z / Across));
            if (!_squares.TryGetValue(key, out var square)) _squares[key] = square = new Square();
            square.Pieces.Add(piece);
            square.Fit(piece);
            (piece.In, square.Hidden) = (square, false);
            _pieces.Add(piece);
        }

        bool SameEyes()
        {
            if (_eyes.Count != _were.Count || _facing.Count != _faced.Count) return false;
            for (int i = 0; i < _facing.Count; i++)
                if ((_facing[i] - _faced[i]).sqrMagnitude > 1e-6f) return false;
            for (int i = 0; i < _eyes.Count; i++)
                if ((_eyes[i] - _were[i]).sqrMagnitude > 1e-6f) return false;
            return true;
        }

        /// <summary>Everywhere anybody's looking from. False if one of them could be looking at anything.</summary>
        bool FindEyes()
        {
            _eyes.Clear();
            _glass.Clear();
            _free.Clear();
            _facing.Clear();
            _known.Clear();
            if (Camera.allCamerasCount > _cameras.Length) _cameras = new Camera[Camera.allCamerasCount * 2];
            int count = Camera.GetAllCameras(_cameras);
            RobberPlayer you = null;
            for (int i = 0; i < count; i++)
            {
                var camera = _cameras[i];
                if (camera.targetTexture || camera.cullingMask == 0) continue;
                you = camera.GetComponentInParent<RobberPlayer>();
                if (!you) return false; // the builder, the street, or a peephole
            }
            if (!you || you.Job == null) return false;
            if (_job != you.Job)
                (_job, _outlook, _frame, _children) = (you.Job, new Outlook(you.Job), you.Frame, -1);
            _outlook.Tick(Time.time);
            _rooms.Clear();
            for (int i = 0; i < count; i++)
                if (_cameras[i].cullingMask != 0) _lately[_cameras[i]] = (_cameras[i].transform.position, Time.unscaledTime + Lingers);
            // Mirrors take turns and a TV only films a few times a second. Going by who's drawing this frame would have half the street
            // hidden and shown again all the time, which costs more than drawing it.
            _gone.Clear();
            foreach (var seen in _lately)
                if (!seen.Key || seen.Value.Until < Time.unscaledTime) _gone.Add(seen.Key);
            foreach (var camera in _gone) _lately.Remove(camera);
            foreach (var seen in _lately)
            {
                var camera = seen.Key;
                var at = seen.Value.At;
                bool mirror = MirrorGlass.IsBehind(camera, out var glass, out var outward);
                bool free = false;
                if (!mirror) // whoever's looking in a mirror is in the room with it
                {
                    if (_outlook.IsShutIn(_frame.InHouse(at))) _outlook.AddRooms(_frame.InHouse(at), _rooms);
                    else if (camera.targetTexture) free = true; // one of your cameras, out on the wall, on a TV: it sees what's in front of it
                    else return false;
                }
                _eyes.Add(at);
                _free.Add(free ? camera : null);
                if (free) _facing.Add(camera.transform.forward);
                _glass.Add(mirror ? (_frame.InHouse(glass), Way(outward)) : null);
                _known.Add(camera);
            }
            return true;
        }

        /// <summary>Works out what shows from all of them. False if that can't be told.</summary>
        bool FindViews()
        {
            _seen = 0;
            for (int i = 0; i < _eyes.Count; i++)
            {
                if (!(_free[i] is { } camera)) continue;
                var facing = camera.transform;
                float tall = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2) * 1.1f; // and a bit, for whatever's wrong
                Add(Outlook.From(_frame.InHouse(_eyes[i]), Way(facing.forward), Way(facing.right), Way(facing.up), tall * camera.aspect, tall));
            }
            bool shines = Moon && Moon.isActiveAndEnabled && Moon.shadows != LightShadows.None && Moon.intensity > 0.02f;
            foreach (var way in _outlook.Ways)
            {
                if (!_rooms.Contains(way.Inside) || !_outlook.IsClear(way)) continue;
                for (int i = 0; i < _eyes.Count; i++)
                {
                    if (_free[i]) continue;
                    // A mirror only shows what's in front of it. Its camera is behind the wall, right up against whatever else is back there.
                    if (_glass[i] is { } glass && System.Numerics.Vector3.Dot(way.Center - glass.At, glass.Outward)
                        + System.Math.Abs(System.Numerics.Vector3.Dot(way.Side, glass.Outward)) + System.Math.Abs(System.Numerics.Vector3.Dot(way.Up, glass.Outward)) < 0) continue;
                    var view = Outlook.Through(way, _frame.InHouse(_eyes[i]), out bool certain);
                    if (!certain) return false;
                    if (view is { } seen) Add(seen);
                }
                if (shines && Outlook.Along(way, Way(Moon.transform.forward)) is { } beam) Add(beam);
            }
            return true;
        }

        System.Numerics.Vector3 Way(Vector3 way) => _frame.HouseWay(way.ToRules());

        void Add(in Outlook.View view)
        {
            if (_seen == _views.Length) System.Array.Resize(ref _views, _seen * 2);
            _views[_seen++] = view;
        }

        /// <summary>Finds everything out there that stays put. What moves is always drawn: there isn't much of it.</summary>
        void Gather()
        {
            foreach (var part in _off) if (part) part.forceRenderingOff = false;
            _off.Clear();
            _pieces.Clear();
            _squares.Clear();
            _places.Clear();
            (_children, _within) = (transform.childCount, _street.Within?.View);
            foreach (Transform child in transform)
            {
                bool house = child.TryGetComponent<HouseView>(out var view);
                if (house && view == _within) continue;
                if (house || child.TryGetComponent<StorageYard>(out _))
                {
                    var place = new Piece { Of = child, IsPlace = true };
                    Measure(place);
                    Put(place);
                    _places.Add(place);
                }
                else if (!child.TryGetComponent<MonoBehaviour>(out _))
                    foreach (var part in child.GetComponentsInChildren<Renderer>())
                    {
                        if (!part.enabled) continue;
                        var piece = new Piece { Of = child };
                        piece.Parts.Add(part);
                        Fit(piece, part.bounds);
                        Put(piece);
                    }
            }
        }

        /// <summary>Looks over a house again for what's in it now.</summary>
        void Measure(Piece place)
        {
            if (!place.Of) return;
            place.Of.GetComponentsInChildren(true, place.Parts);
            Bounds? all = null;
            foreach (var part in place.Parts)
            {
                if (part.forceRenderingOff != place.Hidden) Hide(part, place.Hidden);
                if (!part.enabled || !part.gameObject.activeInHierarchy) continue;
                var box = part.bounds;
                if (all is { } sum) box.Encapsulate(sum);
                all = box;
            }
            var size = all ?? new Bounds(place.Of.position, Vector3.one);
            size.Expand(1);
            Fit(place, size);
        }

        /// <summary>A shadow can be in sight when what casts it isn't, so that counts as part of it.</summary>
        void Fit(Piece piece, Bounds box)
        {
            if (Moon && Moon.transform.forward is { y: < -0.1f } down && box.max.y > 0.2f)
                box.Encapsulate(new Bounds(box.center + down * Mathf.Min(box.max.y / -down.y, LongestShadow), box.size));
            (piece.Center, piece.Half) = (_frame.InHouse(box.center), _frame.HouseBox(box.extents.ToRules()));
            piece.In?.Fit(piece); // a square only ever grows, which is the safe way to be wrong
        }

        void Hide(Renderer part, bool hide)
        {
            if (!part) return;
            part.forceRenderingOff = hide;
            if (hide) _off.Add(part);
            else _off.Remove(part);
        }

        /// <summary>Everything's drawn again.</summary>
        void Open()
        {
            if (!_drawn) return;
            _drawn = false;
            Changes++;
            foreach (var part in _off) if (part) part.forceRenderingOff = false;
            _off.Clear();
            foreach (var piece in _pieces) piece.Hidden = false;
            foreach (var square in _squares.Values) square.Hidden = false;
        }

        /// <summary>A camera nobody knew about, like one taking a picture for the news, gets to see everything.</summary>
        void Begin(ScriptableRenderContext context, Camera camera)
        {
            if (_drawn && camera.cameraType == CameraType.Game && !_known.Contains(camera)) Open();
        }
    }
}
