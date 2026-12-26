using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Your camera roll: up to 500 photos, of other people's houses and anything else on the street. They're files on this
    /// computer, and they show a house as it was when they were taken, whatever its owner has done to it since.
    /// Held up, it shows either one house's photos or the whole roll, newest first.
    /// </summary>
    public sealed class PhotoAlbum : MonoBehaviour
    {
        public const int Width = 960, Height = 540;

        string _who, _loaded, _title;
        int _lot = Whole; // the house being looked at, or the whole roll
        const int Whole = int.MinValue;
        Func<int, string> _nameOf;
        readonly List<(int Lot, string Name)> _photos = new List<(int Lot, string Name)>();
        int _shown;
        Texture2D _picture;

        public bool Open { get; private set; }
        public int Count => _photos.Count;
        public Texture2D Picture => Open && _photos.Count > 0 ? _picture : null;

        static string Root(string who) => Path.Combine(Servers.Folder, "photos", who);
        static string FolderOf(string who, int lot) => Path.Combine(Root(who), "lot-" + lot);
        string PathOf((int Lot, string Name) p) => Path.Combine(FolderOf(_who, p.Lot), p.Name + ".jpg");

        /// <summary>Every photo on the roll, or just one lot's.</summary>
        static IEnumerable<(int Lot, string Name)> Photos(string who, int lot = Whole)
        {
            string root = Root(who);
            if (!Directory.Exists(root)) yield break;
            foreach (string folder in Directory.GetDirectories(root, "lot-*"))
            {
                if (!int.TryParse(Path.GetFileName(folder).Substring(4), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) continue;
                if (lot != Whole && n != lot) continue;
                foreach (string file in Directory.GetFiles(folder, "*.jpg")) yield return (n, Path.GetFileNameWithoutExtension(file));
            }
        }

        /// <summary>Keeps a photo of a lot (PhotoRoll.Street for the street). The oldest on the roll goes if it's full.</summary>
        /// <returns>The file it's in, or null if it couldn't be kept.</returns>
        public string Add(string who, int lot, Texture2D picture)
        {
            try
            {
                string folder = FolderOf(who, lot);
                Directory.CreateDirectory(folder);
                string file = Path.Combine(folder, PhotoRoll.NameFor(DateTime.Now) + ".jpg");
                File.WriteAllBytes(file, picture.EncodeToJPG(82));
                foreach (var old in PhotoRoll.Over(Photos(who)))
                {
                    string gone = Path.Combine(FolderOf(who, old.Lot), old.Name + ".jpg");
                    File.Delete(gone);
                    File.Delete(ShotOf(gone));
                }
                if (Open && _who == who && (_lot == Whole || _lot == lot)) Reload();
                return file;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("Couldn't keep the photo: " + e.Message);
                return null;
            }
        }

        /// <summary>What the server wrote down about a photo is kept next to it. It can't be hung in a frame without that.</summary>
        public static string ShotOf(string photo) => Path.ChangeExtension(photo, ".shot");

        /// <summary>Holds up one house's photos, newest first, or puts them away. Turn goes through them.</summary>
        public void Hold(bool open, string who, int lot, string title, int turn) => Look(open, who, lot, _ => title, turn);

        /// <summary>Holds up the whole roll, newest first. NameOf says which house a lot is (or the street).</summary>
        public void HoldRoll(bool open, string who, Func<int, string> nameOf, int turn) => Look(open, who, Whole, nameOf, turn);

        void Look(bool open, string who, int lot, Func<int, string> nameOf, int turn)
        {
            if (!open)
            {
                Open = false;
                return;
            }
            _nameOf = nameOf;
            if (!Open)
            {
                if (_who != who || _lot != lot) _shown = 0;
                (Open, _who, _lot) = (true, who, lot);
                Reload();
                Sounds.PlayFlat("photo_flip");
            }
            if (_photos.Count == 0)
            {
                _title = lot != Whole ? nameOf(lot) : null;
                return;
            }
            int to = Mathf.Clamp(_shown + turn, 0, _photos.Count - 1);
            if (to != _shown) Sounds.PlayFlat("photo_flip");
            _shown = to;
            _title = nameOf(_photos[_shown].Lot);
            string path = PathOf(_photos[_shown]);
            if (_loaded == path) return;
            if (!_picture) _picture = new Texture2D(2, 2);
            try
            {
                _picture.LoadImage(File.ReadAllBytes(path));
                _loaded = path;
            }
            catch (IOException)
            {
                _photos.RemoveAt(_shown);
                _shown = Mathf.Clamp(_shown, 0, Mathf.Max(0, _photos.Count - 1));
            }
        }

        void Reload()
        {
            _photos.Clear();
            _photos.AddRange(PhotoRoll.Newest(Photos(_who, _lot)));
            _shown = Mathf.Clamp(_shown, 0, Mathf.Max(0, _photos.Count - 1));
            _loaded = null;
        }

        /// <summary>The file of the photo being looked at, for hanging it up.</summary>
        public string ShownFile => Open && _shown < _photos.Count ? PathOf(_photos[_shown]) : null;

        /// <summary>One line under the photo: where, and when.</summary>
        public string Caption
        {
            get
            {
                if (!Open || _shown >= _photos.Count) return null;
                string when = PhotoRoll.TryTaken(_photos[_shown].Name, out var taken) ? ", " + taken.ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture) : "";
                return _title + when;
            }
        }

        public string Counter => Open && _photos.Count > 1 ? $"{_shown + 1} / {_photos.Count}" : null;

        void OnDestroy()
        {
            if (_picture) Destroy(_picture);
        }

        public void Draw(float w)
        {
            if (!Open) return;
            const float high = 468, wide = high * Width / Height, edge = 14, top = 84;
            float left = w / 2 - wide / 2;
            if (_photos.Count == 0)
            {
                Gui.Fill(new Rect(w / 2 - 220, 300, 440, 60), new Color(0, 0, 0, 0.75f));
                Gui.Text(new Rect(0, 300, w, 60), _lot != Whole ? "No photos of " + _title : "No photos yet", 20, Gui.Ink, TextAnchor.MiddleCenter, true);
                return;
            }
            Gui.Fill(new Rect(left - edge, top - edge, wide + edge * 2, high + edge + 46), new Color(0.92f, 0.9f, 0.84f)); // a print, with room to write on
            if (_picture) GUI.DrawTexture(new Rect(left, top, wide, high), _picture);
            Gui.Print(new Rect(left, top + high, wide, 32), Caption, 18, TextAnchor.MiddleLeft);
            if (Counter != null) Gui.Print(new Rect(left, top + high, wide, 32), Counter, 18, TextAnchor.MiddleRight);
        }
    }
}
