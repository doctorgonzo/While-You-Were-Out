using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// What glass reflects: a picture of everything around you, taken over and over, a side at a time so no frame has to draw much.
    /// All the glass shares the one, taken from where you are. On low and medium it's only the sky. You're
    /// not in it: it's taken from your own eyes, and a stand-in looked worse than nobody.
    /// </summary>
    [NoAutoStaticsCleanup] // the materials are remade when they're gone, and so is this
    public sealed class Reflections : MonoBehaviour
    {
        static readonly int Around = Shader.PropertyToID("_AroundYou"), IsUp = Shader.PropertyToID("_AroundYouIsUp");
        static readonly List<Renderer> Hands = new List<Renderer>();
        static Reflections _only;
        static Material _windshield, _clear, _window, _painted;
        static readonly Dictionary<Mesh, Mesh> Split = new Dictionary<Mesh, Mesh>();

        const float Moved = 0.5f; // far enough for it to look different

        ReflectionProbe _probe;
        int _taking = -1;
        float _next, _soonest;
        Vector3 _took;

        /// <summary>Darker, and shinier, than a window. Null if the shader's missing.</summary>
        public static Material Windshield(Material glass) => _windshield ? _windshield : _windshield = Make("windshield", glass, new Color(0.45f, 0.52f, 0.6f, 0.5f), 0.32f);

        /// <summary>For a car with people in it who are meant to be seen: a quarter of a windshield's shine, and a lot less of a tint.</summary>
        public static Material Clear(Material glass) => _clear ? _clear : _clear = Make("clear glass", glass, new Color(0.6f, 0.68f, 0.75f, 0.15f), 0.08f);

        /// <summary>For the windows of a house or a shop.</summary>
        public static Material Window(Material glass, Color tint) => _window ? _window : _window = Make("window", glass, tint, 0.2f);

        /// <summary>For windows with nothing behind them: dark, and not see-through.</summary>
        static Material Painted()
        {
            if (_painted) return _painted;
            _painted = Make("painted window", null, new Color(0.07f, 0.09f, 0.11f, 1), 0.38f);
            if (_painted) _painted.SetFloat("_ZWrite", 1);
            return _painted;
        }

        /// <summary>Most cars are all one piece, with their windows only painted on. This makes glass of whatever's painted as glass.</summary>
        public static void Glaze(Renderer part, bool all)
        {
            if (!(part.sharedMaterial is { } paint) || paint.name != "palette" || part.sharedMaterials.Length != 1) return;
            if (!part.TryGetComponent<MeshFilter>(out var filter) || !(filter.sharedMesh is { } mesh) || !mesh.isReadable || !(Painted() is { } glass)) return;
            if (all) part.sharedMaterial = glass;
            else if (Apart(mesh) is { } apart) (filter.sharedMesh, part.sharedMaterials) = (apart, new[] { paint, glass });
        }

        /// <summary>The same mesh with its glass split off, or null if it hasn't any.</summary>
        static Mesh Apart(Mesh mesh)
        {
            if (Split.TryGetValue(mesh, out var done) && (done || done is null)) return done;
            var uv = mesh.uv;
            var corners = mesh.triangles;
            List<int> body = new List<int>(corners.Length), glass = new List<int>();
            for (int i = 0; i < corners.Length; i += 3)
            {
                var to = (uv[corners[i]] - GlassPaint).sqrMagnitude < 0.0004f ? glass : body;
                for (int c = 0; c < 3; c++) to.Add(corners[i + c]);
            }
            if (glass.Count == 0) return Split[mesh] = null;
            var apart = Instantiate(mesh);
            (apart.name, apart.subMeshCount) = (mesh.name + " with glass", 2);
            apart.SetTriangles(body, 0);
            apart.SetTriangles(glass, 1);
            return Split[mesh] = apart;
        }

        static readonly Vector2 GlassPaint = new Vector2(0.1875f, 0.8125f); // where glass is on the palette

        static Material Make(string name, Material glass, Color tint, float mirror)
        {
            if (Resources.Load<Shader>("Prototype/ShinyGlass") is not { } shader) return null;
            var made = new Material(shader) { name = name };
            made.SetTexture("_BaseMap", glass ? glass.mainTexture : null);
            made.SetColor("_BaseColor", tint);
            made.SetFloat("_Mirror", mirror);
            if (!_only && Application.isPlaying)
            {
                _only = new GameObject("Reflections").AddComponent<Reflections>();
                DontDestroyOnLoad(_only.gameObject);
            }
            return made;
        }

        void Awake()
        {
            Shader.SetGlobalFloat(IsUp, 0);
            _probe = gameObject.AddComponent<ReflectionProbe>();
            (_probe.mode, _probe.refreshMode, _probe.timeSlicingMode) = (ReflectionProbeMode.Realtime, ReflectionProbeRefreshMode.ViaScripting, ReflectionProbeTimeSlicingMode.IndividualFaces);
            (_probe.hdr, _probe.shadowDistance, _probe.nearClipPlane) = (true, 0, 0.3f);
            _probe.size = Vector3.one * 0.01f; // nothing's inside it, so only the glass that asks for the picture gets it
        }

        void OnDestroy() => Shader.SetGlobalFloat(IsUp, 0);

        /// <summary>The camera that's filling the screen.</summary>
        static Camera Watcher()
        {
            // Every frame, so nothing new is made for it.
            if (_cameras.Length < Camera.allCamerasCount) _cameras = new Camera[Camera.allCamerasCount + 8];
            int count = Camera.GetAllCameras(_cameras);
            Camera top = null;
            for (int i = 0; i < count; i++)
            {
                var c = _cameras[i];
                if (c.cameraType == CameraType.Game && !c.targetTexture && c.cullingMask != 0 && (!top || c.depth > top.depth)) top = c;
            }
            return top;
        }

        static Camera[] _cameras = new Camera[16];

        void LateUpdate()
        {
            var eyes = Watcher();
            if (_taking >= 0)
            {
                if (!_probe.IsFinishedRendering(_taking)) return;
                _taking = -1;
                Shader.SetGlobalTexture(Around, _probe.texture);
                Shader.SetGlobalFloat(IsUp, 1);
            }
            if (!eyes || Time.unscaledTime < _soonest || Time.unscaledTime < _next && (Settings.Quality < Settings.Detail.High || (eyes.transform.position - _took).sqrMagnitude < Moved * Moved)) return;
            var quality = Settings.Quality;
            bool everything = quality >= Settings.Detail.High;
            _next = Time.unscaledTime + (everything ? 1 : quality == Settings.Detail.Medium ? 1.5f : 3);
            _soonest = Time.unscaledTime + 0.8f; // walking would have it taking them one after another, and each is the street drawn six times
            transform.position = _took = eyes.transform.position;
            _probe.resolution = quality == Settings.Detail.Ultra ? 256 : quality == Settings.Detail.Low ? 64 : 128;
            // Your hands would be all over it.
            if (everything && eyes.transform.parent && (eyes.GetComponentInParent<StreetPlayer>() || eyes.GetComponentInParent<RobberPlayer>()))
            {
                eyes.transform.parent.GetComponentsInChildren(true, Hands);
                foreach (var part in Hands)
                    if (part.gameObject.layer == Layers.Robber) part.gameObject.layer = Layers.Yours;
            }
            // Not them, and not the glass itself.
            _probe.cullingMask = everything ? eyes.cullingMask & ~(1 << Layers.Yours | 1 << Layers.Glass) : 0;
            _probe.farClipPlane = Mathf.Min(eyes.farClipPlane, quality == Settings.Detail.Ultra ? 80 : 45);
            bool sky = eyes.clearFlags == CameraClearFlags.Skybox && RenderSettings.skybox;
            (_probe.clearFlags, _probe.backgroundColor) = (sky ? ReflectionProbeClearFlags.Skybox : ReflectionProbeClearFlags.SolidColor, eyes.backgroundColor);
            QualitySettings.realtimeReflectionProbes = true;
            _taking = _probe.RenderProbe();
        }
    }
}
