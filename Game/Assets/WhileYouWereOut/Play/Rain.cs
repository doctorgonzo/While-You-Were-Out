using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Rain or snow around one camera, and the wet street under it. There's never more of it than fits around whoever's looking. It keeps
    /// track of how high the highest thing is over every spot nearby, a few hundred spots a frame, so that it stops at roofs.
    /// </summary>
    [NoAutoStaticsCleanup] // cleared in Reset
    public sealed class Rain : MonoBehaviour
    {
        const int Spots = 64, PerFrame = 220, Drops = 6000, Splashes = 1600;
        const float Wide = 40, Highest = 40, Nothing = -1000;

        static readonly int Tops = Shader.PropertyToID("_Tops"), Middle = Shader.PropertyToID("_Middle"), Wind = Shader.PropertyToID("_Wind"),
            Tint = Shader.PropertyToID("_Tint"), Clock = Shader.PropertyToID("_Clock"), Amount = Shader.PropertyToID("_Amount"), Smoothness = Shader.PropertyToID("_Smoothness"), Snows = Shader.PropertyToID("_Snow");

        /// <summary>How hard it's raining where you are, for everything that only has to be heard.</summary>
        public static float Now { get; private set; }

        /// <summary>Something's keeping the rain off you, whether or not you're in a house.</summary>
        public static bool IsCovered { get; private set; }

        static float _wet;

        /// <summary>There's water on the roads, and nothing over your head.</summary>
        public static bool IsWetUnderfoot => _wet > 0.5f && !IsCovered;

        readonly float[] _tops = new float[Spots * Spots];
        Texture2D _picture;
        Material _look;
        Mesh _mesh;
        MeshRenderer _shown;
        Vector3 _last = Vector3.positiveInfinity;
        int _next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => (Now, IsCovered, _wet) = (0, false, 0);

        public static Rain Make(Transform parent)
        {
            var rain = new GameObject("Rain").AddComponent<Rain>();
            rain.transform.SetParent(parent, false);
            return rain;
        }

        void Awake()
        {
            _picture = new Texture2D(Spots, Spots, TextureFormat.RFloat, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            _look = new Material(Resources.Load<Shader>("Prototype/Rain"));
            _look.SetTexture(Tops, _picture);
            _look.SetTexture("_Flakes", Resources.Load<Texture2D>("Prototype/snowflakes"));
            _mesh = MakeMesh();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _shown = gameObject.AddComponent<MeshRenderer>();
            _shown.sharedMaterial = _look;
            (_shown.shadowCastingMode, _shown.receiveShadows, _shown.lightProbeUsage, _shown.enabled) = (ShadowCastingMode.Off, false, LightProbeUsage.Off, false);
        }

        void OnDestroy()
        {
            (Now, IsCovered) = (0, false); // whatever's drawn next says how wet it is there
            if (_wet > 0) WetGround(0);
            Destroy(_picture);
            Destroy(_look);
            Destroy(_mesh);
        }

        static Mesh MakeMesh()
        {
            const int all = Drops + Splashes;
            var random = new System.Random(5);
            var seeds = new Vector3[all * 4];
            var corners = new Vector4[all * 4];
            var order = new int[all * 6];
            for (int i = 0; i < all; i++)
            {
                var seed = new Vector3((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble());
                bool splash = i >= Drops;
                float joins = splash ? (i - Drops) / (float)Splashes : i / (float)Drops;
                for (int c = 0; c < 4; c++)
                {
                    seeds[i * 4 + c] = seed;
                    corners[i * 4 + c] = new Vector4(c % 2 * 2 - 1, c / 2, splash ? 1 : 0, joins);
                }
                int at = i * 4, to = i * 6;
                (order[to], order[to + 1], order[to + 2], order[to + 3], order[to + 4], order[to + 5]) = (at, at + 2, at + 1, at + 1, at + 2, at + 3);
            }
            var mesh = new Mesh { name = "Rain", vertices = seeds };
            mesh.SetUVs(0, corners);
            mesh.SetTriangles(order, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 60);
            return mesh;
        }

        /// <summary>Every frame, with the camera that's in use. light is from 0 at night to 1 by day.</summary>
        public void Run(Vector3 eyes, float rain, float wet, float light, float snow = 0)
        {
            float fall = Mathf.Max(rain, snow);
            Now = rain;
            WetGround(wet);
            _shown.enabled = fall > 0.01f;
            if (fall <= 0.01f)
            {
                IsCovered = false;
                _last = Vector3.positiveInfinity;
                return;
            }
            bool moved = (eyes - _last).sqrMagnitude > 25;
            _last = eyes;
            for (int i = moved ? _tops.Length : PerFrame; i > 0; i--)
            {
                _next = (_next + 1) % _tops.Length;
                FindTop(_next, eyes);
            }
            _picture.SetPixelData(_tops, 0);
            _picture.Apply(false);
            IsCovered = Physics.Raycast(eyes, Vector3.up, Highest, 1 << Layers.Solid | 1 << Layers.Glass, QueryTriggerInteraction.Ignore);

            transform.position = eyes;
            _look.SetVector(Middle, new Vector4(eyes.x, eyes.y, eyes.z, Wide));
            _look.SetVector(Wind, new Vector4(0.9f, 0, 0.5f, 0) * (snow > 0 ? snow * 0.6f : rain));
            _look.SetFloat(Snows, snow > 0 ? 1 : 0);
            _look.SetFloat(Clock, Time.time % 3600);
            _look.SetFloat(Amount, fall * (Settings.Quality == Settings.Detail.Low ? 0.4f : 1));
            var tint = Color.Lerp(new Color(0.5f, 0.56f, 0.68f), new Color(0.82f, 0.86f, 0.9f), light);
            tint.a = Mathf.Lerp(0.3f, 0.5f, light);
            if (snow > 0) tint = Color.Lerp(new Color(0.42f, 0.45f, 0.53f, 0.85f), new Color(1, 1, 1, 0.95f), light);
            _look.SetColor(Tint, tint);
        }

        /// <summary>The picture repeats, so each spot in it is whichever of the places it stands for is nearest.</summary>
        void FindTop(int spot, Vector3 eyes)
        {
            const float size = Wide / Spots;
            float Near(int cell, float eye)
            {
                float at = (cell + 0.5f) * size;
                return at + Mathf.Round((eye - at) / Wide) * Wide;
            }
            var from = new Vector3(Near(spot % Spots, eyes.x), eyes.y + Highest, Near(spot / Spots, eyes.z));
            _tops[spot] = Physics.Raycast(from, Vector3.down, out var hit, Highest * 2, 1 << Layers.Solid | 1 << Layers.Glass, QueryTriggerInteraction.Ignore) ? hit.point.y : Nothing;
        }

        /// <summary>Roads and sidewalks go dark and shiny. Everything that's the same color shares one material, so it's only set once.</summary>
        static void WetGround(float wet)
        {
            if (Mathf.Abs(wet - _wet) < 0.004f && (wet > 0 || _wet == 0)) return;
            _wet = wet;
            foreach (var (bare, shine) in new[] { (HouseView.StreetColor, 0.86f), (HouseView.SidewalkColor, 0.74f), (HouseView.PathColor, 0.74f), (HouseView.GrassColor, 0.35f) })
            {
                var ground = Look.Material(bare);
                var color = Winter.Ground(bare);
                ground.color = Color.Lerp(color, new Color(color.r * 0.55f, color.g * 0.55f, color.b * 0.6f), wet);
                ground.SetFloat(Smoothness, Mathf.Lerp(0.1f, shine, wet));
            }
        }

        /// <summary>For when there's nothing outdoors to see.</summary>
        public void Stop() => Run(Vector3.zero, 0, 0, 0);
    }
}
