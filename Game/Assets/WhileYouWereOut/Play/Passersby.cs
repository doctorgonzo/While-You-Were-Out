using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The other people on your street, and their vans. Tells the server where you are several times a second, and
    /// shows everyone else a moment behind, so that they move smoothly however unevenly the news arrives.
    /// </summary>
    public sealed partial class Passersby : MonoBehaviour
    {
        const float SendEvery = 0.1f, LookEvery = 0.4f, GoneAfter = 3;
        const string OnFoot = "foot", Indoors = "in";
        public const string Driving = "van", Riding = "ride";

        /// <summary>In their own house, a crewmate's, or a shop, where they can be seen if somebody's looking in.</summary>
        public const string AtHome = "home";

        sealed class Person
        {
            public readonly List<Spot> Heard = new List<Spot>();
            public RobberBody Body;
            public Transform Van;
            public string VanSkin;
            public Light Headlights;
            public Collider VanSolid;
            public Drone Drone;
            public AudioSource Engine;
            public VanRadio Radio;
            public double Clock; // theirs, as far as we've shown
            public float LastHeard, VanStill, StrideLeft;
            public (Vector3 at, float yaw, string skin) VanGoes; // where it's meant to be, though it may be waiting to go
            public float VanWaits; // seconds
            public int Dumped = -1; // how many trash cans they've had emptied on them, last we heard
            public bool Flashing; // their camera flash, last we heard
            public Vector3 Feet;
            public Spot Now; // what they're shown doing, which is a little behind the last we heard
            public HandedOver Handed; // while their van's coming over from a job you were both on
            public bool Waits; // for their seat in a police car to be filled
            public Climb Climb; // on their way into a seat, or out of one
            public (Transform car, int seat, bool isPolice)? Sat; // where they're sitting, or getting to
            public bool OnJob; // somebody else's break-in is drawing them
            public string Name; // only operators are told, and crewmates
            public bool Mate;
        }

        readonly Dictionary<int, Person> _people = new Dictionary<int, Person>();

        /// <summary>Adds where everybody who's on foot is standing.</summary>
        public void AddFeet(List<Vector3> to)
        {
            foreach (var person in _people.Values)
                if (person.OnJob || person.Body && person.Body.gameObject.activeInHierarchy) to.Add(person.Feet);
        }
        Neighborhood _street;
        Bodies _bodies;
        OnlineHouse _home;
        Online _watching; // from the menu, where nobody's told you're there
        float Behind => _watching != null ? 0.9f : 0.25f;
        float _wait;
        bool _asking, _fetching;

        /// <summary>What everybody the server tells you about is timed by, so that they aren't gone when it's only your connection that is.</summary>
        public NewsClock News { get; } = new NewsClock();

        /// <summary>You, or null while you're in a house and only your van can be seen.</summary>
        public StreetPlayer You { get; set; }
        public bool Dark { get; set; }

        /// <summary>You're robbing a house, which has the crew van outside it already.</summary>
        public bool OnJob { get; set; }
        public int Count => _people.Count;

        /// <summary>Everybody else in your crew, wherever they are, and what color it is. Null until the server's said.</summary>
        public OnlineHouse.MateText[] Mates { get; private set; }
        public int CrewColor { get; private set; }

        /// <summary>Who leads your crew, or null if that's you or you aren't in one.</summary>
        public OnlineHouse.MateText Leader => Mates?.FirstOrDefault(m => m.leads);

        /// <summary>The seat of the crew van the server has you in, or 0.</summary>
        public int Seat { get; private set; }

        /// <summary>Seconds left for a leader who's driven off from a job to go back, 0 if they haven't, or -1 for a moment after it's called off.</summary>
        public int Leash { get; private set; }

        /// <summary>The leader's at the wheel of the crew's van, wherever they are.</summary>
        public bool LeaderDrives => LeadersPerson is { } person && person.Heard[person.Heard.Count - 1].how == Driving;

        /// <summary>The crew's van isn't outside the house any more, so the leader's own is the one to look at. (VanOnJob)</summary>
        public bool VanAway { get; set; }

        /// <summary>The seat of it you're in on a job, or 0.</summary>
        public int JobSeat { get; set; }

        /// <summary>The rest of the crew who are in it and on the job with you, and what they've got on. Nobody else says that they're there.</summary>
        public readonly List<(int seat, string skin)> JobRiders = new List<(int, string)>();

        /// <summary>What's on in the van you're driving away from one, or -1.</summary>
        public int JobRadio { get; set; } = -1;

        /// <summary>Changes when a crewmate's unloaded the van and you've been paid your cut.</summary>
        public int Paid { get; private set; }

        /// <summary>A patrol's caught you with a can of paint, and fined you for it. (0.8.10)</summary>
        public Action Busted;
        int _fined = -1;

        /// <summary>The police are after your van, or the one you're in, and whether any of them can see it.</summary>
        public bool Wanted { get; private set; }
        public bool InTheirSight { get; private set; }

        /// <summary>The cell you're in at the jail, or null.</summary>
        public OnlineHouse.CellText Cell { get; private set; }

        /// <summary>The cops walking people in and out of the jail.</summary>
        public JailEscorts Escorts => _escorts ? _escorts : _escorts = JailEscorts.Open(transform, _street);
        JailEscorts _escorts;

        /// <summary>The police car you're in the back of, on the way there, or 0.</summary>
        public int InCopCar { get; private set; }

        /// <summary>The police car that's on its way to pick you up, and where you're standing in cuffs till it's there. Null if there isn't one.</summary>
        public OnlineHouse.InCarText Sent { get; private set; }

        /// <summary>You've had that ride, whether or not you were looking, so there's no other one to come before the cell.</summary>
        public bool HadRide { get; private set; }

        /// <summary>The laundry you're hiding in at the jail, or null.</summary>
        public OnlineHouse.HidingText Hiding { get; private set; }

        /// <summary>You were in it already when the street opened, so you've quit and come back.</summary>
        public bool CellAtFirst { get; private set; }
        bool _toldOnce;

        /// <summary>What's become of that: "on" when it starts, and then "lost", "van" or "busted".</summary>
        public Action<string> Chased;
        int _chased = -1;

        void HearChase(OnlineHouse.WantedText chase)
        {
            bool was = Wanted;
            (Wanted, InTheirSight) = (chase?.on == true, chase?.seen == true);
            if (Wanted && !was) Chased?.Invoke("on");
            int n = chase?.n ?? 0;
            if (_chased >= 0 && n > _chased) Chased?.Invoke(chase.how);
            _chased = n;
        }

        /// <summary>The server's moved your van: home, or to where the crew's is, which is yours now if the second's true.</summary>
        public Action<StreetPlayer.Pose, bool> VanPut;
        static int _moves; // the last of those

        Person LeadersPerson => Leader is { } leader && _people.TryGetValue(leader.key, out var person) && person.Heard.Count > 0 ? person : null;

        /// <summary>The crew van, if it's somebody else's and near enough to be drawn.</summary>
        public Transform CrewVan => LeadersPerson?.Van;
        /// <summary>The station the crew's van has on, or -1 if it's off.</summary>
        public int CrewRadio => LeadersPerson is { } person && person.Heard.Count > 0 ? person.Heard[person.Heard.Count - 1].radio - 1 : -1; // they can get out and leave it on
        public bool CrewVanStill => LeadersPerson?.VanStill > 0.3f;

        /// <summary>Whether they're in the same van as you.</summary>
        public bool IsWithYou(OnlineHouse.MateText mate) => You && mate.taken == 0 && (You.Riding && (mate.leads && mate.how == Driving || mate.how == Riding) || You.Driving && mate.how == Riding);

        HashSet<(Transform van, int seat)> _taken = new HashSet<(Transform, int)>(), _wereTaken = new HashSet<(Transform, int)>();

        /// <summary>Puts everybody who's riding in their seats, you included.</summary>
        void SeatRiders()
        {
            (_taken, _wereTaken) = (_wereTaken, _taken);
            _taken.Clear();
            foreach (var person in _people.Values)
            {
                if (person.Now is not { how: Riding, seat: > 0 } spot || IsGettingIn(person)) continue;
                var van = VanOf(spot);
                if (van) Sit(van, spot.seat, Outfits.Worn(spot.outfit));
            }
            if (You && You.Riding && CrewVan) Sit(CrewVan, You.Seat, null);
            else if (OnJob && VanAway && JobSeat > 0 && CrewVan) Sit(CrewVan, JobSeat, Skins.OnJob);
            if (OnJob && VanAway && CrewVan)
                foreach (var (seat, skin) in JobRiders) Sit(CrewVan, seat, skin);
            if (LeadersPerson is { } drives && IsWaiting(drives))
                foreach (var (seat, skin) in _handedRiders)
                    if (!_taken.Contains((drives.Van, seat))) Sit(drives.Van, seat, skin);
            foreach (var (van, seat) in _wereTaken)
                if (van && !_taken.Contains((van, seat))) StreetPlayer.SetSeat(van, seat, false);

            void Sit(Transform van, int seat, string skin)
            {
                StreetPlayer.SetSeat(van, seat, true, skin);
                _taken.Add((van, seat));
            }
        }

        /// <summary>Everybody near you who's in the back of a police car: which one, who, and what they've got on.</summary>
        public IEnumerable<(int car, int key, string skin)> TakenIn()
        {
            foreach (var (key, person) in _people)
                if (person.Now is { taken: not 0 } spot) yield return (spot.taken, key, IsGettingIn(person) ? null : Outfits.Worn(spot.outfit));
        }

        /// <summary>The houses your crew's pointed out.</summary>
        public OnlineHouse.PingText[] Pings { get; private set; } = Array.Empty<OnlineHouse.PingText>();

        // Where each crewmate is on the street, easing along between one piece of news and the next.
        readonly Dictionary<string, Vector3> _matesAt = new Dictionary<string, Vector3>();

        void FollowMates(float dt)
        {
            if (Mates == null) return;
            foreach (var mate in Mates)
            {
                if (string.IsNullOrEmpty(mate.how)) continue;
                var now = mate.how == Driving ? OnStreet(mate.vanX, 0, mate.vanZ) : OnStreet(mate.x, mate.y, mate.z);
                _matesAt[mate.name] = _matesAt.TryGetValue(mate.name, out var was) && (now - was).sqrMagnitude < 64 ? Vector3.Lerp(was, now, 1 - Mathf.Exp(-9 * dt)) : now;
            }
        }

        /// <summary>A crewmate's feet, or their van if they're driving it. Null while they're away.</summary>
        public Vector3? WhereIs(OnlineHouse.MateText mate)
        {
            if (string.IsNullOrEmpty(mate.how)) return null;
            if (mate.taken != 0 && _street.Life.JailCar(mate.taken) is { } car) return car.position;
            if (mate.taken == 0 && mate.how == Riding && (CrewVan ? CrewVan : Leader == null && You ? You.OwnVan : null) is { } van && van) return van.position;
            if (_people.TryGetValue(mate.key, out var person) && person.Heard.Count > 0) // right where they're drawn
            {
                if (person.Body.gameObject.activeSelf) return person.Feet;
                if (mate.how == Driving) return person.Van.position;
            }
            return _matesAt.TryGetValue(mate.name, out var at) ? transform.TransformPoint(at) : (Vector3?)null;
        }

        /// <summary>Something somebody's just said or done off the wheel.</summary>
        public sealed class Saying
        {
            public int Key, Number;
            public string What;
            public bool Mate;
            public Vector3 Feet; // in the world, last the server said
            public float Until;
        }

        const float SaidFor = 3;
        readonly List<Saying> _sayings = new List<Saying>();
        readonly Dictionary<int, int> _lastSaid = new Dictionary<int, int>();
        public IReadOnlyList<Saying> Sayings => _sayings;

        /// <summary>Somebody in here with you did an emote, and the robbery draws them: which one, and where they are.</summary>
        public Action<string, Vector3> Emoted;

        void HearSaid(OnlineHouse.SaidText[] heard)
        {
            foreach (var said in heard ?? Array.Empty<OnlineHouse.SaidText>())
            {
                var feet = transform.TransformPoint(OnStreet(said.x, said.y, said.z));
                if (_lastSaid.TryGetValue(said.key, out int last) && last == said.n)
                {
                    foreach (var old in _sayings)
                        if (old.Key == said.key) old.Feet = feet;
                    continue;
                }
                _lastSaid[said.key] = said.n;
                _sayings.RemoveAll(s => s.Key == said.key);
                var saying = new Saying { Key = said.key, Number = said.n, What = said.what, Mate = said.mate, Feet = feet, Until = Time.unscaledTime + SaidFor };
                if (TalkWheel.Words(said.what) != null)
                {
                    _sayings.Add(saying);
                    Sounds.Play(TalkWheel.Voiced(said.what, said.voice), Over(saying));
                    continue;
                }
                if (said.what == TalkWheel.Cheer) Sounds.Play(TalkWheel.CheerIn(said.voice), feet + Vector3.up * 1.6f);
                if (_people.TryGetValue(said.key, out var person) && person.Body.gameObject.activeSelf) person.Body.Emote(said.what);
                else Emoted?.Invoke(said.what, feet);
            }
        }

        /// <summary>Just over the head of whoever's saying it, or over the van they're in.</summary>
        public Vector3 Over(Saying saying)
        {
            if (Mates != null)
                foreach (var mate in Mates)
                    if (mate.key == saying.Key && WhereIs(mate) is { } at) return at + Vector3.up * (mate.how == Driving || mate.how == Riding ? 2.7f : 2.05f);
            if (_people.TryGetValue(saying.Key, out var person) && person.Heard.Count > 0)
            {
                if (person.Body.gameObject.activeSelf) return person.Feet + Vector3.up * 2.05f;
                if (person.Heard[person.Heard.Count - 1].how == Driving) return person.Van.position + Vector3.up * 2.7f;
            }
            return saying.Feet + Vector3.up * 2.05f;
        }

        /// <summary>What a crewmate's saying right now, or null.</summary>
        public string SaidBy(OnlineHouse.MateText mate)
        {
            foreach (var saying in _sayings)
                if (saying.Key == mate.key) return TalkWheel.Words(saying.What);
            return null;
        }

        /// <summary>Somebody's asking you into their crew, or null.</summary>
        public OnlineHouse.InviteText Invite { get; private set; }

        /// <summary>Who you said yes to, and who's said yes to you, while that waits for a job to be over.</summary>
        public string YesTo { get; private set; }
        public string Soon { get; private set; }

        /// <summary>You've done a few jobs alone, and haven't got a crew or a card on the board.</summary>
        public bool Loner { get; private set; }

        /// <summary>It's been answered, so it's gone before the server says so.</summary>
        public void DropInvite() => (Invite, _dropped) = (null, Time.unscaledTime);
        float _dropped = -9;

        /// <summary>Whoever's right in front of you on foot that you could ask into your crew, by the number the server knows them by, or 0.</summary>
        public int InFrontOf(Transform eyes)
        {
            int best = 0;
            float nearest = 3;
            foreach (var pair in _people)
            {
                var person = pair.Value;
                if (person.Mate || person.Heard.Count == 0 || !person.Body.gameObject.activeSelf || person.Heard[person.Heard.Count - 1].how != OnFoot) continue;
                var to = person.Feet + Vector3.up * 1.2f - eyes.position;
                if (to.magnitude > nearest || Vector3.Angle(eyes.forward, to) > 28) continue;
                (best, nearest) = (pair.Key, to.magnitude);
            }
            return best;
        }

        /// <summary>Everybody out on foot who isn't in your crew, and where they are.</summary>
        public IEnumerable<(int key, Vector3 at)> Strangers()
        {
            foreach (var pair in _people)
                if (!pair.Value.Mate && pair.Value.Heard.Count > 0 && pair.Value.Body.gameObject.activeSelf) yield return (pair.Key, pair.Value.Feet + Vector3.up * 1.2f);
        }

        /// <summary>The nearest one on foot that somebody at these eyes could empty a trash can over, or 0. Crewmates too.</summary>
        public int InReachOf(Transform eyes, float reach)
        {
            int best = 0;
            foreach (var (key, person) in _people)
            {
                if (person.Heard.Count == 0 || !person.Body.gameObject.activeSelf || person.Heard[person.Heard.Count - 1].how != OnFoot) continue;
                if (TrashCans.Reaches(eyes, person.Feet, ref reach)) best = key;
            }
            return best;
        }

        /// <summary>The places near enough to hear with a phone ringing, as Phones numbers them.</summary>
        public int[] Ringing { get; private set; } = Array.Empty<int>();
        public bool Rings(int place) => Array.IndexOf(Ringing, place) >= 0;

        /// <summary>The clerk in there is on the phone, or whoever lives there if it isn't a player.</summary>
        public bool IsClerkOnPhone(int place) => Array.IndexOf(_clerks, place) >= 0;
        int[] _clerks = Array.Empty<int>();

        /// <summary>The coat of the dog that's barking at the phone there, or null.</summary>
        public string DogAt(int place) => Array.Find(_dogs, d => d.place == place)?.coat;
        OnlineHouse.DogText[] _dogs = Array.Empty<OnlineHouse.DogText>();

        /// <summary>The call you're on, or just were. Null if there isn't one.</summary>
        public OnlineHouse.CallText Call { get; private set; }

        internal void HearPhones(OnlineHouse.PhoneText phone) => (Ringing, _clerks, _dogs, Call) = (phone?.rings ?? Array.Empty<int>(), phone?.clerks ?? Array.Empty<int>(), phone?.dogs ?? Array.Empty<OnlineHouse.DogText>(), phone?.call is { } call && call.id != 0 ? call : null);

        /// <summary>You, while you're at home.</summary>
        public Homebody Resident { get; set; }

        /// <summary>You, while you're in a crewmate's house.</summary>
        public Company Guest { get; set; }

        /// <summary>You, while you're in a shop, and where you left your van.</summary>
        public RobberPlayer Shopper { get; set; }
        public StreetPlayer.Pose ShopperVan { get; set; }

        /// <summary>Everybody else sees you in there, through the glass or right next to you.</summary>
        void DescribeShopper(Spot spot)
        {
            var at = _street.transform.InverseTransformPoint(Shopper.transform.position);
            spot.how = AtHome;
            (spot.x, spot.y, spot.z, spot.yaw, spot.pitch) = (at.x, at.y, at.z, Shopper.Yaw - _street.Turn, Shopper.Pitch);
            (spot.vanX, spot.vanZ, spot.vanYaw) = (ShopperVan.At.x, ShopperVan.At.z, ShopperVan.Yaw);
            var flags = RobberFlags.None;
            if (Shopper.Motor.Crouched) flags |= RobberFlags.Crouched;
            if (Shopper.LightOn) flags |= RobberFlags.Light;
            spot.flags = (int)flags;
        }

        /// <summary>The same for the dog, whether it's your house or theirs.</summary>
        public Company Together { get; set; }

        /// <summary>What the server last said about crewmates in the same house, and when it was asked.</summary>
        public OnlineHouse.VisitText Visit { get; private set; }
        public float VisitAsked { get; private set; }

        /// <summary>The crewmate whose house this is, or null.</summary>
        public OnlineHouse.MateText WhoLivesAt(int lot) => Mates == null ? null : Array.Find(Mates, m => m.lives == lot + 1);

        public static Passersby Open(Neighborhood street, OnlineHouse home)
        {
            var passersby = new GameObject("Passersby").AddComponent<Passersby>();
            passersby.transform.SetParent(street.transform, false);
            passersby._street = street;
            passersby._home = home;
            street.Passersby = passersby;
            if (home != null) PhoneBells.Open(passersby, street, home);
            return passersby;
        }

        /// <summary>Only looks, for the street behind the menu. (0.8.11)</summary>
        public static Passersby Watch(Neighborhood street, Online online)
        {
            var passersby = Open(street, null);
            passersby._watching = online;
            return passersby;
        }

        async void Look()
        {
            _asking = true;
            _wait = LookEvery;
            try
            {
                var others = await OnlineHouse.Passing(_watching);
                if (!this) return;
                News.Hear();
                foreach (var other in others) Hear(other);
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate || e is ArgumentException)
            {
                _wait = 10; // the street's fine without them
            }
            finally
            {
                _asking = false;
            }
        }

        void Update()
        {
            _wait -= Time.unscaledDeltaTime;
            if (_wait <= 0 && !_asking)
            {
                if (_watching != null) Look();
                else Ask();
            }
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            News.Run(Time.unscaledDeltaTime);
            Escorts.Dark = Dark;
            Escorts.Run(dt);
            if (_street.Station) _street.Station.LetsBy = Escorts.Opens;
            FollowMates(dt);
            _sayings.RemoveAll(s => Time.unscaledTime > s.Until);
            foreach (int key in _people.Keys.ToList())
            {
                var person = _people[key];
                if (News.Now - person.LastHeard < GoneAfter) Show(person, dt);
                else
                {
                    Remove(person);
                    _people.Remove(key);
                }
            }
            SeatRiders();
        }

        /// <summary>What the police think of you: 1 is watching, 2 is coming along behind, and 3 is after you.</summary>
        public int Heat { get; private set; }

        async void Ask()
        {
            _asking = true;
            _wait = SendEvery;
            float asked = Time.unscaledTime;
            var sent = DateTime.UtcNow;
            try
            {
                var spot = new Spot { how = Indoors };
                if (You) You.Describe(spot);
                else if (Resident) Resident.Describe(spot);
                else if (Guest) Guest.Describe(spot);
                else if (Shopper) DescribeShopper(spot);
                else if (OnJob) spot.radio = JobRadio + 1;
                if (Together) Together.DescribeDog(spot);
                else if (You && spot.how == OnFoot) (spot.yard, spot.dog) = _street.DogToTell(new Vector3(spot.x, spot.y, spot.z));
                spot.doors = VanDoors.AreOpen(spot.vanX, spot.vanZ);
                (spot.x, spot.z) = Road.From(spot.x, spot.z);
                (spot.vanX, spot.vanZ) = Road.From(spot.vanX, spot.vanZ);
                (spot.droneX, spot.droneZ) = Road.From(spot.droneX, spot.droneZ);
                spot.time = Time.unscaledTimeAsDouble;
                spot.moves = _moves;
                spot.unitUp = _street.Storage.IsUp;
                if (_street.Life.Hits.Count > 0) (spot.hit, spot.hitId) = _street.Life.Hits.Dequeue();
                spot.phone = PhoneBook.InHand;
                if (_street.Murals) spot.can = _street.Murals.Can.Number;
                var heard = await _home.SayHere(spot);
                if (!this || !isActiveAndEnabled) return; // the street's been put away since, and it's all said again once they're back
                News.Hear();
                Stations.HearClock(heard.clock, sent);
                foreach (var other in heard.others) Hear(other);
                HearUnits(heard);
                (_bodies ??= Bodies.Open(transform, _street)).Hear(heard.bodies);
                // Whoever's just come into the house you're robbing is drawn in there now, so they're off the street at once.
                if (OnJob || Shopper)
                    foreach (var (key, person) in _people)
                        if (!IsWaiting(person) && !Array.Exists(heard.others, o => o.key == key)) person.LastHeard = float.NegativeInfinity;
                (Mates, CrewColor, Pings) = (heard.crew, heard.crewColor, heard.pings ?? Array.Empty<OnlineHouse.PingText>());
                (Seat, Leash, Paid) = (heard.seat, heard.leash, heard.paid);
                (Visit, VisitAsked) = (heard.visit, asked);
                HearSaid(heard.said);
                HearPhones(heard.phone);
                if (_street.Balls) _street.Balls.Hear(heard.balls);
                if (_street.Cans) _street.Cans.Hear(heard.cans, heard.dumped);
                if (_street.Murals) _street.Murals.Hear(heard.paint, heard.sprays);
                if (_fined >= 0 && heard.fined > _fined)
                {
                    if (_street.Murals) _street.Murals.Can.Stop(tell: false);
                    Busted?.Invoke();
                }
                _fined = heard.fined;
                _street.Life.Hear(heard.cops ?? Array.Empty<OnlineHouse.ChaseText>());
                _street.Life.Park(heard.parked);
                _street.Life.Hear(heard.extras);
                _street.Life.Hear(heard.called, heard.trouble);
                _street.HearLooking(heard.looking);
                Heat = heard.heat;
                string paint = Skins.YourVan;
                if (Skins.HearVan(heard.myVan)) StreetPlayer.Repaint();
                if (heard.put is { } put && put.moves != 0 && put.moves != _moves)
                {
                    _moves = put.moves;
                    if (put.crews) SwapWith(OnStreet(put.x, 0, put.z), paint);
                    VanPut?.Invoke(new StreetPlayer.Pose { At = OnStreet(put.x, 0, put.z), Yaw = put.yaw }, put.crews);
                }
                (YesTo, Soon, Loner) = (heard.yes, heard.soon, heard.loner);
                if (Time.unscaledTime - _dropped > 1) Invite = string.IsNullOrEmpty(heard.invite?.from) ? null : heard.invite;
                _street.Hear(heard.fronts);
                _street.Hear(heard.dogs);
                SharedResidents.For(_street).Hear(heard.residents);
                SharedPolice.For(_street).Hear(heard.police); // other people's break-ins (Issue 34, step 4)
                _street.Life.HearPursuit(heard.cars);
                Escorts.Hear(heard.walks);
                _street.Life.Hear(heard.traffic);
                foreach (var car in heard.cars ?? Array.Empty<OnlineHouse.CarText>())
                    if (heard.police == null || !Array.Exists(heard.police, p => p.lot == car.lot)) SharedPolice.For(_street).Forget(car.lot); // it's the one that was parked there
                HearChase(heard.chase);
                Cell = heard.cell is { on: true } cell ? cell : null;
                Sent = Cell != null && heard.ride is { id: not 0, comes: > 0 } waits ? waits : null;
                InCopCar = Cell != null && Sent == null ? heard.ride?.id ?? 0 : 0;
                HadRide = Cell != null && (HadRide || InCopCar != 0);
                Hiding = heard.hiding is { on: true } hid ? hid : null;
                CellAtFirst = Cell != null && (CellAtFirst || !_toldOnce);
                _toldOnce = true;
                if (_street.Station) _street.Station.Hear(heard.station);
                if (!_fetching) CatchUp();
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate || e is ArgumentException || e is FormatException)
            {
                _wait = 2; // they stand there until the server's back, for a while
                if (this && isActiveAndEnabled) HearPhones(null);
            }
            finally
            {
                _asking = false;
            }
        }

        /// <summary>Fetches whatever's changed about a house. It can take a while, and the rest of the street doesn't stop for it.</summary>
        async void CatchUp()
        {
            _fetching = true;
            try
            {
                if (_street.OutOfMarks is { } marked)
                {
                    var (marks, left) = await _home.ReadMarks(_street.NumberOf(marked));
                    if (!this || !isActiveAndEnabled) return;
                    if (_street.OutOfMarks == marked) _street.HearMarks(marked, marks, left); // unless you're in there by now
                }
                if (_street.OutOfDate is { } lot)
                {
                    if (lot.IsMine)
                    {
                        int newest = lot.NewestLook;
                        await _home.Refresh();
                        bool taped = (await _home.LookAgain(_street.NumberOf(lot))).taped;
                        if (!this || _street.OutOfDate != lot) return;
                        lot.Taped = taped;
                        _street.Renew(lot, _home.House, newest);
                        return;
                    }
                    var (look, house, isTaped, insured) = await _home.LookAgain(_street.NumberOf(lot));
                    if (!this || _street.OutOfDate != lot) return; // you're in there by now
                    (lot.Insured, lot.Taped, lot.CanRob) = (insured, isTaped, house != null && !isTaped && !lot.IsMyShop);
                    _street.Renew(lot, house ?? new HouseLayout(), look);
                }
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate || e is ArgumentException || e is FormatException)
            {
                await System.Threading.Tasks.Task.Delay(2000); // and then it's asked for again
            }
            finally
            {
                _fetching = false;
            }
        }

        bool _looksIn; // one at a time

        /// <summary>Whose storage units are open, and what's in them if that's not what's on the shelves.</summary>
        void HearUnits(OnlineHouse.OthersText heard)
        {
            _street.HearStorage(heard.unit - 1, heard.floors);
            var up = heard.others.Where(o => o.unit > 0).Select(o => o.unit - 1).ToList();
            foreach (var yard in _street.Yards) yard.Hear(up);
            if (_looksIn) return;
            foreach (var other in heard.others)
                if (other.unit > 0 && _street.Yards.FirstOrDefault(y => y.IsStale(other.unit - 1, other.stock)) is { } yard)
                {
                    LookIn(yard, other.key, other.unit - 1);
                    return;
                }
        }

        async void LookIn(StorageYard yard, int key, int unit)
        {
            _looksIn = true;
            try
            {
                var shelves = await _home.ShelvesOf(key);
                if (this && yard) yard.Stock(unit, shelves.best, shelves.number);
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate || e is ArgumentException)
            {
                // It's come down again, or it's asked for next time.
            }
            finally
            {
                _looksIn = false;
            }
        }

        void Hear(Spot spot)
        {
            if (!_people.TryGetValue(spot.key, out var person))
            {
                _people[spot.key] = person = new Person { Clock = spot.time - Behind };
                person.Body = MakeBody(Outfits.Worn(spot.outfit));
                person.Van = StreetPlayer.MakeVan("Their van", transform, out person.Headlights, person.VanSkin = Outfits.Van(spot.van));
                person.VanSolid = person.Van.GetComponentInChildren<Collider>();
                person.VanSolid.enabled = false;
                person.Engine = Sounds.Loop("van_idle", person.Van, Vector3.up);
                (person.Engine.minDistance, person.Engine.maxDistance) = (4, 35);
                person.Radio = new VanRadio(person.Van, false);
            }
            person.LastHeard = News.Now;
            if (IsWaiting(person)) person.Heard.Clear(); // that was only a guess
            if (person.Heard.Count == 0 && spot.key == Leader?.key) HandOver(person, spot);
            (person.Name, person.Mate) = (spot.name, spot.mate);
            if (person.Heard.Count > 0)
            {
                var last = person.Heard[person.Heard.Count - 1];
                if (spot.time < last.time - 1) person.Heard.Clear(); // they've started the game again
                else if (spot.time <= last.time)
                {
                    last.how = spot.how; // nothing new, except that they may have gone in
                    return;
                }
            }
            person.Heard.Add(spot);
        }

        RobberBody MakeBody(string skin)
        {
            var body = new GameObject("Passerby").AddComponent<RobberBody>();
            body.transform.SetParent(transform, false);
            body.Build(skin);
            body.IsPlayer = true;
            body.EmptyHanded = true; // nobody strolls about with a crowbar
            return body;
        }

        void Show(Person person, float dt)
        {
            var heard = person.Heard;
            if (heard.Count == 0) return;
            double aim = heard[heard.Count - 1].time - Behind;
            person.Clock += dt;
            if (Math.Abs(aim - person.Clock) > 1) person.Clock = aim;
            else person.Clock += (aim - person.Clock) * (1 - Mathf.Exp((person.Handed != null ? -0.5f : -2) * dt));
            while (heard.Count > 2 && heard[1].time <= person.Clock) heard.RemoveAt(0);

            Spot a = heard[0], b = heard.Count > 1 ? heard[1] : a;
            float t = b.time > a.time ? Mathf.Clamp01((float)((person.Clock - a.time) / (b.time - a.time))) : 1;
            ShowVan(person, a, b, t, dt);
            ShowBody(person, a, b, t, dt);
            person.Now = b;
            if (person.Van.gameObject.activeSelf) StreetPlayer.SetDriver(person.Van, b.how == Driving && !IsGettingIn(person), Outfits.Worn(b.outfit));
            ShowDrone(person, a, b, t);
        }

        void ShowDrone(Person person, Spot a, Spot b, float t)
        {
            if (!b.drone)
            {
                if (person.Drone) Destroy(person.Drone.gameObject);
                person.Drone = null;
                return;
            }
            if (!person.Drone) person.Drone = Drone.Build(transform);
            Vector3 from = OnStreet(a.droneX, a.droneY, a.droneZ), to = OnStreet(b.droneX, b.droneY, b.droneZ);
            person.Drone.transform.SetLocalPositionAndRotation(a.drone ? Vector3.Lerp(from, to, t) : to, Quaternion.Euler(0, Mathf.LerpAngle(a.droneYaw, b.droneYaw, t), 0));
        }

        /// <summary>Where the van's drawn outside the house you're robbing, or null when you aren't. It isn't always where the server's put yours.</summary>
        public StreetPlayer.Pose? JobVan { get; set; }

        /// <summary>Everybody else's vans, parked or not, on the map, except for ones whose driver has quit. The server lets you park there too. (Issue 15)</summary>
        public IEnumerable<(System.Numerics.Vector2 at, float yaw)> Vans()
        {
            foreach (var person in _people.Values)
                if (person.Van && person.Heard.Count > 0 && !person.Heard[person.Heard.Count - 1].away) yield return (OnMap(person.Van.localPosition), person.Van.localEulerAngles.y);
        }

        /// <summary>The same, but only the ones that can be seen, and whose each one is.</summary>
        public IEnumerable<(int key, Vector3 at, float yaw)> VansOut()
        {
            foreach (var (key, person) in _people)
                if (person.Van && person.Van.gameObject.activeSelf && person.Heard.Count > 0) yield return (key, person.Van.localPosition, person.Van.localEulerAngles.y);
        }

        /// <summary>The players who are on foot out there, and where in the world they're drawn.</summary>
        public IEnumerable<(int key, Vector3 feet)> PeopleOut()
        {
            foreach (var (key, person) in _people)
                if ((person.OnJob || person.Body && person.Body.gameObject.activeSelf) && person.Heard.Count > 0) yield return (key, person.Feet);
        }

        /// <summary>One of them, by the number the server knows them by, or null if they can't be seen.</summary>
        public RobberBody BodyOf(int key) => _people.TryGetValue(key, out var person) && person.Body && person.Body.gameObject.activeSelf ? person.Body : null;

        static System.Numerics.Vector2 OnMap(Vector3 p) => new System.Numerics.Vector2(p.x, p.z);

        /// <summary>Whether going there puts your van into somebody else's. If they've driven into you, you can still back out of it.</summary>
        public bool RunsInto(Vector3 at, float yaw, Vector3 was, float wasYaw)
        {
            foreach (var van in Vans())
            {
                if (!Parking.Overlap(OnMap(at), yaw, van.at, van.yaw)) continue;
                if (!Parking.Overlap(OnMap(was), wasYaw, van.at, van.yaw) || System.Numerics.Vector2.Distance(OnMap(at), van.at) <= System.Numerics.Vector2.Distance(OnMap(was), van.at)) return true;
            }
            return false;
        }

        const float SwapsWithin = 1.5f; // seconds
        const float Swaps = 1.5f; // meters

        /// <summary>
        /// When a crew changes leaders, two parked vans change owners, and everybody's shown a different moment late. So one stays where it is until
        /// the other's ready to take its place, and they both go at once. Then there's nothing to see.
        /// </summary>
        bool WaitsToSwap(Person person, bool drives, float dt)
        {
            var stands = person.Van.localPosition;
            if (drives || person.VanStill <= 0 || (person.VanGoes.at - stands).sqrMagnitude < Swaps * Swaps || person.VanWaits > SwapsWithin)
            {
                if ((person.VanGoes.at - stands).sqrMagnitude < Swaps * Swaps) person.VanWaits = 0;
                return false;
            }
            person.VanWaits += dt;
            foreach (var other in _people.Values)
            {
                if (other == person || (other.VanGoes.at - stands).sqrMagnitude > Swaps * Swaps || (other.Van.localPosition - person.VanGoes.at).sqrMagnitude > Swaps * Swaps) continue;
                other.Van.SetLocalPositionAndRotation(other.VanGoes.at, Quaternion.Euler(0, other.VanGoes.yaw, 0));
                if (other.VanGoes.skin != other.VanSkin) Skins.Paint(other.Van, other.VanSkin = other.VanGoes.skin);
                other.VanWaits = 0;
                return false;
            }
            return true;
        }

        /// <summary>Yours is going where somebody's is, so theirs is where yours was from that very moment, in the paint yours had.</summary>
        void SwapWith(Vector3 to, string skin)
        {
            if (!You || !You.OwnVan) return;
            var was = transform.InverseTransformPoint(You.OwnVan.position);
            foreach (var person in _people.Values)
            {
                if ((person.Van.localPosition - to).sqrMagnitude > Swaps * Swaps || (was - to).sqrMagnitude < Swaps * Swaps) continue;
                person.Van.SetLocalPositionAndRotation(was, Quaternion.Inverse(transform.rotation) * You.OwnVan.rotation);
                if (skin != person.VanSkin) Skins.Paint(person.Van, person.VanSkin = skin);
                (person.VanStill, person.VanWaits) = (1, 0);
                return;
            }
        }

        void ShowVan(Person person, Spot a, Spot b, float t, float dt)
        {
            Vector3 from = OnStreet(a.vanX, 0, a.vanZ), to = OnStreet(b.vanX, 0, b.vanZ);
            var at = (to - from).magnitude > 8 ? to : Vector3.Lerp(from, to, t);
            float yaw = Mathf.LerpAngle(a.vanYaw, b.vanYaw, t);
            Ease(person, a, b, (float)(person.Clock - b.time), dt, ref at, ref yaw);
            person.VanGoes = (at, yaw, Outfits.Van(b.van));
            bool waits = WaitsToSwap(person, b.how == Driving, dt);
            if (waits) at = person.Van.localPosition;
            person.VanStill = (person.Van.localPosition - at).sqrMagnitude > 1e-6f ? 0 : person.VanStill + dt;
            if (!waits) person.Van.SetLocalPositionAndRotation(at, Quaternion.Euler(0, person.VanGoes.yaw, 0));
            // The leader's own is only there to see if they drive off in it. Otherwise it would be parked out there twice.
            // Nor is anybody else's in the way of the one outside the job, which is always in the same spot.
            bool twice = OnJob && !VanAway && (Leash == 0 && person == LeadersPerson || JobVan is { } mine && Parking.Overlap(OnMap(mine.At), mine.Yaw, OnMap(at), person.Van.localEulerAngles.y));
            if (person.Van.gameObject.activeSelf == twice) person.Van.gameObject.SetActive(!twice);
            if (twice) return;
            if (!waits && person.VanGoes.skin != person.VanSkin) Skins.Paint(person.Van, person.VanSkin = person.VanGoes.skin);
            if (person.Van.TryGetComponent<VanDoors>(out var doors)) doors.Theirs = b.doors;
            person.Headlights.enabled = Dark && b.how == Driving;
            if (person.Engine.isPlaying != (b.how == Driving))
            {
                if (b.how == Driving) person.Engine.Play();
                else person.Engine.Stop();
            }
            // Not from the street behind the menu, which has music of its own, and in the van with them it's all around you instead.
            person.Radio.Play(_watching == null ? b.radio - 1 : -1, You && You.Riding && person == LeadersPerson ? 0 : VanRadio.FromOutside, dt);
            person.Engine.pitch = Mathf.MoveTowards(person.Engine.pitch, person.VanStill > 0.1f ? 1 : 1.6f, dt);

            // Solid once it's parked, unless you're standing in it. Not while you're robbing: the server
            // doesn't have it in the way there.
            bool solid = person.VanStill > 0.5f && You && !b.away;
            if (solid && !person.VanSolid.enabled)
            {
                var near = person.Van.InverseTransformPoint(You.Feet);
                solid = Mathf.Abs(near.x) > 1.3f || Mathf.Abs(near.z) > 2.4f;
            }
            person.VanSolid.enabled = solid;
        }

        /// <summary>Everyone who can be seen, and a spot just over their heads, or over their van if they're driving it.</summary>
        public IEnumerable<(string name, Vector3 at)> Names()
        {
            foreach (var person in _people.Values)
            {
                if (string.IsNullOrEmpty(person.Name) || person.Mate || person.Heard.Count == 0) continue;
                if (person.OnJob || person.Body.gameObject.activeSelf) yield return (person.Name, person.Feet + Vector3.up * 2);
                else if (person.Heard[person.Heard.Count - 1].how == Driving) yield return (person.Name, person.Van.position + Vector3.up * 2.6f);
            }
        }

        static bool IsOut(Spot spot) => spot.how == OnFoot || spot.how == AtHome;

        void ShowBody(Person person, Spot a, Spot b, float t, float dt)
        {
            // Out of a seat, they're seen from the moment there's nobody in it.
            bool visible = IsOut(b) && (IsOut(a) || t >= 1 || person.Sat != null || person.Climb != null || person.Body.gameObject.activeSelf);
            // A burglar's drawn along with the rest of the break-in, tools and all, so there'd be two of them.
            var last = person.Heard[person.Heard.Count - 1];
            bool seen = person.OnJob || person.Body.gameObject.activeSelf;
            person.OnJob = visible && last.job > 0 && SharedPolice.For(_street).ShowsBurglar(last.job - 1, last.key);
            bool drawn = visible && !person.OnJob;
            if (!visible)
            {
                bool boards = RunClimb(person, b, false, seen, person.Feet, dt, out var on, out float toward, out bool ducking);
                // The police car seats them when it's next moved, so they're there till then.
                if (!boards && b.taken != 0 && person.Body.gameObject.activeSelf && !person.Waits)
                {
                    person.Waits = true;
                    return;
                }
                person.Waits = false;
                if (person.Body.gameObject.activeSelf != boards) person.Body.gameObject.SetActive(boards);
                if (!boards) return;
                person.Feet = on;
                person.Body.Doing = null;
                person.Body.Show(new EntityState { Position = on.ToRules(), Yaw = toward, State = (int)(ducking ? RobberFlags.Crouched : RobberFlags.None) }, dt);
                KeepUnder(person);
                return;
            }
            if (person.Body.gameObject.activeSelf != drawn) person.Body.gameObject.SetActive(drawn);
            Vector3 from = OnStreet(a.x, a.y, a.z), to = OnStreet(b.x, b.y, b.z);
            var at = !IsOut(a) || (to - from).magnitude > 3 ? to : Vector3.Lerp(from, to, t);
            var world = transform.TransformPoint(at);
            float yaw = Mathf.LerpAngle(a.yaw, b.yaw, t);
            bool walked = Escorts.Find(person.Heard[person.Heard.Count - 1].key, out var led, out float heads, out bool cuffed);
            if (walked) (world, yaw) = (led, heads);
            bool climbing = RunClimb(person, b, true, seen, world, dt, out var gotTo, out float turned, out bool ducks);
            if (climbing) (world, yaw) = (gotTo, turned - _street.Turn);
            // They change when they get home.
            string skin = string.IsNullOrEmpty(b.outfit) ? person.Body.Skin : Outfits.Worn(b.outfit);
            if (skin != person.Body.Skin)
            {
                Destroy(person.Body.gameObject);
                person.Body = MakeBody(skin);
                person.Body.gameObject.SetActive(drawn);
            }
            // Filming and swinging together is their camera flash going off.
            bool flashing = ((RobberFlags)b.flags & (RobberFlags.Filming | RobberFlags.Swinging)) == (RobberFlags.Filming | RobberFlags.Swinging);
            if (flashing && !person.Flashing) person.Body.Flash();
            person.Flashing = flashing;
            var flags = (RobberFlags)b.flags & (RobberFlags.Crouched | RobberFlags.Airborne | RobberFlags.Light | RobberFlags.Filming | RobberFlags.Down | (RobberFlags)Toolbelt.WornMask);
            bool can = Toolbelt.InHand((RobberFlags)b.flags)?.Id == Toolbelt.Can, picking = !can && !flashing && ((RobberFlags)b.flags & RobberFlags.Swinging) != 0;
            // A can of spray paint's the only thing anybody gets out on the street.
            if (can) flags |= (RobberFlags)b.flags & (Toolbelt.Find(Toolbelt.Can).Flag | (flashing ? 0 : RobberFlags.Swinging));
            person.Body.Arms = b.arms;
            if (Catalog.Find(b.arms) is { Size: LootSize.Big }) flags |= RobberFlags.Carrying;
            var onMap = new System.Numerics.Vector2(to.x, to.z);
            bool climbs = Breakout.IsOnRope(onMap, to.y);
            if (ducks) flags = flags & ~RobberFlags.Airborne | RobberFlags.Crouched;
            if (climbs) flags &= ~(RobberFlags.Airborne | RobberFlags.Crouched);
            person.Body.Doing = walked ? cuffed ? "cuffed_walk" : null : b.cuffed ? "cuffed_walk" : b.drone ? "fly_drone" : climbs ? "rope_climb" : Vents.IsIn(onMap) || Vents.IsUnder(onMap, to.y) ? "crawl" : picking ? Vents.IsByPoster(onMap) ? "spoon_dig_idle" : "pick_lock" : (flags & RobberFlags.Crouched) != 0 && Jail.IsSeated(onMap) ? "sit_bunk" : null;
            person.Body.Petting = ((RobberFlags)b.flags & RobberFlags.Petting) != 0;
            person.Body.CanColor = Graffiti.CanFor(b.can);
            person.Body.IsDirty = b.dirty;
            person.Body.IsLeaving = b.away;
            if (person.Dumped >= 0 && b.dumped > person.Dumped) person.Body.ShakeOff();
            person.Dumped = b.dumped;
            if (!b.phone) person.Body.OnPhone = null;
            else if (person.Body.OnPhone == null)
            {
                var near = PhoneCord.Nearest(_street, world);
                person.Body.OnPhone = near?.handset ?? PhoneCord.Wall;
                if (near is { } phone) PhoneCord.Hang(person.Body, phone.at, phone.handset == PhoneCord.Payphone);
            }
            if (drawn) person.Body.Show(new EntityState
            {
                Position = world.ToRules(), Yaw = yaw + _street.Turn, Pitch = Mathf.LerpAngle(a.pitch, b.pitch, t), State = (int)flags,
            }, dt);
            if (drawn) KeepUnder(person);

            float moved = Vector3.Distance(world, person.Feet);
            person.Feet = world;
            if (moved > 1 || (flags & RobberFlags.Airborne) != 0) return;
            person.StrideLeft -= moved;
            if (person.StrideLeft > 0) return;
            person.StrideLeft = 1.5f;
            Sounds.Play(RobberPlayer.Underfoot(world), world, (flags & RobberFlags.Crouched) != 0 ? 0.3f : 1);
        }

        static Vector3 OnStreet(float x, float y, float z) => Neighborhood.OnStreet(x, y, z);

        static void Remove(Person person)
        {
            Destroy(person.Body.gameObject);
            Destroy(person.Van.gameObject);
            if (person.Drone) Destroy(person.Drone.gameObject);
        }

        /// <summary>Where somebody is. X is how far along the street, and Z is how far to the left of the middle. Which way they're facing is by the compass.</summary>
        [Serializable]
        public sealed class Spot
        {
            public int radio; // the station their van has on, and one more, so 0 is off
            public int job; // the lot they're robbing, and one more, so 0 is none
            public int key, flags, moves, seat, driver, taken, can, hit, hitId, dumped; // taken is the police car they're in the back of. Can is the piece their paint is for, and one more. Hit is the kind of thing your van's just run into
            public string how, name, outfit, van;
            public string arms; // what they're carrying in from their van
            public bool away; // they've quit, and they're only there to be seen leaving, so they're in nobody's way
            public bool doors; // the back of their van's open
            public bool unitUp; // the door of your storage unit's up, for the server
            public int unit, stock; // theirs if it is, and one more, and which list of things is in there
            public int yard; // the lot of the dog outside that yours is the game to ask about, and one more
            public string dog, near; // with crewmates in the same house: what the dog's doing here, and how often you've petted it and where you are
            public double time;
            public float x, y, z, yaw, pitch, vanX, vanZ, vanYaw;
            public Spot Copy() => (Spot)MemberwiseClone();
            public bool drone, mate, phone, dirty, cuffed; // the last is while they wait for a police car
            public float droneX, droneY, droneZ, droneYaw;
        }
    }
}
