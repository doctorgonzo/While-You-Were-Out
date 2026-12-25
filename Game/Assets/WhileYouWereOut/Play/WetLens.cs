using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Water on the camera's lens. Drops land, join up, get too heavy, and run down the glass. They take whatever's in their
    /// way with them and leave a trail that breaks up into little ones. How deep the water is everywhere is kept in a
    /// picture, and the shader bends the view through it. Places are in screen heights, from the bottom left.
    /// </summary>
    public sealed class WetLens : MonoBehaviour
    {
        const int High = 720, MostStamps = 64, MostRunning = 24, MostBeads = 560;
        const float Heavy = 0.031f, Light = 0.012f, Evaporates = 0.0004f, LastDrying = 3, RainDries = 9;
        const float Bead = 0, Trail = 1, Wiped = 2; // what a stamp does

        struct Drop
        {
            public Vector2 At;
            public float Size, Speed, Holds, Lean, NextBead;
        }

        static readonly int Stamps = Shader.PropertyToID("_Stamps"), StampCount = Shader.PropertyToID("_StampCount"), Runners = Shader.PropertyToID("_Runners"),
            RunnerCount = Shader.PropertyToID("_RunnerCount"), Dried = Shader.PropertyToID("_Dried"), Shape = Shader.PropertyToID("_Shape"),
            Water = Shader.PropertyToID("_Water"), Gone = Shader.PropertyToID("_Gone"), Film = Shader.PropertyToID("_Film");

        readonly List<Drop> _beads = new List<Drop>(), _running = new List<Drop>();
        readonly List<Vector4> _stamps = new List<Vector4>();
        readonly Vector4[] _some = new Vector4[MostStamps], _heads = new Vector4[MostRunning];
        RenderTexture _map, _spare, _water;
        Material _look;
        Pass _pass;
        Camera _camera;
        float _wide, _film, _splash, _nextLetGo, _rainedOn;
        bool _shown, _clean = true;

        void Awake()
        {
            _camera = GetComponent<Camera>();
            _look = new Material(Resources.Load<Shader>("Prototype/WetLens"));
            _pass = new Pass(_look);
            Fit();
        }

        /// <summary>As wide as the screen is, which the window or the settings can change.</summary>
        void Fit()
        {
            LetGoOfPictures();
            _wide = (float)Screen.width / Screen.height;
            RenderTexture Make() => new RenderTexture(Mathf.RoundToInt(High * _wide), High, 0, RenderTextureFormat.RHalf) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            (_map, _spare, _water) = (Make(), Make(), Make());
            Clean();
        }

        void OnEnable() => RenderPipelineManager.beginCameraRendering += Draw;
        void OnDisable() => RenderPipelineManager.beginCameraRendering -= Draw;

        void OnDestroy()
        {
            LetGoOfPictures();
            Destroy(_look);
        }

        void LetGoOfPictures()
        {
            foreach (var picture in new[] { _map, _spare, _water })
            {
                if (!picture) continue;
                picture.Release();
                Destroy(picture);
            }
        }

        void Draw(ScriptableRenderContext context, Camera camera)
        {
            if (_shown && camera == _camera && !camera.targetTexture) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(_pass);
        }

        void Clean()
        {
            _beads.Clear();
            _running.Clear();
            _stamps.Clear();
            foreach (var picture in new[] { _map, _spare, _water }) Graphics.Blit(Texture2D.blackTexture, picture);
            (_film, _clean) = (0, true);
        }

        /// <summary>Every frame, whether or not the camera's up: it dries either way.</summary>
        public void Run(bool soaked, float left, bool shown, float dt, float rain = 0)
        {
            // Rain only gets on it while it's up, a drop here and there.
            _rainedOn = rain > 0 && shown ? RainDries : Mathf.Max(0, _rainedOn - dt);
            left = Mathf.Max(left, _rainedOn);
            _shown = shown && left > 0;
            if (left <= 0)
            {
                if (!_clean) Clean();
                return;
            }
            if (dt <= 0) return;
            if (Screen.height > 0 && Mathf.Abs((float)Screen.width / Screen.height - _wide) > 0.01f) Fit();
            _clean = false;
            _film = Mathf.MoveTowards(_film, soaked ? 1 : 0, dt / (soaked ? 0.4f : 12));
            if (soaked) Splash(190 * dt);
            else if (rain > 0 && shown) Splash(14 * rain * dt);
            if (!soaked && left > LastDrying && (_nextLetGo -= dt) <= 0) LetOneGo();
            for (int i = _beads.Count - 1; i >= 0; i--)
            {
                var bead = _beads[i];
                bead.Size -= Evaporates * dt;
                if (bead.Size < 0.002f) _beads.RemoveAt(i);
                else _beads[i] = bead;
            }
            for (int i = _running.Count - 1; i >= 0; i--) Slide(i, dt);
            Paint(Evaporates * dt, Mathf.Clamp01(1 - left / LastDrying));
        }

        void Splash(float drops)
        {
            for (_splash += drops; _splash >= 1; _splash--)
                Land(new Vector2(Random.value * _wide, Random.value), Mathf.Lerp(0.005f, 0.03f, Mathf.Pow(Random.value, 3.2f)));
        }

        /// <summary>A drop hits the glass, and joins whatever's there already.</summary>
        void Land(Vector2 at, float size)
        {
            for (int i = _beads.Count - 1; i >= 0; i--)
            {
                var other = _beads[i];
                float reach = (other.Size + size) * 0.8f;
                if ((other.At - at).sqrMagnitude > reach * reach) continue;
                float mine = size * size, theirs = other.Size * other.Size;
                _stamps.Add(new Vector4(other.At.x, other.At.y, other.Size * 1.3f, Wiped));
                _beads.RemoveAt(i);
                (at, size) = ((at * mine + other.At * theirs) / (mine + theirs), Mathf.Sqrt(mine + theirs));
            }
            var drop = new Drop { At = at, Size = size };
            if (size > Heavy && _running.Count < MostRunning) StartRunning(drop);
            else if (_beads.Count < MostBeads) Rest(drop);
        }

        void Rest(Drop drop)
        {
            _beads.Add(drop);
            _stamps.Add(new Vector4(drop.At.x, drop.At.y, drop.Size, Bead));
        }

        void StartRunning(Drop drop)
        {
            (drop.Speed, drop.Holds, drop.NextBead) = (0, Random.value * 0.3f, Random.Range(0.02f, 0.07f));
            _running.Add(drop);
        }

        /// <summary>One of the fattest ones gives way.</summary>
        void LetOneGo()
        {
            _nextLetGo = Random.Range(0.12f, 0.65f);
            int best = -1;
            for (int i = 0; i < 24 && _beads.Count > 0; i++)
            {
                int pick = Random.Range(0, _beads.Count);
                if (best < 0 || _beads[pick].Size > _beads[best].Size) best = pick;
            }
            if (best < 0 || _beads[best].Size < Light || _running.Count >= MostRunning) return;
            var drop = _beads[best];
            _beads.RemoveAt(best);
            _stamps.Add(new Vector4(drop.At.x, drop.At.y, drop.Size * 1.3f, Wiped));
            drop.Size = Mathf.Max(drop.Size * 1.3f, 0.021f); // there's a film of water all round it
            StartRunning(drop);
        }

        void Slide(int index, float dt)
        {
            var drop = _running[index];
            // They stick, and then they slip.
            if (drop.Holds > 0) drop.Holds -= dt;
            else if (Random.value < 0.9f * dt) drop.Holds = Random.Range(0.1f, 0.7f);
            float aim = drop.Holds > 0 ? 0.004f : 0.5f * Mathf.Pow(drop.Size / Heavy, 2);
            drop.Speed = Mathf.Lerp(drop.Speed, aim, 1 - Mathf.Exp(-(aim > drop.Speed ? 4 : 9) * dt));
            drop.Lean = Mathf.Clamp(drop.Lean + Random.Range(-5f, 5f) * dt, -0.35f, 0.35f);
            float go = drop.Speed * dt;
            // In short enough steps that the trail has no gaps.
            for (float step = Mathf.Max(0.002f, drop.Size * 0.4f); go > 0; go -= step)
            {
                float by = Mathf.Min(go, step);
                _stamps.Add(new Vector4(drop.At.x, drop.At.y, drop.Size, Trail));
                drop.At += new Vector2(drop.Lean, -1) * by;
                drop.Size -= by * 0.018f;
                drop.NextBead -= by;
                if (drop.NextBead > 0) continue;
                drop.NextBead = Random.Range(0.02f, 0.09f);
                float left = drop.Size * Random.Range(0.2f, 0.45f);
                if (_beads.Count < MostBeads) Rest(new Drop { At = drop.At + new Vector2(Random.Range(-0.2f, 0.2f) * drop.Size, drop.Size * 1.5f), Size = left });
            }
            for (int i = _beads.Count - 1; i >= 0; i--)
            {
                var bead = _beads[i];
                var off = bead.At - drop.At;
                float reach = drop.Size + bead.Size * 0.7f;
                if (off.y > drop.Size * 0.4f || off.sqrMagnitude > reach * reach) continue;
                _stamps.Add(new Vector4(bead.At.x, bead.At.y, bead.Size * 1.3f, Wiped));
                _beads.RemoveAt(i);
                drop.Size = Mathf.Min(0.05f, Mathf.Sqrt(drop.Size * drop.Size + bead.Size * bead.Size * 0.6f));
                drop.At.x += off.x * 0.25f;
                drop.Holds = 0;
            }
            if (drop.Size >= Light && drop.At.y > -0.06f)
            {
                _running[index] = drop;
                return;
            }
            _running.RemoveAt(index);
            if (drop.At.y > 0) Rest(drop);
        }

        void Paint(float dried, float gone)
        {
            _look.SetVector(Shape, new Vector4(_wide, 1, 1f / High, 0));
            int done = 0;
            do
            {
                int count = Mathf.Min(MostStamps, _stamps.Count - done);
                for (int i = 0; i < count; i++) _some[i] = _stamps[done + i];
                done += count;
                _look.SetVectorArray(Stamps, _some);
                _look.SetInteger(StampCount, count);
                _look.SetFloat(Dried, dried);
                dried = 0;
                Graphics.Blit(_map, _spare, _look, 0);
                (_map, _spare) = (_spare, _map);
            }
            while (done < _stamps.Count);
            _stamps.Clear();
            if (!_shown) return;

            for (int i = 0; i < _running.Count; i++) _heads[i] = new Vector4(_running[i].At.x, _running[i].At.y, _running[i].Size, Mathf.Clamp01(_running[i].Speed * 2));
            _look.SetVectorArray(Runners, _heads);
            _look.SetInteger(RunnerCount, _running.Count);
            Graphics.Blit(_map, _water, _look, 1);
            _look.SetTexture(Water, _water);
            _look.SetFloat(Gone, gone);
            _look.SetFloat(Film, _film);
        }

        /// <summary>Redraws what the camera sees, through the water.</summary>
        sealed class Pass : ScriptableRenderPass
        {
            readonly Material _look;

            public Pass(Material look)
            {
                (_look, renderPassEvent, requiresIntermediateTexture) = (look, RenderPassEvent.BeforeRenderingPostProcessing, true);
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var pictures = frame.Get<UniversalResourceData>();
                if (pictures.isActiveTargetBackBuffer) return;
                var from = pictures.activeColorTexture;
                var kind = graph.GetTextureDesc(from);
                (kind.name, kind.clearBuffer) = ("Wet lens", false);
                var to = graph.CreateTexture(kind);
                graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(from, to, _look, 2), "Wet lens");
                pictures.cameraColor = to;
            }
        }
    }
}
