using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>What somebody does when they find a burglar in their house.</summary>
    public enum Temper { Calls, Hides, Fights }

    /// <summary>
    /// Whoever lives in the houses that aren't a player's. When they're in, what kind of person they are, and where they are at any
    /// hour all come from the lot and the town clock, so anybody watching from the street sees the same thing a burglar will.
    /// </summary>
    public static class Residents
    {
        /// <summary>They're in bed between these, if they're in.</summary>
        public const float BedAt = 23, UpAt = 7;

        public static bool IsBedtime(float hour) => hour >= BedAt || hour < UpAt;

        /// <summary>
        /// Whether there's anybody in, on this day in town. About one in five are in the daytime, and a bit over half at night. When they go out and
        /// come back is in Lives.
        /// </summary>
        public static bool IsHome(int lot, int day, float hour) => Lives.IsHome(lot, Lives.Clock(day, hour));

        /// <summary>Most of them call. It's always the same person, so it can be learned.</summary>
        public static Temper TemperOf(int lot)
        {
            double roll = new Luck(lot + 1, 43).Next();
            return roll < 0.6 ? Temper.Calls : roll < 0.8 ? Temper.Hides : Temper.Fights;
        }
    }

    /// <summary>
    /// What somebody does around their own house while they're up: a while on the couch, a while at the stove, and around again. It goes
    /// by the town clock, like a shift in a shop.
    /// </summary>
    public sealed class AtHome
    {
        const float Walk = 1.3f;
        const int MostStops = 6;

        /// <summary>What people stand around at.</summary>
        static readonly HashSet<string> Draws = new HashSet<string>
        {
            "couch", "armchair", "tv_stand", "big_screen_tv", "stove", "fridge", "counter", "counter_sink", "dining_table", "desk", "bookshelf", "dresser", "stereo_system", "washing_machine",
        };

        readonly List<(Vector3 from, Vector3 to, float yaw, float start, float length)> _legs = new List<(Vector3, Vector3, float, float, float)>();

        /// <summary>Where they go, for somewhere to run to.</summary>
        public readonly List<Vector3> Stops = new List<Vector3>();

        /// <summary>Where they sleep, up on the bed, and which way they lie. Null in a house without one.</summary>
        public (Vector3 at, float yaw)? Bed { get; private set; }

        public float Around { get; private set; }

        /// <summary>Just inside the front door.</summary>
        public Vector3 Door { get; private set; }

        DogMap _map;
        (double which, List<Vector3> way, float far) _going;
        readonly List<(Vector3 phone, Tile by)> _phones = new List<(Vector3, Tile)>(); // and where they'd stand to use it

        /// <summary>A day at home in this house, or null if there's nowhere in it to stand.</summary>
        public static AtHome Of(HouseLayout house)
        {
            var job = new BreakIn(house);
            return Of(house, job.WaysAround());
        }

        internal static AtHome Of(HouseLayout house, DogMap map)
        {
            if (!house.TryGetFrontDoor(out var door, out var outward)) return null;
            var home = new AtHome { _map = map };
            var start = map.NodeAt(door.Center - outward * 0.6f);
            if (!map.CanStand(start)) return null;
            home.Door = map.PointOf(start);
            var reach = map.Reach(start);
            if (house.Furniture.Find(f => f.Id == "bed") is { } bed) home.Bed = (bed.Position + Vector3.UnitY * 0.5f, bed.Yaw); // their hips are in the middle, so they fit between the ends

            foreach (var phone in house.Loot.Where(l => Catalog.IsPhone(l.Id)))
            {
                var by = reach.Keys.Where(t => house.IsInside(t.Center) && Math.Abs(t.Center.Y - phone.Position.Y) < 2.2f)
                    .Select(t => (t, far: FlatTo(map.PointOf(t), phone.Position))).Where(s => s.far < BreakIn.OnThePhone && map.IsInReach(map.PointOf(s.t), phone.Position))
                    .OrderBy(s => s.far).ThenBy(s => s.t.X).ThenBy(s => s.t.Z).Select(s => (Tile?)s.t).FirstOrDefault();
                if (by is { } tile) home._phones.Add((phone.Position, tile));
            }

            // By each thing worth going to, on the side they'd use it from.
            var stops = new List<(Tile tile, float yaw)>();
            foreach (var thing in house.Furniture.Where(f => Draws.Contains(f.Id)))
            {
                var by = map.NodeAt(thing.Position + HouseLayout.Facing(thing.Yaw) * (thing.Box.Z / 2 + 0.4f));
                if (!reach.ContainsKey(by) || !house.IsInside(by.Center) || stops.Any(s => s.tile.Equals(by))) continue;
                stops.Add((by, HouseLayout.YawOf(thing.Position - map.PointOf(by))));
                if (stops.Count == MostStops) break;
            }
            if (stops.Count == 0) stops.Add((start, HouseLayout.YawOf(-outward)));

            var luck = new Luck(stops.Count * 7919 + reach.Count, 44);
            var (here, from) = (map.PointOf(stops[0].tile), stops[0].tile);
            for (int i = 0; i < stops.Count; i++)
            {
                float stay = luck.Next(14, 40);
                home._legs.Add((here, here, stops[i].yaw, home.Around, stay));
                home.Stops.Add(here);
                home.Around += stay;
                if (stops.Count == 1) break;
                var to = stops[(i + 1) % stops.Count].tile;
                foreach (var tile in map.Path(from, to, out _))
                {
                    var p = map.PointOf(tile);
                    float far = (p - here).Length();
                    if (far < 0.05f) continue;
                    home._legs.Add((here, p, HouseLayout.YawOf(p - here), home.Around, far / Walk));
                    home.Around += far / Walk;
                    here = p;
                }
                from = to;
            }
            return home;
        }

        /// <summary>Where they are when nothing's the matter. In bed, they're lying down.</summary>
        public EntityState At(float hour)
        {
            if (Residents.IsBedtime(hour) && Bed is { } bed) return new EntityState { Position = bed.at, Yaw = bed.yaw, State = (int)BreakIn.Sleeping };
            float time = BreakIn.ShiftTime(hour) % Around;
            var leg = _legs[0];
            foreach (var l in _legs)
                if (l.start <= time) leg = l;
            return new EntityState { Position = Vector3.Lerp(leg.from, leg.to, Math.Clamp((time - leg.start) / leg.length, 0, 1)), Yaw = leg.yaw };
        }

        /// <summary>Somewhere on the way from one spot to another, this many seconds after setting off. Which tells one time from the next. They're there in good time to go out.</summary>
        internal EntityState Between(double which, Vector3 from, Vector3 to, float into, float speed)
        {
            if (_going.way == null || _going.which != which)
            {
                var way = Way(from, to);
                way.Insert(0, from);
                float far = 0;
                for (int i = 1; i < way.Count; i++) far += (way[i] - way[i - 1]).Length();
                _going = (which, way, far);
            }
            float left = into * Math.Max(speed, _going.far / (Lives.GetsReady - 1)), yaw = 0;
            for (int i = 1; i < _going.way.Count; i++)
            {
                var (a, b) = (_going.way[i - 1], _going.way[i]);
                float leg = (b - a).Length();
                if (leg < 0.01f) continue;
                yaw = HouseLayout.YawOf(b - a);
                if (left < leg) return new EntityState { Position = Vector3.Lerp(a, b, left / leg), Yaw = yaw };
                left -= leg;
            }
            return new EntityState { Position = to, Yaw = yaw };
        }

        static float FlatTo(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();

        /// <summary>Where their feet go when they get up from that, which is right there unless they're in bed.</summary>
        internal Vector3 UpFrom(EntityState who) =>
            BreakIn.IsAsleep(who) ? _map.PointOf(_map.NodeAt(new Vector3(who.Position.X, Bed.Value.at.Y - 0.5f, who.Position.Z))) : who.Position;

        /// <summary>The way from one spot in the house to another, a corner at a time.</summary>
        internal List<Vector3> Way(Vector3 from, Vector3 to)
        {
            var way = _map.IsClear(from, to) ? new List<Vector3>() : _map.Path(_map.NodeAt(from), _map.NodeAt(to), out _).Select(_map.PointOf).ToList();
            way.Add(to);
            return way;
        }

        /// <summary>The way to the nearest phone, and which way they face while they're on it. Null if there isn't one they can get to.</summary>
        internal (List<Vector3> way, float yaw)? ToPhone(Vector3 from)
        {
            if (_phones.Count == 0) return null;
            var (phone, by) = _phones.OrderBy(p => (p.phone - from).Length()).First();
            var spot = _map.PointOf(by);
            return (Way(from, spot), HouseLayout.YawOf(phone - spot));
        }

        /// <summary>Seconds from when the phone starts to ring until they've picked it up, if it starts at this hour. Null if they can't get to one.</summary>
        public float? Answers(float hour)
        {
            var from = UpFrom(At(hour));
            if (ToPhone(from) is not { } to) return null;
            float far = 0;
            foreach (var p in to.way) (far, from) = (far + (p - from).Length(), p);
            return Phones.Notices + far / BreakIn.ResidentWalks;
        }
    }

    /// <summary>
    /// Somebody at home, seen from the street, who goes and answers the phone and then gets back to what they were doing. They get out
    /// of bed for it, with a headlamp on. (0.8.11)
    /// </summary>
    public sealed class ResidentOnCall
    {
        public readonly AtHome Home;
        List<Vector3> _way;
        int _next;
        Vector3 _at;
        float _yaw, _faces, _notice;
        bool _away, _toPhone;

        public ResidentOnCall(AtHome home) => Home = home;

        /// <summary>They've got it to their ear.</summary>
        public bool Talking { get; private set; }

        /// <summary>Where they are now. The phone's ringing in there or they're on it, for as long as it's wanted.</summary>
        public EntityState Run(float hour, bool ringing, bool onIt, float dt, EntityState? otherwise = null)
        {
            Talking = false;
            var usual = otherwise ?? Home.At(hour);
            bool wanted = ringing || onIt;
            if (!_away && !wanted) return usual;
            if (wanted && !_toPhone)
            {
                var from = _away ? _at : Home.UpFrom(usual);
                if (Home.ToPhone(from) is not { } to) return usual;
                if (!_away) (_at, _yaw, _notice) = (from, usual.Yaw, onIt ? 0 : Phones.Notices);
                if (!_away && onIt) _at = to.way[to.way.Count - 1]; // already on it when we got here
                (_away, _toPhone, _way, _next, _faces) = (true, true, to.way, 0, to.yaw);
            }
            if (wanted && (_notice -= dt) > 0) return BreakIn.IsAsleep(usual) && _next == 0 ? usual : Standing(hour);
            if (!wanted && _toPhone) (_toPhone, _way, _next) = (false, Home.Way(_at, Home.UpFrom(usual)), 0);
            float left = BreakIn.ResidentWalks * (wanted ? 1 : 1.2f) * dt;
            if (wanted && _at == _way[_way.Count - 1]) _next = _way.Count;
            while (left > 0 && _next < _way.Count)
            {
                var off = _way[_next] - _at;
                float far = off.Length();
                if (far > 0.01f) _yaw = HouseLayout.YawOf(off);
                if (far <= left) (_at, _next) = (_way[_next], _next + 1);
                else _at += off / far * left;
                left -= far;
            }
            if (_next < _way.Count) return Standing(hour);
            if (wanted)
            {
                (_yaw, Talking) = (_faces, onIt);
                return Standing(hour);
            }
            var goal = Home.UpFrom(usual);
            if ((goal - _at).Length() < 0.1f)
            {
                _away = false;
                return usual;
            }
            (_way, _next) = (Home.Way(_at, goal), 0); // they'd have moved on by now, so that's where they go
            return Standing(hour);
        }

        EntityState Standing(float hour) => new EntityState { Position = _at, Yaw = _yaw, State = (int)(Residents.IsBedtime(hour) ? RobberFlags.Light : 0) };
    }

    /// <summary>
    /// Somebody who isn't a player, at home. Only a server has one: to the burglar's game it's an owner like any other, and it hears about
    /// them the same way, no sooner than it could see or hear them.
    /// </summary>
    public sealed partial class BreakIn
    {
        /// <summary>Flat out, but not knocked down, who'd be curled up as well.</summary>
        internal const RobberFlags Sleeping = RobberFlags.Down;

        internal const float ResidentWalks = 1.4f, OnThePhone = 1.5f;
        const float ResidentRuns = 3.3f, ResidentDials = 3, TakesALook = 14, NextDoor = 12, WakesTo = 0.4f, Certain = 0.5f, OpensDoor = 0.4f, LongestLook = 14;

        public static bool IsAsleep(EntityState who) => ((RobberFlags)who.State & (RobberFlags.Down | RobberFlags.Crouched)) == RobberFlags.Down;

        /// <summary>Somebody who lives here is in, or was when it started.</summary>
        public bool HasResident { get; private set; }

        /// <summary>Out on the lot, where anybody going by can see them.</summary>
        public bool ResidentOut => HasResident && OtherIn && !House.IsInside(Other.Position);

        const float LongestWayHome = 60; // seconds, in case there's no way back in
        float _headsHome; // how long they've been at it

        /// <summary>Everybody's gone, and they followed somebody out. They go back in, and that's all they do about it: nobody's calling the police by then.</summary>
        void ResidentHeadsHome(float dt)
        {
            if (!ResidentOut) return;
            _headsHome += dt;
            ref var them = ref States[OtherId];
            if (IsOtherDown)
            {
                if (Time < _otherDownUntil) return;
                them.State &= ~(int)(RobberFlags.Down | RobberFlags.Crouched);
            }
            if (Time < _doorTill) return;
            if (_homeDoor >= 0)
            {
                Set(EntityKind.Door, _homeDoor, DoorState.Open);
                ResidentDid.Add(Id(EntityKind.Door, _homeDoor));
                _homeDoor = -1;
                _homeLegs.Forget();
            }
            Walk(ref them, _atHome.Stops[0], ResidentWalks, dt, 0.5f);
        }

        /// <summary>They know there's a burglar.</summary>
        public bool ResidentKnows { get; private set; }

        public bool ResidentAsleep => HasResident && OtherIn && IsAsleep(Other);

        /// <summary>What they did to the house that the burglars' games haven't heard about.</summary>
        internal readonly HashSet<int> ResidentDid = new HashSet<int>();

        /// <summary>They've just grabbed somebody, who dropped what they were carrying.</summary>
        internal bool ResidentGrabbed;

        AtHome _atHome;
        DogLegs _homeLegs;
        Temper _temper;
        float _looksTill, _sure, _residentDialed, _neighborAt = -1, _doorTill, _ringsTill = -1;
        int _homeDoor = -1, _after;
        bool _residentCalled, _pickedUp, _outside;
        Vector3 _heardAt;
        Vector3? _hidesAt;

        internal DogMap WaysAround() => new DogMap(this, Solid, false) { ThroughDoors = true };

        float HourNow => ((StartHour ?? 2) + Time * 24 / TownClock.DaySeconds) % 24;

        /// <summary>Somebody's in when the break-in starts, wherever they'd be at this hour. The alarm's off, since they'd only set it off themselves.</summary>
        public void MoveIn(Temper temper)
        {
            if (Proving || House.Business != null || AtHome.Of(House) is not { } home) return;
            (HasResident, _atHome, _temper, Disarmed) = (true, home, temper, Disarmed || House.HasAlarmPanel);
            _homeLegs = new DogLegs(this, WaysAround());
            States[OtherId] = home.At(HourNow);
            KeepLying();
        }

        /// <summary>
        /// The same, in the middle of a break-in. False if nobody can: it's a shop, or somebody's in there already. By the door, they let
        /// themselves in like they do every day, and if it's been left open or broken, they have a look around.
        /// </summary>
        public bool ComeHome(Temper temper, bool byDoor = false)
        {
            if (Over || HasResident || OtherIn) return false;
            MoveIn(temper);
            if (!HasResident || !byDoor) return HasResident;
            int door = Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor);
            _otherDownUntil = 0;
            States[OtherId] = new EntityState { Position = _atHome.Door, Yaw = HouseLayout.YawOf(_atHome.Stops[0] - _atHome.Door) };
            if (door < 0) return true;
            OpenUp();
            if (_letIn < 0) (_heardAt, _looksTill) = (_atHome.Stops[0], Time + TakesALook);
            else _shutsAt = Time + ShutsBehind;
            return true;
        }

        const float ShutsBehind = 1.2f, InTheDoorway = 1.2f;
        int _letIn = -1; // the door they opened to come in by, till they've shut it
        float _shutsAt = float.MaxValue;

        /// <summary>They've got to their front door, and open it. If it's been left open or broken, they find it that way.</summary>
        public void OpenUp()
        {
            int door = Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor);
            if (Over || _letIn >= 0 || door < 0 || IsOpen(door)) return;
            _letIn = door;
            Set(EntityKind.Door, door, DoorState.Open);
            ResidentDid.Add(Id(EntityKind.Door, door));
        }

        /// <summary>They shut it behind them, unless somebody's in the way, or they've got something bigger to worry about.</summary>
        void ShutBehind()
        {
            if (_letIn < 0 || Time < _shutsAt || ResidentKnows) return;
            var door = Doors[_letIn].Center;
            foreach (var robber in Robbers) if (!robber.Left && FlatOff(States[robber.Id].Position, door) < InTheDoorway) return;
            if (FlatOff(Other.Position, door) < 0.5f) return;
            if (StateOf(EntityKind.Door, _letIn) == DoorState.Open)
            {
                Set(EntityKind.Door, _letIn, DoorState.Shut);
                ResidentDid.Add(Id(EntityKind.Door, _letIn));
            }
            _letIn = -1;
        }

        static float FlatOff(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();

        void KeepLying()
        {
            if (IsAsleep(Other)) _otherDownUntil = Time + 1;
        }

        /// <summary>
        /// The phone's ringing, or somebody's on it. True once they've got to it and picked up, false while they're on their way, and
        /// null if nobody's coming. Asked again every so often for as long as it goes on.
        /// </summary>
        public bool? ResidentPhone()
        {
            if (!HasResident || !OtherIn || ResidentKnows || Over || LineCut || PhoneToUse(Other.Position) == null) return null;
            if (ResidentAsleep) Wake();
            _ringsTill = Time + 2;
            return _pickedUp;
        }

        /// <summary>They were on the phone already when somebody broke in.</summary>
        public void ResidentWasOnPhone()
        {
            if (!HasResident || !OtherIn) return;
            Wake();
            if (_atHome.ToPhone(Other.Position) is not { } to) return;
            States[OtherId] = new EntityState { Position = to.way[to.way.Count - 1], Yaw = to.yaw };
            (_pickedUp, _ringsTill) = (true, Time + 5);
        }

        /// <summary>They've got it to their ear, and don't know about anybody.</summary>
        public bool ResidentIsOnPhone => _seenOnPhone || HasResident && OtherIn && _pickedUp && Time < _ringsTill && !ResidentKnows && !IsOtherDown;
        bool _seenOnPhone;

        /// <summary>For the burglar's game, which only knows what it's told.</summary>
        public void HearResidentPhone(bool on) => _seenOnPhone = on;

        /// <summary>Walking only gets them as near as there's a way to, which could be the floor below it.</summary>
        static bool IsByPhone(EntityState them, Vector3 phone) => Flat(phone - them.Position).Length() < OnThePhone + 0.7f && Math.Abs(phone.Y - them.Position.Y) < 2.2f;

        Vector3? PhoneToUse(Vector3 from)
        {
            Vector3? best = null;
            for (int i = 0; i < House.Loot.Count; i++)
            {
                if (!Catalog.IsPhone(House.Loot[i].Id) || StateOf(EntityKind.Loot, i) != LootState.Loose) continue;
                var at = States[Id(EntityKind.Loot, i)].Position;
                if ((at - House.Loot[i].Position).Length() > 0.3f) continue; // it's been ripped off the wall
                if (best is not { } b || (at - from).Length() < (b - from).Length()) best = at;
            }
            return best;
        }

        void Wake()
        {
            ref var them = ref States[OtherId];
            if (!IsAsleep(them)) return;
            var map = _homeLegs.Map;
            them.Position = map.PointOf(map.NodeAt(new Vector3(them.Position.X, _atHome.Bed.Value.at.Y - 0.5f, them.Position.Z)));
            them.State = 0;
            _otherDownUntil = 0;
            _homeLegs.Forget();
        }

        /// <summary>Something that made a noise this many meters off.</summary>
        void ResidentHears(float loud, Vector3 at)
        {
            if (!HasResident || !OtherIn || ResidentKnows || IsOtherDown && !ResidentAsleep) return;
            var off = at - Other.Position;
            if (new Vector3(off.X, off.Y * 1.6f, off.Z).Length() > Heard(loud) * (ResidentAsleep ? WakesTo : 0.8f)) return;
            Wake();
            (_heardAt, _looksTill) = (at, Time + TakesALook);
        }

        /// <summary>They've found whoever's acting right now, and won't be told it was the cat.</summary>
        void ResidentCatchesOn(string how)
        {
            Wake();
            Spotted = true;
            _after = Acting;
            if (ResidentKnows) return;
            (ResidentKnows, _pickedUp) = (true, false);
            _homeLegs.Forget();
            Write(how);
        }

        void RunResident(float dt)
        {
            if (!HasResident) return;
            _headsHome = 0;
            if (_neighborAt >= 0 && Time >= _neighborAt && !_residentCalled)
            {
                _residentCalled = true;
                OtherCalled(1, "A neighbor called 911");
            }
            if (!OtherIn) return;
            KeepLying();
            UseTheirSenses(dt);
            if (IsOtherDown && !ResidentAsleep)
            {
                _residentDialed = 0; // they dropped the phone
                return;
            }
            if (Grabbed || ResidentAsleep) return;
            ShutBehind();

            if (Time < _doorTill) return;
            if (_homeDoor >= 0)
            {
                Set(EntityKind.Door, _homeDoor, DoorState.Open);
                ResidentDid.Add(Id(EntityKind.Door, _homeDoor));
                _homeDoor = -1;
                _homeLegs.Forget();
            }
            ref var them = ref States[OtherId];
            bool crouched = false;
            if (ResidentKnows) crouched = DealWithIt(ref them, dt);
            else if (Time < _ringsTill && PhoneToUse(Other.Position) is { } phone)
            {
                _pickedUp = Walk(ref them, phone, ResidentWalks, dt, OnThePhone) && IsByPhone(them, phone);
                if (_pickedUp) DogLegs.Face(ref them, HouseLayout.YawOf(phone - them.Position), dt);
            }
            else if (Time < _looksTill)
            {
                _pickedUp = false;
                if (Walk(ref them, _heardAt, ResidentWalks, dt, 1)) them.Yaw += 80 * MathF.Cos(Time * 1.3f) * dt; // a good look around
            }
            else
            {
                _pickedUp = false;
                var usual = _atHome.At(HourNow);
                bool bed = IsAsleep(usual);
                var goal = bed ? _homeLegs.Map.PointOf(_homeLegs.Map.NodeAt(usual.Position - Vector3.UnitY * 0.5f)) : usual.Position;
                if (!bed && (goal - them.Position).Length() < 0.2f || Walk(ref them, goal, ResidentWalks * 1.2f, dt, 0.1f))
                {
                    if (bed || (usual.Position - them.Position).Length() < 0.5f) them = usual;
                    KeepLying();
                    if (bed) return;
                }
            }
            if (!OtherIn) return; // out the front door
            // A flashlight, when there's nothing else to see by. Whoever's hiding leaves it off.
            var lit = !crouched && (!HasLight || Residents.IsBedtime(HourNow)) ? RobberFlags.Light : 0;
            them.State = (int)(lit | (crouched ? RobberFlags.Crouched : 0));
        }

        /// <summary>They know. True if they're keeping down.</summary>
        bool DealWithIt(ref EntityState them, float dt)
        {
            var burglar = _after < Robbers.Count ? Robbers[_after] : null;
            bool there = burglar is { Left: false, Outcome: Outcome.InProgress };
            // Nobody takes on more than one of them, or tries twice.
            if (_temper == Temper.Fights && there && Crowd == 1 && _shovedAt < 0)
            {
                Walk(ref them, States[burglar.Id].Position, ResidentRuns, dt, 0.9f);
                int was = Acting;
                Acting = _after;
                var before = (EntityState[])States.Clone();
                if (AreClose(GrabReach) && OtherGrabs())
                {
                    ResidentGrabbed = true;
                    for (int i = 0; i < House.Loot.Count; i++)
                        if (before[Id(EntityKind.Loot, i)].State != States[Id(EntityKind.Loot, i)].State) ResidentDid.Add(Id(EntityKind.Loot, i));
                    Write("The owner grabbed somebody");
                }
                Acting = was;
                return false;
            }
            if (_temper == Temper.Hides || _residentCalled)
            {
                if (_hidesAt == null)
                {
                    // As far from the burglar as there is to go.
                    var from = burglar != null ? States[burglar.Id].Position : them.Position;
                    _hidesAt = _atHome.Stops.OrderByDescending(s => (s - from).LengthSquared()).First();
                }
                return Walk(ref them, _hidesAt.Value, ResidentRuns, dt, 0.5f);
            }
            if (!_outside && !_foundItDead && PhoneToUse(Other.Position) is { } phone)
            {
                if (!Walk(ref them, phone, ResidentRuns, dt, OnThePhone))
                {
                    _residentDialed = 0;
                    return false;
                }
                if (!IsByPhone(them, phone))
                {
                    _outside = true; // there's no getting to it
                    return false;
                }
                if (burglar != null) DogLegs.Face(ref them, HouseLayout.YawOf(States[burglar.Id].Position - them.Position), dt);
                if ((_residentDialed += dt) < ResidentDials) return false;
                if (LineCut)
                {
                    _foundItDead = true; // so it's next door for them
                    Write("The owner's phone was dead");
                    return false;
                }
                _residentCalled = true;
                OtherCalled(1);
                return false;
            }
            // No phone, so out the front and over to the neighbors'.
            _outside = true;
            if (!House.TryGetFrontDoor(out var door, out var outward)) return false;
            if (!Walk(ref them, door.Center + outward * 1.4f, ResidentRuns, dt, 0.4f)) return false;
            Write("The owner ran next door");
            _neighborAt = Time + NextDoor;
            OtherLeaves();
            return false;
        }

        /// <summary>Goes toward a place, and opens whatever door's in the way. True once they're this close, or as close as they can get.</summary>
        bool Walk(ref EntityState them, Vector3 goal, float speed, float dt, float near)
        {
            var off = goal - them.Position;
            if (Flat(off).Length() < near && Math.Abs(off.Y) < 2.2f && !Solid.Hides(them.Position + Vector3.UnitY, new Vector3(goal.X, them.Position.Y + 1, goal.Z), true, true)) return true;
            var was = them.Position;
            bool there = _homeLegs.Go(ref them, goal, speed, dt);
            _otherLoud = Math.Max(_otherLoud - 25 * dt, Loudness((them.Position - was).Length() / Math.Max(dt, 0.001f), 0));
            if (!Solid.StopsWalking(was, them.Position, -1)) return there;
            var mid = (was + them.Position) / 2;
            float nearest = 1.2f;
            for (int d = 0; d < Doors.Count; d++)
            {
                float far = Flat(Doors[d].Center - mid).Length();
                if (!IsOpen(d) && far < nearest && Math.Abs(Doors[d].Center.Y - mid.Y) < 2) (_homeDoor, nearest) = (d, far);
            }
            them.Position = was;
            if (_homeDoor >= 0) _doorTill = Time + OpensDoor;
            return false;
        }

        /// <summary>What they can see and hear of everybody who's in there.</summary>
        void UseTheirSenses(float dt)
        {
            if (IsOtherDown && !ResidentAsleep) return;
            int was = Acting;
            bool sees = false;
            for (int i = 0; i < Robbers.Count; i++)
            {
                var them = Robbers[i];
                if (them.Left || them.Customer || them.Outcome != Outcome.InProgress) continue;
                Acting = i;
                var at = States[them.Id].Position;
                if (!ResidentKnows) ResidentHears(Math.Max(Loudness(them.Speed, MyFlags), IsSwingingCrowbar ? Clank : 0), at);
                if (ResidentAsleep || !House.IsInside(at)) continue;
                if (AreClose(BumpReach))
                {
                    ResidentCatchesOn("The owner walked into somebody");
                    SeesFace(-1);
                    continue;
                }
                var way = at - Other.Position;
                if (IsHidden || way.Length() > LongestLook || Vector3.Dot(Flat(way) / Math.Max(0.01f, Flat(way).Length()), HouseLayout.Facing(Other.Yaw)) < 0.45f || !HasClearView(Other, States[them.Id])) continue;
                sees = true;
                if (ResidentKnows) (Spotted, _after) = (true, _temper == Temper.Fights ? _after : i);
                else if ((_sure += dt) >= Certain) ResidentCatchesOn("The owner saw somebody");
                if (ResidentKnows) SeesFace(-1);
            }
            Acting = was;
            if (!sees) _sure = Math.Max(0, _sure - dt);
            if (!ResidentKnows && HasDog && IsDogHere && DogIs == DogMode.Barking && DogThinks != DogMind.Bell) ResidentHears(Uproar, States[DogId].Position);
        }
    }
}
