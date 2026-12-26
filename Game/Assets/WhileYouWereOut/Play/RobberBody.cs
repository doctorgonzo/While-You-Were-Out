using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The burglar as other people see them, on tapes and out on the street. Each recorded moment moves the animation on by the
    /// same amount, so the burglar freezes when a tape is paused and keeps step when it's sped up.
    /// </summary>
    public sealed partial class RobberBody : MonoBehaviour
    {
        const float FadeTime = 0.15f, PitBottom = -3f, LampHeight = 0.11f, BeltHeight = 1.07f; // over the belt they've already got

        sealed class Pose
        {
            public AnimationClipPlayable Clip;
            public float Length, Time, Weight;
            public float Stride; // meters walked in one loop, or 0 for poses that play by the clock
            public bool Loops;
        }

        readonly Dictionary<string, Pose> _poses = new Dictionary<string, Pose>();
        PlayableGraph _graph;
        AnimationMixerPlayable _mixer;
        Pose _pose;
        Light _light;
        GameObject _crowbar;
        readonly Dictionary<string, GameObject> _tools = new Dictionary<string, GameObject>(); // the others
        Transform _headlamp;
        GameObject _mask, _camera;
        // Where tools hang when they aren't in hand: around the belt for small ones, and across the back for the rest.
        readonly List<Transform> _belt = new List<Transform>();
        readonly Dictionary<string, Transform> _back = new Dictionary<string, Transform>();
        readonly List<(string id, GameObject tool)> _worn = new List<(string, GameObject)>();
        int _wearing = -1;
        GameObject _spareCrowbar;
        Renderer _lens;
        Material _lensOff;
        Vector3 _last;
        bool _dead, _sitting, _burglar, _uniform, _hat, _knit, _santa, _krampus;

        /// <summary>Hanging in a snare, upside down.</summary>
        public bool StrungUp { get; set; }
        float _hung; // how much of the way up

        /// <summary>Up by the ankles, turning over on the way and swinging once they're there.</summary>
        void HangUp(float time)
        {
            _hung = Mathf.MoveTowards(_hung, StrungUp ? 1 : 0, time / SnareView.Yank);
            if (_hung <= 0) return;
            float sway = Mathf.Sin(Time.time * 2.6f) * 9 * _hung;
            transform.position += Vector3.up * SnareView.Height * _hung;
            transform.rotation *= Quaternion.Euler(sway * 0.6f, 0, 180 * _hung + sway);
        }

        /// <summary>How much of their height a piano on its way down leaves them. 1 is all of it.</summary>
        public float Left { get; set; } = 1;
        float _left = 1;

        /// <summary>They go down with the piano. True if that was the end of them, just now: they're flat already, so there's nothing left to fall over.</summary>
        bool Squash()
        {
            bool crushed = _dead && _left < 1;
            _left = _dead ? 1 : Left;
            float wide = 1 + (1 - _left) * 0.25f;
            transform.localScale = new Vector3(wide, Mathf.Max(_left, 0.08f), wide);
            return crushed;
        }

        public string Skin { get; private set; }

        /// <summary>Whoever got them up off the floor was a crewmate, as far as anybody can tell.</summary>
        public bool Helped { get; set; }

        /// <summary>There's a dog in front of them, and it's having a good day.</summary>
        public bool Petting { get; set; }

        /// <summary>Somebody in their crew is on the floor in front of them.</summary>
        public bool Helping { get; set; }

        const float FlatAt = 1.6f; // this far into falling over they're on their back. After that they'd get up by themselves
        const float RisesFor = 1;
        bool _asleep; // in bed, so nobody saw them fall over
        float _downFor, _risingFor;
        string _rising;

        /// <summary>Keeps count of how long they've been on the floor, or getting up off it.</summary>
        void MindTheFloor(bool down, bool gone, float time)
        {
            if (down) (_downFor, _risingFor) = (StrungUp || _asleep ? FlatAt : _downFor + time, 0);
            else if (_downFor > 0) (_downFor, _risingFor, _rising) = (0, gone ? 0 : time, Helped ? "helped_up" : "get_up");
            else if (_risingFor > 0 && (_risingFor += time) > RisesFor) _risingFor = 0;
        }

        // On the floor they're a lot longer than they are standing up, so they turn on the way down to wherever there's room for that.
        const float LiesAt = 0.35f, Thick = 0.17f, FallsIn = 0.4f;
        bool _lies;
        float _lieTurn, _laid; // how far around, and how much of the way there they are
        Vector3 _lieShift;

        /// <summary>Where their head, hands and feet end up once they're flat, seen from where they stood.</summary>
        Vector3[] Flat(Pose pose)
        {
            foreach (var each in _poses.Values) each.Weight = each == pose ? 1 : 0;
            pose.Clip.SetTime(Mathf.Min(pose.Loops ? 0 : pose.Length - 0.001f, FlatAt - 0.1f));
            int input = 0;
            foreach (var each in _poses.Values) _mixer.SetInputWeight(input++, each.Weight);
            _graph.Evaluate();
            return _bones.Where(b => b.name == "Head" || b.name.EndsWith("Hand") || b.name.EndsWith("Foot") || b.name.EndsWith("Toes")).Append(_head).Where(b => b)
                .Select(b => Vector3.ProjectOnPlane(transform.InverseTransformPoint(b.position), Vector3.up)).ToArray();
        }

        void FindRoomToLie(Pose pose)
        {
            (_lieTurn, _lieShift) = (0, Vector3.zero);
            var weights = _poses.Values.Select(p => p.Weight).ToArray();
            var ends = Flat(pose);
            int n = 0;
            foreach (var each in _poses.Values) each.Weight = weights[n++]; // the next frame puts them back in it
            var from = transform.position + Vector3.up * LiesAt;
            // How far something that far from where they stood is into a wall or the furniture, and the way straight out of it. It's always looked at
            // from where they stood, which is somewhere there's room.
            Vector3 OutOf(Vector3 way)
            {
                float far = way.magnitude;
                if (far < 0.01f || !Physics.SphereCast(from, Thick, way, out var hit, far, 1 << Layers.Solid | 1 << Layers.Glass, QueryTriggerInteraction.Ignore)) return Vector3.zero;
                var flat = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
                return flat * Mathf.Max(0, Vector3.Dot(way.normalized * (hit.distance - far), flat));
            }
            float best = float.MaxValue;
            for (int i = 0; i < 24; i++)
            {
                float turn = (i + 1) / 2 * 15 * (i % 2 == 0 ? 1 : -1); // a little either way first
                var ways = ends.Select(e => transform.rotation * Quaternion.Euler(0, turn, 0) * e).ToArray();
                // Slid off whatever they're up against, as long as that isn't into something else.
                var shift = Vector3.zero;
                for (int again = 0; again < 4; again++)
                {
                    var worst = Vector3.zero;
                    foreach (var way in ways)
                        if (OutOf(shift + way) is var off && off.sqrMagnitude > worst.sqrMagnitude) worst = off;
                    if (worst.magnitude < 0.01f) break;
                    shift += worst * 1.02f;
                }
                // Sliding's better than turning around, and either's better than an arm through the wall.
                float cost = ways.Sum(w => OutOf(shift + w).magnitude) * 4 + OutOf(shift).magnitude * 8 + shift.magnitude * 0.7f + Mathf.Abs(turn) / 180;
                if (cost >= best - 0.001f) continue;
                (best, _lieTurn, _lieShift) = (cost, turn, shift);
                if (cost <= 0) return;
            }
        }

        /// <summary>Lays them down where there's room, a bit at a time, and brings them back as they get up.</summary>
        void LieDown(Pose pose, bool atOnce, float time)
        {
            // Not in bed, up in a snare, or down a pit.
            bool lies = pose != null && (_dead || _downFor > 0) && !_asleep && !StrungUp && _hung <= 0 && _last.y > -0.5f && _graph.IsValid();
            if (lies && !_lies) FindRoomToLie(pose);
            _lies = lies;
            _laid = lies ? atOnce ? 1 : Mathf.MoveTowards(_laid, 1, time / FallsIn) : _risingFor > 0 ? Mathf.MoveTowards(_laid, 0, time / RisesFor) : 0;
            if (_laid <= 0) return;
            float part = Mathf.SmoothStep(0, 1, _laid);
            transform.SetPositionAndRotation(transform.position + _lieShift * part, transform.rotation * Quaternion.Euler(0, _lieTurn * part, 0));
        }

        /// <summary>With nothing in hand, and no crowbar anywhere on them.</summary>
        public bool EmptyHanded { get; set; }

        /// <summary>Which color their spray paint is, or null if nobody's said. (0.8.11)</summary>
        public string CanColor { get; set; }
        string _canIs;

        /// <summary>Swaps the can in their hand for one in the right color.</summary>
        void PickCan()
        {
            if (CanColor == null || CanColor == _canIs || !_tools.TryGetValue(Toolbelt.Can, out var old)) return;
            _canIs = CanColor;
            if (!ModelSet.Current.Find("spray_can_" + CanColor)) return;
            var can = AddTool("spray_can_" + CanColor, old.transform.parent);
            can.transform.SetLocalPositionAndRotation(old.transform.localPosition, old.transform.localRotation);
            can.SetActive(false);
            _tools[Toolbelt.Can] = can;
            Destroy(old);
        }

        /// <summary>The animation for something that isn't in what's recorded: grab_hold, held, shove or fly_drone. Null for nothing special.</summary>
        public string Doing { get; set; }
        string _did;
        float _doingFor;

        /// <summary>The handset they've got to their ear, or null. (docs/plan-phones.md, 0.8.11)</summary>
        public string OnPhone { get; set; }

        /// <summary>It's them talking, and not whoever they've called.</summary>
        public bool Talking { get; set; }

        const float PicksUp = 0.8f, InHandAt = 0.35f, HangsUp = 0.7f, HungAt = 0.45f; // the takes in docs/briefs/art-26-2026-12-22.md
        GameObject _handset;
        Transform _head, _cordEnd;
        string _handsetIs;
        float _phoneFor, _hungFor = 99, _toEar;
        bool _phoneTake;

        /// <summary>Where the cord goes into the handset, once it's in their hand.</summary>
        public Vector3? CordEnd => _handset && _handset.activeSelf ? _cordEnd ? _cordEnd.position : _handset.transform.TransformPoint(0, -0.11f, 0) : (Vector3?)null;

        static readonly Dictionary<string, Color> HandsetColors = new Dictionary<string, Color>
        {
            ["almond"] = new Color(0.85f, 0.78f, 0.65f), ["avocado"] = new Color(0.4f, 0.45f, 0.2f), ["brown"] = new Color(0.33f, 0.21f, 0.13f),
            ["gold"] = new Color(0.78f, 0.58f, 0.18f), ["orange"] = new Color(0.85f, 0.4f, 0.12f), ["payphone"] = new Color(0.06f, 0.06f, 0.07f),
        };
        public static Color HandsetColor(string handset) => handset != null && HandsetColors.TryGetValue(handset.Substring(handset.LastIndexOf('_') + 1), out var color) ? color : new Color(0.82f, 0.78f, 0.68f);

        void MindThePhone(bool can, float time)
        {
            string wanted = can ? OnPhone : null;
            if (wanted != null)
            {
                if (_handsetIs != wanted)
                {
                    if (_handset) Destroy(_handset);
                    (_handsetIs, _phoneFor) = (wanted, 0);
                    if (_toolSpot) _handset = AddHandset(wanted, _toolSpot);
                    _cordEnd = _handset ? _handset.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "cord_end") : null;
                }
                _phoneFor += time;
                _hungFor = 0;
            }
            else _hungFor += time;
            _toEar = Mathf.MoveTowards(_toEar, wanted != null ? 1 : 0, time / InHandAt);
            if (!_handset) return;
            if (wanted == null && (_hungFor > HungAt || !can))
            {
                Destroy(_handset);
                (_handset, _handsetIs) = (null, null);
            }
            else if (_poses.ContainsKey("phone_pick_up") && _handset.activeSelf != _phoneFor >= InHandAt) _handset.SetActive(_phoneFor >= InHandAt);
        }

        /// <summary>The middle of the grip's in the hand, with the earpiece up and the side for their head facing +Z.</summary>
        static GameObject AddHandset(string id, Transform hand)
        {
            if (ModelSet.Current.Find(id)) return AddTool(id, hand);
            var handset = new GameObject(id);
            handset.transform.SetParent(hand, false);
            var color = HandsetColor(id);
            void Part(Vector3 at, Vector3 size) => Look.Box("Part", handset.transform, at, size, color, Layers.Robber, collides: false);
            Part(new Vector3(0, 0, -0.018f), new Vector3(0.034f, 0.17f, 0.026f));
            Part(new Vector3(0, 0.085f, 0), new Vector3(0.05f, 0.05f, 0.06f));
            Part(new Vector3(0, -0.085f, 0), new Vector3(0.05f, 0.05f, 0.06f));
            return handset;
        }

        /// <summary>How a handset sits in the hand in the phone_ takes. The hand's a quarter turn from it.</summary>
        static readonly Quaternion InHand = Quaternion.LookRotation(Vector3.left, Vector3.forward);

        /// <summary>Until there's a take for it, the arm goes up to their right ear over whatever else they're doing.</summary>
        void HoldPhone()
        {
            if (_phoneTake && _handset) _handset.transform.SetLocalPositionAndRotation(Vector3.zero, InHand);
            if (_phoneTake || _toEar <= 0 || !_rightHand || !_head) return;
            float much = Mathf.SmoothStep(0, 1, _toEar);
            var head = _head.rotation;
            var grip = _head.position + head * (new Vector3(0.135f, 0.02f, 0.05f) * Size);
            Reach(_rightHand, Quaternion.Inverse(transform.rotation) * (grip + head * (new Vector3(0.03f, -0.07f, 0) * Size) - Shoulder(_rightHand)) / Size, 1, much);
            if (!_handset) return;
            // From the ear down toward the mouth.
            var hold = Quaternion.LookRotation(head * Vector3.left, head * new Vector3(0, 0.88f, -0.47f));
            _handset.transform.SetPositionAndRotation(Vector3.Lerp(_rightHand.position, grip, much), Quaternion.Slerp(_rightHand.rotation, hold, much));
        }

        static Vector3 Shoulder(Transform hand) => hand.parent && hand.parent.parent ? hand.parent.parent.position : hand.position;

        /// <summary>1 for a grown-up.</summary>
        public float Size { get; private set; } = 1;

        /// <summary>How high the top of their head is, in the world.</summary>
        public float Top => _head ? _head.position.y + 0.3f * Size * transform.localScale.y : transform.position.y;

        /// <summary>The police carry a flashlight, and don't wear one.</summary>
        bool _police;
        bool _onShift; // a clerk or a worker. Their light's in their hand, and headlamps are for burglars
        GameObject _torch;
        Transform _leftHand, _rightHand, _toolSpot;
        GameObject _controller, _beltModel, _strapModel, _leftHeld;
        string _leftHeldId;

        /// <summary>Something small in the left hand, like a cop's notepad or a clerk's price gun, or null. (docs/plan-unused-models.md)</summary>
        public string InLeftHand
        {
            set
            {
                if (value == _leftHeldId) return;
                _leftHeldId = value;
                if (_leftHeld) Destroy(_leftHeld);
                _leftHeld = value != null && _leftHand && ModelSet.Current.Find(value) ? AddTool(value, _leftHand) : null;
            }
        }

        /// <summary>Somewhere with no room over their head, like the back of a car: no hat, and a mohawk's squashed. Set it before they're built.</summary>
        public bool LowRoof { get; set; }

        public void Build(string skin = Skins.Burglar)
        {
            Skin = skin;
            _burglar = skin.Contains("burglar");
            _santa = skin == Outfits.BadSanta;
            _krampus = skin == Outfits.Krampus;
            _uniform = skin.Contains("_worker");
            _police = skin.Contains("_police_") || skin.Contains("_detective_");
            _onShift = skin.Contains("_clerk") || skin.Contains("_worker");
            Size = Skins.IsKid(skin) ? 0.64f : _krampus ? KrampusSize : 1;
            var model = Skins.Body(skin);
            if (model)
            {
                var body = Instantiate(model, transform);
                body.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                StandUpStraight(body);
                bool knit = WearsSkiMask(skin);
                Skins.Dress(body, knit ? skin + Outfits.Bare : skin);
                foreach (var part in body.GetComponentsInChildren<SkinnedMeshRenderer>()) part.updateWhenOffscreen = true;
                var tool = _toolSpot = body.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "tool");
                FindBones(body);
                if (_krampus) AddKrampusGear(body);
                else if (tool)
                {
                    _crowbar = AddTool(_santa && ModelSet.Current.Find("candy_cane_crowbar") ? "candy_cane_crowbar" : "crowbar", tool);
                    foreach (var other in Toolbelt.All.Where(t => t.Flag != RobberFlags.None)) (_tools[other.Id] = AddTool(other.Id, tool)).SetActive(false);
                    if (_police && ModelSet.Current.Find("police_flashlight")) _torch = AddTool("police_flashlight", tool);
                }
                var head = _head = body.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Head");
                if (head && !_krampus)
                {
                    _headlamp = AddHeadlamp(head);
                    if (knit)
                    {
                        AddTool("ski_mask_worn", head);
                        _headlamp.localScale *= 1.1f; // around the outside of it
                        _knit = true;
                    }
                    if (skin.Contains("_worker")) AddWorkGear(body, head, skin, "hard_hat", "safety_vest");
                    if (skin.Contains("_clerk")) AddWorkGear(body, head, skin, ClerkHat(skin), "clerk_apron");
                    if (_police) AddWorkGear(body, head, skin, skin.Contains("_detective_") ? "fedora" : "police_cap", skin.Contains("_detective_") ? "" : "shoulder_radio");
                    if (_police) AddPoliceGear(body, skin);
                    string hair = knit ? "" : Outfits.Split(skin).hair;
                    AddMohawk(head, hair, LowRoof);
                    _hat = Outfits.IsHat(hair) || _santa;
                    if (_santa) AddSantaGear(body, head, skin);
                    _mask = AddTool(Toolbelt.Mask, head);
                    _mask.transform.localPosition = new Vector3(0, 0.05f, 0.115f); // its pivot is where it meets the face
                    _mask.SetActive(false);
                    // Somebody in a uniform holds up a clipboard where anybody else would hold up a camera. It's held in the hand, like a tool.
                    _camera = _uniform ? tool ? AddTool(RobberPlayer.Clipboard, tool) : null : AddTool("photo_camera", head);
                    if (!_uniform) _camera.transform.localPosition = new Vector3(0, -0.04f, 0.17f);
                    if (_camera) _camera.SetActive(false);
                }
                _leftHand = body.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "LeftHand");
                _rightHand = body.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "RightHand");
                if (!_krampus && _leftHand && _rightHand && ModelSet.Current.Find("drone_controller"))
                {
                    _controller = AddTool("drone_controller", body.transform);
                    _controller.SetActive(false);
                }
                if (_headlamp) _lens = _headlamp.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name.EndsWith("lens", System.StringComparison.OrdinalIgnoreCase));
                if (_lens) _lensOff = _lens.sharedMaterial;
                foreach (var part in body.GetComponentsInChildren<Transform>()) part.gameObject.layer = Layers.Robber;
                BuildPoses(body);
                // With the arms hanging, the crowbar points ahead and a little down, hook underneath.
                if (_crowbar && _poses.TryGetValue("idle", out _pose))
                {
                    _pose.Weight = 1;
                    LateUpdate();
                    _crowbar.transform.rotation = transform.rotation * Quaternion.LookRotation(new Vector3(0, -0.94f, -0.34f), new Vector3(0, -0.34f, 0.94f));
                    // The saw's blade runs along its -X, with the teeth underneath.
                    foreach (var other in _tools.Values) other.transform.rotation = transform.rotation * Quaternion.LookRotation(Vector3.right, new Vector3(0, 0.87f, 0.5f));
                    if (_torch) _torch.transform.rotation = transform.rotation;
                    AddBelt(body);
                }
            }
            else Look.Box("Body", transform, Vector3.up * 0.9f, new Vector3(0.45f, 1.8f, 0.3f), Color.black, Layers.Robber, collides: false);

            _light = new GameObject("Flashlight").AddComponent<Light>();
            _light.transform.SetParent(transform, false);
            Fog.AddFlashlight(_light); // it cuts a beam through smoke
            Flashlight(_light);
            gameObject.SetActive(false);
        }

        /// <summary>
        /// Puts every bone where it was when the skin went on, for whatever's about to be hung on them. A model comes in however its first
        /// animation starts, and that can be halfway through a punch, which put vests on crooked for good.
        /// </summary>
        static void StandUpStraight(GameObject body)
        {
            foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var stance = skin.sharedMesh.bindposes;
                var to = skin.transform.localToWorldMatrix;
                // From the hips out, since moving one moves everything past it.
                foreach (int i in Enumerable.Range(0, Mathf.Min(stance.Length, skin.bones.Length)).Where(i => skin.bones[i]).OrderBy(i => skin.bones[i].GetComponentsInParent<Transform>(true).Length))
                {
                    var at = to * stance[i].inverse;
                    skin.bones[i].SetPositionAndRotation(at.GetColumn(3), at.rotation);
                }
            }
        }

        /// <summary>
        /// Everybody in a burglar's outfit has their ski mask on, unless it says their face is showing. It goes over their hat or their
        /// mohawk, so neither one shows. (0.8.12)
        /// </summary>
        static bool WearsSkiMask(string skin) => skin.Contains("burglar") && !skin.EndsWith(Outfits.Bare) && ModelSet.Current.Find("ski_mask_worn");

        /// <summary>Finds the places for tools to hang, while they're standing still.</summary>
        void AddBelt(GameObject body)
        {
            var bones = body.GetComponentsInChildren<Transform>();
            var hips = bones.FirstOrDefault(t => t.name == "Hips");
            var chest = bones.FirstOrDefault(t => t.name == "Chest");
            if (!hips || !chest) return;
            Transform Spot(Transform bone, Vector3 at, Quaternion turn)
            {
                var spot = new GameObject("Tool spot").transform;
                spot.SetPositionAndRotation(transform.TransformPoint(at), transform.rotation * turn);
                spot.SetParent(bone, true);
                return spot;
            }
            // The belt's square, so everything hangs flat against one side of it.
            foreach (var (x, z, angle) in new[] { (0.12f, 0.15f, 0), (-0.12f, 0.15f, 0), (0.2f, -0.04f, 90), (-0.2f, -0.04f, -90), (0.1f, -0.15f, 180), (-0.1f, -0.15f, 180), (0f, 0.15f, 0) })
                _belt.Add(Spot(hips, new Vector3(x, BeltHeight, z), Quaternion.Euler(0, angle, 0)));
            GameObject Strap(string model, Transform bone, float height)
            {
                if (!ModelSet.Current.Find(model)) return null;
                var strap = AddTool(model, Spot(bone, Vector3.up * height, Quaternion.identity));
                strap.SetActive(false);
                return strap;
            }
            if (_police && Strap("duty_belt", hips, 0.96f) is { } duty)
            {
                Skins.Dress(duty, Skin);
                duty.SetActive(true);
            }
            _beltModel = Strap("tool_belt", hips, BeltHeight);
            _strapModel = Strap("back_strap", chest, 0);
            _back[Toolbelt.Crowbar] = Spot(chest, new Vector3(0.08f, 1.08f, -0.16f), Quaternion.Euler(0, 0, 30) * Quaternion.Euler(0, 90, 0));
            _back[Toolbelt.Saw] = Spot(chest, new Vector3(0.15f, 1.03f, -0.185f), Quaternion.Euler(0, 0, -52));
            _back[Toolbelt.Plank] = Spot(chest, new Vector3(0.01f, 1.15f, -0.215f), Quaternion.Euler(0, 0, -28));
        }

        /// <summary>Tools are smaller when they're worn than in hand. At full size, they look ridiculous.</summary>
        static GameObject AddWorn(string id, Transform spot)
        {
            var tool = AddTool(id, spot);
            tool.transform.localScale *= id switch { Toolbelt.Plank => 0.55f, Toolbelt.Saw => 0.75f, Toolbelt.Crowbar => 0.72f, Toolbelt.Brick => 0.62f, Toolbelt.Mask => 0.75f, _ => 0.8f };
            return tool;
        }

        /// <summary>Hangs everything they've brought on them, except for what's in hand.</summary>
        void Wear(int state, string inHand)
        {
            if (_belt.Count == 0) return;
            int wearing = state & Toolbelt.WornMask;
            if (wearing != _wearing)
            {
                _wearing = wearing;
                foreach (var (_, tool) in _worn) Destroy(tool);
                _worn.Clear();
                int place = 0;
                for (int i = 0; i < Toolbelt.All.Length; i++)
                {
                    string id = Toolbelt.All[i].Id;
                    for (int n = 0; n < Toolbelt.CountWorn(state, i); n++)
                    {
                        bool large = _back.TryGetValue(id, out var spot);
                        if (!large) spot = _belt[place++ % _belt.Count];
                        var tool = AddWorn(id, spot);
                        tool.transform.localPosition = large ? Vector3.back * n * 0.04f : id == Toolbelt.Mask ? new Vector3(0, -0.04f, 0.035f) : new Vector3(0, 0, 0.02f);
                        if (id == Toolbelt.Brick) tool.transform.localRotation = Quaternion.Euler(90, 0, 0); // flat against them
                        _worn.Add((id, tool));
                    }
                }
            }
            if (!_spareCrowbar) _spareCrowbar = AddWorn(Toolbelt.Crowbar, _back[Toolbelt.Crowbar]);
            _spareCrowbar.SetActive(!_santa && !EmptyHanded && inHand != Toolbelt.Crowbar); // it only comes out for a job
            bool missing = false, masked = (state & (int)RobberFlags.Masked) != 0;
            foreach (var (id, tool) in _worn)
            {
                bool held = !missing && id == inHand || masked && id == Toolbelt.Mask;
                missing |= held && id == inHand;
                masked &= id != Toolbelt.Mask;
                if (tool.activeSelf == held) tool.SetActive(!held);
            }
            bool onBelt = false, onBack = false;
            foreach (var (id, _) in _worn)
            {
                if (_back.ContainsKey(id)) onBack = true;
                else onBelt = true;
            }
            if (_beltModel) _beltModel.SetActive(onBelt);
            if (_strapModel) _strapModel.SetActive(_spareCrowbar.activeSelf || onBack);
        }

        void BuildPoses(GameObject body)
        {
            var animator = body.TryGetComponent<Animator>(out var had) ? had : body.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _graph = PlayableGraph.Create("Burglar");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var clips = (_krampus ? ModelSet.Current.KrampusClips : Size < 1 ? ModelSet.Current.KidClips : ModelSet.Current.BurglarClips).Where(c => c).ToList();
            _mixer = AnimationMixerPlayable.Create(_graph, clips.Count);
            for (int i = 0; i < clips.Count; i++)
            {
                string name = clips[i].name.Substring(clips[i].name.IndexOf('|') + 1); // "burglar_rig|walk"
                var playable = AnimationClipPlayable.Create(_graph, clips[i]);
                _graph.Connect(playable, 0, _mixer, i);
                _poses[name] = new Pose
                {
                    Clip = playable, Length = clips[i].length, Loops = name == "crawl" || name == "rope_climb" || name.EndsWith("idle") || name.EndsWith("walk") || name == "run" || name.StartsWith("sit_") || name == "down_loop" || name == "sniff" || name == "spray_shake" || name.StartsWith("spray_paint") || name == "help_up" || name == "grab_hold" || name == "held" || name == "take_photo" || name == "fly_drone" || name == "flashlight_aim" || name == "radio_talk" || name == "hands_up" || name == "clipboard_hold" || name == "pick_lock" || name == "phone_talk" || name == "phone_listen" || name == "sleep" || name == "scrub_wall" || name.StartsWith("work_"),
                    Stride = (name == "run" ? _krampus ? 2.44f : 2.6f : name.EndsWith("walk") ? _krampus ? 1.3f : 1.6f : name == "crawl" ? 0.7f : 0) * Size,
                };
            }
            AnimationPlayableOutput.Create(_graph, "Burglar", animator).SetSourcePlayable(_mixer);
        }

        void OnEnable()
        {
            SwingGate.Walkers.Add(transform);
            Crowd.People.Add(this);
        }

        void OnDisable()
        {
            SwingGate.Walkers.Remove(transform);
            Crowd.People.Remove(this);
        }

        /// <summary>It's you, seen from outside, so it's not in your way.</summary>
        public bool IsYou { get; set; }

        /// <summary>Somebody's playing them, or might be. They're in your way, but they never push you anywhere.</summary>
        public bool IsPlayer { get; set; }

        /// <summary>They've quit, so you walk right through them. (Departure)</summary>
        public bool IsLeaving { get; set; }

        /// <summary>On their feet, where you'd bump into them.</summary>
        public bool IsSolid => !IsYou && !IsLeaving && !_sitting && !_dead && !_asleep && !StrungUp && _hung <= 0 && _downFor <= 0 && _risingFor <= 0;

        void OnDestroy()
        {
            if (_graph.IsValid()) _graph.Destroy();
        }

        /// <summary>Puts a tool in a hand.</summary>
        public static GameObject AddTool(string id, Transform hand)
        {
            var model = ModelSet.Current.Find(id);
            var tool = model
                ? Instantiate(model, hand)
                : StandInTool(id, hand);
            tool.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            foreach (var part in tool.GetComponentsInChildren<Transform>()) part.gameObject.layer = Layers.Robber;
            return tool;
        }

        /// <summary>A few boxes in about the right shape, until there's a model.</summary>
        static GameObject StandInTool(string id, Transform hand)
        {
            var tool = new GameObject(id);
            tool.transform.SetParent(hand, false);
            var steel = new Color(0.55f, 0.57f, 0.6f);
            void Part(Vector3 at, Vector3 size, Color color, float lean = 0) =>
                Look.Box("Part", tool.transform, at, size, color, Layers.Robber, collides: false).transform.localRotation = Quaternion.Euler(0, 0, lean);
            switch (id)
            {
                case Toolbelt.Sledge: // until docs/briefs gets its model
                    Part(new Vector3(0, 0.25f, 0), new Vector3(0.035f, 0.7f, 0.035f), new Color(0.6f, 0.45f, 0.25f));
                    Part(new Vector3(0, 0.62f, 0), new Vector3(0.22f, 0.1f, 0.1f), new Color(0.25f, 0.25f, 0.27f));
                    break;
                case Toolbelt.Torch:
                    Part(new Vector3(0, 0.08f, 0), new Vector3(0.04f, 0.2f, 0.04f), new Color(0.15f, 0.15f, 0.15f));
                    Part(new Vector3(0, 0.22f, 0.04f), new Vector3(0.02f, 0.12f, 0.02f), steel, -30);
                    Part(new Vector3(0, -0.2f, 0), new Vector3(0.12f, 0.32f, 0.12f), new Color(0.2f, 0.5f, 0.25f)); // the tank
                    break;
                case Toolbelt.Cutters:
                    foreach (int x in new[] { -1, 1 })
                    {
                        Part(new Vector3(x * 0.03f, 0, 0), new Vector3(0.024f, 0.16f, 0.024f), new Color(0.8f, 0.15f, 0.1f), x * -10);
                        Part(new Vector3(x * -0.01f, 0.12f, 0), new Vector3(0.02f, 0.08f, 0.014f), steel, x * 12);
                    }
                    break;
                case RobberPlayer.Clipboard:
                    Part(Vector3.zero, new Vector3(0.23f, 0.31f, 0.012f), new Color(0.55f, 0.38f, 0.2f));
                    Part(new Vector3(0, -0.01f, -0.008f), new Vector3(0.2f, 0.26f, 0.004f), new Color(0.95f, 0.94f, 0.9f));
                    Part(new Vector3(0, 0.14f, -0.012f), new Vector3(0.09f, 0.035f, 0.012f), steel);
                    break;
                case Toolbelt.Plank:
                    Part(new Vector3(0, 0.1f, 0), new Vector3(0.18f, 1.2f, 0.035f), new Color(0.68f, 0.5f, 0.3f));
                    break;
                case Toolbelt.Picks:
                    Part(new Vector3(0, -0.02f, 0), new Vector3(0.07f, 0.1f, 0.02f), new Color(0.2f, 0.14f, 0.1f));
                    for (int i = -1; i <= 1; i++) Part(new Vector3(i * 0.022f, 0.08f, 0), new Vector3(0.007f, 0.12f - i * 0.02f, 0.005f), steel, i * -8);
                    break;
                case Toolbelt.Charge: // until Andy makes one
                    for (int i = -1; i <= 1; i++) Part(new Vector3(i * 0.05f, 0, 0), new Vector3(0.045f, 0.22f, 0.045f), new Color(0.7f, 0.12f, 0.1f));
                    Part(new Vector3(0, 0, 0.03f), new Vector3(0.16f, 0.03f, 0.02f), new Color(0.12f, 0.12f, 0.12f));
                    Part(new Vector3(0, 0.02f, 0.04f), new Vector3(0.08f, 0.07f, 0.03f), new Color(0.2f, 0.22f, 0.2f));
                    break;
                case Toolbelt.Steak:
                    Part(Vector3.zero, new Vector3(0.2f, 0.025f, 0.14f), new Color(0.85f, 0.78f, 0.68f));
                    Part(new Vector3(0, 0.004f, 0), new Vector3(0.17f, 0.026f, 0.11f), new Color(0.62f, 0.12f, 0.1f));
                    Part(new Vector3(0, 0.008f, 0.02f), new Vector3(0.12f, 0.024f, 0.018f), new Color(0.93f, 0.9f, 0.82f));
                    Part(new Vector3(0, 0.008f, -0.02f), new Vector3(0.018f, 0.024f, 0.07f), new Color(0.93f, 0.9f, 0.82f));
                    foreach (int x in new[] { -1, 1 }) Part(new Vector3(x * 0.05f, 0.02f, -0.02f), new Vector3(0.022f, 0.012f, 0.012f), new Color(0.2f, 0.55f, 0.85f));
                    break;
                case Toolbelt.Doorstop:
                    for (int i = 0; i < 4; i++) Part(new Vector3(0, i * 0.035f - 0.05f, 0), new Vector3(0.07f, 0.036f, 0.07f - i * 0.016f), new Color(0.75f, 0.35f, 0.12f));
                    break;
                case Toolbelt.Mask:
                    var rubber = new Color(0.07f, 0.08f, 0.07f);
                    Part(Vector3.zero, new Vector3(0.17f, 0.2f, 0.07f), rubber);
                    foreach (int x in new[] { -1, 1 }) Part(new Vector3(x * 0.042f, 0.04f, 0.037f), new Vector3(0.06f, 0.055f, 0.01f), new Color(0.5f, 0.6f, 0.45f));
                    Part(new Vector3(0, -0.06f, 0.07f), new Vector3(0.08f, 0.08f, 0.09f), new Color(0.3f, 0.34f, 0.24f));
                    break;
                default:
                    Part(Vector3.zero, new Vector3(0.03f, 0.6f, 0.03f), Color.red);
                    break;
            }
            return tool;
        }

        public static Color ColorOf(string hair) => hair switch
        {
            "mohawk_green" => new Color(0.23f, 0.73f, 0.22f),
            "mohawk_pink" => new Color(0.88f, 0.29f, 0.62f),
            "mohawk_red" => new Color(0.78f, 0.12f, 0.1f),
            "mohawk_blue" => new Color(0.15f, 0.38f, 0.85f),
            "mohawk_yellow" => new Color(0.95f, 0.8f, 0.25f),
            _ => new Color(0.07f, 0.07f, 0.08f),
        };

        /// <summary>Spikes down the middle of the head, front to back, whatever else is on it. Each leans out from the middle of the skull.</summary>
        /// <summary>A mohawk, or a hat, which goes on in the same place as a hard hat.</summary>
        static void AddMohawk(Transform head, string hair, bool lowRoof)
        {
            if (hair == "") return;
            if (Outfits.IsHat(hair))
            {
                if (!lowRoof && ModelSet.Current.Find(hair)) AddTool(hair, head).transform.localPosition = new Vector3(0, 0.142f, 0);
                return;
            }
            float[] lengths = { 0.07f, 0.12f, 0.15f, 0.17f, 0.17f, 0.15f, 0.12f, 0.08f };
            for (int i = 0; i < lengths.Length; i++)
            {
                var turn = Quaternion.Euler(34 - i * 17, 0, 0);
                float from = 0.1f, to = SkullRadius + lengths[i] * (lowRoof ? 0.25f : 1);
                Look.Box("Mohawk", head, new Vector3(0, SkullHeight, 0) + turn * Vector3.up * (from + to) / 2, new Vector3(i % 2 == 0 ? 0.034f : 0.04f, to - from, 0.066f), ColorOf(hair), Layers.Robber, collides: false).transform.localRotation = turn;
            }
        }

        /// <summary>A hat, and a vest or an apron, in the colors of whoever they work for.</summary>
        /// <summary>What a clerk wears on their head, which decides the apron too. Tellers, jewelers and pharmacists go without either.</summary>
        static string ClerkHat(string skin) => skin.Split('_')[1] switch
        {
            "bank" or "jeweler" or "pharmacy" => "",
            "pizza" or "diner" => "paper_hat",
            "donut" or "arcade" or "video" or "records" => "clerk_visor",
            _ => "clerk_cap",
        };

        /// <summary>A hat, a beard that's come off, a dirty belly, and a sack of other people's things. Where they go is in the notes that came with them.</summary>
        void AddSantaGear(GameObject body, Transform head, string skin)
        {
            var bones = body.GetComponentsInChildren<Transform>();
            foreach (var (model, bone, up) in new[] { ("santa_hat", "Head", 0.142f), ("santa_beard_pulled_down", "Head", 0), ("santa_belly_dirty", "Spine", 0), ("loot_sack_worn", "Chest", 0) })
            {
                var on = bones.FirstOrDefault(t => t.name == bone);
                if (!on || LowRoof && model == "santa_hat" || !ModelSet.Current.Find(model)) continue;
                var worn = AddTool(model, on);
                worn.transform.localPosition = new Vector3(0, up, 0);
                Skins.Dress(worn, skin);
            }
        }

        // As he comes, he's taller than a doorway even hunched over. Like this he's just under one, except with his hands full.
        const float KrampusSize = 0.92f, Hunch = 50, StuffedAt = 1.5f;
        GameObject _basketLoot;
        Transform _spine;

        /// <summary>His basket, with somebody already in it, and eyes that glow in the dark. (docs/plan-santa.md)</summary>
        void AddKrampusGear(GameObject body)
        {
            body.transform.localScale = Vector3.one * Size;
            var bones = body.GetComponentsInChildren<Transform>();
            _spine = bones.FirstOrDefault(t => t.name == "Spine");
            var eyes = bones.FirstOrDefault(t => t.name == "krampus_eyes_glow");
            if (eyes) eyes.GetComponent<Renderer>().sharedMaterial = Look.Material(new Color(1f, 0.32f, 0.05f), "Glow");
            var chest = bones.FirstOrDefault(t => t.name == "Chest");
            if (!chest || !ModelSet.Current.Find(Catalog.KrampusBasket)) return;
            _basketLoot = AddTool(Catalog.KrampusBasket, chest).GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.EndsWith("_loot"))?.gameObject;
            if (_basketLoot) _basketLoot.SetActive(false);
        }

        /// <summary>He has other names for some of these, and more to do while he's standing still. (Burglar.Sniffs)</summary>
        string KrampusPose(RobberFlags flags, string pose)
        {
            const RobberFlags Said = RobberFlags.Crouched | RobberFlags.Light;
            if (pose == "idle" || pose == "crouch_idle" || pose == "carry_walk" && (flags & Said) != 0)
                return (flags & Said) switch { Burglar.Laughs => "laugh", Burglar.StuffsBasket => "stuff_basket", Burglar.Sniffs => "sniff", _ => "idle" };
            return pose == "swing" ? "swipe" : pose == "crouch_walk" ? "walk" : pose;
        }

        /// <summary>
        /// Vests are made wider than the chest, with no holes for the arms, so an arm reaching across came out through the front of one.
        /// This wide, they're inside the shoulders.
        /// </summary>
        const float VestWide = 0.77f;

        /// <summary>Officers get a vest, a nightstick on the hip and a badge on the chest. A detective has the badge on the belt. (docs/plan-unused-models.md)</summary>
        void AddPoliceGear(GameObject body, string skin)
        {
            var bones = body.GetComponentsInChildren<Transform>();
            var chest = bones.FirstOrDefault(t => t.name == "Chest");
            var hips = bones.FirstOrDefault(t => t.name == "Hips");
            if (!chest || !hips) return;
            bool detective = skin.Contains("_detective_");
            GameObject On(string model, Transform bone, Vector3 at, Quaternion turn)
            {
                if (!ModelSet.Current.Find(model)) return null;
                var spot = new GameObject(model).transform;
                spot.SetPositionAndRotation(transform.TransformPoint(at), transform.rotation * turn);
                spot.SetParent(bone, true);
                var it = AddTool(model, spot);
                return it;
            }
            float front = 0.13f;
            if (!detective && !skin.EndsWith("_sergeant") /* there's no vest painted in that picture */ && (skin.StartsWith("female_") ? "armor_vest_female" : "armor_vest") is var vest && ModelSet.Current.Find(vest))
            {
                var worn = AddTool(vest, transform); // made to be put on somebody standing here, like the safety vest
                Skins.Dress(worn, skin); // undressed, it's painted from the burglar's picture, which is bright pink under the vest
                worn.transform.localScale = new Vector3(VestWide, 1, 0.82f);
                worn.transform.SetParent(chest, true);
                front = skin.StartsWith("female_") ? 0.187f : 0.165f; // right up against it
            }
            if (detective) On("police_badge", hips, new Vector3(0.12f, BeltHeight + 0.03f, 0.16f), Quaternion.identity);
            else
            {
                On("police_badge", chest, new Vector3(0.1f, 1.37f, front), Quaternion.identity);
                On("nightstick", hips, new Vector3(-0.22f, 0.82f, 0.02f), Quaternion.Euler(0, 0, 8));
            }
        }

        void AddWorkGear(GameObject body, Transform head, string skin, string hatModel, string worn)
        {
            if (!ModelSet.Current.Find(hatModel)) return;
            if (!LowRoof)
            {
                var hat = AddTool(hatModel, head);
                hat.transform.localPosition = new Vector3(0, 0.142f, 0);
                Skins.Dress(hat, skin);
            }
            var chest = body.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Chest");
            string fits = skin.StartsWith("female_") ? worn + "_female" : worn;
            if (!chest || !ModelSet.Current.Find(fits)) return;
            var vest = AddTool(fits, transform); // it's made to be put on somebody standing here
            Skins.Dress(vest, skin);
            if (worn == "safety_vest") vest.transform.localScale = new Vector3(VestWide, 1, 0.9f);
            vest.transform.SetParent(chest, true);
        }

        const float SkullHeight = 0.08f, SkullRadius = 0.13f;

        /// <summary>The pivot is in the middle of the strap, so it goes around whatever head it's given.</summary>
        static Transform AddHeadlamp(Transform head)
        {
            var model = ModelSet.Current.Find("headlamp");
            var headlamp = new GameObject("Headlamp");
            headlamp.transform.SetParent(head, false);
            headlamp.transform.SetLocalPositionAndRotation(new Vector3(0, LampHeight, 0.01f), Quaternion.identity);
            if (model)
            {
                HouseView.AddModel(model, headlamp.transform, Vector3.zero, Color.gray);
                return headlamp.transform;
            }
            for (int i = 0; i < 10; i++)
            {
                var outward = Quaternion.Euler(0, i * 36, 0) * Vector3.forward;
                Look.Box("Strap", headlamp.transform, Vector3.Scale(outward, new Vector3(0.088f, 0, 0.102f)), new Vector3(0.064f, 0.028f, 0.006f), new Color(0.75f, 0.12f, 0.1f), Layers.Robber, collides: false)
                    .transform.localRotation = Quaternion.LookRotation(outward);
            }
            Look.Box("Lamp", headlamp.transform, new Vector3(0, 0.005f, 0.12f), new Vector3(0.065f, 0.055f, 0.04f), new Color(0.08f, 0.08f, 0.09f), Layers.Robber, collides: false);
            Look.Box("Lens", headlamp.transform, new Vector3(0, 0.005f, 0.141f), new Vector3(0.045f, 0.038f, 0.006f), new Color(1f, 0.95f, 0.8f), Layers.Robber, collides: false);
            return headlamp.transform;
        }

        public static void Flashlight(Light light)
        {
            light.type = LightType.Spot;
            light.spotAngle = 48;
            light.innerSpotAngle = 20;
            light.range = 14;
            light.intensity = 22;
            light.color = new Color(1f, 0.95f, 0.85f);
            light.shadows = LightShadows.Soft;
        }

        /// <summary>Sits them down in whatever they've been made a part of, for good: sit_drive, sit_ride or sit_back. False if the model can't sit.</summary>
        public bool Sit(string how)
        {
            if (!_poses.TryGetValue(how, out var pose) && !_poses.TryGetValue("sit_drive", out pose)) return false;
            _pose = pose;
            _sitting = true;
            _light.enabled = false;
            if (_crowbar) _crowbar.SetActive(false);
            Advance(0, 0, true);
            return true;
        }

        string _dive;
        float _diveFor;

        /// <summary>Throwing themselves out of a van's way, up to when they're back on their feet.</summary>
        public bool IsDiving => _dive != null;

        /// <summary>Throws them that way, out in the world, whichever way they're facing. Whoever's moving them does the moving. (Sidestep)</summary>
        public void Dive(Vector3 way)
        {
            way = transform.InverseTransformDirection(way);
            string dive = Mathf.Abs(way.x) >= Mathf.Abs(way.z) ? way.x < 0 ? "dive_left" : "dive_right" : way.z < 0 ? "dive_back" : "dive_forward";
            if (_dead || _downFor > 0 || !_poses.TryGetValue(dive, out var pose)) return; // it's a hop, then
            (_dive, _diveFor, _emote, pose.Time) = (dive, 0, null, 0);
            ShowFingers(null);
            if (Sounds.IsRecorded("dive_whoosh")) Sounds.Play("dive_whoosh", transform.position + Vector3.up);
        }

        void MindTheDive(bool stops, float time)
        {
            if (_dive == null) return;
            bool wasUp = _diveFor < Sidestep.InTheAir;
            _diveFor += time;
            if (stops || _diveFor >= Sidestep.Dives) _dive = null;
            else if (wasUp && _diveFor >= Sidestep.InTheAir) Sounds.Play(Sounds.IsRecorded("dive_roll") ? "dive_roll" : "body_fall", transform.position + Vector3.up * 0.2f);
        }

        string PoseFor(RobberFlags flags, float speed, float height)
        {
            if (_asleep && _poses.ContainsKey("sleep")) return "sleep";
            if (_dive != null) return _dive;
            if (_act != null) return _act;
            string pose = UsualPose(flags, speed, height);
            if (_krampus) pose = KrampusPose(flags, pose);
            if (pose == "shocked" && (flags & RobberFlags.Dead) == 0)
            {
                pose = Had("knocked_down", pose);
                return _downFor < FlatAt ? pose : Had("down_loop", pose);
            }
            if (pose == "swing" && Toolbelt.InHand(flags)?.Id == Toolbelt.Can)
            {
                return (flags & RobberFlags.Crouched) != 0 ? Had("spray_paint_low", "crouch_idle") : Had("spray_paint", "idle");
            }
            if (_dance != null)
            {
                if (pose == "walk" || pose == "run" && speed < 4.5f) return _dance; // walking's right on the edge of running
                if (pose == "run") _dance = null;
                else if (pose == "idle") return Had("dance_idle", pose);
            }
            if (HoldsBall && PoseWithBall(pose) is { } plays) return plays;
            if (Trash && pose is "idle" or "walk" or "run") return Had("carry_walk", pose); // standing still, it just stops mid-step
            if (pose == "idle" || pose == "crouch_idle")
            {
                if (_risingFor > 0) return Had(_rising, pose);
                if (Petting) return Had("pet_dog", Had("help_up", pose));
                if (Helping) return Had("help_up", pose);
            }
            if (pose != "idle" && pose != "walk" && pose != "crouch_idle") return pose;
            if (OnPhone != null && pose != "crouch_idle") return Had(pose == "walk" ? "phone_walk" : _phoneFor < PicksUp ? "phone_pick_up" : Talking ? "phone_talk" : "phone_listen", pose);
            if (_hungFor < HangsUp && pose == "idle") return Had("phone_hang_up", pose);
            switch (Doing)
            {
                case "grab_hold": return Had(_doingFor < 0.5f ? "grab" : "grab_hold", pose);
                case "held": case "shove": return Had(Doing, pose);
                case "fly_drone" when pose == "idle": return Had("fly_drone", pose);
                case { } work when work.StartsWith("work_") && pose != "walk": return Had(work, pose);
                case "sit_bunk": return Had(Doing, pose);
                case "cuffed_walk": return Had(pose == "walk" ? Doing : "cuffed_idle", pose);
                case "rope_climb": case "crawl": case "spoon_dig_idle": return Had(Doing, "crouch_idle"); // on their stomach, or on their knees, however fast they're going
                case "cart_push_walk": return Had(Doing, pose); // standing still, it just stops mid-step
                case "mail" when pose == "idle": return Had(_doingFor < 1.8f ? "mail_check" : "work_stand", Had("work_stand", pose)); // out of the box, and then they go through it
                case "browse" when pose == "idle": return Had("browse_idle", pose);
                case "cones": return pose == "crouch_idle" ? pose : Had("cone_walk", pose); // standing still, it just stops mid-step
                case { } lays when lays.StartsWith("cone_"): return Had(lays, pose);
                case "freeze_point" or "radio_talk" or "flashlight_aim" or "pick_lock" when pose == "idle": return Had(Doing, pose);
            }
            if (_police && (flags & RobberFlags.Light) != 0 && pose != "crouch_idle") return Had("flashlight_" + pose, pose);
            if ((flags & RobberFlags.Filming) == 0) return pose;
            if (_uniform) return pose == "walk" ? Had("clipboard_walk", pose) : pose == "idle" ? Had("clipboard_hold", pose) : pose;
            return pose == "idle" ? Had("take_photo", pose) : pose;
        }

        string Had(string pose, string otherwise) => _poses.ContainsKey(pose) ? pose : otherwise;

        static readonly HashSet<string> Said = new HashSet<string>();

        /// <summary>
        /// Once for each pose a body wanted and didn't have. Without it, they just stay in the last pose they had, sliding along if
        /// that was standing still, and nothing says why.
        /// </summary>
        void Missing(string pose)
        {
            string who = _krampus ? "Krampus" : Size < 1 ? "kid" : "burglar";
            if (!Said.Add(who + "/" + pose)) return;
            Debug.LogWarning($"A {who} wanted the \"{pose}\" animation and has none by that name. It has: {string.Join(", ", _poses.Keys.OrderBy(k => k))}");
        }

        static string UsualPose(RobberFlags flags, float speed, float height)
        {
            bool Is(RobberFlags flag) => (flags & flag) != 0;
            if (Is(RobberFlags.Dead)) return height < -1 ? "fall" : "shocked";
            if (Is(RobberFlags.Down)) return "shocked"; // flat on the floor, but they'll get up
            if (Is(RobberFlags.Airborne)) return Is(RobberFlags.Crouched) ? "climb" : "jump";
            if (Is(RobberFlags.Swinging)) return "swing";
            if (Is(RobberFlags.Carrying)) return "carry_walk"; // standing still, it just stops mid-step
            if (Is(RobberFlags.Crouched)) return speed > 0.2f ? "crouch_walk" : "crouch_idle";
            return speed > 3.2f ? "run" : speed > 0.2f ? "walk" : "idle";
        }

        public void Show(EntityState state) => Show(state, TapeDeck.Interval);

        /// <summary>In a house, where they are is where they are in that house, wherever the house is.</summary>
        public bool InHouse { get; set; }

        /// <summary>Shows them as they are now, this long after the last time.</summary>
        public void Show(EntityState state, float time)
        {
            time = Mathf.Max(time, 0.001f);
            var flags = (RobberFlags)state.State;
            var position = state.Position.ToUnity();
            float moved = Vector3.Distance(new Vector3(position.x, 0, position.z), new Vector3(_last.x, 0, _last.z));
            bool jumped = moved > 1; // out of shot for a while, or a different part of the tape
            _last = position;
            _dead = (flags & RobberFlags.Dead) != 0;

            if (InHouse) transform.SetLocalPositionAndRotation(position, Quaternion.Euler(0, state.Yaw, 0));
            else transform.SetPositionAndRotation(position, Quaternion.Euler(0, state.Yaw, 0));
            bool crushed = Squash();
            HangUp(time);
            _light.enabled = (flags & RobberFlags.Light) != 0 && !_dead && !_krampus; // he sees in the dark
            if (_lens) _lens.sharedMaterial = _light.enabled ? Look.Material(new Color(1f, 0.95f, 0.85f), "Glow") : _lensOff;
            _light.transform.SetLocalPositionAndRotation(new Vector3(0, (flags & RobberFlags.Crouched) != 0 ? 1f : 1.55f, 0.25f), Quaternion.Euler(state.Pitch, 0, 0));
            if (_mask) _mask.SetActive((flags & RobberFlags.Masked) != 0);
            if (_headlamp)
            {
                // Nobody sits around at home in a headlamp. It goes up over a mask, so it doesn't cover an eye.
                bool worn = (_burglar || _light.enabled && !_police && !_onShift) && !_hat; // there's no room for it with a hat on
                if (_headlamp.gameObject.activeSelf != worn) _headlamp.gameObject.SetActive(worn);
                bool over = _knit || (flags & RobberFlags.Masked) != 0;
                _headlamp.localPosition = new Vector3(0, over ? 0.165f : LampHeight, _knit ? -0.01f : over ? 0.02f : 0.01f);
            }
            if (_torch) _torch.SetActive(_light.enabled);
            if (_camera) _camera.SetActive((flags & RobberFlags.Filming) != 0);
            _doingFor = Doing == _did ? _doingFor + time : 0;
            _did = Doing;
            bool checking = _uniform && (flags & RobberFlags.Checking) != 0; // both hands are on the clipboard
            bool paint = Toolbelt.InHand(flags)?.Id == Toolbelt.Can; // even somebody out for a walk
            bool free = (!EmptyHanded || paint) && OnPhone == null && Doing == null && !IsEmoting && !HoldsBall && !Trash && _act == null && !Helping && !Petting && (flags & RobberFlags.Carrying) == 0 && !checking, other = false;
            string inHand = free ? Toolbelt.InHand(flags)?.Id : null;
            if (inHand == Toolbelt.Can) PickCan();
            foreach (var tool in _tools)
            {
                bool held = tool.Key == inHand;
                tool.Value.SetActive(held);
                other |= held;
            }
            if (_crowbar) _crowbar.SetActive(free && !other && (!_uniform || (flags & RobberFlags.Swinging) != 0)); // nobody reads a meter with a crowbar
            Wear(state.State, !free ? null : other ? inHand : Toolbelt.Crowbar);

            MindThePhone(!_dead && (flags & (RobberFlags.Down | RobberFlags.Carrying)) == 0, time);
            _asleep = BreakIn.IsAsleep(state) && !_dead;
            MindTheFloor((flags & RobberFlags.Down) != 0 && !_dead, jumped || _dead, time);
            if (_downFor > 0) _emote = null;
            if ((_danceLeft -= time) <= 0 || _dead || (flags & (RobberFlags.Down | RobberFlags.Crouched | RobberFlags.Airborne | RobberFlags.Carrying | RobberFlags.Swinging)) != 0) _dance = null;
            MindTheDive(_dead || _downFor > 0 || _asleep || jumped, time);
            MindTheAct(_dead || _downFor > 0 || _asleep);
            string wanted = StrungUp ? Had("fall", "jump") : PoseFor(flags, jumped ? 0 : moved / time / Size, position.y);
            if (!_poses.TryGetValue(wanted, out var pose))
            {
                Missing(wanted);
                return;
            }
            LieDown(pose, jumped || crushed, time);
            _phoneTake = wanted.StartsWith("phone_");
            if (pose != _pose && !pose.Loops) pose.Time = wanted == "ball_shoot" ? BallPath.LetsGo : wanted == _act ? _actFrom : 0; // they'd let go of it by the time anybody heard
            _pose = pose;
            if (crushed) pose.Time = FlatAt;
            if (_controller) _controller.SetActive(_poses.TryGetValue("fly_drone", out var flying) && pose == flying);
            HoldWork(wanted);
            if (_basketLoot && (jumped || wanted == "stuff_basket" && pose.Time > StuffedAt)) _basketLoot.SetActive(!jumped);
            Advance(time, jumped ? 0 : moved, jumped || crushed);
        }

        public bool IsKrampus => _krampus;

        /// <summary>How many seconds into what they're doing.</summary>
        public float Into => _pose?.Time ?? 0;

        GameObject _shovel, _meter;

        /// <summary>What they dig with. Set it before they start.</summary>
        public string Shovel { get; set; } = "work_shovel";

        /// <summary>From their left hand to their right.</summary>
        public Vector3 AcrossHands => _leftHand && _rightHand ? _rightHand.position - _leftHand.position : Vector3.zero;

        /// <summary>What a crew's animations have them holding.</summary>
        void HoldWork(string pose)
        {
            void Hold(ref GameObject thing, string model, bool holds, Transform hand)
            {
                if (holds && !thing && hand && ModelSet.Current.Find(model)) thing = AddTool(model, hand);
                if (thing && thing.activeSelf != holds) thing.SetActive(holds);
            }
            Hold(ref _shovel, Shovel, pose == "work_shovel", _toolSpot);
            Hold(ref _meter, "test_meter", pose == "work_meter", _leftHand);
        }

        const float HangsBelow = 0.73f; // a cone's foot, from the hand that has it by the top
        float _turnsRight, _turnsLeft;

        /// <summary>The cone or the sign in each hand, or null.</summary>
        public Transform InRight { get; private set; }
        public Transform InLeft { get; private set; }

        /// <summary>What's hanging from each hand, and how it's turned from the way they're facing. It's whoever gave it to them who shows and hides it. (Issue 77)</summary>
        public void Carry((Transform what, float turn)? right, (Transform what, float turn)? left) =>
            (InRight, _turnsRight, InLeft, _turnsLeft) = (right?.what, right?.turn ?? 0, left?.what, left?.turn ?? 0);

        void HangCones()
        {
            void Hang(Transform thing, Transform hand, float turn)
            {
                if (thing && hand) thing.SetPositionAndRotation(hand.position + Vector3.down * HangsBelow * Size, transform.rotation * Quaternion.Euler(0, turn, 0));
            }
            Hang(InRight, _rightHand, _turnsRight);
            Hang(InLeft, _leftHand, _turnsLeft);
        }

        /// <summary>The shaft goes through both hands, with the right one lower down and the blade below that.</summary>
        void AimShovel()
        {
            if (!_shovel || !_shovel.activeSelf || AcrossHands.sqrMagnitude < 0.01f) return;
            var up = -AcrossHands.normalized;
            _shovel.transform.rotation = Quaternion.LookRotation(Vector3.Cross(transform.right, up), up);
        }

        void Advance(float time, float moved, bool atOnce)
        {
            _pose.Time += _pose.Stride > 0 ? moved / _pose.Stride * _pose.Length : time;
            _pose.Time = _pose.Loops ? Mathf.Repeat(_pose.Time, _pose.Length) : Mathf.Min(_pose.Time, _pose.Length);
            foreach (var pose in _poses.Values)
                pose.Weight = atOnce ? pose == _pose ? 1 : 0 : Mathf.MoveTowards(pose.Weight, pose == _pose ? 1 : 0, time / FadeTime);
        }

        // Emotes are laid over whatever else they're doing, from the waist up, so their legs carry on.
        string _emote;
        float _emoteFor;
        Transform[] _bones = System.Array.Empty<Transform>();
        bool[] _upper;
        (Vector3 at, Quaternion turn)[] _before;
        readonly Dictionary<string, GameObject> _fingers = new Dictionary<string, GameObject>();

        public bool IsEmoting => _emote != null || _dance != null;

        // A dance takes the whole body, for as long as they stand or walk. (Issue 81)
        public const float DancesFor = 10;
        string _dance;
        float _danceLeft;

        /// <summary>The way they walk while they're doing it, or null if it's an ordinary emote.</summary>
        static string DanceOf(string what) => what switch { "emote_air_walk" => "dance_air_walk", "emote_heel_tap" => "dance_heel_walk", _ => null };
        public static bool IsDance(string what) => DanceOf(what) != null;

        /// <summary>Does something off the wheel once: "emote_wave" and so on.</summary>
        public void Emote(string what)
        {
            (_emote, _emoteFor, _clapped) = (_poses.ContainsKey(what) ? what : null, 0, 0);
            _dance = Doing != "sit_bunk" && DanceOf(what) is { } dance && _poses.ContainsKey(dance) ? dance : null;
            _danceLeft = DancesFor;
        }

        /// <summary>A slow clap is this many, with the hands meeting this many seconds in.</summary>
        public const int Claps = 4;
        public static float ClapAt(int which) => 0.3f + which * 0.75f;
        int _clapped;

        void FindBones(GameObject body)
        {
            var bones = new HashSet<Transform>(body.GetComponentsInChildren<SkinnedMeshRenderer>().SelectMany(r => r.bones).Where(b => b));
            if (_toolSpot) bones.Add(_toolSpot);
            var spine = bones.FirstOrDefault(b => b.name == "Spine");
            _bones = bones.ToArray();
            _upper = _bones.Select(b => spine && b.IsChildOf(spine)).ToArray();
            _before = new (Vector3, Quaternion)[_bones.Length];
        }

        /// <summary>The hands are blocks, so a finger that matters is put on for as long as it's up.</summary>
        static string FingersIn(string emote, float t, float length) => emote switch
        {
            "emote_thumbs_up" when t > 0.15f && t < length - 0.15f => "hand_thumb",
            "emote_point" or "emote_shh" when t > 0.15f && t < length - 0.15f => "hand_fingers_1",
            "emote_countdown" => t < 0.2f || t >= 2.5f ? null : t < 1 ? "hand_fingers_3" : t < 2 ? "hand_fingers_2" : "hand_fingers_1",
            _ => null,
        };

        void ShowFingers(string which)
        {
            if (which != null && _toolSpot && !_fingers.ContainsKey(which) && ModelSet.Current.Find(which)) Skins.Dress(_fingers[which] = AddTool(which, _toolSpot), Skin);
            foreach (var each in _fingers)
                if (each.Value.activeSelf != (each.Key == which)) each.Value.SetActive(each.Key == which);
        }

        /// <summary>What they've turned their head to look at, out in the world, or null. (docs/plan-cops.md)</summary>
        public Vector3? LookingAt;

        float _headTurn;
        const float FarthestTurn = 80, TurnsHead = 160; // degrees, and degrees a second

        void TurnHead()
        {
            float to = 0;
            if (LookingAt is { } at && !_dead && !IsDiving)
            {
                var way = transform.InverseTransformPoint(at);
                to = Mathf.Clamp(Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, -FarthestTurn, FarthestTurn);
            }
            _headTurn = Mathf.MoveTowards(_headTurn, to, TurnsHead * Time.deltaTime);
            if (_head && Mathf.Abs(_headTurn) > 0.1f) _head.rotation = Quaternion.AngleAxis(_headTurn, transform.up) * _head.rotation;
        }

        /// <summary>After the rest of the pose has been worked out.</summary>
        void PlayEmote()
        {
            if (_emote == null) return;
            var pose = _poses[_emote];
            float t = _emoteFor += Time.deltaTime;
            if (_dead || _hung > 0 || t > pose.Length)
            {
                _emote = null;
                ShowFingers(null);
                return;
            }
            if (_emote == "emote_slow_clap" && _clapped < Claps && t >= ClapAt(_clapped))
            {
                _clapped++;
                if (_rightHand) Sounds.Play("clap", _rightHand.position);
            }
            ShowFingers(FingersIn(_emote, t, pose.Length));
            for (int i = 0; i < _bones.Length; i++) _before[i] = (_bones[i].localPosition, _bones[i].localRotation);
            int input = 0;
            foreach (var each in _poses.Values) _mixer.SetInputWeight(input++, each == pose ? 1 : 0);
            pose.Clip.SetTime(t);
            _graph.Evaluate();
            float much = Mathf.SmoothStep(0, 1, Mathf.Min(t, pose.Length - t) / FadeTime);
            bool all = _emote == TalkWheel.Cheer && _pose == _poses["idle"]; // a hop, if they aren't going anywhere
            for (int i = 0; i < _bones.Length; i++)
            {
                float k = all || _upper[i] ? much : 0;
                _bones[i].localPosition = Vector3.Lerp(_before[i].at, _bones[i].localPosition, k);
                _bones[i].localRotation = Quaternion.Slerp(_before[i].turn, _bones[i].localRotation, k);
            }
        }

        /// <summary>Hanging by the ankles, the arms go past their head, toward the floor. Asleep, they're down by their sides.</summary>
        void HangArms()
        {
            if (_dead || _hung <= 0 && !_asleep || !_leftHand || !_rightHand) return;
            if (_asleep)
            {
                if (_poses.ContainsKey("sleep")) return; // they've found somewhere to put them
                Reach(_rightHand, new Vector3(0.1f, -0.02f, 0.56f), 1, 1);
                Reach(_leftHand, new Vector3(-0.1f, -0.02f, 0.56f), -1, 1);
                return;
            }
            // From each shoulder: out to that side, up, and ahead, in meters.
            float sway = Mathf.Sin(Time.time * 3.1f) * 0.1f;
            Reach(_rightHand, new Vector3(0.14f, 0.6f, 0.08f + sway), 1, _hung);
            Reach(_leftHand, new Vector3(-0.14f, 0.6f, 0.08f - sway), -1, _hung);
        }

        /// <summary>Puts a hand somewhere, measured from its shoulder, by bending the arm. Much is how much of the way there it goes.</summary>
        void Reach(Transform hand, Vector3 from, int side, float much)
        {
            Transform fore = hand.parent, upper = fore ? fore.parent : null;
            if (!upper) return;
            Vector3 shoulder = upper.position, target = Vector3.Lerp(hand.position, shoulder + transform.rotation * from * Size, much);
            float a = Vector3.Distance(shoulder, fore.position), b = Vector3.Distance(fore.position, hand.position);
            if (a < 0.01f || b < 0.01f) return;
            var to = target - shoulder;
            float far = Mathf.Clamp(to.magnitude, Mathf.Abs(a - b) + 0.01f, a + b - 0.005f);
            var way = to.normalized;
            // The elbow goes down and a little out.
            var down = Vector3.Lerp((fore.position - shoulder).normalized, transform.rotation * new Vector3(side * 0.5f, -1, -0.2f), much);
            var bend = Vector3.ProjectOnPlane(down, way).normalized;
            float along = Mathf.Clamp((a * a + far * far - b * b) / (2 * a * far), -1, 1);
            var elbow = shoulder + (way * along + bend * Mathf.Sqrt(1 - along * along)) * a;
            upper.rotation = Quaternion.FromToRotation(fore.position - shoulder, elbow - shoulder) * upper.rotation;
            fore.rotation = Quaternion.FromToRotation(hand.position - fore.position, shoulder + way * far - fore.position) * fore.rotation;
        }

        Light _flashBulb;
        float _flashLeft;

        /// <summary>Their camera flash going off: a burst of light from where they're looking, and the shutter.</summary>
        public void Flash()
        {
            if (!_flashBulb)
            {
                _flashBulb = new GameObject("Camera flash").AddComponent<Light>();
                _flashBulb.transform.SetParent(transform, false);
                (_flashBulb.type, _flashBulb.spotAngle, _flashBulb.range, _flashBulb.shadows) = (LightType.Spot, 70, 18, LightShadows.None);
            }
            _flashBulb.transform.SetLocalPositionAndRotation(_light.transform.localPosition, _light.transform.localRotation);
            (_flashBulb.intensity, _flashBulb.enabled, _flashLeft) = (45, true, 0.08f);
            Sounds.Play("camera_shutter", transform.position + Vector3.up * 1.5f, 0.6f);
        }

        void Update()
        {
            if (!_flashBulb || !_flashBulb.enabled) return;
            _flashBulb.enabled = (_flashLeft -= Time.deltaTime) > 0;
        }

        void LateUpdate()
        {
            if (_pose == null) return;
            if (_dead)
            {
                // The recording stops at the moment of death, so the rest plays out by itself.
                Advance(Time.deltaTime, 0, false);
                if (_last.y < -1 && InHouse) transform.localPosition = Vector3.MoveTowards(transform.localPosition, new Vector3(_last.x, PitBottom, _last.z), 6 * Time.deltaTime);
                else if (_last.y < -1) transform.position = Vector3.MoveTowards(transform.position, new Vector3(_last.x, PitBottom, _last.z), 6 * Time.deltaTime);
            }
            if (_sitting) Advance(Time.deltaTime, 0, false);
            float total = 0;
            foreach (var pose in _poses.Values) total += pose.Weight;
            int input = 0;
            foreach (var pose in _poses.Values)
            {
                pose.Clip.SetTime(pose.Time);
                _mixer.SetInputWeight(input++, total > 0 ? pose.Weight / total : pose == _pose ? 1 : 0);
            }
            _graph.Evaluate();
            PlayEmote();
            if (_krampus && _spine && _poses.TryGetValue("carry_walk", out var bent)) _spine.rotation = Quaternion.AngleAxis(Hunch * bent.Weight, transform.right) * _spine.rotation; // or his horns go through the wall over the door
            HangArms();
            AimShovel();
            HangCones();
            HoldBall();
            HoldTrash();
            HoldArms();
            HoldPhone();
            TurnHead();
            // Held between both hands, tipped up toward them.
            if (_controller && _controller.activeSelf)
                _controller.transform.SetPositionAndRotation((_leftHand.position + _rightHand.position) / 2 + transform.forward * 0.04f, transform.rotation * Quaternion.Euler(-20, 180, 0));
            if (_torch && _light)
            {
                // It's in the hand, which turns with the arm, so it's pointed where the light goes after the pose has moved it.
                _torch.transform.rotation = _light.transform.rotation;
                _light.transform.position = _torch.transform.position + transform.forward * 0.45f;
            }
            else if (_headlamp && _light) _light.transform.position = _headlamp.position + _light.transform.forward * 0.17f;
        }
    }
}
