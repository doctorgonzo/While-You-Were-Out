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

        struct Shot
        {
            public float At, Time;
            public int Tape;
        }

        readonly List<Shot> _take = new List<Shot>();
        bool _recording;
        float _recorded, _pastEnd;

        Mp4 _video;
        TapeSound _mix;
        RenderTexture _page;
        Texture2D _grab;
        int _frame, _cut, _vsyncBefore, _rateBefore;
        bool _posed;
        string _path, _said;
        float _saidAt;

        public bool Saving => _video != null;

        /// <summary>The last one saved, until another's started.</summary>
        public string SavedTo { get; private set; }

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

        void Note() => _take.Add(new Shot { At = _recorded, Time = _time, Tape = _tape });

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
            Playing = false;
            try
            {
                string folder = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                folder = Path.Combine(string.IsNullOrEmpty(folder) ? Application.persistentDataPath : folder, "While You Were Out");
                Directory.CreateDirectory(folder);
                _path = Path.Combine(folder, $"While You Were Out {DateTime.Now:yyyy-MM-dd HH-mm-ss}.mp4");
                int bits = (int)Mathf.Clamp(MostMegabytes * 8_000_000 / (VideoLength + CardTime) - 130_000, 900_000, 5_000_000);
                _mix = new TapeSound();
                _video = new Mp4(_path, VideoWidth, VideoHeight, VideoRate, bits);
            }
            catch (Exception e) when (CantSave(e))
            {
                GiveUp(e);
                return;
            }
            _page = new RenderTexture(VideoWidth, VideoHeight, 0);
            _grab = new Texture2D(VideoWidth, VideoHeight, TextureFormat.RGBA32, false);
            (_vsyncBefore, _rateBefore) = (QualitySettings.vSyncCount, Application.targetFrameRate);
            (QualitySettings.vSyncCount, Application.targetFrameRate) = (0, -1);
            Time.captureFramerate = VideoRate; // every picture's worth the same, however long it takes to draw
            (_frame, _cut, _posed) = (0, 0, false);
            _hiss.volume = _noise.volume = 0;
        }

        static bool CantSave(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is DllNotFoundException || e is EntryPointNotFoundException || e is NotSupportedException;

        void GiveUp(Exception why)
        {
            Debug.LogWarning("The video couldn't be saved: " + why.Message);
            CloseVideo();
            Say(why is UnauthorizedAccessException ? "Windows won't let the game write to your Videos folder." : "That couldn't be saved. Windows may be missing its Media Feature Pack.");
        }

        /// <summary>Puts everything back. If the video wasn't finished, there's nothing left of it.</summary>
        void CloseVideo()
        {
            if (_video != null)
            {
                Time.captureFramerate = 0;
                (QualitySettings.vSyncCount, Application.targetFrameRate) = (_vsyncBefore, _rateBefore);
                _video.Dispose();
            }
            (_video, _mix) = (null, null);
            if (_page) _page.Release();
            if (_page) Destroy(_page);
            if (_grab) Destroy(_grab);
        }

        /// <summary>What was on the monitor this far into the video.</summary>
        Shot ShotAt(float at)
        {
            while (_cut + 2 < _take.Count && _take[_cut + 1].At <= at) _cut++;
            Shot a = _take[_cut], b = _take[Mathf.Min(_cut + 1, _take.Count - 1)];
            // Anything but playing on is a cut.
            bool jumps = a.Tape != b.Tape || b.Time < a.Time || b.Time - a.Time > (b.At - a.At) * 5 + 0.05f;
            float part = jumps || b.At <= a.At ? 0 : Mathf.Clamp01((at - a.At) / (b.At - a.At));
            return new Shot { At = at, Tape = a.Tape, Time = Mathf.Lerp(a.Time, b.Time, part) };
        }

        /// <summary>One picture a frame. What was set up in the last one has been drawn by now.</summary>
        void RunSaving()
        {
            if (Time.timeScale == 0) return;
            try
            {
                if (_posed)
                {
                    DrawPage(_tapes[_tape].Frames[_shown].Signal);
                    AddPage(true);
                }
                if (_frame < PictureFrames)
                {
                    var shot = ShotAt(_frame / (float)VideoRate);
                    if (shot.Tape != _tape)
                    {
                        _time = shot.Time;
                        Select(shot.Tape);
                    }
                    float moved = shot.Time - _time;
                    _time = shot.Time;
                    Show(Mathf.Max(0, moved));
                    RainOnIt();
                    _posed = true;
                    return;
                }
                _mix.Add("tape_stop", 1, false);
                DrawCard();
                for (int i = 0; i < CardTime * VideoRate; i++) AddPage(false);
                _video.Finish();
                SavedTo = _path;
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
            RenderTexture.active = _page;
            _grab.ReadPixels(new Rect(0, 0, VideoWidth, VideoHeight), 0, 0, false);
            RenderTexture.active = before;
            _video.Add(_grab.GetPixels32());
            _frame++;
            var (sound, count) = _mix.Until(_frame / (double)VideoRate, playing, !_tapes[_tape].Frames[_shown].Signal);
            _video.Add(sound, count);
        }

        void DrawPage(bool signal)
        {
            SetLook(signal, _frame / (float)VideoRate);
            Graphics.Blit(_raw, _page, _cctv);
            Graphics.Blit(_raw, _picture, _cctv); // so there's something to watch while it's saving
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
            RenderTexture.active = _page;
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
        static Rect ShowItAt => new Rect(RecordAt.xMax + 10, RecordAt.y, 110, 28);

        /// <summary>The button under the monitor, and what's come of it.</summary>
        void DrawRecording()
        {
            if (Saving)
            {
                Gui.Text(new Rect(RecordAt.x, RecordAt.y, 400, 28), $"Saving the video: {Mathf.Min(99, _frame * 100 / PictureFrames)}%", 17, Gui.Accent, TextAnchor.MiddleLeft, true);
                return;
            }
            Gui.Button(RecordAt, _recording ? "Stop" : "Record", 16, on: _recording);
            var beside = new Rect(RecordAt.xMax + 14, RecordAt.y, 560, 28);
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
            else if (_said != null && Time.unscaledTime < _saidAt + 8) Gui.Text(beside, _said, 16, Gui.Bad, TextAnchor.MiddleLeft);
        }

        void ShowInFolder()
        {
            try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{SavedTo}\""); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException) { Say(SavedTo); }
        }
    }
}
