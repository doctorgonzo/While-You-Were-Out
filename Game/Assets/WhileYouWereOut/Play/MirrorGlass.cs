using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// A mirror that really reflects. A second camera stands where the watcher's reflection would be and looks through the glass,
    /// framed to exactly its edges, so the picture lands on the glass as it is. It only draws for the closest camera that has it in
    /// view, and mirrors take turns, so a wall of them costs about what a few do, and none cost anything when nobody's looking.
    /// </summary>
    public sealed class MirrorGlass : MonoBehaviour
    {
        const int Pixels = 384, SharpPixels = 768; // how tall the picture is, and on high detail
        const float Reach = 12;
        const float Proud = 0.005f; // how far the glass sits off its frame
        const float Clear = 0.01f; // how far in front of the glass the reflection starts
        const int MostTurns = 3; // each one's picture is never more than this many frames old
        static readonly List<MirrorGlass> All = new List<MirrorGlass>();
        static readonly Plane[] Edges = new Plane[6];
        static int _frame, _asking, _asked; // how many want a picture this frame, and how many did last frame

        Vector2 _size;
        Vector3 _from;
        Camera _eye;
        RenderTexture _picture;
        Mesh _glass;
        MeshRenderer _look;
        bool _taken;
        readonly Vector2[] _uv = new Vector2[4];
        readonly Vector3[] _corners = new Vector3[4];

        /// <summary>Where whoever's watching through this camera is. For a mirror that isn't where the camera is: that's behind the wall.</summary>
        public static Vector3 WatchedFrom(Camera camera)
        {
            foreach (var mirror in All)
                if (mirror._eye == camera) return mirror._from;
            return camera.transform.position;
        }

        /// <summary>True for a mirror's own camera.</summary>
        public static bool IsBehind(Camera camera)
        {
            foreach (var mirror in All)
                if (mirror._eye == camera) return true;
            return false;
        }

        /// <summary>For a mirror's own camera, where its glass is and which way that faces.</summary>
        public static bool IsBehind(Camera camera, out Vector3 glass, out Vector3 outward)
        {
            (glass, outward) = (default, default);
            foreach (var mirror in All)
                if (mirror._eye == camera)
                {
                    (glass, outward) = (mirror.transform.position, mirror.transform.forward);
                    return true;
                }
            return false;
        }

        public static MirrorGlass Hang(Transform root, Vector3 box)
        {
            var mirror = new GameObject("Mirror glass").AddComponent<MirrorGlass>();
            mirror.transform.SetParent(root, false);
            mirror.transform.localPosition = Vector3.forward * Mirror.Face;
            mirror._size = new Vector2(box.x, box.y);
            Look.Box("Frame", root, Vector3.forward * (Mirror.Face / 2), new Vector3(box.x + 0.08f, box.y + 0.08f, Mirror.Face), new Color(0.32f, 0.24f, 0.16f), collides: false);
            return mirror;
        }

        void Start()
        {
            float w = _size.x / 2, h = _size.y / 2;
            _corners[0] = new Vector3(-w, -h, Proud);
            _corners[1] = new Vector3(w, -h, Proud);
            _corners[2] = new Vector3(-w, h, Proud);
            _corners[3] = new Vector3(w, h, Proud);
            // Facing the room, where the watcher has -w on their right.
            _glass = new Mesh { name = "Mirror", vertices = _corners, triangles = new[] { 0, 1, 2, 1, 3, 2 }, uv = new Vector2[4] };
            _glass.RecalculateBounds();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _glass;
            int tall = Settings.Quality >= Settings.Detail.High ? SharpPixels : Pixels;
            _picture = new RenderTexture((int)(tall * _size.x / _size.y), tall, 24) { name = "Mirror" };
            var look = _look = gameObject.AddComponent<MeshRenderer>();
            look.sharedMaterial = new Material(Resources.Load<Material>("Prototype/Picture")) { mainTexture = _picture };
            look.shadowCastingMode = ShadowCastingMode.Off;

            _eye = new GameObject("Mirror's eye").AddComponent<Camera>();
            _eye.transform.SetParent(transform, false);
            (_eye.targetTexture, _eye.depth, _eye.enabled) = (_picture, -100, false);
            All.Add(this);
        }

        void OnDestroy()
        {
            All.Remove(this);
            if (_picture) _picture.Release();
            if (_picture) Destroy(_picture);
            if (_look) Destroy(_look.sharedMaterial);
            if (_glass) Destroy(_glass);
        }

        void LateUpdate()
        {
            _eye.enabled = false;
            var watcher = Watcher();
            if (!watcher) return;
            // With more than one in view they take turns. The picture stays where it was taken from, so an old one only looks a frame or two late.
            if (_frame != Time.frameCount) (_frame, _asked, _asking) = (Time.frameCount, _asking, 0);
            int turns = Mathf.Min(_asked, MostTurns), mine = _asking++;
            if (_taken && turns > 1 && (Time.frameCount + mine) % turns != 0) return;
            _taken = true;
            Lamps.Limit(_eye, Settings.Quality == Settings.Detail.Ultra ? 3 : Settings.Quality == Settings.Detail.High ? 2 : 1);
            var normal = transform.forward;
            var middle = transform.position;
            var from = _from = watcher.transform.position;
            float out1 = Vector3.Dot(from - middle, normal);
            var behind = from - 2 * out1 * normal; // the watcher's reflection

            // Look straight through the glass from behind it, starting just past it: the frame and the wall it hangs on aren't drawn.
            _eye.transform.SetPositionAndRotation(behind, Quaternion.LookRotation(normal, transform.up));
            float near = out1 + Proud;
            var right = _eye.transform.right;
            var up = _eye.transform.up;
            float left = float.MaxValue, rightEdge = float.MinValue, bottom = float.MaxValue, top = float.MinValue;
            var at = new Vector2[4];
            for (int i = 0; i < 4; i++)
            {
                var corner = transform.TransformPoint(_corners[i]) - behind;
                at[i] = new Vector2(Vector3.Dot(corner, right), Vector3.Dot(corner, up));
                (left, rightEdge) = (Mathf.Min(left, at[i].x), Mathf.Max(rightEdge, at[i].x));
                (bottom, top) = (Mathf.Min(bottom, at[i].y), Mathf.Max(top, at[i].y));
            }
            for (int i = 0; i < 4; i++) _uv[i] = new Vector2((at[i].x - left) / (rightEdge - left), (at[i].y - bottom) / (top - bottom));
            _glass.uv = _uv;
            float past = (near + Clear) / near; // the edges go out to match
            // Said twice, because shading works out how far off things are from the camera's own numbers, whatever the matrix says.
            (_eye.nearClipPlane, _eye.farClipPlane) = (near * past, Reach + near);
            _eye.projectionMatrix = Matrix4x4.Frustum(left * past, rightEdge * past, bottom * past, top * past, near * past, Reach + near);
            (_eye.cullingMask, _eye.clearFlags, _eye.backgroundColor) = (watcher.cullingMask, CameraClearFlags.SolidColor, new Color(0.05f, 0.05f, 0.06f));
            _eye.enabled = true; // for this one frame
            var self = watcher.GetComponentInParent<MirrorSelf>();
            if (self) self.ShowIn(_eye, middle, normal);
        }

        /// <summary>The closest camera that's on, in front of the glass, and has it in view. The one on screen comes before any that's only for a TV.</summary>
        Camera Watcher()
        {
            Camera best = null;
            float closest = Reach;
            bool onScreen = false;
            var normal = transform.forward;
            foreach (var camera in Camera.allCameras)
            {
                if (camera.cameraType != CameraType.Game || camera == _eye || camera.GetComponentInParent<MirrorGlass>()) continue;
                var off = camera.transform.position - transform.position;
                float far = off.magnitude;
                bool screen = !camera.targetTexture;
                if (far >= Reach || onScreen && !screen || onScreen == screen && far >= closest) continue;
                if (Vector3.Dot(off, normal) < 0.05f) continue;
                GeometryUtility.CalculateFrustumPlanes(camera, Edges);
                if (!GeometryUtility.TestPlanesAABB(Edges, _look.bounds)) continue;
                (best, closest, onScreen) = (camera, far, screen);
            }
            return best;
        }
    }

    /// <summary>
    /// You, as mirrors see you. First person is only a pair of hands, so there's a whole body where you're standing that nothing but a
    /// mirror draws, and mirrors don't draw the hands. It's made the first time you're near one, and only kept up while you are.
    /// </summary>
    [DefaultExecutionOrder(100)] // once you've moved
    public sealed class MirrorSelf : MonoBehaviour
    {
        const int Lingers = 120; // frames after the last mirror, so looking back at it doesn't catch you missing
        const float ArmsLength = 0.55f; // your reflection stays this far back, or your hands would go through the glass and be cut open by it
        const uint Lit = 1 << 1; // the rendering layer for what the light off the wall falls on
        const float Bounced = 0.35f, LitFrom = 1.5f; // how much of the lamplight comes back off the wall, and from how far in front of you

        RobberPlayer _player;
        BreakIn _job;
        RobberBody _body;
        string _wearing;
        int _seen = -Lingers - 1, _since;
        Light _bounce;
        readonly Dictionary<Camera, Vector3> _mirrors = new Dictionary<Camera, Vector3>(); // and where the glass is
        readonly List<Renderer> _parts = new List<Renderer>(), _hands = new List<Renderer>();

        Vector3 _stood; // where your body is before a mirror moves it back

        /// <summary>What you've got on.</summary>
        public string Skin { get; set; }

        public static MirrorSelf Of(RobberPlayer player, BreakIn job)
        {
            var self = player.gameObject.AddComponent<MirrorSelf>();
            (self._player, self._job) = (player, job);
            return self;
        }

        /// <summary>This mirror's looking back at you, this frame.</summary>
        public void ShowIn(Camera mirror, Vector3 glass, Vector3 outward)
        {
            _mirrors[mirror] = glass;
            _seen = Time.frameCount;
            if (_body && _body.gameObject.activeSelf)
                _body.transform.position = _stood + outward * Mathf.Max(0, ArmsLength - Vector3.Dot(_player.transform.position - glass, outward));
        }

        void Update()
        {
            _mirrors.Clear();
            // On the phone, or doing an emote, you're seen from outside already.
            bool near = Time.frameCount - _seen <= Lingers && !_player.OnPhone && !SelfView.IsUp;
            if (_body && _body.gameObject.activeSelf && !near) _body.gameObject.SetActive(false);
            if (!near) return;
            if (_body && _wearing != Skin) Destroy(_body.gameObject);
            if (!_body || _wearing != Skin)
            {
                _body = new GameObject("You, in the mirror").AddComponent<RobberBody>();
                _body.Build(_wearing = Skin);
                (_body.IsYou, _body.EmptyHanded) = (true, _job.Living || _job.Proving);
                _since = Time.frameCount;
                // A wall you're facing throws some of the room's light back at you. Without that, you're only ever seen against the lamp behind you.
                _bounce = new GameObject("Light off the wall").AddComponent<Light>();
                _bounce.transform.SetParent(_body.transform, false);
                (_bounce.type, _bounce.range, _bounce.shadows, _bounce.enabled) = (LightType.Point, 5, LightShadows.None, false);
                _bounce.gameObject.AddComponent<UniversalAdditionalLightData>().renderingLayers = Lit;
            }
            else if (!_body.gameObject.activeSelf) _since = Time.frameCount;
            _body.gameObject.SetActive(true);
            var now = _job.States[_job.Me.Id];
            now.State &= ~(int)RobberFlags.Light; // it's lit already, by the one you're wearing
            (_body.StrungUp, _body.Left) = (_job.IsHanging(now, _job.States), _job.LeftOf(now, _job.States));
            _body.Show(_player.Frame.World(now), Time.deltaTime);
            _stood = _body.transform.position;
            _body.GetComponentsInChildren(true, _parts); // they might have picked something up
            foreach (var part in _parts)
            {
                (part.forceRenderingOff, part.shadowCastingMode) = (true, ShadowCastingMode.Off);
                part.renderingLayerMask |= Lit;
            }
        }

        void Begin(ScriptableRenderContext context, Camera camera)
        {
            if (!_mirrors.TryGetValue(camera, out var glass)) return;
            _player.GetComponentsInChildren(_hands);
            _hands.RemoveAll(h => h.forceRenderingOff);
            foreach (var hand in _hands) hand.forceRenderingOff = true;
            if (!_body || !_body.gameObject.activeSelf || Time.frameCount <= _since) return; // it takes a frame to stand like anybody
            foreach (var part in _parts) if (part) part.forceRenderingOff = false;
            var chest = _player.transform.position + Vector3.up * 1.3f;
            var way = Vector3.ProjectOnPlane(glass - chest, Vector3.up).normalized;
            _bounce.transform.position = chest + way * LitFrom;
            var light = Lamps.Behind(chest, way) * Bounced;
            (_bounce.color, _bounce.intensity) = (light.maxColorComponent > 0 ? light / light.maxColorComponent : Color.black, light.maxColorComponent * LitFrom * LitFrom);
            _bounce.enabled = _bounce.intensity > 0.01f;
        }

        void End(ScriptableRenderContext context, Camera camera)
        {
            if (!_mirrors.ContainsKey(camera)) return;
            if (_bounce) _bounce.enabled = false;
            foreach (var hand in _hands) if (hand) hand.forceRenderingOff = false;
            _hands.Clear();
            foreach (var part in _parts) if (part) part.forceRenderingOff = true;
        }

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
        }

        void OnDestroy()
        {
            if (_body) Destroy(_body.gameObject);
        }
    }
}
