using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// How this player likes the game: how loud, how fast the mouse is, how wide the view, which keys. It's all one file,
    /// settings.txt, with a name and a value on each line, so it can be read, copied to another PC, or thrown away.
    /// </summary>
    [NoAutoStaticsCleanup] // cleared in Reset
    public static class Settings
    {
        /// <summary>How much there is to draw. Low is for an old laptop.</summary>
        public enum Detail { Low, Medium, High, Ultra }

        static readonly Dictionary<string, string> Kept = new Dictionary<string, string>();
        static readonly Dictionary<string, float> Numbers = new Dictionary<string, float>(); // read once, asked for every frame
        static bool _read, _away; // away is with another window in front
        static (int wide, int high, bool windowed) _window;

        /// <summary>Something was changed. Whatever goes by a setting looks again.</summary>
        public static event Action Changed;

        static string File => Path.Combine(Servers.Folder, "settings.txt");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            Kept.Clear();
            Numbers.Clear();
            (_read, _window, _away, Changed) = (false, default, false, null);
            Application.focusChanged -= ComeAndGo;
            Application.focusChanged += ComeAndGo;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin() => Apply();

        static void Read()
        {
            if (_read) return;
            _read = true;
            try
            {
                if (!System.IO.File.Exists(File)) return;
                foreach (string line in System.IO.File.ReadAllLines(File))
                {
                    int space = line.IndexOf(' ');
                    if (space > 0) Kept[line.Substring(0, space)] = line.Substring(space + 1).Trim();
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
            }
        }

        public static string Get(string name, string otherwise = null)
        {
            Read();
            return Kept.TryGetValue(name, out string value) ? value : otherwise;
        }

        static float Number(string name, float otherwise, float least, float most)
        {
            if (Numbers.TryGetValue(name, out float known)) return known;
            return Numbers[name] = float.TryParse(Get(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? Mathf.Clamp(value, least, most) : otherwise;
        }

        /// <summary>Null puts it back to the usual. Not kept is for a slider that's still being dragged: Save when it's let go.</summary>
        public static void Set(string name, string value, bool keep = true)
        {
            Read();
            // From here on the radios have their own, and don't go along with the TV.
            if (name == "volume.shows" && !Kept.ContainsKey("volume.radios")) Kept["volume.radios"] = Radios.ToString("0.###", CultureInfo.InvariantCulture);
            if (value == null) Kept.Remove(name);
            else Kept[name] = value;
            Numbers.Clear();
            if (keep) Save();
            Apply();
            Changed?.Invoke();
        }

        public static void Set(string name, float value, bool keep = true) => Set(name, value.ToString("0.###", CultureInfo.InvariantCulture), keep);

        public static void Save()
        {
            try
            {
                AtomicFile.Write(File, string.Join("\n", Kept.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{k.Key} {k.Value}")) + "\n");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // It still holds for as long as the game's open.
            }
        }

        /// <summary>Everything back to the usual, except the keys, which have a button of their own, and what to send about crashes and bugs, which isn't ours to change back.</summary>
        public static void ForgetAllBut(string prefix)
        {
            Read();
            foreach (string name in Kept.Keys.Where(k => !k.StartsWith(prefix) && k != "reports" && k != "replay").ToList()) Kept.Remove(name);
            Set("volume", null);
        }

        // Sound, each from 0 to 1. The first is over all the others.
        public static float Volume => Number("volume", 1, 0, 1);
        public static float Noises => Number("volume.noises", 1, 0, 1);
        public static float Surroundings => Number("volume.surroundings", 1, 0, 1);
        public static float Shows => Number("volume.shows", 1, 0, 1);

        /// <summary>Every radio, in a van or a house. They used to go by the TV's slider, so that's where theirs starts.</summary>
        public static float Radios => Number("volume.radios", Shows, 0, 1);

        // Looking around
        public static float MouseSpeed => Number("look.mouse", 1, 0.2f, 3);
        public static float StickSpeed => Number("look.stick", 1, 0.2f, 3);
        public static bool FlipsLook => Get("look.flip") == "yes";

        /// <summary>Driving, whether the view goes back behind the van by itself, and how fast.</summary>
        public static bool Centers => Get("look.center") == "yes";
        public static float CenterSpeed => Number("look.center.speed", 1, 0.2f, 3);

        /// <summary>How wide the view is on foot, in degrees up and down.</summary>
        public static float FieldOfView => Number("view", 70, 60, 100);

        /// <summary>How much the view shakes when you're hit. 0 turns it off.</summary>
        public static float Shake => Number("shake", 1, 0, 1);

        // Picture
        public static bool Windowed => Get("window") == "yes";
        public static Detail Quality => (Detail)Mathf.RoundToInt(Number("detail", 2, 0, 3));

        /// <summary>The most frames it draws in a second. 0 is as many as the screen shows, and AnyFrames is as many as it can. Fewer keeps a laptop cooler.</summary>
        public static int MostFrames => Mathf.RoundToInt(Number("fps", 0, AnyFrames, 240));
        public const int AnyFrames = -1;
        const int AwayFrames = 30;

        /// <summary>Everything written on screen is this many times its usual size.</summary>
        public static float TextSize => Number("text", 1, 0.85f, 1.35f);

        /// <summary>How many lamps cast shadows at once. The rest still give light.</summary>
        public static int ShadowLamps => Quality == Detail.Ultra ? 14 : Quality == Detail.High ? 8 : Quality == Detail.Medium ? 3 : 0;

        /// <summary>How far off a house still has its things and its lamps in it, as a share of the usual.</summary>
        public static float Reach => Quality == Detail.Ultra ? 1.4f : Quality == Detail.High ? 1 : Quality == Detail.Medium ? 0.75f : 0.55f;

        /// <summary>How far you can see down the street, as a share of the least.</summary>
        public static float Distance => Quality == Detail.Ultra ? 1.35f : Quality == Detail.High ? 1.25f : Quality == Detail.Medium ? 1.1f : 1;

        static void ComeAndGo(bool here)
        {
            _away = !here;
            Frames();
        }

        /// <summary>How often to draw. Not while a video's being made, which goes as fast as it can and says when it's done.</summary>
        internal static void Frames()
        {
            if (Application.isEditor || Time.captureFramerate != 0) return;
            bool away = _away && !Application.isBatchMode;
            QualitySettings.vSyncCount = MostFrames == 0 && !away ? 1 : 0; // which also stops the picture tearing
            Application.targetFrameRate = away ? AwayFrames : MostFrames > 0 ? Mathf.Max(MostFrames, 30) : -1;
        }

        /// <summary>Does whatever can be done right away. The rest is asked for by whoever needs it.</summary>
        static void Apply()
        {
            if (!Application.isBatchMode) AudioListener.volume = Volume; // test runs with no window stay silent
            Sounds.Rescale();
            Look.Bloom();
            if (Application.isEditor) return; // the rest would change the project's own files, or the editor's window
            Frames();
            if (UniversalRenderPipeline.asset is { } pipeline)
            {
                // On low, the world is drawn smaller and stretched. The writing isn't.
                pipeline.renderScale = Quality == Detail.Low ? 0.75f : 1;
                // Ultra smooths the edges of everything, and has finer shadows.
                pipeline.msaaSampleCount = Quality == Detail.Ultra ? 4 : 1;
                pipeline.additionalLightsShadowmapResolution = Quality == Detail.Ultra ? 4096 : 2048;
                // The sun and the moon draw everything over again for each cascade, as far out as their shadows go.
                pipeline.mainLightShadowmapResolution = Quality == Detail.Ultra ? 4096 : Quality == Detail.Low ? 1024 : 2048;
                pipeline.shadowDistance = Quality == Detail.Low ? 25 : Quality == Detail.Medium ? 35 : 50;
                pipeline.shadowCascadeCount = Quality == Detail.Low ? 1 : Quality == Detail.Medium ? 2 : 4;
                foreach (var data in pipeline.rendererDataList)
                    foreach (var feature in data.rendererFeatures)
                        if (feature.name == "ScreenSpaceAmbientOcclusion") feature.SetActive(Quality != Detail.Low);
            }
            // A window is three quarters of the screen. Full screen is the whole of it, without taking the screen over, so other windows still work.
            var screen = Screen.currentResolution;
            var wanted = Servers.PlayingAs != null ? (screen.width / 2, screen.height / 2, true) // so four fit
                : Windowed ? (screen.width * 3 / 4, screen.height * 3 / 4, true) : (Display.main.systemWidth, Display.main.systemHeight, false);
            if (wanted == _window) return;
            _window = wanted;
            Screen.SetResolution(wanted.Item1, wanted.Item2, wanted.Item3 ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow);
        }
    }
}
