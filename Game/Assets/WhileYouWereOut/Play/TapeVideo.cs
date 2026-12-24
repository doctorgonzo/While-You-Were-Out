using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Saving a bit of a tape as a video. Recording only notes down what was on the monitor and when: which camera, and how
    /// far along. Afterwards it's all drawn again from that, one picture at a time, so the video's smooth on any computer.
    /// Nothing on it says whose house it is: there's the camera's name, the time of day, and the game's own card at the end.
    /// </summary>
    public sealed partial class TapeScreen
    {
        const int VideoWidth = 960, VideoHeight = 720, VideoRate = 30;
        public const float LongestVideo = 60;
        const float ShortestVideo = 1, CardTime = 2, Linger = 2; // a tape stops the moment somebody drops, and that's the good bit
        const float MostMegabytes = 9; // what people can post for free most places, with a bit to spare

        /// <summary>A video on its way. It's passed from one tape to the next when it's made from more than one.</summary>
        public sealed class Making
        {
            public Mp4 Video;
            public TapeSound Mix;
            public RenderTexture Page;
            public Texture2D Grab;
            public int Frame, All, Parts;
            public string Path;
            public int VsyncBefore, RateBefore;
        }

        readonly List<BestBits.Shot> _take = new List<BestBits.Shot>();
        bool _recording;
        float _recorded, _pastEnd;

        Making _making;
        int _from, _cut; // where this tape's part of the video starts, and how far through the take it is
        bool _posed, _moreToCome;
        string _said;
        float _saidAt;

        public bool Saving => _making != null;

        /// <summary>This tape's part of a longer video is drawn, and it's the next one's turn.</summary>
        public bool PartDone { get; private set; }

        /// <summary>The last one saved, until another's started.</summary>
        public string SavedTo { get; private set; }

        int Frame => _making.Frame - _from;
        float VideoLength => _take.Count == 0 ? 0 : _take[_take.Count - 1].At;
        int PictureFrames => Mathf.Max(1, Mathf.FloorToInt(VideoLength * VideoRate));

        void Say(string what) => (_said, _saidAt) = (what, Time.unscaledTime);

        void ToggleRecording()
        {
            if (_recording)
            {
                StopRecording();
                return;
            }
            if (_time >= _tapes[_tape].Length - 0.5f) return; // there's nothing left to record
            _take.Clear();
            (_recording, _recorded, _pastEnd, SavedTo, _said, Playing) = (true, 0, 0, null, null, true);
            Note();
        }

        void Note() => _take.Add(new BestBits.Shot { At = _recorded, Time = _time, Tape = _tape });

        void RunRecording(float dt)
        {
            if (!_recording) return;
            _recorded += dt;
            Note();
            _pastEnd = _time >= _tapes[_tape].Length ? _pastEnd + dt : 0;
            if (_recorded >= LongestVideo || _pastEnd >= Linger) StopRecording();
        }

        void StopRecording()
        {
            _recording = false;
            if (VideoLength < ShortestVideo)
            {
                Say("That was too short to save.");
                return;
            }
            StartSaving(PictureFrames);
        }

        // Cut by the game

        const int BestClips = 8;

        /// <summary>The good parts of this one, as a video.</summary>
        void SaveBest()
        {
            _take.Clear();
            _take.AddRange(BestBits.Cut(BestBits.ForReel(_view.Plan, _before, _tapes, BestClips), _tapes));
            (SavedTo, _said) = (null, null);
            if (VideoLength < ShortestVideo) Say("There's nobody on this one.");
            else StartSaving(PictureFrames);
        }

        /// <summary>One tape's part of a video made from several. All is how many pictures the whole thing comes to.</summary>
        public void SavePart(List<BestBits.Shot> take, Making soFar, int all, bool last)
        {
            _take.Clear();
            _take.AddRange(take);
            _moreToCome = !last;
            if (soFar == null)
            {
                StartSaving(all);
                return;
            }
            Playing = false;
            _making = soFar;
            BeginPart();
        }

        public static int PicturesIn(List<BestBits.Shot> take) => take.Count == 0 ? 0 : Mathf.Max(1, Mathf.FloorToInt(take[take.Count - 1].At * VideoRate));

        /// <summary>Gives up the unfinished video, so another tape can go on with it.</summary>
        public Making HandOver()
        {
            var making = _making;
            _making = null;
            return making;
        }

        void BeginPart()
        {
            (_from, _cut, _posed) = (_making.Frame, 0, false);
            _making.Parts++;
            _hiss.volume = _noise.volume = 0;
        }

        // Saving it

        void StartSaving(int all)
        {
            Playing = false;
            var making = new Making { All = all };
            try
            {
                string folder = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                folder = Path.Combine(string.IsNullOrEmpty(folder) ? Application.persistentDataPath : folder, "While You Were Out");
                Directory.CreateDirectory(folder);
                making.Path = Path.Combine(folder, $"While You Were Out {DateTime.Now:yyyy-MM-dd HH-mm-ss}.mp4");
                int bits = (int)Mathf.Clamp(MostMegabytes * 8_000_000 / (all / (float)VideoRate + CardTime) - 130_000, 900_000, 5_000_000);
                making.Mix = new TapeSound();
                making.Video = new Mp4(making.Path, VideoWidth, VideoHeight, VideoRate, bits);
            }
            catch (Exception e) when (CantSave(e))
            {
                GiveUp(e);
                return;
            }
            _making = making;
            making.Page = new RenderTexture(VideoWidth, VideoHeight, 0);
            making.Grab = new Texture2D(VideoWidth, VideoHeight, TextureFormat.RGBA32, false);
            (making.VsyncBefore, making.RateBefore) = (QualitySettings.vSyncCount, Application.targetFrameRate);
            (QualitySettings.vSyncCount, Application.targetFrameRate) = (0, -1);
            Time.captureFramerate = VideoRate; // every picture's worth the same, however long it takes to draw
            BeginPart();
        }

        static bool CantSave(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is DllNotFoundException || e is EntryPointNotFoundException || e is NotSupportedException;

        void GiveUp(Exception why)
        {
            Debug.LogWarning("The video couldn't be saved: " + why.Message);
            CloseVideo();
            if (Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor) Say("Saving videos only works on Windows.");
            else Say(why is UnauthorizedAccessException ? "Windows won't let the game write to your Videos folder." : "Couldn't save it. Windows may need its Media Feature Pack.");
        }

        /// <summary>Puts everything back. If the video wasn't finished, there's nothing left of it.</summary>
        void CloseVideo()
        {
            if (_making == null) return;
            Time.captureFramerate = 0;
            (QualitySettings.vSyncCount, Application.targetFrameRate) = (_making.VsyncBefore, _making.RateBefore);
            Settings.Frames(); // they could have gone to another window since
            _making.Video.Dispose();
            _making.Page.Release();
            Destroy(_making.Page);
            Destroy(_making.Grab);
            _making = null;
        }

        /// <summary>What was on the monitor this far into the video.</summary>
        BestBits.Shot ShotAt(float at)
        {
            while (_cut + 2 < _take.Count && _take[_cut + 1].At <= at) _cut++;
            BestBits.Shot a = _take[_cut], b = _take[Mathf.Min(_cut + 1, _take.Count - 1)];
            // Anything but playing on is a cut.
            bool jumps = a.Tape != b.Tape || b.Time < a.Time || b.Time - a.Time > (b.At - a.At) * 5 + 0.05f;
            float part = jumps || b.At <= a.At ? 0 : Mathf.Clamp01((at - a.At) / (b.At - a.At));
            return new BestBits.Shot { At = at, Tape = a.Tape, Time = Mathf.Lerp(a.Time, b.Time, part) };
        }

        /// <summary>One picture a frame. What was set up in the last one has been drawn by now.</summary>
        void RunSaving()
        {
            if (Time.timeScale == 0 || PartDone) return;
            try
            {
                if (_posed)
                {
                    DrawPage(_tapes[_tape].Frames[_shown].Signal);
                    AddPage(true);
                    _posed = false;
                }
                if (Frame < PictureFrames)
                {
                    var shot = ShotAt(Frame / (float)VideoRate);
                    if (shot.Tape != _tape)
                    {
                        _time = shot.Time;
                        Select(shot.Tape);
                    }
                    float moved = shot.Time - _time;
                    if (moved < 0 || moved > 0.5f) _shown = -1; // a cut, and not everything in between at once
                    _time = shot.Time;
                    Show(Mathf.Max(0, moved));
                    RainOnIt();
                    _posed = true;
                    return;
                }
                if (_moreToCome)
                {
                    PartDone = true;
                    return;
                }
                _making.Mix.Add("tape_stop", 1, false);
                DrawCard();
                for (int i = 0; i < CardTime * VideoRate; i++) AddPage(false);
                _making.Video.Finish();
                SavedTo = _making.Path;
                PlayerPrefs.SetInt("Tips.SavedVideo", 1); // so the phone stops going on about it
                CloseVideo();
                Say("Saved to your Videos folder.");
            }
            catch (Exception e) when (CantSave(e))
            {
                GiveUp(e);
            }
        }

        void AddPage(bool playing)
        {
            var before = RenderTexture.active;
            RenderTexture.active = _making.Page;
            _making.Grab.ReadPixels(new Rect(0, 0, VideoWidth, VideoHeight), 0, 0, false);
            RenderTexture.active = before;
            _making.Video.Add(_making.Grab.GetPixels32());
            _making.Frame++;
            var (sound, count) = _making.Mix.Until(_making.Frame / (double)VideoRate, playing, NewTape || !_tapes[_tape].Frames[_shown].Signal);
            _making.Video.Add(sound, count);
        }

        /// <summary>A moment of snow where one tape's been swapped for another.</summary>
        bool NewTape => _making.Parts > 1 && Frame < 6;

        void DrawPage(bool signal)
        {
            SetLook(signal && !NewTape, _making.Frame / (float)VideoRate);
            Graphics.Blit(_raw, _making.Page, _cctv);
            Graphics.Blit(_raw, _picture, _cctv); // so there's something to watch while it's saving
            if (NewTape) return;
            Draw(() =>
            {
                Letter(_tapes[_tape].Name.ToUpperInvariant(), new Vector2(40, 34), 36, TextAnchor.UpperLeft);
                Letter(_clock(_time), new Vector2(VideoWidth - 40, 34), 36, TextAnchor.UpperRight);
                if (!signal) Letter("NO SIGNAL", new Vector2(VideoWidth / 2f, VideoHeight / 2f), 78, TextAnchor.MiddleCenter);
            });
        }

        void DrawCard()
        {
            // Made out to nobody, so it can be posted anywhere.
            var note = new TitleNote();
            var card = note.Picture();
            Draw(() =>
            {
                GL.Clear(true, true, new Color(0.05f, 0.055f, 0.09f).linear);
                if (card) Graphics.DrawTexture(new Rect(40, 140, 880, 440), card);
                else Letter("While You Were Out", new Vector2(VideoWidth / 2f, VideoHeight / 2f), 72, TextAnchor.MiddleCenter);
            });
            note.Throw();
        }

        void Draw(Action what)
        {
            var before = RenderTexture.active;
            RenderTexture.active = _making.Page;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, VideoWidth, VideoHeight, 0);
            what();
            GL.PopMatrix();
            RenderTexture.active = before;
        }

        /// <summary>White writing with a shadow, straight onto the picture.</summary>
        static void Letter(string text, Vector2 at, int size, TextAnchor anchor)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            font.RequestCharactersInTexture(text, size, FontStyle.Bold);
            float wide = 0;
            foreach (char c in text)
                if (font.GetCharacterInfo(c, out var info, size, FontStyle.Bold)) wide += info.advance;
            float left = anchor == TextAnchor.UpperRight ? at.x - wide : anchor == TextAnchor.MiddleCenter ? at.x - wide / 2 : at.x;
            float baseline = anchor == TextAnchor.MiddleCenter ? at.y + size * 0.36f : at.y + size * 0.8f;
            font.material.SetPass(0);
            GL.Begin(GL.QUADS);
            foreach (var (off, color) in new[] { (3f, new Color(0, 0, 0, 0.7f)), (0f, Gui.Ink) })
            {
                GL.Color(color);
                float x = left + off, y = baseline + off;
                foreach (char c in text)
                {
                    if (!font.GetCharacterInfo(c, out var info, size, FontStyle.Bold)) continue;
                    Corner(info.uvTopLeft, x + info.minX, y - info.maxY);
                    Corner(info.uvTopRight, x + info.maxX, y - info.maxY);
                    Corner(info.uvBottomRight, x + info.maxX, y - info.minY);
                    Corner(info.uvBottomLeft, x + info.minX, y - info.minY);
                    x += info.advance;
                }
            }
            GL.End();
        }

        static void Corner(Vector2 uv, float x, float y)
        {
            GL.TexCoord2(uv.x, uv.y);
            GL.Vertex3(x, y, 0);
        }

        // On the screen

        static Rect RecordAt => new Rect(Picture.x, 684, 130, 28);
        static Rect BestAt => new Rect(RecordAt.xMax + 10, RecordAt.y, 110, 28);
        static Rect ShowItAt => new Rect(BestAt.xMax + 10, RecordAt.y, 110, 28);

        /// <summary>The button under the monitor, and what's come of it.</summary>
        void DrawRecording()
        {
            if (Saving)
            {
                Gui.Text(new Rect(RecordAt.x, RecordAt.y, 400, 28), $"Saving the video: {Mathf.Min(99, _making.Frame * 100 / Mathf.Max(1, _making.All))}%", 17, Gui.Accent, TextAnchor.MiddleLeft, true);
                return;
            }
            Gui.Button(RecordAt, _recording ? "Stop" : "Record", 16, on: _recording);
            var beside = new Rect((_recording ? RecordAt : BestAt).xMax + 14, RecordAt.y, 400, 28);
            if (!_recording) Gui.Button(BestAt, "Best bits", 16);
            if (_recording)
            {
                if (Time.unscaledTime % 1 < 0.6f) Gui.Fill(new Rect(beside.x, beside.y + 8, 12, 12), Gui.Bad);
                Gui.Text(new Rect(beside.x + 20, beside.y, 400, 28), $"0:{Mathf.FloorToInt(_recorded):00} of 1:00", 17, Gui.Bad, TextAnchor.MiddleLeft, true);
            }
            else if (SavedTo != null)
            {
                Gui.Button(ShowItAt, "Show me", 16);
                Gui.Text(new Rect(ShowItAt.xMax + 14, beside.y, 400, 28), _said, 16, Gui.Ink, TextAnchor.MiddleLeft);
            }
            else if (_said != null && Time.unscaledTime < _saidAt + 8) Gui.Text(beside, _said, 14, Gui.Bad, TextAnchor.MiddleLeft);
        }

        void ShowInFolder()
        {
            try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{SavedTo}\""); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException) { Say(SavedTo); }
        }
    }
}
