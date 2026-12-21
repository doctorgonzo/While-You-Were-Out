using System;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The channel with your camera roll on it, at home. Next and last flip through it while you're watching. It keeps its
    /// own place in the roll, apart from the one in your hands.
    /// </summary>
    public sealed class PhotoChannel : MonoBehaviour
    {
        TvScreen[] _screens;
        PhotoAlbum _roll;
        RobberPlayer _player;
        string _who;
        Func<int, string> _nameOf;

        public static PhotoChannel Open(HouseView view, Transform parent, RobberPlayer player, string who, Func<int, string> nameOf)
        {
            var channel = new GameObject("Photo channel").AddComponent<PhotoChannel>();
            channel.transform.SetParent(parent, false);
            channel._screens = view.GetComponentsInChildren<TvScreen>(true);
            channel._roll = channel.gameObject.AddComponent<PhotoAlbum>();
            (channel._player, channel._who, channel._nameOf) = (player, who, nameOf);
            return channel;
        }

        void Update()
        {
            bool watched = false;
            foreach (var screen in _screens) watched |= screen && screen.On && screen.IsOnPhotos;
            _roll.HoldRoll(watched, _who, _nameOf, watched && _player ? _player.PhotoTurn : 0);
            var picture = _roll.Picture;
            foreach (var screen in _screens) if (screen) screen.Photo = picture;
        }

        /// <summary>Where and when, for the corner of the screen.</summary>
        public string Caption => _roll.Open ? _roll.Caption : null;
        public string Counter => _roll.Open ? _roll.Counter : null;

        /// <summary>The photo on the TV now, for hanging it up.</summary>
        public string ShownFile => _roll.ShownFile;
    }
}
