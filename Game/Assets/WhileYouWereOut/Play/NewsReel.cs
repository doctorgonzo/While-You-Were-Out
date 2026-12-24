using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The shop robbery on the news. The shop's put together again a long way under the street, where nobody can see it, and
    /// its cameras play the best bits of the tape over and over, for every TV that's turned to the news.
    /// </summary>
    public static class NewsReel
    {
        static readonly Vector3 Away = new Vector3(0, -2000, 0);
        const float Step = 1 / 30f; // how far apart the shots in a cut are
        const int Moments = 3;
        const int Wide = 400, High = 300;

        /// <summary>Which tape it is, by the server's number. 0 is none.</summary>
        public static long Showing { get; private set; }

        static OnlineHouse.Recorded _clip;
        static List<BestBits.Shot> _take;
        static HouseView _view;
        static Camera _camera;
        static RenderTexture _raw, _graded, _screen;
        static Material _cctv, _lettering;
        static bool _inside;
        static EntityState[] _before, _states;
        static int _tape = -1, _shown = -1;

        public static string Headline => _clip?.Headline ?? "";

        /// <summary>What's on, for every TV that's showing it.</summary>
        public static Texture Screen => _screen;

        /// <summary>Seconds, from the first shot to the last. 0 if there's nothing on it worth showing.</summary>
        public static float Length => _take == null || _take.Count == 0 ? 0 : _take[_take.Count - 1].At;

        public static void Put(long id, OnlineHouse.Recorded clip)
        {
            Drop();
            Showing = id;
            _clip = clip;
            if (clip == null) return;
            var job = new BreakIn(clip.House) { StartHour = clip.Hour };
            _take = BestBits.Cut(BestBits.ForReel(job, (EntityState[])job.States.Clone(), clip.Tapes, Moments), clip.Tapes);
        }

        static void Drop()
        {
            if (_view && Application.isPlaying) Object.Destroy(_view.gameObject);
            else if (_view) Object.DestroyImmediate(_view.gameObject); // nothing's destroyed later in the editor
            (_view, _take, _clip, _tape, _shown) = (null, null, null, -1, -1);
        }

        /// <summary>Films what's on the tape this far in, with the station's lettering over it, onto Screen. False if there's nothing to show.</summary>
        public static bool Film(float time, Texture overlay)
        {
            if (Length <= 0) return false;
            if (!_view) Build();
            var shot = _take[Mathf.Clamp((int)(time / Step), 0, _take.Count - 1)];
            if (shot.Tape != _tape || !_camera) Aim(shot.Tape);
            if (_clip.Tapes[_tape].IsBodycam)
            {
                // Bodycam footage, moving with the officer. (Issue 34)
                var eye = _clip.Tapes[_tape].PoseAt(_clip.House, shot.Time);
                _camera.transform.SetPositionAndRotation(_view.transform.TransformPoint(eye.Position.ToUnity()), Quaternion.LookRotation(_view.transform.TransformDirection((eye.LookAt - eye.Position).ToUnity())));
            }
            Seek(shot.Time);
            if (!_raw)
            {
                _raw = new RenderTexture(Wide, High, 24);
                _graded = new RenderTexture(Wide, High, 0);
                if (!_screen) _screen = new RenderTexture(Wide, High, 0);
            }
            if (!_cctv) _cctv = new Material(Resources.Load<Shader>("Prototype/Cctv"));
            if (!_lettering) _lettering = new Material(Resources.Load<Shader>("Prototype/NewsOverlay"));
            (_camera.clearFlags, _camera.backgroundColor, _camera.nearClipPlane, _camera.farClipPlane) = (CameraClearFlags.SolidColor, Color.black, 0.05f, 60);
            _camera.targetTexture = _raw;
            _camera.Render();
            _camera.targetTexture = null;
            // The same look as the tapes at home. Outdoors at night it turns itself right up.
            float sun = RenderSettings.sun ? Mathf.Clamp01(RenderSettings.sun.intensity) : 0;
            _cctv.SetFloat("_Gain", _inside ? 1.3f : Mathf.Lerp(4, 1.3f, sun));
            _cctv.SetFloat("_Clock", Time.time);
            _cctv.SetFloat("_Static", 0);
            _cctv.SetFloat("_Tracking", 0);
            Graphics.Blit(_raw, _graded, _cctv);
            _lettering.SetTexture("_Overlay", overlay);
            Graphics.Blit(_graded, _screen, _lettering);
            return true;
        }

        static RenderTexture _wall;
        static int _onWall = -1;

        /// <summary>A still of something that's been sprayed on somebody's wall, with the station's lettering over it, onto Screen. (0.8.10)</summary>
        public static bool ShowPiece(int piece, Texture overlay)
        {
            var picture = ModelSet.Current.Paint(Graffiti.Pieces[piece].Model);
            if (!picture) return false;
            if (!_screen) _screen = new RenderTexture(Wide, High, 0);
            if (!_wall) (_wall, _onWall) = (new RenderTexture(Wide, High, 0), -1);
            if (!_lettering) _lettering = new Material(Resources.Load<Shader>("Prototype/NewsOverlay"));
            if (_onWall != piece || !_wall.IsCreated())
            {
                _onWall = piece;
                var old = RenderTexture.active;
                RenderTexture.active = _wall;
                GL.PushMatrix();
                GL.LoadPixelMatrix(0, Wide, High, 0);
                GL.Clear(true, true, new Color(0.55f, 0.52f, 0.47f));
                const float roomX = Wide * 0.86f, roomY = High * 0.66f;
                float fit = Mathf.Min(roomX / picture.width, roomY / picture.height), wide = picture.width * fit, high = picture.height * fit;
                Graphics.DrawTexture(new Rect((Wide - wide) / 2, High * 0.42f - high / 2, wide, high), picture);
                GL.PopMatrix();
                RenderTexture.active = old;
            }
            _lettering.SetTexture("_Overlay", overlay);
            Graphics.Blit(_wall, _screen, _lettering);
            return true;
        }

        static void Build()
        {
            var job = new BreakIn(_clip.House) { StartHour = _clip.Hour };
            _view = HouseView.Build(job, burglar: _clip.Outfit);
            _view.name = "On the news";
            _view.DogIsMuted = true;
            _view.PeopleAreLocal = true; // it's nowhere near where it is on the street
            if (_clip.House.Business is Business shop) _view.OtherSkin = shop.ClerkOn(0);
            _view.transform.position = Away;
            _before = (EntityState[])job.States.Clone();
            _states = new EntityState[_before.Length];
            _view.Show(_before);
            (_tape, _shown) = (-1, -1);
        }

        static void Aim(int tape)
        {
            _tape = tape;
            _shown = -1;
            var def = _clip.Tapes[tape].PoseAt(_clip.House, 0);
            var from = _view.transform.TransformPoint(def.Position.ToUnity());
            if (!_camera)
            {
                _camera = new GameObject("News camera") { hideFlags = HideFlags.DontSave }.AddComponent<Camera>();
                _camera.enabled = false; // it only films when it's asked to
            }
            _camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(_view.transform.TransformDirection((def.LookAt - def.Position).ToUnity())));
            _camera.fieldOfView = def.FieldOfView;
            _camera.aspect = TapeDeck.Aspect;
            _inside = _clip.House.IsInside(def.Position);
        }

        /// <summary>The house as this camera last saw it, the way the tape screen does it, without the smoothing.</summary>
        static void Seek(float time)
        {
            var frames = _clip.Tapes[_tape].Frames;
            if (frames.Count == 0) return;
            int low = 0, high = frames.Count - 1;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                if (frames[mid].Time <= time) low = mid;
                else high = mid - 1;
            }
            int target = low;
            bool jumped = target < _shown || _shown < 0 || target > _shown + 30;
            if (target < _shown || _shown < 0)
            {
                _view.Show(_before);
                _before.CopyTo(_states, 0);
                _shown = -1;
            }
            for (int i = _shown + 1; i <= target; i++)
                foreach (var seen in frames[i].Seen)
                {
                    _states[seen.Entity] = seen.State;
                    _view.Show(seen.Entity, seen.State);
                }
            _shown = target;
            _view.Robber.gameObject.SetActive(frames[target].Seen.Exists(s => s.Entity == 0));
            if (jumped) _view.Settle();
        }
    }
}
