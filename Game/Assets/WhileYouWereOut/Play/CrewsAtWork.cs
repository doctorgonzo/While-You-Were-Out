using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The utility companies' people on the street. Everything they do follows from how long they've been there, so whoever
    /// looks at them, and whenever they started looking, sees the same thing.
    /// </summary>
    public sealed class CrewsAtWork : MonoBehaviour
    {
        const float Ground = -0.03f, Speed = 9, Braking = 3, Walking = 1.4f, PackingUp = 16; // meters and seconds
        const float PoleZ = Neighborhood.RoadHalf + HouseView.SidewalkWidth - 0.25f;

        /// <summary>For trying one out: this crew, whatever the time.</summary>
        public CrewVisit? Fixed { get; set; }

        Neighborhood _street;
        readonly List<Job> _jobs = new List<Job>();

        public static CrewsAtWork Open(Neighborhood street)
        {
            var crews = new GameObject("Crews").AddComponent<CrewsAtWork>();
            crews.transform.SetParent(street.transform, false);
            crews._street = street;
            return crews;
        }

        /// <summary>True if a parked truck is here.</summary>
        public bool IsInTheWay(Vector3 p) => _jobs.Any(j =>
        {
            if (!j.Solid.enabled) return false;
            var off = j.Root.InverseTransformPoint(p) - j.Truck.localPosition;
            return Mathf.Abs(off.x) < j.Half + 0.1f && Mathf.Abs(off.z) < j.Side + 0.1f;
        });

        /// <summary>Moves everyone on to where they are at this time. You're whoever is out on the street, or null.</summary>
        public void Run(DateTime town, StreetPlayer you, float dt)
        {
            var now = Fixed is { } one ? new List<CrewVisit> { one } : Crews.At(town, Mathf.Max(1, _street.Lots.Count / 8)).ToList();
            foreach (var gone in _jobs.Where(j => !now.Any(v => v.Id == j.Id)).ToList())
            {
                Destroy(gone.Root.gameObject);
                _jobs.Remove(gone);
            }
            foreach (var visit in now)
            {
                var job = _jobs.Find(j => j.Id == visit.Id);
                if (job == null)
                {
                    job = Arrive(visit);
                    if (job == null) continue; // somebody else is parked there
                    _jobs.Add(job);
                }
                Show(job, visit.Into, you, dt);
            }
        }

        /// <summary>Somewhere a worker stops for a while, and what they do there.</summary>
        readonly struct Stop
        {
            public readonly Vector3 At;
            public readonly float Yaw, Seconds;
            public readonly RobberFlags Flags;
            public readonly string Doing;
            public readonly bool Carries; // something, on the way there

            public Stop(Vector3 at, Vector3 facing, float seconds, RobberFlags flags = 0, string doing = null, bool carries = false)
            {
                (At, Seconds, Flags, Doing, Carries) = (at, seconds, flags, doing, carries);
                var look = facing - at;
                Yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg;
            }
        }

        sealed class Worker
        {
            public RobberBody Body;
            public GameObject Bag;
            public Stop[] Round;
            public float Starts; // seconds after they've parked
            public readonly Sidestep Aside = new Sidestep();
        }

        /// <summary>A cone or a sign, and how it's been knocked about.</summary>
        sealed class Cone
        {
            public Transform Body;
            public Quaternion Stood;
            public Toppled Fall;
            public float Wide, High, Ground; // from its middle out, and from the street
        }

        /// <summary>Everything about one is measured from where it stopped, as if the street went on straight from there. Only driving has to know that it doesn't.</summary>
        sealed class Job
        {
            public float Along; // the street, to where the rest is measured from
            public int Id, Spot;
            public Transform Root, Truck, Turntable, Arm, Bucket;
            public GameObject Gear;
            public readonly List<Cone> Cones = new List<Cone>();
            public Collider Solid;
            public AudioSource Engine;
            public readonly List<Worker> Workers = new List<Worker>();
            public Vector3 Parked, Ahead, Curb, Door;
            public float Half, Side, Comes, Goes, Arrives, Leaves; // the last two are when it stops, and when it sets off again
        }

        // In the gaps between houses, so that they never take the spot where somebody has to pull up.
        List<int> SpotsFor(string company)
        {
            int along = _street.Lots.Count / 2;
            bool IsCar(int spot) => spot == 2 || spot == (along - 1) * 2 + 1;
            var spots = Enumerable.Range(0, along * 2).Where(s => !IsCar(s));
            return (company switch
            {
                Crews.Electric => spots.Where(s => s % 2 == 0), // the poles are on the outside
                Crews.Telephone => spots.Where(s => s % 2 == 0 || s == 1), // or the phone booth's broken again
                Crews.Sewer => spots.Where(s => s % 2 == 0 && s / 2 % 2 == 1), // just behind a manhole
                _ => spots,
            }).ToList();
        }

        Job Arrive(CrewVisit visit)
        {
            var (model, half, side, high) = visit.Company switch
            {
                Crews.Electric => ("bucket_truck", 3.85f, 1.2f, 2.5f),
                Crews.Telephone => ("telecom_van", 2.75f, 1.05f, 2.5f),
                Crews.Sewer => ("sewer_truck", 4, 1.25f, 2.8f),
                Crews.Gas => ("gas_truck", 2.75f, 1.05f, 1.9f),
                Crews.Water => ("water_truck", 2.8f, 1.05f, 2.3f),
                Crews.Sanitation => ("garbage_truck", 4, 1.4f, 3f),
                Crews.Oil => ("oil_truck", 3.5f, 1.2f, 2.6f),
                _ => ("cable_van", 2.75f, 1.05f, 2.5f),
            };
            var spots = SpotsFor(visit.Company);
            if (spots.Count == 0 || !HouseView.Model(model)) return null;
            int spot = spots[visit.Id % spots.Count];
            if (_jobs.Any(j => j.Spot == spot)) return null;

            // People drive on the right.
            bool north = spot % 2 == 0, booth = visit.Company == Crews.Telephone && !north;
            var job = new Job { Id = visit.Id, Spot = spot, Half = half, Side = side, Ahead = north ? Vector3.left : Vector3.right, Curb = north ? Vector3.forward : Vector3.back };
            var gap = new Vector3(0, Ground, 0);
            job.Along = booth ? Neighborhood.PayphoneAt : Road.PlotStart(spot / 2);
            job.Parked = gap + job.Curb * (Neighborhood.RoadHalf - side - 0.12f) + job.Ahead * (visit.Company == Crews.Electric ? 1.6f : visit.Company == Crews.Sewer ? -0.6f : 0);
            job.Door = job.Parked + job.Ahead * (half - 1) + job.Curb * (side + 0.35f);
            float stops = job.Along + job.Parked.x, end = _street.End + Road.OutOfSight, westEnd = Road.WestEnd - Road.OutOfSight;
            job.Comes = Mathf.Abs((north ? end : westEnd) - stops);
            job.Goes = Mathf.Abs((north ? westEnd : end) - stops);
            job.Arrives = Takes(job.Comes);
            job.Leaves = visit.Lasts - Takes(job.Goes);

            job.Root = new GameObject("Crew from " + visit.Company).transform;
            job.Root.SetParent(transform, false);
            job.Root.SetLocalPositionAndRotation(Neighborhood.OnStreet(job.Along, 0, 0), Quaternion.Euler(0, Road.YawAt(job.Along) - 90, 0));
            job.Truck = new GameObject("Truck").transform;
            job.Truck.SetParent(job.Root, false);
            var copy = HouseView.AddModel(HouseView.Model(model), job.Truck, Vector3.zero, Color.white);
            var solid = Look.Box("Solid", job.Truck, new Vector3(0, high / 2, 0), new Vector3(side * 2, high, half * 2), Color.gray);
            solid.GetComponent<Renderer>().enabled = false;
            job.Solid = solid.GetComponent<Collider>();
            job.Solid.enabled = false;
            job.Engine = Sounds.Loop("van_idle", job.Truck, new Vector3(0, 1, half - 1));
            (job.Engine.minDistance, job.Engine.maxDistance) = (3, 30);
            job.Engine.pitch = visit.Company == Crews.Electric || visit.Company == Crews.Sewer ? 0.75f : 1;
            job.Engine.Play();
            if (FlashingLights.Add(job.Truck, model) is { } lights) lights.On = true;
            if (copy.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "bucket_truck_boom") is { } boom) TakeApart(job, boom);

            PutOut(job, visit.Company, gap);
            var luck = new System.Random(visit.Id);
            bool swapped = luck.Next(2) == 0;
            for (int i = 0; i < 2; i++)
            {
                var body = new GameObject("Worker").AddComponent<RobberBody>();
                body.transform.SetParent(job.Root, false);
                body.Build($"{(luck.Next(2) == 0 ? "male" : "female")}_{visit.Company}_worker{(i == 0 == swapped ? "" : "_2")}");
                body.EmptyHanded = true;
                var bag = Look.Box("Garbage bag", body.transform, new Vector3(0, 1.02f, 0.4f), new Vector3(0.42f, 0.46f, 0.34f), new Color(0.06f, 0.06f, 0.07f), Layers.Robber, collides: false);
                bag.SetActive(false);
                job.Workers.Add(new Worker { Body = body, Bag = bag, Starts = 1.5f + i * 2.2f, Round = RoundOf(job, visit.Company, i, gap, booth) });
            }
            return job;
        }

        static Stop[] RoundOf(Job job, string company, int who, Vector3 gap, bool booth)
        {
            // Forward is the way the truck's pointing, and out is how far past its middle, on the curb's side.
            Vector3 On(float forward, float z) => new Vector3(gap.x, Ground, 0) + job.Ahead * forward + job.Curb * z;
            const RobberFlags kneel = RobberFlags.Crouched;
            const string meter = "fly_drone"; // holding something with a needle on it
            var pole = On(0, PoleZ);
            var back = new Stop(job.Parked - job.Ahead * (job.Half + 0.7f) + job.Curb * 0.3f, job.Parked, 9);
            switch (company)
            {
                case Crews.Electric when who == 0: return new[] { new Stop(Board(job), Board(job) + job.Ahead, 1000) }; // goes up, below
                case Crews.Electric: return new[] { new Stop(On(-1.9f, 4.6f), pole, 34), new Stop(On(1.3f, 4.5f), pole, 22, doing: meter) };
                case Crews.Telephone when booth && who == 0: return new[] { new Stop(On(0, 5.45f), On(0, 7), 38, kneel), back };
                case Crews.Telephone when booth: return new[] { new Stop(On(1.25f, 5.2f), On(0, 6.2f), 30, doing: meter), new Stop(On(-1.3f, 5), On(0, 6.2f), 14) };
                case Crews.Telephone when who == 0: return new[] { new Stop(On(-0.7f, 5), pole, 36, kneel), back };
                case Crews.Telephone: return new[] { new Stop(On(0.75f, 4.7f), pole, 40, doing: meter), new Stop(On(3.4f, 4.8f), pole, 10) };
                case Crews.Sewer when who == 0: return new[] { new Stop(On(Manhole, 1.9f + 0.95f), On(Manhole, 1.9f), 45, kneel), new Stop(On(Manhole + 1, 2.6f), On(Manhole, 1.9f), 12) };
                case Crews.Sewer: return new[] { new Stop(On(Manhole + 1.05f, 1.4f), On(Manhole, 1.9f), 30), new Stop(On(Manhole - 0.9f, 2.7f), On(Manhole, 1.9f), 25, doing: meter) };
                case Crews.Gas when who == 0: return Enumerable.Range(-2, 5).Select(i => new Stop(On(i * 1.8f, 4.9f), On(i * 1.8f, 9), 7, doing: meter)).ToArray(); // sniffing for a leak
                case Crews.Gas: return new[] { new Stop(On(-3.6f, 5.1f), On(-3.6f, 9), 40, kneel), back };
                case Crews.Cable when who == 0: return new[] { new Stop(On(-0.8f, 5.3f), On(-0.8f, 9), 42, kneel), new Stop(On(2, 5), On(2, 9), 10) };
                case Crews.Water when who == 0: return new[] { new Stop(On(0.9f, 5), On(0.9f, 9), 40, kneel), new Stop(On(-2, 4.8f), On(-2, 9), 10, doing: meter) };
                case Crews.Water: return new[] { new Stop(On(-0.3f, 4.9f), On(0.9f, 5.2f), 24), back };
                case Crews.Sanitation:
                    // Back and forth between the cans and the back of the truck.
                    float near = who == 0 ? 0 : 1.1f;
                    var rear = job.Parked - job.Ahead * (job.Half + 0.8f) + job.Curb * (who == 0 ? 0.5f : -0.5f);
                    var cans = gap + job.Curb * 4.75f - job.Ahead * (job.Half + 1.6f + near);
                    return new[] { new Stop(cans, cans + job.Curb, 2.5f), new Stop(rear, rear + job.Ahead, 2, carries: true) };
                case Crews.Oil when who == 0: return new[] { new Stop(On(-1.2f, 5.1f), On(-1.2f, 9), 38, kneel), new Stop(On(0.6f, 5), On(0.6f, 9), 12, doing: meter) };
                case Crews.Oil: return new[] { new Stop(back.At, job.Parked, 26, doing: meter), new Stop(On(-2.1f, 4.9f), On(-1.2f, 5.1f), 15) };
                default: return new[] { back, new Stop(On(-2.6f, 4.9f), On(-0.8f, 5.3f), 25, doing: meter) };
            }
        }

        const float Manhole = Neighborhood.Plot / 4; // in front of the gap

        /// <summary>Cones, and a sign for whoever's coming up behind them.</summary>
        static void PutOut(Job job, string company, Vector3 gap)
        {
            job.Gear = new GameObject("Cones");
            job.Gear.transform.SetParent(job.Root, false);
            void Put(string model, Vector3 at, float yaw = 0)
            {
                if (!HouseView.Model(model)) return;
                var thing = new GameObject(model).transform;
                thing.SetParent(job.Gear.transform, false);
                thing.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
                HouseView.AddModel(HouseView.Model(model), thing, Vector3.zero, Color.gray);
                if (model == "trash_can") return;
                var parts = thing.GetComponentsInChildren<Renderer>();
                if (parts.Length == 0) return;
                var size = parts[0].bounds;
                foreach (var part in parts) size.Encapsulate(part.bounds);
                var street = job.Root.localPosition + job.Root.localRotation * at;
                job.Cones.Add(new Cone
                {
                    Body = thing, Stood = thing.localRotation, Fall = new Toppled(new System.Numerics.Vector2(street.x, street.z)),
                    Wide = Mathf.Min(size.extents.x, size.extents.z), High = size.size.y, Ground = at.y,
                });
            }
            Vector3 By(float forward, float curb) => job.Parked + job.Ahead * forward + job.Curb * curb;
            if (company == Crews.Sanitation)
            {
                for (int i = 0; i < 3; i++) Put("trash_can", gap + job.Curb * 5.3f - job.Ahead * (job.Half + 1.4f + i * 0.75f));
                return; // they don't stay long enough for cones
            }
            Put("traffic_cone", By(-job.Half - 1, -job.Side));
            Put("traffic_cone", By(-job.Half - 2, 0));
            Put("utility_work_sign", By(-job.Half - 3.4f, 0.3f), Mathf.Atan2(-job.Ahead.x, 0) * Mathf.Rad2Deg);
            if (company == Crews.Sewer)
                foreach (var (x, z) in new[] { (-1.2f, 0.6f), (1.6f, 0.6f), (1.6f, 3.1f) }) Put("traffic_cone", new Vector3(gap.x, Ground, 0) + job.Ahead * (Manhole + x) + job.Curb * z);
            else Put("traffic_cone", By(job.Half + 1, -job.Side));
        }

        static float Takes(float far) => (far - Speed * Braking / 2) / Speed + Braking;

        /// <summary>How far from its spot, this long before stopping there. It's the same leaving.</summary>
        static float FarOff(float seconds) => seconds < Braking ? Speed * seconds * seconds / (2 * Braking) : Speed * (seconds - Braking / 2);

        void Show(Job job, float into, StreetPlayer you, float dt)
        {
            bool coming = into < job.Arrives, going = into > job.Leaves;
            float away = coming ? -FarOff(job.Arrives - into) : going ? FarOff(into - job.Leaves) : 0;
            // Down the middle, past whatever's parked, and in to the curb at the end.
            Vector3 Along(float forward)
            {
                var at = job.Parked + job.Ahead * forward;
                at.z = Mathf.Lerp(job.Parked.z, job.Curb.z * 0.6f, Mathf.SmoothStep(0, 1, Mathf.Abs(forward) / 14));
                var bent = Neighborhood.OnStreet(job.Along + at.x, at.y, at.z) - job.Root.localPosition;
                return Quaternion.Inverse(job.Root.localRotation) * bent;
            }
            job.Truck.SetLocalPositionAndRotation(Along(away), Quaternion.LookRotation(Along(away + 0.5f) - Along(away - 0.5f)));
            job.Engine.volume = Mathf.MoveTowards(job.Engine.volume, (coming || going ? 1.4f : 0.5f) * Sounds.Level("van_idle"), dt);

            float parked = into - job.Arrives, left = job.Leaves - into;
            job.Solid.enabled = parked > 0 && left > 0 && you && (job.Solid.enabled || !Touches(job, you));
            if (job.Gear.activeSelf != (parked > 7 && left > 9)) job.Gear.SetActive(!job.Gear.activeSelf);
            if (job.Gear.activeSelf) foreach (var cone in job.Cones) Show(job, cone, dt);
            if (job.Arm) Raise(job, parked, left);
            foreach (var worker in job.Workers) Show(job, worker, parked, left, dt);
        }

        /// <summary>Standing, or tipped over onto its side and skidding away from whoever hit it. It never stops a van.</summary>
        void Show(Job job, Cone cone, float dt)
        {
            if (_street.Traffic.Topple(cone.Fall, cone.Wide, dt)) Sounds.Play("cans_swing", cone.Body.position);
            if (!cone.Fall.IsHit) return;
            var back = Quaternion.Inverse(job.Root.localRotation);
            var at = back * (new Vector3(cone.Fall.At.X, 0, cone.Fall.At.Y) - job.Root.localPosition);
            at.y = cone.Ground;
            var way = back * new Vector3(cone.Fall.Way.X, 0, cone.Fall.Way.Y);
            // Over the edge of its base, until the top's on the ground.
            float rest = 90 + Mathf.Atan2(cone.Wide * 0.8f, cone.High) * Mathf.Rad2Deg, over = rest * cone.Fall.Down * cone.Fall.Down;
            var tip = Quaternion.AngleAxis(over, Vector3.Cross(Vector3.up, way));
            cone.Body.SetLocalPositionAndRotation(at + way * cone.Wide - tip * (way * cone.Wide), tip * cone.Stood);
        }

        static bool Touches(Job job, StreetPlayer you)
        {
            bool Near(Vector3 p, float margin)
            {
                var off = job.Root.InverseTransformPoint(p) - job.Parked;
                return Mathf.Abs(off.x) < job.Half + margin && Mathf.Abs(off.z) < job.Side + margin;
            }
            return Near(you.Feet, 0.6f) || Near(you.VanAt, 2.2f);
        }

        void Show(Job job, Worker worker, float parked, float left, float dt)
        {
            float time = parked - worker.Starts, until = time + left - PackingUp; // when they start back to the truck
            bool here = time > 0 && left > 2;
            if (worker.Body.gameObject.activeSelf != here) worker.Body.gameObject.SetActive(here);
            if (!here) return;
            var (at, yaw, stop, loaded) = OnRound(job.Door, worker.Round, Mathf.Min(time, until));
            bool back = time > until;
            if (back)
            {
                float far = Vector3.Distance(at, job.Door), pace = Mathf.Max(Walking, far / (PackingUp - 4)), gone = (time - until) * pace;
                if (far > 0.1f) yaw = YawOf(job.Door - at);
                at = Vector3.MoveTowards(at, job.Door, gone);
                if (gone >= far && worker.Body.gameObject.activeSelf)
                {
                    worker.Body.gameObject.SetActive(false); // in the truck
                    return;
                }
                stop = null;
            }
            if (job.Bucket && worker == job.Workers[0] && parked > InBucket && left > OutOfBucket)
            {
                at = job.Root.InverseTransformPoint(job.Bucket.position) + Vector3.up * 0.08f;
                yaw = YawOf(job.Curb);
                stop = new Stop(at, at + job.Curb, 0, doing: parked > Up && left > Down ? "fly_drone" : null);
            }
            bool carrying = !back && loaded;
            if (worker.Bag.activeSelf != carrying) worker.Bag.SetActive(carrying);
            worker.Body.Doing = stop?.Doing;
            var world = job.Root.TransformPoint(at);
            var flags = carrying ? RobberFlags.Carrying : stop?.Flags ?? 0;
            if (at.y < 0.5f) // and not up in the bucket
            {
                world = _street.transform.TransformPoint(_street.Traffic.Dodge(worker.Aside, _street.transform.InverseTransformPoint(world), dt, out bool leaps));
                if (leaps) flags |= RobberFlags.Airborne;
            }
            worker.Body.Show(new EntityState { Position = world.ToRules(), Yaw = yaw + job.Root.eulerAngles.y, State = (int)flags }, dt);
        }

        static float YawOf(Vector3 way) => Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;

        /// <summary>Out of the truck, to the first stop, and then around and around.</summary>
        static (Vector3 at, float yaw, Stop? stop, bool loaded) OnRound(Vector3 from, Stop[] round, float time)
        {
            float lap = 0;
            for (int i = 0; i < round.Length; i++) lap += round[i].Seconds + Vector3.Distance(round[i].At, round[(i + 1) % round.Length].At) / Walking;
            float first = Vector3.Distance(from, round[0].At) / Walking;
            if (time > first) time = first + Mathf.Repeat(time - first, lap);
            for (int i = 0; ; i = (i + 1) % round.Length)
            {
                var to = round[i];
                float walk = Vector3.Distance(from, to.At) / Walking;
                if (time < walk) return (Vector3.Lerp(from, to.At, time / walk), YawOf(to.At - from), null, to.Carries);
                time -= walk;
                if (time < to.Seconds) return (to.At, to.Yaw, to, false);
                time -= to.Seconds;
                from = to.At;
            }
        }

        // The bucket: down beside the truck for somebody to get in, and then up by the wires. The last two are before they leave.
        const float Lowered = 9, InBucket = 11, Up = 22, Down = 32, OutOfBucket = 18, Stowed = 4;
        const float ArmLength = 3.65f, BoardTurn = 140, BoardPitch = -17, WorkTurn = 90, WorkPitch = 58;

        static Vector3 Board(Job job) =>
            job.Parked - job.Ahead * 1.6f + Quaternion.AngleAxis(BoardTurn, Vector3.up) * job.Ahead * (ArmLength * Mathf.Cos(BoardPitch * Mathf.Deg2Rad) + 0.75f);

        static void Raise(Job job, float parked, float left)
        {
            static float Part(float t, float from, float to) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, t));
            float out_ = Mathf.Min(Part(parked, 1, Lowered), Part(left, Stowed, OutOfBucket - 1)), up = Mathf.Min(Part(parked, InBucket + 1, Up), Part(left, OutOfBucket + 1, Down));
            // Over the top of the bins on the way down.
            float pitch = Mathf.Lerp(Mathf.Lerp(4, BoardPitch, out_) + 28 * Mathf.Sin(Mathf.PI * out_), WorkPitch, up);
            job.Turntable.localRotation = Quaternion.Euler(0, Mathf.Lerp(BoardTurn * out_, WorkTurn, up), 0);
            job.Arm.localRotation = Quaternion.Euler(-pitch, 0, 0);
            job.Bucket.localRotation = Quaternion.Euler(pitch, 0, 0); // always level
        }

        /// <summary>The boom's one piece, with its bucket stuck on flat. This makes it three, so that it can bend.</summary>
        static void TakeApart(Job job, Transform boom)
        {
            var filter = boom.GetComponentInChildren<MeshFilter>();
            var renderer = boom.GetComponentInChildren<MeshRenderer>();
            if (!filter || !filter.sharedMesh.isReadable) return;
            Transform Joint(string name, Transform on, Vector3 at)
            {
                var joint = new GameObject(name).transform;
                joint.SetParent(on, false);
                joint.localPosition = at;
                return joint;
            }
            job.Turntable = Joint("Turntable", job.Truck, job.Truck.InverseTransformPoint(boom.position));
            job.Arm = Joint("Arm", job.Turntable, Vector3.up * 0.45f);
            job.Bucket = Joint("Bucket", job.Arm, new Vector3(0, -0.25f, ArmLength));

            var mesh = filter.sharedMesh;
            var toTruck = job.Turntable.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var points = mesh.vertices.Select(v => toTruck.MultiplyPoint3x4(v)).ToArray();
            var normals = mesh.normals.Select(n => toTruck.MultiplyVector(n)).ToArray();
            var uv = mesh.uv;
            var triangles = mesh.triangles;
            // Corners in the same place are the same part, however many sides meet there.
            var part = new Dictionary<Vector3Int, Vector3Int>();
            Vector3Int Key(Vector3 p) => Vector3Int.RoundToInt(p * 1000);
            Vector3Int Find(Vector3Int k)
            {
                while (part.TryGetValue(k, out var up) && up != k) k = up;
                return k;
            }
            foreach (var p in points) part[Key(p)] = Key(p);
            for (int i = 0; i < triangles.Length; i += 3)
                for (int j = 1; j < 3; j++) part[Find(Key(points[triangles[i]]))] = Find(Key(points[triangles[i + j]]));
            var bounds = new Dictionary<Vector3Int, Bounds>();
            foreach (var p in points)
            {
                var key = Find(Key(p));
                var box = bounds.TryGetValue(key, out var had) ? had : new Bounds(p, Vector3.zero);
                box.Encapsulate(p);
                bounds[key] = box;
            }
            foreach (var joint in new[] { job.Turntable, job.Arm, job.Bucket })
            {
                var kept = new List<int>();
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var middle = bounds[Find(Key(points[triangles[i]]))].center;
                    var on = middle.z > 3 ? job.Bucket : middle.z < 1 && middle.y < 0.3f ? job.Turntable : job.Arm;
                    if (on == joint) kept.AddRange(new[] { triangles[i], triangles[i + 1], triangles[i + 2] });
                }
                var shift = job.Turntable.InverseTransformPoint(joint.position);
                var piece = new Mesh { name = joint.name, vertices = points.Select(p => p - shift).ToArray(), normals = normals, uv = uv };
                piece.triangles = kept.ToArray();
                piece.RecalculateBounds();
                joint.gameObject.AddComponent<MeshFilter>().sharedMesh = piece;
                joint.gameObject.AddComponent<MeshRenderer>().sharedMaterial = renderer.sharedMaterial;
                joint.gameObject.AddComponent<Scrap>().Mesh = piece;
            }
            boom.gameObject.SetActive(false);
        }

        /// <summary>Throws its mesh away when it goes.</summary>
        sealed class Scrap : MonoBehaviour
        {
            public Mesh Mesh;
            void OnDestroy() => Destroy(Mesh);
        }
    }
}
