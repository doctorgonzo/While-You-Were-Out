using System;
using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The neighbors, driving and on foot. Where they'd be comes from the clock, and near anybody who's playing, the server says what's held
    /// them up. (Issue 22)
    /// </summary>
    public sealed partial class StreetLife
    {
        const float HeardFor = 1.5f, DrawnWithin = 170, Notices = 5.5f, KnocksOver = 2.5f, Rams = 4;

        /// <summary>What the server last said about a car, and where that's got to on the screen.</summary>
        sealed class Heading
        {
            public OnlineHouse.DriverText Now;
            public readonly Playback Been = new Playback();
            public readonly Handover Over = new Handover();
            public bool Told; // whether the last thing the server said had it in it
            public float Heard, Late, Yaw, Shook = -10;
            public int Honks, Bumps;
            public Vector3 At;
            public bool Placed;
        }

        sealed class Walk
        {
            public OnlineHouse.WalkerText Now;
            public readonly Playback Been = new Playback();
            public bool Told;
            public float Heard, Late, Hit = -10, Soaked = -100; // the last is when your own van hit them, which the server doesn't know yet
            public int Yells;
            public Bystanders.Does Did;
            public Vector3 At, Thrown;
            public bool Placed, Dove;
        }

        readonly Dictionary<(int kind, int id), Heading> _headings = new Dictionary<(int, int), Heading>();
        readonly List<(int, int)> _oldHeadings = new List<(int, int)>();
        readonly Dictionary<int, Car> _motoring = new Dictionary<int, Car>();
        readonly Dictionary<int, Person> _folk = new Dictionary<int, Person>();
        readonly Dictionary<int, Walk> _walks = new Dictionary<int, Walk>();
        readonly List<int> _oldWalks = new List<int>();
        readonly List<Motorist> _drivers = new List<Motorist>();
        readonly List<Townsperson> _strolling = new List<Townsperson>();
        readonly ServerClock _clock = new ServerClock();
        int _clockRan;
        Motorists _motorists;
        Townsfolk _townsfolk;
        Func<int, float> _driverLate, _walkerLate;
        Camera _viewer;

        /// <summary>What your van's run into, for the server to hear about: the kind of thing, and which one.</summary>
        public readonly Queue<(int kind, int id)> Hits = new Queue<(int, int)>();

        /// <summary>How long the road's held something up, from the last time anybody said.</summary>
        public float HeldUpBy(int kind, int id) => _headings.TryGetValue((kind, id), out var on) ? on.Late : 0;

        public void Hear(OnlineHouse.TrafficText traffic)
        {
            float now = Time.unscaledTime;
            if (traffic != null)
            {
                _clock.Hear(traffic.time, Time.unscaledTimeAsDouble);
                // Whatever it doesn't mention is too far off for it to say, and goes by its timetable from now on.
                foreach (var on in _headings.Values) on.Told = false;
                foreach (var walk in _walks.Values) walk.Told = false;
            }
            foreach (var car in traffic?.cars ?? Array.Empty<OnlineHouse.DriverText>())
            {
                if (!_headings.TryGetValue((car.kind, car.id), out var on)) _headings[(car.kind, car.id)] = on = new Heading();
                if (on.Now == null) (on.Honks, on.Bumps) = (car.honks, car.bumps);
                (on.Now, on.Heard, on.Late, on.Told) = (car, now, car.late, true);
                on.Been.Hear(traffic.time, new System.Numerics.Vector2(car.x, car.z), car.yaw, car.speed);
                if (car.honks > on.Honks) Sounds.Play(HornOf(car.kind, car.id), transform.TransformPoint(At(car.x, car.z)) + Vector3.up);
                if (car.bumps > on.Bumps && now - on.Shook > 1.5f) Shake(on, At(car.x, car.z), true);
                (on.Honks, on.Bumps) = (car.honks, car.bumps);
            }
            foreach (var person in traffic?.people ?? Array.Empty<OnlineHouse.WalkerText>())
            {
                if (!_walks.TryGetValue(person.id, out var walk)) _walks[person.id] = walk = new Walk { Yells = person.yells };
                (walk.Now, walk.Heard, walk.Late, walk.Told) = (person, now, person.late, true);
                walk.Been.Hear(traffic.time, new System.Numerics.Vector2(person.x, person.z), person.yaw, person.speed);
                if (person.yells > walk.Yells)
                {
                    bool angry = person.doing is (int)Bystanders.Does.Fume or (int)Bystanders.Does.Confronts;
                    Yell(person.id, At(person.x, person.z), angry);
                    // Right in front of a burglar, and everybody should come and look.
                    if (person.doing == (int)Bystanders.Does.Confronts && person.speed < 0.5f && _folk.TryGetValue(person.id, out var shouting)) shouting.Body.Emote("emote_point");
                }
                walk.Yells = person.yells;
            }
            // They stay as late as they were, for a while, so nobody's anywhere else when you come back.
            _oldHeadings.Clear();
            foreach (var (key, on) in _headings) if (now - on.Heard > 600) _oldHeadings.Add(key);
            foreach (var key in _oldHeadings) _headings.Remove(key);
            _oldWalks.Clear();
            foreach (var (id, walk) in _walks) if (now - walk.Heard > 600) _oldWalks.Add(id);
            foreach (int id in _oldWalks) _walks.Remove(id);
        }

        /// <summary>Each make has its own. A police car's is a sedan's, and a work truck's is a pickup's.</summary>
        string HornOf(int kind, int id)
        {
            string make = kind == (int)TripKind.Patrol + 1 ? "luxury" : kind == (int)TripKind.Truck + 1 ? "pickup" : _motoring.TryGetValue(id, out var car) ? car.Make : "sports";
            return Recorded($"car_{make}_horn", "car_horn");
        }

        /// <summary>The recordings aren't in git, so a fresh copy of the project makes do.</summary>
        static string Recorded(string name, string otherwise) => Sounds.IsRecorded(name) ? name : otherwise;

        void Shake(Heading on, Vector3 at, bool hard)
        {
            on.Shook = Time.unscaledTime;
            Sounds.Play(hard ? "car_crash" : "van_bump", transform.TransformPoint(at) + Vector3.up);
        }

        void Yell(int id, Vector3 at, bool angry)
        {
            bool woman = _folk.TryGetValue(id, out var person) && person.Body.name.StartsWith("female");
            string says = !angry ? "gasp" : woman ? "yell_angry_woman" : "yell_angry_man";
            Sounds.Play(angry && !Sounds.IsRecorded(says) ? "neighbor_shout" : says, transform.TransformPoint(at) + Vector3.up * 1.6f);
        }

        /// <summary>
        /// Moves something that drives on to where it is now: where the server has it, or where the clock does if the server hasn't said
        /// lately. The server says which way it's steering, too, since that's who knows what its corners have room for.
        /// </summary>
        public (Vector3 at, Quaternion turn, float speed) Follow(int kind, int id, Vector3 at, float yaw, float speed, float dt)
        {
            if (!_headings.TryGetValue((kind, id), out var on)) _headings[(kind, id)] = on = new Heading { Heard = Time.unscaledTime };
            bool told = false;
            if (on.Told && Time.unscaledTime - on.Heard < HeardFor && on.Been.Reaches(ServerTime(dt)) && on.Been.At(ServerTime(dt), out var been, out float turned, out float went))
                (at, yaw, speed, told) = (At(been.X, been.Y), turned, went, true);
            var over = on.Over.Over(new System.Numerics.Vector2(at.x, at.z), told, dt);
            (at.x, at.z) = (over.X, over.Y);
            if (!on.Placed || Vector3.Distance(on.At, at) > SnapsPast) (on.At, on.Yaw, on.Placed) = (at, yaw, true);
            // It's even already. This only takes the edge off going over to the clock's idea of it and back.
            on.At = Vector3.Lerp(on.At, at, 1 - Mathf.Exp(-18 * dt));
            on.Yaw = Mathf.LerpAngle(on.Yaw, yaw, 1 - Mathf.Exp(-14 * dt));
            float since = Time.unscaledTime - on.Shook, rocks = since < 1.5f ? Mathf.Exp(-3.5f * since) * Mathf.Sin(since * 17) : 0;
            return (on.At, Quaternion.Euler(rocks * 2, on.Yaw, rocks * 5), speed);
        }

        /// <summary>What everybody the server's told us about is drawn at. It moves on once a frame, whoever asks first.</summary>
        double ServerTime(float dt)
        {
            if (_clockRan != Time.frameCount)
            {
                _clockRan = Time.frameCount;
                _clock.Run(Time.unscaledTimeAsDouble, dt);
            }
            return _clock.Now;
        }

        bool IsInSight(Vector3 at)
        {
            if (!_viewer || !_viewer.isActiveAndEnabled) _viewer = Camera.main;
            return !_viewer || Vector3.Distance(transform.TransformPoint(at), _viewer.transform.position) < DrawnWithin;
        }

        void ShowDrivers(DateTime town, bool dark, float dt)
        {
            if (_motorists == null || _motorists.PerSide != Patrols.PerSide) _motorists = new Motorists(Patrols.PerSide);
            _drivers.Clear();
            foreach (var one in _motorists.At(town, _driverLate ??= id => HeldUpBy((int)TripKind.Motorist + 1, id)))
            {
                var at = Road.At(one.Along, one.Left);
                if (IsInSight(At(at.X, at.Y))) _drivers.Add(one);
            }
            ShowOwners(town + PeopleAhead);
            _here.Clear();
            foreach (var one in _drivers) _here.Add(one.Id);
            foreach (int gone in Gone(_motoring))
            {
                Destroy(_motoring[gone].Root.gameObject);
                _motoring.Remove(gone);
            }
            foreach (var one in _drivers)
            {
                if (!_motoring.TryGetValue(one.Id, out var car)) _motoring[one.Id] = car = MakeMotorist(one);
                var on = Road.At(one.Along, one.Left);
                var (at, turn, speed) = Follow((int)TripKind.Motorist + 1, one.Id, At(on.X, on.Y), Road.Turned(one.Along, one.Way > 0 ? 90 : 270), one.Speed, dt);
                car.Root.SetLocalPositionAndRotation(at, turn);
                car.Headlights.enabled = dark;
                // Over from the idle to the engine pulling, as it gets going.
                float going = Mathf.Clamp01(speed / 4);
                Sounds.Fade(car.Engine, car.Idles, 1 - going, dt, 0.5f);
                Sounds.Fade(car.Driving, car.Drives, going, dt, 0.5f);
                car.Driving.pitch = Mathf.MoveTowards(car.Driving.pitch, 0.75f + 0.04f * speed + one.Id % 5 * 0.02f, dt);
            }
        }

        readonly Dictionary<int, CarIs> _ownersWere = new Dictionary<int, CarIs>();

        /// <summary>How late the road's made somebody who's driving home.</summary>
        public float LateHome(int lot) => HeldUpBy((int)TripKind.Motorist + 1, OwnersCars.ComingId(lot));

        /// <summary>The cars at the curb, which go to work with whoever they belong to. One that's on the road is drawn with the rest of the traffic. (OwnersCars)</summary>
        void ShowOwners(DateTime town)
        {
            double clock = Lives.Clock(town);
            foreach (var (car, root) in _street.Curb)
            {
                if (!root || !(car.Owner is int lot)) continue;
                var (where, going) = (CarIs.Parked, default(Motorist));
                if (_street.IsOurs(lot) && !IsKeptIn(Lives.IdOf(lot)))
                {
                    where = OwnersCars.At(car, Patrols.PerSide, clock, LateBy(Lives.IdOf(lot)), _driverLate, out going);
                    // The server goes on about it for as long as there's something in its spot, and it's next to that.
                    if (where == CarIs.Parked && _headings.TryGetValue(((int)TripKind.Motorist + 1, OwnersCars.ComingId(lot)), out var on) && on.Told && Time.unscaledTime - on.Heard < HeardFor)
                        (where, going) = (CarIs.Driving, OwnersCars.Standing(car, lot));
                }
                if (root.activeSelf != (where == CarIs.Parked)) root.SetActive(where == CarIs.Parked);
                bool sight = IsInSight(root.transform.localPosition);
                // They get in, or they get out.
                if (_ownersWere.TryGetValue(lot, out var was) && was != where && was != CarIs.Gone && where != CarIs.Gone && sight) Sounds.Play("van_door", root.transform.position + Vector3.up);
                _ownersWere[lot] = where;
                if (where != CarIs.Driving) continue;
                var at = Road.At(going.Along, going.Left);
                if (IsInSight(At(at.X, at.Y))) _drivers.Add(going);
            }
        }

        Car MakeMotorist(Motorist who)
        {
            var root = new GameObject("Neighbor's car").transform;
            root.SetParent(transform, false);
            var (wide, @long, _) = ParkedCars.SizeOf(who.Model);
            var wheels = Wheels.Add(root, wide, @long);
            (wheels.Kind, wheels.Id) = ((int)TripKind.Motorist + 1, who.Id);
            var model = HouseView.Model(who.Model);
            if (!model) model = HouseView.Model("car_parked");
            if (model) HouseView.AddModel(model, root, Vector3.zero, Color.white);
            var car = new Car { Root = root, Headlights = Headlights.Add(root, model ? model.name : "", new Vector3(wide * 0.65f, 0.65f, @long), 6, 55, 18, 20, new Color(1, 0.95f, 0.8f)) };
            car.Make = who.Model.Substring(0, who.Model.IndexOf('_'));
            string engine = car.Make == "sports" || car.Make == "luxury" ? $"car_{car.Make}" : "car_pickup";
            (car.Idles, car.Drives) = (Recorded(engine + "_idle", "van_idle"), Recorded(engine + "_drive", "van_drive"));
            (car.Engine, car.Driving) = (EngineLoop(car.Idles, root), EngineLoop(car.Drives, root));
            car.Engine.pitch = 0.97f + who.Id % 5 * 0.015f;
            return car;
        }

        static AudioSource EngineLoop(string name, Transform root)
        {
            var loop = Sounds.Loop(name, root, Vector3.up * 0.6f);
            (loop.minDistance, loop.maxDistance, loop.volume) = (3, 26, 0);
            if (loop.clip) loop.time = UnityEngine.Random.Range(0, loop.clip.length * 0.9f); // or two of them together sound like one
            loop.Play();
            return loop;
        }

        /// <summary>How far from the town's clock the people on foot are, for the first night, when it's always the same hour.</summary>
        public TimeSpan PeopleAhead { get; set; }

        /// <summary>How far behind something on the street has put somebody, from the last time anybody said.</summary>
        public float LateBy(int id) => _walks.TryGetValue(id, out var walk) ? walk.Late : 0;

        /// <summary>There's a burglar in their house, so they aren't out here, whatever time it is.</summary>
        public bool IsKeptIn(int id) => _walks.TryGetValue(id, out var walk) && walk.Told && walk.Now != null && walk.Now.doing == (int)Bystanders.Does.Indoors;

        void ShowFolk(DateTime town, float dt)
        {
            if (_townsfolk == null || _townsfolk.PerSide != Patrols.PerSide)
            {
                int side = Patrols.PerSide;
                System.Threading.Tasks.Task.Run(() => Lives.FindWays(side)); // or there'd be a hitch each time somebody goes somewhere new
                _townsfolk = new Townsfolk(Patrols.PerSide) { LivesThere = lot => _street.IsOurs(lot), CarLate = LateHome, IsThere = _street.IsNobodys };
            }
            _strolling.Clear();
            foreach (var one in _townsfolk.At(town, _walkerLate ??= LateBy))
                if (IsInSight(At(one.X, one.Z)) && !IsKeptIn(one.Id)) _strolling.Add(one);
            _here.Clear();
            foreach (var one in _strolling) _here.Add(one.Id);
            Clear(_folk);
            float now = Time.unscaledTime;
            foreach (var one in _strolling)
            {
                var person = Find(_folk, one.Id, one.Skin);
                if (!_walks.TryGetValue(one.Id, out var walk)) _walks[one.Id] = walk = new Walk { Heard = now - HeardFor - 1 };
                var (to, yaw, doing) = (At(one.X, one.Z), one.Yaw, Bystanders.Does.Walk);
                bool heard = walk.Now != null && walk.Told && now - walk.Heard < HeardFor;
                if (heard)
                {
                    doing = (Bystanders.Does)walk.Now.doing;
                    if (walk.Been.At(ServerTime(dt), out var been, out yaw, out _)) to = At(been.X, been.Y);
                }
                // Your own van's hit them, and the server hasn't had time to say so.
                bool justHit = now - walk.Hit < 1.2f && Bystanders.IsUp(doing);
                if (justHit) (doing, to, yaw) = (Bystanders.Does.Down, walk.Thrown, person.Body.transform.eulerAngles.y - _street.Turn);
                // And the same for your own trash can.
                if (now - walk.Soaked < 1.2f && Bystanders.IsUp(doing)) (doing, to) = (Bystanders.Does.Soaked, walk.At);
                walk.At = !walk.Placed || Vector3.Distance(walk.At, to) > 6 ? to : Vector3.Lerp(walk.At, to, 1 - Mathf.Exp(-8 * dt));
                walk.Placed = true;
                if (doing != walk.Did)
                {
                    if (doing == Bystanders.Does.Down && !justHit && now - walk.Hit > 3) Sounds.Play("body_fall", person.Last);
                    if (doing == Bystanders.Does.Fume) person.Body.Emote("emote_point");
                    if (doing == Bystanders.Does.Soaked) GetSoaked(person, walk, now);
                    walk.Did = doing;
                }
                person.Body.IsDirty = now - walk.Soaked < TrashCan.StaysDirty;
                AtThePhone(person, doing == Bystanders.Does.Calls);
                bool down = doing == Bystanders.Does.Down;
                Busy(person, doing == Bystanders.Does.Walk && one.Speed <= 0 ? one.Doing : null, one.Id, town);
                Show(person, walk.At, yaw, down ? RobberFlags.Down : 0, dt, IsLookingAway(one.Id, town));
                if (person.Body.IsDiving && !walk.Dove) Yell(one.Id, walk.At, true); // that was close
                walk.Dove = person.Body.IsDiving;
            }
        }

        const float Digs = 0.45f, Tosses = 1.5f, Sweeps = 0.1f, SweepsBack = 1.3f, Nods = 1, NodsAgain = 3.5f; // seconds into the animation
        const float TalksFor = 5, LaughsFor = 1.6f; // seconds, and that's how long the animations are

        /// <summary>What they're doing out there, if it isn't walking. (Errands)</summary>
        static void Busy(Person person, string doing, int id, DateTime town)
        {
            var body = person.Body;
            string had = body.Doing;
            body.Doing = doing switch
            {
                "mail" => "mail",
                "shovel" => "work_shovel",
                "water" => "work_water",
                "sweep" => "work_sweep",
                "browse" => "browse",
                "talk" => Chat(person, id, town),
                _ => null,
            };
            var at = person.Last + Vector3.up;
            float into = body.Into, was = person.Was;
            person.Was = into;
            bool Passed(float then) => had == body.Doing && was < then && into >= then;
            if (doing == "water" != person.Waters)
            {
                person.Waters = !person.Waters;
                Sounds.Play(person.Waters ? "hose_on" : "hose_off", at);
            }
            if (doing == "sweep" && (Passed(Sweeps) || Passed(SweepsBack))) Sounds.PlayVaried("broom_sweep", person.Last);
            if (body.Doing == "chat_idle" && (Passed(Nods) || Passed(NodsAgain))) Sounds.PlayVaried("neighbor_mm" + VoiceOf(body), person.Last + Vector3.up * Mouth);
            if (doing == "shovel")
            {
                body.Shovel = "snow_shovel";
                if (was < Digs && into >= Digs) Sounds.PlayVaried("shovel_dig", at, 0.6f);
                if (was < Tosses && into >= Tosses) Sounds.PlayVaried("dirt_toss", at, 0.5f);
            }
            if (doing != "talk") person.Turn = 0;
        }

        const float Mouth = 1.5f;
        static string VoiceOf(RobberBody body) => body.Skin.StartsWith("female_") ? "_b" : "_a";

        /// <summary>
        /// Two neighbors take turns, and now and then what one of them says is funny. It goes by the time and which house is whose, and they
        /// live next door to each other, so it's always one of them and never both.
        /// </summary>
        static string Chat(Person person, int id, DateTime town)
        {
            double at = town.Ticks / (double)TimeSpan.TicksPerSecond / TalksFor;
            long turn = (long)at;
            int house = Memories.LotOf(id) / 2;
            bool talks = (turn + house & 1) == 0;
            uint luck = (uint)turn * 2654435761u >> 16; // only by the turn, so it comes out the same for both of them
            bool laughs = !talks && luck % 10 < 3 && (at - turn) * TalksFor < LaughsFor;
            if (turn != person.Turn)
            {
                bool first = person.Turn == 0;
                person.Turn = turn;
                var mouth = person.Last + Vector3.up * Mouth;
                string voice = VoiceOf(person.Body);
                if (first) person.Body.Emote("emote_wave");
                // Mostly it's too far off to make out the words.
                else if (talks) Sounds.PlayVaried((luck / 10 % 8) switch { 0 => "neighbor_gossip", 1 => "neighbor_lawn", 2 => "neighbor_alarm", _ => "neighbor_talk" } + voice, mouth, pitch: 0.03f);
                else if (laughs) Sounds.PlayVaried("neighbor_laugh" + voice, mouth, pitch: 0.03f);
            }
            return talks ? "chat_talk_idle" : laughs ? "chat_laugh" : "chat_idle";
        }

        /// <summary>Whether one of the neighbors is about to walk through a spot, going by the ground.</summary>
        public bool IsSomebodyAt(Vector3 world, float within)
        {
            foreach (var person in _folk.Values)
                if (new Vector2(person.Last.x - world.x, person.Last.z - world.z).sqrMagnitude < within * within) return true;
            return false;
        }

        /// <summary>They're in, and staying in, so it doesn't matter how late they were any more. The server does the same.</summary>
        public void Forgive(int lot)
        {
            if (_walks.TryGetValue(Lives.IdOf(lot), out var walk) && !walk.Told) walk.Late = 0;
            if (_headings.TryGetValue(((int)TripKind.Motorist + 1, OwnersCars.ComingId(lot)), out var on) && !on.Told) on.Late = 0;
        }

        void GetSoaked(Person person, Walk walk, float now)
        {
            if (now - walk.Soaked > 3) walk.Soaked = now; // somebody else did it
            person.Body.ShakeOff();
        }

        /// <summary>The nearest neighbor somebody at these eyes could empty a trash can over, or 0.</summary>
        public int InReachOf(Transform eyes, float reach)
        {
            int best = 0;
            foreach (var (id, person) in _folk)
                if (_walks.TryGetValue(id, out var walk) && Bystanders.IsUp(walk.Did) && !person.Body.IsDiving && TrashCans.Reaches(eyes, person.Last, ref reach)) best = id;
            return best;
        }

        /// <summary>You've just emptied one over them. Where they are on the street.</summary>
        public Vector3 Soak(int id)
        {
            if (!_folk.TryGetValue(id, out var person) || !_walks.TryGetValue(id, out var walk)) return Vector3.zero;
            walk.Soaked = Time.unscaledTime;
            return transform.InverseTransformPoint(person.Last);
        }

        /// <summary>On the payphone, telling the police all about it.</summary>
        void AtThePhone(Person person, bool calling)
        {
            var body = person.Body;
            if (!calling) body.OnPhone = null;
            else if (body.OnPhone == null)
            {
                body.OnPhone = PhoneCord.Payphone;
                if (PhoneCord.Nearest(_street, person.Last) is { } phone) PhoneCord.Hang(body, phone.at, phone.handset == PhoneCord.Payphone);
            }
            body.Talking = calling;
        }

        const float ShovesWithin = 1.9f;

        /// <summary>Somebody right in front of these eyes who's on their way to call the police, or in the way, or 0. (Witnesses)</summary>
        public int WitnessInFrontOf(Transform eyes)
        {
            int best = 0;
            float reach = ShovesWithin;
            foreach (var (id, person) in _folk)
                if (_walks.TryGetValue(id, out var walk) && Bystanders.IsWitness(walk.Did) && Time.unscaledTime - walk.Hit > 1.2f && TrashCans.Reaches(eyes, person.Last, ref reach)) best = id;
            return best;
        }

        /// <summary>You've shoved them. They're on the ground here at once, and then everywhere else when the server's said so.</summary>
        public void Shove(int id, Vector3 from)
        {
            if (!_folk.TryGetValue(id, out var person) || !_walks.TryGetValue(id, out var walk)) return;
            var here = transform.InverseTransformPoint(person.Last);
            var way = Vector3.ProjectOnPlane(here - transform.InverseTransformPoint(from), Vector3.up).normalized;
            (walk.Hit, walk.Thrown) = (Time.unscaledTime, here + way * 0.6f);
            walk.Thrown.y = Ground;
            Sounds.Play("shove", person.Last + Vector3.up);
            Sounds.Play("body_fall", person.Last);
            Hits.Enqueue((5, id));
        }

        /// <summary>Not everybody sees a van coming. It's the same ones in every game, and somebody else a few seconds later.</summary>
        static bool IsLookingAway(int id, DateTime town)
        {
            uint luck = unchecked((uint)id * 2654435761u ^ (uint)(town.Ticks / TimeSpan.TicksPerSecond / 8) * 2246822519u);
            return (luck >> 13 & 1) == 0;
        }

        /// <summary>Whoever your van's just driven into goes down. True if there was somebody.</summary>
        public bool RunOver(Vector3 van, float yaw, float speed)
        {
            if (Mathf.Abs(speed) < KnocksOver) return false;
            bool any = false;
            var turn = Quaternion.Euler(0, yaw, 0);
            foreach (var (id, person) in _folk)
            {
                if (!_walks.TryGetValue(id, out var walk) || !Bystanders.IsUp(walk.Did) || Time.unscaledTime - walk.Hit < 6 || person.Body.IsDiving) continue;
                var here = transform.InverseTransformPoint(person.Last);
                var off = Quaternion.Inverse(turn) * (here - van);
                if (Mathf.Abs(off.x) > Parking.HalfWide + 0.25f || Mathf.Abs(off.z) > Parking.HalfLong + 0.3f) continue;
                walk.Hit = Time.unscaledTime;
                walk.Thrown = here + turn * new Vector3(Mathf.Sign(off.x) * 0.9f, 0, Mathf.Sign(speed) * 1.4f);
                walk.Thrown.y = Ground;
                Sounds.Play("van_bump", person.Last + Vector3.up);
                Sounds.Play("body_fall", person.Last);
                Sounds.Play("gasp", person.Last + Vector3.up * 1.5f);
                Hits.Enqueue((4, id));
                any = true;
            }
            return any;
        }

        /// <summary>Your van's hit this one. It rocks, and there's a crunch. False if it's nothing the server would know about.</summary>
        public bool Rammed(Wheels what, float speed)
        {
            if (what.Kind == 0 || !_headings.TryGetValue((what.Kind, what.Id), out var on) || on.Now == null) return false;
            if (Time.unscaledTime - on.Shook < 1.2f) return true;
            Shake(on, transform.InverseTransformPoint(what.transform.position), Mathf.Abs(speed) >= Rams);
            Hits.Enqueue((what.Kind, what.Id));
            return true;
        }
    }
}
