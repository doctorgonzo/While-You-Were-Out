using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Every trash can out on the street: one by each house, one by most shops, and one in each square. You can kick them over, stand them up,
    /// carry them off, and dump them on people. The server says what's become of any that's been touched. Offline, they're all yours. (Issue 59)
    /// </summary>
    public sealed class TrashCans : MonoBehaviour
    {
        sealed class One
        {
            public TrashCan Can = new TrashCan();
            public int Id, Holder;
            public Neighborhood.Lot Lot; // or null for one in a square
            public HouseLayout House; // whose the spot below is
            public Vector3 Spot; // where it belongs, on the street
            public float SpotYaw;
            public bool Exists, Asking;
            public float Asked = -10;

            public Transform Root, Whole, Dented, Lid, Heap;
            public Collider Solid;
            public Vector3 LidAt; // on the can
            public float Over, Out, Ground; // how far over it is, and how much has come out, from 0 to 1, and how high the ground is
            public RobberBody In;
        }

        const float Seen = 90, Heard = 45, Ground = -0.03f, FallsIn = 0.45f, SpillsIn = 0.35f, Hits = 0.35f; // the last is how long a kick takes to get there

        Neighborhood _street;
        readonly List<One> _all = new List<One>();
        One _mine;
        int _kept, _dumped = -1;

        /// <summary>Null when you're offline.</summary>
        public OnlineHouse Home { get; set; }

        /// <summary>You're carrying one.</summary>
        public bool IsMine => _mine != null;

        /// <summary>You've still got something to dump on somebody.</summary>
        public bool IsFull => _mine != null && _mine.Can.Full;

        public static TrashCans Open(Neighborhood street)
        {
            var cans = new GameObject("Trash cans").AddComponent<TrashCans>();
            cans.transform.SetParent(street.transform, false);
            cans._street = street;
            if (!HouseView.Model("trash_can")) return cans;
            for (int i = 0; i < street.Lots.Count; i++) cans._all.Add(new One { Id = i, Lot = street.Lots[i] });
            for (int square = 0; square < Road.SquaresFor(street.Lots.Count / 2); square++)
            {
                var (west, south, east, north) = Road.Middle(square);
                float x = (west + east) / 2, z = (north + south) / 2;
                // By the picnic, or on the way to the court.
                cans._all.Add(new One { Id = TrashCan.InSquare(square), Exists = true, Spot = square % 2 == 1 ? new Vector3(x + 2.5f, Ground, z + 1.6f) : new Vector3(x + 3, Ground, z - 1.6f) });
            }
            return cans;
        }

        /// <summary>Whether somebody's feet are close enough in front of these eyes, and closer than the last one. In the world.</summary>
        public static bool Reaches(Transform eyes, Vector3 feet, ref float reach)
        {
            var to = feet - eyes.position;
            float up = to.y;
            to.y = 0;
            if (up is > 0.5f or < -2.6f || to.magnitude > reach || Vector3.Angle(Vector3.ProjectOnPlane(eyes.forward, Vector3.up), to) > 35) return false;
            reach = to.magnitude;
            return true;
        }

        static System.Numerics.Vector2 OnMap(Vector3 p) => new System.Numerics.Vector2(p.x, p.z);
        static Vector3 Toward(float yaw) => Quaternion.Euler(0, yaw, 0) * Vector3.forward;

        // What the server says

        /// <summary>The ones near here that anybody's touched, and how many have been dumped on you.</summary>
        public void Hear(OnlineHouse.CanText[] cans, int dumped)
        {
            if (_dumped >= 0 && dumped > _dumped) GetDumpedOn();
            _dumped = dumped;
            cans ??= Array.Empty<OnlineHouse.CanText>();
            foreach (var said in cans)
            {
                var one = _all.Find(o => o.Id == said.can);
                if (one == null || one.Asking || said.n <= one.Can.N) continue;
                bool isNews = one.Can.N > 0 || said.did != TrashCan.Put;
                if (_mine == one)
                {
                    if (said.holder != 0)
                    {
                        (one.Can.N, one.Can.Full, one.Can.Kicks) = (said.n, said.full, said.kicks); // still in your hands, and they've put you right about it
                        continue;
                    }
                    _mine = null; // they've lost track of you
                }
                Let(one);
                one.Can = new TrashCan
                {
                    N = said.n, At = new System.Numerics.Vector2(said.x, said.z), Way = said.way, Down = said.down, Full = said.full, Kicks = said.kicks,
                    Spill = new System.Numerics.Vector2(said.spillX, said.spillZ), SpillWay = said.spillWay,
                };
                one.Holder = said.holder;
                FindGround(one);
                if (isNews) Happened(one, said.did, _street.Passersby ? _street.Passersby.BodyOf(said.by) : null);
            }
            var eyes = Camera.main;
            if (!eyes) return;
            foreach (var one in _all)
            {
                if (one.Can.N == 0 || one.Asking || Time.time - one.Asked < 3 || one == _mine || Vector3.Distance(InWorld(one), eyes.transform.position) > Seen * 0.6f) continue;
                if (!Array.Exists(cans, c => c.can == one.Id)) PutBack(one);
            }
        }

        /// <summary>Somebody's been by and tidied up.</summary>
        void PutBack(One one)
        {
            Let(one);
            (one.Can, one.Holder, one.House, one.Over, one.Out, one.Ground) = (new TrashCan(), 0, null, 0, 0, Ground);
        }

        static void Let(One one)
        {
            if (one.In && one.In.Trash == one.Root) one.In.Trash = null;
            one.In = null;
        }

        /// <summary>What it looks and sounds like when somebody else does it.</summary>
        void Happened(One one, string what, RobberBody by)
        {
            if (what == TrashCan.Kicked)
            {
                if (by) by.Act("kick_low", Hits);
                Clang(one);
            }
            else if (what == TrashCan.Dumped)
            {
                if (by)
                {
                    by.Trash = one.Root;
                    by.Act(RobberBody.Dumps, TrashCan.PoursAt);
                }
                Sound("trash_dump", InWorld(one) + Vector3.up * 1.5f);
            }
            else if (what is TrashCan.Put or TrashCan.Stood) Sound("trash_can_kick", InWorld(one), 0.35f);
        }

        void Clang(One one)
        {
            Sound("trash_can_kick", InWorld(one) + Vector3.up * 0.4f);
            if (one.Over < 0.5f) Sound("trash_can_fall", InWorld(one));
        }

        static void Sound(string name, Vector3 at, float volume = 1)
        {
            var ears = Camera.main;
            if (ears && Vector3.Distance(ears.transform.position, at) > Heard) return;
            Sounds.PlayVaried(Sounds.IsRecorded(name) ? name : "can_hit", at, volume);
        }

        void GetDumpedOn()
        {
            var eyes = Camera.main;
            if (!eyes) return;
            Sound("trash_dump", eyes.transform.position);
            Jolt.Shake(0.1f);
            Jolt.Flash(new Color(0.3f, 0.32f, 0.08f, 0.6f));
            Told?.Invoke("Somebody dumped their trash on you");
        }

        /// <summary>For something to say to you.</summary>
        public Action<string> Told { get; set; }

        // What you do

        Vector3 InWorld(One one) => transform.TransformPoint(OnStreet(one));
        static Vector3 OnStreet(One one) => one.Can.N == 0 ? one.Spot : new Vector3(one.Can.At.X, one.Ground, one.Can.At.Y);

        /// <summary>One nobody's touched yet is where it belongs until now.</summary>
        static void Begin(One one)
        {
            if (one.Can.N > 0) return;
            (one.Can.At, one.Can.Way, one.Ground) = (OnMap(one.Spot), one.SpotYaw, one.Spot.y);
        }

        One InFrontOf(Transform eyes)
        {
            float reach = 1.7f;
            One best = null;
            foreach (var one in _all)
            {
                if (!one.Root || !one.Root.gameObject.activeSelf || one.Holder != 0 || one.Asking || one == _mine) continue;
                var middle = one.Can.Down ? InWorld(one) + transform.rotation * Toward(one.Can.Way) * 0.7f : InWorld(one);
                var to = middle + Vector3.up * (one.Can.Down ? 0.25f : 0.6f) - eyes.position;
                if (Vector3.Angle(eyes.forward, to) < 30 && Reaches(eyes, middle, ref reach)) best = one;
            }
            return best;
        }

        /// <summary>Whether there's one here to do something with, and whether it's lying on its side.</summary>
        public (bool near, bool down) Offer(Transform eyes) => InFrontOf(eyes) is { } one ? (true, one.Can.Down) : (false, false);

        public async void Kick(Transform eyes, float yaw)
        {
            if (!(InFrontOf(eyes) is { } one)) return;
            Begin(one);
            float way = Mathf.Repeat(yaw - _street.Turn, 360);
            var at = one.Can.At;
            Clang(one);
            one.Can.Kick(way);
            Touched(one);
            await Ask(one, TrashCan.Kicked, at, way);
        }

        public async void Stand(Transform eyes)
        {
            if (!(InFrontOf(eyes) is { } one)) return;
            one.Can.Stand();
            Sound("trash_can_kick", InWorld(one), 0.35f);
            Touched(one);
            await Ask(one, TrashCan.Stood, one.Can.At, 0);
        }

        public async void Take(Transform eyes)
        {
            if (_mine != null || !(InFrontOf(eyes) is { } one)) return;
            Begin(one);
            one.Can.Take();
            Touched(one);
            (_mine, _kept) = (one, Time.frameCount);
            Sound("trash_can_kick", InWorld(one), 0.3f);
            if (!await Ask(one, TrashCan.Taken, one.Can.At, 0) && this && _mine == one) _mine = null;
        }

        /// <summary>Counts as something having happened to it, until the server's given it a number.</summary>
        static void Touched(One one) => one.Can.N = Mathf.Max(1, one.Can.N);

        /// <summary>Where it's drawn, for as long as you've got it. It's put down by itself once nobody says.</summary>
        public void Keep(Vector3 at, Quaternion turn, Vector3 feet)
        {
            if (_mine == null) return;
            _kept = Time.frameCount;
            _mine.Can.At = OnMap(transform.InverseTransformPoint(feet));
            if (_mine.Root) _mine.Root.SetPositionAndRotation(at, turn);
        }

        /// <summary>It's coming out. Over one of the neighbors, or the player with that key.</summary>
        public async void Dump(int person, int key, float yaw)
        {
            if (!IsFull) return;
            var one = _mine;
            float way = Mathf.Repeat(yaw - _street.Turn, 360);
            var on = person != 0 ? _street.Life.Soak(person) : _street.Passersby && _street.Passersby.BodyOf(key) is { } body ? transform.InverseTransformPoint(body.transform.position) : Vector3.zero;
            if (on == Vector3.zero) return; // they've gone
            one.Can.DumpOn(OnMap(on), way);
            Sound("trash_dump", transform.TransformPoint(on) + Vector3.up * 1.6f);
            await Ask(one, TrashCan.Dumped, one.Can.At, way, person, key);
        }

        /// <summary>In front of you if there's room, or next to you, or right where you are.</summary>
        public async void PutDown(Vector3 feet, float yaw)
        {
            if (_mine == null) return;
            var one = _mine;
            _mine = null;
            var at = feet;
            foreach (int turn in new[] { 0, 50, -50, 100, -100, 180 })
            {
                var way = Quaternion.Euler(0, yaw + turn, 0) * Vector3.forward;
                if (Physics.CheckCapsule(feet + way * 0.8f + Vector3.up * 0.4f, feet + way * 0.8f + Vector3.up * 0.8f, 0.27f, Layers.SightMask | 1 << Layers.Glass, QueryTriggerInteraction.Ignore) ||
                    Physics.Raycast(feet + Vector3.up * 0.6f, way, 0.8f, Layers.SightMask | 1 << Layers.Glass, QueryTriggerInteraction.Ignore)) continue;
                at = feet + way * 0.8f;
                break;
            }
            float facing = Mathf.Repeat(yaw - _street.Turn, 360);
            one.Can.PutAt(OnMap(transform.InverseTransformPoint(at)), facing);
            FindGround(one);
            Sound("trash_can_kick", at, 0.35f);
            await Ask(one, TrashCan.Put, one.Can.At, facing);
        }

        void FindGround(One one)
        {
            var above = transform.TransformPoint(new Vector3(one.Can.At.X, 1.2f, one.Can.At.Y));
            bool had = one.Solid && one.Solid.enabled;
            if (had) one.Solid.enabled = false;
            one.Ground = Physics.Raycast(above, Vector3.down, out var hit, 2, Layers.SightMask, QueryTriggerInteraction.Ignore) ? transform.InverseTransformPoint(hit.point).y : Ground;
            if (had) one.Solid.enabled = true;
        }

        async Task<bool> Ask(One one, string what, System.Numerics.Vector2 at, float way, int person = 0, int key = 0)
        {
            if (Home == null) return true;
            while (one.Asking) // about the last thing you did to it
            {
                await Task.Yield();
                if (!this) return false;
            }
            one.Asking = true;
            try
            {
                one.Can.N = await Home.UseCan(one.Id, what, at, way, person, key);
                return true;
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                one.Can.N = 1; // whatever they say next is how it is
                return false;
            }
            finally
            {
                (one.Asking, one.Asked) = (false, Time.time);
            }
        }

        // How they look

        /// <summary>Where a lot's belongs, which changes along with the house.</summary>
        static void FindSpot(One one)
        {
            if (one.Lot == null || one.House == one.Lot.House) return;
            one.House = one.Lot.House;
            var (at, yaw) = (new Vector3(-0.8f, Ground, 1.5f), 90f);
            one.Exists = true;
            if (one.House.Business is { } shop)
            {
                one.Exists = false;
                foreach (var (model, spot, turn) in shop.Outside)
                    if (model == "trash_can") (one.Exists, at, yaw) = (true, spot.ToUnity() + Vector3.up * Ground, turn);
            }
            (one.Spot, one.SpotYaw) = (one.Lot.ToStreet(at), one.Lot.Yaw + yaw);
        }

        void Make(One one)
        {
            one.Root = new GameObject("Trash can").transform;
            one.Root.SetParent(transform, false);
            one.Whole = HouseView.AddModel(HouseView.Model("trash_can"), one.Root, Vector3.zero, Color.gray).transform;
            if (HouseView.Model("trash_can_dented")) one.Dented = HouseView.AddModel(HouseView.Model("trash_can_dented"), one.Root, Vector3.zero, Color.gray).transform;
            var solid = Look.Box("Solid", one.Root, Vector3.up * 0.45f, new Vector3(0.55f, 0.9f, 0.55f), Color.gray);
            solid.GetComponent<Renderer>().enabled = false;
            one.Solid = solid.GetComponent<Collider>();
            foreach (var part in one.Whole.GetComponentsInChildren<Renderer>())
            {
                if (!part.name.EndsWith("_lid")) continue;
                // It turns about its own middle, wherever Andy's put its pivot.
                one.Lid = new GameObject("Trash can lid").transform;
                one.Lid.SetParent(transform, false);
                one.Lid.SetPositionAndRotation(part.bounds.center, one.Root.rotation);
                one.LidAt = one.Root.InverseTransformPoint(part.bounds.center);
                part.transform.SetParent(one.Lid, true);
                break;
            }
            if (!HouseView.Model("trash_spill")) return;
            one.Heap = new GameObject("Spilled trash").transform;
            one.Heap.SetParent(transform, false);
            HouseView.AddModel(HouseView.Model("trash_spill"), one.Heap, Vector3.zero, Color.gray);
        }

        static void Switch(Transform what, bool on)
        {
            if (what && what.gameObject.activeSelf != on) what.gameObject.SetActive(on);
        }

        void LateUpdate()
        {
            if (_mine != null && Time.frameCount - _kept > 3) // they've got in a van, or gone in somewhere, or got a camera out
                PutDown(transform.TransformPoint(new Vector3(_mine.Can.At.X, Ground, _mine.Can.At.Y)), 0);
            var eyes = Camera.main;
            if (!eyes) return;
            foreach (var one in _all)
            {
                FindSpot(one);
                bool up = one.Lot == null || one.Lot.View && one.Lot.View.gameObject.activeInHierarchy || one.Can.N > 0;
                bool seen = one == _mine || one.Exists && up && Vector3.Distance(InWorld(one), eyes.transform.position) < Seen;
                if (seen && !one.Root) Make(one);
                var hands = one != _mine && one.Holder != 0 && _street.Passersby ? _street.Passersby.BodyOf(one.Holder) : null;
                if (one.In != hands || one.In && one.In.Trash != one.Root)
                {
                    Let(one);
                    one.In = hands;
                    if (hands) hands.Trash = one.Root; // and it's put there once they've been posed
                }
                if (!one.Root) continue;
                bool held = one == _mine || one.Holder != 0;
                Switch(one.Root, seen && (one == _mine || one.Holder == 0 || hands));
                if (!seen)
                {
                    Switch(one.Lid, false);
                    Switch(one.Heap, false);
                    continue;
                }
                if (one.Solid.enabled == held) one.Solid.enabled = !held;
                Switch(one.Whole, !one.Can.IsDented || !one.Dented);
                Switch(one.Dented, one.Can.IsDented);

                float dt = Time.deltaTime;
                one.Over = Mathf.MoveTowards(one.Over, one.Can.Down ? 1 : 0, dt / FallsIn);
                one.Out = one.Can.Full ? 0 : Mathf.MoveTowards(one.Out, 1, dt / SpillsIn);
                if (!held)
                {
                    // Over its bottom edge, faster and faster, and it lands with a bit of a bounce.
                    var way = Toward(one.Can.Way);
                    float over = one.Can.Down ? one.Over < 0.8f ? Mathf.Pow(one.Over / 0.8f, 2) : 1 - 0.08f * Mathf.Sin((one.Over - 0.8f) / 0.2f * Mathf.PI) : one.Over;
                    var turn = Quaternion.AngleAxis(90 * over, Vector3.Cross(Vector3.up, way));
                    var edge = OnStreet(one) + way * TrashCan.Wide;
                    one.Root.localPosition = edge + turn * (-way * TrashCan.Wide);
                    one.Root.localRotation = turn * Quaternion.Euler(0, one.Can.N == 0 ? one.SpotYaw : one.Can.Way, 0);
                }
                Spill(one, held);
            }
        }

        void Spill(One one, bool held)
        {
            Switch(one.Heap, !one.Can.Full);
            var heap = new Vector3(one.Can.Spill.X, one.Ground, one.Can.Spill.Y);
            var to = Quaternion.Euler(0, one.Can.SpillWay, 0);
            if (one.Heap && !one.Can.Full)
            {
                one.Heap.localPosition = heap;
                one.Heap.localRotation = to;
                one.Heap.localScale = Vector3.one * Mathf.Max(0.05f, Mathf.SmoothStep(0, 1, one.Out));
            }
            if (!one.Lid) return;
            Switch(one.Lid, one.Root.gameObject.activeSelf || !one.Can.Full);
            Vector3 on = one.Root.TransformPoint(one.LidAt), off = transform.TransformPoint(heap + to * new Vector3(0.75f, 0.03f, 0.3f));
            if (one.Can.Full || one.Out <= 0)
            {
                one.Lid.SetPositionAndRotation(on, one.Root.rotation);
                return;
            }
            var from = transform.TransformPoint(heap + to * new Vector3(0, 0.9f, -0.6f)); // about where the top was
            one.Lid.position = Vector3.Lerp(from, off, one.Out) + Vector3.up * 0.9f * one.Out * (1 - one.Out);
            one.Lid.rotation = transform.rotation * to * Quaternion.Euler((1 - one.Out) * 300, one.Out * 200, 0);
        }
    }

    /// <summary>Kicking, carrying, and dumping trash cans, and having one dumped on you. (Issue 59)</summary>
    public sealed partial class RobberBody
    {
        public const string Dumps = "dump_trash";

        // How high the can is, how far out in front, and how far it's tipped, 30 times a second. The numbers are Andy's, from can_path.json.
        static readonly (float up, float ahead, float tip)[] CanPath = { (0.7f, 0.36f, 0f), (0.705f, 0.36f, 0f), (0.718f, 0.36f, 0f), (0.735f, 0.36f, 0f), (0.752f, 0.36f, 0f), (0.765f, 0.36f, 0f), (0.77f, 0.36f, 0f), (0.792f, 0.36f, 1f), (0.852f, 0.36f, 3.8f), (0.935f, 0.359f, 7.6f), (1.031f, 0.359f, 12f), (1.127f, 0.359f, 16.4f), (1.21f, 0.359f, 20.2f), (1.269f, 0.358f, 23f), (1.292f, 0.358f, 24f), (1.331f, 0.349f, 29f), (1.449f, 0.323f, 44f), (1.645f, 0.279f, 69f), (1.921f, 0.217f, 104f), (1.929f, 0.223f, 105.6f), (1.946f, 0.234f, 109f), (1.964f, 0.246f, 112.4f), (1.972f, 0.252f, 114f), (1.964f, 0.246f, 112.4f), (1.946f, 0.234f, 109f), (1.929f, 0.223f, 105.6f), (1.921f, 0.217f, 104f), (1.929f, 0.223f, 105.6f), (1.946f, 0.234f, 109f), (1.964f, 0.246f, 112.4f), (1.972f, 0.252f, 114f), (1.964f, 0.246f, 112.4f), (1.946f, 0.234f, 109f), (1.929f, 0.223f, 105.6f), (1.921f, 0.217f, 104f), (1.946f, 0.234f, 109f), (1.972f, 0.252f, 114f), (1.883f, 0.26f, 105.6f), (1.66f, 0.28f, 84.4f), (1.371f, 0.306f, 57f), (1.081f, 0.332f, 29.6f), (0.859f, 0.352f, 8.4f), (0.77f, 0.36f, 0f), (0.765f, 0.36f, 0f), (0.752f, 0.36f, 0f), (0.735f, 0.36f, 0f), (0.718f, 0.36f, 0f), (0.705f, 0.36f, 0f), (0.7f, 0.36f, 0f) };

        /// <summary>Where the can is in somebody's hands this many seconds into emptying it, from their feet.</summary>
        public static (Vector3 at, Quaternion turn) CanAt(float time)
        {
            float frame = Mathf.Clamp(time * 30, 0, CanPath.Length - 1);
            int from = Mathf.Min(Mathf.FloorToInt(frame), CanPath.Length - 2);
            var (a, b, t) = (CanPath[from], CanPath[from + 1], frame - from);
            return (new Vector3(0, Mathf.Lerp(a.up, b.up, t), Mathf.Lerp(a.ahead, b.ahead, t)), Quaternion.Euler(Mathf.Lerp(a.tip, b.tip, t), 0, 0));
        }

        public static float DumpLasts => (CanPath.Length - 1) / 30f;

        string _act;
        float _actFrom;
        GameObject _peel;

        /// <summary>The can they're carrying, or null. It goes wherever their hands put it.</summary>
        public Transform Trash { get; set; }

        /// <summary>Does something once with their whole body, from this many seconds in.</summary>
        public void Act(string what, float from = 0)
        {
            if (_dead || _downFor > 0 || !_poses.TryGetValue(what, out var pose)) return;
            (_act, _actFrom, _emote, pose.Time) = (what, from, null, from);
        }

        void MindTheAct(bool stops)
        {
            if (_act != null && (stops || _poses[_act].Time >= _poses[_act].Length - 0.01f)) _act = null;
        }

        void HoldTrash()
        {
            if (!Trash) return;
            var (at, turn) = CanAt(_act == Dumps && _pose == _poses[Dumps] ? _pose.Time : 0);
            Trash.SetPositionAndRotation(transform.TransformPoint(at * Size), transform.rotation * turn);
        }

        /// <summary>They've just had a whole trash can emptied over them, and they've got something to say about it.</summary>
        public void ShakeOff()
        {
            Act("trash_shake_off");
            string says = Skin.StartsWith("female") ? "yell_trash_woman" : "yell_trash_man";
            Sounds.Play(Sounds.IsRecorded(says) ? says : "neighbor_shout", transform.position + Vector3.up * 1.6f);
        }

        /// <summary>With a banana peel on their head.</summary>
        public bool IsDirty
        {
            set
            {
                if (value && !_peel && ModelSet.Current.Find("banana_peel_worn"))
                    foreach (var bone in GetComponentsInChildren<Transform>())
                        if (bone.name == "Head")
                        {
                            _peel = AddTool("banana_peel_worn", bone);
                            break;
                        }
                if (_peel && _peel.activeSelf != value) _peel.SetActive(value);
            }
        }
    }

    /// <summary>You, with a trash can. (Issue 59)</summary>
    public sealed partial class StreetPlayer
    {
        const float DumpsWithin = 2.1f;
        float _dumping = -1; // how many seconds into emptying it, or less than nothing
        int _dumpsOn, _dumpsOnKey;
        bool _poured;

        /// <summary>True if the keys are for a trash can just now, and nothing else.</summary>
        bool UseCans(RobberInput input, Vector3 here, bool pressed, float dt)
        {
            var cans = _street.Cans;
            cans.Told ??= Tell;
            if (_canOut || _motor.Flies || SelfView.IsUp || IsDown) return false; // which puts it down
            var eyes = Eyes.transform;
            if (!cans.IsMine)
            {
                _dumping = -1;
                var (near, down) = cans.Offer(eyes);
                if (!near) return false;
                Prompt = down ? "Kick it" : "Kick it over";
                bool other = OtherPrompt == null;
                if (other) OtherPrompt = down ? "Stand it up" : "Pick it up";
                if (input.Use)
                {
                    cans.Kick(eyes, _yaw);
                    Jolt.Shake(0.04f);
                }
                else if (other && pressed && down) cans.Stand(eyes);
                else if (other && pressed) cans.Take(eyes);
                return true;
            }

            if (_dumping >= 0)
            {
                _dumping += dt;
                if (!_poured && _dumping >= TrashCan.PoursAt)
                {
                    _poured = true;
                    cans.Dump(_dumpsOn, _dumpsOnKey, _yaw);
                }
                if (_dumping >= RobberBody.DumpLasts) _dumping = -1;
            }
            // Lower than it really is, so you can see where you're going.
            var (at, turn) = RobberBody.CanAt(Mathf.Max(0, _dumping));
            var facing = Quaternion.Euler(0, _yaw, 0);
            cans.Keep(here + facing * (at + new Vector3(0, -0.2f, 0.28f)), facing * turn, here);
            if (_dumping >= 0) return true;
            if (!cans.IsFull && _street.Passersby && _street.Passersby.Heat == 3)
            {
                cans.PutDown(here, _yaw); // nobody runs from the police with an empty trash can
                return true;
            }

            if (cans.IsFull)
            {
                int key = _street.Passersby ? _street.Passersby.InReachOf(eyes, DumpsWithin) : 0, person = key != 0 ? 0 : _street.Life.InReachOf(eyes, DumpsWithin);
                if (key != 0 || person != 0)
                {
                    Prompt = "Dump it on them";
                    if (input.Use)
                    {
                        (_dumping, _poured, _dumpsOn, _dumpsOnKey) = (0, false, person, key);
                        return true;
                    }
                }
            }
            OtherPrompt = "Put it down";
            if (pressed) cans.PutDown(here, _yaw);
            return true;
        }
    }
}
