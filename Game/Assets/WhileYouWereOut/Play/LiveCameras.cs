using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>The channel with your own cameras on it, live, a few seconds of each. It only films while somebody's watching.</summary>
    public sealed class LiveCameras : MonoBehaviour
    {
        const int Width = 256, Height = 192;
        const float EachFor = 6, PerSecond = 8;

        HouseLayout _house;
        HouseFrame _frame;
        TvScreen[] _screens;
        Camera _camera;
        RenderTexture _picture;
        float _next;

        public static LiveCameras Open(HouseLayout house, HouseView view, Transform parent)
        {
            var live = new GameObject("Live cameras").AddComponent<LiveCameras>();
            live.transform.SetParent(parent, false);
            (live._house, live._frame) = (house, view.Frame);
            live._screens = view.GetComponentsInChildren<TvScreen>(true);
            live._picture = new RenderTexture(Width, Height, 24);
            live._camera = new GameObject("Live camera").AddComponent<Camera>();
            live._camera.transform.SetParent(live.transform, false);
            (live._camera.targetTexture, live._camera.nearClipPlane, live._camera.farClipPlane, live._camera.enabled) = (live._picture, 0.2f, 40, false);
            live._camera.clearFlags = CameraClearFlags.SolidColor;
            live._camera.backgroundColor = new Color(0.02f, 0.03f, 0.05f);
            Lamps.Limit(live._camera, 1);
            foreach (var screen in live._screens) screen.Feed = live._picture;
            return live;
        }

        void Update()
        {
            _camera.enabled = false;
            if (Time.time < _next || _house.Cameras.Count == 0 || !_screens.Any(s => s && s.On && s.IsOnCameras)) return;
            _next = Time.time + 1 / PerSecond;
            var camera = _house.Cameras[(int)(Time.time / EachFor) % _house.Cameras.Count];
            _camera.fieldOfView = camera.FieldOfView;
            _camera.transform.position = _frame.InWorld(camera.Position);
            _camera.transform.LookAt(_frame.InWorld(camera.LookAt));
            _camera.enabled = true; // for this one frame
        }

        void OnDestroy()
        {
            if (_picture) _picture.Release();
        }
    }
}
