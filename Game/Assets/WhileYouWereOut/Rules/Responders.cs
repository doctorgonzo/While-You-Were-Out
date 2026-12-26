using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>What a responding officer's doing, for showing them.</summary>
    public enum CopMode { InCar, Standing, Walking, Running, Looking, Radio, Forcing, Cuffing, Down }

    /// <summary>
    /// The two officers who come when the police are called. They get out of the car, and one goes in the front while the other
    /// covers the back, or walks around the house if there's no back way out. They search room by room, and whoever sees the
    /// burglar runs at them and radios the other. A hand on them is the cuffs. Somebody who stays hidden long enough is given up on.
    /// A cop who was only going by and saw it does the same, on their own, until the others get here. (docs/plan-cops.md)
    /// Like the dogs, both the server and the burglar's game run them, and only whoever's keeping the time says who got caught.
    /// </summary>
    public sealed partial class BreakIn
    {
        public const string Cuffed = "Cuffed";
        public const int Responders = 2, MostCalled = 4; // for one burglar, and for a full crew

        /// <summary>Where a cop who was only going by comes in Cops, after the ones who were called.</summary>
        public const int Beat = MostCalled;
        public const int MostCops = MostCalled + 1;

        /// <summary>What they're thinking.</summary>
        public enum CopMind { Waiting, Cover, Circle, Search, Look, Check, Chase, Lost, Leave, Gone, Van, Spots, Down }

        const float GetsOut = 1.1f, CopWalks = 2.1f, CopHurries = 3.9f, CopRuns = Stride.FlatOut, CuffReach = 0.85f, CopLooksFor = 2.2f, LostFor = 5, CuffTakes = 0.7f;
        const float OpensFor = 0.5f, ForcesFor = 2.5f, CoversFor = 20, GivesUpAfter = 35, StaysAtMost = 75, CopSure = 0.35f;

        /// <summary>Further than this from a cop and you're out of their sight.</summary>
        public const float LosesSightAt = 28;

        /// <summary>After the acting burglar right now, as opposed to looking for them, or after somebody else.</summary>
        public bool Chasing
        {
            get
            {
                for (int i = 0; i < MostCops; i++)
                    if (IsHere(i) && IsAfterMe(i) && (CopThinks[i] is CopMind.Chase or CopMind.Down || i == Beat && CopThinks[i] == CopMind.Waiting)) return true;
                return false;
            }
        }

        /// <summary>The cop who was going by and came after them, as the street had them when they did. Null if nobody has.</summary>
        public Officer? ChasedBy { get; private set; }

        /// <summary>That cop's off their round and on foot.</summary>
        public bool BeatOut => ChasedBy != null && CopThinks[Beat] != CopMind.Gone;

        /// <summary>When that cop saw them.</summary>
        public float ChasedAt { get; private set; } = -1;

        /// <summary>There are police here who'd stop somebody leaving.</summary>
        public bool CopsAbout => PoliceHere && !PoliceGaveUp || BeatOut;

        bool IsHere(int cop) => cop == Beat ? BeatOut : PoliceHere && cop < CopsSent;

        /// <summary>Out of the car, or off their round.</summary>
        public bool IsCopOut(int cop) => IsHere(cop) && CopThinks[cop] is not (CopMind.Waiting or CopMind.Gone);

        /// <summary>They lost you and took another call instead.</summary>
        public bool CalledAway { get; private set; }
        const float SeenInFlashlight = 10, SeenHidden = 2, Spotlit = 14, SeenLit = 16, CopsFeel = 1.3f;

        /// <summary>Where the officers are and what they look like they're doing. State is a CopMode.</summary>
        public readonly EntityState[] Cops = new EntityState[MostCops];

        public readonly CopMind[] CopThinks = { CopMind.Waiting, CopMind.Waiting, CopMind.Waiting, CopMind.Waiting, CopMind.Gone };

        /// <summary>Where each of them is going.</summary>
        public readonly Vector3[] CopGoal = new Vector3[MostCops];

        /// <summary>They've pulled up. They stay until they've caught somebody or given up.</summary>
        public bool PoliceHere => _copsAt >= 0;

        /// <summary>They searched, found nobody, and left.</summary>
        public bool PoliceGaveUp { get; private set; }

        /// <summary>One of them has seen the burglar since they got here.</summary>
        public bool CopsOnTo { get; private set; }

        float _copsAt = -1, _lastSeen;
        bool _lookedAll; // every room once, since they last saw anybody
        readonly float[] _copMindAt = new float[MostCops], _copBusyUntil = new float[MostCops], _copJoined = new float[MostCops], _copNotesAt = new float[MostCops], _copHolds = new float[MostCops], _copChecked = new float[MostCops];
        readonly float[] _copDetour = new float[MostCops], _copAtVan = new float[MostCops]; // when they got to the van, or 0
        readonly Stride[] _copStride = new Stride[MostCops];
        readonly Vector2[] _copWay = new Vector2[MostCops];
        readonly int[] _copDoor = { -1, -1, -1, -1, -1 }, _copRoom = { -1, -1, -1, -1, -1 }, _copTrap = { -1, -1, -1, -1, -1 }, _copAfter = { -1, -1, -1, -1, -1 }, _copLap = new int[MostCops];
        readonly bool[] _copTold = new bool[MostCops]; // the server says where this one's going
        readonly List<Vector3>[] _copSpots = new List<Vector3>[MostCops];
        DogLegs[] _copLegs;
        List<List<Tile>> _rooms;
        readonly HashSet<int> _searched = new HashSet<int>();
        List<Vector3> _around;
        DogMap _copMap;
        Vector3 _beatFrom; // where a cop going by left their round
        int _back = -1;

        /// <summary>Where the car usually pulls up, as the house has it: behind the van. (PoliceSpots)</summary>
        Vector3 CarSpot => House.Van + new Vector3(6.5f, 0, 0);

        void Arrive()
        {
            _copsAt = _lastSeen = Time;
            LearnTheHouse();
            PickSpots(now: true);
            int come = Math.Clamp(Crowd + 1 + (_calledMore ? 1 : 0), Responders, MostCalled);
            for (int i = 0; i < (PoliceTake == null ? Responders : come); i++) PullUp(i);
            Write("The police got here");
        }

        /// <summary>One more of them's here, two to a car.</summary>
        void PullUp(int cop)
        {
            CopsSent = Math.Max(CopsSent, cop + 1);
            _copJoined[cop] = Time + cop / 2 * SecondCarBehind;
            Cops[cop] = new EntityState { Position = OutOf(cop) - Vector3.UnitY * 0.03f, Yaw = 0, State = (int)CopMode.InCar };
            CopThink(cop, CopMind.Waiting);
        }

        /// <summary>How far behind the first car a second one stops.</summary>
        public const float SecondCar = 6.2f, SecondCarBehind = 2; // meters, and seconds

        /// <summary>What any of them needs to get around here, once.</summary>
        void LearnTheHouse()
        {
            if (_copLegs != null) return;
            var map = _copMap = new DogMap(this, Solid, true) { ThroughDoors = true, OnRoad = OnTheRoad };
            _copLegs = Enumerable.Range(0, MostCops).Select(_ => new DogLegs(this, map)).ToArray();
            _rooms = RoomsInside();
            // A way out the back, if there is one.
            var front = House.Edges.FirstOrDefault(e => e.Kind == EdgeKind.FrontDoor);
            for (int i = 0; i < Doors.Count; i++)
                if (Doors[i].Kind != EdgeKind.FrontDoor && !Doors[i].Equals(front) && House.IsInside(Doors[i].Front.Center) != House.IsInside(Doors[i].Back.Center)) _back = i;
            _around = AroundTheHouse();
        }

        const float Shouts = 0.6f; // seconds, before they run

        /// <summary>A cop going by leaves their round and comes after whoever they saw.</summary>
        void ComeAfter(Officer officer)
        {
            LearnTheHouse();
            (ChasedBy, ChasedAt, CopsOnTo) = (officer, Time, true);
            var me = States[Me.Id].Position;
            _beatFrom = FromStreet(officer.X, -0.03f, officer.Z);
            float toward = HouseLayout.YawOf(me - _beatFrom);
            // Out of the car on the side they saw them from.
            var at = officer.Kind == PatrolKind.OnFoot ? _beatFrom : _beatFrom + HouseLayout.Facing(toward) * 1.5f;
            at.Y = -0.03f;
            Cops[Beat] = new EntityState { Position = at, Yaw = toward, State = (int)CopMode.Standing };
            (_copDoor[Beat], _copRoom[Beat], _copTrap[Beat], _copDetour[Beat], _copBusyUntil[Beat], _copHolds[Beat], _copAtVan[Beat]) = (-1, -1, -1, 0, 0, 0, 0);
            _copAfter[Beat] = Acting;
            (_copStride[Beat], _copWay[Beat]) = (default, Vector2.Zero);
            (Me.CopsKnow, Me.LastKnown, Me.KnownAt, _lastSeen) = (true, me, Time, Time);
            CopThink(Beat, CopMind.Waiting);
        }

        void CopThink(int cop, CopMind mind)
        {
            (CopThinks[cop], _copMindAt[cop]) = (mind, Time);
            _copLegs?[cop].Forget();
        }

        float CopThought(int cop) => Time - _copMindAt[cop];

        /// <summary>Every room in the house: the floor you can get around without going through a wall, a door or a window.</summary>
        List<List<Tile>> RoomsInside()
        {
            var inside = new HashSet<Tile>(House.Floors.Where(t => House.IsInside(t.Center)));
            var shut = new HashSet<(Tile, Tile)>();
            foreach (var e in House.Edges)
            {
                shut.Add((e.Front, e.Back));
                shut.Add((e.Back, e.Front));
            }
            var rooms = new List<List<Tile>>();
            var seen = new HashSet<Tile>();
            foreach (var start in inside.OrderBy(t => t.Y).ThenBy(t => t.X).ThenBy(t => t.Z))
            {
                if (!seen.Add(start)) continue;
                var room = new List<Tile> { start };
                for (int i = 0; i < room.Count; i++)
                {
                    var t = room[i];
                    foreach (var n in new[] { new Tile(t.X + 1, t.Z, t.Y), new Tile(t.X - 1, t.Z, t.Y), new Tile(t.X, t.Z + 1, t.Y), new Tile(t.X, t.Z - 1, t.Y) })
                        if (inside.Contains(n) && !shut.Contains((t, n)) && seen.Add(n)) room.Add(n);
                }
                rooms.Add(room);
            }
            return rooms;
        }

        /// <summary>The corners of the ground floor, a step out from the walls, going around.</summary>
        List<Vector3> AroundTheHouse()
        {
            var ground = House.Floors.Where(t => t.Y == 0 && House.IsInside(t.Center)).ToList();
            if (ground.Count == 0) return new List<Vector3> { CarSpot };
            float x0 = ground.Min(t => t.X) - 1.5f, x1 = ground.Max(t => t.X) + 2.5f, z0 = ground.Min(t => t.Z) - 1.5f, z1 = ground.Max(t => t.Z) + 2.5f;
            const float edge = HouseLayout.Yard - 0.5f, far = HouseLayout.LotSize + edge;
            float X(float x) => Math.Clamp(x, -edge, far);
            float Z(float z) => Math.Clamp(z, -edge, far);
            return new List<Vector3> { new Vector3(X(x0), 0, Z(z0)), new Vector3(X(x0), 0, Z(z1)), new Vector3(X(x1), 0, Z(z1)), new Vector3(X(x1), 0, Z(z0)) };
        }

        /// <summary>Where to stand to look over a room: the floor nearest its middle that there's room to stand on.</summary>
        Vector3 MiddleOf(List<Tile> room, DogMap map)
        {
            var middle = new Vector3(room.Average(t => t.Center.X), room[0].Center.Y, room.Average(t => t.Center.Z));
            var best = room.Where(map.CanStand).OrderBy(t => (t.Center - middle).LengthSquared()).FirstOrDefault();
            return map.PointOf(room.Contains(best) ? best : room[0]);
        }

        /// <summary>The nearest room nobody's looked in yet. Once they've all been looked in, they start again.</summary>
        int NextRoom(int cop)
        {
            if (_rooms.Count == 0) return -1;
            if (_searched.Count >= _rooms.Count)
            {
                _lookedAll = true;
                _searched.Clear();
            }
            var at = Cops[cop].Position;
            int best = -1;
            float nearest = float.MaxValue;
            for (int i = 0; i < _rooms.Count; i++)
            {
                if (_searched.Contains(i) || _rooms.Count > 1 && Enumerable.Range(0, MostCops).Any(c => c != cop && IsHere(c) && _copRoom[c] == i)) continue;
                var middle = _rooms[i][_rooms[i].Count / 2].Center;
                float far = Flat(middle - at).Length() + Math.Abs(middle.Y - at.Y) * 4 - WorthGoing * (_clues.TryGetValue(i, out int clues) ? Math.Min(clues, 3) : 0);
                if (far < nearest) (best, nearest) = (i, far);
            }
            // The others have the last of them, so they go and help.
            return best >= 0 ? best : Enumerable.Range(0, MostCops).Where(c => c != cop && IsHere(c)).Select(c => _copRoom[c]).Where(r => r >= 0 && !_searched.Contains(r)).DefaultIfEmpty(-1).First();
        }

        /// <summary>What one of them can see and hear of the burglar. It's only worked out a few times a second.</summary>
        void CopSenses(int cop, float speed)
        {
            if (Time < Me.CopLooksAt[cop] && Me.CopLooksAt[cop] < Time + 1) return;
            Me.CopLooksAt[cop] = Time + 0.1f;
            var me = States[Me.Id].Position;
            var them = Cops[cop];
            var eye = them.Position + Vector3.UnitY * EyeHeight;
            bool low = (MyFlags & RobberFlags.Crouched) != 0;
            var way = Flat(me - them.Position);
            float far = (me - them.Position).Length();
            Me.CopHears[cop] = far < Loudness(speed, MyFlags) * 0.7f * (IsSwingingCrowbar ? 2 : 1);
            Me.CopSees[cop] = false;
            bool inside = House.IsInside(me);
            // Out on the sidewalk with nothing in their hands, they're just somebody walking by, and so's a customer in an open shop.
            // Anybody in the yard of a house they've been called to is a suspect, and so is anybody they find sitting in the van.
            if (!Me.CopsKnow && !(Me.Seat >= 0 && far < LooksInVan) && (inside ? HasClerk : !DogMap.IsOnProperty(me)) && !IsCrime) return;
            if (far > FarthestSeen) return;
            // A light on, or daylight, and they don't need to be anywhere near.
            float reach = IsHidden ? SeenHidden : IsInShadow(me) ? SeenInFlashlight : inside ? SeenLit : FarthestSeen;
            if ((MyFlags & RobberFlags.Light) != 0) reach = Math.Max(reach, Spotlit);
            // Running after somebody in the open, they don't lose them just because it's dark.
            if (CopThinks[cop] == CopMind.Chase && !IsHidden && !inside) reach = Math.Max(reach, FarthestSeen);
            if (far > reach) return;
            float ahead = way.Length() < 0.3f ? 1 : Vector3.Dot(way / way.Length(), HouseLayout.Facing(them.Yaw));
            if (far > CopsFeel && ahead < (CopThinks[cop] == CopMind.Chase ? -0.2f : 0.5f)) return;
            Me.CopSees[cop] = !Solid.Hides(eye, me + Vector3.UnitY * (low ? 0.6f : 1.1f));
        }

        /// <summary>What the police make of the acting burglar.</summary>
        void LookForMe(float dt)
        {
            var me = States[Me.Id].Position;
            bool anySees = false;
            for (int i = 0; i < MostCops; i++)
            {
                if (!IsHere(i) || CopThinks[i] is CopMind.Waiting or CopMind.Leave or CopMind.Gone or CopMind.Down)
                {
                    Me.CopSees[i] = Me.CopHears[i] = false;
                    continue;
                }
                CopSenses(i, Me.Speed);
                // Far enough off and they can't keep you in sight, however clear the view. (Step 4: GTA-lite)
                float far = Flat(me - Cops[i].Position).Length();
                if (Me.CopSees[i] && far > LosesSightAt) Me.CopSees[i] = false;
                Me.CopSure[i] = Me.CopSees[i] ? Me.CopSure[i] + dt * (far < 4 ? 4 : 1.5f) : Math.Max(0, Me.CopSure[i] - dt);
                if (Me.CopSees[i] && (Me.CopSure[i] > CopSure || Me.CopsKnow)) anySees = true;
            }
            if (anySees)
            {
                (Me.LastKnown, Me.KnownAt, _lastSeen, _lookedAll) = (me, Time, Time, false);
                if (!CopsOnTo) Write("The police saw them");
                CopsOnTo = Me.CopsKnow = true;
                ComeForMe(); // they radio each other
            }
            else if (Me.CopsKnow)
            {
                // Somebody who's still running can be heard.
                for (int i = 0; i < MostCops; i++)
                    if (Me.CopHears[i] && IsAfterMe(i) && CopThinks[i] is CopMind.Chase or CopMind.Lost) (Me.LastKnown, Me.KnownAt) = (me, Time);
            }
        }

        void RunCops(float dt)
        {
            if (Proving) return;
            bool anybody = Enumerable.Range(0, Robbers.Count).Any(IsStill);
            bool alone = _idling || Robbers.Any(r => r.Customer && !r.Left); // whoever it was has gone, and the police still have a look
            if (!anybody && !alone) return;
            SendNearest();
            PickSpots();
            if (!PoliceHere && Time >= PoliceAt) Arrive();
            if (!CopsAbout) return;
            MoreArrive();
            int was = Acting;
            for (int r = 0; r < Robbers.Count; r++)
            {
                if (!IsStill(r)) continue;
                Acting = r;
                LookForMe(dt);
            }
            for (int i = 0; i < MostCops && (anybody || alone); i++)
            {
                if (!IsHere(i)) continue;
                Acting = TargetOf(i);
                NoticeClues(i);
                RunCop(i, dt);
                anybody = Enumerable.Range(0, Robbers.Count).Any(IsStill);
            }
            Acting = was;
            if (!anybody && !alone) return;

            if (Time > _lastSeen + GivesUpAfter && (_lookedAll || Time > _lastSeen + StaysAtMost) && CopThinks.All(m => m is not (CopMind.Chase or CopMind.Down)))
                for (int i = 0; i < MostCops; i++)
                    if (IsHere(i) && CopThinks[i] is not (CopMind.Leave or CopMind.Gone))
                    {
                        if (i == Beat)
                        {
                            // They don't go anywhere until whoever they radioed gets here. Whoever keeps the time knows if that's coming.
                            if (PoliceTake == null || !PoliceHere && PoliceAt < float.MaxValue) continue;
                            Write("The cop went back to their round");
                        }
                        if (i == 0)
                        {
                            // Something more important came over the radio.
                            Write(CopsOnTo ? "The police got another call" : "The police gave up");
                            CalledAway = CopsOnTo;
                        }
                        CopThink(i, CopMind.Leave);
                    }
            if (PoliceHere && !PoliceGaveUp && CopThinks.Take(CopsSent).All(m => m == CopMind.Gone))
            {
                PoliceGaveUp = true;
                Write("The police left");
            }
            if (!CopsAbout) Rearm();
        }

        void RunCop(int cop, float dt)
        {
            ref var them = ref Cops[cop];
            var me = States[Me.Id].Position;
            var legs = _copLegs[cop];
            _copStride[cop].Went(_copWay[cop], dt);
            void Show(ref EntityState it, CopMode mode) => it.State = (int)mode;

            if (CopThinks[cop] == CopMind.Down)
            {
                // Shoved over. They get up, and they aren't happy.
                (_copWay[cop], _copBusyUntil[cop], _copDoor[cop], _copTrap[cop], _copHolds[cop]) = (Vector2.Zero, 0, -1, -1, 0);
                Show(ref them, CopMode.Down);
                if (CopThought(cop) >= CopDownFor) CopThink(cop, CopMind.Chase);
                return;
            }

            if (StaysWith(cop, ref them, dt)) return;

            // A door in the way gets opened, or forced if it's locked, before anybody goes on. A trap gets made safe.
            if (Time < _copBusyUntil[cop])
            {
                _copWay[cop] = Vector2.Zero;
                Show(ref them, _copTrap[cop] >= 0 ? CopMode.Looking : _copDoor[cop] >= 0 && IsLocked(_copDoor[cop]) ? CopMode.Forcing : CopMode.Standing);
                return;
            }
            if (_copDoor[cop] >= 0)
            {
                if (IsLocked(_copDoor[cop])) Write("The police forced a door");
                Set(EntityKind.Door, _copDoor[cop], DoorState.Open);
                _noticed.Add(Id(EntityKind.Door, _copDoor[cop])); // that one was them
                if (PoliceTake != null) ResidentDid.Add(Id(EntityKind.Door, _copDoor[cop]));
                _copDoor[cop] = -1;
                legs.Forget();
            }

            int passes = _copTrap[cop]; // a game that's only told about it waits as long, and leaves what happened to the server
            if (passes >= 0)
            {
                MakeSafe(passes);
                _copTrap[cop] = -1;
            }

            bool Go(ref EntityState it, Vector3 goal, float speed)
            {
                var was = it.Position;
                if (speed >= CopRuns) speed = _copStride[cop].Toward(_copWay[cop]);
                if (WaitsBehind(cop)) speed = 0;
                else if (IsBehindAnother(cop)) speed *= 0.5f;
                bool there = legs.Go(ref it, goal, speed, dt);
                _copWay[cop] = new Vector2(it.Position.X - was.X, it.Position.Z - was.Z);
                // Up off the floor a little: on the last of the stairs they're level with the top of the wall below, and not in it.
                bool Stops(Vector3 a, Vector3 b, bool throughDoors) => Solid.StopsWalking(a + Vector3.UnitY * 0.2f, b + Vector3.UnitY * 0.2f, -1, throughDoors);
                var mid = (was + it.Position) / 2;
                bool atDoor = false;
                if (!Stops(was, it.Position, false))
                {
                    // At arm's length from a shut door, and not with their nose through it.
                    atDoor = legs.MeetsDoor(it.Position, ArmsLength, Stops, out var ahead);
                    if (atDoor) mid = ahead;
                    var onto = Tile.At(it.Position);
                    int trap = onto.Equals(Tile.At(was)) ? -1 : TrapOn(onto);
                    if (trap >= 0 && trap != passes)
                    {
                        it.Position = was;
                        _copTrap[cop] = trap;
                        _copBusyUntil[cop] = Time + (CopThinks[cop] == CopMind.Chase ? MakesSafeRunning : MakesSafe);
                        Say(cop, CopLine.Trap);
                        return false;
                    }
                    if (!atDoor) return there;
                }
                // They stop at it and open it.
                int door = -1;
                float nearest = 1.2f;
                for (int d = 0; d < Doors.Count; d++)
                {
                    float off = Flat(Doors[d].Center - mid).Length();
                    if (!IsOpen(d) && off < nearest && Math.Abs(Doors[d].Center.Y - mid.Y) < 2) (door, nearest) = (d, off);
                }
                if (!atDoor) it.Position = was;
                if (door < 0) return there;
                _copDoor[cop] = door;
                _copBusyUntil[cop] = Time + (IsLocked(door) ? ForcesFor : OpensFor);
                if (IsLocked(door)) PatrolsHear(Clank);
                return false;
            }

            switch (CopThinks[cop])
            {
                case CopMind.Waiting when cop == Beat:
                    // A shout first, and out of the car if they came in one.
                    DogLegs.Face(ref them, HouseLayout.YawOf(me - them.Position), dt);
                    Show(ref them, CopMode.Standing);
                    if (CopThought(cop) >= (ChasedBy is { Kind: PatrolKind.OnFoot } ? Shouts : GetsOut)) CopThink(cop, CopMind.Chase);
                    break;

                case CopMind.Waiting:
                    Show(ref them, CopMode.InCar);
                    if (Time < _copJoined[cop] + GetsOut * (cop % 2 + 1)) break;
                    them.Position.Y = -0.03f;
                    CopThink(cop, cop is 1 or VanGuard ? CopMind.Van : CopMind.Search);
                    break;

                case CopMind.Van:
                    // One of them has a look at the van on the way past. With a third one here, they stay by it.
                    bool atVan = Go(ref them, House.Van + new Vector3(0, -0.03f, 1.4f), CopHurries);
                    if (atVan) DogLegs.Face(ref them, HouseLayout.YawOf(cop == VanGuard && CopThought(cop) > CopLooksFor * 3 ? House.TryGetFrontDoor(out var front, out _) ? front.Center - them.Position : Vector3.UnitZ : -Vector3.UnitZ), dt);
                    Show(ref them, atVan ? CopThought(cop) > CopLooksFor * 3 ? CopMode.Standing : CopMode.Looking : CopMode.Walking);
                    if (!atVan) break;
                    if (_noticed.Add(-1)) Say(cop, CopLine.Van);
                    if (_copAtVan[cop] == 0) _copAtVan[cop] = Time;
                    if (cop == VanGuard || Time < _copAtVan[cop] + CopLooksFor) break;
                    _copAtVan[cop] = 0;
                    CopThink(cop, _back >= 0 ? CopMind.Cover : CopMind.Circle);
                    break;

                case CopMind.Cover:
                    // Outside the back door, watching it.
                    var door = Doors[_back];
                    var outside = House.IsInside(door.Front.Center) ? door.Back.Center : door.Front.Center;
                    var stand = outside + (outside - door.Center) * 0.8f;
                    stand.Y = -0.03f;
                    bool covering = Go(ref them, stand, CopHurries);
                    if (covering) DogLegs.Face(ref them, HouseLayout.YawOf(door.Center - them.Position), dt);
                    Show(ref them, covering ? CopMode.Standing : CopMode.Walking);
                    if (covering && CopThought(cop) > CoversFor) CopThink(cop, CopMind.Search);
                    break;

                case CopMind.Circle:
                    // Around the house, a look along each wall, and then in.
                    var corner = _around[_copLap[cop] % _around.Count];
                    bool atCorner = Go(ref them, corner, CopWalks);
                    if (!atCorner)
                    {
                        Show(ref them, CopMode.Walking);
                        break;
                    }
                    var along = _around[(_copLap[cop] + 1) % _around.Count] - corner;
                    DogLegs.Face(ref them, HouseLayout.YawOf(along), dt);
                    Show(ref them, CopMode.Looking);
                    if (CopThought(cop) < CopLooksFor) break;
                    _copLap[cop]++;
                    CopThink(cop, _copLap[cop] > _around.Count ? CopMind.Search : CopMind.Circle);
                    break;

                case CopMind.Search:
                    if (Investigates(cop)) break;
                    if (!_copTold[cop])
                    {
                        if (_copRoom[cop] < 0) _copRoom[cop] = NextRoom(cop);
                        if (_copRoom[cop] < 0)
                        {
                            Show(ref them, CopMode.Standing);
                            break;
                        }
                        CopGoal[cop] = MiddleOf(_rooms[_copRoom[cop]], legs.Map);
                    }
                    bool hurry = Time < _copDetour[cop];
                    bool inRoom = Go(ref them, CopGoal[cop], hurry ? CopRuns : CopWalks);
                    Show(ref them, hurry ? CopMode.Running : CopMode.Walking);
                    if (hurry && Me.CopSees[cop] && House.IsInside(them.Position) == House.IsInside(me)) _copDetour[cop] = 0;
                    if (inRoom) CopThink(cop, CopMind.Look);
                    break;

                case CopMind.Look:
                    // A slow sweep of the flashlight, one way and back.
                    them.Yaw += (CopThought(cop) < CopLooksFor / 2 ? 70 : -70) * dt;
                    Show(ref them, CopMode.Looking);
                    if (Investigates(cop) || CopThought(cop) < CopLooksFor || _copTold[cop]) break;
                    _copSpots[cop] = _copRoom[cop] >= 0 ? HidingSpots(cop, _copRoom[cop]) : null;
                    CopThink(cop, CopMind.Spots);
                    break;

                case CopMind.Spots:
                    // Where would they hide? A couple of those, close up.
                    if (Investigates(cop)) break;
                    if (_copSpots[cop] is { Count: > 0 } spots) CopGoal[cop] = spots[0];
                    else if (!_copTold[cop])
                    {
                        if (_copRoom[cop] >= 0 && _searched.Add(_copRoom[cop])) Say(cop, CopLine.Clear);
                        _copRoom[cop] = -1;
                        CopThink(cop, CopMind.Search);
                        break;
                    }
                    if (!Go(ref them, CopGoal[cop], CopWalks))
                    {
                        Show(ref them, CopMode.Walking);
                        _copMindAt[cop] = Time; // the look starts once they're there
                        break;
                    }
                    Show(ref them, CopMode.Looking);
                    if (_copTold[cop] || CopThought(cop) < SpotLook) break;
                    _copSpots[cop].RemoveAt(0);
                    CopThink(cop, CopMind.Spots);
                    break;

                case CopMind.Check:
                    // Something made a noise over there.
                    bool checkedIt = Go(ref them, CopGoal[cop], CopHurries);
                    Show(ref them, CopMode.Walking);
                    if (checkedIt) CopThink(cop, CopMind.Look);
                    break;

                case CopMind.Chase when Me.Customer:
                    // A customer's game: they're after somebody else, and the server says where.
                    Show(ref them, Go(ref them, CopGoal[cop], CopRuns) ? CopMode.Standing : CopMode.Running);
                    break;

                case CopMind.Chase:
                    CopGoal[cop] = Me.LastKnown;
                    float off = Flat(me - them.Position).Length();
                    bool close = (Me.Seat < 0 ? off < CuffReach : off < PulledFrom && Me.Speed < CopRuns) && Math.Abs(me.Y - them.Position.Y) < 1.1f
                        && !Solid.Hides(them.Position + Vector3.UnitY, me + Vector3.UnitY, true, true);
                    if (!close) _copHolds[cop] = Math.Max(0, _copHolds[cop] - dt * 2);
                    else
                    {
                        // A hand on them, and a moment to shove it off. Running doesn't: they run too.
                        if (Me.Speed > 1 || legs.Map.IsMidJump(them.Position)) Go(ref them, me, off > (Me.Seat < 0 ? CuffReach * 0.7f : PulledFrom - 0.2f) ? CopRuns : Math.Min(Me.Speed, CopRuns - 0.1f));
                        else _copWay[cop] = Vector2.Zero;
                        DogLegs.Face(ref them, HouseLayout.YawOf(me - them.Position), dt);
                        Show(ref them, CopMode.Cuffing);
                        if ((_copHolds[cop] += dt) < CuffTakes || PoliceTake == null) break; // the server says so, if it was
                        (Outcome, CauseOfDeath) = (Outcome.Busted, Cuffed);
                        _cuffed[cop] = (Me.Account, me, Time);
                        Write("The police cuffed them");
                        // With more of them to find, whoever made the arrest is busy with it.
                        if (Crowd > 0) CopThink(cop, CopMind.Leave);
                        break;
                    }
                    bool atLast = Go(ref them, Me.LastKnown, CopRuns);
                    if (atLast && !legs.Reaches && Me.CopSees[cop])
                    {
                        // Over a pit, say, with no way around. They stay right there and keep their eyes on them.
                        DogLegs.Face(ref them, HouseLayout.YawOf(me - them.Position), dt);
                        Show(ref them, CopMode.Standing);
                        break;
                    }
                    Show(ref them, CopMode.Running);
                    // As near as they can get, and still not near enough: through a window, say. They go another way.
                    if (atLast && Time > Me.KnownAt + 1) CopThink(cop, CopMind.Lost);
                    else if (atLast && (!legs.Reaches || CopThought(cop) > 2 && Flat(me - them.Position).Length() > 2))
                    {
                        // Through a window, say. They go round to the room it's in, and don't stop to stare on the way.
                        _copDetour[cop] = Time + 8;
                        var tile = Tile.At(Me.LastKnown);
                        _copRoom[cop] = _rooms.FindIndex(r => r.Contains(tile));
                        CopThink(cop, CopMind.Search);
                    }
                    break;

                case CopMind.Lost:
                    // Where'd they go? A look around where they were last seen, and then back to searching.
                    them.Yaw += 120 * dt;
                    Show(ref them, CopMode.Radio);
                    if (CopThought(cop) > LostFor) CopThink(cop, CopMind.Search);
                    else if (CopThought(cop) > 1 && Me.CopSees[cop] && Flat(me - them.Position).Length() < 2.5f) CopThink(cop, CopMind.Chase);
                    break;

                case CopMind.Leave:
                    bool atCar = WalksOff(cop, ref them, dt) || !_onFoot[cop] && Go(ref them, cop == Beat ? _beatFrom : OutOf(CarFor(cop) * 2 + cop % 2), CopWalks) && (cop == Beat || HasCarFor(cop));
                    Show(ref them, CopMode.Walking);
                    if (atCar) CopThink(cop, CopMind.Gone);
                    break;

                case CopMind.Gone:
                    Show(ref them, CopMode.InCar);
                    break;
            }
        }

        /// <summary>How far off the floor one of them is, for a game to draw. It's only over a pit that they jump.</summary>
        public float JumpOf(int cop)
        {
            if (_copLegs == null || cop >= _copLegs.Length || !_copLegs[cop].Map.IsMidJump(Cops[cop].Position)) return 0;
            var at = Cops[cop].Position;
            var way = HouseLayout.Facing(Cops[cop].Yaw);
            float over = Math.Abs(way.X) > Math.Abs(way.Z) ? at.X - MathF.Floor(at.X) : at.Z - MathF.Floor(at.Z);
            return 0.35f * MathF.Sin(over * MathF.PI);
        }

        const float OnHeels = 0.8f, ArmsLength = 0.45f;

        /// <summary>Another of them who's after the same burglar is nearer, and there's no room for two on the same spot.</summary>
        bool WaitsBehind(int cop)
        {
            if (CopThinks[cop] != CopMind.Chase || _copLegs[cop].Map.IsMidJump(Cops[cop].Position)) return false;
            var at = Cops[cop].Position;
            for (int i = 0; i < MostCops; i++)
            {
                if (i == cop || !IsCopOut(i) || CopThinks[i] != CopMind.Chase || Robbers.Count > 1 && _copAfter[i] != _copAfter[cop]) continue;
                var other = Cops[i].Position;
                if (Math.Abs(other.Y - at.Y) > 1 || Flat(other - at).Length() > 0.5f) continue;
                float nearer = Flat(Me.LastKnown - at).Length() - Flat(Me.LastKnown - other).Length();
                if ((nearer > 0.02f || nearer > -0.02f && i < cop) && !Solid.StopsWalking(at, other, -1, true)) return true;
            }
            return false;
        }

        /// <summary>
        /// Right on the heels of another of them who's going the same way. They drop back a bit, or two cops after the same burglar end up
        /// as one, step for step. Whoever's in front, or came first, doesn't slow down, so nobody waits for anybody who's waiting.
        /// </summary>
        bool IsBehindAnother(int cop)
        {
            var way = _copWay[cop];
            if (way.Length() < 0.001f) return false;
            for (int i = 0; i < MostCops; i++)
            {
                if (i == cop || !IsCopOut(i) || Vector2.Dot(_copWay[i], way) <= 0) continue;
                var off = Cops[i].Position - Cops[cop].Position;
                if (Math.Abs(off.Y) > 1 || Flat(off).Length() > OnHeels) continue;
                float ahead = Vector2.Dot(new Vector2(off.X, off.Z), Vector2.Normalize(way));
                if (ahead > 0.05f || ahead > -0.05f && i < cop) return true;
            }
            return false;
        }

        const float ChecksEvery = 6;

        /// <summary>Footsteps, or the dog going off at somebody, are worth more than the next room. True if that's where they're off to.</summary>
        bool Investigates(int cop)
        {
            if (_copTold[cop] || Time < _copChecked[cop] + ChecksEvery || Time < _copDetour[cop]) return false;
            var from = Cops[cop].Position;
            int heard = Enumerable.Range(0, Robbers.Count).Where(r => IsStill(r) && Robbers[r].CopHears[cop]).DefaultIfEmpty(-1).First();
            bool dog = heard < 0 && HasDog && DogThinks is DogMind.Warn or DogMind.Chase or DogMind.Bite && (States[DogId].Position - from).Length() < 18;
            if (heard < 0 && !dog) return false;
            _copChecked[cop] = Time;
            CopGoal[cop] = heard >= 0 ? States[Robbers[heard].Id].Position : States[DogId].Position;
            Say(cop, dog ? CopLine.Dog : CopLine.Heard);
            CopThink(cop, CopMind.Check);
            return true;
        }

        // What a server says about them

        /// <summary>The server's word on where one of them is and what they're thinking.</summary>
        public void HearCop(int cop, CopMind mind, EntityState state, Vector3 goal)
        {
            if (cop < 0 || cop >= MostCalled || Proving) return;
            if (!PoliceHere) Arrive();
            while (cop >= CopsSent) PullUp(CopsSent);
            Hear(cop, mind, state, goal);
            if (mind == CopMind.Gone && CopThinks.Take(CopsSent).All(m => m == CopMind.Gone)) PoliceGaveUp = true;
        }

        /// <summary>The same for a cop who was only going by, and which one it is.</summary>
        public void HearBeat(int officer, CopMind mind, EntityState state, Vector3 goal)
        {
            if (Proving || !BeatOut && mind == CopMind.Gone) return;
            if (!BeatOut || ChasedBy?.Id != officer)
            {
                int who = _officers.FindIndex(o => o.Id == officer);
                if (who < 0) return;
                ComeAfter(_officers[who]);
                Cops[Beat] = state;
            }
            Hear(Beat, mind, state, goal);
        }

        void Hear(int cop, CopMind mind, EntityState state, Vector3 goal)
        {
            if (CopThinks[cop] != mind) CopThink(cop, mind);
            CopGoal[cop] = goal;
            _copTold[cop] = PoliceTake == null;
            if (mind == CopMind.Chase)
            {
                // Whoever's nearest where they're headed is who they want.
                int who = Enumerable.Range(0, Robbers.Count).Where(IsStill).OrderBy(r => (States[Robbers[r].Id].Position - goal).LengthSquared()).DefaultIfEmpty(Acting).First();
                (CopsOnTo, _lastSeen) = (true, Time);
                if (IsStill(who))
                {
                    _copAfter[cop] = who;
                    Robbers[who].CopsKnow = true;
                    (Robbers[who].LastKnown, Robbers[who].KnownAt) = (goal, Time);
                }
            }
            if ((state.Position - Cops[cop].Position).Length() > (mind == CopMind.Chase ? 2.5f : 1.2f)) Cops[cop] = state;
        }
    }
}
