using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// A mirror that really reflects. A second camera stands where the watcher's reflection would be and looks through the glass,
    /// framed to exactly its edges, so the picture lands on the glass as it is. It only draws for the closest camera that can see it,
    /// so a house full of mirrors costs one picture each, and none at all when nobody's near.
    /// </summary>
    public sealed class MirrorGlass : MonoBehaviour
    {
        const int Pixels = 384;
        const float Reach = 12;
        static readonly List<MirrorGlass> All = new List<MirrorGlass>();

        Vector2 _size;
        Camera _eye;
        RenderTexture _picture;
        Mesh _glass;
        readonly Vector2[] _uv = new Vector2[4];
        readonly Vector3[] _corners = new Vector3[4];

        public static MirrorGlass Hang(Transform root, Vector3 box)
        {
            var mirror = new GameObject("Mirror glass").AddComponent<MirrorGlass>();
            mirror.transform.SetParent(root, false);
            mirror.transform.localPosition = Vector3.forward * Mirror.Face;
            mirror._size = new Vector2(box.x, box.y);
            Look.Box("Frame", root, Vector3.forward * (Mirror.Face / 2), new Vector3(box.x + 0.08f, box.y + 0.08f, Mirror.Face), new Color(0.32f, 0.24f, 0.16f), collides: false);
            return mirror;
        }

        void Start()
        {
            float w = _size.x / 2, h = _size.y / 2;
            _corners[0] = new Vector3(-w, -h, 0.002f);
            _corners[1] = new Vector3(w, -h, 0.002f);
            _corners[2] = new Vector3(-w, h, 0.002f);
            _corners[3] = new Vector3(w, h, 0.002f);
            _glass = new Mesh { name = "Mirror", vertices = _corners, triangles = new[] { 0, 2, 1, 1, 2, 3 }, uv = new Vector2[4] };
            _glass.RecalculateBounds();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _glass;
            _picture = new RenderTexture((int)(Pixels * _size.x / _size.y), Pixels, 24) { name = "Mirror" };
            var look = gameObject.AddComponent<MeshRenderer>();
            look.sharedMaterial = new Material(Resources.Load<Material>("Prototype/Picture")) { mainTexture = _picture };
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            _eye = new GameObject("Mirror's eye").AddComponent<Camera>();
            _eye.transform.SetParent(transform, false);
            (_eye.targetTexture, _eye.depth, _eye.enabled) = (_picture, -100, false);
            All.Add(this);
        }

        void OnDestroy()
        {
            All.Remove(this);
            if (_picture) _picture.Release();
            if (_glass) Destroy(_glass);
        }

        void LateUpdate()
        {
            _eye.enabled = false;
            var watcher = Watcher();
            if (!watcher) return;
            var normal = transform.forward;
            var middle = transform.position;
            var from = watcher.transform.position;
            float out1 = Vector3.Dot(from - middle, normal);
            var behind = from - 2 * out1 * normal; // the watcher's reflection

            // Look straight through the glass from behind it, with the glass as the near plane: the wall it hangs on isn't drawn.
            _eye.transform.SetPositionAndRotation(behind, Quaternion.LookRotation(normal, transform.up));
            float near = out1;
            var right = _eye.transform.right;
            var up = _eye.transform.up;
            float left = float.MaxValue, rightEdge = float.MinValue, bottom = float.MaxValue, top = float.MinValue;
            var at = new Vector2[4];
            for (int i = 0; i < 4; i++)
            {
                var corner = transform.TransformPoint(_corners[i]) - behind;
                at[i] = new Vector2(Vector3.Dot(corner, right), Vector3.Dot(corner, up));
                (left, rightEdge) = (Mathf.Min(left, at[i].x), Mathf.Max(rightEdge, at[i].x));
                (bottom, top) = (Mathf.Min(bottom, at[i].y), Mathf.Max(top, at[i].y));
            }
            for (int i = 0; i < 4; i++) _uv[i] = new Vector2((at[i].x - left) / (rightEdge - left), (at[i].y - bottom) / (top - bottom));
            _glass.uv = _uv;
            const float shy = 0.98f; // the near plane just this side of the glass, with the edges brought in to match
            _eye.projectionMatrix = Matrix4x4.Frustum(left * shy, rightEdge * shy, bottom * shy, top * shy, near * shy, Reach + near);
            (_eye.cullingMask, _eye.clearFlags, _eye.backgroundColor) = (watcher.cullingMask, CameraClearFlags.SolidColor, new Color(0.05f, 0.05f, 0.06f));
            _eye.enabled = true; // for this one frame
        }

        /// <summary>The closest camera that's on, in front of the glass, and looking its way.</summary>
        Camera Watcher()
        {
            Camera best = null;
            float closest = Reach;
            var normal = transform.forward;
            foreach (var camera in Camera.allCameras)
            {
                if (camera.cameraType != CameraType.Game || camera == _eye || camera.GetComponentInParent<MirrorGlass>()) continue;
                var off = camera.transform.position - transform.position;
                float far = off.magnitude;
                if (far >= closest || Vector3.Dot(off, normal) < 0.05f || Vector3.Dot(camera.transform.forward, -off) <= 0) continue;
                (best, closest) = (camera, far);
            }
            return best;
        }
    }
}
