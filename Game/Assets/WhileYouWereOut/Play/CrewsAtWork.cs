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

        Func<int, float> _late;

        /// <summary>Moves everyone on to where they are at this time. You're whoever is out on the street, or null.</summary>
        public void Run(DateTime town, StreetPlayer you, float dt)
        {
            LookAfter(you);
            var now = Fixed is { } one ? new List<CrewVisit> { one } : Crews.At(town, Mathf.Max(1, _street.Lots.Count / 8), _late ??= id => _street.Life ? _street.Life.HeldUpBy((int)TripKind.Truck + 1, id) : 0).ToList();
            foreach (var gone in _jobs.Where(j => !now.Any(v => v.Id == j.Id)).ToList())
            {
                if (gone.Fixture != null)
                {
                    gone.Fixture.InUse = false;
                    Open(gone.Fixture, 0);
                }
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
            public AudioSource Screwing;
            public float Was, NextBeep; // how far into their work they were, and when their meter's due
            public bool Loaded;
            public ConeRun Run; // whoever puts the cones out, and takes them in again, or null
        }

        /// <summary>A cone or a sign, and how it's been knocked about.</summary>
        sealed class Cone
        {
            public Transform Body;
            public Vector3 Stand;
            public Quaternion Stood;
            public Toppled Fall;
            public float Wide, High, Ground; // from its middle out, and from the street
            public float Yaw; // from the job
            public Worker By; // whoever puts it out
            public float Down; // how far into their run they let go of it
            public int Was = -1; // -1 before anybody's looked, and then 0 in the truck, 1 in their hand, and 2 on the ground
        }

        /// <summary>A lid, a cover, or a door they open to get at what's inside, and where it goes.</summary>
        sealed class Lid
        {
            public Transform Body;
            public Vector3 Shut, Open;
            public Quaternion ShutTurn, OpenTurn;
        }

        /// <summary>Everything about one is measured from where it stopped, as if the street went on straight from there. Only driving has to know that it doesn't.</summary>
        sealed class Job
        {
            public float Along; // the street, to where the rest is measured from
            public int Id, Spot;
            public string Company;
            public float Opened = -1; // how far open the box was, or less than nothing before anybody's looked
            public Transform Root, Truck, Turntable, Arm, Bucket;
            public GameObject Gear;
            public readonly List<Cone> Cones = new List<Cone>();
            public Fixture Fixture; // what they've come to work on, if it's something that stays
            public Transform Hole, Key; // Key's standing in a valve
            public Collider Solid;
            public AudioSource Engine;
            public readonly List<Worker> Workers = new List<Worker>();
            public Vector3 Parked, Ahead, Curb, Door;
            public float Half, Side, Arrives, Leaves; // the last two are when it stops, and when it sets off again
            public CrewTruck Way;
        }

        Job Arrive(CrewVisit visit)
        {
            if (!(CrewTruck.Of(visit, _street.Lots.Count / 2) is { } truck) || !HouseView.Model(truck.Model)) return null;
            var (model, half, side, high, spot) = (truck.Model, truck.Half, truck.Side, truck.High, truck.Spot);
            if (_jobs.Any(j => j.Spot == spot)) return null;

            // People drive on the right.
            bool north = spot % 2 == 0, booth = visit.Company == Crews.Telephone && !north;
            var job = new Job { Id = visit.Id, Company = visit.Company, Spot = spot, Half = half, Side = side, Ahead = north ? Vector3.left : Vector3.right, Curb = north ? Vector3.forward : Vector3.back };
            var gap = new Vector3(0, Ground, 0);
            (job.Way, job.Along, job.Arrives, job.Leaves) = (truck, truck.Gap, truck.Arrives, truck.Leaves);
            job.Parked = gap + new Vector3(truck.Past, 0, truck.Left);
            job.Door = job.Parked + job.Ahead * (half - 1) + job.Curb * (side + 0.35f);

            job.Root = new GameObject("Crew from " + visit.Company).transform;
            job.Root.SetParent(transform, false);
            job.Root.SetLocalPositionAndRotation(Neighborhood.OnStreet(job.Along, 0, 0), Quaternion.Euler(0, Road.YawAt(job.Along) - 90, 0));
            job.Truck = new GameObject("Truck").transform;
            job.Truck.SetParent(job.Root, false);
            var wheels = Wheels.Add(job.Truck, side, half);
            (wheels.Kind, wheels.Id) = ((int)TripKind.Truck + 1, visit.Id);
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
            Headlights.WhenDark(job.Truck, model);
            if (copy.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "bucket_truck_boom") is { } boom) TakeApart(job, boom);

            PutOut(job, visit.Company, gap, out var first, out var second);
            SetUp(job, visit, gap, booth);
            if (Crews.BoxAt(spot) == visit.Company && _fixtures.TryGetValue(spot, out job.Fixture)) job.Fixture.InUse = true;
            var luck = new System.Random(visit.Id);
            bool swapped = luck.Next(2) == 0;
            for (int i = 0; i < 2; i++)
            {
                var body = new GameObject("Worker").AddComponent<RobberBody>();
                body.transform.SetParent(job.Root, false);
                body.Build($"{(luck.Next(2) == 0 ? "male" : "female")}_{visit.Company}_worker{(i == 0 == swapped ? "" : "_2")}");
                body.EmptyHanded = true;
                var bag = HouseView.Model("garbage_bag") is { } full && full ? HouseView.AddModel(full, body.transform, new Vector3(0, 0.72f, 0.42f), Color.black)
                    : Look.Box("Garbage bag", body.transform, new Vector3(0, 1.02f, 0.4f), new Vector3(0.42f, 0.46f, 0.34f), new Color(0.06f, 0.06f, 0.07f), Layers.Robber, collides: false);
                bag.SetActive(false);
                job.Workers.Add(new Worker { Body = body, Bag = bag, Starts = 1.5f + i * 2.2f, Round = RoundOf(job, visit.Company, i, gap, booth) });
                var theirs = i == 0 ? first : second;
                if (theirs.Count > 0) job.Workers[i].Run = new ConeRun(job, job.Workers[i], theirs, stays: theirs == first);
            }
            return job;
        }

        static Stop[] RoundOf(Job job, string company, int who, Vector3 gap, bool booth)
        {
            // Forward is the way the truck's pointing, and out is how far past its middle, on the curb's side.
            Vector3 On(float forward, float z) => new Vector3(gap.x, Ground, 0) + job.Ahead * forward + job.Curb * z;
            const RobberFlags kneel = RobberFlags.Crouched;
            const string kneels = "work_kneel", stands = "work_stand", meter = "work_meter", digs = "work_shovel", turns = "work_valve";
            var pole = On(0, PoleZ);
            var back = new Stop(job.Parked - job.Ahead * (job.Half + 0.7f) + job.Curb * 0.3f, job.Parked, 9);
            switch (company)
            {
                case Crews.Electric when who == 0: return new[] { new Stop(Board(job), Board(job) + job.Ahead, 1000) }; // goes up, below
                case Crews.Electric: return new[] { new Stop(On(-2.4f, 5.12f), On(-2.4f, 9), 34, doing: stands), new Stop(On(1.3f, 4.5f), pole, 22, doing: meter) };
                case Crews.Telephone when booth && who == 0: return new[] { new Stop(On(0, 5.45f), On(0, 7), 38, kneel, kneels), back };
                case Crews.Telephone when booth: return new[] { new Stop(On(1.25f, 5.2f), On(0, 6.2f), 30, doing: meter), new Stop(On(-1.3f, 5), On(0, 6.2f), 14) };
                case Crews.Telephone when who == 0: return new[] { new Stop(On(-1.8f, 5.2f), On(-1.8f, 9), 36, kneel, kneels), back };
                case Crews.Telephone: return new[] { new Stop(On(1.5f, 5.18f), On(1.5f, 9), 26, doing: stands), new Stop(On(1.5f, 5.18f), On(1.5f, 9), 14, doing: meter), new Stop(On(3.4f, 4.8f), pole, 10) };
                case Crews.Sewer when who == 0: return new[] { new Stop(On(Manhole, 1.9f + 0.8f), On(Manhole, 1.9f), 45, kneel, kneels), new Stop(On(Manhole + 1, 2.6f), On(Manhole, 1.9f), 12) };
                case Crews.Sewer: return new[] { new Stop(On(Manhole + 2.4f, 1.9f), On(Manhole, 1.9f), 30, doing: stands), new Stop(On(Manhole + 2.3f, 2.9f), On(Manhole, 1.9f), 25, doing: meter) };
                case Crews.Gas when who == 0: // sniffing for a leak, and shutting it off
                    return Enumerable.Range(-1, 3).Select(i => new Stop(On(i * 1.8f, 4.9f), On(i * 1.8f, 9), 9, doing: meter)).Append(new Stop(On(3.6f, 5.4f), On(3.6f, 9), 14, doing: turns)).ToArray();
                case Crews.Gas: return new[] { new Stop(On(-3.6f, 5.45f), On(-3.6f, 9), 26, doing: digs), new Stop(On(-3.6f, 5.45f), On(-3.6f, 9), 16, kneel, kneels), back };
                case Crews.Cable when who == 0: return new[] { new Stop(On(-0.8f, 5.3f), On(-0.8f, 9), 42, kneel, kneels), new Stop(On(2, 5), On(2, 9), 10) };
                case Crews.Water when who == 0: return new[] { new Stop(On(2.3f, 5.45f), On(2.3f, 9), 26, doing: digs), new Stop(On(2.3f, 5.45f), On(2.3f, 9), 16, kneel, kneels), new Stop(On(-2, 5.4f), On(-2, 9), 12, doing: turns) };
                case Crews.Water: return new[] { new Stop(On(0.9f, 4.7f), On(2.3f, 5.6f), 24), back };
                case Crews.Sanitation:
                    // Back and forth between the cans and the back of the truck.
                    float near = who == 0 ? 0 : 1.1f;
                    var rear = job.Parked - job.Ahead * (job.Half + 0.8f) + job.Curb * (who == 0 ? 0.5f : -0.5f);
                    var cans = gap + job.Curb * 4.75f - job.Ahead * (job.Half + 1.6f + near);
                    return new[] { new Stop(cans, cans + job.Curb, 2.5f), new Stop(rear, rear + job.Ahead, 2, carries: true) };
                case Crews.Oil when who == 0: return new[] { new Stop(On(-1.2f, 5.1f), On(-1.2f, 9), 38, kneel, kneels), new Stop(On(0.6f, 5), On(0.6f, 9), 12, doing: meter) };
                case Crews.Oil: return new[] { new Stop(back.At, job.Parked, 26, doing: meter), new Stop(On(-2.1f, 4.9f), On(-1.2f, 5.1f), 15) };
                default: return new[] { back, new Stop(On(-2.6f, 4.9f), On(-0.8f, 5.3f), 25, doing: meter) };
            }
        }

        const float Manhole = Neighborhood.Plot / 4; // in front of the gap

        /// <summary>
        /// Somebody's walk around the truck with the cones: out of the back of it two at a time, and down where each one goes. Taking them
        /// in again is the same walk backwards. Like everything else here, it only depends on the time. (Issue 77)
        /// </summary>
        sealed class ConeRun
        {
            public const float Grips = 0.6f; // seconds into putting one down that it's on the ground, and into the end of picking one up
            const float Lays = 1.4f, Loads = 0.9f, Ahead = 0.42f, Beside = 0.38f; // seconds, and then where it lands from whoever's putting it down

            sealed class Step
            {
                public Vector3 From, To;
                public float Starts, Walks, Stands, Yaw;
                public string Hand; // the end of the animation's name, or null if it's not putting one down
                public Cone Right, Left; // in their hands on the way, and until they put it down
            }

            readonly List<Step> _steps = new List<Step>();
            public float Takes { get; private set; }
            public Vector3 End => _steps[_steps.Count - 1].To;

            public ConeRun(Job job, Worker who, List<Cone> cones, bool stays)
            {
                Vector3 By(float forward, float curb) => job.Parked + job.Ahead * forward + job.Curb * curb;
                float walk = job.Side + 0.45f; // clear of the truck, on the curb's side
                Vector3 back = By(-job.Half - 0.7f, walk), front = By(job.Half + 1.1f, walk), at = job.Door;
                bool ahead = true;
                Step Go(Vector3 to, float yaw = 0, float stands = 0)
                {
                    var step = new Step { From = at, To = to, Starts = Takes, Walks = Vector3.Distance(at, to) / Walking, Stands = stands, Yaw = yaw };
                    _steps.Add(step);
                    Takes += step.Walks + stands;
                    at = to;
                    return step;
                }
                for (int i = 0; i < cones.Count; i += 2)
                {
                    Cone right = cones[i], left = i + 1 < cones.Count ? cones[i + 1] : null;
                    if (i > 0 && ahead) Go(front);
                    if (ahead) Go(back);
                    Go(By(-job.Half - 0.75f, 0), YawOf(job.Ahead), Loads);
                    ahead = false;
                    foreach (var cone in new[] { right, left })
                    {
                        if (cone == null) continue;
                        var spot = cone.Body.localPosition;
                        bool further = Vector3.Dot(spot - job.Parked, job.Ahead) > 0;
                        void Carry(Step step) => (step.Right, step.Left) = (cone == right ? right : null, left);
                        if (further && !ahead)
                        {
                            Carry(Go(back));
                            Carry(Go(front));
                            ahead = true;
                        }
                        // The sign's as wide as a door, so it's carried and put down side on.
                        var faces = cone.Body.name == Sign ? job.Curb : further ? job.Ahead : -job.Ahead;
                        var side = new Vector3(faces.z, 0, -faces.x) * (cone == right ? Beside : -Beside); // to their right, or their left
                        var step = Go(new Vector3(spot.x, Ground, spot.z) - faces * Ahead - side, YawOf(faces), Lays);
                        Carry(step);
                        step.Hand = cone == right ? "" : "_left";
                        (cone.By, cone.Down) = (who, step.Starts + step.Walks + Grips);
                    }
                }
                if (!stays) Go(ahead ? front : back); // or they'd cut through the truck
            }

            /// <summary>Where they are this far into it, or this far from the end of it when they're taking them in.</summary>
            public (Vector3 at, float yaw, string doing, Cone right, Cone left) At(float time, bool takingIn)
            {
                time = Mathf.Clamp(time, 0, Takes);
                var step = _steps.Last(s => s.Starts <= time);
                time -= step.Starts;
                bool walks = time < step.Walks;
                Cone right = step.Right, left = step.Left;
                if (!walks && step.Hand != null && time >= step.Walks + Grips)
                {
                    if (step.Hand == "") right = null;
                    else left = null;
                }
                string doing = !walks && step.Hand != null ? (takingIn ? "cone_pick_up" : "cone_set_down") + step.Hand : right != null || left != null ? "cones" : null;
                var way = step.To - step.From;
                float yaw = !walks ? step.Yaw : YawOf(takingIn ? -way : way);
                return (walks ? step.From + way * (time / step.Walks) : step.To, yaw, doing, right, left);
            }
        }

        const string Sign = "utility_work_sign";

        /// <summary>Cones, and a sign for whoever's coming up behind them, and which of the two puts each one out.</summary>
        static void PutOut(Job job, string company, Vector3 gap, out List<Cone> first, out List<Cone> second)
        {
            (first, second) = (new List<Cone>(), new List<Cone>());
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
                thing.SetParent(job.Root, false); // they come and go one at a time
                thing.gameObject.SetActive(false);
                job.Cones.Add(new Cone
                {
                    Body = thing, Stood = thing.localRotation, Yaw = yaw, Fall = new Toppled(new System.Numerics.Vector2(street.x, street.z)),
                    Wide = Mathf.Min(size.extents.x, size.extents.z), High = size.size.y, Ground = at.y, Stand = at,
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
            Put(Sign, By(-job.Half - 3.4f, 0.3f), Mathf.Atan2(-job.Ahead.x, 0) * Mathf.Rad2Deg);
            second.AddRange(job.Cones);
            if (job.Cones.Count < 3) return; // they haven't been made
            if (company == Crews.Sewer)
                foreach (var (x, z) in new[] { (1.6f, 3.1f), (1.6f, 0.6f), (-1.2f, 0.6f) }) Put("traffic_cone", new Vector3(gap.x, Ground, 0) + job.Ahead * (Manhole + x) + job.Curb * z);
            else Put("traffic_cone", By(job.Half + 1, -job.Side));
            if (company == Crews.Sewer) first.AddRange(job.Cones.Skip(3).Take(2)); // whoever works down there does the far side of the hole
            second.Add(job.Cones[job.Cones.Count - 1]);
        }

        /// <summary>What a company has standing at a gap, whether or not they're there. Only somebody at work on it opens it. (Andy's props_utility)</summary>
        sealed class Fixture
        {
            public Transform Root;
            public readonly List<Lid> Lids = new List<Lid>();
            public readonly List<Collider> Boxes = new List<Collider>(); // too big to walk through
            public readonly List<(Vector3 at, Vector2 half)> Takes = new List<(Vector3, Vector2)>(); // the ground it needs, from the root
            public bool InUse, Crowded; // Crowded is when somebody's fence or lawn is where it'd go
        }

        readonly Dictionary<int, Fixture> _fixtures = new Dictionary<int, Fixture>();
        readonly List<int> _spots = new List<int>();
        int _lots = -1, _look;
        const float Seen = 75; // meters

        /// <summary>Puts out whatever stands on the street, and checks on one of them each time.</summary>
        void LookAfter(StreetPlayer you)
        {
            if (_lots != _street.Lots.Count)
            {
                _lots = _street.Lots.Count;
                for (int spot = 0; spot < _lots / 2 * 2; spot++)
                {
                    if (_fixtures.ContainsKey(spot) || Crews.BoxAt(spot) is not string company) continue;
                    var made = _fixtures[spot] = Build(company, spot);
                    made.Crowded = IsCrowded(made);
                    _spots.Add(spot);
                }
            }
            if (_spots.Count == 0) return;
            var eyes = Camera.main;
            var next = _fixtures[_spots[_look = (_look + 1) % _spots.Count]];
            next.Crowded = IsCrowded(next);
            foreach (var fixture in _fixtures.Values)
            {
                bool wanted = fixture.InUse || !fixture.Crowded;
                // They never turn up around somebody who's standing there.
                foreach (var box in fixture.Boxes) box.enabled = wanted && you && (box.enabled || (you.Feet - box.transform.position).sqrMagnitude > 4 && (you.VanAt - box.transform.position).sqrMagnitude > 16);
                bool shown = wanted && (fixture.InUse || !eyes || (eyes.transform.position - fixture.Root.position).sqrMagnitude < Seen * Seen);
                if (fixture.Root.gameObject.activeSelf != shown) fixture.Root.gameObject.SetActive(shown);
            }
        }

        /// <summary>Whether somebody's put a fence or anything else where this stands. It's their yard.</summary>
        bool IsCrowded(Fixture fixture)
        {
            foreach (var lot in _street.Lots)
            {
                if (lot.House == null) continue;
                var here = _street.transform.InverseTransformPoint(fixture.Root.position);
                if ((lot.At - here).sqrMagnitude > 40 * 40) continue;
                var turned = Quaternion.Inverse(Quaternion.Euler(0, lot.Yaw, 0));
                foreach (var (at, half) in fixture.Takes)
                {
                    var p = turned * (_street.transform.InverseTransformPoint(fixture.Root.TransformPoint(at)) - lot.At);
                    bool Hits(float x, float z, float wide, float deep) => Mathf.Abs(x - p.x) < wide + half.x && Mathf.Abs(z - p.z) < deep + half.y;
                    foreach (var fence in lot.House.Fences)
                    {
                        float thick = fence.Style == FenceStyle.Hedge ? 0.25f : 0.05f;
                        if (Hits(fence.Line.Center.X, fence.Line.Center.Z, fence.Line.AlongX ? 0.5f : thick, fence.Line.AlongX ? thick : 0.5f)) return true;
                    }
                    foreach (var thing in lot.House.Furniture)
                    {
                        bool across = Mathf.Abs(Mathf.Sin(thing.Yaw * Mathf.Deg2Rad)) > 0.5f;
                        if (thing.Position.Z < 0.5f && Hits(thing.Position.X, thing.Position.Z, (across ? thing.Box.Z : thing.Box.X) / 2, (across ? thing.Box.X : thing.Box.Z) / 2)) return true;
                    }
                }
            }
            return false;
        }

        Fixture Build(string company, int spot)
        {
            bool north = spot % 2 == 0;
            Vector3 ahead = north ? Vector3.left : Vector3.right, curb = north ? Vector3.forward : Vector3.back;
            float along = Road.PlotStart(spot / 2), front = YawOf(-curb); // toward the road, and whoever's working on it
            var made = new Fixture { Root = new GameObject(company + " box").transform };
            made.Root.SetParent(transform, false);
            made.Root.SetLocalPositionAndRotation(Neighborhood.OnStreet(along, 0, 0), Quaternion.Euler(0, Road.YawAt(along) - 90, 0));
            Vector3 On(float forward, float z) => new Vector3(0, Ground, 0) + ahead * forward + curb * z;
            Transform Put(string model, Vector3 at, Vector3 size, bool solid = true)
            {
                if (!HouseView.Model(model)) return null;
                var thing = Stand(model, made.Root, at, front);
                made.Takes.Add((at, new Vector2(size.x, size.z) / 2));
                if (!solid) return thing;
                var box = Look.Box("Solid", thing, Vector3.up * size.y / 2, size, Color.gray);
                box.GetComponent<Renderer>().enabled = false;
                made.Boxes.Add(box.GetComponent<Collider>());
                made.Boxes[^1].enabled = false;
                return thing;
            }
            void Opens(Transform thing, string part, Vector3 moves, Vector3 turns = default)
            {
                var lid = thing ? thing.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == part) : null;
                if (lid) made.Lids.Add(new Lid { Body = lid, Shut = lid.localPosition, Open = lid.localPosition + moves, ShutTurn = lid.localRotation, OpenTurn = lid.localRotation * Quaternion.Euler(turns) });
            }
            void Valve(string model, Vector3 at) => Opens(Put(model, at, Vector3.one * 0.3f, solid: false), model + "_lid", new Vector3(0.32f, -0.05f, 0));
            switch (company)
            {
                case Crews.Electric:
                    Opens(Put("transformer_box", On(-2.4f, 6.12f), new Vector3(1.24f, 1.05f, 1.14f)), "transformer_box_lid", Vector3.zero, new Vector3(-118, 0, 0));
                    var hum = Sounds.Loop("transformer_hum", made.Root, On(-2.4f, 6.12f) + Vector3.up * 0.6f);
                    hum.playOnAwake = true; // it starts again whenever it's near enough to be put out
                    hum.Play();
                    break;
                case Crews.Telephone:
                    Opens(Put("telephone_pedestal", On(-1.8f, 5.82f), new Vector3(0.34f, 1, 0.34f)), "telephone_pedestal_cover", new Vector3(0.45f, -0.47f, 0.1f));
                    var cabinet = Put("telephone_cross_box", On(1.5f, 5.83f), new Vector3(1, 1.37f, 0.5f));
                    foreach (string side in new[] { "left", "right" })
                    {
                        // Each is hinged on the outside, and swings out toward them.
                        string door = "telephone_cross_box_door_" + side;
                        var hung = cabinet ? cabinet.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == door) : null;
                        if (hung) Opens(cabinet, door, Vector3.zero, new Vector3(0, Mathf.Sign(hung.localPosition.x) * 115, 0));
                    }
                    break;
                case Crews.Gas:
                    Valve("gas_valve", On(GasValve, ValveOut));
                    Put("gas_line_marker", On(4.3f, 5.9f), new Vector3(0.12f, 1, 0.12f), solid: false);
                    break;
                case Crews.Water: Valve("water_valve", On(WaterValve, ValveOut)); break;
                case Crews.Oil: Put("oil_tank", On(-1.2f, 5.88f), new Vector3(1.65f, 1.4f, 0.66f)); break;
                default: Opens(Put("cable_pedestal", On(-0.8f, 5.92f), new Vector3(0.36f, 0.95f, 0.36f)), "cable_pedestal_cover", new Vector3(0.45f, -0.05f, 0.1f)); break;
            }
            return made;
        }

        const float GasValve = 3.6f, WaterValve = -2, ValveOut = 5.78f;

        static Transform Stand(string model, Transform on, Vector3 at, float yaw)
        {
            var thing = new GameObject(model).transform;
            thing.SetParent(on, false);
            thing.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            HouseView.AddModel(HouseView.Model(model), thing, Vector3.zero, Color.gray);
            return thing;
        }

        /// <summary>What they bring with them, and take away again.</summary>
        static void SetUp(Job job, CrewVisit visit, Vector3 gap, bool booth)
        {
            Vector3 On(float forward, float z) => new Vector3(gap.x, Ground, 0) + job.Ahead * forward + job.Curb * z;
            float front = YawOf(-job.Curb);
            Transform Put(string model, Vector3 at, float yaw) => HouseView.Model(model) ? Stand(model, job.Gear.transform, at, yaw) : null;
            void Bag(Vector3 at) => Put("tool_bag", at, front + 25);
            switch (visit.Company)
            {
                case Crews.Electric: Bag(On(-1.5f, 5.1f)); break;
                case Crews.Telephone when booth: Bag(On(-0.75f, 5.2f)); break;
                case Crews.Telephone:
                    if (visit.Id % 2 == 0) Put("splicer_tent", On(-1.8f, 5.95f), front);
                    Bag(On(-2.7f, 4.9f));
                    break;
                case Crews.Sewer:
                    Put("manhole_open", On(Manhole, 1.9f) + Vector3.up * 0.015f, front); // its cover lies on the side the machine isn't
                    Put("manhole_guard", On(Manhole, 1.9f), YawOf(job.Curb)); // open on the side they kneel at
                    Put("drain_snake", On(Manhole + 1.8f, 1.9f), YawOf(-job.Ahead));
                    Bag(On(Manhole + 0.75f, 2.9f));
                    break;
                case Crews.Gas:
                    job.Hole = Put("dug_hole_gas", On(-3.6f, 6.07f), front);
                    job.Key = Put("valve_key", On(GasValve, ValveOut) + Vector3.up * 0.03f, front);
                    Bag(On(-2.3f, 5.1f));
                    break;
                case Crews.Water:
                    job.Hole = Put("dug_hole_water", On(2.3f, 6.07f), front);
                    job.Key = Put("valve_key", On(WaterValve, ValveOut) + Vector3.up * 0.03f, front);
                    Bag(On(3.6f, 5.1f));
                    break;
                case Crews.Oil: Bag(On(-0.4f, 5.1f)); break;
                case Crews.Sanitation: // the pile's there before they are, so it isn't with the cones
                    if (HouseView.Model("garbage_bag_pile")) Stand("garbage_bag_pile", job.Root, gap + job.Curb * 5.2f - job.Ahead * (job.Half + 3.8f), front);
                    break;
                default:
                    Put("wire_spool", On(0.7f, 5.9f), front + 200);
                    Bag(On(-1.5f, 5.1f));
                    break;
            }
        }

        static void Open(Fixture fixture, float open)
        {
            foreach (var lid in fixture.Lids)
                lid.Body.SetLocalPositionAndRotation(Vector3.Lerp(lid.Shut, lid.Open, open) + Vector3.up * (lid.Shut == lid.Open ? 0 : 0.5f * Mathf.Sin(Mathf.PI * open)), Quaternion.Slerp(lid.ShutTurn, lid.OpenTurn, open));
        }

        /// <summary>Lids come off when they get to work and go back on before they leave, a hole gets dug and then filled in, and a key turns with whoever's hands are on it.</summary>
        static void Work(Job job, float parked, float left)
        {
            static float Part(float t, float from, float to) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, t));
            float open = Mathf.Min(Part(parked, 8, 9.5f), Part(left, 10, 11.5f));
            if (job.Fixture != null)
            {
                Open(job.Fixture, open);
                if (job.Opened >= 0 && Near(job.Fixture.Root.position))
                {
                    if (job.Opened <= 0 && open > 0) Sounds.Play("utility_box_open", job.Fixture.Root.position + Vector3.up);
                    else if (job.Opened > 0.1f && open <= 0.1f) Sounds.Play("utility_box_close", job.Fixture.Root.position + Vector3.up);
                }
                job.Opened = open;
            }
            if (job.Hole)
            {
                float dug = Mathf.Max(0.02f, Mathf.Min(Part(parked, 7, 30), Part(left, 9, PackingUp)));
                job.Hole.localScale = new Vector3(Mathf.Lerp(0.3f, 1, dug), dug, Mathf.Lerp(0.3f, 1, dug));
            }
            if (job.Key && job.Workers.FirstOrDefault(w => w.Body.isActiveAndEnabled && w.Body.Doing == "work_valve") is { } turning)
            {
                var across = turning.Body.AcrossHands;
                across.y = 0;
                if (across.sqrMagnitude > 0.01f) job.Key.rotation = Quaternion.LookRotation(Vector3.Cross(across, Vector3.up));
            }
        }

        static bool Near(Vector3 at) => Camera.main is { } eyes && (eyes.transform.position - at).sqrMagnitude < 30 * 30;

        const float Digs = 0.45f, Tosses = 1.5f, Turns = 0.2f; // seconds into the animations

        /// <summary>What somebody at work sounds like, in time with what their hands are doing.</summary>
        static void Listen(Worker worker, bool loaded)
        {
            var body = worker.Body;
            var at = body.transform.position + Vector3.up;
            bool near = Near(at);
            if (near && loaded != worker.Loaded) Sounds.Play(loaded ? "garbage_bag_grab" : "garbage_bag_toss", at);
            worker.Loaded = loaded;
            float into = body.Into, was = worker.Was;
            worker.Was = into;
            bool Passed(float when) => near && was < when && into >= when;
            string doing = body.Doing;
            if (doing == "work_shovel" && Passed(Digs)) Sounds.PlayVaried("shovel_dig", at);
            if (doing == "work_shovel" && Passed(Tosses)) Sounds.PlayVaried("dirt_toss", at);
            if (doing == "work_valve" && Passed(Turns)) Sounds.PlayVaried("valve_turn", at);
            if (doing == "work_meter" && near && Time.time > worker.NextBeep)
            {
                if (worker.NextBeep > 0) Sounds.Play("meter_beep", at);
                worker.NextBeep = Time.time + UnityEngine.Random.Range(2.5f, 7f);
            }
            bool screws = near && (doing == "work_kneel" || doing == "work_stand");
            if (screws && !worker.Screwing) worker.Screwing = Sounds.Loop("screwdriver_work", body.transform, Vector3.up);
            if (!worker.Screwing || screws == worker.Screwing.isPlaying) return;
            if (screws) worker.Screwing.Play();
            else worker.Screwing.Stop();
        }

        void Show(Job job, float into, StreetPlayer you, float dt)
        {
            bool coming = into < job.Arrives, going = into > job.Leaves;
            float away = job.Way.Away(into);
            Vector3 Along(float forward)
            {
                var (along, left) = job.Way.At(forward);
                var bent = Neighborhood.OnStreet(along, job.Parked.y, left) - job.Root.localPosition;
                return Quaternion.Inverse(job.Root.localRotation) * bent;
            }
            var way = Quaternion.LookRotation(Along(away + 0.5f) - Along(away - 0.5f));
            job.Truck.SetLocalPositionAndRotation(Along(away), way);
            if ((coming || going) && Fixed == null && _street.Life)
            {
                // Around whatever's in the road, or stopped behind it.
                var root = job.Root;
                var (at, turn, _) = _street.Life.Follow((int)TripKind.Truck + 1, job.Id, root.localPosition + root.localRotation * job.Truck.localPosition, (root.localRotation * way).eulerAngles.y, job.Way.SpeedAt(into), dt);
                job.Truck.SetLocalPositionAndRotation(Quaternion.Inverse(root.localRotation) * (at - root.localPosition), Quaternion.Inverse(root.localRotation) * turn);
            }
            job.Engine.volume = Mathf.MoveTowards(job.Engine.volume, (coming || going ? 1.4f : 0.5f) * Sounds.Level("van_idle"), dt);

            float parked = into - job.Arrives, left = job.Leaves - into;
            job.Solid.enabled = parked > 0 && left > 0 && you && (job.Solid.enabled || !Touches(job, you));
            if (job.Gear.activeSelf != (parked > 7 && left > 9))
            {
                job.Gear.SetActive(!job.Gear.activeSelf);
                bool justNow = parked > 7 && parked < 8 || left < 9 && left > 8;
                if (job.Company == Crews.Sewer && justNow && Near(job.Root.position)) Sounds.Play("manhole_drag", job.Root.TransformPoint(job.Ahead * Manhole + job.Curb * 1.9f));
            }
            if (job.Arm) Raise(job, parked, left);
            Work(job, parked, left);
            foreach (var worker in job.Workers) Show(job, worker, parked, left, dt);
            foreach (var cone in job.Cones) Show(job, cone, parked, left, dt); // once they've got hold of them, or let go
        }

        /// <summary>Standing, or tipped over onto its side and skidding away from whoever hit it. It never stops a van.</summary>
        void Show(Job job, Cone cone, float parked, float left, float dt)
        {
            float out_ = parked - cone.By.Starts, in_ = left - TakenIn;
            bool held = cone.By.Body.isActiveAndEnabled && (cone.By.Body.InRight == cone.Body || cone.By.Body.InLeft == cone.Body), stands = !held && out_ > cone.Down - 0.1f && in_ > cone.Down - 0.1f;
            int now = held ? 1 : stands ? 2 : 0;
            if (now != cone.Was)
            {
                cone.Body.gameObject.SetActive(now > 0);
                if (cone.Was >= 0 && Near(cone.Body.position)) // it's wherever it last was
                    Sounds.PlayVaried(now == 2 ? "cone_down" : "cone_stack", (now == 2 ? job.Root.TransformPoint(cone.Stand) : cone.By.Body.transform.position) + Vector3.up * 0.2f, now == 1 && cone.Was == 2 ? 0 : 1);
                cone.Was = now;
                if (stands) cone.Body.SetLocalPositionAndRotation(cone.Stand, cone.Stood);
            }
            if (!stands) return;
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
            float cones = worker.Run?.Takes ?? 0;
            float time = parked - worker.Starts, until = time + left - PackingUp - cones; // when they start back to the truck, or for the cones
            bool here = time > 0 && left > 2;
            if (worker.Body.gameObject.activeSelf != here) worker.Body.gameObject.SetActive(here);
            if (!here) return;
            worker.Body.Carry(null, null);
            if (worker.Run is { } run && (time < cones || left - TakenIn < cones))
            {
                bool takingIn = time >= cones;
                if (takingIn && left <= TakenIn)
                {
                    worker.Body.gameObject.SetActive(false);
                    return;
                }
                var (spot, turned, doing, right, inLeft) = run.At(takingIn ? left - TakenIn : time, takingIn);
                (Transform, float)? InHand(Cone cone) => cone == null ? null : ((Transform, float)?)(cone.Body, cone.Body.name == Sign ? cone.Yaw - YawOf(job.Curb) : 0);
                worker.Body.Carry(InHand(right), InHand(inLeft));
                worker.Body.Doing = doing;
                Stand(job, worker, spot, turned, 0, doing != null && doing != "cones", dt);
                return;
            }
            var from = worker.Run?.End ?? job.Door;
            var (at, yaw, stop, loaded) = OnRound(from, worker.Round, Mathf.Min(time, until) - cones);
            bool back = time > until;
            if (back)
            {
                float far = Vector3.Distance(at, from), pace = Mathf.Max(Walking, far / (PackingUp - 4)), gone = (time - until) * pace;
                if (far > 0.1f) yaw = YawOf(from - at);
                at = Vector3.MoveTowards(at, from, gone);
                if (gone >= far && worker.Run == null && worker.Body.gameObject.activeSelf)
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
                stop = new Stop(at, at + job.Curb, 0, doing: parked > Up && left > Down ? "work_stand" : null);
            }
            bool carrying = !back && loaded;
            if (worker.Bag.activeSelf != carrying) worker.Bag.SetActive(carrying);
            worker.Body.Doing = stop?.Doing;
            Stand(job, worker, at, yaw, carrying ? RobberFlags.Carrying : stop?.Flags ?? 0, stop?.Doing != null, dt);
            Listen(worker, carrying);
        }

        const float TakenIn = 3; // seconds before the truck goes that the last cone's in it

        void Stand(Job job, Worker worker, Vector3 at, float yaw, RobberFlags flags, bool stays, float dt)
        {
            var world = job.Root.TransformPoint(at);
            if (at.y < 0.5f) // and not up in the bucket
            {
                world = _street.transform.TransformPoint(_street.Traffic.Dodge(worker.Aside, _street.transform.InverseTransformPoint(world), dt, out bool leaps, body: worker.Body,
                    stays: stays, own: _street.transform.InverseTransformPoint(job.Truck.position)));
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
