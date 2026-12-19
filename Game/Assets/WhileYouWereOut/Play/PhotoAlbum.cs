using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The photos you've taken of other people's houses. They're files on this computer, and they show a house
    /// as it was when they were taken, whatever its owner has done to it since.
    /// </summary>
    public sealed class PhotoAlbum : MonoBehaviour
    {
        public const int Width = 960, Height = 540;
        const int MostPerHouse = 24;
        const string Stamp = "yyyyMMdd-HHmmss-fff";

        string _folder, _loaded, _title;
        readonly List<string> _files = new List<string>();
        int _shown;
        Texture2D _picture;

        public bool Open { get; private set; }
        public int Count => _files.Count;

        static string FolderOf(string who, int lot) => Path.Combine(Application.persistentDataPath, "photos", who, "lot-" + lot);

        /// <summary>Keeps a photo. The oldest one goes if there are too many of this house.</summary>
        public void Add(string who, int lot, Texture2D picture)
        {
            try
            {
                string folder = FolderOf(who, lot);
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, DateTime.Now.ToString(Stamp, CultureInfo.InvariantCulture) + ".jpg"), picture.EncodeToJPG(82));
                foreach (string old in Files(folder).Skip(MostPerHouse).ToList()) File.Delete(old);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("Couldn't keep the photo: " + e.Message);
            }
        }

        static IEnumerable<string> Files(string folder) =>
            Directory.Exists(folder) ? Directory.GetFiles(folder, "*.jpg").OrderByDescending(f => f, StringComparer.Ordinal) : Enumerable.Empty<string>();

        /// <summary>Holds up the photos of one house, newest first, or puts them away again. Turn goes through them.</summary>
        public void Hold(bool open, string who, int lot, string title, int turn)
        {
            if (!open)
            {
                Open = false;
                return;
            }
            if (!Open)
            {
                string folder = FolderOf(who, lot);
                if (_folder != folder) _shown = 0;
                (Open, _folder, _title) = (true, folder, title);
                _files.Clear();
                _files.AddRange(Files(folder));
                Sounds.PlayFlat("photo_flip");
            }
            if (_files.Count == 0) return;
            int to = Mathf.Clamp(_shown + turn, 0, _files.Count - 1);
            if (to != _shown) Sounds.PlayFlat("photo_flip");
            _shown = to;
            if (_loaded == _files[_shown]) return;
            if (!_picture) _picture = new Texture2D(2, 2);
            try
            {
                _picture.LoadImage(File.ReadAllBytes(_files[_shown]));
                _loaded = _files[_shown];
            }
            catch (IOException)
            {
                _files.RemoveAt(_shown);
            }
        }

        void OnDestroy()
        {
            if (_picture) Destroy(_picture);
        }

        public void Draw(float w)
        {
            if (!Open) return;
            const float high = 468, wide = high * Width / Height, edge = 14, top = 84;
            float left = w / 2 - wide / 2;
            if (_files.Count == 0)
            {
                Gui.Fill(new Rect(w / 2 - 220, 300, 440, 60), new Color(0, 0, 0, 0.75f));
                Gui.Text(new Rect(0, 300, w, 60), "No photos of " + _title, 20, Gui.Ink, TextAnchor.MiddleCenter, true);
                return;
            }
            Gui.Fill(new Rect(left - edge, top - edge, wide + edge * 2, high + edge + 46), new Color(0.92f, 0.9f, 0.84f)); // a print, with room to write on
            if (_picture) GUI.DrawTexture(new Rect(left, top, wide, high), _picture);
            string when = _shown < _files.Count && DateTime.TryParseExact(Path.GetFileNameWithoutExtension(_files[_shown]), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var taken)
                ? ", " + taken.ToString("MMMM d, h:mm tt", CultureInfo.InvariantCulture) : "";
            Gui.Print(new Rect(left, top + high, wide, 32), _title + when, 18, TextAnchor.MiddleLeft);
            if (_files.Count > 1) Gui.Print(new Rect(left, top + high, wide, 32), $"{_shown + 1} of {_files.Count}", 18, TextAnchor.MiddleRight);
        }
    }
}
