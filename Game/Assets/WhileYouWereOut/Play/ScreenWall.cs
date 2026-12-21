using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Every camera on the street at once, for whoever runs the server: one screen for each house, split when a house
    /// has more than one camera. A few cameras film each frame, in turn, so a long street costs no more than a short one.
    /// Click a screen to have it fill the wall.
    /// </summary>
    public sealed class ScreenWall : MonoBehaviour
    {
        const int Width = 256, Height = 192, PerFrame = 4;

        sealed class Feed
        {
            public CameraDef Def;
            public int Index;
            public RenderTexture Raw, Picture;
            public bool Filmed;
        }

        sealed class Screen
        {
            public Neighborhood.Lot Lot;
            public HouseView View; // the one these were made for. A house that's been put up again gets new ones
            public readonly List<Feed> Feeds = new List<Feed>();
        }

        Neighborhood _street;
        readonly List<Screen> _screens = new List<Screen>();
        readonly List<(Rect area, Screen screen)> _drawn = new List<(Rect, Screen)>();
        Camera[] _eyes;
        Material _cctv;
        Screen _big;
        int _next, _opened;

        public bool Done { get; private set; }

        public void Leave() => Done = true;

        public static ScreenWall Open(Neighborhood street)
        {
            var wall = new GameObject("Wall of screens").AddComponent<ScreenWall>();
            wall.transform.SetParent(street.transform, false);
            wall._street = street;
            wall._opened = Time.frameCount;
            wall._cctv = new Material(Resources.Load<Shader>("Prototype/Cctv"));
            wall._eyes = Enumerable.Range(0, PerFrame).Select(i =>
            {
                var eye = new GameObject("Wall camera").AddComponent<Camera>();
                eye.transform.SetParent(wall.transform, false);
                (eye.nearClipPlane, eye.farClipPlane, eye.enabled, eye.aspect) = (0.2f, 40, false, TapeDeck.Aspect);
                eye.clearFlags = CameraClearFlags.SolidColor;
                eye.backgroundColor = new Color(0.02f, 0.03f, 0.05f);
                return eye;
            }).ToArray();
            return wall;
        }

        /// <summary>One screen for every house with a camera, in the order they are along the street.</summary>
        void KeepUp()
        {
            foreach (var lot in _street.Lots)
            {
                var screen = _screens.Find(s => s.Lot == lot);
                if (screen != null && screen.View == lot.View) continue;
                if (screen != null) Release(screen);
                if (!lot.View) continue; // it isn't up yet
                else if (lot.Job.House.Cameras.Count > 0) _screens.Add(screen = new Screen { Lot = lot });
                else continue;
                screen.View = lot.View;
                for (int i = 0; i < lot.Job.House.Cameras.Count; i++)
                    screen.Feeds.Add(new Feed { Def = lot.Job.House.Cameras[i], Index = i, Raw = new RenderTexture(Width, Height, 24), Picture = new RenderTexture(Width, Height, 0) });
                if (screen.Feeds.Count > 0) continue;
                _screens.Remove(screen);
                if (_big == screen) _big = null;
            }
            _screens.Sort((a, b) => _street.NumberOf(a.Lot).CompareTo(_street.NumberOf(b.Lot)));
        }

        static void Release(Screen screen)
        {
            foreach (var feed in screen.Feeds)
            {
                feed.Raw.Release();
                feed.Picture.Release();
            }
            screen.Feeds.Clear();
        }

        void Update()
        {
            if (Keys.Click && Time.frameCount > _opened + 1)
            {
                if (_big != null)
                {
                    _big = null;
                    Sounds.PlayFlat("ui_back");
                }
                else if (_drawn.FirstOrDefault(d => d.area.Contains(Gui.Pointer)).screen is { } picked)
                {
                    _big = picked;
                    Sounds.PlayFlat("ui_click");
                }
            }

            // What was filmed last frame goes through the same grain the tapes do.
            _cctv.SetFloat("_Clock", Time.unscaledTime);
            foreach (var screen in _screens)
                foreach (var feed in screen.Feeds)
                {
                    if (!feed.Filmed) continue;
                    feed.Filmed = false;
                    var job = screen.Lot.Job;
                    bool signal = job.Has(EntityKind.Camera, feed.Index) && job.StateOf(EntityKind.Camera, feed.Index) == 0;
                    _cctv.SetFloat("_Static", signal ? 0 : 1);
                    _cctv.SetFloat("_Gain", job.House.IsInside(feed.Def.Position) ? 1.3f : 4);
                    Graphics.Blit(feed.Raw, feed.Picture, _cctv);
                }

            foreach (var eye in _eyes) eye.enabled = false;
            KeepUp();
            var all = (_big != null ? new[] { _big } : _screens.AsEnumerable()).SelectMany(s => s.Feeds.Select(f => (s, f))).ToList();
            for (int i = 0; i < _eyes.Length && i < all.Count; i++)
            {
                var (screen, feed) = all[_next++ % all.Count];
                var eye = _eyes[i];
                var house = screen.Lot.View.transform;
                eye.targetTexture = feed.Raw;
                eye.fieldOfView = feed.Def.FieldOfView;
                eye.transform.position = house.TransformPoint(feed.Def.Position.ToUnity());
                eye.transform.LookAt(house.TransformPoint(feed.Def.LookAt.ToUnity()));
                eye.enabled = true; // for this one frame
                feed.Filmed = true;
            }
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.depth = -5;
            Gui.Begin();
            float w = Gui.Width;
            Gui.Fill(new Rect(0, 0, w, 720), new Color(0.01f, 0.012f, 0.018f));
            _drawn.Clear();
            Gui.Text(new Rect(24, 12, 600, 26), Neighborhood.StreetName + ", live", 18, Gui.Accent, bold: true);
            Gui.Text(new Rect(0, 12, w - 24, 26), _big != null ? $"{Keys.ClickName} to go back to the wall     {Keys.PauseName} to leave" : $"{Keys.ClickName} a screen to make it big     {Keys.PauseName} to leave", 15, Gui.Dim, TextAnchor.UpperRight);
            if (_screens.Count == 0)
            {
                Gui.Text(new Rect(0, 330, w, 40), "Nobody on this street has a camera.", 22, Gui.Dim, TextAnchor.MiddleCenter);
                return;
            }
            if (_big != null)
            {
                float tall = 640, wide = tall * TapeDeck.Aspect;
                Draw(new Rect((w - wide) / 2, 50, wide, tall), _big);
                return;
            }
            // As many across as keeps every screen the shape of a TV.
            var room = new Rect(16, 46, w - 32, 660);
            int across = 1;
            while (Mathf.CeilToInt(_screens.Count / (float)across) * (room.width / across / TapeDeck.Aspect) > room.height) across++;
            float cell = room.width / across, high = cell / TapeDeck.Aspect;
            int down = Mathf.CeilToInt(_screens.Count / (float)across);
            float top = room.y + (room.height - down * high) / 2;
            for (int i = 0; i < _screens.Count; i++)
            {
                var area = new Rect(room.x + i % across * cell + 4, top + i / across * high + 4, cell - 8, high - 8);
                Draw(area, _screens[i]);
                _drawn.Add((area, _screens[i]));
            }
        }

        void Draw(Rect area, Screen screen)
        {
            bool burglar = screen.Lot.Watched != null;
            Gui.Fill(new Rect(area.x - 2, area.y - 2, area.width + 4, area.height + 4), burglar ? Gui.Bad : new Color(0.16f, 0.17f, 0.2f));
            Gui.Fill(area, Color.black);
            int across = Mathf.CeilToInt(Mathf.Sqrt(screen.Feeds.Count)), down = Mathf.CeilToInt(screen.Feeds.Count / (float)across);
            float wide = area.width / across, tall = area.height / down;
            for (int i = 0; i < screen.Feeds.Count; i++)
            {
                var part = new Rect(area.x + i % across * wide + 1, area.y + i / across * tall + 1, wide - 2, tall - 2);
                GUI.DrawTexture(part, screen.Feeds[i].Picture, ScaleMode.ScaleToFit);
                if (area.width > 300) Gui.Text(new Rect(part.x + 6, part.y + 4, part.width, 20), screen.Feeds[i].Def.Name, 12, Gui.Dim);
            }
            string label = screen.Lot.FullLabel;
            Gui.Text(new Rect(area.x + 6, area.yMax - 22, area.width - 12, 20), burglar ? label + "     SOMEBODY'S IN THERE" : label, area.width > 300 ? 15 : 12, burglar ? Gui.Bad : Gui.Ink, TextAnchor.LowerLeft, burglar);
        }

        void OnDestroy()
        {
            foreach (var screen in _screens) Release(screen);
            if (_cctv) Destroy(_cctv);
        }
    }
}
