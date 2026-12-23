using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// You, from behind, with a phone to your ear, for as long as you're on a call. It borrows the camera and puts it back. You can walk
    /// as far as the cord goes. (docs/plan-phones.md, 0.8.11)
    /// </summary>
    [DefaultExecutionOrder(100)] // whoever's walking has to have moved first
    public sealed class PhoneView : MonoBehaviour
    {
        /// <summary>How far a phone reaches, in meters. A kitchen one has a long curly cord. A payphone's is short, and steel.</summary>
        public const float HouseCord = 3, PayphoneCord = 1.2f;

        const float Behind = 1.75f, Beside = 0.55f, Above = 0.12f, Ball = 0.14f, TooClose = 0.5f, SwingsOutIn = 0.4f, Slow = 0.5f, Roomy = 1.3f, Better = 0.4f, Swaps = 4, BacksOff = 3;

        Camera _eyes;
        int _sees;
        RobberMotor _motor;
        Func<EntityState> _state;
        Action _over;
        RobberBody _body;
        PhoneCord _cord;
        GameObject _receiver;
        List<(Transform lamp, Vector3 at, Quaternion turn)> _lamps;
        float _age, _side = 1, _shoulder = 1, _far; // which shoulder it's over, from -1 to 1, which it's going to, and how far back it is
        bool _closed;

        /// <summary>You've just said something, so you look like it.</summary>
        public bool Talking { set => _body.Talking = value; }

        internal RobberBody Body => _body;

        /// <summary>
        /// Phone is the phone itself, if there's one to see, and at is where its cord comes out if it doesn't say. State is where they are
        /// and what's on them, and over is called once, when the camera's theirs again.
        /// </summary>
        public static PhoneView Open(Camera eyes, RobberMotor motor, Func<EntityState> state, string skin, bool working, Transform phone, Vector3 at, string handset, Action over = null)
        {
            var view = new GameObject("On the phone").AddComponent<PhoneView>();
            (view._eyes, view._motor, view._state, view._over, view._sees) = (eyes, motor, state, over, eyes.cullingMask);
            bool payphone = handset == PhoneCord.Payphone;
            view._body = new GameObject("You").AddComponent<RobberBody>();
            view._body.transform.SetParent(view.transform, false);
            view._body.Build(skin);
            view._body.IsYou = true;
            (view._body.EmptyHanded, view._body.OnPhone) = (!working, handset);
            view._body.gameObject.SetActive(true);
            foreach (var part in phone ? phone.GetComponentsInChildren<Transform>() : Array.Empty<Transform>())
            {
                if (part.name.EndsWith("_receiver", StringComparison.OrdinalIgnoreCase) || part.name.EndsWith("_handset", StringComparison.OrdinalIgnoreCase)) view._receiver = part.gameObject;
                if (part.name == "cord_start") at = part.position;
            }
            if (view._receiver) view._receiver.SetActive(false);
            view._cord = PhoneCord.Hang(view._body, at, payphone);
            var gap = motor.transform.position - at;
            // Anybody who picked it up from farther off than that isn't yanked in.
            motor.Tether = (at, Mathf.Max(payphone ? PayphoneCord : HouseCord, new Vector2(gap.x, gap.z).magnitude));
            view._lamps = eyes.GetComponentsInChildren<Light>(true).Select(l => (l.transform, l.transform.localPosition, l.transform.localRotation)).ToList();
            view.Update();
            return view;
        }

        /// <summary>What anybody can still do with a phone in their hand: look around, and walk slowly.</summary>
        public static RobberInput Only(RobberInput input) => new RobberInput { Turn = input.Turn, Move = new MoveInput { Direction = input.Move.Direction * Slow, Crouch = input.Move.Crouch } };

        void Update()
        {
            if (_closed || !_eyes || !_motor) return;
            _age += Time.deltaTime;
            var now = _state();
            now.State &= ~(int)(RobberFlags.Light | RobberFlags.Swinging | RobberFlags.Airborne);
            _body.Show(now, Time.deltaTime);
            // Nobody's ever in a mirror themselves, or it looks wrong. (Reflections)
            if (_age < 1 || Time.frameCount % 20 == 0) foreach (var part in _body.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = Layers.Yours;

            var head = now.Position.ToUnity() + Vector3.up * (_motor.Crouched ? 1.05f : 1.6f);
            var look = Quaternion.Euler(Mathf.Clamp(now.Pitch, -50, 60), now.Yaw, 0);
            Vector3 Away(float side) => look * new Vector3(side * Beside, Above, -Behind);
            float Room(float side)
            {
                var away = Away(side);
                float most = away.magnitude;
                return Physics.SphereCast(head, Ball, away / most, out var wall, most, 1 << Layers.Solid, QueryTriggerInteraction.Ignore) ? wall.distance : most;
            }
            // Over the right shoulder, where the phone is, unless there's a wall there and more room over the left.
            float right = Room(1), left = Room(-1);
            if (right >= Roomy) _shoulder = 1;
            else if ((_shoulder > 0 ? left - right : right - left) > Better) _shoulder = -_shoulder;
            _side = Mathf.MoveTowards(_side, _shoulder, Swaps * Time.deltaTime);
            float room = Room(_side);
            _far = _age < SwingsOutIn ? room : Mathf.Min(room, _far + BacksOff * Time.deltaTime); // in at once, and back out gently
            float far = _far * Mathf.SmoothStep(0, 1, _age / SwingsOutIn);
            _eyes.transform.SetPositionAndRotation(head + Away(_side).normalized * far, look);
            _eyes.cullingMask = far < TooClose ? _sees & ~(1 << Layers.Yours) : _sees; // up against a wall, they'd be in the way
            // Their light's still on their head.
            foreach (var (lamp, _, _) in _lamps)
                if (lamp) lamp.SetPositionAndRotation(head + look * new Vector3(0, 0.1f, 0.25f), look);
        }

        /// <summary>Puts everything back the way it was.</summary>
        public void Close()
        {
            if (_closed) return;
            _closed = true;
            if (_receiver) _receiver.SetActive(true);
            if (_motor) _motor.Tether = null;
            if (_eyes)
            {
                _eyes.cullingMask = _sees;
                foreach (var (lamp, at, turn) in _lamps)
                    if (lamp) lamp.SetLocalPositionAndRotation(at, turn);
            }
            _over?.Invoke();
            Destroy(gameObject);
        }

        void OnDestroy() => Close();
    }

    /// <summary>The cord from a phone to the handset somebody's holding. It hangs, and lies on the floor if there's enough of it.</summary>
    [DefaultExecutionOrder(100)] // after their arm's where it's going
    public sealed class PhoneCord : MonoBehaviour
    {
        public const string Payphone = "handset_payphone", Wall = "handset_wall";
        const int Turns = 34, PerTurn = 8, Straight = 32;
        const float Coil = 0.011f, Relaxed = 1.3f, SteelLength = 1.4f, Farthest = 8;

        RobberBody _body;
        Vector3 _at;
        bool _steel;
        LineRenderer _line;
        Vector3[] _points;
        bool _drawn; // the turns are in the picture, so the line doesn't have to do them

        static readonly Dictionary<string, Texture2D> Sideways = new Dictionary<string, Texture2D>();

        /// <summary>One of the cord pictures, turned to run along a line, or null. They repeat from top to bottom, and a line's go from left to right.</summary>
        static Texture2D Along(string picture)
        {
            if (Sideways.TryGetValue(picture, out var had) && had) return had;
            var upright = ModelSet.Current.Drawing(picture);
            if (!upright) return null;
            var copy = RenderTexture.GetTemporary(upright.width, upright.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var before = RenderTexture.active;
            Graphics.Blit(upright, copy);
            RenderTexture.active = copy;
            var read = new Texture2D(upright.width, upright.height, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, upright.width, upright.height), 0, 0);
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(copy);
            var from = read.GetPixels32();
            Destroy(read);
            int wide = upright.width, tall = upright.height;
            var to = new Color32[from.Length];
            for (int y = 0; y < tall; y++)
                for (int x = 0; x < wide; x++) to[x * tall + y] = from[y * wide + x];
            var turned = new Texture2D(tall, wide, TextureFormat.RGBA32, true) { name = picture, wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            turned.SetPixels32(to);
            turned.Apply(true, true);
            return Sideways[picture] = turned;
        }

        public static PhoneCord Hang(RobberBody body, Vector3 at, bool steel)
        {
            var cord = new GameObject("Phone cord") { layer = Layers.Robber }.AddComponent<PhoneCord>();
            cord.transform.SetParent(body.transform.parent, false);
            (cord._body, cord._at, cord._steel) = (body, at, steel);
            var line = cord._line = cord.gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = Look.Material(steel ? new Color(0.5f, 0.52f, 0.55f) : RobberBody.HandsetColor(body.OnPhone) * 0.85f);
            line.widthMultiplier = steel ? 0.014f : 0.006f;
            if (Along(steel ? "phone_cord_steel" : "phone_cord") is { } picture && picture)
            {
                cord._drawn = true;
                var tint = steel ? new Color(0.75f, 0.77f, 0.8f) : Color.Lerp(RobberBody.HandsetColor(body.OnPhone), Color.white, 0.1f);
                line.material = new Material(Look.Material(tint, "Glass")) { mainTexture = picture };
                line.material.SetFloat("_Smoothness", 0.3f);
                line.textureMode = LineTextureMode.Stretch; // pulled farther, the turns spread out
                line.widthMultiplier = steel ? 0.018f : 0.03f;
                line.textureScale = new Vector2((steel ? SteelLength : Relaxed) / (line.widthMultiplier * picture.width / picture.height), 1);
            }
            line.positionCount = steel || cord._drawn ? Straight + 1 : Turns * PerTurn + 1;
            cord._points = new Vector3[line.positionCount];
            line.enabled = false;
            return cord;
        }

        /// <summary>The handset that goes with a phone: "handset_rotary_gold" for a gold rotary one.</summary>
        public static string HandsetFor(string phone) => phone != null && phone.StartsWith("phone_rotary_") ? "handset_" + phone.Substring(6) : Wall;

        /// <summary>The phone somebody's standing by, and which handset goes with it. Null if there isn't one that near.</summary>
        public static (Vector3 at, string handset)? Nearest(Neighborhood street, Vector3 from)
        {
            var found = PhoneBells.PhonesAt(street, Phones.Booth).Select(at => (at, handset: Payphone)).ToList();
            var lot = street.LotAt(from);
            if (lot?.House != null)
                found.AddRange(lot.House.Loot.Where(l => Catalog.IsPhone(l.Id)).Select(l => (street.transform.TransformPoint(lot.ToStreet(l.Position.ToUnity())), HandsetFor(l.Id))));
            var near = found.Where(f => Vector3.Distance(f.at, from) < Farthest).OrderBy(f => Vector3.Distance(f.at, from)).ToList();
            return near.Count > 0 ? near[0] : null;
        }

        void LateUpdate()
        {
            if (!_body || _body.OnPhone == null) // they've put it down
            {
                Destroy(gameObject);
                return;
            }
            var end = _body.gameObject.activeInHierarchy ? _body.CordEnd : null;
            _line.enabled = end != null;
            if (end is not { } to) return;
            float across = Vector3.Distance(_at, to), length = Mathf.Max(_steel ? SteelLength : Relaxed, across * 1.02f), sag = Mathf.Sqrt(length * length - across * across) * 0.5f;
            float floor = _body.transform.position.y + 0.02f;
            var along = (to - _at).normalized;
            var side = Vector3.Cross(along, Vector3.up).normalized;
            var up = Vector3.Cross(side, along);
            for (int i = 0; i < _points.Length; i++)
            {
                float t = i / (float)(_points.Length - 1);
                var p = Vector3.Lerp(_at, to, t) + Vector3.down * (4 * t * (1 - t) * sag);
                p.y = Mathf.Max(p.y, floor);
                if (!_steel && !_drawn)
                {
                    float turn = i * 2 * Mathf.PI / PerTurn;
                    p += (side * Mathf.Cos(turn) + up * Mathf.Sin(turn)) * Coil;
                }
                _points[i] = p;
            }
            _line.SetPositions(_points);
        }
    }
}
