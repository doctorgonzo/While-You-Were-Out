using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>What a dog's up to, for anyone looking at it.</summary>
    public enum DogMode { Asleep, Walking, Sitting, Sniffing, Barking, Running, Biting, Eating, Drugged }

    /// <summary>Somebody's dog: what it looks like, and what it answers to. Where it lives is the bed or the doghouse.</summary>
    public sealed class DogDef
    {
        public readonly string Coat, Name;
        public DogDef(string coat, string name) => (Coat, Name) = (coat, name);
    }

    public static class Dogs
    {
        public const string Bed = "dog_bed", House = "doghouse", Sign = "beware_sign", Group = "Dog";
        public const int LongestName = 14;

#pragma warning disable UAL0010, UAL0013 // these never change, so there's nothing to clean up
        /// <summary>The ones anybody can have. Shepherds are the police's.</summary>
        public static readonly (string id, string name)[] Coats =
        {
            ("dog_lab_yellow", "Yellow lab"), ("dog_lab_black", "Black lab"), ("dog_lab_chocolate", "Chocolate lab"),
            ("dog_terrier_scruffy", "Scruffy terrier"), ("dog_terrier_white", "White terrier"), ("dog_terrier_black_tan", "Black and tan terrier"),
        };

        static readonly string[] Names = { "Biscuit", "Duke", "Peanut", "Max", "Lady", "Buster", "Pepper", "Waffles", "Rocky", "Ginger", "Gizmo", "Meatball" };
#pragma warning restore UAL0010, UAL0013

        public static readonly DogDef Plain = new DogDef(Coats[0].id, Names[0]);

        /// <summary>Buying one of these is buying the dog.</summary>
        public static bool IsHome(string id) => id == Bed || id == House;

        /// <summary>Puts a doghouse in the yard, with a dog, wherever there's room for it to get about. False if there isn't.</summary>
        public static bool MoveIn(HouseLayout house)
        {
            if (house.DogHome != null) return true;
            const float side = 0.7f, step = 1.5f, clear = 1.1f;
            for (float z = HouseLayout.LotSize - 1; z > 1; z -= step)
                foreach (float x in new[] { side, HouseLayout.LotSize - side })
                {
                    var at = new Vector3(x, 0, z);
                    bool free = !house.Furniture.Any(f => f.Position.Y < 2 && new Vector2(f.Position.X - x, f.Position.Z - z).Length() < clear + Math.Max(f.Box.X, f.Box.Z) / 2);
                    for (float dx = -clear; dx <= clear && free; dx += clear)
                        for (float dz = -clear; dz <= clear && free; dz += clear) free = !house.IsInside(at + new Vector3(dx, 0.5f, dz)) && !house.Pits.Contains(new Tile((int)MathF.Floor(x + dx), (int)MathF.Floor(z + dz)));
                    if (!free) continue;
                    var home = new FurnitureDef { Id = House, Position = at, Yaw = x < HouseLayout.LotSize / 2f ? 90 : 270 };
                    house.Furniture.Add(home);
                    if (BreakIn.RoundOf(house).Legs.Count > 3)
                    {
                        house.Dog = new DogDef(Coats[(int)(x + z) % Coats.Length].id, NameFor((int)(x * 7 + z * 13)));
                        return true;
                    }
                    house.Furniture.Remove(home);
                }
            return false;
        }

        public static bool IsCoat(string id) => Coats.Any(c => c.id == id);

        /// <summary>The model a coat goes on.</summary>
        public static string BodyOf(string coat) => coat.StartsWith("k9_") ? "k9_shepherd" : coat.StartsWith("dog_terrier") ? "dog_terrier" : "dog_lab";

        const float BarksFor = 2.2f;

        /// <summary>What it does while a phone's ringing in the house: barks at every ring, and waits for the next one.</summary>
        public static DogMode AtBell(float since) => since % Phones.RingEvery < BarksFor ? DogMode.Barking : DogMode.Sitting;

        /// <summary>What it's called until somebody thinks of something better.</summary>
        public static string NameFor(int luck) => Names[(luck % Names.Length + Names.Length) % Names.Length];

        /// <summary>Letters, numbers and not much else.</summary>
        public static string Clean(string name) => Keep(name) is var kept && kept == "" ? Plain.Name : kept;

        /// <summary>The same, and nothing at all if there's nothing left.</summary>
        public static string Keep(string name) =>
            new string((name ?? "").Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '\'' || c == '-' || c == '.').Take(LongestName).ToArray()).Trim();
    }

    /// <summary>
    /// A dog on its own property, for somebody out on the street with no job on. It's calm, and it can be petted. It puts up with being
    /// walked up to, but not with somebody running at it or making for the house. (0.8.12)
    /// </summary>
    public sealed class DogOutside
    {
        public const float Reach = 2.2f, Patience = 6;
        const float SitsFor = 3.5f, LikesYouFor = 1.5f, Sees = 9, SeesLow = 4.5f, SeesAsleep = 0.6f, Forgets = 3, Hurries = 2, Catches = 1.8f;

        public DogRound Round { get; private set; }
        public DogOutside(DogRound round) => Round = round;

        /// <summary>The same, but it was with somebody in the house, and it walks back to its day from there.</summary>
        public DogOutside(DogRound round, HouseLayout house, EntityState from) : this(round)
        {
            (State, IsHere, _started) = (from, true, true);
            HeadBack(house);
        }

        DogLegs _wayBack; // null once it's back
        Solids _solid;
        float _rethinks;

        void HeadBack(HouseLayout house)
        {
            var job = new BreakIn(house);
            (_wayBack, _solid) = (new DogLegs(job, new DogMap(job, job.Solid, false)), job.Solid);
        }

        EntityState _told;
        bool _isTold, _hidden;

        /// <summary>Somebody else's game has it, and it's here. Hidden is somewhere that can't be seen from outside.</summary>
        public void Follow(EntityState there, bool hidden) => (_told, _hidden, _isTold) = (there, hidden, true);

        /// <summary>Nobody else has it any more, so it goes back to its day from wherever it was.</summary>
        public void LetGo(HouseLayout house)
        {
            if (!_isTold) return;
            _isTold = false;
            if (IsHere) HeadBack(house);
        }

        /// <summary>It isn't where the clock would have it, because of somebody here, so everybody else has to be told.</summary>
        public bool IsOff => IsHere && !_isTold && (Petted || Barks || _late || _wayBack != null);

        /// <summary>A dog never leaves its own lot.</summary>
        public static bool CouldBe(Vector3 at) => DogMap.IsOnProperty(at) && at.Y > -1 && at.Y < HouseLayout.MaxStories * HouseLayout.StoryHeight;

        /// <summary>Where it is, the way BreakIn.TryReadDog reads it.</summary>
        public string Text => "0 0 0 0 " + StateText.Write(State);

        /// <summary>One step of the way back to where it'd be by now. True while it's still on its way.</summary>
        bool GoesBack(EntityState now, float dt)
        {
            var left = now.Position - State.Position;
            float far = left.Length(), step = Catches * dt;
            if (far < 0.6f && !_solid.StopsWalking(State.Position, now.Position, -1))
            {
                if (far <= step)
                {
                    _wayBack = null;
                    return false;
                }
                State.Position += left / far * step;
                DogLegs.Face(ref State, HouseLayout.YawOf(left), dt);
                State.State = (int)DogMode.Walking;
                return true;
            }
            if ((_rethinks -= dt) <= 0)
            {
                _wayBack.Forget();
                _rethinks = 0.35f;
            }
            // Somebody may have shut a door between them. It waits there until nobody's looking.
            State.State = (int)(_wayBack.Go(ref State, now.Position, Catches, dt) && !_wayBack.Reaches ? DogMode.Sitting : DogMode.Walking);
            return true;
        }

        /// <summary>
        /// The same dog, when its house has been put up again. If it had stopped for somebody, it's still that far behind, or it'd be
        /// somewhere else all of a sudden. If the house has changed so much that it goes some other way now, it starts over. (Issue 92)
        /// </summary>
        public DogOutside On(DogRound round)
        {
            if (_wayBack != null || _isTold)
            {
                Round = round; // it isn't on it yet
                return this;
            }
            var (was, now) = (Round.At(_clock), round.At(_clock));
            if (!_started || was.hidden || now.hidden || (was.state.Position - now.state.Position).Length() > 0.3f) return new DogOutside(round);
            Round = round;
            return this;
        }

        /// <summary>Where it is and what it's up to.</summary>
        public EntityState State;

        /// <summary>It's somewhere it can be seen from out here.</summary>
        public bool IsHere { get; private set; }

        public bool Petted => _petting > 0;

        /// <summary>It's noticed somebody who shouldn't be there, and it isn't having it.</summary>
        public bool Barks { get; private set; }

        /// <summary>How long it's still fine with somebody walking up to it.</summary>
        public float PatienceLeft { get; private set; } = Patience;

        public bool IsAsleep => (DogMode)State.State == DogMode.Asleep;

        Vector3 _them;
        float _clock, _petting, _likesYou, _sure, _gone, _stood;
        bool _started, _seen, _late; // it stopped for somebody, and it's still catching up with its day

        /// <summary>The next moment of its day. Time is what second of the day it is, and here is false when nobody can see it anyway.</summary>
        public EntityState Run(float time, bool here, float dt)
        {
            (_petting, _likesYou) = (Math.Max(0, _petting - dt), _petting > 0 ? LikesYouFor : Math.Max(0, _likesYou - dt));
            if (!_seen)
            {
                // Whoever it was is out of sight, or out on the road.
                (_sure, PatienceLeft) = (Math.Max(0, _sure - dt * 0.5f), Math.Min(Patience, PatienceLeft + dt * 0.5f));
                if (Barks && (_gone += dt) > Forgets) (Barks, _sure) = (false, 0);
            }
            _seen = false;
            if (!_started) _clock = time;
            bool stays = _started && (Petted || Barks) && !IsAsleep;
            if (_isTold && !stays)
            {
                bool was = IsHere && _started;
                (_clock, _late, _stood, _wayBack, _started) = (time, false, 0, null, true);
                IsHere = here && !_hidden;
                if (!IsHere)
                {
                    (Barks, _petting) = (false, 0);
                    return State;
                }
                var way = _told.Position - State.Position;
                float ease = !was || way.Length() > 2.5f ? 1 : 1 - MathF.Exp(-10 * dt);
                State.Position += way * ease;
                State.Yaw += (((_told.Yaw - State.Yaw) % 360 + 540) % 360 - 180) * ease;
                State.State = _told.State;
                return State;
            }
            if (stays) (_late, _stood) = (true, _stood + dt);
            else if (_late)
            {
                float behind = Round.Between(_clock, time), step = Hurries * dt;
                // Nearly all the way around is only the clock being put back a little, unless it's been standing there for that long. (Issue 92)
                if (behind <= step || behind > Round.Around - 5 && _stood < 5) (_clock, _late, _stood) = (time, false, 0);
                else _clock += step;
            }
            else _clock = time;
            var (now, hidden) = Round.At(_clock);
            IsHere = here && !hidden;
            if (!IsHere) (Barks, _petting, _wayBack) = (false, 0, null);
            if (stays && IsHere)
            {
                DogLegs.Face(ref State, HouseLayout.YawOf(_them - State.Position), dt);
                State.State = (int)(Petted ? DogMode.Sitting : DogMode.Barking);
            }
            else if (_wayBack != null && GoesBack(now, dt)) { }
            else if (_late && _started)
            {
                (State.Position, State.State) = (now.Position, now.State);
                DogLegs.Face(ref State, now.Yaw, dt);
            }
            else State = now;
            _started = true;
            return State;
        }

        /// <summary>Whether it lets somebody standing here pet it.</summary>
        public bool CanPet(Vector3 me) => IsHere && !Barks && (State.Position - me).Length() < Reach;

        public bool TryPet(Vector3 me)
        {
            if (!CanPet(me)) return false;
            (_them, _petting, _sure, PatienceLeft) = (me, SitsFor, 0, Patience);
            return true;
        }

        /// <summary>
        /// True once it's made up its mind about somebody on its property, as fast as it would in the middle of a job. Friendly is
        /// walking up to it, looking at it. Clear is whether there's nothing in the way, and is only asked when that's all that's left.
        /// </summary>
        public bool Notices(Vector3 me, bool low, bool friendly, Func<bool> clear, float dt)
        {
            var way = me - State.Position;
            float flat = new Vector2(way.X, way.Z).Length(), far = new Vector3(way.X, way.Y * 1.6f, way.Z).Length();
            bool sees = IsHere && DogMap.IsOnProperty(me) && far < (IsAsleep ? SeesAsleep : low ? SeesLow : Sees) &&
                (IsAsleep || Barks || flat < 0.9f || Vector3.Dot(new Vector3(way.X, 0, way.Z) / flat, HouseLayout.Facing(State.Yaw)) > 0.25f) && clear();
            _seen = sees;
            if (Barks)
            {
                if (sees) (_them, _gone) = (me, 0);
                return true;
            }
            if (Petted || _likesYou > 0) return false;
            if (sees && friendly && PatienceLeft > 0)
            {
                PatienceLeft -= dt;
                return false;
            }
            if (sees) _sure += dt * (flat < 3 ? 3 : 1.3f);
            return _sure > 0.5f;
        }

        /// <summary>It's noticed them, and there's no job to start over it, so it stands there and says so until they've gone.</summary>
        public void Bark(Vector3 at) => (Barks, _them, _gone, _petting) = (true, at, 0, 0);
    }

    /// <summary>
    /// Everywhere a dog could go right now. It keeps to its own property, it can't open doors or gates, and it knows where every plate,
    /// wire and pit is. A police dog has the street too, and whoever let it go gets the gate for it.
    /// </summary>
    sealed class DogMap
    {
        const float Room = 0.13f, Squeeze = 0.06f; // from furniture: where it stops, and on its way past
        const int Yard = HouseLayout.Yard, Lot = HouseLayout.LotSize;

        readonly BreakIn _job;
        readonly Solids _solids;
        readonly bool _police;
        readonly HashSet<Tile> _floors, _columns, _traps, _holes;
        readonly HashSet<(int, int, bool)> _gates;
        readonly Dictionary<Tile, (Stairs stairs, int step)> _steps = new Dictionary<Tile, (Stairs, int)>();
        readonly Dictionary<Tile, Tile> _landings = new Dictionary<Tile, Tile>(); // the top of each flight, by where you step off it
        readonly List<FurnitureDef> _furniture;
        readonly List<(Vector2 at, float half)> _posts; // only the police mind these: a dog that lives there keeps to the round people have learned
        readonly Dictionary<Tile, Vector3?> _known = new Dictionary<Tile, Vector3?>();
        readonly Dictionary<(Tile, Tile), bool> _gaps = new Dictionary<(Tile, Tile), bool>();

        /// <summary>Where it's been shut in, if it has.</summary>
        public Func<Vector3, bool> Only;

        /// <summary>For people, who open the doors they come to.</summary>
        public bool ThroughDoors;

        /// <summary>For the police: whether a spot off the property is out on the road, where they can follow. (Issue 34, step 4)</summary>
        public Func<Vector3, bool> OnRoad;

        public DogMap(BreakIn job, Solids solids, bool police)
        {
            (_job, _solids, _police) = (job, solids, police);
            var house = job.House;
            _floors = new HashSet<Tile>(house.Floors);
            _columns = new HashSet<Tile>(house.Rooms.Select(t => new Tile(t.X, t.Z)));
            _traps = new HashSet<Tile>(house.Plates.Concat(house.ElectricFloors).Concat(house.Trapdoors).Concat(house.Pits).Concat(house.Tripwires.Select(t => t.Tile)).Concat(house.Snares));
            _holes = new HashSet<Tile>(house.Trapdoors.Concat(house.Pits));
            _gates = new HashSet<(int, int, bool)>(house.Fences.Where(f => f.IsGate).Select(f => (f.Line.X, f.Line.Z, f.Line.AlongX)));
            foreach (var s in house.Stairs)
            {
                int i = 0;
                foreach (var t in s.Tiles) _steps[t] = (s, i++);
                _landings[s.Exit] = s.Tiles.Last();
            }
            _furniture = house.Furniture.Where(f => Catalog.Find(f.Id) is { Flat: false, OnWall: false, OnWindow: false } && f.Id != Dogs.Bed).ToList();
            _posts = police ? FrontYard.Posts(house).ToList() : new List<(Vector2, float)>();
        }

        public static bool IsOnProperty(Vector3 p) => p.X > -Yard && p.Z > -Yard && p.X < Lot + Yard && p.Z < Lot + Yard;

        public bool CanStand(Tile t)
        {
            return SpotOn(t) != null && (Only == null || Only(t.Center));
        }

        Vector3? SpotOn(Tile t)
        {
            if (!_known.TryGetValue(t, out var spot)) _known[t] = spot = FindSpot(t);
            return spot;
        }

        /// <summary>Somewhere on a tile that's clear of the furniture, as near the middle as there is.</summary>
        Vector3? FindSpot(Tile t)
        {
            if (!IsFloor(t)) return null;
            var at = t.Center;
            if (_steps.ContainsKey(t) || !IsTaken(at, Room)) return at;
            Vector3? best = null;
            float nearest = 1;
            for (int x = -3; x <= 3; x++)
                for (int z = -3; z <= 3; z++)
                {
                    var off = new Vector3(x, 0, z) * 0.1f;
                    if (off.Length() < nearest && !IsTaken(at + off, Room)) (best, nearest) = (at + off, off.Length());
                }
            return best;
        }

        /// <summary>True if there's furniture in the way of something this big, or a mailbox.</summary>
        bool IsTaken(Vector3 at, float room)
        {
            int story = HouseLayout.StoryOf(at.Y);
            // They're no thicker than somebody's arm, so it's a shoulder that has to get past.
            if (story == 0)
                foreach (var (post, half) in _posts)
                    if (Math.Abs(at.X - post.X) < half + Shoulder + room && Math.Abs(at.Z - post.Y) < half + Shoulder + room) return true;
            foreach (var f in _furniture)
            {
                if (HouseLayout.StoryOf(f.Position.Y) != story) continue;
                var half = HouseRules.Footprint(f.Box, f.Yaw);
                if (Math.Abs(at.X - f.Position.X) < half.X + room && Math.Abs(at.Z - f.Position.Z) < half.Z + room) return true;
            }
            return false;
        }

        bool SqueezesBy(Vector3 a, Vector3 b)
        {
            int steps = (int)MathF.Ceiling((b - a).Length() / 0.12f);
            for (int i = 1; i < steps; i++)
                if (IsTaken(Vector3.Lerp(a, b, i / (float)steps), Squeeze)) return false;
            return true;
        }

        bool HasGap(Tile a, Tile b)
        {
            if (!_gaps.TryGetValue((a, b), out bool gap)) _gaps[(a, b)] = gap = _steps.ContainsKey(a) || _steps.ContainsKey(b) || SqueezesBy(PointOf(a), PointOf(b));
            return gap;
        }

        bool IsFloor(Tile t)
        {
            // Traps only go off for the burglar, so people walk right over them. Nobody walks into a hole, though.
            if (ThroughDoors ? _holes.Contains(t) : _traps.Contains(t)) return false;
            if (_steps.ContainsKey(t)) return true;
            if (!_floors.Contains(t))
            {
                if (t.Y != 0 || _columns.Contains(t)) return false;
                bool street = _police && t.Z >= -15 && t.Z < -Yard && t.X >= -40 && t.X < Lot + 40 && (OnRoad == null || OnRoad(t.Center));
                if (!street && !IsOnProperty(t.Center)) return false;
            }
            return true;
        }

        /// <summary>True if it could stand on this very spot.</summary>
        public bool IsFree(Vector3 at) => CanStand(Tile.At(at)) && !IsTaken(at, Squeeze);


        /// <summary>Where its feet go on a tile.</summary>
        public Vector3 PointOf(Tile t)
        {
            var at = SpotOn(t) ?? t.Center;
            if (_steps.TryGetValue(t, out var on)) at.Y += HouseLayout.StoryHeight * (on.step + 0.5f) / Stairs.Length;
            else if (!_floors.Contains(t)) at.Y = -0.03f;
            return at;
        }

        /// <summary>The tile somebody's on, or the nearest one to it that a dog could be on.</summary>
        public Tile NodeAt(Vector3 p)
        {
            int x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Z);
            for (int y = 0; y < HouseLayout.MaxStories; y++)
                if (_steps.ContainsKey(new Tile(x, z, y)) && p.Y > y * HouseLayout.StoryHeight - 0.3f && p.Y < (y + 1) * HouseLayout.StoryHeight + 0.1f) return new Tile(x, z, y);
            var here = Tile.At(p);
            if (CanStand(here)) return here;
            var (best, nearest) = (here, float.MaxValue);
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    var t = new Tile(x + dx, z + dz, here.Y);
                    if (!CanStand(t)) continue;
                    var off = t.Center - p;
                    float far = off.X * off.X + off.Z * off.Z + (_solids.StopsWalking(new Vector3(p.X, t.Center.Y, p.Z), t.Center, -1, ThroughDoors) ? 4 : 0);
                    // Somebody indoors is after somebody indoors, not the spot outside the window next to them.
                    if (ThroughDoors && _job.House.IsInside(t.Center) != _job.House.IsInside(p)) far += 9;
                    if (far < nearest) (best, nearest) = (t, far);
                }
            return best;
        }

        bool IsGate(Tile a, Tile b) => !_police && a.Y == 0 && _gates.Contains((Math.Max(a.X, b.X), Math.Max(a.Z, b.Z), a.X == b.X));

        /// <summary>
        /// Either side of the bottom step, where people get on when the stairs start right up against a wall. The burglar can, and
        /// without it nobody could follow them up.
        /// </summary>
        IEnumerable<Tile> BesideFoot(Stairs s)
        {
            if (!ThroughDoors || s.Spiral) yield break;
            var (x, z) = s.Up(0);
            yield return new Tile(s.Foot.X + z, s.Foot.Z + x, s.Foot.Y);
            yield return new Tile(s.Foot.X - z, s.Foot.Z - x, s.Foot.Y);
        }

        /// <summary>A cop on foot, and not a dog or somebody who lives there.</summary>
        public bool Jumps => _police && ThroughDoors;

        /// <summary>True for a cop who's halfway over a pit, and had better keep going.</summary>
        public bool IsMidJump(Vector3 at) => Jumps && _holes.Contains(Tile.At(at)) && !_steps.ContainsKey(Tile.At(at));

        IEnumerable<Tile> Next(Tile t)
        {
            if (_steps.TryGetValue(t, out var on))
            {
                var flight = on.stairs.Tiles.ToList();
                yield return on.step == 0 ? on.stairs.Entry : flight[on.step - 1];
                if (on.step == 0)
                    foreach (var side in BesideFoot(on.stairs)) yield return side;
                yield return on.step == Stairs.Length - 1 ? on.stairs.Exit : flight[on.step + 1];
                yield break;
            }
            // Off the top of a flight, back down onto its last step.
            if (_landings.TryGetValue(t, out var last)) yield return last;
            for (int i = 0; i < 4; i++)
            {
                int dx = i == 0 ? 1 : i == 1 ? -1 : 0, dz = i == 2 ? 1 : i == 3 ? -1 : 0;
                var n = new Tile(t.X + dx, t.Z + dz, t.Y);
                if (_steps.TryGetValue(n, out var foot))
                {
                    if (foot.step == 0 && (foot.stairs.Entry.Equals(t) || BesideFoot(foot.stairs).Contains(t))) yield return n;
                    continue;
                }
                // The open space over a flight is only a way down by its top step, which is above.
                if (t.Y > 0 && !_floors.Contains(n) && _steps.ContainsKey(new Tile(n.X, n.Z, t.Y - 1))) continue;
                // One tile of hole can be jumped, the same as the burglar can. Two in a row can't.
                var over = new Tile(n.X + dx, n.Z + dz, n.Y);
                if (Jumps && _holes.Contains(n) && !_steps.ContainsKey(over)) yield return over;
                yield return n;
            }
        }

        /// <summary>Everywhere it could get to, and how many steps it takes. Stops early once it's found what it's after.</summary>
        public Dictionary<Tile, (int steps, Tile from)> Reach(Tile start, Tile? until = null)
        {
            var found = new Dictionary<Tile, (int, Tile)> { [start] = (0, start) };
            var line = new Queue<Tile>();
            line.Enqueue(start);
            while (line.Count > 0)
            {
                var t = line.Dequeue();
                if (until is { } goal && t.Equals(goal)) break;
                foreach (var n in Next(t))
                {
                    if (found.ContainsKey(n) || !CanStand(n) || IsGate(t, n) || !HasGap(t, n) || _solids.StopsWalking(PointOf(t), PointOf(n), -1, ThroughDoors)) continue;
                    found[n] = (found[t].Item1 + 1, t);
                    line.Enqueue(n);
                }
            }
            return found;
        }

        /// <summary>The tiles on the way there, or on the way to as near as it can get.</summary>
        public List<Tile> Path(Tile from, Tile to, out bool reaches)
        {
            var found = Reach(from, to);
            reaches = found.ContainsKey(to);
            if (!reaches)
            {
                float best = float.MaxValue;
                var nearest = from;
                foreach (var t in found.Keys)
                {
                    var off = t.Center - to.Center;
                    float far = off.X * off.X + off.Z * off.Z + off.Y * off.Y * 4;
                    if (far < best) (nearest, best) = (t, far);
                }
                to = nearest;
            }
            var path = new List<Tile>();
            for (var t = to; !t.Equals(from); t = found[t].from) path.Add(t);
            path.Reverse();
            return path;
        }

        /// <summary>Nothing between somebody standing here and something over there, at chest height.</summary>
        public bool IsInReach(Vector3 feet, Vector3 thing) => !_solids.Hides(feet + Vector3.UnitY, new Vector3(thing.X, feet.Y + 1, thing.Z), true, true);

        /// <summary>True if it could run straight there.</summary>
        public bool IsClear(Vector3 a, Vector3 b)
        {
            if (Math.Abs(a.Y - b.Y) > 0.1f) return false;
            int steps = (int)MathF.Ceiling((b - a).Length() / 0.25f);
            var last = NodeAt(a);
            if (_steps.ContainsKey(last)) return false;
            for (int i = 1; i <= steps; i++)
            {
                var t = Tile.At(Vector3.Lerp(a, b, i / (float)steps));
                if (!CanStand(t) || _steps.ContainsKey(t) || IsGate(last, t)) return false;
                last = t;
            }
            return SqueezesBy(a, b) && !_solids.StopsWalking(a, b, -1, ThroughDoors) && HasShoulderRoom(a, b);
        }

        const float Shoulder = 0.25f;

        /// <summary>Whether a grown cop can cut across there without a shoulder going through a wall. If not, they go by the middle of the floor.</summary>
        bool HasShoulderRoom(Vector3 a, Vector3 b)
        {
            if (!Jumps) return true;
            var way = b - a;
            float far = way.Length();
            if (far < 0.3f) return true;
            var side = new Vector3(-way.Z, 0, way.X) / far * Shoulder;
            return !_solids.StopsWalking(a + side, b + side, -1, true) && !_solids.StopsWalking(a - side, b - side, -1, true);
        }
    }

    /// <summary>Gets a dog from one place to another.</summary>
    sealed class DogLegs
    {
        const float Turns = 480, ThinksEvery = 0.35f;

        readonly BreakIn _job;
        public readonly DogMap Map;
        readonly List<Vector3> _way = new List<Vector3>();
        int _next;
        float _thinksAt = -1;
        Vector3 _for;

        /// <summary>False if there's something in the way that it can't get around.</summary>
        public bool Reaches { get; private set; } = true;

        public DogLegs(BreakIn job, DogMap map) => (_job, Map) = (job, map);

        /// <summary>Somewhere new to go, so the way there has to be worked out again.</summary>
        public void Forget() => _thinksAt = -1;

        /// <summary>Goes toward a place. True once it's as near as it's going to get.</summary>
        public bool Go(ref EntityState dog, Vector3 target, float speed, float dt)
        {
            // A cop who gets to where somebody was a moment ago doesn't stand there. Until then they run on, which is how anybody gets away from one.
            bool moved = Map.Jumps && _next >= _way.Count && _job.Time >= _thinksAt - ThinksEvery + 0.1f && (target - _for).Length() > 0.5f;
            if ((moved || _job.Time >= _thinksAt || _thinksAt > _job.Time + 1) && !(_next < _way.Count && Map.IsMidJump(dog.Position)))
            {
                Think(dog.Position, target);
                _for = target;
                _thinksAt = _job.Time + ThinksEvery;
            }
            float left = speed * dt;
            while (left > 0 && _next < _way.Count)
            {
                var way = _way[_next] - dog.Position;
                float far = way.Length();
                if (far > 0.01f) Face(ref dog, HouseLayout.YawOf(way), dt);
                if (far <= left) dog.Position = _way[_next++];
                else dog.Position += way / far * left;
                left -= far;
            }
            return _next >= _way.Count;
        }

        /// <summary>Whether there's a shut door across the next bit of the way, and nothing else. Spot is about where.</summary>
        public bool MeetsDoor(Vector3 from, float reach, Func<Vector3, Vector3, bool, bool> stops, out Vector3 spot)
        {
            spot = from;
            for (int i = _next; i < _way.Count && reach > 0; i++)
            {
                var way = _way[i] - from;
                float far = way.Length();
                if (far < 0.001f) continue;
                var to = far <= reach ? _way[i] : from + way / far * reach;
                if (stops(from, to, false))
                {
                    spot = (from + to) / 2;
                    return !stops(from, to, true);
                }
                (from, reach) = (to, reach - far);
            }
            return false;
        }

        public static void Face(ref EntityState dog, float yaw, float dt)
        {
            float turn = ((yaw - dog.Yaw) % 360 + 540) % 360 - 180;
            dog.Yaw += Math.Clamp(turn, -Turns * dt, Turns * dt);
        }

        void Think(Vector3 from, Vector3 target)
        {
            _way.Clear();
            (_next, Reaches) = (0, true);
            var to = Map.NodeAt(target);
            var end = Map.PointOf(to);
            if (Map.IsFree(target) && Math.Abs(end.Y - target.Y) < 0.3f) end = new Vector3(target.X, end.Y, target.Z);
            if (Map.IsClear(from, end))
            {
                _way.Add(end);
                return;
            }
            var path = Map.Path(Map.NodeAt(from), to, out bool reaches).Select(Map.PointOf).ToList();
            Reaches = reaches;
            if (reaches) path.Add(end);
            for (int i = 0; i < path.Count; i++)
            {
                // Cut whatever corners there are to cut.
                int far = i;
                for (int j = Math.Min(i + 5, path.Count - 1); j > i && far == i; j--)
                    if (Map.IsClear(from, path[j])) far = j;
                i = far;
                _way.Add(from = path[i]);
            }
        }
    }

    /// <summary>
    /// What a dog does when there's nobody to bother it: a nap, a walk around with a stop here and there, and back to bed. It goes by the
    /// town clock, so it can be watched from the street and learned. A whole number of them fit into a day.
    /// </summary>
    public sealed class DogRound
    {
        public struct Leg
        {
            public Vector3 From, To;
            public float Start, Yaw;
            public DogMode Mode;
            public bool Hidden; // somewhere nobody outside can see
        }

        const float Walk = 1.1f, Nap = 40;
        const int MostStops = 5;

        public readonly List<Leg> Legs = new List<Leg>();
        public float Around;

        public (EntityState state, bool hidden) At(float time)
        {
            if (Legs.Count == 0) return (default, true);
            time = (time % Around + Around) % Around;
            int i = Legs.Count - 1;
            while (i > 0 && Legs[i].Start > time) i--;
            var leg = Legs[i];
            float length = (i + 1 < Legs.Count ? Legs[i + 1].Start : Around) - leg.Start;
            var at = Vector3.Lerp(leg.From, leg.To, length <= 0 ? 1 : Math.Clamp((time - leg.Start) / length, 0, 1));
            return (new EntityState { Position = at, Yaw = leg.Yaw, State = (int)leg.Mode }, leg.Hidden);
        }

        /// <summary>How long it takes to get around to somewhere from somewhere else, both in seconds of its day.</summary>
        public float Between(float from, float to) => Around <= 0 ? 0 : ((to - from) % Around + Around) % Around;

        internal static DogRound Of(HouseLayout house, DogMap map)
        {
            var round = new DogRound();
            if (house.DogHome is not { } home) return round;
            var bed = home.Position;
            if (home.Id == Dogs.House) bed += HouseLayout.Facing(home.Yaw) * (home.Box.Z / 2 + 0.45f);
            var start = map.NodeAt(bed);
            if (home.Id == Dogs.House || !map.IsFree(bed)) bed = map.PointOf(start);
            var reach = map.Reach(start);
            var luck = new Luck(start.GetHashCode() * 131 + reach.Count, 6);

            // As far from everywhere it's already been as it can get, so that between them they cover the place.
            var order = reach.Keys.Where(map.CanStand).OrderBy(t => t.GetHashCode()).ToList();
            var stops = new List<Tile> { start };
            while (stops.Count <= MostStops)
            {
                float Away(Tile t) => stops.Min(s => (t.Center - s.Center).LengthSquared());
                var next = order.Where(t => t.Center.Y == map.PointOf(t).Y || t.Y == 0).OrderByDescending(Away).FirstOrDefault();
                if (order.Count == 0 || Away(next) < 4) break;
                stops.Add(next);
            }
            var tour = new List<Tile>();
            var left = stops.Skip(1).ToList();
            for (var at = start; left.Count > 0;)
            {
                at = left.OrderBy(t => (t.Center - at.Center).LengthSquared()).First();
                left.Remove(at);
                tour.Add(at);
            }

            float time = 0;
            void Stay(Vector3 at, float yaw, DogMode mode, float seconds)
            {
                round.Legs.Add(new Leg { From = at, To = at, Start = time, Yaw = yaw, Mode = mode });
                time += seconds;
            }
            Stay(bed, home.Yaw, DogMode.Asleep, Nap);
            var (here, from) = (bed, start);
            void Go(Tile to, Vector3 end)
            {
                var points = map.Path(from, to, out _).Select(map.PointOf).ToList();
                points.Add(end);
                foreach (var p in points)
                {
                    float far = (p - here).Length();
                    if (far < 0.05f) continue;
                    round.Legs.Add(new Leg { From = here, To = p, Start = time, Yaw = HouseLayout.YawOf(p - here), Mode = DogMode.Walking });
                    time += far / Walk;
                    here = p;
                }
                from = to;
            }
            foreach (var stop in tour)
            {
                Go(stop, map.PointOf(stop));
                float yaw = round.Legs[round.Legs.Count - 1].Yaw;
                double what = luck.Next();
                Stay(here, yaw, what < 0.5 ? DogMode.Sniffing : what < 0.85 ? DogMode.Sitting : DogMode.Asleep, what < 0.85 ? luck.Next(5, 9) : 18);
            }
            Go(start, bed);

            // The nap takes up the slack.
            float spare = TownClock.DaySeconds / (float)Math.Max(1, (int)(TownClock.DaySeconds / time)) - time;
            for (int i = 1; i < round.Legs.Count; i++)
            {
                var leg = round.Legs[i];
                leg.Start += spare;
                round.Legs[i] = leg;
            }
            round.Around = time + spare;
            return round;
        }

        /// <summary>The parts of it that can be seen from outside.</summary>
        public DogRound Seen(Func<Vector3, bool> sees)
        {
            var seen = new DogRound { Around = Around };
            foreach (var leg in Legs)
            {
                if (sees(leg.From) || sees(leg.To)) seen.Legs.Add(leg);
                else if (seen.Legs.Count == 0 || !seen.Legs[seen.Legs.Count - 1].Hidden) seen.Legs.Add(new Leg { Start = leg.Start, Hidden = true });
            }
            return seen;
        }
    }
}
