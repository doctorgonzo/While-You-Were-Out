using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// A snare: open on the floor until somebody steps in it, then up by the ceiling on a rope with their ankle in it, and shut on the floor
    /// once it's let go.
    /// </summary>
    public sealed class SnareView : MonoBehaviour
    {
        /// <summary>How high it holds somebody's feet, and how long it takes to get them up there.</summary>
        public const float Height = 2.35f, Yank = 0.22f;

        GameObject _open, _shut, _rope;
        float _up;
        bool _holding;

        public static SnareView Add(Transform body, bool building)
        {
            var view = body.gameObject.AddComponent<SnareView>();
            view._open = Part("Open", body, "snare_trap", new Vector3(0.32f, 0.05f, 0.26f));
            view._shut = Part("Shut", body, "snare_trap_sprung", new Vector3(0.08f, 0.18f, 0.26f));
            view._rope = Look.Box("Rope", body, Vector3.zero, Vector3.one, new Color(0.72f, 0.6f, 0.4f), collides: false);
            view.Show(0);
            return view;
        }

        static GameObject Part(string name, Transform body, string model, Vector3 size)
        {
            var part = new GameObject(name);
            part.transform.SetParent(body, false);
            if (HouseView.Model(model) is GameObject made && made) HouseView.AddModel(made, part.transform, Vector3.zero, Color.gray);
            else Look.Box(name, part.transform, Vector3.up * size.y / 2, size, new Color(0.35f, 0.33f, 0.3f), collides: false);
            return part;
        }

        /// <summary>What state it's in, as the rules have it: set, holding somebody, or done with.</summary>
        public void Show(int state)
        {
            _holding = state == Rules.FloorState.On;
            _open.SetActive(state == 0 || state == Rules.FloorState.Cut);
            _shut.SetActive(!_open.activeSelf);
            if (!_holding && _up == 0) Place();
        }

        void Update()
        {
            float to = _holding ? 1 : 0;
            if (_up == to && !_holding) return;
            _up = Mathf.MoveTowards(_up, to, Time.deltaTime / Yank);
            Place();
        }

        void Place()
        {
            float high = _up * Height;
            _shut.transform.localPosition = Vector3.up * high;
            _rope.SetActive(_up > 0);
            const float ceiling = Rules.Hanging.Ceiling;
            _rope.transform.localPosition = Vector3.up * (high + ceiling) / 2;
            _rope.transform.localScale = new Vector3(0.025f, Mathf.Max(0.01f, ceiling - high), 0.025f);
        }
    }
}
