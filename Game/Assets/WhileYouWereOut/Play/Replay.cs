using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Remembers the last few seconds of what was on screen, for a bug report. It's only ever in memory, and only goes anywhere if
    /// somebody sends it. The graphics card hands each picture over when it's ready and another thread squeezes it, so the game never waits.
    /// It takes fewer pictures while the game's running slowly, and Settings can turn it off.
    /// </summary>
    [NoAutoStaticsCleanup] // cleared in Reset
    public sealed class Replay : MonoBehaviour
    {
        public const int Rate = 15, Seconds = 10;
        const int High = 540, Widest = 1280, MostAtOnce = 3, LargestShot = 1920;
        const float SlowFrames = 27, SlowFor = 10; // a frame limit of 30 isn't a slow PC
        const float Hitch = 0.5f; // seconds. A frame that long is something loading
        const int SlowRate = 5;

        /// <summary>One moment, as a JPEG, and when it was.</summary>
        public readonly struct Moment
        {
            public readonly byte[] Jpeg;
            public readonly float At;
            public Moment(byte[] jpeg, float at) => (Jpeg, At) = (jpeg, at);
        }

        static Replay _one;

        readonly Queue<Moment> _kept = new Queue<Moment>();
        readonly Stack<byte[]> _spare = new Stack<byte[]>();
        RenderTexture _whole, _small;
        float _next, _wholeAt, _slowSince;
        int _busy, _slowFrames, _run;
        bool _slow;

        /// <summary>A menu's up, so what's on screen isn't the game, and what came before it has to be kept.</summary>
        public static bool Held { private get; set; }

        public static bool IsOff => Settings.Get("replay") == "no";

        /// <summary>The setting. Off forgets what it had, too.</summary>
        public static void Allow(bool on)
        {
            Settings.Set("replay", on ? null : "no");
            if (!on && _one) _one.Forget();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => (_one, Held) = (null, false);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !SystemInfo.supportsAsyncGPUReadback) return;
            _one = new GameObject("Replay").AddComponent<Replay>();
            DontDestroyOnLoad(_one.gameObject);
        }

        IEnumerator Start()
        {
            var end = new WaitForEndOfFrame();
            _slowSince = Time.unscaledTime;
            while (true)
            {
                yield return end;
                // A tape being saved draws at its own speed, and nothing's to be learned from a window nobody's looking at.
                if (Held || StartScreen.IsUp || IsOff || Time.captureFramerate != 0 || !Application.isFocused)
                {
                    (_slowSince, _slowFrames) = (Time.unscaledTime, 0);
                    continue;
                }
                NoticeSpeed();
                if (Time.unscaledTime < _next || _busy >= MostAtOnce) continue;
                float gap = 1f / (_slow ? SlowRate : Rate);
                _next = Mathf.Max(_next + gap, Time.unscaledTime - gap);
                Remember();
            }
        }

        /// <summary>It never gives up altogether, or one bad patch would mean no video until the game's opened again.</summary>
        void NoticeSpeed()
        {
            if (Time.unscaledDeltaTime > Hitch)
            {
                (_slowSince, _slowFrames) = (Time.unscaledTime, 0);
                return;
            }
            _slowFrames++;
            float spent = Time.unscaledTime - _slowSince;
            if (spent < SlowFor) return;
            _slow = _slowFrames / spent < SlowFrames;
            (_slowSince, _slowFrames) = (Time.unscaledTime, 0);
        }

        void Forget()
        {
            _run++; // whatever's still on its way is thrown away when it gets here
            _kept.Clear();
            _spare.Clear();
            Drop(ref _whole);
            Drop(ref _small);
        }

        void OnDestroy() => Forget();

        static void Drop(ref RenderTexture texture)
        {
            if (texture)
            {
                texture.Release();
                Destroy(texture);
            }
            texture = null;
        }

        static void Fit(ref RenderTexture texture, int wide, int high)
        {
            if (texture && texture.width == wide && texture.height == high && texture.IsCreated()) return;
            Drop(ref texture);
            texture = new RenderTexture(wide, high, 0, RenderTextureFormat.ARGB32);
        }

        /// <summary>Copies the screen the right way up. Direct3D counts rows from the top, and hands it over upside down.</summary>
        static void Copy(RenderTexture from, RenderTexture to)
        {
            if (SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(from, to, new Vector2(1, -1), new Vector2(0, 1));
            else Graphics.Blit(from, to);
        }

        void Remember()
        {
            int wide = Mathf.Min(Widest, Mathf.RoundToInt(High * (float)Screen.width / Screen.height)) & ~1; // video wants even numbers
            if (_small && _small.width != wide) Forget(); // the window's another shape now
            Fit(ref _whole, Screen.width, Screen.height);
            Fit(ref _small, wide, High);
            ScreenCapture.CaptureScreenshotIntoRenderTexture(_whole);
            Copy(_whole, _small);
            float at = _wholeAt = Time.unscaledTime;
            int run = _run;
            _busy++;
            Squeeze(_small, 78, _spare, jpeg =>
            {
                _busy--;
                if (jpeg == null || run != _run) return;
                _kept.Enqueue(new Moment(jpeg, at));
                while (_kept.Count > 0 && _kept.Peek().At < at - Seconds) _kept.Dequeue();
            });
        }

        /// <summary>Turns a texture into a JPEG without holding anything up. Done is called on Unity's own thread, with null if it didn't work.</summary>
        static void Squeeze(RenderTexture from, int quality, Stack<byte[]> spare, Action<byte[]> done)
        {
            int wide = from.width, high = from.height;
            AsyncGPUReadback.Request(from, 0, TextureFormat.RGBA32, async reply =>
            {
                byte[] jpeg = null;
                try
                {
                    if (reply.hasError) return;
                    var data = reply.GetData<byte>();
                    var pixels = spare != null && spare.Count > 0 ? spare.Pop() : null;
                    if (pixels == null || pixels.Length != data.Length) pixels = new byte[data.Length];
                    data.CopyTo(pixels);
                    jpeg = await Task.Run(() => ImageConversion.EncodeArrayToJPG(pixels, GraphicsFormat.R8G8B8A8_SRGB, (uint)wide, (uint)high, 0, quality));
                    if (spare != null && spare.Count < MostAtOnce) spare.Push(pixels);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Couldn't keep a picture of the screen: " + e.Message);
                }
                finally
                {
                    done(jpeg);
                }
            });
        }

        // For the report

        /// <summary>Everything it remembers, oldest first.</summary>
        public static Moment[] Moments => _one ? _one._kept.OrderBy(m => m.At).ToArray() : Array.Empty<Moment>();

        /// <summary>The last picture from before the menu, at its full size. False if there isn't one.</summary>
        public static bool LastShot(Action<byte[]> done, out float at)
        {
            at = 0;
            if (!_one || _one._kept.Count == 0 || !_one._whole || !_one._whole.IsCreated()) return false;
            at = _one._wholeAt;
            Shoot(_one._whole, done);
            return true;
        }

        /// <summary>What's on the screen right now. Only at the end of a frame.</summary>
        public static void ShootScreen(Action<byte[]> done)
        {
            var whole = RenderTexture.GetTemporary(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
            ScreenCapture.CaptureScreenshotIntoRenderTexture(whole);
            Shoot(whole, done);
            RenderTexture.ReleaseTemporary(whole);
        }

        static void Shoot(RenderTexture whole, Action<byte[]> done)
        {
            float less = Mathf.Min(1, LargestShot / (float)whole.width);
            var upright = RenderTexture.GetTemporary(Mathf.RoundToInt(whole.width * less), Mathf.RoundToInt(whole.height * less), 0, RenderTextureFormat.ARGB32);
            Copy(whole, upright);
            Squeeze(upright, 85, null, jpeg =>
            {
                RenderTexture.ReleaseTemporary(upright);
                done(jpeg);
            });
        }

        /// <summary>
        /// Makes a video of some moments, a little each frame. Windows does the squeezing. It has no sound, but the file needs a track for it, so that's
        /// silent. Done gets null if this computer can't.
        /// </summary>
        public static IEnumerator Film(Moment[] moments, Action<byte[]> done)
        {
            if (moments.Length < 2)
            {
                done(null);
                yield break;
            }
            string path = Path.Combine(Application.temporaryCachePath, $"bug-{Guid.NewGuid():N}.mp4");
            var page = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Mp4 video = null;
            byte[] made = null;
            try
            {
                var quiet = new float[Mp4.SoundRate / Rate];
                Color32[] pixels = null;
                int all = Mathf.Max(1, Mathf.CeilToInt((moments[moments.Length - 1].At - moments[0].At) * Rate) + 1);
                for (int frame = 0, shown = -1; frame < all; frame++)
                {
                    // They don't come evenly, so each picture of the video is whatever was up at that moment.
                    float at = moments[0].At + frame / (float)Rate;
                    int now = Mathf.Max(0, shown);
                    while (now + 1 < moments.Length && moments[now + 1].At <= at + 0.5f / Rate) now++;
                    if (!Step(() =>
                    {
                        if (now != shown)
                        {
                            page.LoadImage(moments[now].Jpeg);
                            pixels = page.GetPixels32();
                        }
                        video ??= new Mp4(path, page.width, page.height, Rate, 3_000_000);
                        video.Add(pixels);
                        video.Add(quiet, quiet.Length);
                    })) yield break;
                    shown = now;
                    yield return null;
                }
                Step(() =>
                {
                    video.Finish();
                    made = File.ReadAllBytes(path);
                });
            }
            finally
            {
                video?.Dispose();
                Destroy(page);
                Step(() => File.Delete(path));
                done(made);
            }
        }

        /// <summary>False if it's something this computer can't do, like Windows' video on a Mac. The report goes without.</summary>
        static bool Step(Action what)
        {
            try
            {
                what();
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is DllNotFoundException || e is EntryPointNotFoundException || e is NotSupportedException || e is ArgumentException)
            {
                Debug.LogWarning("Couldn't make the video for a bug report: " + e.Message);
                return false;
            }
        }
    }
}
