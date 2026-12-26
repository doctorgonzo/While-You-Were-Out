using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>The people on the street who aren't players: police on their rounds, and kids out playing. Where they are comes from the clock.</summary>
    public sealed partial class StreetLife : MonoBehaviour
    {
        const float Ground = -0.03f, Stride = 1.5f;

        sealed class Person
        {
            public RobberBody Body;
            public Vector3 Last;
            public float StrideLeft;
            public bool Moving, Cuffed;
            public readonly Sidestep Aside = new Sidestep();
            public int With; // whoever they're out with, or 0
            public float Was, Says; // how far they were into what they're doing, and when they next say something with their hands
        }

        sealed class Car
        {
            public Transform Root;
            public FlashingLights Lights;
            public Light Headlights; // turn this one on or off, and the one on the other side goes with it
            public GameObject RoofLight;
            public AudioSource Engine, Driving; // most have the one, for both
            public string Make, Idles, Drives; // sports, luxury, or pickup, for a neighbor's, and what its two engine sounds are called
            public Person Out; // the one who was driving, once they've seen something
        }

        readonly Dictionary<int, Person> _officers = new Dictionary<int, Person>(), _kids = new Dictionary<int, Person>();
        readonly Dictionary<int, DogBody> _dogs = new Dictionary<int, DogBody>();
        readonly List<Sidestep> _robbers = new List<Sidestep>();
        readonly Dictionary<int, (Sidestep aside, Vector3 at)> _heeling = new Dictionary<int, (Sidestep, Vector3)>(); // and where each would be without any vans
        readonly Dictionary<int, Car> _cars = new Dictionary<int, Car>();
        Neighborhood _street;

        public Patrols Patrols { get; private set; }
        public Kids Kids { get; private set; }

        public static StreetLife Open(Neighborhood street, int perSide)
        {
            var life = new GameObject("Street life").AddComponent<StreetLife>();
            life.transform.SetParent(street.transform, false);
            life._street = street;
            life.Patrols = new Patrols(perSide);
            life.Kids = new Kids(perSide);
            return life;
        }

        // Officers a break-in held up: they carry on from where they were, and walk a little quicker until they're back on time. (Issue 13)
        readonly Dictionary<int, float> _late = new Dictionary<int, float>();
        const float CatchUp = 0.35f; // seconds of their round made up each second

        /// <summary>The break-in's over, and whoever it held up is still that far behind.</summary>
        public void HeldUp(IReadOnlyDictionary<int, float> late)
        {
            _late.Clear();
            foreach (var (id, seconds) in late) if (seconds > 0) _late[id] = seconds;
        }

        // Officers who've seen somebody with a can of spray paint, as the server has them. (0.8.10)
        sealed class Chase
        {
            public OnlineHouse.ChaseText Now;
            public Vector3 At;
            public float Yaw, Heard;
            public bool Shouted;
        }

        readonly Dictionary<int, Chase> _chases = new Dictionary<int, Chase>();

        // Whoever they're looking at, and how far behind that's put them. It's let in gently, so a car slows down and doesn't jump back.
        sealed class Look
        {
            public Vector3 At;
            public float Late, Heard;
        }

        readonly Dictionary<int, Look> _looks = new Dictionary<int, Look>();
        int[] _parked = Array.Empty<int>();

        /// <summary>The houses with somebody sitting in a car across from them.</summary>
        public void Park(int[] lots)
        {
            lots ??= Array.Empty<int>();
            if (lots.SequenceEqual(_parked)) return;
            _parked = lots;
            Patrols.Parked = lots.Where(l => l >= 0 && l < Patrols.PerSide * 2).Select(Suspicion.Across).ToArray();
        }

        // Whoever an operator's put out here to try things on.
        List<Extra> _extras = new List<Extra>();
        readonly Dictionary<int, DogBody> _strays = new Dictionary<int, DogBody>();

        public void Hear(OnlineHouse.ExtraText[] extras)
        {
            extras ??= Array.Empty<OnlineHouse.ExtraText>();
            if (extras.Length == _extras.Count && extras.Select(e => e.id).SequenceEqual(_extras.Select(e => e.Id))) return;
            _extras = extras.Select(e => new Extra { Id = e.id, What = e.what, Skin = e.skin, Kind = (PatrolKind)e.kind, HasDog = e.dog, Walks = e.walks, X = e.x, Z = e.z, Yaw = e.yaw }).ToList();
            Patrols.Extras = _extras.Where(e => e.What == Extra.Cop).Select(e => e.AsOfficer).ToArray();
        }

        void ShowStrays(DateTime town, float dt)
        {
            _here.Clear();
            foreach (var extra in _extras)
                if (extra.What == Extra.Dog) _here.Add(extra.Id);
            foreach (int gone in Gone(_strays))
            {
                Destroy(_strays[gone].gameObject);
                _strays.Remove(gone);
            }
            foreach (var extra in _extras)
            {
                if (extra.What != Extra.Dog) continue;
                if (!_strays.TryGetValue(extra.Id, out var dog)) _strays[extra.Id] = dog = DogBody.Make(extra.Skin, transform);
                var (at, yaw, speed) = extra.At(town);
                dog.Show(At(at.X, at.Y), yaw, speed > 0 ? DogMode.Walking : DogMode.Sitting, dt);
            }
        }

        HashSet<int> _called = new HashSet<int>();

        /// <summary>Who's left their round to answer a call, and which streets get more of them. (docs/plan-cops.md)</summary>
        public void Hear(int[] called, string[] trouble)
        {
            _called = new HashSet<int>(called ?? Array.Empty<int>());
            Patrols.IsCalled = id => _called.Contains(id);
            var streets = new List<(long, string)>();
            foreach (string line in trouble ?? Array.Empty<string>())
                if (line.Split(' ') is { Length: 2 } words && long.TryParse(words[0], out long shift)) streets.Add((shift, words[1]));
            Patrols.HearTrouble(streets);
        }

        /// <summary>The police dog in reach of somebody standing here, or 0. Only one that's out walking, and not while its officer's after anybody. (Issue 78)</summary>
        public int DogInReach(Vector3 feet)
        {
            if (_inJob) return 0;
            foreach (var officer in _police)
                if (officer.HasDog && officer.Kind == PatrolKind.OnFoot && !_chases.ContainsKey(officer.Id) && _dogs.TryGetValue(officer.Id, out var dog) && Vector3.Distance(dog.transform.position, feet) < DogOutside.Reach) return officer.Id;
            return 0;
        }

        /// <summary>The top of its head, about.</summary>
        public Vector3 HeadOf(int officer) => _dogs.TryGetValue(officer, out var dog) ? dog.Head : Vector3.zero;

        int _held;
        float _heldAt;

        /// <summary>You've got a hand on its dog, so this one waits. The server has them wait too, and this is so that you don't see it happen late.</summary>
        public void Hold(int officer) => (_held, _heldAt) = (officer, Time.unscaledTime);

        /// <summary>One of them's close enough to say something, on foot or out of a car window.</summary>
        public bool IsNearCop(Vector3 world, float meters)
        {
            foreach (var officer in _police)
                if (Vector3.Distance(transform.TransformPoint(At(officer.X, officer.Z)), world) < meters) return true;
            return false;
        }

        public void Hear(OnlineHouse.ChaseText[] cops)
        {
            foreach (var cop in cops)
            {
                if (cop.watching)
                {
                    if (!_looks.TryGetValue(cop.id, out var look)) _looks[cop.id] = look = new Look();
                    (look.At, look.Late, look.Heard) = (At(cop.lookX, cop.lookZ), cop.late, Time.unscaledTime);
                }
                else _looks.Remove(cop.id);
                if (cop.watching && !cop.chasing && !_chases.ContainsKey(cop.id)) continue;
                // Whoever a break-in held up is this game's own business, and may be later still.
                if (cop.late > 0 && (!_late.TryGetValue(cop.id, out float late) || late < cop.late - 0.5f || _chases.ContainsKey(cop.id))) _late[cop.id] = cop.late;
                if (!cop.chasing) continue;
                if (!_chases.TryGetValue(cop.id, out var chase)) _chases[cop.id] = chase = new Chase { At = At(cop.x, cop.z) + Vector3.up * cop.y, Yaw = cop.yaw };
                (chase.Now, chase.Heard) = (cop, Time.unscaledTime);
            }
            foreach (int id in _chases.Keys.ToList())
                if (!Array.Exists(cops, c => c.id == id && c.chasing) || Time.unscaledTime - _chases[id].Heard > 3) _chases.Remove(id);
            foreach (int id in _looks.Keys.ToList())
                if (!Array.Exists(cops, c => c.id == id)) _looks.Remove(id);
        }

        // Whoever's off their round at somebody else's break-in, which is where they're shown instead. (docs/plan-cops.md)
        readonly HashSet<int> _away = new HashSet<int>();
        float _awayHeard;

        /// <summary>Stands still through a bad connection, like everybody else out there does, so they're never at the break-in and on their round at once.</summary>
        float Told => _street.Passersby ? _street.Passersby.News.Now : Time.unscaledTime;

        public void Away(OnlineHouse.PoliceText[] police)
        {
            _away.Clear();
            _awayHeard = Told;
            foreach (var at in police ?? Array.Empty<OnlineHouse.PoliceText>()) if (at.round != 0) _away.Add(at.round);
        }

        BreakIn.CopMind _beatWas = BreakIn.CopMind.Gone;

        /// <summary>Where the house that's being robbed stands, which is the one you're in.</summary>
        HouseFrame JobFrame => _street.Within is { } lot ? lot.Frame : default;

        /// <summary>One who was going by, after you: wherever the break-in has them, with their car left where they got out of it.</summary>
        void ShowBeat(Officer officer, BreakIn job, bool dark, float dt)
        {
            var cop = job.Cops[BreakIn.Beat];
            var mode = (CopMode)cop.State;
            var person = ShowOnFoot(officer, JobFrame.InWorld(cop.Position) + Vector3.up * job.JumpOf(BreakIn.Beat), JobFrame.WorldYaw(cop.Yaw), PoliceCar.Doing(mode), At(officer.X, officer.Z), officer.Heading,
                dark || job.House.IsInside(cop.Position), dt, mode == CopMode.Down);
            var mind = job.CopThinks[BreakIn.Beat];
            if (mind != _beatWas && mind is BreakIn.CopMind.Waiting or BreakIn.CopMind.Lost) Sounds.Play("police_radio", person.Last + Vector3.up * 1.4f);
            _beatWas = mind;
            if (mode != CopMode.Cuffing || !job.Over || person.Cuffed) return;
            person.Cuffed = true;
            Sounds.PlayFlat("handcuffs", 1.4f);
        }

        /// <summary>Not after anybody, only coming along behind them: an officer like any other, somewhere else than on their round. (docs/plan-cops.md)</summary>
        Officer Behind(Officer officer, Chase chase, bool dark, float dt)
        {
            var at = Follow(chase, dt);
            chase.Shouted = false; // that's still to come
            (officer.X, officer.Z, officer.Yaw, officer.Heading, officer.Speed) = (at.x, at.z, chase.Yaw, chase.Yaw, chase.Now.speed);
            officer.Doing = dark && chase.Now.speed == 0 && chase.Now.watching ? "flashlight_aim" : null;
            return officer;
        }

        /// <summary>Where one of them's got to, easing along between one piece of news and the next.</summary>
        Vector3 Follow(Chase chase, float dt)
        {
            var to = At(chase.Now.x, chase.Now.z) + Vector3.up * chase.Now.y;
            chase.At = Vector3.Distance(chase.At, to) > 6 ? to : Vector3.Lerp(chase.At, to, 1 - Mathf.Exp(-8 * dt));
            chase.Yaw = Mathf.LerpAngle(chase.Yaw, chase.Now.yaw, 1 - Mathf.Exp(-10 * dt));
            if (!chase.Shouted && chase.Now.after != 0)
            {
                chase.Shouted = true;
                Sounds.Play("police_radio", transform.TransformPoint(chase.At) + Vector3.up * 1.4f);
                foreach (int id in JailRound.Both) if (_chases.TryGetValue(id, out var inside) && inside == chase) Sounds.Play("hall_stop" + JailRound.VoiceOf(id), transform.TransformPoint(chase.At) + Vector3.up * 1.6f);
            }
            return chase.At;
        }

        /// <summary>Moves everyone on to where they are now. During a break-in, the police are wherever it says they are.</summary>
        public void Run(DateTime town, BreakIn job, bool dark, float dt)
        {
            RunPursuit(dark, dt);
            if (_street.Station) _street.Station.RunLaundry(_street.Laundry, town, dt);
            _inJob = job != null;
            Headlights.Dark = dark;
            // People out front go around whoever's on a job, the same as anybody else who's playing.
            if (job != null)
                for (int i = 0; i < job.Robbers.Count; i++)
                {
                    if (i == _robbers.Count) _robbers.Add(new Sidestep());
                    if (!job.Robbers[i].Left) _street.Traffic.Stand(_robbers[i], JobFrame.InWorld(job.States[job.Robbers[i].Id].Position), Traffic.Grownup);
                }
            if (job == null && _late.Count > 0)
                foreach (int id in _late.Keys.ToList())
                    if (!_looks.ContainsKey(id) && !(id == _held && Time.unscaledTime - _heldAt < 1) && (_late[id] -= CatchUp * dt) <= 0) _late.Remove(id);
            if (job == null)
                foreach (var (id, look) in _looks)
                {
                    if (_chases.ContainsKey(id) || Time.unscaledTime - look.Heard > 3) continue;
                    float late = _late.TryGetValue(id, out float so) ? so : 0;
                    if (look.Late > late) _late[id] = Mathf.Lerp(late, look.Late, 1 - Mathf.Exp(-4 * dt));
                }
            if (job == null && _held != 0 && Time.unscaledTime - _heldAt < 0.2f) _late[_held] = (_late.TryGetValue(_held, out float held) ? held : 0) + dt;
            if (Told - _awayHeard > 3) _away.Clear();
            if (job == null) foreach (int id in _away) _late[id] = (_late.TryGetValue(id, out float late) ? late : 0) + dt;
            if (job is not { BeatOut: true }) _beatWas = BreakIn.CopMind.Gone;
            var police = _police;
            police.Clear();
            if (job != null) police.AddRange(job.Officers);
            else
            {
                police.AddRange(Patrols.At(town, _howLate ??= id => (_late.TryGetValue(id, out float late) ? late : 0) + HeldUpBy((int)TripKind.Patrol + 1, id)));
                if (_street.Station && _street.Station.IsNear)
                    foreach (int id in JailRound.Both)
                    {
                        var cop = JailRound.At(id, town, _howLate(id), _street.Station.Noise);
                        police.Add(cop);
                        if (!_chases.ContainsKey(id)) _street.Station.HearSteps(cop);
                    }
                if (_away.Count > 0) police.RemoveAll(o => o.Kind == PatrolKind.OnFoot && _away.Contains(o.Id));
            }
            if (job == null)
                for (int i = 0; i < police.Count; i++)
                    if (_chases.TryGetValue(police[i].Id, out var calm) && calm.Now.calm) police[i] = Behind(police[i], calm, dark, dt);
            _here.Clear();
            foreach (var o in police) if (o.Kind == PatrolKind.OnFoot) _here.Add(o.Id);
            Clear(_officers);
            _here.Clear();
            foreach (var o in police) if (o.Kind != PatrolKind.OnFoot) _here.Add(o.Id);
            foreach (int gone in Gone(_cars))
            {
                Destroy(_cars[gone].Root.gameObject);
                if (_cars[gone].Out != null) Destroy(_cars[gone].Out.Body.gameObject);
                _cars.Remove(gone);
            }
            foreach (var officer in police)
            {
                bool caught = job?.CaughtBy is { } by && by.Id == officer.Id;
                var them = job != null ? JobFrame.InWorld(job.States[job.Me.Id].Position) : Vector3.zero; // whoever they've caught
                if (job == null && _chases.TryGetValue(officer.Id, out var chase) && !chase.Now.calm)
                {
                    ShowChase(officer, chase, dark, dt);
                    continue;
                }
                if (job is { BeatOut: true } && job.ChasedBy?.Id == officer.Id)
                {
                    ShowBeat(officer, job, dark, dt);
                    continue;
                }
                if (officer.Kind == PatrolKind.OnFoot) ShowOfficer(_officers, officer, At(officer.X, officer.Z), caught ? them : (Vector3?)null, dark, dt);
                else ShowCar(officer, caught ? them : (Vector3?)null, dark, dt);
            }

            _here.Clear();
            foreach (var o in police) if (o.HasDog) _here.Add(o.Id);
            foreach (int gone in Gone(_dogs))
            {
                Destroy(_dogs[gone].gameObject);
                _dogs.Remove(gone);
                _heeling.Remove(gone);
                _paces.Remove(gone);
            }
            foreach (var officer in police)
                if (officer.HasDog) ShowDog(officer, job, dt);

            ShowDrivers(town, dark, dt);
            ShowFolk(town + PeopleAhead, dt);

            var kids = _out;
            kids.Clear();
            kids.AddRange(Kids.At(town));
            int real = kids.Count;
            foreach (var extra in _extras)
                if (extra.What == Extra.Person)
                {
                    var (at, yaw, speed) = extra.At(town);
                    kids.Add(new Kid { Id = extra.Id, Skin = extra.Skin, X = at.X, Z = at.Y, Yaw = yaw, Speed = speed });
                }
            ShowStrays(town, dt);
            _here.Clear();
            foreach (var kid in kids) _here.Add(kid.Id);
            Clear(_kids);
            foreach (var kid in kids)
            {
                var person = Find(_kids, kid.Id, kid.Skin);
                if (!Extra.Is(kid.Id)) person.With = int.MinValue / 2 + (kid.Id >> 2); // the bunch they came with
                Show(person, At(kid.X, kid.Z), kid.Yaw, 0, dt);
                // They've caught up with each other.
                if (person.Moving && kid.Speed == 0 && real > 1 && !Extra.Is(kid.Id) && kid.Id % 2 == 0) Sounds.Play("kid_laugh", person.Last + Vector3.up);
                person.Moving = kid.Speed > 0;
            }
        }

        readonly Dictionary<int, (Vector3 at, float pace)> _paces = new Dictionary<int, (Vector3, float)>();

        /// <summary>Walking next to whoever it works with, until it's let go.</summary>
        void ShowDog(Officer officer, BreakIn job, float dt)
        {
            if (!_dogs.TryGetValue(officer.Id, out var dog)) _dogs[officer.Id] = dog = DogBody.Make(officer.Id % 3 == 0 ? "k9_shepherd_police_black" : "k9_shepherd_police", transform);
            if (job?.LetGoBy is { } by && by.Id == officer.Id)
            {
                dog.Show(JobFrame.InWorld(job.LooseDog.Position), JobFrame.WorldYaw(job.LooseDog.Yaw), (DogMode)job.LooseDog.State, dt);
                return;
            }
            var beside = At(officer.X, officer.Z) + Quaternion.Euler(0, officer.Yaw, 0) * new Vector3(-0.6f, 0, 0.25f);
            // It takes a moment to come around with them when they turn.
            var (aside, now) = _heeling.TryGetValue(officer.Id, out var heels) ? heels : (new Sidestep(), dog.transform.localPosition);
            float away = Vector3.Distance(now, beside);
            var at = away > 3 ? beside : Vector3.MoveTowards(now, beside, dt * (officer.Speed > 0 ? officer.Speed + 0.4f : 1.2f));
            // Somebody who's been stopped still says they're walking, so it goes by whether they've got anywhere.
            var (stood, pace) = _paces.TryGetValue(officer.Id, out var paced) ? paced : (beside, officer.Speed);
            pace = Mathf.Lerp(pace, dt > 0 ? Vector3.Distance(stood, beside) / dt : 0, 1 - Mathf.Exp(-6 * dt));
            _paces[officer.Id] = (beside, pace);
            bool moving = officer.Speed > 0 && pace > 0.2f || away > 0.05f;
            dog.Happy = officer.Id == _held && Time.unscaledTime - _heldAt < 0.3f; // it doesn't mind at all
            var way = beside - now;
            float yaw = officer.Speed > 0 || away < 0.05f ? officer.Yaw : Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
            _heeling[officer.Id] = (aside, at);
            at = _street.Traffic.Dodge(aside, at, dt, out bool leaps, null, with: _officers.TryGetValue(officer.Id, out var handler) ? handler.Aside.Id : 0, heels: true);
            moving |= leaps;
            dog.Show(at, away > 3 ? yaw : Mathf.MoveTowardsAngle(dog.transform.localEulerAngles.y, yaw, 240 * dt), moving ? DogMode.Walking : DogMode.Sitting, dt);
        }

        static Vector3 At(float x, float z) => new Vector3(x, Ground, z);

        // Used again every frame, instead of making new ones.
        readonly List<Officer> _police = new List<Officer>();
        readonly List<Kid> _out = new List<Kid>();
        readonly HashSet<int> _here = new HashSet<int>();
        readonly List<int> _gone = new List<int>();
        Func<int, float> _howLate;
        bool _inJob; // where the police are is the break-in's business, and not the traffic's

        /// <summary>Which of these aren't here any more. It's the same list each time.</summary>
        List<int> Gone<T>(Dictionary<int, T> had)
        {
            _gone.Clear();
            foreach (var one in had)
                if (!_here.Contains(one.Key)) _gone.Add(one.Key);
            return _gone;
        }

        void Clear(Dictionary<int, Person> people)
        {
            foreach (int gone in Gone(people))
            {
                Destroy(people[gone].Body.gameObject);
                people.Remove(gone);
            }
        }

        Person Find(Dictionary<int, Person> people, int id, string skin) => people.TryGetValue(id, out var person) ? person : people[id] = Make(skin);

        Person Make(string skin)
        {
            var body = new GameObject(skin).AddComponent<RobberBody>();
            body.transform.SetParent(transform, false);
            body.Build(skin);
            body.EmptyHanded = true;
            body.gameObject.SetActive(true);
            return new Person { Body = body };
        }

        void Show(Person person, Vector3 at, float yaw, RobberFlags flags, float dt, bool blind = false, bool busy = false)
        {
            // Out from under any van. Somebody holding on to you, or flat on the ground, stays put.
            if ((flags & RobberFlags.Down) == 0 && person.Body.Doing is not ("shove" or "freeze_point"))
            {
                at = _street.Traffic.Dodge(person.Aside, at, dt, out bool leaps, person.Body.Size < 1 ? "kid_laugh" : "gasp", person.Body, person.With, stays: busy, unseen: blind ? Notices : float.MaxValue);
                if (leaps) flags |= RobberFlags.Airborne;
            }
            else _street.Traffic.Stand(person.Aside, at, Traffic.Grownup);
            var world = transform.TransformPoint(at);
            // Over a picket fence, if that's where they're running.
            if (_street.LotAt(at) is { House: { } house } lot)
            {
                var (before, here) = (transform.InverseTransformPoint(person.Last), Road.InLot(_street.NumberOf(lot), at.x, at.z));
                world += Vector3.up * Fence.HopAt(house, here, here - Road.InLot(_street.NumberOf(lot), before.x, before.z));
            }
            person.Body.Show(new EntityState { Position = world.ToRules(), Yaw = yaw + _street.Turn, Pitch = 16, State = (int)flags }, dt); // looking where they're going
            float moved = Vector3.Distance(world, person.Last);
            person.Last = world;
            if (moved > 1 || (flags & RobberFlags.Airborne) != 0 || person.Body.IsDiving) return;
            person.StrideLeft -= moved;
            if (person.StrideLeft > 0) return;
            person.StrideLeft = Stride * person.Body.Size;
            Sounds.Play(RobberPlayer.Underfoot(world), world, person.Body.Size < 1 ? 0.4f : 1);
        }

        void ShowOfficer(Dictionary<int, Person> people, Officer officer, Vector3 at, Vector3? caught, bool dark, float dt)
        {
            bool isNew = !people.ContainsKey(officer.Id);
            var person = Find(people, officer.Id, officer.Skin);
            ShowOfficer(person, officer, at, caught, dark, dt);
            string was = person.Body.name;
            string doing = officer.Doing ?? "";
            person.Body.name = doing;
            if (!isNew && was != doing && doing == "radio_talk") Sounds.Play("police_radio", person.Last + Vector3.up * 1.4f);
        }

        void ShowOfficer(Person person, Officer officer, Vector3 at, Vector3? caught, bool dark, float dt)
        {
            person.Body.Doing = caught != null ? "freeze_point" : officer.Doing == "flashlight_aim" && !dark ? null : officer.Doing;
            if (caught != null && !person.Cuffed)
            {
                person.Cuffed = true;
                Sounds.PlayFlat("handcuffs", 1.4f);
            }
            // Their eyes stay on you while the rest of them walks on by.
            person.Body.LookingAt = caught == null && _looks.TryGetValue(officer.Id, out var look) ? transform.TransformPoint(look.At) : (Vector3?)null;
            float yaw = caught is { } them ? Mathf.Atan2(them.x - at.x, them.z - at.z) * Mathf.Rad2Deg : officer.Yaw;
            Show(person, at, yaw, dark ? RobberFlags.Light : 0, dt, busy: officer.Speed > 2); // nobody running after somebody steps around them
        }

        void ShowCar(Officer officer, Vector3? caught, bool dark, float dt)
        {
            bool marked = officer.Kind == PatrolKind.Car;
            if (!_cars.TryGetValue(officer.Id, out var car)) _cars[officer.Id] = car = MakeCar(marked, officer.Id);
            var at = At(officer.X, officer.Z);
            // It's only whoever's driving who turns to look.
            float yaw = officer.Heading;
            var turn = Quaternion.Euler(0, yaw, 0);
            if (caught == null && !_inJob && officer.Id >= 0) (at, turn, _) = Follow((int)TripKind.Patrol + 1, officer.Id, at, yaw, officer.Speed, dt);
            car.Root.SetLocalPositionAndRotation(at, turn);
            car.Lights.On = caught != null;
            car.Headlights.enabled = dark;
            if (car.RoofLight) car.RoofLight.SetActive(caught != null);
            if (caught == null)
            {
                if (car.Out != null)
                {
                    // Back behind the wheel.
                    Destroy(car.Out.Body.gameObject);
                    car.Out = null;
                }
                return;
            }
            car.Out ??= Make(officer.Skin);
            var right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
            var beside = at + right * (Mathf.Sign(Vector3.Dot(caught.Value - at, right)) * 1.5f);
            ShowOfficer(car.Out, officer, beside, caught, dark, dt);
        }

        /// <summary>On foot after somebody, with the car, if they came in one, left where they got out of it with its lights going.</summary>
        void ShowChase(Officer officer, Chase chase, bool dark, float dt)
        {
            var at = Follow(chase, dt);
            ShowOnFoot(officer, at, chase.Yaw, chase.Now.caught ? "freeze_point" : null, At(chase.Now.leftX, chase.Now.leftZ), chase.Now.heading, dark, dt);
        }

        Person ShowOnFoot(Officer officer, Vector3 at, float yaw, string doing, Vector3 left, float heading, bool dark, float dt, bool down = false)
        {
            Person person;
            if (officer.Kind == PatrolKind.OnFoot) person = Find(_officers, officer.Id, officer.Skin);
            else
            {
                if (!_cars.TryGetValue(officer.Id, out var car)) _cars[officer.Id] = car = MakeCar(officer.Kind == PatrolKind.Car, officer.Id);
                car.Root.SetLocalPositionAndRotation(left, Quaternion.Euler(0, heading, 0));
                (car.Lights.On, car.Headlights.enabled) = (true, dark);
                if (car.RoofLight) car.RoofLight.SetActive(true);
                person = car.Out ??= Make(officer.Skin);
                if (!person.Body.gameObject.activeSelf) person.Body.gameObject.SetActive(true);
            }
            person.Body.Doing = doing;
            person.Body.LookingAt = null;
            Show(person, at, yaw, down ? RobberFlags.Down : dark ? RobberFlags.Light : 0, dt, busy: true);
            return person;
        }

        Car MakeCar(bool marked, int patrol = 0)
        {
            var root = new GameObject(marked ? "Police car" : "Unmarked car").transform;
            root.SetParent(transform, false);
            var wheels = Wheels.Add(root);
            if (patrol > 0) (wheels.Kind, wheels.Id) = ((int)TripKind.Patrol + 1, patrol);
            var model = HouseView.Model(marked ? "police_car" : "unmarked_car");
            if (!model) model = HouseView.Model("car_parked");
            var car = new Car { Root = root };
            if (model)
            {
                var copy = HouseView.AddModel(model, root, Vector3.zero, Color.white);
                car.RoofLight = copy.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "unmarked_car_roof_light")?.gameObject;
            }
            car.Lights = FlashingLights.Add(root, marked ? "police_car" : "unmarked_car");
            car.Headlights = Headlights.Add(root, model ? model.name : "", new Vector3(0.6f, 0.64f, 2.38f), 6, 58, 22, 23, new Color(1, 0.95f, 0.8f));
            car.Engine = Sounds.Loop("van_idle", root, Vector3.up * 0.6f);
            (car.Engine.minDistance, car.Engine.maxDistance, car.Engine.pitch) = (3, 28, 1.25f);
            car.Engine.Play();
            return car; // nobody could see in to tell who's driving
        }
    }
}
