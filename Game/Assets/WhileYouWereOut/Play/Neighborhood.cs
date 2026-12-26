using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// One street with a house on every lot, which grows as people move in. Houses on the south side are turned around to face the road.
    /// The rules always have a house at the middle of the world. The street never moves: a HouseFrame says where the rules' spots are on it.
    /// </summary>
    public sealed partial class Neighborhood : MonoBehaviour
    {
        public const string StreetName = "Larceny Lane";
        const int DevelopersNumber = 420; // on your own house, while playing in the editor
        public const float RoadHalf = Road.Half, Plot = Road.Plot;
        const float SeeInside = 24, SeeThings = 42;

        // Only houses this close are put up. It's all fog before that (see Sky), and by the time they've driven closer the next ones are up.
        // A house is taken down again once it's well past that, so driving back and forth at the edge doesn't keep doing it.
        static float PutUpWithin => 110 * Settings.Distance;
        static float TakeDownPast => PutUpWithin + 40;

        public sealed class Lot
        {
            public int Number;
            internal ClerkOnCall Clerk;
            internal ResidentOnCall OnCall;
            /// <summary>The dog here, as anybody out on the street finds it. Null if there's none, or it isn't up.</summary>
            public DogOutside Dog { get; internal set; }
            internal OnlineHouse.DogOutText ToldDog; // where it is, if somebody else's game has it
            public bool IsMine, CanRob, HasSign, Taped, Insured;
            /// <summary>The police have been since the last burglar, and nobody's opened the front door since. It doesn't stop anybody. (Issue 34)</summary>
            public bool Crossed;

            /// <summary>Whoever lives there is up, and at the window.</summary>
            public bool LooksOut;

            /// <summary>Why you can't rob it for now, or null. The server has the last word.</summary>
            public string Closed => _closed == null || _opensAt == 0 ? _closed
                : Time.unscaledTime >= _opensAt ? null : $"{_closed}, try again in {Mathf.CeilToInt((_opensAt - Time.unscaledTime) / 60)} min";
            string _closed;
            float _opensAt; // or 0 for tomorrow

            public OnlineHouse.Neighbor Neighbor; // whose it is, or null for yours and ours
            public bool IsMyShop => Neighbor?.IsMyShop == true;
            public string Label => IsMine ? "Your house" : IsMyShop ? "Your shop" : House.Business?.Name ?? Address;

            /// <summary>The street it's on.</summary>
            public string Street;

            /// <summary>Its number and its street, like 105 Larceny Lane.</summary>
            public string Address => $"{Number} {Street}";

            /// <summary>With whose it is, for the wall of screens.</summary>
            public string FullLabel => IsMine || string.IsNullOrEmpty(Neighbor?.Name) ? Label : $"{Neighbor.Name}, {Address}";
            public HouseLayout House
            {
                get => _house;
                set => (_house, _round, _resident) = (value, null, null);
            }
            HouseLayout _house;
            DogRound _round;

            /// <summary>What the dog here gets up to, as far as anybody out here can tell. Null if there's none.</summary>
            public DogRound DogsDay => House == null || House.DogSeen == null && House.DogHome == null ? null : _round ??= House.DogSeen ?? BreakIn.RoundOf(House);
            /// <summary>Whoever lives in one of ours, and what they get up to at home. Null for anybody else's place, and for a shop.</summary>
            public AtHome Resident => Neighbor != null || IsMine || House?.Business != null || House == null ? null : _resident ??= AtHome.Of(House);
            AtHome _resident;

            public HouseView View; // null while it's too far off to be put up
            public BreakIn Job;
            public bool Living; // what it was last put up with
            public string Burglar;
            public Vector3 At; // of the lot's own corner, on the street
            public float Yaw;

            /// <summary>What there is to photograph, and what you have. It goes by the house as it looks from outside.</summary>
            public Casing Casing => _casing ??= new Casing(House);
            Casing _casing;

            /// <summary>Which version of a neighbor's house this is, and the newest there is.</summary>
            public int Look, NewestLook;

            /// <summary>The break-in an operator's being shown in here, as the server names it, or null.</summary>
            public string Watched;

            /// <summary>Which of the server's lists of broken doors and windows this has, and the newest there is. 0 is nothing broken.</summary>
            public int Marks, NewestMarks;

            public Sprinklers Sprinklers;
            public bool SprinklersOn => Sprinklers;

            public void Reopen() => _closed = null;

            /// <summary>For this many seconds, or until tomorrow if it's 0.</summary>
            public void Close(bool died, int seconds) => (_closed, _opensAt) =
                ((died ? "you died in there" : "you've cleaned it out") + (seconds == 0 ? " today" : ""), seconds == 0 ? 0 : Time.unscaledTime + seconds);

            /// <summary>They've drawn the curtains, or moved something.</summary>
            public void Becomes(HouseLayout house, int look) => (House, Look, _casing) = (house, look, null);

            public readonly HashSet<string> Filmed = new HashSet<string>();

            public Vector3 ToStreet(Vector3 p) => At + Quaternion.Euler(0, Yaw, 0) * p;
            public Vector3 FromStreet(Vector3 p) => Quaternion.Euler(0, -Yaw, 0) * (p - At);

            /// <summary>The same, for the rules.</summary>
            public HouseFrame Frame => new HouseFrame(At.ToRules(), Yaw);

            /// <summary>Just outside the front door, or the front of the yard if there isn't one.</summary>
            public Vector3 Doorstep => House.TryGetFrontDoor(out var door, out var outward)
                ? ToStreet((door.Center + outward * 1.2f).ToUnity())
                : ToStreet(new Vector3(HouseLayout.LotSize / 2f, 0, -1.5f));
        }

        readonly List<Lot> _lots = new List<Lot>();
        float _nextLook;
        Lot _within; // the one you're in
        int _perSide;
        Vector3 _eyes; // on the street, the last we heard

        // The house going up down the street, a step a frame, and the break-in it was started for.
        Lot _going;
        HouseView _goingView;
        BreakIn _goingFor;
        System.Collections.IEnumerator _goingSteps;

        /// <summary>As far along the street as you can go.</summary>
        public float End => Road.NorthEnd(_perSide);

        /// <summary>The middle of a square's storage lot, on the road.</summary>
        static Vector3 StorageAt(int square) => new Vector3(StorageLot.Middle(square).X, 0, StorageLot.Middle(square).Y);

        /// <summary>How far along the street the phone booth is.</summary>
        public const float PayphoneAt = -6.9f;

        /// <summary>Everything in every house is put out and lit, however far off. For the wall of screens, which looks at all of it.</summary>
        public bool ShowAll { get; set; }

        public bool IsWithin(Lot lot) => lot == _within;

        /// <summary>The storage lot with your unit in it. Every square has one.</summary>
        public StorageYard Storage { get; private set; }

        /// <summary>Yours, wherever it's parked. Null until you've been out here.</summary>
        public YourVan Van { get; private set; }
        public YourVan ParkVan(StreetPlayer.Pose at)
        {
            if (Van) Van.Park(at);
            else Van = YourVan.Create(this, at);
            return Van;
        }
        StorageYard[] _yards;
        public IReadOnlyList<StorageYard> Yards => _yards;

        /// <summary>The storage lot this spot on the street is on, or null.</summary>
        public StorageYard YardAt(Vector3 p) => StorageLot.SquareAt(p.x, p.z) is >= 0 and var square && square < _yards.Length ? _yards[square] : null;

        /// <summary>Which unit's yours, or -1 if you're still waiting for one, and how many floors each lot has by now.</summary>
        public void HearStorage(int unit, int[] floors)
        {
            for (int i = 0; i < _yards.Length; i++)
            {
                if (floors != null && i < floors.Length) _yards[i].Grow(floors[i]);
                _yards[i].Settle(unit);
                if (_yards[i].IsMine) Storage = _yards[i];
            }
        }
        public JailHouse Station { get; private set; }
        public LaundryTruck Laundry { get; private set; }
        public CityHallHouse Hall { get; private set; }

        public IReadOnlyList<Lot> Lots => _lots;
        public Lot Mine { get; private set; }

        /// <summary>What the server calls it.</summary>
        /// <summary>The number on the house there, unless it's been given one.</summary>
        public static int AddressOf(int lot) => 100 + lot / 2 * 4 + (lot % 2 == 0 ? 1 : 2);

        /// <summary>What's ringing around here, if you're online.</summary>
        public PhoneBells Bells;

        public int NumberOf(Lot lot) => _lots.IndexOf(lot);

        /// <summary>What a photo of this lot is called on the roll. Anything that isn't a lot is the street.</summary>
        public string NameOfLot(int n) => n >= 0 && n < _lots.Count ? _lots[n].Label : "The street";

        /// <summary>The street a lot is on.</summary>
        public static string StreetOf(int lot) => Road.NameOf(Road.StreetOfHouse(lot / 2));

        /// <summary>A lot's number and its street, unless it's been given a number of its own.</summary>
        public static string AddressOfLot(int lot) => $"{AddressOf(lot)} {StreetOf(lot)}";

        /// <summary>How far the street is turned at the moment.</summary>
        public float Turn => transform.eulerAngles.y;

        /// <summary>The bank and the bosses take calls from it. The fence only picks up for a number he knows.</summary>
        public Transform Payphone { get; private set; }

        /// <summary>The people from the power company, and the rest of them.</summary>
        public CrewsAtWork Crews { get; private set; }

        /// <summary>Krampus, on December nights.</summary>
        public Prowling Prowling { get; private set; }

        public StreetLife Life { get; private set; }

        /// <summary>The vans that people on foot have to keep out of the way of.</summary>
        public Traffic Traffic { get; private set; }

        /// <summary>The other players out on the street, once there's a connection to hear them.</summary>
        public Passersby Passersby { get; set; }

        /// <summary>What's been sprayed on every wall, or null when you're offline. (0.8.10)</summary>
        public Murals Murals { get; set; }
        public BallCourts Balls { get; set; }
        public TrashCans Cans { get; private set; }

        bool _gently; // being opened with only your own house up. KeepNear puts up the rest, a step a frame

        /// <summary>
        /// Lots are numbered along the road, with even ones on the outside of the square. Without a plan, you're offline. Gently is for when
        /// nobody's out there yet, and it mustn't stop the picture.
        /// </summary>
        public static Neighborhood Open(HouseLayout mine, OnlineHouse.StreetPlan plan = null, bool gently = false)
        {
            int myLot = plan?.MyLot ?? 2, last = plan == null ? myLot : plan.Neighbors.Select(n => n.Lot).Append(myLot).Max();
            var street = new GameObject("Neighborhood").AddComponent<Neighborhood>();
            street._perSide = Patrols.SideOf(last);
            street._gently = gently;
            street._offline = plan == null;
            street.BuildGround();
            street.Traffic = new Traffic(street);
            street.Crews = CrewsAtWork.Open(street);
            street.Prowling = Prowling.Open(street);
            street.Life = StreetLife.Open(street, street._perSide);
            Skins.MyLot = myLot;
            var (home, _) = Road.Lot(myLot);
            street._eyes = new Vector3(home.X, 0, home.Y);
            street._yards = Enumerable.Range(0, Road.SquaresFor(street._perSide)).Select(square => StorageYard.Build(street.transform, square, 1)).ToArray();
            int near = myLot / 2 / Road.PerSquare;
            street.Storage = street._yards[Mathf.Min(near, street._yards.Length - 1)];
            street.HearStorage(plan?.MyUnit ?? near * StorageLot.PerSquare + StorageLot.DoorOf(myLot) - 1, plan?.Floors);
            street.Station = JailHouse.Build(street.transform);
            street.Laundry = LaundryTruck.Build(street.transform);
            street.Hall = CityHallHouse.Build(street.transform);
            for (int i = 0; i < street._perSide * 2; i++)
            {
                bool isMine = i == myLot;
                var (corner, yaw) = Road.Lot(i);
                var neighbor = plan?.Neighbors.Find(n => n.Lot == i);
                var lot = new Lot
                {
                    IsMine = isMine, HasSign = i == plan?.YardLot, Street = StreetOf(i),
                    Neighbor = neighbor,
                    Insured = neighbor?.Insured == true,
                    CanRob = !isMine && (neighbor == null || neighbor.CanRob), Taped = isMine ? plan?.MyTaped == true : neighbor?.Taped == true,
                    Number = isMine && Application.isEditor ? DevelopersNumber : (isMine ? plan?.MyNumber : neighbor?.Number) is int given and > 0 ? given : AddressOf(i),
                    House = isMine ? mine : neighbor != null ? neighbor.House : StandIns.For(i),
                    Yaw = yaw, At = new Vector3(corner.X, 0, corner.Y),
                };
                lot.Look = lot.NewestLook = neighbor?.Look ?? (isMine ? plan?.MyLook ?? 0 : 0);
                if (plan != null && System.Array.Find(plan.Closed, c => c.lot == i) is { } closed) lot.Close(closed.died, closed.left);
                if (isMine) street.Mine = lot;
                street._lots.Add(lot);
                street.Rebuild(lot);
            }
            street._gently = false;
            street.GrowWild();
            street.Blinds = Blinds.Hang(street);
            street.Cans = TrashCans.Open(street);
            street._opened = true;
            return street;
        }

        // Kept for when they're back from building or the tapes (docs/plan-seamless.md, step 5)

        const float InFrontOfThem = 40;
        Lot _left; // the one they were in when it was hidden
        readonly List<AudioSource> _wasPlaying = new List<AudioSource>();

        /// <summary>The street they live on, and not one that's only for a lesson.</summary>
        public bool Stays { get; set; }

        /// <summary>
        /// Out of sight, with everything on it stopped, until Show. A house that was still going up is given up on, and so is the inside of
        /// the one they were in.
        /// </summary>
        public void Hide()
        {
            if (!gameObject.activeSelf) return;
            foreach (var lot in _swaps.Keys.ToList())
            {
                if (_swaps[lot] is { } swap && (swap.Behind || swap.Owes)) TakeDown(lot); // it's the inside of it that's up
                CallOff(lot);
            }
            _guessed = null;
            StopGoing();
            _left = _within;
            if (_left != null) TakeDown(_left);
            _within = null;
            // Any police that are still around by then are put back by what the server says.
            foreach (var car in GetComponentsInChildren<PoliceCar>(true)) Destroy(car.gameObject);
            if (GetComponent<SharedPolice>() is { } police && police) police.ForgetAll();
            // Switching something off stops its sound for good. One that's only paused still knows how far it was.
            _wasPlaying.Clear();
            foreach (var source in GetComponentsInChildren<AudioSource>())
                if (source.loop && source.clip && (source.isPlaying || source.timeSamples > 0)) _wasPlaying.Add(source);
            gameObject.SetActive(false);
        }

        /// <summary>The house itself goes, and the lot's left ready for putting it up again.</summary>
        void TakeDown(Lot lot)
        {
            if (lot.View) Destroy(lot.View.gameObject);
            lot.View = null;
            lot.Watched = null;
            lot.Job = new BreakIn(lot.House);
            (lot.Living, lot.Burglar) = (false, null);
            LeaveMarks(lot);
        }

        public void Show()
        {
            if (gameObject.activeSelf) return;
            gameObject.SetActive(true);
            foreach (var source in _wasPlaying)
                if (source && source.isActiveAndEnabled && !source.isPlaying) source.Play();
            _wasPlaying.Clear();
            _nextLook = 0;
        }

        /// <summary>
        /// Catches up with what's changed since it was hidden. Yours is always put up again, or left for whoever's going straight in.
        /// Anybody else's gets swapped as it would with you out there. Stale is when how much of them we're given has changed. False if it
        /// isn't the same street any more, and then nothing's been touched.
        /// </summary>
        public bool CatchUp(HouseLayout mine, OnlineHouse.StreetPlan plan, bool goingIn, bool stale = false)
        {
            int myLot = plan?.MyLot ?? 2, last = plan == null ? myLot : plan.Neighbors.Select(n => n.Lot).Append(myLot).Max();
            if (_offline != (plan == null) || !StreetReturn.IsSame(_perSide, NumberOf(Mine), last, myLot)) return false;
            static (string, bool, int)? As(OnlineHouse.Neighbor who) => who == null ? ((string, bool, int)?)null : ($"{who.Name} {who.Number} {who.IsOurs}", who.IsMyShop, who.Look); // only operators are told a name
            for (int i = 0; i < _lots.Count; i++)
            {
                var lot = _lots[i];
                var neighbor = plan?.Neighbors.Find(n => n.Lot == i);
                bool left = lot == _left, sign = i == plan?.YardLot, signed = lot.HasSign != sign, taped = lot.IsMine ? plan?.MyTaped == true : neighbor?.Taped == true;
                lot.Reopen();
                if (plan != null && System.Array.Find(plan.Closed, c => c.lot == i) is { } closed) lot.Close(closed.died, closed.left);
                (lot.HasSign, lot.CanRob, lot.Insured) = (sign, !lot.IsMine && (neighbor == null || neighbor.CanRob), neighbor?.Insured == true);
                if (lot.Taped != taped)
                {
                    lot.Taped = taped;
                    if (lot.View) lot.View.ShowTape(lot.Taped || lot.Crossed);
                }
                if (plan != null) lot.Filmed.Clear(); // the server says what's been filmed
                if (lot.IsMine)
                {
                    (lot.House, lot.Look, lot.NewestLook) = (mine, plan?.MyLook ?? 0, plan?.MyLook ?? 0);
                    if (!goingIn) Rebuild(lot);
                    continue;
                }
                var (was, wasRich, wasEven) = (As(lot.Neighbor), lot.Neighbor?.Rich ?? 0, lot.Neighbor?.Even ?? 0);
                lot.Neighbor = neighbor;
                if (plan != null) lot.Number = neighbor?.Number is int given and > 0 ? given : AddressOf(i);
                bool dressed = signed || wasRich != (neighbor?.Rich ?? 0) || wasEven != (neighbor?.Even ?? 0);
                // What's been heard since the last time it was put up counts too, or it'd be fetched all over again.
                if (!StreetReturn.IsNew(was is { } old ? (old.Item1, old.Item2, lot.Look) : was, As(neighbor), left || dressed || stale && neighbor != null)) continue;
                var (house, look) = (neighbor?.House ?? (left || was != null || _offline ? StandIns.For(i) : lot.House), neighbor?.Look ?? 0);
                lot.NewestLook = look;
                if (left)
                {
                    // It's right behind them, so it has to be there.
                    lot.Becomes(house, look);
                    Rebuild(lot);
                }
                else Renew(lot, house, look);
            }
            if (plan != null) HearStorage(plan.MyUnit, plan.Floors);
            _left = null;
            // They may have been a long way from home when it was hidden, and nothing should go up right in front of them.
            _eyes = new Vector3(Mine.At.x, 0, Mine.At.z);
            foreach (var lot in _lots)
                if (!lot.View && !lot.IsMine && Away(lot, _eyes) < InFrontOfThem) PutUp(lot);
            Physics.SyncTransforms();
            return true;
        }

        /// <summary>The houses with somebody at the window, looking at whatever's going on by them. (docs/plan-cops.md)</summary>
        public void HearLooking(int[] lots)
        {
            for (int i = 0; i < _lots.Count; i++) _lots[i].LooksOut = lots != null && System.Array.IndexOf(lots, i) >= 0;
        }

        /// <summary>Whose dogs somebody else's game has.</summary>
        public void Hear(OnlineHouse.DogOutText[] dogs)
        {
            for (int i = 0; i < _lots.Count; i++) _lots[i].ToldDog = dogs == null ? null : System.Array.Find(dogs, d => d.lot == i);
        }

        /// <summary>The nearest dog that's stopped for you, or is on its way back to its day, for everybody else. The lot is one more, so 0 is none.</summary>
        public (int yard, string dog) DogToTell(Vector3 here)
        {
            int best = -1;
            float nearest = 40;
            for (int i = 0; i < _lots.Count; i++)
            {
                if (_lots[i] == _within || _lots[i].Dog is not { IsOff: true } dog) continue;
                float away = Vector3.Distance(_lots[i].ToStreet(dog.State.Position.ToUnity()), here);
                if (away < nearest) (best, nearest) = (i, away);
            }
            return best < 0 ? (0, null) : (best + 1, _lots[best].Dog.Text);
        }

        /// <summary>Turns on people's sprinklers, and notes whose houses look different by now.</summary>
        public void Hear(OnlineHouse.FrontText[] fronts)
        {
            for (int i = 0; i < _lots.Count; i++)
            {
                var lot = _lots[i];
                bool living = lot == _within && lot.Job.Living && !lot.Job.Shopping;
                var front = System.Array.Find(fronts, f => f.lot == i);
                if (lot == _within && !living) continue;
                lot.NewestMarks = front?.marks ?? 0;
                if (front != null) lot.NewestLook = front.look;
                if (front != null && front.taped != lot.Crossed)
                {
                    lot.Crossed = front.taped;
                    if (lot.View && lot != _within) lot.View.ShowTape(lot.Taped || lot.Crossed);
                }
                if (front == null || front.sprinklers <= 0) continue;
                float until = Time.unscaledTime + front.sprinklers;
                if (lot.Sprinklers) lot.Sprinklers.Until = until;
                else lot.Sprinklers = Sprinklers.TurnOn(transform, lot.At, lot.Yaw, until);
            }
        }

        /// <summary>
        /// A house that's changed since it was put up here, or null. If it's yours, that wasn't you. One that's being built already is left
        /// alone, or somebody on their way in there would never get in.
        /// </summary>
        public Lot OutOfDate => _lots.Find(l => (l.Neighbor != null || l.IsMine) && l != _within && l.Watched == null && l.NewestLook > l.Look && !_swaps.ContainsKey(l));

        /// <summary>Has every neighbor's house fetched again, because how much of them we're given has changed.</summary>
        public void MarkAllStale()
        {
            foreach (var lot in _lots)
            {
                if (lot.Neighbor == null || lot == _within) continue;
                lot.Look = -1;
                if (_swaps.TryGetValue(lot, out var swap) && swap.Look != null) swap.Look = -1; // it's from before, too
            }
        }

        /// <summary>The break-in that was being shown here is over. The house goes back up as it is now.</summary>
        public void StopShowing(Lot lot)
        {
            lot.Watched = null;
            if (lot == _within) return;
            Rebuild(lot);
            lot.Look = -1;
        }

        /// <summary>True if somebody's sprinklers are hitting this spot.</summary>
        public bool IsSprayed(Vector3 p)
        {
            var lot = LotBeside(p);
            if (lot == null || !lot.SprinklersOn) return false;
            var (along, left) = Road.From(p.x, p.z);
            return Rules.Front.Sprays(NumberOf(lot), along, p.y, left);
        }

        /// <summary>
        /// Puts a lot's house up again, with everything back where it was. Showing is somebody else's break-in, to put up in its place.
        /// One too far off to see is only made ready, and goes up when somebody comes near.
        /// </summary>
        // What a burglar left broken or standing open, still that way from the street once they've gone. (Issue 13)
        readonly Dictionary<Lot, List<(Edge edge, EntityKind kind, EntityState state)>> _marks = new Dictionary<Lot, List<(Edge, EntityKind, EntityState)>>();

        /// <summary>Remembers the windows and doors a break-in left changed. Null forgets them, when it's robbed again.</summary>
        public void Mark(Lot lot, BreakIn job)
        {
            if (job == null)
            {
                _marks.Remove(lot);
                return;
            }
            var marks = new List<(Edge, EntityKind, EntityState)>();
            for (int i = 0; i < job.Windows.Count; i++)
                if (job.StateOf(EntityKind.Window, i) != 0) marks.Add((job.Windows[i], EntityKind.Window, job.States[job.Id(EntityKind.Window, i)]));
            for (int i = 0; i < job.Doors.Count; i++)
                if (job.StateOf(EntityKind.Door, i) != 0) marks.Add((job.Doors[i], EntityKind.Door, job.States[job.Id(EntityKind.Door, i)]));
            _marks[lot] = marks;
        }

        /// <summary>One whose doors and windows aren't how the server says somebody's left them, or null.</summary>
        public Lot OutOfMarks => _lots.Find(l => l.NewestMarks != l.Marks && l != _within && l.Watched == null && !_swaps.ContainsKey(l));

        /// <summary>What the server says is broken or standing open here, which everybody sees the same.</summary>
        public void HearMarks(Lot lot, int marks, Dictionary<string, EntityState> left)
        {
            lot.Marks = lot.NewestMarks = marks;
            var plain = new BreakIn(lot.House);
            var found = new List<(Edge, EntityKind, EntityState)>();
            foreach (var (kind, index, id) in plain.Everything())
                if (kind is EntityKind.Door or EntityKind.Window && left.TryGetValue(Leftovers.KeyOf(kind, plain.States[id]), out var state))
                    found.Add(((kind == EntityKind.Window ? plain.Windows : plain.Doors)[index], kind, state));
            if (found.Count > 0) _marks[lot] = found;
            else _marks.Remove(lot);
            if (lot == _within || lot.Living || lot.Watched != null || lot.Job.States.Length != plain.States.Length) return; // it's put up with them next time
            foreach (var (kind, index, id) in plain.Everything())
                if (kind is EntityKind.Door or EntityKind.Window) lot.Job.States[id] = plain.States[id];
            LeaveMarks(lot);
            if (!lot.View) return;
            foreach (var (kind, index, id) in plain.Everything())
                if (kind is EntityKind.Door or EntityKind.Window) lot.View.Show(id, lot.Job.States[id]);
        }

        static bool Same(Edge a, Edge b) => a.X == b.X && a.Z == b.Z && a.Y == b.Y && a.AlongX == b.AlongX;

        void LeaveMarks(Lot lot)
        {
            if (!_marks.TryGetValue(lot, out var marks)) return;
            var job = lot.Job;
            foreach (var (edge, kind, state) in marks)
            {
                var edges = kind == EntityKind.Window ? job.Windows : job.Doors;
                int index = edges.FindIndex(e => Same(e, edge));
                if (index >= 0) job.States[job.Id(kind, index)] = state;
            }
        }

        public void Rebuild(Lot lot, bool living = false, BreakIn showing = null, string burglar = null)
        {
            if (lot.View) Destroy(lot.View.gameObject);
            lot.View = null;
            if (_going == lot) StopGoing();
            CallOff(lot);
            lot.Watched = null;
            lot.Job = showing ?? new BreakIn(lot.House, living: living);
            if (showing == null && !living) LeaveMarks(lot);
            (lot.Living, lot.Burglar) = (living, burglar);
            if (showing != null || MustStayUp(lot) || !_gently && Away(lot, _eyes) < PutUpWithin) PutUp(lot);
        }

        /// <summary>
        /// The same as Rebuild, for a house that's right in front of somebody: the old one stays up while the new one's built out of sight,
        /// a bit each frame, and then they change places. False if the street's gone by then, or the lot's been given another house.
        /// </summary>
        public Task<bool> Swap(Lot lot, HouseLayout house, bool living = false, bool shopping = false) => Swap(lot, house, living, shopping, false);

        const float PeopleWait = 3; // seconds

        /// <summary>
        /// The same, for the house you've just come out of. Nobody waits for it, and any police on their way there keep coming. Somebody
        /// in cuffs may still be standing in it, and then it stays as it is until they're not.
        /// </summary>
        public async void SwapBehind(Lot lot, System.Func<bool> stillInIt = null)
        {
            var was = lot.View;
            if (was) was.Vacate();
            _known.Add(lot);
            // The ones from the job stay till the server's said where they are, and then everybody sees the same ones.
            float waits = was && was.HasPeopleLeft && Passersby ? Time.time + PeopleWait : 0;
            if (stillInIt != null || waits > 0)
                do
                {
                    await Awaitable.NextFrameAsync(); // whoever's asking may not be out there yet
                    if (!this || !was) return;
                    bool late = Time.time > waits;
                    was.SendOff(late || GetComponent<SharedPolice>() is { } police && police && police.HasOfficers(lot), late || GetComponent<SharedResidents>() is { } residents && residents && residents.Shows(lot));
                }
                while (stillInIt?.Invoke() == true || was.HasPeopleLeft);
            if (!this || lot.View != was) return; // it's been swapped for something newer
            if (_swaps.TryGetValue(lot, out var newer))
            {
                newer.Owes = true; // they're already on their way back in
                return;
            }
            await Swap(lot, lot.House, false, false, true);
        }

        /// <summary>
        /// The house here has changed, maybe right in front of somebody. The old one stays up until the new one's ready. If they go in
        /// first, it's called off, and it's still out of date once they're out again.
        /// </summary>
        public async void Renew(Lot lot, HouseLayout house, int look)
        {
            if (!gameObject.activeSelf) return; // it's still out of date when they're back
            if (lot.View)
            {
                await Swap(lot, house, false, false, false, look: look);
                return;
            }
            lot.Becomes(house, look);
            if (MustStayUp(lot))
            {
                Rebuild(lot);
                return;
            }
            // KeepNear puts it up, a bit each frame.
            if (_going == lot) StopGoing();
            lot.Job = new BreakIn(house);
            (lot.Living, lot.Burglar) = (false, null);
            LeaveMarks(lot);
        }

        /// <summary>
        /// Builds the house a lot's about to become, for somebody who's still walking around in the one that's there. It takes its place at
        /// FinishSwap. False if it was called off first.
        /// </summary>
        public async Task<bool> GetReady(Lot lot, HouseLayout house, bool living = false, bool shopping = false)
        {
            if (living || shopping || !_swaps.TryGetValue(lot, out var guess) || !guess.IsGuess) return await Swap(lot, house, living, shopping, false, wait: true);
            if (!Foresight.WasRight(guess.House, house))
            {
                _known.Add(lot); // it's no good guessing at this one
                return await Swap(lot, house, false, false, false, wait: true);
            }
            // It's the one that's been going up since they came up the path.
            (guess.IsGuess, guess.For, guess.House.Start) = (false, house, house.Start);
            guess.Job.States[guess.Job.Me.Id].Position = house.Start;
            while (!guess.Built)
            {
                await Awaitable.NextFrameAsync();
                if (!this) return false;
                if (guess.Done || !guess.View) return guess.Done;
            }
            return true;
        }

        /// <summary>They're going in, so the house that was got ready takes its place. False if it isn't there any more.</summary>
        public bool GoIn(Lot lot, HouseLayout house)
        {
            if (!_swaps.TryGetValue(lot, out var swap) || swap.House != house && swap.For != house) return false;
            FinishSwap(lot);
            return true;
        }

        // One of our own houses goes up while somebody's still walking to its door (docs/plan-one-body.md, step 3d)

        const float GuessWithin = 7, GuessPast = 11, KnownPast = 40; // meters from the doorstep
        Lot _guessed;
        readonly HashSet<Lot> _known = new HashSet<Lot>(); // been in there, or guessed wrong, so there's no guessing again until they've been away

        /// <summary>With somebody on foot here, or null if there isn't.</summary>
        public void Guess(Vector3? feet)
        {
            float Off(Lot lot) => feet is { } at ? Vector3.Distance(lot.Doorstep, at) : float.MaxValue;
            if (_guessed != null && (!_swaps.TryGetValue(_guessed, out var guess) || !guess.IsGuess)) _guessed = null; // it's been used, or called off
            if (_guessed != null && Off(_guessed) > GuessPast)
            {
                CallOff(_guessed);
                _guessed = null;
            }
            if (feet == null) return;
            if (_known.Count > 0) _known.RemoveWhere(l => Off(l) > KnownPast);
            if (_guessed != null || _going != null || LotBeside(feet.Value) is not { } near || !near.View || Off(near) > GuessWithin) return;
            if (near.Neighbor != null || near.IsMine || !near.CanRob || near == _within || near.Watched != null || _known.Contains(near) || _swaps.ContainsKey(near)) return;
            _guessed = near;
            StartOn(near);
        }

        async void StartOn(Lot lot) => await Swap(lot, Foresight.Guess(NumberOf(lot)), false, false, false, wait: true, guess: true);

        /// <summary>It isn't wanted after all.</summary>
        public void NeverMind(Lot lot, HouseLayout house)
        {
            if (_swaps.TryGetValue(lot, out var swap) && (swap.House == house || swap.For == house))
            {
                CallOff(lot);
                if (swap.Owes) SwapBehind(lot);
            }
        }

        async Task<bool> Swap(Lot lot, HouseLayout house, bool living, bool shopping, bool behind, bool wait = false, int? look = null, bool guess = false)
        {
            bool owes = _swaps.TryGetValue(lot, out var last) && (last.Behind || last.Owes);
            CallOff(lot);
            var job = new BreakIn(house, living: living, shopping: shopping);
            var view = HouseView.Begin(job, onStreet: true);
            view.transform.SetParent(transform, false);
            view.transform.localPosition = Vector3.down * OutOfSight;
            var swap = _swaps[lot] = new Swapping { House = house, Job = job, View = view, Steps = view.Steps(job), Living = living, Behind = behind, Look = look, IsGuess = guess, Owes = owes };
            while (Work(swap.Steps, swap.IsGuess ? NearFrame : wait ? DoorFrame : SwapFrame)) // nobody's waiting for a guess
            {
                await Awaitable.NextFrameAsync();
                if (!this) return false;
                if (swap.Done || !swap.View) return swap.Done;
            }
            swap.Built = true;
            if (!wait) Trade(lot, swap);
            return true;
        }

        /// <summary>A house being built out of sight, to go where another one is.</summary>
        sealed class Swapping
        {
            public HouseLayout House;
            public BreakIn Job;
            public HouseView View; // null once it's been called off
            public System.Collections.IEnumerator Steps;
            public bool Living, Behind, Built, Done;
            public bool IsGuess; // nobody's asked for it yet
            public bool Owes; // they'd only just left, so if this is called off, the inside still has to be swapped for the outside
            public HouseLayout For; // the one they were told about, when it was guessed right
            public int? Look; // which version of a neighbor's house it is, when that's why it's going up
        }

        readonly Dictionary<Lot, Swapping> _swaps = new Dictionary<Lot, Swapping>(); // one to a lot, and the latest wins

        /// <summary>Builds the rest of whatever's on its way to this lot at once, because somebody needs it now.</summary>
        public void FinishSwap(Lot lot)
        {
            if (!_swaps.TryGetValue(lot, out var swap)) return;
            while (swap.Steps.MoveNext()) { }
            Trade(lot, swap);
        }

        void CallOff(Lot lot)
        {
            if (!_swaps.Remove(lot, out var swap)) return;
            if (swap.View) Destroy(swap.View.gameObject);
            swap.View = null;
        }

        void Trade(Lot lot, Swapping swap)
        {
            _swaps.Remove(lot);
            swap.Done = true;
            var view = swap.View;
            if (_going == lot) StopGoing();
            if (lot.View)
            {
                bool shop = swap.Job.Shopping || lot.Job.Shopping; // in or out, whoever's out front is still out there
                if (swap.Behind || shop)
                    foreach (var car in lot.View.GetComponentsInChildren<PoliceCar>()) car.transform.SetParent(view.transform, false);
                if ((swap.Look != null || swap.Behind || shop) && GetComponent<SharedPolice>() is { } police && police) police.Move(lot, view.transform);
                Destroy(lot.View.gameObject);
            }
            lot.Watched = null;
            if (swap.Look is { } look) lot.Becomes(swap.House, look);
            (lot.House, lot.Job, lot.Living, lot.Burglar) = (swap.House, swap.Job, swap.Living, null);
            if (!swap.Living) LeaveMarks(lot);
            view.transform.SetLocalPositionAndRotation(lot.At, Quaternion.Euler(0, lot.Yaw, 0));
            Finish(lot, view);
        }

        const float OutOfSight = 300, SwapFrame = 8, DoorFrame = 12, NearFrame = 4; // meters, then milliseconds of building in one frame

        /// <summary>Builds for about this long, and always at least one step. False once there's nothing left to do.</summary>
        static bool Work(System.Collections.IEnumerator steps, float milliseconds)
        {
            long began = Stopwatch.GetTimestamp();
            do
                if (!steps.MoveNext()) return false;
            while ((Stopwatch.GetTimestamp() - began) * 1000f / Stopwatch.Frequency < milliseconds);
            return true;
        }

        /// <summary>Puts up a house that's been left out because it was too far off. Does nothing if it's up.</summary>
        public void PutUp(Lot lot)
        {
            if (lot.View) return;
            if (_going == lot && _goingFor == lot.Job)
            {
                while (_goingSteps.MoveNext()) { }
                Finish(lot, _goingView);
                (_going, _goingView, _goingSteps, _goingFor) = (null, null, null, null);
                return;
            }
            if (_going == lot) StopGoing();
            var view = HouseView.Build(lot.Job, onStreet: true, burglar: lot.Burglar);
            view.transform.SetParent(transform, false);
            view.transform.SetLocalPositionAndRotation(lot.At, Quaternion.Euler(0, lot.Yaw, 0));
            Finish(lot, view);
        }

        /// <summary>A house that's been built, put on its lot as it is now.</summary>
        void Finish(Lot lot, HouseView view)
        {
            lot.View = view;
            lot.View.ShowNumber(lot.Number);
            if (lot.HasSign)
            {
                // On the lawn, off to the side of the front door that has more room.
                var sign = new GameObject("Yard of the Month").transform;
                sign.SetParent(lot.View.transform, false);
                float door = lot.House.TryGetFrontDoor(out var edge, out _) ? edge.Center.X : 0;
                sign.SetLocalPositionAndRotation(new Vector3(door + (door < HouseLayout.LotSize / 2f ? 2.5f : -2.5f), -0.03f, -1.4f), Quaternion.Euler(0, 180, 0));
                StreetSign.PutUpYardOfTheMonth(sign);
            }
            if ((lot.Taped || lot.Crossed) && !lot.Living) lot.View.TapeOff();
            if (lot.Neighbor is { Rich: > 0 } well && !lot.Living)
            {
                lot.View.LooksWellOff(well.Rich, _lots.IndexOf(lot)); // (0.8)
                _wantCars.Remove(lot);
                if (well.Rich >= 2 && !GetTheirCar(lot)) _wantCars.Add(lot);
            }
            if (lot.Neighbor is { Even: > 0 } && !lot.Living) lot.View.MarkedForEven(); // (0.8)
            if (lot.Neighbor == null && !lot.IsMine) Festive.Dress(lot.View.transform, lot.House, _lots.IndexOf(lot), System.DateTime.UtcNow);
            Winter.Dress(lot.View.transform, lot.House, _lots.IndexOf(lot), lot.Neighbor == null && !lot.IsMine, System.DateTime.UtcNow);
            lot.View.Show(lot.Job.States);
            lot.View.Settle();
            if (lot != _within && lot.Dog is { IsHere: true } dog) view.ShowDog(dog.State, 0, dog.Petted); // it was there a moment ago
            lot.View.Robber.gameObject.SetActive(false);
            Physics.SyncTransforms();
            _nextLook = 0;
        }

        /// <summary>Somebody with money has a car of their own, where the street's would be.</summary>
        bool GetTheirCar(Lot lot)
        {
            var spot = lot.ToStreet(lot.House.Van.ToUnity() + Vector3.left * 7);
            var (along, left) = Road.From(spot.x, spot.z);
            var inTheWay = _cars.Where(c => Mathf.Abs(c.car.Along - along) < 6 && c.car.Left * left > 0).ToList();
            // Not in front of anybody. It's there the next time they come by.
            if (_opened && inTheWay.Exists(c => c.root && CanBeSeen(c.root.transform.localPosition))) return false;
            foreach (var taken in inTheWay)
            {
                taken.root.SetActive(false);
                Destroy(taken.root);
                _cars.Remove(taken);
            }
            lot.View.ParkTheirCar(lot.Neighbor.Rich, _lots.IndexOf(lot));
            return true;
        }

        readonly List<Lot> _wantCars = new List<Lot>(); // somebody's watching the spot
        bool _opened;

        /// <summary>Whether whoever's looking could make out something this big at this spot on the street, or it's lost in the haze.</summary>
        public bool CanBeSeen(Vector3 at) => (at - _eyes).magnitude < RenderSettings.fogEndDistance + 8;

        bool MustStayUp(Lot lot) => ShowAll || lot.IsMine || lot == _within || lot.Watched != null;

        /// <summary>Every house this near to whoever's looking has been put up.</summary>
        public bool IsUpWithin(float meters) => _lots.All(l => l.View || Away(l, _eyes) > meters);

        /// <summary>How far a spot on the street is from the lot, or 0 inside it.</summary>
        static float Away(Lot lot, Vector3 here)
        {
            var p = lot.FromStreet(here);
            const float size = HouseLayout.LotSize;
            return new Vector2(p.x - Mathf.Clamp(p.x, 0, size), p.z - Mathf.Clamp(p.z, 0, size)).magnitude;
        }

        /// <summary>
        /// Puts up the nearest house that's missing, if it's close enough, and takes down any that are far off. A bit each frame, so driving
        /// along never stops for long. The whole street goes up when it all has to be seen.
        /// </summary>
        public void KeepNear(Vector3 eyes)
        {
            _eyes = transform.InverseTransformPoint(eyes);
            if (_wantCars.Count > 0) _wantCars.RemoveAll(l => !l.View || l.Living || !(l.Neighbor is { Rich: >= 2 }) || GetTheirCar(l)); // a house that isn't up gets it when it is
            if (_going != null)
            {
                if (_goingFor != _going.Job || _going.View || Away(_going, _eyes) > TakeDownPast && !MustStayUp(_going)) StopGoing();
                else
                {
                    if (!Work(_goingSteps, NearFrame))
                    {
                        Finish(_going, _goingView);
                        (_going, _goingView, _goingSteps, _goingFor) = (null, null, null, null);
                    }
                    return;
                }
            }
            Lot nearest = null;
            float best = ShowAll ? float.MaxValue : PutUpWithin;
            foreach (var lot in _lots)
            {
                float away = Away(lot, _eyes);
                if (lot.View && away > TakeDownPast && !MustStayUp(lot))
                {
                    Destroy(lot.View.gameObject);
                    lot.View = null;
                }
                else if (!lot.View && away < best) (nearest, best) = (lot, away);
            }
            if (nearest == null) return;
            (_going, _goingFor) = (nearest, nearest.Job);
            _goingView = HouseView.Begin(nearest.Job, onStreet: true, burglar: nearest.Burglar);
            _goingView.transform.SetParent(transform, false);
            _goingView.transform.SetLocalPositionAndRotation(nearest.At, Quaternion.Euler(0, nearest.Yaw, 0));
            _goingSteps = _goingView.Steps(nearest.Job);
        }

        /// <summary>Gives up on the house that was going up.</summary>
        void StopGoing()
        {
            if (_goingView) Destroy(_goingView.gameObject);
            (_going, _goingView, _goingSteps, _goingFor) = (null, null, null, null);
        }

        public Blinds Blinds { get; private set; }

        /// <summary>The lot you're in, or null out on the street.</summary>
        public Lot Within => _within;

        /// <summary>You're on your way out, and the dog's right here. It goes back to what it'd be doing from there.</summary>
        public void LeaveDog(Lot lot, EntityState dog)
        {
            if (lot.DogsDay is { } day) lot.Dog = new DogOutside(day, lot.House, dog);
        }

        /// <summary>The one on your doorstep. It's the street's, so it's still there while you're indoors.</summary>
        public Transform Newspaper { get; set; }

        /// <summary>You're going into this one, or null for back outside. The street stays where it is. (docs/plan-seamless.md, step 3a)</summary>
        public void Enter(Lot lot)
        {
            if (lot != null)
            {
                FinishSwap(lot);
                PutUp(lot);
            }
            _within = lot;
            lot?.View.LetIn();
            Physics.SyncTransforms();
            _nextLook = 0;
        }

        /// <summary>The lot whose house these feet are in, or null outdoors, given which it was the last time. (docs/plan-one-body.md, step 3c)</summary>
        public Lot InsideOf(Vector3 feet, Lot was) =>
            LotAt(feet) is { View: { } view } lot && view && Threshold.IsIn(lot.House, lot.Frame.InHouse(feet), lot == was) ? lot : null;

        /// <summary>The lot this spot on the street belongs to, yard included, or null on the road and sidewalk.</summary>
        public Lot LotAt(Vector3 p) => Mathf.Abs(Road.From(p.x, p.z).left) < Road.Edge ? null : LotBeside(p);

        /// <summary>The lot on this side of the road, level with this spot, or null at the corners and past the ends.</summary>
        public Lot LotBeside(Vector3 p)
        {
            var (along, left) = Road.From(p.x, p.z);
            int house = Road.HouseAt(along);
            return house < 0 || house >= _perSide || Mathf.Abs(left) > Road.Back ? null : _lots[house * 2 + (left > 0 ? 0 : 1)];
        }

        /// <summary>Lights what's worth lighting from here, and leaves out what's too far off to see.</summary>
        public void Look(Vector3 eyes, bool dark)
        {
            if (Time.time < _nextLook) return;
            _nextLook = Time.time + 0.25f;
            var here = transform.InverseTransformPoint(eyes);
            float inside = SeeInside * Settings.Reach, things = SeeThings * Settings.Reach;
            Station.Mind(here, dark);
            Hall.Mind(here, dark);
            for (int i = 0; i < _yards.Length; i++) _yards[i].SetLamps(dark && (here - StorageAt(i)).magnitude < StorageLot.Length / 2 + SeeThings);
            foreach (var lot in _lots)
            {
                if (!lot.View) continue;
                float away = Away(lot, here);
                lot.View.SetLamps(dark, ShowAll || lot.LooksOut || away < inside);
                lot.View.LightLookout(dark && lot.LooksOut && lot != _within);
                lot.View.ShowInside(ShowAll || away < things);
            }
        }

        bool _offline; // so nobody can walk in on a robbery

        /// <summary>One of ours lives there: it isn't a shop, and no player or burglar has it.</summary>
        public bool IsOurs(int lot) => lot >= 0 && lot < _lots.Count && _lots[lot] is { IsMine: false, Neighbor: null } ours && ours.House?.Business == null && !(_offline && ours == _within);

        /// <summary>Whether a shop hasn't been bought, or there's one of our own people in a house.</summary>
        public bool IsNobodys(int lot) => IsOurs(lot) || lot >= 0 && lot < _lots.Count && _lots[lot] is { IsMine: false, Neighbor: null, House: { Business: { } } };

        /// <summary>Whoever's at work in the shops, and at home in the houses that aren't anybody's, for anyone looking in.</summary>
        public void StaffShops(float hour, int today, Vector3 eyes, float dt, double clock)
        {
            var here = transform.InverseTransformPoint(eyes);
            for (int i = 0; i < _lots.Count; i++)
            {
                var lot = _lots[i];
                if (!lot.View) continue;
                if (lot.House.Business is { } open) lot.View.ShowOpen(open.IsOpenAt(hour) && lot.Closed == null);
                if (lot != _within && lot.Watched == null && lot.DogsDay is { } day)
                {
                    bool near = ShowAll || (lot.At - here).magnitude < (SeeThings + HouseLayout.LotSize) * Settings.Reach;
                    if (lot.Dog?.Round != day) lot.Dog = lot.Dog?.On(day) ?? new DogOutside(day); // still as far behind as it was (Issue 92)
                    if (lot.ToldDog is { } told) lot.Dog.Follow(new EntityState { Position = new System.Numerics.Vector3(told.x, told.y, told.z), Yaw = told.yaw, State = told.state }, told.hidden);
                    else lot.Dog.LetGo(lot.House);
                    var dog = lot.Dog.Run(BreakIn.ShiftTime(hour), near && lot.House.Business?.IsOpenAt(hour) != true, dt);
                    // The phone's ringing in there. One that's on its way somewhere barks as it goes.
                    bool barks = false;
                    if (Bells && !lot.Dog.Petted && !lot.Dog.Barks && Bells.DogHears(i) is { } bell)
                    {
                        if ((DogMode)dog.State == DogMode.Walking) barks = Dogs.AtBell(bell) == DogMode.Barking;
                        else dog.State = (int)Dogs.AtBell(bell);
                    }
                    lot.View.ShowDog(lot.Dog.IsHere ? dog : new EntityState { State = (int)RobberFlags.Absent }, dt, happy: lot.Dog.Petted, barks: barks);
                }
                if (lot == _within || lot.Watched != null || lot.Neighbor != null && lot.House.Business == null || lot.IsMine) continue;
                var shop = lot.House.Business;
                float late = shop == null ? Life.LateBy(Lives.IdOf(i)) + Life.LateHome(i) : 0;
                if (shop != null) lot.View.LetThrough(lot.View.FrontDoorAt is { } door && Life.IsSomebodyAt(door, 1.1f));
                else
                {
                    if (late != 0 && Lives.IsSettled(i, clock, late))
                    {
                        Life.Forgive(i);
                        late = 0;
                    }
                    lot.View.LetThrough(lot.Closed == null && Lives.IsDoorOpen(i, clock - late) && !Life.IsKeptIn(Lives.IdOf(i)));
                    lot.View.ShowMail(Lives.MailAt(i, clock));
                }
                lot.View.OtherSkin = shop?.ClerkOn(i) ?? Outfits.AtHome(Outfits.Resident(i), i);
                var clerk = ShowAll || (lot.At - here).magnitude < (SeeThings + HouseLayout.LotSize) * Settings.Reach
                    ? shop != null ? (lot.Clerk ??= new ClerkOnCall()).Run(shop, hour, Bells && Bells.Rings(i), Bells && Bells.IsClerkOnPhone(i), dt) : lot.Closed == null && (Lives.IsHome(i, clock, late) || Life.IsKeptIn(Lives.IdOf(i))) && lot.Resident is { } home
                        ? (lot.OnCall?.Home == home ? lot.OnCall : lot.OnCall = new ResidentOnCall(home)).Run(hour, Bells && Bells.Rings(i), Bells && Bells.IsClerkOnPhone(i), dt, Lives.Inside(home, i, clock - late)) : (EntityState?)null : null;
                if (clerk == null) lot.OnCall = null;
                if (lot.LooksOut && shop == null) clerk = new EntityState { Position = BreakIn.LookoutOf(lot.House), Yaw = 180 }; // straight at you
                lot.View.OtherOnPhone = clerk != null && (shop != null ? lot.Clerk.Talking : !lot.LooksOut && lot.OnCall != null && lot.OnCall.Talking); // at the window, they may not be anywhere else
                lot.View.ShowOther(lot.Job.OtherId, clerk ?? new EntityState { State = (int)RobberFlags.Absent }, dt);
            }
        }

        readonly List<(ParkedCar car, GameObject root)> _cars = new List<(ParkedCar, GameObject)>();

        /// <summary>Every car that parks along here, whether or not it's in right now. (OwnersCars)</summary>
        internal IReadOnlyList<(ParkedCar car, GameObject root)> Curb => _cars;

        /// <summary>Whether it's in its spot.</summary>
        public bool IsAtCurb(ParkedCar car) => _cars.Exists(c => c.car.Along == car.Along && c.car.Left == car.Left && c.root.activeSelf);

        /// <summary>True if one of the parked cars is here.</summary>
        public bool HitsCar(Vector3 p)
        {
            var (along, left) = Road.From(p.x, p.z);
            return Crews.IsInTheWay(p) || _cars.Any(c => c.root.activeSelf && Mathf.Abs(along - c.car.Along) < c.car.HalfLong + 0.1f && Mathf.Abs(left - c.car.Left) < c.car.HalfWide + 0.1f);
        }

        /// <summary>A police car or a crew's truck, which can drive into you as well as you into it. (Issue 22)</summary>
        public bool HitsMoving(Vector3 p) => Traffic.HitsOther(p);

        /// <summary>True on the road, or this much over the curb, and not past either end.</summary>
        public bool IsRoad(Vector3 p, float over)
        {
            float along = Road.From(p.x, p.z).along;
            return Road.IsTarmac(new System.Numerics.Vector2(p.x, p.z), over) && (!Road.IsMain(along) || along > Road.WestEnd + 1 && along < End - 1);
        }
    }
}
