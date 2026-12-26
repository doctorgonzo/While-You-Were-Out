using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    public enum EntityKind { Robber, Loot, Door, Window, Plate, ElectricFloor, Camera, SafeDoor, Wall, Tripwire, Trapdoor, Gear, Pit, Hanging, Other, Appliance, Dog, Treat, Snare, PhoneLine, AlarmWire }

    [Flags]
    public enum RobberFlags { None = 0, Crouched = 1, Airborne = 2, Light = 4, Swinging = 8, Dead = 16, Carrying = 32, Brick = 64, Saw = 128, Cutters = 256, Picks = 512, Plank = 1024, Doorstop = 2048, Mask = 4096, Down = 8192, Masked = 16384, Filming = 1 << 29, Checking = Filming, Shopping = Filming, Absent = 1 << 30, Petting = Absent, Steak = 1 << 31 } // 15 to 28 are what's on the belt

    public static class LootState { public const int Loose = 0, Held = 1, Pocketed = 2, InVan = 3, InSafe = 4, Nothing = 5; }

    public struct EntityState
    {
        public Vector3 Position;
        public float Yaw, Pitch;
        public int State; // RobberFlags, LootState, or 0/1 for open, cracked, smashed, pressed, live
    }

    public readonly struct EntityInfo
    {
        public readonly EntityKind Kind;
        public readonly int Index; // into the matching list in the layout
        public EntityInfo(EntityKind kind, int index) { Kind = kind; Index = index; }
    }

    public readonly struct LogLine
    {
        public readonly float Time;
        public readonly string Text;
        public LogLine(float time, string text) { Time = time; Text = text; }
    }

    public enum Outcome { InProgress, Escaped, Died, Proved, Busted }

    /// <summary>
    /// One break-in, and the only place that decides what happens in it. It knows nothing about Unity,
    /// so the server runs the same thing to check what a burglar's game says happened. The game reports
    /// where the robber is and what they are trying to do; every Try method checks the attempt and returns false if it isn't allowed.
    /// </summary>
    public sealed partial class BreakIn
    {
        public const float Reach = 2.7f;
        public const float VanReach = 4f;

        /// <summary>Seconds it takes to crack a safe.</summary>
        public const float CrackTime = 6f;

        /// <summary>Seconds it takes to saw through a wall.</summary>
        public const float SawTime = 5f;

        /// <summary>Seconds it takes to pick a lock.</summary>
        public const float PickTime = 10f;

        /// <summary>How far a brick goes.</summary>
        public const float ThrowReach = 9.5f;

        public const float EyeHeight = 1.65f;

        /// <summary>Feet higher than this clear a tripwire.</summary>
        public const float TripHeight = 0.3f;

        /// <summary>How much of a live tile's rim is safe, so a landing that looks clear is clear.</summary>
        public const float ElectricRim = 0.15f;

        /// <summary>How long a floor stays live once nobody's on the plate. Then the plate pops back up, ready to go again.</summary>
        public float LiveSeconds = 15;

        /// <summary>How long a paint can puts somebody on the floor for.</summary>
        public float DownSeconds = 2.5f;

        /// <summary>How long anyone can hold their breath, and how long a mask lasts in gas.</summary>
        public const float BreathSeconds = 10, MaskSeconds = 60;

        /// <summary>How far in front of it a motion sensor sees, and how fast it's safe to creep past one.</summary>
        public const float SensorRange = 5, CreepSpeed = 2;

        /// <summary>Seconds early that pianos land and breath runs out, for a server.</summary>
        public float Early;

        public readonly HouseLayout House;
        public readonly EntityInfo[] Entities;
        public readonly EntityState[] States;
        public readonly List<LogLine> Log = new List<LogLine>();
        public readonly List<Edge> Doors, Windows, Walls;

        /// <summary>What's left on the burglar's belt, apart from the crowbar.</summary>
        /// <summary>Everybody breaking in, in their own robber slots. The first is the one this game, or this referee, is about. (Issue 34)</summary>
        public readonly List<Robber> Robbers = new List<Robber> { new Robber() };

        /// <summary>The burglar everything here means when it doesn't say which.</summary>
        public Robber Me => Robbers[Acting];

        /// <summary>Which robber the rest of this is about, as a place in Robbers. A referee sets it to its own burglar before doing anything. (Step 3.2)</summary>
        public int Acting;

        /// <summary>How many burglars a house can hold at once.</summary>
        public const int MostRobbers = 4;

        /// <summary>And how many customers on top of that, who have places of their own. (docs/plan-seamless.md, step 1)</summary>
        public const int MostShoppers = 12, MostPeople = MostRobbers + MostShoppers;

        /// <summary>Who had each robber slot last, as a place in Robbers, or -1.</summary>
        readonly int[] _lastIn = Enumerable.Range(0, MostPeople).Select(k => k == 0 ? 0 : -1).ToArray();

        /// <summary>Whoever had a slot last, as a place in Robbers, or -1 if nobody's had it.</summary>
        public int LastIn(int slot) => slot < 0 || slot >= MostPeople ? -1 : _lastIn[slot];

        /// <summary>Somebody else comes in. Returns their place in Robbers.</summary>
        public int Join(Vector3 at, float yaw, bool customer = false)
        {
            // Somebody who's left has no use for theirs any more. One nobody's had comes first, and the first burglar's is the last resort.
            // A burglar who came in to shop has a customer's, so there's always one going.
            var burglars = Enumerable.Range(1, MostRobbers - 1).Append(0);
            var shoppers = Enumerable.Range(MostRobbers, MostShoppers);
            bool IsFree(int k) => _lastIn[k] < 0 || Robbers[_lastIn[k]].Left;
            var ours = (customer ? shoppers : burglars).Where(IsFree).OrderBy(k => _lastIn[k] >= 0).ToList();
            int slot = ours.Count > 0 ? ours[0] : (customer ? burglars : shoppers).First(IsFree);
            var robber = new Robber { Id = Id(EntityKind.Robber, slot), Time = Time, Customer = customer };
            int before = Crowd;
            Robbers.Add(robber);
            _lastIn[slot] = Robbers.Count - 1;
            States[robber.Id] = new EntityState { Position = at, Yaw = yaw };
            if (customer) return Robbers.Count - 1;
            Robbed = true;
            // The police are on their way already, and somebody else's racket gets them here sooner.
            if (PoliceTake != null && AlarmAt >= 0 && PoliceAt < float.MaxValue && PoliceAt > Time) ComeAt(Time + (PoliceAt - Time) * Noise(before) / Noise(Crowd));
            return Robbers.Count - 1;
        }

        /// <summary>The police come 15% faster for each burglar inside past the first: more people, more noise. Four get about two-thirds of the time.</summary>
        public const float NoisierEach = 0.15f;

        public static float Noise(int crowd) => 1 + NoisierEach * Math.Max(0, crowd - 1);

        /// <summary>For a game that's come in partway through: the house's clock as it stands.</summary>
        public void SyncClock(float time) => Time = Me.Time = time;

        public bool HasRoom => Burglars < MostRobbers && Robbers.Count(r => !r.Left) < MostPeople;

        /// <summary>The same for somebody who's only there to buy something.</summary>
        public bool HasRoomForCustomer => Robbers.Count(r => r.Customer && !r.Left) < MostShoppers && Robbers.Count(r => !r.Left) < MostPeople;

        /// <summary>They're gone. Their slot's free for somebody else, once nobody needs to know where they went.</summary>
        public void Leave(int robber)
        {
            var who = Robbers[robber];
            if (who.Left) return;
            LeaveSeat(who);
            who.Left = true;
            if (Robbers.Count > 1) States[who.Id] = Gone;
        }

        /// <summary>Everybody else who's still in there, as places in Robbers.</summary>
        public IEnumerable<int> Rivals => Enumerable.Range(0, Robbers.Count).Where(r => r != Acting && !Robbers[r].Left);

        public Dictionary<string, int> Tools => Me.Tools;

        public float Time { get; private set; }

        /// <summary>The hour in the neighborhood when it started, or null for 2:14 AM on a clock of its own.</summary>
        public float? StartHour;

        /// <summary>When it really started, for the weather. Without it, the weather's dry.</summary>
        public DateTime? StartedAt;

        /// <summary>How hard it's raining.</summary>
        public float Rain => StartedAt is { } started ? Weather.RainAt(started.AddSeconds(Time)) : 0;

        public string ClockAt(float time) => StartHour is float hour ? TownClock.Show(hour + time * 24 / TownClock.DaySeconds) : Clock(time);

        public Outcome Outcome { get => Me.Outcome; private set => Me.Outcome = value; }
        public string CauseOfDeath { get => Me.CauseOfDeath; private set => Me.CauseOfDeath = value; }
        /// <summary>What everybody else in here is wearing, by their robber slot, as the server told this game. (Issue 34 gaps)</summary>
        public readonly Dictionary<int, string> Wearing = new Dictionary<int, string>();

        /// <summary>The same, for the piece each one's can of paint is set to, and one more. (0.8.11)</summary>
        public readonly Dictionary<int, int> Cans = new Dictionary<int, int>();

        /// <summary>And which of them are on the phone. (0.8.11)</summary>
        public readonly HashSet<int> OnPhones = new HashSet<int>();

        public bool Over => Outcome != Outcome.InProgress && !_idling; // an empty house still runs (Step 3.4)

        /// <summary>Seconds the police take once the alarm goes off. Null when a server is keeping the time, or there's none to keep.</summary>
        public float? PoliceTake;

        /// <summary>When the alarm went off, or -1. Its panel beeps for a while before it calls anyone.</summary>
        public float AlarmAt { get; private set; } = -1;

        /// <summary>When the police get here, as far as anyone's said.</summary>
        public float PoliceAt { get; private set; } = float.MaxValue;

        /// <summary>The police are on their way, and nothing will stop them.</summary>
        public bool HasCalled => _radioed || AlarmAt >= 0 && (HasClerk || Time >= AlarmAt + Police.CallDelay);

        /// <summary>Index of the loot in hand, or -1.</summary>
        public int Held { get => Me.Held; private set => Me.Held = value; }

        /// <summary>The owner's in here, with no tools and nothing to steal. They're testing it, unless they're only living in it.</summary>
        public readonly bool Proving, Living;

        /// <summary>Just in to buy something, at a shop that's open: no job, nothing to steal, and the clerk's only there to take your money.</summary>
        public readonly bool Shopping;

        /// <summary>The alarm panel's set to home, so nothing that runs on electricity goes off. A pit's still a pit.</summary>
        public bool Disarmed;
        bool Armed => Powered && !Disarmed;
        HashSet<int> _checked => Me.Checked;
        public int Checked => _checked.Count;

        /// <summary>Called with a line of text for everything the robber manages to do, for telling a server.</summary>
        public Action<string> Did;

        /// <summary>Called after every move, with how long it took.</summary>
        public Action<float> Moved;

        readonly Dictionary<(EntityKind, int), int> _ids = new Dictionary<(EntityKind, int), int>();
        bool _noticedInside { get => Me.NoticedInside; set => Me.NoticedInside = value; }
        readonly HashSet<int> _picked = new HashSet<int>(); // doors the alarm doesn't know are unlocked
        readonly float[] _snareUntil; // when each snare lets go
        readonly float[] _liveUntil, _snappedUntil, _sawUntil; // for each plate, tripwire and box
        readonly bool[] _hasHit; // for each thing hanging
        readonly Dictionary<(int, int, int, bool), (EntityKind kind, int index)> _lines = new Dictionary<(int, int, int, bool), (EntityKind, int)>(); // what's on each line of the grid, if it can open
        float _downUntil { get => Me.DownUntil; set => Me.DownUntil = value; }
        float _breath { get => Me.Breath; set => Me.Breath = value; }
        readonly Dictionary<Node, List<(EntityKind kind, int index)>> _feeds = new Dictionary<Node, List<(EntityKind, int)>>(); // what each thing is wired to
        readonly Dictionary<string, float> _quietUntil = new Dictionary<string, float>();
        readonly Dictionary<Tile, (EntityKind kind, int index)> _holes = new Dictionary<Tile, (EntityKind, int)>(); // pits and trapdoors

        public BreakIn(HouseLayout house, bool proving = false, bool living = false, bool shopping = false)
        {
            House = house;
            Shopping = shopping;
            Living = living || shopping;
            Proving = proving || Living;
            HandsOff = shopping;
            _liveUntil = new float[house.Plates.Count];
            _snappedUntil = new float[house.Tripwires.Count];
            _snareUntil = new float[house.Snares.Count];
            _sawUntil = new float[house.Gears.Count];
            _hasHit = new bool[house.Hangings.Count];
            Doors = house.Edges.Where(e => e.IsDoor).ToList();
            Windows = house.Edges.Where(e => e.Kind == EdgeKind.Window).ToList();
            Walls = house.Edges.Where(e => e.IsWall).ToList();

            var infos = new List<EntityInfo>();
            var states = new List<EntityState>();
            void Add(EntityKind kind, int index, Vector3 position, float yaw = 0)
            {
                _ids[(kind, index)] = infos.Count;
                infos.Add(new EntityInfo(kind, index));
                states.Add(new EntityState { Position = position, Yaw = yaw });
            }

            Add(EntityKind.Robber, 0, house.Start);
            for (int i = 0; i < house.Loot.Count; i++) Add(EntityKind.Loot, i, house.Loot[i].Position, house.Loot[i].Yaw);
            for (int i = 0; i < Doors.Count; i++) Add(EntityKind.Door, i, Doors[i].Center + Vector3.UnitY);
            for (int i = 0; i < Windows.Count; i++) Add(EntityKind.Window, i, Windows[i].Center + Vector3.UnitY * 1.5f);
            for (int i = 0; i < house.Plates.Count; i++) Add(EntityKind.Plate, i, house.Plates[i].Center);
            for (int i = 0; i < house.ElectricFloors.Count; i++) Add(EntityKind.ElectricFloor, i, house.ElectricFloors[i].Center);
            for (int i = 0; i < house.Cameras.Count; i++) Add(EntityKind.Camera, i, house.Cameras[i].Position);
            for (int i = 0; i < house.Loot.Count; i++)
                if (house.Loot[i].IsSafe) Add(EntityKind.SafeDoor, i, house.Loot[i].Position + Vector3.UnitY * 0.25f);
            // Walls go last, so that everything on tapes from before there were saws keeps its number.
            for (int i = 0; i < Walls.Count; i++) Add(EntityKind.Wall, i, Walls[i].Center + Vector3.UnitY);
            for (int i = 0; i < house.Tripwires.Count; i++) Add(EntityKind.Tripwire, i, house.Tripwires[i].Tile.Center);
            for (int i = 0; i < house.Trapdoors.Count; i++) Add(EntityKind.Trapdoor, i, house.Trapdoors[i].Center);
            for (int i = 0; i < house.Gears.Count; i++) Add(EntityKind.Gear, i, house.Gears[i].Mount, house.Gears[i].Yaw);
            for (int i = 0; i < house.Pits.Count; i++) Add(EntityKind.Pit, i, house.Pits[i].Center);
            for (int i = 0; i < house.Hangings.Count; i++) Add(EntityKind.Hanging, i, house.Hangings[i].Point, house.Hangings[i].Yaw);
            OtherId = infos.Count;
            Add(EntityKind.Other, 0, Gone.Position);
            states[OtherId] = Gone;
            AddAppliances(Add, false); // after everything there was on the first tapes
            DogId = infos.Count;
            Add(EntityKind.Dog, 0, Gone.Position);
            TreatId = infos.Count;
            Add(EntityKind.Treat, 0, NoTreat.Position);
            (states[DogId], states[TreatId]) = (Gone, NoTreat);
            AddAppliances(Add, true);
            // Room for more burglars, after everything else so every tape keeps its numbers. (Step 3.2)
            for (int k = 1; k < MostRobbers; k++)
            {
                Add(EntityKind.Robber, k, Gone.Position);
                states[infos.Count - 1] = Gone;
            }
            for (int i = 0; i < house.Snares.Count; i++) Add(EntityKind.Snare, i, house.Snares[i].Center); // after all of that, for the same reason
            if (house.PhoneBox() is { } phones) Add(EntityKind.PhoneLine, 0, phones.at, phones.yaw); // and this after those
            if (house.AlarmBox() is { } alarm) Add(EntityKind.AlarmWire, 0, alarm.at, alarm.yaw); // and then this
            // And room for customers, after that.
            for (int k = MostRobbers; k < MostPeople; k++)
            {
                Add(EntityKind.Robber, k, Gone.Position);
                states[infos.Count - 1] = Gone;
            }

            Entities = infos.ToArray();
            States = states.ToArray();
            for (int i = 0; i < house.Loot.Count; i++)
                if (house.Loot[i].Inside != null) Set(EntityKind.Loot, i, house.Loot[i].Id == Catalog.EmptySlot ? LootState.Nothing : LootState.InSafe);
            for (int i = 0; i < Doors.Count; i++)
                if (Doors[i].Kind == EdgeKind.LockedDoor) Set(EntityKind.Door, i, DoorState.Locked);
                else if (Doors[i].Kind == EdgeKind.SlamDoor || Doors[i].Kind == EdgeKind.FrontDoor && house.FrontOpen && !proving) Set(EntityKind.Door, i, DoorState.Open);
                else if (house.LeavesDoorsOpen && house.IsInnerDoor(Doors[i])) Set(EntityKind.Door, i, DoorState.Open);
            for (int i = 0; i < Appliances.Count; i++) Set(EntityKind.Appliance, i, Appliance.StateOf(Appliances[i]));
            for (int i = 0; i < house.Pits.Count; i++) _holes[house.Pits[i]] = (EntityKind.Pit, i);
            for (int i = 0; i < house.Trapdoors.Count; i++) _holes[house.Trapdoors[i]] = (EntityKind.Trapdoor, i);
            _breaker = house.Gears.FindIndex(g => g.Kind == GearKind.Breaker);
            void Line(EntityKind kind, List<Edge> edges)
            {
                for (int i = 0; i < edges.Count; i++) _lines[(edges[i].X, edges[i].Z, edges[i].Y, edges[i].AlongX)] = (kind, i);
            }
            Line(EntityKind.Door, Doors);
            Line(EntityKind.Window, Windows);
            Line(EntityKind.Wall, Walls);
            ConnectWires();
        }

        void ConnectWires()
        {
            var senders = new Dictionary<Node, (EntityKind, int)>();
            for (int i = 0; i < House.Plates.Count; i++) senders[House.Plates[i]] = (EntityKind.Plate, i);
            for (int i = 0; i < House.Tripwires.Count; i++) senders[House.Tripwires[i].Tile] = (EntityKind.Tripwire, i);
            for (int i = 0; i < House.Gears.Count; i++)
                if (House.Gears[i].Sends) senders[House.Gears[i].Node] = (EntityKind.Gear, i);
            foreach (var wire in House.Wires)
            {
                if (!senders.TryGetValue(wire.From, out var sender)) continue;
                if (!_feeds.TryGetValue(wire.To, out var feeds)) _feeds[wire.To] = feeds = new List<(EntityKind, int)>();
                feeds.Add(sender);
            }
            // Whatever's on when nobody's touched anything is already on when they get there.
            for (int i = 0; i < 8 && House.Gears.Count > 0; i++) RunWires(0.3f);
            Log.Clear();
            _quietUntil.Clear();
            _asBuilt = (EntityState[])States.Clone();
        }

        readonly int _breaker = -1;

        /// <summary>False once somebody has been at the breaker box.</summary>
        public bool Powered => _breaker < 0 || StateOf(EntityKind.Gear, _breaker) == 0;

        public bool IsOpen(int door) => StateOf(EntityKind.Door, door) is DoorState.Open or DoorState.Wedged or DoorState.Smashed;

        /// <summary>The pit or trapdoor on this tile, or false.</summary>
        public bool TryGetHole(Tile tile, out EntityKind kind, out int index)
        {
            bool found = _holes.TryGetValue(tile, out var hole);
            (kind, index) = hole;
            return found;
        }

        /// <summary>Whether there's something to stand on here, given whether the house was built with floor here.</summary>
        internal bool HasFloor(Tile tile, bool built)
        {
            if (!_holes.TryGetValue(tile, out var hole)) return built;
            int state = StateOf(hole.kind, hole.index);
            return (state & FloorState.Planked) != 0 || hole.kind == EntityKind.Trapdoor && (state & FloorState.On) == 0;
        }

        bool Sends((EntityKind kind, int index) from) => StateOf(from.kind, from.index) == FloorState.On && (from.kind != EntityKind.Gear || Powered);

        bool IsFed(Node node)
        {
            if (!_feeds.TryGetValue(node, out var feeds)) return false;
            foreach (var from in feeds)
                if (Sends(from)) return true;
            return false;
        }

        /// <summary>Works out what every plate, wire, switch and box is doing to everything else.</summary>
        void RunWires(float dt)
        {
            bool power = Armed;
            for (int i = 0; i < House.Gears.Count; i++)
            {
                var gear = House.Gears[i];
                if (!gear.Listens) continue;
                ref var state = ref States[Id(EntityKind.Gear, i)];
                bool on = state.State == 1, fed = IsFed(gear.Node);
                if (gear.Fills)
                {
                    // Once it's open there's no closing it. Pitch is how long it's been coming out.
                    if (state.State == 0 && power && fed)
                    {
                        (state.State, state.Pitch) = (1, 0);
                        _because[(EntityKind.Gear, i)] = Blame(gear.Node);
                        Note(gear.Kind == GearKind.Smoke ? "The smoke machine went off" : "Gas let loose");
                    }
                    else if (on && (state.Pitch += dt) >= Gas.Lasts) state.State = 2;
                }
                else if (!power) (state.State, state.Pitch) = (0, 0);
                else if (gear.Kind == GearKind.Timer)
                {
                    // Pitch is how long it's been counting, or how long it's been on.
                    if (!on && fed && state.Pitch == 0) _because[(EntityKind.Gear, i)] = Blame(gear.Node); // whoever it was may be long gone when it's done
                    if (!on && (fed || state.Pitch > 0) && (state.Pitch += dt) >= gear.Seconds) (state.State, state.Pitch) = (1, 0);
                    else if (on && (state.Pitch += dt) >= LiveSeconds && !fed) (state.State, state.Pitch) = (0, 0);
                }
                else
                {
                    bool want = gear.Kind == GearKind.Not ? !fed : gear.Kind == GearKind.Both ? fed && _feeds[gear.Node].All(Sends) : fed;
                    // The wait keeps anything wired in a circle from going wild.
                    if (want == on) state.Pitch = 0;
                    else if ((state.Pitch += dt) >= 0.25f)
                    {
                        (state.State, state.Pitch) = (want ? 1 : 0, 0);
                        if (want && gear.Kind == GearKind.Blackout) Note("The lights went out");
                    }
                }
            }

            for (int i = 0; i < House.Hangings.Count; i++)
            {
                ref var state = ref States[Id(EntityKind.Hanging, i)];
                if (state.State != 0 || !power || !IsFed(House.Hangings[i].Node)) continue;
                (state.State, state.Pitch) = (1, 0);
                _because[(EntityKind.Hanging, i)] = Blame(House.Hangings[i].Node);
                Note(House.Hangings[i].Kind == HangingKind.Piano ? "The piano came down" : "The paint cans swung");
            }

            void Floor(EntityKind kind, int i, Tile tile, string news)
            {
                int state = StateOf(kind, i), now = power && (state & FloorState.Cut) == 0 && IsFed(tile) ? state | FloorState.On : state & ~FloorState.On;
                if (now == state) return;
                Set(kind, i, now);
                if ((now & FloorState.On) == 0) return;
                _because[(kind, i)] = Blame(tile);
                Note(news);
            }
            for (int i = 0; i < House.ElectricFloors.Count; i++) Floor(EntityKind.ElectricFloor, i, House.ElectricFloors[i], "Electric floor live");
            for (int i = 0; i < House.Trapdoors.Count; i++) Floor(EntityKind.Trapdoor, i, House.Trapdoors[i], "Trapdoor opened");
            for (int i = 0; i < Doors.Count; i++)
            {
                if (Doors[i].Kind != EdgeKind.SlamDoor || StateOf(EntityKind.Door, i) == DoorState.Wedged) continue;
                bool shut = power && IsFed(Node.Of(Doors[i])), isShut = StateOf(EntityKind.Door, i) == DoorState.Shut;
                if (shut == isShut || shut && IsInDoorway(Doors[i])) continue; // it waits for them to get out of the way
                Set(EntityKind.Door, i, shut ? DoorState.Shut : DoorState.Open);
                if (shut) Note("A steel door slammed");
            }
        }

        /// <summary>Sensors notice anyone who's moving, unless they're crouched and taking it slowly.</summary>
        void RunSensors(Vector3 from, RobberFlags flags, float dt)
        {
            for (int i = 0; i < House.Gears.Count; i++)
            {
                if (House.Gears[i].Kind != GearKind.Sensor || StateOf(EntityKind.Gear, i) == FloorState.Cut) continue;
                bool was = StateOf(EntityKind.Gear, i) == 1;
                if (Armed && !Me.Customer && SeesMoving(House.Gears[i], from, States[Me.Id].Position, flags, dt))
                {
                    _sawUntil[i] = Time + LiveSeconds;
                    _setOff[(EntityKind.Gear, i)] = Acting;
                    if (!was) Note("A motion sensor went off");
                    Trip();
                }
                Set(EntityKind.Gear, i, Armed && Time < _sawUntil[i] ? 1 : 0);
            }
        }

        /// <summary>Standing still, or crouched and taking it slowly.</summary>
        bool IsQuiet(float speed, RobberFlags flags) => speed < 0.3f || (flags & RobberFlags.Crouched) != 0 && speed < CreepSpeed || Fed(Buff.Quiet) && speed < 3.2f; // walking, after a milkshake

        bool SeesMoving(Gear sensor, Vector3 from, Vector3 me, RobberFlags flags, float dt)
        {
            float speed = (me - from).Length() / Math.Max(dt, 0.001f);
            if (IsQuiet(speed, flags)) return false;
            var ahead = HouseLayout.Facing(sensor.Yaw);
            var eye = sensor.Mount + ahead * 0.1f;
            var off = Flat(me - eye);
            if (Math.Abs(me.Y - sensor.Tile.Center.Y) > 1.5f || off.Length() > SensorRange || Vector3.Dot(off, ahead) < off.Length() * 0.6f) return false;
            return !Solid.Hides(eye, me + Vector3.UnitY * 1.5f, false, true) || !Solid.Hides(eye, me + Vector3.UnitY, false, true);
        }

        /// <summary>Pianos on their way down and paint cans on their way through.</summary>
        void RunHangings(float dt)
        {
            for (int i = 0; i < House.Hangings.Count && !Over; i++)
            {
                var h = House.Hangings[i];
                ref var state = ref States[Id(EntityKind.Hanging, i)];
                if (state.State != 1) continue;
                float before = state.Pitch;
                state.Pitch += dt;
                if (h.Kind == HangingKind.Piano)
                {
                    if (state.Pitch < Hanging.LandTime - Early) continue;
                    state.State = 2;
                    // Everybody in there, and not only whoever's moving.
                    ForEachBurglar(() =>
                    {
                        if (IsUnder(h, States[Me.Id].Position)) Die("Hit by a piano", "The piano landed on someone");
                    });
                    _otherCrushed |= OtherIn && IsUnder(h, Other.Position);
                    continue;
                }
                if (state.Pitch >= Hanging.SwingDelay + Hanging.SwingTime) state.State = 2;
                float now = state.Pitch;
                ForEachBurglar(() => Swing(i, Me.Id, before, now));
                if (OtherIn) Swing(i, OtherId, before, state.Pitch);
            }
        }

        static bool IsUnder(Hanging piano, Vector3 feet)
        {
            var (across, along) = piano.From(feet);
            float up = feet.Y - piano.Tile.Center.Y;
            return up > -0.5f && up < 1.9f && Math.Abs(across) < Hanging.Piano.X / 2 + 0.2f && Math.Abs(along) < Hanging.Piano.Z / 2 + 0.2f;
        }

        /// <summary>
        /// How much of their height a piano on its way down leaves somebody, from 1 for all of it to 0. It's only how they look. What it does
        /// to them is up to where they are when it lands. since is how long each has been falling, for a game that keeps its own time.
        /// </summary>
        public float LeftOf(EntityState who, EntityState[] states, Func<int, float> since = null)
        {
            for (int i = 0; i < House.Hangings.Count; i++)
            {
                var h = House.Hangings[i];
                if (h.Kind != HangingKind.Piano) continue;
                var piano = states[Id(EntityKind.Hanging, i)];
                if (piano.State != 1 || !IsUnder(h, who.Position)) continue;
                var flags = (RobberFlags)who.State;
                float tall = (flags & RobberFlags.Down) != 0 ? 0.4f : (flags & RobberFlags.Crouched) != 0 ? 1.2f : 1.85f;
                float room = h.Point.Y - Hanging.Piano.Y - Hanging.DropAt(Math.Max(piano.Pitch, since?.Invoke(i) ?? 0)) - who.Position.Y;
                return Math.Max(0, Math.Min(1, room / tall));
            }
            return 1;
        }

        /// <summary>A can only hits the first head in its way.</summary>
        void Swing(int i, int who, float before, float now)
        {
            var h = House.Hangings[i];
            var (across, along) = h.From(States[who].Position);
            float up = States[who].Position.Y - h.Tile.Center.Y;
            if (_hasHit[i] || (States[who].State & (int)RobberFlags.Crouched) != 0 || Math.Abs(across) > 0.45f || up < -0.5f || now < Hanging.SwingDelay) return;
            for (float t = before; ; t = Math.Min(t + 0.01f, now))
            {
                float angle = Hanging.SwingAt(t), high = Hanging.Ceiling - Hanging.Rope * MathF.Cos(angle);
                if (Math.Abs(Hanging.Rope * MathF.Sin(angle) - along) < 0.4f && high - 0.15f < up + 1.75f && high + 0.15f > up)
                {
                    _hasHit[i] = true;
                    if (who == Me.Id) KnockDown(h.Tile.Center);
                    else
                    {
                        _otherDownUntil = Time + DownSeconds;
                        States[OtherId].State |= (int)(RobberFlags.Down | RobberFlags.Crouched);
                        Write("Somebody took a paint can to the head");
                    }
                    return;
                }
                if (t >= now) return;
            }
        }

        /// <summary>On the floor, after a paint can to the head.</summary>
        public bool IsDown => Time < _downUntil;

        /// <summary>A boxing glove to the face, and then whatever's on the shelf. (Issue 38)</summary>
        void Surprise(string safe)
        {
            _downUntil = Time + DownFor;
            States[Me.Id].State |= (int)(RobberFlags.Down | RobberFlags.Crouched);
            Write("A boxing glove came out of the safe");
            if (safe == Catalog.FakeSafeMousetrap) _mousetrapUntil = Time + SnappedFor;
            else Glittered = true;
        }

        void KnockDown(Vector3 somewhereSafe, string log = "Somebody took a paint can to the head", float longer = 0)
        {
            _downUntil = Time + DownFor + longer;
            States[Me.Id].State |= (int)(RobberFlags.Down | RobberFlags.Crouched);
            Write(log);
            if (Held < 0) return;
            if (Living)
            {
                PutBackOwn();
                return;
            }
            Spill(Held, HouseLayout.Facing(States[Me.Id].Yaw) * 0.8f, somewhereSafe);
            Held = -1;
        }

        /// <summary>How far in from the edge of its tile a snare can be stepped around, and seconds on the floor after it lets go.</summary>
        public const float SnareRim = 0.2f, SnareDrop = 0.6f;

        const string Snared = "A snare caught somebody";

        /// <summary>
        /// Up by the ankle, upside down, for as long as anything else knocks people down, and then dropped. They need no power, so the breaker
        /// box is no help, but nobody's caught in their own while they're living there or while the traps are off.
        /// </summary>
        void RunSnares(Vector3 at, bool grounded)
        {
            for (int i = 0; i < House.Snares.Count; i++)
            {
                int state = StateOf(EntityKind.Snare, i);
                if (state == FloorState.On && Time >= _snareUntil[i]) Set(EntityKind.Snare, i, FloorState.Spent);
                if (state != 0 || Disarmed) continue;
                var tile = House.Snares[i];
                if (!Living && grounded && !IsDown && IsOn(at, tile, SnareRim))
                {
                    _snareUntil[i] = Time + DownFor;
                    KnockDown(tile.Center, Snared, SnareDrop);
                }
                else if (OtherIn && !HasClerk && !IsOtherDown && (OtherFlags & RobberFlags.Airborne) == 0 && IsOn(Other.Position, tile, SnareRim))
                {
                    _snareUntil[i] = Time + DownSeconds;
                    _otherDownUntil = Time + DownSeconds + SnareDrop;
                    States[OtherId].State |= (int)(RobberFlags.Down | RobberFlags.Crouched);
                    Write(Snared);
                }
                else continue;
                Set(EntityKind.Snare, i, FloorState.On);
            }
        }

        /// <summary>Whether somebody's hanging in a snare: down, and right where one has just gone off. No flag says so, since there's no room for another.</summary>
        public bool IsHanging(EntityState who, EntityState[] states)
        {
            if ((who.State & (int)RobberFlags.Down) == 0) return false;
            for (int i = 0; i < House.Snares.Count; i++)
                if (states[Id(EntityKind.Snare, i)].State == FloorState.On && IsOn(who.Position, House.Snares[i])) return true;
            return false;
        }

        /// <summary>You are, right now.</summary>
        public bool IsStrungUp => IsDown && IsHanging(States[Me.Id], States);

        /// <summary>Something they had lands this way from them, or as near as there's a safe spot for it.</summary>
        void Spill(int loot, Vector3 off, Vector3 somewhereSafe)
        {
            var me = States[Me.Id].Position;
            var feet = new Vector3(me.X, HouseLayout.StoryOf(me.Y) * HouseLayout.StoryHeight, me.Z);
            int id = Id(EntityKind.Loot, loot);
            var (at, yaw) = OutOfWalls(loot, SafeSpot(House.Loot[loot].Box, loot, feet, feet + off) ?? somewhereSafe, States[id].Yaw);
            States[id] = new EntityState { Position = at, Yaw = yaw, State = LootState.Loose };
            MoveContents(loot);
        }

        /// <summary>The same spot, shifted or turned as little as it takes for all of it to be in the room. It stays on the tile it's on, which has been looked at already.</summary>
        (Vector3 at, float yaw) OutOfWalls(int loot, Vector3 spot, float yaw)
        {
            var box = House.Loot[loot].Box;
            float square = MathF.Round(yaw / 90) * 90;
            var tries = from x in Enumerable.Range(-4, 9) from z in Enumerable.Range(-4, 9) from turn in new[] { yaw, square, square + 90 }
                        let at = spot + new Vector3(x * 0.1f, 0, z * 0.1f)
                        where Tile.At(at).Equals(Tile.At(spot))
                        orderby MathF.Sqrt(x * x + z * z) * 0.1f + (turn == yaw ? 0 : turn == square ? 0.15f : 0.5f)
                        select (at, turn);
            foreach (var (at, turn) in tries)
                if (Solid.IsClearOfWalls(box, at, turn) && (at == spot || Solid.HasRoomFor(box, loot, at) && !Solid.StopsWalking(spot, at, -1))) return (at, turn);
            return (spot, yaw);
        }

        /// <summary>How far something dropped goes to find a safe spot.</summary>
        const int SpillsAsFarAs = 8;

        /// <summary>
        /// Where something can lie so anybody can walk up and take it: on the floor, off every trap, and not in the furniture. That's where
        /// it was going (the first of those that'll do), then right here, then the middle of the nearest tile that will. Never past a wall or a shut door.
        /// </summary>
        Vector3? SafeSpot(Vector3 box, int loot, Vector3 feet, params Vector3[] ahead)
        {
            var traps = new HashSet<Tile>(House.Pits.Concat(House.Plates).Concat(House.ElectricFloors).Concat(House.Trapdoors).Concat(House.Snares)
                .Concat(House.Tripwires.Select(t => t.Tile)).Concat(House.Hangings.Select(h => h.Tile)).Concat(House.Stairs.SelectMany(s => s.Tiles)));
            var floors = new HashSet<Tile>(House.Floors);
            bool Fits(Vector3 p) => !traps.Contains(Tile.At(p)) && (floors.Contains(Tile.At(p)) || p.Y < 0.1f && !Solid.IsOverHouse(p)) && Solid.HasRoomFor(box, loot, p);
            foreach (var spot in ahead)
                if (Fits(spot) && !Solid.Hides(feet + Vector3.UnitY, spot + Vector3.UnitY, true, true)) return spot;
            if (Fits(feet)) return feet;
            // Outward from here, only ever to where somebody could walk. Traps don't stop it: they're what it's getting past.
            var from = Tile.At(feet);
            var seen = new HashSet<Tile> { from };
            var next = new Queue<Tile>(seen);
            Vector3? best = null;
            float Far(Vector3 p) => (p - feet).LengthSquared();
            while (next.Count > 0)
            {
                var tile = next.Dequeue();
                if (Fits(tile.Center) && (best == null || Far(tile.Center) < Far(best.Value))) best = tile.Center;
                foreach (var to in new[] { new Tile(tile.X + 1, tile.Z, tile.Y), new Tile(tile.X - 1, tile.Z, tile.Y), new Tile(tile.X, tile.Z + 1, tile.Y), new Tile(tile.X, tile.Z - 1, tile.Y) })
                    if (Math.Abs(to.X - from.X) <= SpillsAsFarAs && Math.Abs(to.Z - from.Z) <= SpillsAsFarAs && !seen.Contains(to) && !Solid.StopsWalking(tile.Center, to.Center, -1) && seen.Add(to)) next.Enqueue(to);
            }
            return best;
        }

        /// <summary>Whether gas could get past this door, window, or wall right now.</summary>
        bool IsOpenToGas(int id, EntityState[] states)
        {
            int state = states[id].State;
            return Entities[id].Kind == EntityKind.Door ? state is DoorState.Open or DoorState.Wedged or DoorState.Smashed : state == 1;
        }

        /// <summary>Everywhere one of the gas boxes has filled this long after it opened, with everything else how it is in states.</summary>
        public List<Tile> GasFrom(int gear, float time, EntityState[] states)
        {
            var fill = FillOf(gear, states);
            return fill.tiles.GetRange(0, ReachOf(gear, fill, time));
        }

        int ReachOf(int gear, (List<Tile> tiles, bool leaky, List<(int id, bool open)> asked) fill, float time) =>
            Gas.Reach(fill.tiles.Count, fill.leaky, time, House.Gears[gear].Kind == GearKind.Smoke ? Gas.LeakySmoke : Gas.LeakyGas);

        readonly Dictionary<int, (List<Tile> tiles, bool leaky, List<(int id, bool open)> asked)> _fills = new Dictionary<int, (List<Tile>, bool, List<(int, bool)>)>();

        /// <summary>Everywhere it's going to get to. Worked out once, and again when something it went by, or was stopped by, opens or shuts.</summary>
        (List<Tile> tiles, bool leaky, List<(int id, bool open)> asked) FillOf(int gear, EntityState[] states)
        {
            if (_fills.TryGetValue(gear, out var had))
            {
                bool same = true;
                foreach (var (id, open) in had.asked) same &= IsOpenToGas(id, states) == open;
                if (same) return had;
            }
            var asked = new List<(int, bool)>();
            var tiles = Gas.Fill(House, House.Gears[gear].Tile, line =>
            {
                if (!_lines.TryGetValue(line, out var edge)) return true;
                int id = Id(edge.kind, edge.index);
                bool open = IsOpenToGas(id, states);
                asked.Add((id, open));
                return open;
            }, out bool leaky);
            return _fills[gear] = (tiles, leaky, asked);
        }

        /// <summary>Breathing it in right now, or would be without the mask.</summary>
        public bool InGas { get => Me.InGas; private set => Me.InGas = value; }

        /// <summary>From 1 down to 0, when it's too late.</summary>
        public float Breath => Math.Max(0, 1 - _breath / BreathLimit);

        /// <summary>Seconds of air left in the mask they have on, or 0 for no mask.</summary>
        public float MaskLeft { get => Me.MaskLeft; private set => Me.MaskLeft = value; }

        /// <summary>In smoke from a smoke machine, and can't see more than a meter or two. It does nothing else. (Issue 25)</summary>
        public bool InSmoke { get => Me.InSmoke; private set => Me.InSmoke = value; }

        bool IsGasAt(Vector3 at) => IsIn(GearKind.Gas, at);

        bool IsIn(GearKind kind, Vector3 at)
        {
            for (int i = 0; i < House.Gears.Count; i++)
                if (House.Gears[i].Kind == kind && StateOf(EntityKind.Gear, i) == 1 && FillOf(i, States) is var fill && fill.tiles.IndexOf(Tile.At(at)) is int far && far >= 0 && far < ReachOf(i, fill, States[Id(EntityKind.Gear, i)].Pitch)) return true;
            return false;
        }

        void Breathe(float dt)
        {
            InGas = IsGasAt(States[Me.Id].Position);
            InSmoke = IsIn(GearKind.Smoke, States[Me.Id].Position + Vector3.UnitY * 0.5f);
            if (InGas && MaskLeft > 0) MaskLeft = Math.Max(0, MaskLeft - dt);
            else if (InGas) _breath += dt;
            if (Me.Customer) _breath = 0;
            if (!InGas || MaskLeft > 0) _breath = Math.Max(0, _breath - dt * 2 * Strength(Buff.BreathBack, 1));
            if (_breath >= BreathLimit - Early && !Visiting) Die("Gassed", "The gas got someone");
        }

        public bool CanWear => !Over && CanSwing && MaskLeft <= 0 && Toolbelt.Count(Tools, Toolbelt.Mask) > 0;

        public bool TryWear()
        {
            if (!CanWear || !UseUp(Toolbelt.Mask)) return false;
            MaskLeft = MaskSeconds;
            Did?.Invoke("wear");
            return true;
        }

        /// <summary>Sets the alarm off, if there is one and it has power.</summary>
        void Trip()
        {
            if (PoliceTake is not float take || AlarmAt >= 0 || Proving || HasClerk || !House.HasAlarmPanel || !Armed || WireCut) return;
            (AlarmAt, PoliceAt) = (Time, Math.Min(PoliceAt, Time + take / Noise(Crowd) + _policeLate));
        }

        /// <summary>What the server says about the alarm. Police is when they'll be here, or null if that's not known yet.</summary>
        public void HearAlarm(float at, float? police, bool quiet = false)
        {
            (AlarmAt, PoliceAt, _sent) = (at, police ?? float.MaxValue, true); // whoever's coming was sent a while ago
            if (quiet) (_quietAt, _radioed) = (PoliceAt, true);
        }

        bool IsInDoorway(Edge door) => IsInDoorway(door, States[Me.Id].Position) || OtherIn && IsInDoorway(door, Other.Position);

        static bool IsInDoorway(Edge door, Vector3 at)
        {
            var off = at - door.Center;
            return Math.Abs(off.Y) < 2 && Math.Abs(door.AlongX ? off.X : off.Z) < 0.6f && Math.Abs(door.AlongX ? off.Z : off.X) < 0.42f;
        }

        /// <summary>Writes something in the log, unless it's been said just now.</summary>
        void Note(string text)
        {
            if (_quietUntil.TryGetValue(text, out float until) && Time < until) return;
            _quietUntil[text] = Time + 2;
            Write(text);
        }

        public int Id(EntityKind kind, int index) => _ids[(kind, index)];
        public bool Has(EntityKind kind, int index) => _ids.ContainsKey((kind, index));
        public IEnumerable<(EntityKind kind, int index, int id)> Everything() => _ids.Select(e => (e.Key.Item1, e.Key.Item2, e.Value));
        public int StateOf(EntityKind kind, int index) => States[Id(kind, index)].State;

        public bool HasBothHandsFull => Held >= 0 && House.Loot[Held].Size == LootSize.Big;
        public bool CanJump => !HasBothHandsFull;
        public bool CanSwing => !HasBothHandsFull && !Proving && !IsStuck && !IsSnapped && MayRob;

        /// <summary>What's gone for good, or would be if the robber drove off now.</summary>
        public IEnumerable<LootDef> Stolen =>
            House.Loot.Where((_, i) => IsStolen(i));

        bool IsStolen(int loot)
        {
            int state = StateOf(EntityKind.Loot, loot);
            if (state == LootState.InSafe) return House.Loot[loot].Inside is LootDef box && IsStolen(House.Loot.IndexOf(box)); // wherever the safe went, it went too
            // Dying or getting busted loses the lot. The van gets searched, and what's in it goes back to the owner.
            // Unless it's the crew's van, which is still there after one of them dies or gets arrested. (Crews)
            if (Outcome is Outcome.Died or Outcome.Busted && Me.VanKept) return state == LootState.InVan && Me.Took.Contains(loot);
            return Outcome != Outcome.Died && Outcome != Outcome.Busted && (state == LootState.InVan || state == LootState.Held || state == LootState.Pocketed) && Me.Took.Contains(loot);
        }

        public bool IsCracked(int safe) => StateOf(EntityKind.SafeDoor, safe) == 1;

        public IEnumerable<int> Contents(int safe) => Contents(House.Loot[safe]);

        /// <summary>What's on somebody who's just been busted, and in their van if it was theirs, before any of it goes back. Their own things don't count.</summary>
        public int CaughtWith
        {
            get
            {
                bool Has(int i) => StateOf(EntityKind.Loot, i) is var s && (s == LootState.InSafe ? House.Loot[i].Inside is LootDef box && Has(House.Loot.IndexOf(box))
                    : Me.Took.Contains(i) && (s is LootState.Held or LootState.Pocketed || s == LootState.InVan && !Me.VanKept));
                return Enumerable.Range(0, House.Loot.Count).Where(i => !House.Loot[i].Yours && Has(i)).Sum(i => House.Loot[i].Value);
            }
        }

        /// <summary>Safes and microwaves being taken away without anyone knowing what's in them.</summary>
        public IEnumerable<int> LockedSafes =>
            Enumerable.Range(0, House.Loot.Count).Where(IsLockedSafe);

        bool IsLockedSafe(int i) => House.Loot[i].Room > 0 && IsStolen(i) && !IsOpened(House.Loot[i]);

        // Both of these are on the screen every frame.
        public int StolenValue
        {
            get
            {
                int value = 0;
                for (int i = 0; i < House.Loot.Count; i++)
                    if (IsStolen(i)) value += House.Loot[i].Value;
                return value;
            }
        }

        public int LockedValue
        {
            get
            {
                int value = 0;
                for (int i = 0; i < House.Loot.Count; i++)
                    if (IsLockedSafe(i))
                        foreach (int inside in Contents(i)) value += House.Loot[inside].Value;
                return value;
            }
        }

        /// <summary>What the burglar knows they have.</summary>
        public int KnownValue => StolenValue - LockedValue;

        /// <summary>Reports where the robber is now. Traps go off from here.</summary>
        public void MoveRobber(Vector3 position, float yaw, float pitch, RobberFlags flags, float dt)
        {
            if (Over) return;
            Step(position, yaw, pitch, flags, dt);
            Moved?.Invoke(dt);
        }

        void Step(Vector3 position, float yaw, float pitch, RobberFlags flags, float dt)
        {
            // With somebody else in there, the house only moves on when whoever's furthest along does. (Step 3.2)
            float world = dt;
            if (Robbers.Count > 1)
            {
                Me.Time += dt;
                world = Math.Max(0, Me.Time - Time);
            }
            Time += world;
            if (Robbers.Count == 1) Me.Time = Time;
            var from = States[Me.Id].Position;
            float moving = Flat(position - from).Length() / Math.Max(dt, 0.001f);
            if (Me.Seat >= 0) moving = VanOf(Me).Speed; // whoever's driving says where it is, and the rest go with it
            Me.Speed = moving;

            if (HasBothHandsFull) flags |= RobberFlags.Carrying;
            if (IsDown) flags |= RobberFlags.Down | RobberFlags.Crouched;
            if (MaskLeft > 0) flags |= RobberFlags.Masked;
            if (Me.Customer && PoliceTake != null) flags |= RobberFlags.Shopping; // for the others in there, and the tapes. Nobody shops with a clipboard
            States[Me.Id] = new EntityState { Position = position, Yaw = yaw, Pitch = pitch, State = (int)flags & ~Toolbelt.WornMask | Toolbelt.Worn(Tools) };
            Me.ByVanAt = !NearVan ? -1 : Me.ByVanAt < 0 ? Me.Time : Me.ByVanAt;
            if (Visiting)
            {
                Breathe(dt);
                return;
            }
            if (Guest)
            {
                RunAppliances();
                RunDog(moving, world);
                ClerkCarriesOn(world);
                return;
            }
            Me.WentIn |= House.IsInside(position);
            if (Held >= 0) CarryHeld(yaw);
            Threaten(moving, flags, dt);
            ClerkNotices(dt);
            if (world > 0)
            {
                float speed = moving;
                RunAppliances();
                RunOther(Me.Customer ? 0 : speed, world);
                RunClerk(world);
                RunHours();
                RunResident(world);
                RunCover(world);
                RunPatrols(world);
                RunNeighbors(world);
                // The dog and the police go after whoever's top of their list, which isn't always whoever's moving. (Step 3.3)
                int mover = Acting;
                Acting = Target(ref _dogOn, r => r.DogThreat);
                if (!Over) RunDog(Acting == mover ? speed : Me.Speed, world);
                if (!Over) RunLooseDog(world);
                Acting = mover;
                Target(ref _copOn, r => r.CopThreat);
                RunCops(world); // each of them has their own idea of who (docs/plan-cops.md)
            }
            if (Over) return;

            bool grounded = (flags & RobberFlags.Airborne) == 0 && Me.Seat < 0;

            if (!Me.Customer && !_noticedInside && !HasClerk && grounded && Armed && House.IsInside(position) && !IsQuiet((position - from).Length() / Math.Max(dt, 0.001f), flags))
            {
                _noticedInside = true;
                Write("Movement inside");
                Trip();
            }

            if (grounded && !Me.Customer) Stand(position);
            for (int i = 0; i < House.Plates.Count; i++)
                if ((StateOf(EntityKind.Plate, i) & FloorState.On) != 0 && Time > _liveUntil[i]) Set(EntityKind.Plate, i, StateOf(EntityKind.Plate, i) & ~FloorState.On);
            for (int i = 0; i < House.Tripwires.Count; i++)
                if (StateOf(EntityKind.Tripwire, i) == FloorState.On && Time > _snappedUntil[i]) Set(EntityKind.Tripwire, i, FloorState.Spent);
            if (!Me.Customer) CrossWires(from, position);
            RunSnares(position, grounded && !Me.Customer);
            RunSensors(from, flags, dt);
            if (world > 0)
            {
                RunWires(world);
                RunHangings(world);
            }
            if (!Over) Breathe(dt);
            if (Over) return;
            if (Me.Customer)
            {
                KeepOnTheirFeet(position, grounded);
                return;
            }

            if (grounded)
            {
                for (int i = 0; i < House.ElectricFloors.Count; i++)
                    if (StateOf(EntityKind.ElectricFloor, i) == 1 && IsOn(position, House.ElectricFloors[i], ElectricRim))
                    {
                        Die("Electrocuted", "Electric floor hit someone");
                        return;
                    }
            }

            if (position.Y < -2f)
            {
                Die("Fell in the pit", "Pit triggered");
                return;
            }

            if (Proving && !Living && _checked.Count == House.Loot.Count && grounded && position.Y < 0.5f && !House.IsInside(position))
                Outcome = Outcome.Proved;
        }

        static bool IsOn(Vector3 feet, Tile tile, float rim = 0) => Math.Abs(feet.Y - tile.Center.Y) < 0.1f && tile.Contains(feet, rim);

        /// <summary>Plates go down under anyone.</summary>
        void Stand(Vector3 feet, bool owner = false)
        {
            for (int i = 0; i < House.Plates.Count; i++)
                if (IsOn(feet, House.Plates[i]))
                {
                    Press(i);
                    _liveUntil[i] = Time + LiveSeconds;
                    _setOff[(EntityKind.Plate, i)] = owner ? -1 : Acting;
                }
        }

        void CrossWires(Vector3 from, Vector3 to, bool owner = false)
        {
            for (int i = 0; i < House.Tripwires.Count; i++)
            {
                var wire = House.Tripwires[i];
                var middle = wire.Tile.Center;
                float before = wire.AlongX ? from.Z - middle.Z : from.X - middle.X, after = wire.AlongX ? to.Z - middle.Z : to.X - middle.X;
                if (StateOf(EntityKind.Tripwire, i) != 0 || before > 0 == after > 0 || !wire.Tile.Contains(to) || Math.Abs(to.Y - middle.Y) > TripHeight) continue;
                Set(EntityKind.Tripwire, i, FloorState.On);
                _snappedUntil[i] = Time + LiveSeconds;
                _setOff[(EntityKind.Tripwire, i)] = owner ? -1 : Acting;
                Write("Somebody walked into a tripwire");
            }
        }

        /// <summary>The owner has a key.</summary>
        public bool IsLocked(int door) => (!Proving || Shopping) && !Guest && !Me.HasKey && StateOf(EntityKind.Door, door) == DoorState.Locked;

        public bool TryUseDoor(int door)
        {
            if (Over || IsStuck || !InReach(EntityKind.Door, door) || IsLocked(door) || Doors[door].Kind == EdgeKind.SlamDoor || StateOf(EntityKind.Door, door) == DoorState.Smashed) return false;
            bool open = StateOf(EntityKind.Door, door) != DoorState.Open;
            Set(EntityKind.Door, door, open ? 1 : 0);
            Write((Doors[door].Kind == EdgeKind.FrontDoor ? "Front door " : "Door ") + (open ? "opened" : "closed"));
            if (open && !_picked.Contains(door) && !Me.Customer) Trip();
            if (!Me.Customer) DogHears(5);
            Did?.Invoke($"door {door}");
            return true;
        }

        public bool TrySmashWindow(int window)
        {
            if (Over || !CanSwing || StateOf(EntityKind.Window, window) == 1 || !InReach(EntityKind.Window, window)) return false;
            Set(EntityKind.Window, window, 1);
            Write("Window broken");
            Trip();
            Crime(Uproar);
            Did?.Invoke($"window {window}");
            return true;
        }

        /// <summary>Works a switch, or the breaker box.</summary>
        public bool TryFlip(int gear)
        {
            if (Over || IsStuck || !House.Gears[gear].ByHand || !InReach(EntityKind.Gear, gear)) return false;
            _setOff[(EntityKind.Gear, gear)] = Acting;
            Flip(gear);
            Did?.Invoke($"flip {gear}");
            return true;
        }

        void Flip(int gear)
        {
            int now = 1 - StateOf(EntityKind.Gear, gear);
            Set(EntityKind.Gear, gear, now);
            if (gear == _breaker)
            {
                Note(now == 1 ? "The power went out" : "The power came back on");
                _noticedInside &= now == 0;
                // In time, if the panel hadn't got as far as calling.
                if (now == 1 && !HasCalled) CallOffAlarm();
            }
            else if (now == 1 && House.Gears[gear].Kind == GearKind.Decoy) Note("Somebody fell for the decoy breaker box");
        }

        public bool CanCut(EntityKind kind, int index) =>
            !Over && CanSwing && Toolbelt.Count(Tools, Toolbelt.Cutters) > 0 && Has(kind, index) && InReach(kind, index) &&
            (kind == EntityKind.Tripwire || kind == EntityKind.Snare || kind == EntityKind.PhoneLine || kind == EntityKind.AlarmWire ? StateOf(kind, index) == 0 : (kind == EntityKind.Plate || kind == EntityKind.ElectricFloor || kind == EntityKind.Trapdoor) && (StateOf(kind, index) & FloorState.Cut) == 0);

        /// <summary>Takes something on the floor out of the wiring for good. Cutting into a live floor is the last thing anyone does.</summary>
        public bool TryCut(EntityKind kind, int index)
        {
            if (!CanCut(kind, index) || !UseUp(Toolbelt.Cutters)) return false;
            bool live = kind == EntityKind.ElectricFloor && StateOf(kind, index) == FloorState.On;
            Set(kind, index, StateOf(kind, index) | FloorState.Cut);
            Did?.Invoke($"cut {(int)kind} {index}");
            if (kind == EntityKind.PhoneLine) LineWasCut();
            else if (kind == EntityKind.AlarmWire) WireWasCut();
            else if (live)
            {
                Die("Electrocuted", "Electric floor hit someone");
                HowItHappened = "You cut into a live floor.";
            }
            else RunWires(0);
            return true;
        }

        public bool CanPick(int door) =>
            !Over && CanSwing && Toolbelt.Count(Tools, Toolbelt.Picks) > 0 && IsLocked(door) && InReach(EntityKind.Door, door);

        public bool TryPick(int door)
        {
            if (!CanPick(door) || !UseUp(Toolbelt.Picks)) return false;
            Set(EntityKind.Door, door, DoorState.Shut);
            _picked.Add(door);
            Crime(3);
            Did?.Invoke($"pick {door}");
            return true;
        }

        public bool CanWedge(int door) =>
            !Over && CanSwing && Toolbelt.Count(Tools, Toolbelt.Doorstop) > 0 && Doors[door].Kind == EdgeKind.SlamDoor && StateOf(EntityKind.Door, door) == DoorState.Open && InReach(EntityKind.Door, door);

        public bool TryWedge(int door)
        {
            if (!CanWedge(door) || !UseUp(Toolbelt.Doorstop)) return false;
            Set(EntityKind.Door, door, DoorState.Wedged);
            Did?.Invoke($"wedge {door}");
            return true;
        }

        public bool IsPlanked(EntityKind kind, int index) => (StateOf(kind, index) & FloorState.Planked) != 0;

        static bool IsHole(EntityKind kind) => kind == EntityKind.Pit || kind == EntityKind.Trapdoor;

        public bool CanPlank(EntityKind kind, int index) =>
            !Over && CanSwing && Toolbelt.Count(Tools, Toolbelt.Plank) > 0 && IsHole(kind) && Has(kind, index) && !IsPlanked(kind, index) && InReach(kind, index);

        public bool TryPlank(EntityKind kind, int index)
        {
            if (!CanPlank(kind, index) || !UseUp(Toolbelt.Plank)) return false;
            Set(kind, index, StateOf(kind, index) | FloorState.Planked);
            Did?.Invoke($"plank {(int)kind} {index}");
            return true;
        }

        /// <summary>You can't pick up what you're standing on.</summary>
        public bool CanLift(EntityKind kind, int index)
        {
            if (Over || !CanSwing || !IsHole(kind) || !Has(kind, index) || !IsPlanked(kind, index) || !InReach(kind, index)) return false;
            var off = States[Me.Id].Position - States[Id(kind, index)].Position;
            return Math.Max(Math.Abs(off.X), Math.Abs(off.Z)) > 0.65f;
        }

        public bool TryLift(EntityKind kind, int index)
        {
            if (!CanLift(kind, index)) return false;
            Set(kind, index, StateOf(kind, index) & ~FloorState.Planked);
            TurnBurglar();
            Toolbelt.Add(Tools, Toolbelt.Plank, 1);
            Did?.Invoke($"lift {(int)kind} {index}");
            return true;
        }

        bool UseUp(string tool)
        {
            if (Over || !CanSwing || Toolbelt.Count(Tools, tool) == 0) return false;
            Toolbelt.Add(Tools, tool, -1);
            if (Toolbelt.Find(tool) is { IsSnack: false } && tool != Toolbelt.Mask && tool != Toolbelt.Steak) TurnBurglar(); // nobody brings one of those shopping
            return true;
        }

        /// <summary>
        /// Throws a brick at a window, a camera, a motion sensor or a pressure plate. Anything else it could hit is the robber, which
        /// stands for nothing in particular. Either way the brick is gone.
        /// </summary>
        public bool TryThrow(EntityKind kind, int index)
        {
            if (Over || !Has(kind, index)) return false;
            bool hits = kind == EntityKind.Window || kind == EntityKind.Plate || kind == EntityKind.Camera && House.Cameras[index].Smashable || kind == EntityKind.Gear && House.Gears[index].Kind == GearKind.Sensor;
            if (!hits && kind != EntityKind.Robber) return false;
            if (hits && !InReach(kind, index, ThrowReach) || !UseUp(Toolbelt.Brick)) return false;
            if (kind == EntityKind.Plate)
            {
                Press(index);
                _liveUntil[index] = Time + LiveSeconds;
                RunWires(0);
            }
            else if (kind == EntityKind.Gear)
            {
                if (StateOf(kind, index) != FloorState.Cut) Write("Lost signal: motion sensor");
                Set(kind, index, FloorState.Cut);
            }
            else if (hits && StateOf(kind, index) == 0)
            {
                Set(kind, index, 1);
                Write(kind == EntityKind.Window ? "Window broken" : $"Lost signal: {House.Cameras[index].Name} camera");
                if (kind == EntityKind.Window) Trip();
            }
            Crime(kind == EntityKind.Window ? Uproar : 10);
            Did?.Invoke($"throw {(int)kind} {index}");
            return true;
        }

        /// <summary>Which wall this point is on the face of, or -1.</summary>
        public int WallAt(Vector3 p)
        {
            for (int i = 0; i < Walls.Count; i++)
            {
                var off = p - Walls[i].Center;
                if (off.Y > 0 && off.Y < HouseLayout.StoryHeight && Math.Abs(Walls[i].AlongX ? off.X : off.Z) <= 0.5f && Math.Abs(Walls[i].AlongX ? off.Z : off.X) < 0.2f) return i;
            }
            return -1;
        }

        /// <summary>What stops a saw from going through this wall, or null if nothing does.</summary>
        public string WhyNotSaw(int wall)
        {
            var edge = Walls[wall];
            if (!House.Rooms.Contains(edge.Front) || !House.Rooms.Contains(edge.Back)) return "Outside walls are too thick";
            bool IsOn(Vector3 p, float wide)
            {
                var off = p - edge.Center;
                return off.Y > -0.1f && off.Y < HouseLayout.StoryHeight && Math.Abs(edge.AlongX ? off.X : off.Z) < 0.45f + wide / 2 && Math.Abs(edge.AlongX ? off.Z : off.X) < 0.25f;
            }
            bool hung = House.Gears.Any(g => IsOn(g.Mount, 0.3f)) || House.HasAlarmPanel && IsOn(House.AlarmPanel, 0.2f) || House.Cameras.Any(c => IsOn(c.Mount, 0.1f)) ||
                House.Furniture.Any(f => Catalog.Find(f.Id) is { OnWall: true } && IsOn(f.Position, f.Box.X));
            for (int i = 0; i < House.Loot.Count && !hung; i++)
                hung = House.Loot[i].OnWall && StateOf(EntityKind.Loot, i) == LootState.Loose && IsOn(States[Id(EntityKind.Loot, i)].Position, House.Loot[i].Box.X);
            return hung ? "Something's hanging there" : null;
        }

        /// <summary>A saw for an ordinary wall, a welding torch for a steel one.</summary>
        public string CutsThrough(int wall) => Walls[wall].Kind == EdgeKind.SteelWall ? Toolbelt.Torch : Toolbelt.Saw;

        public float CutTakes(int wall) => Walls[wall].Kind == EdgeKind.SteelWall ? TorchTakes : SawTakes;

        public bool CanSaw(int wall) =>
            !Over && CanSwing && Toolbelt.Count(Tools, CutsThrough(wall)) > 0 && StateOf(EntityKind.Wall, wall) == 0 && InReach(EntityKind.Wall, wall) && WhyNotSaw(wall) == null;

        /// <summary>Opens up a wall, which takes the saw (or the torch's gas) with it.</summary>
        public bool TrySaw(int wall)
        {
            if (!CanSaw(wall) || !UseUp(CutsThrough(wall))) return false;
            Set(EntityKind.Wall, wall, 1);
            Write(Walls[wall].Kind == EdgeKind.SteelWall ? "Somebody cut through a steel wall" : "Something came through a wall");
            Crime(Uproar);
            Did?.Invoke($"saw {wall}");
            return true;
        }

        public bool CanSmash(int door) =>
            !Over && CanSwing && Toolbelt.Count(Tools, Toolbelt.Sledge) > 0 && InReach(EntityKind.Door, door) && StateOf(EntityKind.Door, door) is not (DoorState.Open or DoorState.Smashed);

        /// <summary>Takes a door off its hinges with the sledgehammer, which you keep. Everybody hears it.</summary>
        public bool TrySmash(int door)
        {
            if (!CanSmash(door)) return false;
            Set(EntityKind.Door, door, DoorState.Smashed);
            Write(Doors[door].Kind == EdgeKind.FrontDoor ? "Somebody smashed the front door in" : "Somebody smashed a door in");
            Crime(Uproar);
            Did?.Invoke($"smash {door}");
            return true;
        }

        public bool CanClimb(int window) =>
            !Over && !IsStuck && Held < 0 && StateOf(EntityKind.Window, window) == 1 && InReach(EntityKind.Window, window);

        /// <summary>Starts through a broken window. The game moves the robber across.</summary>
        public bool TryClimb(int window)
        {
            if (!CanClimb(window)) return false;
            Did?.Invoke($"climb {window}");
            return true;
        }

        public bool TrySmashCamera(int camera)
        {
            if (Over || !CanSwing || !House.Cameras[camera].Smashable) return false;
            if (StateOf(EntityKind.Camera, camera) == 1 || !InReach(EntityKind.Camera, camera)) return false;
            Set(EntityKind.Camera, camera, 1);
            Write($"Lost signal: {House.Cameras[camera].Name} camera");
            Crime(12);
            Did?.Invoke($"camera {camera}");
            return true;
        }

        public bool HasChecked(int loot) => _checked.Contains(loot);

        /// <summary>The owner touches one of their own things, to show it can be reached.</summary>
        public bool TryCheck(int loot)
        {
            if (Over || !Proving || !InReach(EntityKind.Loot, loot)) return false;
            if (House.Loot[loot].Room > 0) _checked.UnionWith(Contents(loot));
            if (!_checked.Add(loot)) return false;
            Did?.Invoke($"check {loot}");
            return true;
        }

        // The owner, moving their own things about

        public bool CanLiftOwn(int loot) =>
            Living && !Visiting && !HandsOff && !Over && !IsDown && Held < 0 && !House.Loot[loot].InVault && InReach(EntityKind.Loot, loot) &&
            (StateOf(EntityKind.Loot, loot) == LootState.Loose || StateOf(EntityKind.Loot, loot) == LootState.InSafe && IsOpened(House.Loot[loot].Inside));

        public bool TryLiftOwn(int loot)
        {
            if (!CanLiftOwn(loot)) return false;
            Held = loot;
            Set(EntityKind.Loot, loot, LootState.Held);
            CarryHeld(States[Me.Id].Yaw);
            return true;
        }

        /// <summary>They came in the door with it in their arms.</summary>
        public void BringIn(int loot)
        {
            if (!Living || Visiting || Held >= 0) return;
            Held = loot;
            Set(EntityKind.Loot, loot, LootState.Held);
            CarryHeld(States[Me.Id].Yaw);
        }

        /// <summary>Puts it somewhere new for good. The game works out where it fits.</summary>
        public bool TryPlaceOwn(Vector3 at, float yaw)
        {
            if (!Living || Over || Held < 0 || Flat(at - States[Me.Id].Position).Length() > Reach + 0.5f) return false;
            var loot = House.Loot[Held];
            (loot.Position, loot.Yaw, loot.Inside) = (at, yaw, null);
            PutBackOwn();
            return true;
        }

        public bool TryStow(Placed box)
        {
            if (!Living || Over || Held < 0 || House.Loot[Held] == box || House.Loot[Held].Room > 0 || box.Room == 0 || !InReachOf(box)) return false;
            House.Loot[Held].Inside = box;
            if (box is LootDef { IsSafe: true } safe) Set(EntityKind.SafeDoor, House.Loot.IndexOf(safe), 1);
            else if (ApplianceOf(box) is var i) Set(EntityKind.Appliance, i, StateOf(EntityKind.Appliance, i) | Appliance.Open);
            PutBackOwn();
            return true;
        }

        public bool TryTurnOwnSafe(int safe)
        {
            if (!Living || Over || !House.Loot[safe].IsSafe || !InReach(EntityKind.Loot, safe)) return false;
            Set(EntityKind.SafeDoor, safe, 1 - StateOf(EntityKind.SafeDoor, safe));
            return true;
        }

        /// <summary>Whatever's in hand goes where the house says it belongs, along with anything in it.</summary>
        void PutBackOwn()
        {
            int held = Held;
            Held = -1;
            var loot = House.Loot[held];
            States[Id(EntityKind.Loot, held)] = new EntityState { Position = loot.Position, Yaw = loot.Yaw, State = loot.Inside == null ? LootState.Loose : LootState.InSafe };
            MoveWith(held);
            var safe = loot.Room > 0 ? loot : loot.Inside;
            if (safe == null) return;
            int slot = 0;
            for (int i = 0; i < House.Loot.Count; i++)
            {
                var thing = House.Loot[i];
                if (thing.Inside != safe) continue;
                (thing.Position, thing.Yaw) = (safe.Position + HouseLayout.SlotIn(safe, slot++, safe.Yaw), safe.Yaw);
                States[Id(EntityKind.Loot, i)].Position = thing.Position;
                States[Id(EntityKind.Loot, i)].Yaw = thing.Yaw;
            }
        }

        /// <summary>A safe's door, and whether a microwave's running, go where it goes.</summary>
        void MoveWith(int loot)
        {
            var def = House.Loot[loot];
            var now = States[Id(EntityKind.Loot, loot)];
            if (def.IsSafe) States[Id(EntityKind.SafeDoor, loot)].Position = now.Position + Vector3.UnitY * 0.25f;
            else if (ApplianceOf(def) is var i && i >= 0) (States[Id(EntityKind.Appliance, i)].Position, States[Id(EntityKind.Appliance, i)].Yaw) = (now.Position, now.Yaw);
        }

        /// <summary>Cardboard that somebody's picked up, and so knows is cardboard. (Issue 38)</summary>
        public bool IsFoundOut(int loot) => _foundOut.Contains(loot);
        HashSet<int> _foundOut => Me.FoundOut;

        /// <summary>From a fake safe: glitter all over them, so they're easier to spot for the rest of the job, or a mousetrap on the hand, so no tools for a bit.</summary>
        public bool Glittered { get => Me.Glittered; private set => Me.Glittered = value; }
        public bool IsSnapped => Time < _mousetrapUntil;
        float _mousetrapUntil { get => Me.MousetrapUntil; set => Me.MousetrapUntil = value; }
        public const float SnappedFor = 6, GlitterSeen = 1.5f;

        public bool CanTake(int loot)
        {
            if (Over || Proving || IsStuck || !MayRob || _foundOut.Contains(loot) || !InReach(EntityKind.Loot, loot) || House.Loot[loot].Id == Catalog.UnknownSlot || House.Loot[loot].StaysPut) return false;
            int state = StateOf(EntityKind.Loot, loot);
            if (state == LootState.InSafe ? !IsOpened(House.Loot[loot].Inside) || House.Loot[loot].Inside is LootDef box && StateOf(EntityKind.Loot, House.Loot.IndexOf(box)) != LootState.Loose : state != LootState.Loose) return false;
            return House.Loot[loot].Size == LootSize.Small || Held < 0;
        }

        public bool TryTake(int loot)
        {
            if (!CanTake(loot)) return false;
            if (Catalog.IsFakeId(House.Loot[loot].Id))
            {
                // Light and hollow: it's cardboard, and stays where it was.
                _foundOut.Add(loot);
                Write($"Somebody picked up a cardboard {House.Loot[loot].Name}");
                Did?.Invoke($"take {loot}");
                return true;
            }
            if (House.Loot[loot].Size == LootSize.Small)
            {
                Set(EntityKind.Loot, loot, LootState.Pocketed);
            }
            else
            {
                Held = loot;
                Set(EntityKind.Loot, loot, LootState.Held);
                CarryHeld(States[Me.Id].Yaw);
            }
            Crime(0);
            Did?.Invoke($"take {loot}");
            return true;
        }

        public bool CanCrack(int loot) =>
            !Over && CanSwing && House.Loot[loot].IsSafe && !IsCracked(loot) &&
            StateOf(EntityKind.Loot, loot) == LootState.Loose && InReach(EntityKind.Loot, loot);

        public bool TryCrack(int loot)
        {
            if (!CanCrack(loot)) return false;
            Set(EntityKind.SafeDoor, loot, 1);
            Crime(4);
            if (Catalog.IsFakeId(House.Loot[loot].Id)) Surprise(House.Loot[loot].Id);
            Did?.Invoke($"crack {loot}");
            return true;
        }

        /// <summary>Puts down or tosses what's in hand. The game works out where it lands.</summary>
        /// <summary>
        /// Where what they're carrying ends up if they put it down there, and which way it's turned: as near as there's room for all of it, out of the walls
        /// and the furniture. floor gives the height of whatever's under a spot.
        /// </summary>
        public (Vector3 at, float yaw) RoomToPutDown(Vector3 there, float yaw, Func<Vector3, Vector3> floor)
        {
            if (Held < 0) return (there, yaw);
            var box = House.Loot[Held].Box;
            var feet = States[Me.Id].Position;
            var ahead = Flat(there - feet);
            float far = ahead.Length();
            ahead = far < 0.01f ? HouseLayout.Facing(yaw) : ahead / far;
            var aside = new Vector3(ahead.Z, 0, -ahead.X);
            float square = MathF.Round(yaw / 90) * 90; // flat against the wall, if it won't go the way they're holding it
            var spots = new List<(Vector3 at, float yaw, float cost)>();
            for (int back = 0; back <= 20; back++)
                for (int side = -8; side <= 8; side++)
                {
                    var at = there - ahead * (back * 0.1f) + aside * (side * 0.1f);
                    if (Flat(at - feet).Length() > 2.1f || back * 0.1f > far + 0.4f) continue;
                    float cost = MathF.Sqrt(back * back + side * side) * 0.1f;
                    spots.Add((at, yaw, cost));
                    spots.Add((at, square, cost + 0.15f));
                    spots.Add((at, square + 90, cost + 0.5f));
                }
            (Vector3, float)? walls = null;
            foreach (var spot in spots.OrderBy(s => s.cost))
            {
                if (Solid.Hides(feet + Vector3.UnitY, new Vector3(spot.at.X, feet.Y + 1, spot.at.Z), true, true)) continue;
                var at = spot.at == there ? there : floor(spot.at);
                if (at.Y >= feet.Y + 1.6f || !Solid.IsClearOfWalls(box, at, spot.yaw)) continue;
                if (Solid.IsClearOfThings(box, Held, at, spot.yaw)) return (at, spot.yaw);
                walls ??= (at, spot.yaw); // crowded, but it's still in the room
            }
            return walls ?? (there, yaw);
        }

        /// <summary>Where climbing through a window sets them down. isClear is anything else in the way that only the game knows about.</summary>
        public Vector3 PastWindow(int window, Func<Vector3, bool> isClear = null) => Solid.PastWindow(window, States[Me.Id].Position, isClear);

        /// <summary>How they get there, this much of the way through it, from 0 to 1: through the middle of the window, and over whatever's in between.</summary>
        public Vector3 ClimbingThrough(int window, Vector3 from, Vector3 to, float part)
        {
            var sill = Windows[window].Center;
            var at = part < 0.5f ? Vector3.Lerp(from, sill, part * 2) : Vector3.Lerp(sill, to, part * 2 - 1);
            float onto = Math.Max(0, to.Y - sill.Y); // up on a counter, they're most of the way there already
            at.Y = from.Y + (to.Y - from.Y) * part + MathF.Sin(part * MathF.PI) * (0.98f - onto / 2);
            if (part > 0.5f) at.Y = Math.Max(at.Y, Solid.Over(at, sill.Y));
            return at;
        }

        public bool TryDrop(Vector3 landing, float yaw)
        {
            if (Over || Held < 0 || Flat(landing - States[Me.Id].Position).Length() > 2.2f) return false;
            int id = Id(EntityKind.Loot, Held);
            var said = landing;
            if (landing.Y < -0.2f) landing = SafeSpot(House.Loot[Held].Box, Held, States[Me.Id].Position, States[Me.Id].Position) ?? States[Me.Id].Position; // down a pit, nobody'd ever get it back
            States[id] = new EntityState { Position = landing, Yaw = yaw, State = LootState.Loose };
            MoveContents(Held);
            Held = -1;
            Did?.Invoke(FormattableString.Invariant($"drop {said.X:0.###} {said.Y:0.###} {said.Z:0.###} {yaw:0.#}"));
            return true;
        }

        public bool NearVan => !Me.OnFoot && Flat(VanOf(Me).At - States[Me.Id].Position).Length() < VanReach;

        public bool TryLoadVan()
        {
            if (Over || Held < 0 || !NearVan) return false;
            Set(EntityKind.Loot, Held, LootState.InVan);
            Held = -1;
            Did?.Invoke("load");
            return true;
        }

        IEnumerable<int> InPockets => Me.Took.Where(l => StateOf(EntityKind.Loot, l) == LootState.Pocketed);

        public bool CanEmptyPockets => !Over && !Proving && !IsStuck && NearVan && InPockets.Any();

        /// <summary>Everything small they've taken goes in the van, where it's safe from the dog, the owner and the police. In a crew, that makes it everybody's. (Crews)</summary>
        public bool TryEmptyPockets()
        {
            if (!CanEmptyPockets) return false;
            foreach (int loot in InPockets.ToList()) Set(EntityKind.Loot, loot, LootState.InVan);
            Did?.Invoke("pockets");
            return true;
        }

        const float HurriedStart = 2, UsualStart = 0.6f, JustPulledUp = 2.5f;

        /// <summary>
        /// Seconds to get the van going. With police about it's long enough to be dragged out of it, and they don't stop for it.
        /// (docs/plan-cops.md)
        /// </summary>
        public float VanTakes => CopsAbout ? HurriedStart : UsualStart;

        public bool TryDriveOff()
        {
            if (Over || !NearVan || Me.DrivesAway) return false;
            if (!HasStarted) return false;
            Pursued = IsVanHeard;
            Outcome = Outcome.Escaped;
            Did?.Invoke("drive");
            return true;
        }

        /// <summary>
        /// Past the edge of the yard or across the road: off their property, and that's the job done, the same as driving off.
        /// Not with the police on to you, though. You have to lose them first. (Issue 34, step 4)
        /// </summary>
        public bool OffTheLot(Vector3 p) => ToTheEdge(p) < 0;

        /// <summary>How far they are from being off the property, or below zero if they are. (0.9)</summary>
        public float ToTheEdge(Vector3 p)
        {
            float edge = Math.Min(Math.Min(p.X + HouseLayout.Yard, HouseLayout.LotSize + HouseLayout.Yard - p.X), Math.Min(HouseLayout.LotSize + HouseLayout.Yard - p.Z, p.Z - (House.Van.Z - WalkOffPastVan)));
            // Loading a van that's parked somewhere else outside isn't leaving.
            if (Me.DrivesAway && !Me.OnFoot && VanOf(Me) is var van && van.At != House.Van && !IsAway(van)) edge = Math.Max(edge, VanReach - Flat(van.At - p).Length());
            return edge;
        }

        /// <summary>How far past the van, across the road, counts as gone.</summary>
        public const float WalkOffPastVan = 2.5f;

        /// <summary>Whether they left on foot, so the van's still out there.</summary>
        public bool WalkedOff { get; private set; }

        public bool TryWalkOff()
        {
            if (Over || Me.Seat >= 0 || Chasing && !Me.Customer || !OffTheLot(States[Me.Id].Position)) return false; // lose them first
            WalkedOff = true;
            Outcome = Outcome.Escaped;
            Did?.Invoke("walk");
            return true;
        }

        /// <summary>In the log of a house that didn't have to do anything about it.</summary>
        public const string JustLeft = "Whoever it was has gone";

        const string GaveUp = "Gave up";

        /// <summary>The robber is gone, and left everything behind.</summary>
        public void Abandon()
        {
            if (!Over) Die(GaveUp, JustLeft);
        }

        /// <summary>
        /// Their game went quiet in the middle of a crew job, and never came back: everything they had on them drops where they
        /// stood, for the rest of the crew to pick up, and they're out. (Crews)
        /// </summary>
        public void Bail()
        {
            if (Over) return;
            DropCarried();
            Abandon();
        }

        /// <summary>They died on a crew's job. What they were carrying is on the floor for the rest, and what they'd loaded is still in the van. (Crews)</summary>
        public void DropForCrew()
        {
            DropCarried();
            Me.VanKept = true;
        }

        void DropCarried()
        {
            var there = States[Me.Id].Position;
            if (Held >= 0) Spill(Held, Vector3.Zero, there);
            Held = -1;
            int n = 0;
            foreach (int loot in Me.Took.Where(l => StateOf(EntityKind.Loot, l) == LootState.Pocketed).ToList()) Spill(loot, HouseLayout.Facing(70 * n++) * 0.4f, there);
        }

        /// <summary>
        /// They're out of it without getting away, so nothing's in their hands any more. Dead, what they carried is on the floor. Otherwise
        /// it's back where it was, and so is whatever they'd put in their van either way, unless it's the crew's.
        /// </summary>
        public void LetGo(bool dropped)
        {
            if (dropped) DropCarried();
            foreach (int loot in Me.Took.Where(l => StateOf(EntityKind.Loot, l) is var s && (s is LootState.Held or LootState.Pocketed || s == LootState.InVan && !Me.VanKept)).ToList())
            {
                Held = loot;
                PutBackOwn();
            }
            Held = -1;
        }

        /// <summary>
        /// The crew's leader ended the job. Whatever's in their hands and pockets goes back where it was, and they're out of there with
        /// what's in the van. Returns what went back. (Crews)
        /// </summary>
        public List<int> CallItOff()
        {
            var back = new List<int>();
            if (Over) return back;
            foreach (int loot in Me.Took.Where(l => StateOf(EntityKind.Loot, l) is LootState.Held or LootState.Pocketed).ToList())
            {
                Held = loot;
                PutBackOwn();
                back.Add(loot);
            }
            Held = -1;
            Outcome = Outcome.Escaped;
            return back;
        }

        // What a server says happened, when that isn't what the game thought.

        public void Correct(EntityKind kind, int index, EntityState state)
        {
            if (Has(kind, index)) States[Id(kind, index)] = state;
        }

        public void CorrectRobber(EntityState state, int held)
        {
            States[Me.Id] = state;
            Held = held;
            if ((state.State & (int)RobberFlags.Dead) == 0) Outcome = Outcome.InProgress;
        }

        public void CorrectChecked(IEnumerable<int> loot)
        {
            _checked.Clear();
            _checked.UnionWith(loot);
        }

        public void CorrectSawn(ICollection<int> walls)
        {
            for (int i = 0; i < Walls.Count; i++) Set(EntityKind.Wall, i, walls.Contains(i) ? 1 : 0);
        }

        public void End(Outcome outcome, string cause)
        {
            Outcome = outcome;
            CauseOfDeath = cause;
            if (outcome == Outcome.Died)
            {
                States[Me.Id].State |= (int)RobberFlags.Dead;
                HowItHappened ??= Explain();
            }
            CatchOn();
        }

        /// <summary>Fills in what's really in one of a safe's slots.</summary>
        public void Reveal(int loot, string itemId)
        {
            var def = House.Loot[loot];
            if (Catalog.Find(itemId) is { } item) def.Become(item);
            else Set(EntityKind.Loot, loot, LootState.Nothing);
        }

        void Press(int plate)
        {
            int state = StateOf(EntityKind.Plate, plate);
            if ((state & FloorState.On) != 0) return;
            Set(EntityKind.Plate, plate, state | FloorState.On);
            Write("Pressure plate stepped on");
        }

        void Die(string cause, string log)
        {
            Outcome = Outcome.Died;
            CauseOfDeath = cause;
            States[Me.Id].State |= (int)RobberFlags.Dead;
            HowItHappened = Explain();
            Write(log);
        }

        void CarryHeld(float yaw)
        {
            var radians = yaw * MathF.PI / 180f;
            var forward = new Vector3(MathF.Sin(radians), 0, MathF.Cos(radians));
            var right = new Vector3(forward.Z, 0, -forward.X);
            bool big = House.Loot[Held].Size == LootSize.Big;
            var offset = big ? forward * 0.55f + Vector3.UnitY * 0.9f : forward * 0.3f - right * 0.35f + Vector3.UnitY * 0.85f;
            int id = Id(EntityKind.Loot, Held);
            States[id].Position = States[Me.Id].Position + offset;
            States[id].Yaw = yaw;
            MoveContents(Held);
        }

        /// <summary>Keeps a safe's door and what's in it with the safe.</summary>
        void MoveContents(int loot)
        {
            MoveWith(loot);
            if (House.Loot[loot].Room == 0) return;
            var safe = States[Id(EntityKind.Loot, loot)];
            foreach (int i in Contents(loot))
            {
                int id = Id(EntityKind.Loot, i);
                States[id].Position = safe.Position + (House.Loot[i].Position - House.Loot[loot].Position).Length() * Vector3.UnitY;
                States[id].Yaw = safe.Yaw;
            }
        }

        public bool IsInReach(EntityKind kind, int index) => InReach(kind, index);

        bool InReach(EntityKind kind, int index, float reach = Reach)
        {
            // What's put away is as near as what it's in.
            if (kind == EntityKind.Loot && House.Loot[index].Inside is { } box && StateOf(kind, index) == LootState.InSafe) return InReachOf(box);
            var eye = States[Me.Id].Position + Vector3.UnitY * EyeHeight;
            return (Nearest(kind, index, eye) - eye).Length() <= reach;
        }

        const float DoorHeight = 2.1f;

        /// <summary>The nearest part of something, not the floor under the middle of it. A fridge can be used from as far off as it can be pointed at.</summary>
        Vector3 Nearest(EntityKind kind, int index, Vector3 eye)
        {
            var at = States[Id(kind, index)];
            var way = eye - at.Position;
            if (kind == EntityKind.Door) return at.Position + Vector3.UnitY * Math.Clamp(way.Y, 0, DoorHeight);
            if (kind != EntityKind.Loot && kind != EntityKind.Appliance) return at.Position;
            if (kind == EntityKind.Loot && House.Loot[index].OnWall && at.Position != House.Loot[index].Position) return at.Position; // a painting on its back
            var size = kind == EntityKind.Loot ? House.Loot[index].Box : Appliances[index].Box;
            var ahead = HouseLayout.Facing(at.Yaw);
            var side = new Vector3(ahead.Z, 0, -ahead.X);
            return at.Position + Vector3.UnitY * Math.Clamp(way.Y, 0, size.Y)
                + side * Math.Clamp(Vector3.Dot(way, side), -size.X / 2, size.X / 2)
                + ahead * Math.Clamp(Vector3.Dot(way, ahead), -size.Z / 2, size.Z / 2);
        }

        void Set(EntityKind kind, int index, int state)
        {
            States[Id(kind, index)].State = state;
            if (kind == EntityKind.Loot && state is LootState.Held or LootState.Pocketed or LootState.InVan)
            {
                Me.Took.Add(index);
                foreach (var r in Robbers)
                    if (r != Me) r.Took.Remove(index); // or it'd count for both of them
            }
        }
        void Write(string text) => Log.Add(new LogLine(Time, text));
        static Vector3 Flat(Vector3 v) => new Vector3(v.X, 0, v.Z);

        /// <summary>Break-ins start at 2:14 AM on the house's clock.</summary>
        public static string Clock(float time)
        {
            int total = 14 * 60 + (int)time;
            return $"{2 + total / 3600}:{total / 60 % 60:00}:{total % 60:00} AM";
        }
    }
}
