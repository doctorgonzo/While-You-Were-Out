using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// A TV. Shows come as sheets of 16 pictures, named tv_something. Until there are any,
    /// it makes its own out of a few fat pixels. After the shows come the news and your own cameras. It goes dark once somebody picks it up, since that unplugs it.
    /// </summary>
    [NoAutoStaticsCleanup] // every picture is made again if it's gone
    public sealed class TvScreen : MonoBehaviour
    {
        const int Across = 4, Frames = Across * Across, Wide = 64, High = 48, HomeMade = 4, News = 100, Nothing = 101, Game = 102, Music = 103;
        const float PerSecond = 6, Brightness = 1.4f;

        static readonly Dictionary<int, Material> Shows = new Dictionary<int, Material>();
        static readonly Dictionary<int, int> Shown = new Dictionary<int, int>();
        static readonly Color32[] Pixels = new Color32[Wide * High];

        Renderer _screen;
        Material _off;
        Light _light;
        int _show;
        Material _live;
        static int _fat = 1; // how many pixels wide the pixels are

        const string NoNews = "QUIET WEEK ON LARCENY LANE. TOO QUIET...";

        /// <summary>What's on the neighborhood news.</summary>
        public static string Headlines { get; set; } = "";

        /// <summary>The latest graffiti, for the news to show a picture of. (0.8.10)</summary>
        public static int[] Painted { get; set; } = System.Array.Empty<int>();

        public static TvScreen Add(Renderer screen, Transform body, int index)
        {
            var tv = screen.gameObject.AddComponent<TvScreen>();
            tv._screen = screen;
            tv._off = screen.sharedMaterial;
            tv._light = new GameObject("TV light").AddComponent<Light>();
            tv._light.transform.SetParent(body, false);
            tv._light.transform.localPosition = body.InverseTransformPoint(screen.bounds.center) + Vector3.forward * 0.45f; // models face forward
            tv._light.type = LightType.Point;
            tv._light.range = 3.5f;
            tv._light.shadows = LightShadows.None;
            tv.On = false;
            return tv;
        }

        /// <summary>What it's part of, and the corner of the screen where the little light goes, from there.</summary>
        public Transform Body => _light.transform.parent;
        public Vector3 Corner
        {
            get
            {
                var glass = _screen.localBounds;
                Vector3 low = Vector3.positiveInfinity, high = Vector3.negativeInfinity;
                for (int i = 0; i < 8; i++)
                {
                    var at = Body.InverseTransformPoint(_screen.transform.TransformPoint(glass.center + Vector3.Scale(glass.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))));
                    (low, high) = (Vector3.Min(low, at), Vector3.Max(high, at));
                }
                return new Vector3(low.x + 0.03f, low.y + 0.03f, high.z); // models face forward, so that's the bottom right to anybody watching
            }
        }

        static List<Texture2D> _sheets;
        static ModelSet _sheetsFrom;

        /// <summary>Looked up once. Forty TVs asking every frame was most of the work of a street.</summary>
        static List<Texture2D> Sheets
        {
            get
            {
                if (_sheets != null && _sheetsFrom == ModelSet.Current && _sheets.TrueForAll(s => s)) return _sheets;
                _sheetsFrom = ModelSet.Current;
                return _sheets = _sheetsFrom.Art.Where(a => a && a.name.StartsWith("tv_") && a.name != "tv_news").ToList(); // the news is our own
            }
        }
        static int ShowCount => Sheets.Count is int n and > 0 ? n : HomeMade;

        /// <summary>The shows, the news, your cameras, the music channel, and your photos. Each new one goes last, so a TV left on an older one still is.</summary>
        public static int ChannelCount => Mathf.Min(ShowCount + 4, Rules.Appliance.Channels);

        static int NewsChannel => ChannelCount - 4;
        static int CamerasChannel => ChannelCount - 3;
        static int MusicChannel => ChannelCount - 2;
        static int PhotosChannel => ChannelCount - 1;

        /// <summary>What it's turned to. The server only knows the number.</summary>
        public int Channel
        {
            get => _show;
            set => _show = value % ChannelCount;
        }

        /// <summary>It's an arcade machine, so it only ever plays the one thing, by itself.</summary>
        public bool IsGame { get; set; }

        public bool IsOnCameras => !IsGame && _show == CamerasChannel;

        /// <summary>On the channel that only plays music.</summary>
        public bool IsOnMusic => !IsGame && _show == MusicChannel;

        /// <summary>On your camera roll.</summary>
        public bool IsOnPhotos => !IsGame && _show == PhotosChannel;

        /// <summary>The photo up on the photos channel, if this one's yours and you're there.</summary>
        public Texture Photo { get; set; }

        /// <summary>Turned to the cameras or the photos, and there aren't any.</summary>
        public bool IsStatic => On && (IsOnCameras && !Feed || IsOnPhotos && !Photo);

        /// <summary>What your cameras see, if this one's yours and you're there.</summary>
        public Texture Feed { get; set; }

        public bool On
        {
            get => enabled;
            set
            {
                enabled = _light.enabled = value;
                _screen.sharedMaterial = value ? Play() : _off;
            }
        }

        void Update()
        {
            _screen.sharedMaterial = Play();
            float t = Time.time * 1.7f + _show * 10;
            _light.intensity = 0.5f + Mathf.PerlinNoise(t, 0.5f);
            _light.color = Color.Lerp(new Color(0.55f, 0.7f, 1f), new Color(1f, 0.85f, 0.75f), Mathf.PerlinNoise(0.5f, t * 0.4f));
        }

        Material Play()
        {
            if (IsOnCameras && Feed) return Live(Feed);
            if (IsOnPhotos && Photo) return Live(Photo);
            var sheets = Sheets;
            int show = IsGame ? Game : IsOnCameras || IsOnPhotos ? Nothing : IsOnMusic ? Music : _show == NewsChannel ? News : _show, frame = (int)(Time.time * PerSecond);
            if (show == News && (NewsReel.Length > 0 || Painted.Length > 0))
            {
                // The anchor, the tape, the anchor again, and then whatever's turned up on somebody's wall.
                float reel = NewsReel.Length > 0 ? AnchorTime + NewsReel.Length + Pause : 0, wall = Painted.Length > 0 ? AnchorTime + WallTime : 0;
                float at = Time.time % (reel + wall);
                if (at < reel)
                {
                    if (at >= AnchorTime && Footage(at - AnchorTime) is Material tape) return tape;
                }
                else if (at - reel >= AnchorTime && Footage(-1, Painted[(int)(Time.time / (reel + wall)) % Painted.Length]) is Material piece) return piece;
            }
            bool drawn = sheets.Count == 0 || show >= News;
            if (!Shows.TryGetValue(show, out var material) || !material || !material.GetTexture("_EmissionMap"))
            {
                Shown.Remove(show);
                Texture picture = !drawn ? sheets[show] : new Texture2D(Wide, High, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                material = Shows[show] = new Material(Look.Material(Color.black, "Glow")) { name = "TV" };
                material.SetColor("_EmissionColor", Color.white * Brightness);
                material.SetFloat("_Smoothness", 0); // or its own light washes out the picture
                material.SetTexture("_EmissionMap", picture);
                if (!drawn) material.SetTextureScale("_BaseMap", Vector2.one / Across);
            }
            // Every TV with the same show on is showing the same moment of it.
            if (Shown.TryGetValue(show, out int last) && last == frame) return material;
            Shown[show] = frame;
            if (!drawn) material.SetTextureOffset("_BaseMap", new Vector2(frame % Across, Across - 1 - frame % Frames / Across) / Across);
            else Draw((Texture2D)material.GetTexture("_EmissionMap"), show, frame);
            return material;
        }

        void OnDestroy()
        {
            if (_live) Destroy(_live); // the shows are everybody's
        }

        Material Live(Texture picture)
        {
            if (!_live)
            {
                _live = new Material(Look.Material(Color.black, "Glow")) { name = "TV" };
                _live.SetColor("_EmissionColor", Color.white * Brightness);
                _live.SetFloat("_Smoothness", 0);
            }
            if (_live.GetTexture("_EmissionMap") != picture) _live.SetTexture("_EmissionMap", picture);
            return _live;
        }

        // The homemade shows

        static void Fill(int x, int y, int w, int h, Color32 color)
        {
            (x, y, w, h) = (x * _fat, y * _fat, w * _fat, h * _fat);
            for (int i = Mathf.Max(x, 0); i < Mathf.Min(x + w, Wide); i++)
                for (int j = Mathf.Max(y, 0); j < Mathf.Min(y + h, High); j++) Pixels[j * Wide + i] = color;
        }

        static int Bounce(int t, int within) => within - Mathf.Abs(t % (within * 2) - within);

        static void Draw(Texture2D picture, int show, int frame)
        {
            const int wide = Wide / 2, high = High / 2;
            if (show == Game) show = 3;
            var white = new Color32(235, 235, 220, 255);
            _fat = show is 0 or 3 ? 2 : 1;
            if (show == 0) Chase(frame);
            else if (show == 1) CookOff(frame);
            else if (show == 2) Shopping(frame);
            else if (show == News) ReadNews(frame);
            else if (show == Music) PlayMusic(frame);
            else if (show == 3)
            {
                // Two paddles and a ball, which nobody is playing.
                Fill(0, 0, wide, high, new Color32(12, 40, 24, 255));
                for (int y = 1; y < high; y += 4) Fill(wide / 2, y, 1, 2, new Color32(60, 110, 80, 255));
                int x = Bounce(frame, wide - 5) + 2, at = Bounce(frame * 2 / 3 + 5, high - 2);
                Fill(1, Mathf.Clamp(at - 2, 0, high - 5), 1, 5, white);
                Fill(wide - 2, Mathf.Clamp(at - 3, 0, high - 5), 1, 5, white);
                Fill(x, at, 2, 2, white);
            }
            else
                for (int i = 0; i < Pixels.Length; i++)
                {
                    byte grain = (byte)(Random.value * 200 + (i / Wide + frame * 2) % High * 2);
                    Pixels[i] = new Color32(grain, grain, grain, 255);
                }
            _fat = 1;
            picture.SetPixels32(Pixels);
            picture.Apply();
        }

        /// <summary>The music channel: bars that jump to the beat, and its name. The videos come later.</summary>
        static void PlayMusic(int frame)
        {
            var random = new System.Random(frame / 2);
            for (int y = 0; y < High; y++)
                Fill(0, y, Wide, 1, Color32.Lerp(new Color32(40, 10, 70, 255), new Color32(10, 60, 90, 255), y / (float)High));
            for (int bar = 0; bar < 8; bar++)
            {
                int tall = 3 + random.Next(High / 2);
                Fill(bar * 8 + 1, 0, 6, tall, Color32.Lerp(new Color32(247, 179, 198, 255), new Color32(127, 214, 164, 255), tall / (float)(High / 2)));
            }
            SayMiddle("MUSIC", High - 13, new Color32(242, 196, 109, 255), 2);
        }

        static int WidthOf(char c) => StreetSign.Letters.TryGetValue(c, out var shape) ? shape[0].Length : 2;
        static int WidthOf(string words) => words.Sum(c => WidthOf(c) + 1) - 1;

        /// <summary>Y is the bottom of the letters, which are five tall.</summary>
        static void Say(string words, int x, int y, Color32 color, int size = 1)
        {
            foreach (char c in words)
            {
                if (StreetSign.Letters.TryGetValue(c, out var shape))
                    for (int row = 0; row < shape.Length; row++)
                        for (int i = 0; i < shape[row].Length; i++)
                            if (shape[row][i] == '1') Fill(x + i * size, y + (shape.Length - 1 - row) * size, size, size, color);
                x += (WidthOf(c) + 1) * size;
            }
        }

        static void SayMiddle(string words, int y, Color32 color, int size = 1) => Say(words, (Wide - WidthOf(words) * size) / 2, y, color, size);

        static readonly Color32 Skin = new Color32(230, 180, 140, 255), Ink = new Color32(20, 20, 25, 255), Paper = new Color32(245, 242, 225, 255);

        /// <summary>It goes wrong the same way every time.</summary>
        static void CookOff(int frame)
        {
            int t = frame % 72, jump = t > 40 ? frame % 2 * 2 : 0;
            Fill(0, 0, Wide, High, new Color32(90, 150, 160, 255));
            for (int x = 0; x < Wide; x += 8) Fill(x, 14, 1, High, new Color32(80, 135, 145, 255));
            Fill(18, 12 + jump, 12, 14, Paper);
            Fill(20, 26 + jump, 8, 7, Skin);
            Fill(19, 33 + jump, 10, 6, Paper);
            Fill(22, 29 + jump, 1, 1, Ink);
            Fill(26, 29 + jump, 1, 1, Ink);
            Fill(23, 27 + jump, 3, t > 40 ? 2 : 1, new Color32(150, 40, 40, 255));
            Fill(t > 40 ? 30 : 28, (t > 40 ? 24 : 17) + jump, 8, 2, Skin);
            Fill(0, 0, Wide, 14, new Color32(150, 100, 60, 255));
            Fill(38, 14, 14, 3, Ink);
            int fire = t < 20 ? 0 : Mathf.Min(t - 20, 22);
            for (int i = 0; i < 5 && fire > 0; i++)
            {
                int tall = fire / 2 + (frame * 7 + i * 5) % (fire / 2 + 2);
                Fill(39 + i * 3, 17, 2, tall, new Color32(255, 120, 30, 255));
                Fill(39 + i * 3, 17, 1, tall / 2, new Color32(255, 230, 90, 255));
            }
            SayMiddle(t < 20 ? "STEAK!" : t < 40 ? "HOT PAN" : t < 60 ? "TOO HOT" : "10 OUT OF 10", 4, Paper);
        }

        /// <summary>The same man who sells to burglars, probably.</summary>
        static void Shopping(int frame)
        {
            Fill(0, 0, Wide, High, new Color32(70, 30, 110, 255));
            for (int i = 0; i < 9; i++) Fill((i * 23 + frame / 2) % Wide, (i * 17) % High, 1, 1, new Color32(200, 160, 250, 255));
            var steel = new Color32(170, 60, 50, 255);
            int item = frame / 30 % 3, bob = frame / 3 % 2;
            if (item == 0)
            {
                Fill(14, 24 + bob, 34, 3, steel);
                Fill(46, 24 + bob, 3, 7, steel);
                Fill(43, 29 + bob, 4, 2, steel);
                Fill(11, 22 + bob, 4, 3, steel);
            }
            else if (item == 1) Fill(22, 20 + bob, 20, 9, steel);
            else
            {
                Fill(16, 20 + bob, 32, 11, Ink);
                Fill(20, 23 + bob, 9, 6, new Color32(90, 160, 190, 255));
                Fill(35, 23 + bob, 9, 6, new Color32(90, 160, 190, 255));
            }
            SayMiddle(new[] { "CROWBAR", "A BRICK", "A MASK" }[item], 37, Paper);
            if (frame % 8 < 6) SayMiddle(new[] { "NO REASON", "ONLY $19!", "FOR GAS..." }[item], 12, new Color32(255, 220, 80, 255));
            SayMiddle("CALL THE MAN", 3, Paper);
        }

        const float AnchorTime = 5, Pause = 1.5f, FootageRate = 15, WallTime = 5;
        static Material _footage;
        static Texture2D _lettering;
        static int _filmed = -1;

        static string NewsWords => (NewsReel.Length > 0 ? NewsReel.Headline + "   ---   " : "") + (string.IsNullOrEmpty(Headlines) ? NoNews : Headlines);

        /// <summary>
        /// The latest shop robbery caught on tape, between bits of the anchor. It's the real tape, at a real size, with the station's
        /// lettering over it in the same fat pixels as everything else on the news.
        /// </summary>
        static Material Footage(float at, int piece = -1)
        {
            if (!_footage)
            {
                _footage = new Material(Look.Material(Color.black, "Glow")) { name = "TV" };
                _footage.SetColor("_EmissionColor", Color.white * Brightness);
                _footage.SetFloat("_Smoothness", 0);
            }
            if (!_lettering) _lettering = new Texture2D(Wide, High, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            int frame = (int)(Time.time * FootageRate), tick = (int)(Time.time * PerSecond);
            if (frame == _filmed && _footage.GetTexture("_EmissionMap")) return _footage; // every TV on the news shows the same moment
            System.Array.Clear(Pixels, 0, Pixels.Length);
            if (piece >= 0) Say("SPOTTED", 2, High - 8, Paper);
            else if (tick % 6 < 4)
            {
                Fill(2, High - 7, 3, 3, new Color32(220, 30, 30, 255));
                Say("TAPE", 7, High - 8, Paper);
            }
            Ticker(NewsWords, tick, 7); // thinner, so there's more of the tape
            _lettering.SetPixels32(Pixels);
            _lettering.Apply();
            if (piece >= 0 ? !NewsReel.ShowPiece(piece, _lettering) : !NewsReel.Film(at, _lettering)) return null;
            _filmed = frame;
            _footage.SetTexture("_EmissionMap", NewsReel.Screen);
            return _footage;
        }

        /// <summary>The anchor, between tapes.</summary>
        static void ReadNews(int frame)
        {
            Fill(0, 0, Wide, High, new Color32(22, 40, 95, 255));
            for (int i = 0; i < 6; i++) Fill(i * 11 + 1, 14, 8, 8 + i * 7 % 12, new Color32(34, 58, 125, 255)); // the skyline, such as it is
            Fill(8, 10, 18, 12, new Color32(70, 70, 80, 255));
            Fill(15, 12, 4, 8, new Color32(160, 40, 40, 255));
            Fill(11, 22, 11, 11, Skin);
            Fill(10, 31, 13, 4, new Color32(110, 80, 50, 255));
            Fill(13, 27, 2, 1, Ink);
            Fill(18, 27, 2, 1, Ink);
            Fill(14, 24, 5, frame * 5 % 7 < 3 ? 2 : 1, new Color32(120, 30, 30, 255));
            Say("NEWS", 34, 32, Paper);
            Say(NewsReel.Length > 0 ? "TAPE!" : "AT 2:14", 32, 24, new Color32(255, 220, 80, 255));
            Ticker(NewsWords, frame);
        }

        static void Ticker(string words, int frame, int tall = 10)
        {
            Fill(0, 0, Wide, tall, new Color32(170, 25, 30, 255));
            int length = WidthOf(words) + Wide;
            Say(words, Wide - frame * 4 % length, (tall - 5) / 2, Paper);
        }

        /// <summary>A burglar with a sack, and a policeman who never catches up.</summary>
        static void Chase(int frame)
        {
            Fill(0, 0, Wide / 2, High / 2, new Color32(24, 26, 70, 255));
            Fill(25, 18, 3, 3, new Color32(240, 235, 190, 255));
            for (int i = 0; i < 6; i++)
            {
                int x = (i * 8 + 48 - frame / 2 % 48) % 48 - 8, tall = 7 + i * 5 % 6;
                Fill(x, 4, 7, tall, new Color32(60, 50, 90, 255));
                Fill(x + 2, 6 + i % 3, 1, 2, new Color32(250, 210, 90, 255));
                Fill(x + 4, 6 + i % 2, 1, 2, new Color32(250, 210, 90, 255));
            }
            Fill(0, 0, Wide / 2, 4, new Color32(50, 110, 50, 255));
            int step = frame % 2, gap = frame / 8 % 2;
            void Runner(int x, Color32 coat, Color32 hat)
            {
                Fill(x, 4 + step, 1, 2, coat);
                Fill(x + 2, 5 - step, 1, 2, coat);
                Fill(x, 6, 3, 3, coat);
                Fill(x, 9, 3, 2, new Color32(230, 180, 140, 255));
                Fill(x, 11, 3, 1, hat);
            }
            Runner(20 + gap, new Color32(25, 25, 30, 255), new Color32(25, 25, 30, 255));
            Fill(16 + gap, 7 + step, 4, 4, new Color32(190, 150, 90, 255));
            Runner(6 - gap, new Color32(60, 100, 220, 255), new Color32(40, 70, 180, 255));
        }
    }
}
