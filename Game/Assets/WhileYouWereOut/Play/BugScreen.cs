using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Writing in about a bug, from the pause screen or the first one. It has the last picture from before the menu, a few from the seconds before that,
    /// and a video of them all, and whoever's sending can leave out any of it. A suggestion starts without any of that, and never has the log. It goes to the server the game came with, wherever they were playing.
    /// </summary>
    [NoAutoStaticsCleanup] // only what they were writing, which is meant to stay
    public sealed class BugScreen : MonoBehaviour
    {
        /// <summary>What the button that opens it says, on both menus.</summary>
        public const string Label = "Report a bug";

        const int Longest = 2000;
        const float Wide = 900, ThumbWide = 172, ThumbHigh = 97, ThumbTop = 366, ShowRate = 5;
        static readonly float[] Before = { 3, 6, 9 }; // seconds

        sealed class Piece
        {
            public string Caption;
            public byte[] File;
            public Texture2D Shown;
            public bool Out, IsClip;
        }

        static string _draft = ""; // so backing out doesn't lose it
        static bool _idea; // a suggestion, and nothing's wrong
        static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };

        readonly List<Piece> _pieces = new List<Piece>();
        Replay.Moment[] _moments = Array.Empty<Replay.Moment>();
        string _from, _trouble = "";
        float _clipAgo, _opened;
        int _openedOn, _clipShown = -1;
        IEnumerator _film;
        bool _ready, _filming, _busy, _sent, _listening;

        public bool Done { get; private set; }

        /// <summary>It's got its picture of whatever was on the screen, so it can cover it up.</summary>
        public bool Ready => _ready;

        /// <param name="from">Which menu, for the report.</param>
        /// <param name="menu">The menu itself is what they're writing about, as far as anybody knows, so it's in the first picture.</param>
        public static BugScreen Open(string from, bool menu)
        {
            var screen = new GameObject("Bug report").AddComponent<BugScreen>();
            (screen._from, screen._openedOn, screen._opened) = (from, Time.frameCount, Time.unscaledTime);
            screen.StartCoroutine(screen.Gather(menu));
            return screen;
        }

        IEnumerator Gather(bool menu)
        {
            _moments = Replay.Moments;
            var first = new Piece { Caption = menu ? "The menu" : "Just before the menu" };
            void Got(byte[] jpeg)
            {
                if (!this) return;
                if (jpeg != null) (first.File, first.Shown) = (jpeg, Read(jpeg));
                else _pieces.Remove(first);
            }
            if (menu || !Replay.LastShot(Got, out _))
            {
                // Nothing was being kept, so it's the game as it is now, with the menu out of the way.
                if (!menu) first.Caption = "Now";
                yield return new WaitForEndOfFrame();
                Replay.ShootScreen(Got);
            }
            Add(first);
            _ready = true;
            if (_moments.Length < 2) yield break;
            float last = _moments[_moments.Length - 1].At;
            _clipAgo = _opened - last;
            foreach (float ago in menu ? new[] { 0f, 3, 6 } : Before)
            {
                if (_moments[0].At > last - ago + 0.5f) break;
                var moment = _moments.OrderBy(m => Mathf.Abs(m.At - (last - ago))).First();
                Add(new Piece { Caption = ago == 0 ? "The end of the game" : $"{ago} seconds before", File = moment.Jpeg, Shown = Read(moment.Jpeg) });
                yield return null;
            }
            var clip = new Piece { Caption = "Making the video...", IsClip = true, Shown = Read(_moments[0].Jpeg) };
            Add(clip);
            _filming = true;
            yield return _film = Replay.Film(_moments, made =>
            {
                _filming = false;
                (clip.File, clip.Caption) = (made, "Video, no sound");
                if (made == null) _pieces.Remove(clip);
            });
        }

        void Add(Piece piece)
        {
            piece.Out = _idea;
            _pieces.Add(piece);
        }

        static Texture2D Read(byte[] jpeg)
        {
            var picture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            picture.LoadImage(jpeg);
            return picture;
        }

        void Awake()
        {
            Keys.Typed += Hear;
            _listening = true;
        }

        void OnDestroy()
        {
            StopListening();
            (_film as IDisposable)?.Dispose(); // Unity just drops it, and half a video would be left behind
            foreach (var piece in _pieces)
                if (piece.Shown) Destroy(piece.Shown);
        }

        void StopListening()
        {
            if (_listening) Keys.Typed -= Hear;
            _listening = false;
        }

        void Hear(char c)
        {
            if (!_busy && !_sent && !char.IsControl(c) && _draft.Length < Longest) _draft += c;
        }

        static float Left => Gui.Width / 2 - Wide / 2;
        static Rect BoxAt => new Rect(Left, 104, Wide, 236);
        static Rect IdeaAt => new Rect(Left + Wide - 210, 62, 210, 32);
        static Rect PieceAt(int i) => new Rect(Left + i * (ThumbWide + 10), ThumbTop, ThumbWide, ThumbHigh);
        static Rect BackAt => new Rect(Left, 610, 160, 50);
        static Rect SendAt => new Rect(Left + Wide - 220, 610, 220, 50);
        bool HasWords => _draft.Trim().Length > 0;
        bool CanSend => _ready && !_busy && !_sent && HasWords && !(_filming && _pieces.Exists(p => p.IsClip && !p.Out));

        void Update()
        {
            ShowClip();
            if (Time.frameCount <= _openedOn || !_ready) return;
            if (Keys.Pause)
            {
                Done = true;
                return;
            }
            if (!_busy && !_sent)
            {
                if (Keys.Backspace && _draft.Length > 0) _draft = _draft.Substring(0, _draft.Length - (_draft.Length > 1 && char.IsLowSurrogate(_draft[_draft.Length - 1]) ? 2 : 1));
                if (Keys.Pasted is string pasted) _draft = (_draft + pasted).Substring(0, Mathf.Min(Longest, _draft.Length + pasted.Length));
                if (Keys.Enter && !PadPointer.EnterDown && _draft.Length < Longest) _draft += "\n"; // the controller's keyboard says Done there
            }
            if (!Keys.Click) return;
            var at = Gui.Pointer;
            if (BackAt.Contains(at)) Done = true;
            else if (CanSend && SendAt.Contains(at)) Send();
            else if (!_busy && !_sent && IdeaAt.Contains(at))
            {
                _idea = !_idea;
                foreach (var piece in _pieces) piece.Out = _idea;
                Sounds.PlayFlat("ui_click");
            }
            else if (!_busy && !_sent)
                for (int i = 0; i < _pieces.Count; i++)
                    if (PieceAt(i).Contains(at)) _pieces[i].Out = !_pieces[i].Out;
        }

        /// <summary>The video goes round and round in its little picture, so they can see what they'd be sending.</summary>
        void ShowClip()
        {
            if (_moments.Length < 2 || !(_pieces.Find(p => p.IsClip) is { } clip) || !clip.Shown) return;
            float lasts = _moments[_moments.Length - 1].At - _moments[0].At;
            float at = _moments[0].At + Mathf.Repeat(Mathf.Floor((Time.unscaledTime - _opened) * ShowRate) / ShowRate, lasts + 0.5f);
            int now = 0;
            while (now + 1 < _moments.Length && _moments[now + 1].At <= at) now++;
            if (now == _clipShown) return;
            _clipShown = now;
            clip.Shown.LoadImage(_moments[now].Jpeg);
        }

        async void Send()
        {
            (_busy, _trouble) = (true, "");
            try
            {
                var form = new MultipartFormDataContent(); // the request throws it away, and a second time is an error that hides any other
                var going = _pieces.Where(p => !p.Out && p.File != null).ToList();
                var pictures = going.Where(p => !p.IsClip).ToList();
                var (doing, machine, log) = CrashReports.Now;
                form.Add(new StringContent(JsonUtility.ToJson(new DetailsText
                {
                    version = Application.version, text = _draft.Trim(), from = _from, doing = doing, machine = machine, log = _idea ? "" : log, idea = _idea, clipAgo = _clipAgo, captions = pictures.Select(p => p.Caption).ToArray(),
                    screen = $"{Screen.width} x {Screen.height}, {Settings.Quality} detail, {(Settings.Windowed ? "in a window" : "full screen")}",
                }), Encoding.UTF8), "details");
                foreach (var picture in pictures) form.Add(new ByteArrayContent(picture.File), "picture", "picture.jpg");
                if (going.Find(p => p.IsClip) is { } clip) form.Add(new ByteArrayContent(clip.File), "clip", "clip.mp4");
                using var request = new HttpRequestMessage(HttpMethod.Post, Online.Server + "/report/bug") { Content = form };
                Online.SignFor(request);
                using var reply = await Http.SendAsync(request);
                string said = await reply.Content.ReadAsStringAsync();
                if (reply.StatusCode == System.Net.HttpStatusCode.BadRequest) throw new Online.Refused(said.Trim('"'));
                ServerError.Check(reply);
                (_draft, _idea) = ("", false);
                if (!this) return;
                _sent = true;
                StopListening();
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is UriFormatException || e is InvalidOperationException)
            {
                if (this) _trouble = Online.Explain(e);
            }
            finally
            {
                _busy = false;
            }
        }

        void OnGUI()
        {
            if (!_ready || Event.current.type != EventType.Repaint) return;
            Gui.Begin();
            float w = Gui.Width;
            Gui.Fill(new Rect(0, 0, w, 720), new Color(0.02f, 0.02f, 0.04f, 0.94f));
            Gui.Text(new Rect(0, 36, w, 50), _idea ? "Make a suggestion" : Label, 34, Gui.Ink, TextAnchor.MiddleCenter, true);
            if (_sent)
            {
                Gui.Text(new Rect(0, 320, w, 40), "Sent. Thank you!", 24, Gui.Palette.Green, TextAnchor.MiddleCenter, true);
                Gui.Button(BackAt, "Back", 18);
                return;
            }
            DrawIdea();
            DrawWords();
            for (int i = 0; i < _pieces.Count; i++) DrawPiece(PieceAt(i), _pieces[i]);
            string under = _trouble != "" ? _trouble : _busy ? "Sending..." : "";
            if (under != "") Gui.Text(new Rect(0, 560, w, 28), under, 18, _trouble != "" ? Gui.Bad : Gui.Ink, TextAnchor.MiddleCenter, true);
            else Gui.Text(new Rect(0, 516, w, 24), _idea ? "Click a picture to send it too. Your name and your PC's specs go with it." : "Click a picture to leave it out. Your name, your PC's specs, and the end of the game's log go too.", 15, Gui.Dim, TextAnchor.MiddleCenter);
            Gui.Button(BackAt, "Back", 18);
            Gui.Button(SendAt, "Send", 20, faded: !CanSend, main: true, why: HasWords ? null : "Say what happened first");
            Gui.Tip();
        }

        void DrawIdea()
        {
            bool over = !_busy && Gui.Over(IdeaAt);
            var box = new Rect(IdeaAt.x, IdeaAt.y + 5, 22, 22);
            Gui.Fill(box, Gui.Palette.Bg);
            Gui.Outline(box, over ? Gui.Palette.Pink : _idea ? Gui.Palette.Green : Gui.Palette.Line);
            if (_idea) Gui.Fill(new Rect(box.x + 5, box.y + 5, 12, 12), Gui.Palette.Green);
            Gui.Text(new Rect(box.xMax + 10, IdeaAt.y, IdeaAt.width - 32, IdeaAt.height), "It's a suggestion", 18, over ? Gui.Palette.Pink : Gui.Ink, TextAnchor.MiddleLeft);
        }

        void DrawWords()
        {
            const int size = 18;
            Gui.Fill(BoxAt, Gui.Palette.Bg);
            Gui.Outline(BoxAt, Gui.Palette.Line);
            var inside = new Rect(BoxAt.x + 14, BoxAt.y + 10, BoxAt.width - 28, BoxAt.height - 20);
            if (_draft == "") Gui.Plain(inside, _idea ? "What's your idea?" : "What went wrong?", size, Gui.Palette.Faint);
            string words = _draft + (!_busy && Time.unscaledTime % 1 < 0.5f ? "|" : " ");
            // What's being typed is at the bottom, so once it's too long, the top's what goes out of sight.
            float tall = Gui.TallnessOf(words, inside.width, size);
            GUI.BeginGroup(inside);
            Gui.Plain(new Rect(0, Mathf.Min(0, inside.height - tall), inside.width, tall), words, size, Gui.Ink, wrap: true);
            GUI.EndGroup();
        }

        static void DrawPiece(Rect at, Piece piece)
        {
            Gui.Fill(at, Color.black);
            var was = GUI.color;
            GUI.color = new Color(1, 1, 1, piece.Out ? 0.2f : 1);
            if (piece.Shown) GUI.DrawTexture(at, piece.Shown, ScaleMode.ScaleToFit);
            GUI.color = was;
            bool over = Gui.Over(at);
            Gui.Outline(at, over ? Gui.Palette.Pink : piece.Out ? Gui.Palette.Line : Gui.Palette.Green);
            Gui.Text(new Rect(at.x, at.yMax + 6, at.width, 22), piece.Out ? "Left out" : piece.Caption, 14, piece.Out ? Gui.Palette.Faint : Gui.Ink, TextAnchor.MiddleCenter);
        }

        [Serializable]
        sealed class DetailsText
        {
            public string version, text, from, doing, machine, screen, log;
            public string[] captions;
            public float clipAgo;
            public bool idea;
        }
    }
}
