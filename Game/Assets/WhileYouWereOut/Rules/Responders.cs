using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>What a responding officer's doing, for showing them.</summary>
    public enum CopMode { InCar, Standing, Walking, Running, Looking, Radio, Forcing, Cuffing }

    /// <summary>
    /// The two officers who come when the police are called. They get out of the car, and one goes in the front while the other
    /// covers the back, or walks around the house if there's no back way out. They search room by room, and whoever sees the
    /// burglar runs at them and radios the other. A hand on them is the cuffs. Somebody who stays hidden long enough is given up on.
    /// Like the dogs, both the server and the burglar's game run them, and only whoever's keeping the time says who got caught.
    /// </summary>
    public sealed partial class BreakIn
    {
        public const string Cuffed = "Cuffed";
        public const int Responders = 2;

        /// <summary>What they're thinking.</summary>
        public enum CopMind { Waiting, Cover, Circle, Search, Look, Check, Chase, Lost, Leave, Gone }

        const float GetsOut = 1.1f, CopWalks = 2.1f, CopHurries = 3.9f, CopRuns = Stride.FlatOut, CuffReach = 0.85f, CopLooksFor = 2.2f, LostFor = 5;
        const float OpensFor = 0.5f, ForcesFor = 2.5f, CoversFor = 20, GivesUpAfter = 35, CopSure = 0.35f;

        /// <summary>Further than this from a cop and you're out of their sight.</summary>
        public const float LosesSightAt = 28;

        /// <summary>Chasing somebody right now, as opposed to looking for them.</summary>
        public bool Chasing => PoliceHere && CopThinks.Any(m => m == CopMind.Chase);

        /// <summary>They lost you and took another call instead.</summary>
        public bool CalledAway { get; private set; }
        const float SeenInFlashlight = 10, SeenHidden = 2, Spotlit = 14, CopsFeel = 1.3f;

        /// <summary>Where the officers are and what they look like they're doing. State is a CopMode.</summary>
        public readonly EntityState[] Cops = new EntityState[Responders];

        public readonly CopMind[] CopThinks = new CopMind[Responders];

        /// <summary>Where each of them is going.</summary>
        public readonly Vector3[] CopGoal = new Vector3[Responders];

        /// <summary>They've pulled up. They stay until they've caught somebody or given up.</summary>
        public bool PoliceHere => _copsAt >= 0;

        /// <summary>They searched, found nobody, and left.</summary>
        public bool PoliceGaveUp { get; private set; }

        /// <summary>One of them has seen the burglar since they got here.</summary>
        public bool CopsOnTo { get; private set; }

        float _copsAt = -1, _lastSeen, _knownAt;
        Vector3 _lastKnown;
        readonly float[] _copMindAt = new float[Responders], _copSure = new float[Responders], _copBusyUntil = new float[Responders], _copLooksAt = new float[Responders];
        readonly float[] _copDetour = new float[Responders];
        readonly Stride[] _copStride = new Stride[Responders];
        readonly Vector2[] _copWay = new Vector2[Responders];
        readonly int[] _copDoor = { -1, -1 }, _copRoom = { -1, -1 }, _copLap = new int[Responders];
        readonly bool[] _copSees = new bool[Responders], _copHears = new bool[Responders];
        DogLegs[] _copLegs;
        List<List<Tile>> _rooms;
        readonly HashSet<int> _searched = new HashSet<int>();
        List<Vector3> _around;
        Vector3 _car;
        int _back = -1;

        /// <summary>Where the car pulls up, as the house has it: behind the van.</summary>
        Vector3 CarSpot => House.Van + new Vector3(6.5f, 0, 0);

        void Arrive()
        {
            _copsAt = _lastSeen = Time;
            _car = CarSpot;
            var map = new DogMap(this, Solid, true) { ThroughDoors = true, OnRoad = OnTheRoad };
            _copLegs = new[] { new DogLegs(this, map), new DogLegs(this, map) };
            for (int i = 0; i < Responders; i++)
            {
                Cops[i] = new EntityState { Position = _car + new Vector3(i == 0 ? -0.6f : 0.6f, -0.03f, 1.3f), Yaw = 0, State = (int)CopMode.InCar };
                CopThink(i, CopMind.Waiting);
            }
            _rooms = RoomsInside();
            // A way out the back, if there is one.
            var front = House.Edges.FirstOrDefault(e => e.Kind == EdgeKind.FrontDoor);
            for (int i = 0; i < Doors.Count; i++)
                if (Doors[i].Kind != EdgeKind.FrontDoor && !Doors[i].Equals(front) && House.IsInside(Doors[i].Front.Center) != House.IsInside(Doors[i].Back.Center)) _back = i;
            _around = AroundTheHouse();
            Write("The police got here");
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
            if (ground.Count == 0) return new List<Vector3> { _car };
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
            if (_searched.Count >= _rooms.Count) _searched.Clear();
            var at = Cops[cop].Position;
            int other = _copRoom[1 - cop], best = -1;
            float nearest = float.MaxValue;
            for (int i = 0; i < _rooms.Count; i++)
            {
                if (_searched.Contains(i) || i == other && _rooms.Count > 1) continue;
                var middle = _rooms[i][_rooms[i].Count / 2].Center;
                float far = Flat(middle - at).Length() + Math.Abs(middle.Y - at.Y) * 4;
                if (far < nearest) (best, nearest) = (i, far);
            }
            return best;
        }

        /// <summary>What one of them can see and hear of the burglar. It's only worked out a few times a second.</summary>
        void CopSenses(int cop, float speed, float dt)
        {
            if (Time < _copLooksAt[cop] && _copLooksAt[cop] < Time + 1) return;
            _copLooksAt[cop] = Time + 0.1f;
            var me = States[Me.Id].Position;
            var them = Cops[cop];
            var eye = them.Position + Vector3.UnitY * EyeHeight;
            bool low = (MyFlags & RobberFlags.Crouched) != 0;
            var way = Flat(me - them.Position);
            float far = (me - them.Position).Length();
            _copHears[cop] = far < Loudness(speed, MyFlags) * 0.7f * (IsSwingingCrowbar ? 2 : 1);
            _copSees[cop] = false;
            // Out on the sidewalk with nothing in their hands, they're just somebody walking by.
            if (!House.IsInside(me) && !IsCrime && !CopsOnTo) return;
            float reach = (MyFlags & RobberFlags.Light) != 0 ? Spotlit : IsHidden ? SeenHidden : SeenInFlashlight;
            if (far > reach) return;
            float ahead = way.Length() < 0.3f ? 1 : Vector3.Dot(way / way.Length(), HouseLayout.Facing(them.Yaw));
            if (far > CopsFeel && ahead < (CopThinks[cop] == CopMind.Chase ? -0.2f : 0.5f)) return;
            _copSees[cop] = !Solid.Hides(eye, me + Vector3.UnitY * (low ? 0.6f : 1.1f));
        }

        void RunCops(float speed, float dt)
        {
            if (Proving || PoliceGaveUp) return;
            if (!PoliceHere)
            {
                if (Time >= PoliceAt) Arrive();
                else return;
            }
            var me = States[Me.Id].Position;
            bool anySees = false;
            for (int i = 0; i < Responders; i++)
            {
                if (CopThinks[i] is CopMind.Waiting or CopMind.Leave or CopMind.Gone) continue;
                CopSenses(i, speed, dt);
                // Far enough off and they can't keep you in sight, however clear the view. (Step 4: GTA-lite)
                if (_copSees[i] && Flat(me - Cops[i].Position).Length() > LosesSightAt) _copSees[i] = false;
                _copSure[i] = _copSees[i] ? _copSure[i] + dt * (Flat(me - Cops[i].Position).Length() < 4 ? 4 : 1.5f) : Math.Max(0, _copSure[i] - dt);
                if (_copSees[i] && (_copSure[i] > CopSure || CopsOnTo)) anySees = true;
            }
            if (anySees)
            {
                (_lastKnown, _knownAt, _lastSeen) = (me, Time, Time);
                if (!CopsOnTo)
                {
                    CopsOnTo = true;
                    Write("The police saw them");
                }
                // They radio each other, so both of them come.
                for (int i = 0; i < Responders; i++)
                    if (CopThinks[i] is not (CopMind.Waiting or CopMind.Chase or CopMind.Leave or CopMind.Gone) && Time >= _copDetour[i]) CopThink(i, CopMind.Chase);
            }
            else if (CopsOnTo)
            {
                // Somebody who's still running can be heard.
                for (int i = 0; i < Responders; i++)
                    if (_copHears[i] && CopThinks[i] is CopMind.Chase or CopMind.Lost) (_lastKnown, _knownAt) = (me, Time);
            }

            for (int i = 0; i < Responders && !Over; i++) RunCop(i, dt);

            if (!Over && Time > _lastSeen + GivesUpAfter && CopThinks.All(m => m is not CopMind.Chase))
                for (int i = 0; i < Responders; i++)
                    if (CopThinks[i] is not (CopMind.Leave or CopMind.Gone))
                    {
                        if (i == 0)
                        {
                            // Something more important came over the radio.
                            Write(CopsOnTo ? "The police got another call" : "The police gave up");
                            CalledAway = CopsOnTo;
                        }
                        CopThink(i, CopMind.Leave);
                    }
            if (CopThinks.All(m => m == CopMind.Gone))
            {
                PoliceGaveUp = true;
                Write("The police left");
            }
        }

        void RunCop(int cop, float dt)
        {
            ref var them = ref Cops[cop];
            var me = States[Me.Id].Position;
            var legs = _copLegs[cop];
            _copStride[cop].Went(_copWay[cop], dt);
            void Show(ref EntityState it, CopMode mode) => it.State = (int)mode;

            // A door in the way gets opened, or forced if it's locked, before anybody goes on.
            if (Time < _copBusyUntil[cop])
            {
                _copWay[cop] = Vector2.Zero;
                Show(ref them, _copDoor[cop] >= 0 && IsLocked(_copDoor[cop]) ? CopMode.Forcing : CopMode.Standing);
                return;
            }
            if (_copDoor[cop] >= 0)
            {
                if (IsLocked(_copDoor[cop])) Write("The police forced a door");
                Set(EntityKind.Door, _copDoor[cop], DoorState.Open);
                _copDoor[cop] = -1;
                legs.Forget();
            }

            bool Go(ref EntityState it, Vector3 goal, float speed)
            {
                var was = it.Position;
                if (speed >= CopRuns) speed = _copStride[cop].Toward(_copWay[cop]);
                bool there = legs.Go(ref it, goal, speed, dt);
                _copWay[cop] = new Vector2(it.Position.X - was.X, it.Position.Z - was.Z);
                if (!Solid.StopsWalking(was, it.Position, -1)) return there;
                // Walked into a shut door. They stop at it and open it.
                var mid = (was + it.Position) / 2;
                int door = -1;
                float nearest = 1.2f;
                for (int d = 0; d < Doors.Count; d++)
                {
                    float off = Flat(Doors[d].Center - mid).Length();
                    if (!IsOpen(d) && off < nearest && Math.Abs(Doors[d].Center.Y - mid.Y) < 2) (door, nearest) = (d, off);
                }
                it.Position = was;
                if (door < 0) return there;
                _copDoor[cop] = door;
                _copBusyUntil[cop] = Time + (IsLocked(door) ? ForcesFor : OpensFor);
                if (IsLocked(door)) PatrolsHear(Clank);
                return false;
            }

            switch (CopThinks[cop])
            {
                case CopMind.Waiting:
                    Show(ref them, CopMode.InCar);
                    if (Time < _copsAt + GetsOut * (cop + 1)) break;
                    them.Position.Y = -0.03f;
                    if (cop == 0) CopThink(0, CopMind.Search);
                    else CopThink(1, _back >= 0 ? CopMind.Cover : CopMind.Circle);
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
                    if (_copRoom[cop] < 0) _copRoom[cop] = NextRoom(cop);
                    if (_copRoom[cop] < 0)
                    {
                        Show(ref them, CopMode.Standing);
                        break;
                    }
                    CopGoal[cop] = MiddleOf(_rooms[_copRoom[cop]], legs.Map);
                    bool hurry = Time < _copDetour[cop];
                    bool inRoom = Go(ref them, CopGoal[cop], hurry ? CopRuns : CopWalks);
                    Show(ref them, hurry ? CopMode.Running : CopMode.Walking);
                    if (hurry && _copSees[cop] && House.IsInside(them.Position) == House.IsInside(me)) _copDetour[cop] = 0;
                    if (inRoom) CopThink(cop, CopMind.Look);
                    break;

                case CopMind.Look:
                    // A slow sweep of the flashlight, one way and back.
                    them.Yaw += (CopThought(cop) < CopLooksFor / 2 ? 70 : -70) * dt;
                    Show(ref them, CopMode.Looking);
                    if (_copHears[cop] && !CopsOnTo)
                    {
                        CopGoal[cop] = me;
                        CopThink(cop, CopMind.Check);
                        break;
                    }
                    if (CopThought(cop) < CopLooksFor) break;
                    if (_copRoom[cop] >= 0) _searched.Add(_copRoom[cop]);
                    _copRoom[cop] = -1;
                    CopThink(cop, CopMind.Search);
                    break;

                case CopMind.Check:
                    // Something made a noise over there.
                    bool checkedIt = Go(ref them, CopGoal[cop], CopHurries);
                    Show(ref them, CopMode.Walking);
                    if (checkedIt) CopThink(cop, CopMind.Look);
                    break;

                case CopMind.Chase:
                    CopGoal[cop] = _lastKnown;
                    bool close = Flat(me - them.Position).Length() < CuffReach && Math.Abs(me.Y - them.Position.Y) < 1.1f
                        && !Solid.Hides(them.Position + Vector3.UnitY, me + Vector3.UnitY, true, true);
                    if (close)
                    {
                        DogLegs.Face(ref them, HouseLayout.YawOf(me - them.Position), dt);
                        Show(ref them, CopMode.Cuffing);
                        if (PoliceTake == null) break; // the server says so, if it was
                        (Outcome, CauseOfDeath) = (Outcome.Busted, Cuffed);
                        Write("The police cuffed them");
                        break;
                    }
                    bool atLast = Go(ref them, _lastKnown, CopRuns);
                    Show(ref them, CopMode.Running);
                    // As near as they can get, and still not near enough: through a window, say. They go another way.
                    if (atLast && Time > _knownAt + 1) CopThink(cop, CopMind.Lost);
                    else if (atLast && (!legs.Reaches || CopThought(cop) > 2 && Flat(me - them.Position).Length() > 2))
                    {
                        // Through a window, say. They go round to the room it's in, and don't stop to stare on the way.
                        _copDetour[cop] = Time + 8;
                        var tile = Tile.At(_lastKnown);
                        _copRoom[cop] = _rooms.FindIndex(r => r.Contains(tile));
                        CopThink(cop, CopMind.Search);
                    }
                    break;

                case CopMind.Lost:
                    // Where'd they go? A look around where they were last seen, and then back to searching.
                    them.Yaw += 120 * dt;
                    Show(ref them, CopMode.Radio);
                    if (CopThought(cop) > LostFor) CopThink(cop, CopMind.Search);
                    else if (CopThought(cop) > 1 && _copSees[cop] && Flat(me - them.Position).Length() < 2.5f) CopThink(cop, CopMind.Chase);
                    break;

                case CopMind.Leave:
                    bool atCar = Go(ref them, _car + new Vector3(cop == 0 ? -0.6f : 0.6f, 0, 1.3f), CopWalks);
                    Show(ref them, CopMode.Walking);
                    if (atCar) CopThink(cop, CopMind.Gone);
                    break;

                case CopMind.Gone:
                    Show(ref them, CopMode.InCar);
                    break;
            }
        }

        // What a server says about them

        /// <summary>The server's word on where one of them is and what they're thinking.</summary>
        public void HearCop(int cop, CopMind mind, EntityState state, Vector3 goal)
        {
            if (cop < 0 || cop >= Responders || Proving) return;
            if (!PoliceHere) Arrive();
            if (CopThinks[cop] != mind) CopThink(cop, mind);
            CopGoal[cop] = goal;
            if (mind == CopMind.Chase)
            {
                CopsOnTo = true;
                (_lastKnown, _knownAt, _lastSeen) = (goal, Time, Time);
            }
            if ((state.Position - Cops[cop].Position).Length() > (mind == CopMind.Chase ? 2.5f : 1.2f)) Cops[cop] = state;
            if (mind == CopMind.Gone && CopThinks.All(m => m == CopMind.Gone)) PoliceGaveUp = true;
        }
    }
}
