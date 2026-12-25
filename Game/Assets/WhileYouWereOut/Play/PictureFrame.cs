using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// A photo frame on somebody's wall, with whichever of their photos they hung in it. The photo comes from the server,
    /// once per game, and an empty frame just shows the card it came with.
    /// </summary>
    public sealed class PictureFrame : MonoBehaviour
    {
        static readonly Color Wood = new Color(0.16f, 0.11f, 0.07f), Card = new Color(0.9f, 0.88f, 0.82f);
        static readonly Dictionary<int, Task<Texture2D>> Fetched = new Dictionary<int, Task<Texture2D>>();

        /// <summary>Where hung photos come from. Null when playing offline, when every frame is empty.</summary>
        public static Func<int, Task<byte[]>> Source { get; set; }

        public Placed Placed { get; private set; }
        public string Name => Appliance.NameOf(Placed);
        Renderer _photo;
        int _showing;

        public static PictureFrame Build(Transform root, Placed placed)
        {
            var size = placed.Box.ToUnity();
            Look.Box("Frame", root, Vector3.forward * size.z / 2, size, Wood, Layers.Touchable);
            var photo = Look.Box("Photo", root, Vector3.forward * size.z, new Vector3(size.x - 0.06f, size.y - 0.06f, 0.004f), Card, collides: false);
            var frame = root.gameObject.AddComponent<PictureFrame>();
            (frame.Placed, frame._photo) = (placed, photo.GetComponent<Renderer>());
            root.gameObject.AddComponent<Usable>().Entity = Usable.Frame;
            frame.Show(placed.Left ?? 0);
            return frame;
        }

        /// <summary>Puts this photo in it, as soon as it's here. Zero empties it.</summary>
        public async void Show(int photo)
        {
            _showing = photo;
            if (!PhotoFrame.IsPhoto(photo) || Source == null)
            {
                Paint(null);
                return;
            }
            if (!Fetched.TryGetValue(photo, out var fetching)) Fetched[photo] = fetching = Fetch(photo);
            var picture = await fetching;
            if (!picture) Fetched.Remove(photo); // so it's asked for again next time
            if (this && _showing == photo) Paint(picture);
        }

        /// <summary>One you've just hung, so nobody has to fetch it back.</summary>
        public void ShowNow(int photo, Texture2D picture)
        {
            Fetched[photo] = Task.FromResult(picture);
            _showing = photo;
            Paint(picture);
        }

        static async Task<Texture2D> Fetch(int photo)
        {
            try
            {
                var bytes = await Source(photo);
                if (bytes == null) return null;
                var picture = new Texture2D(2, 2);
                return picture.LoadImage(bytes) ? picture : null;
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused)
            {
                return null;
            }
        }

        void OnDestroy()
        {
            if (_own) Destroy(_own);
        }

        Material _own;

        void Paint(Texture2D picture)
        {
            if (!_photo) return;
            var material = _own = _photo.material;
            material.SetTexture("_BaseMap", picture);
            material.SetColor("_BaseColor", picture ? Color.white : Card);
        }
    }
}
