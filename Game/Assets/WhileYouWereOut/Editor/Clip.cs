using System;
using UnityEditor.Media;
using UnityEngine;
using WhileYouWereOut.Play;

namespace WhileYouWereOut.Editor
{
    /// <summary>
    /// Films the Game view while a test plays, as a silent MP4. The game's clock is tied to the film while it's
    /// running, so the clip is smooth however long each picture takes.
    /// </summary>
    public static class Clip
    {
        const int Rate = 30;

        /// <summary>Plays the game from a script, for tests. It gets how many seconds have been filmed.</summary>
        public sealed class Script : IRobberControls
        {
            public Func<RobberInput> Read;
            RobberInput IRobberControls.Read() => Read();
        }

        const int GrainSide = 512;
        const float GrainSize = 1.5f, GrainStrength = 6.5f; // pixels, and steps out of 255
        static sbyte[] _grain;

        /// <summary>Film grain, for the look of it. It's only on clips, never in the game.</summary>
        static void AddGrain(Texture2D frame)
        {
            if (_grain == null)
            {
                var chance = new System.Random(1);
                _grain = new sbyte[GrainSide * GrainSide];
                // Three added together bunch up around nothing, the way real grain does.
                for (int i = 0; i < _grain.Length; i++) _grain[i] = (sbyte)((chance.NextDouble() + chance.NextDouble() + chance.NextDouble() - 1.5) * 2 * GrainStrength);
            }
            var pixels = frame.GetPixels32();
            int wide = frame.width, dx = UnityEngine.Random.Range(0, GrainSide), dy = UnityEngine.Random.Range(0, GrainSide);
            for (int i = 0; i < pixels.Length; i++)
            {
                int x = (int)(i % wide / GrainSize) + dx & GrainSide - 1, y = (int)(i / wide / GrainSize) + dy & GrainSide - 1;
                var p = pixels[i];
                int light = (p.r + p.g + p.b) / 3;
                int add = _grain[y * GrainSide + x] * (330 - light) / 255; // it shows most in the dark
                pixels[i] = new Color32((byte)Mathf.Clamp(p.r + add, 0, 255), (byte)Mathf.Clamp(p.g + add, 0, 255), (byte)Mathf.Clamp(p.b + add, 0, 255), 255);
            }
            frame.SetPixels32(pixels);
        }

        /// <summary>Each frame gets how many seconds in it is, before it's drawn.</summary>
        public static async Awaitable Film(string path, float seconds, Action<float> each)
        {
            int before = Time.captureFramerate;
            MediaEncoder film = null;
            try
            {
                Time.captureFramerate = Rate;
                for (int i = 0; i < seconds * Rate; i++)
                {
                    each?.Invoke(i / (float)Rate);
                    await Awaitable.EndOfFrameAsync();
                    var shot = ScreenCapture.CaptureScreenshotAsTexture();
                    int wide = shot.width & ~1, high = shot.height & ~1; // video wants even numbers
                    film ??= new MediaEncoder(path, new VideoTrackEncoderAttributes(new H264EncoderAttributes { gopSize = 15, numConsecutiveBFrames = 0, profile = UnityEditor.VideoEncodingProfile.H264High })
                    {
                        frameRate = new MediaRational(Rate), width = (uint)wide, height = (uint)high, includeAlpha = false, targetBitRate = 24_000_000, // grain is hard to squeeze
                    });
                    var frame = new Texture2D(wide, high, TextureFormat.RGBA32, false);
                    frame.SetPixels(shot.GetPixels(0, 0, wide, high));
                    AddGrain(frame);
                    film.AddFrame(frame);
                    UnityEngine.Object.Destroy(shot);
                    UnityEngine.Object.Destroy(frame);
                    await Awaitable.NextFrameAsync();
                }
            }
            finally
            {
                film?.Dispose();
                Time.captureFramerate = before;
            }
        }
    }
}
