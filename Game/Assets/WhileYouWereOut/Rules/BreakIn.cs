using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    public enum EntityKind { Robber, Loot, Door, Window, Plate, ElectricFloor, Camera, SafeDoor, Wall }

    [Flags]
    public enum RobberFlags { None = 0, Crouched = 1, Airborne = 2, Light = 4, Swinging = 8, Dead = 16, Carrying = 32, Brick = 64, Saw = 128 }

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

    public enum Outcome { InProgress, Escaped, Died, Proved }

    /// <summary>
    /// One break-in, and the only place that decides what happens in it. It knows nothing about Unity,
    /// so the server runs the same thing to check what a burglar's game says happened. The game reports
    /// where the robber is and what they are trying to do; every Try method checks the attempt and returns false if it isn't allowed.
    /// </summary>
    public sealed class BreakIn
    {
        public const float Reach = 2.7f;
        public const float VanReach = 4f;

        /// <summary>Seconds it takes to crack a safe.</summary>
        public const float CrackTime = 6f;

        /// <summary>Seconds it takes to saw through a wall.</summary>
        public const float SawTime = 5f;

        /// <summary>How far a brick goes.</summary>
        public const float ThrowReach = 9.5f;

        public const float EyeHeight = 1.65f;

        /// <summary>How much of a live tile's rim is safe, so a landing that looks clear is clear.</summary>
        public const float ElectricRim = 0.15f;

        /// <summary>How long a floor stays live once nobody's on the plate. Then the plate pops back up, ready to go again.</summary>
        public float LiveSeconds = 15;

        public readonly HouseLayout House;
        public readonly EntityInfo[] Entities;
        public readonly EntityState[] States;
        public readonly List<LogLine> Log = new List<LogLine>();
        public readonly List<Edge> Doors, Windows, Walls;

        /// <summary>What's left on the burglar's belt, apart from the crowbar.</summary>
        public readonly Dictionary<string, int> Tools = new Dictionary<string, int>();

        public float Time { get; private set; }

        /// <summary>The hour in the neighborhood when it started, or null for 2:14 AM on a clock of its own.</summary>
        public float? StartHour;

        public string ClockAt(float time) => StartHour is float hour ? TownClock.Show(hour + time * 24 / TownClock.DaySeconds) : Clock(time);

        public Outcome Outcome { get; private set; }
        public string CauseOfDeath { get; private set; }
        public bool Over => Outcome != Outcome.InProgress;

        /// <summary>Index of the loot in hand, or -1.</summary>
        public int Held { get; private set; } = -1;

        /// <summary>The owner is testing their own house: no tools, nothing to steal, everything to reach.</summary>
        public readonly bool Proving;
        readonly HashSet<int> _checked = new HashSet<int>();
        public int Checked => _checked.Count;

        /// <summary>Called with a line of text for everything the robber manages to do, for telling a server.</summary>
        public Action<string> Did;

        /// <summary>Called after every move, with how long it took.</summary>
        public Action<float> Moved;

        readonly Dictionary<(EntityKind, int), int> _ids = new Dictionary<(EntityKind, int), int>();
        bool _noticedInside;
        readonly float[] _liveUntil; // for each plate

        public BreakIn(HouseLayout house, bool proving = false)
        {
            House = house;
            Proving = proving;
            _liveUntil = new float[house.Plates.Count];
            Doors = house.Edges.Where(e => e.Kind == EdgeKind.FrontDoor || e.Kind == EdgeKind.Door).ToList();
            Windows = house.Edges.Where(e => e.Kind == EdgeKind.Window).ToList();
            Walls = house.Edges.Where(e => e.Kind == EdgeKind.Wall).ToList();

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

            Entities = infos.ToArray();
            States = states.ToArray();
            for (int i = 0; i < house.Loot.Count; i++)
                if (house.Loot[i].Inside != null) Set(EntityKind.Loot, i, house.Loot[i].Id == Catalog.EmptySlot ? LootState.Nothing : LootState.InSafe);
        }

        public int Id(EntityKind kind, int index) => _ids[(kind, index)];
        public bool Has(EntityKind kind, int index) => _ids.ContainsKey((kind, index));
        public IEnumerable<(EntityKind kind, int index, int id)> Everything() => _ids.Select(e => (e.Key.Item1, e.Key.Item2, e.Value));
        public int StateOf(EntityKind kind, int index) => States[Id(kind, index)].State;

        public bool HasBothHandsFull => Held >= 0 && House.Loot[Held].Size == LootSize.Big;
        public bool CanJump => !HasBothHandsFull;
        public bool CanSwing => !HasBothHandsFull && !Proving;

        /// <summary>What's gone for good, or would be if the robber drove off now.</summary>
        public IEnumerable<LootDef> Stolen =>
            House.Loot.Where((_, i) => IsStolen(i));

        bool IsStolen(int loot)
        {
            int state = StateOf(EntityKind.Loot, loot);
            if (state == LootState.InSafe) return IsStolen(SafeOf(loot)); // wherever the safe went, it went too
            // Dying loses the lot. The van gets impounded, and what's in it goes back to the owner.
            return Outcome != Outcome.Died && (state == LootState.InVan || state == LootState.Held || state == LootState.Pocketed);
        }

        int SafeOf(int loot) => House.Loot.IndexOf(House.Loot[loot].Inside);

        public bool IsCracked(int safe) => StateOf(EntityKind.SafeDoor, safe) == 1;

        /// <summary>What's still in a safe. The burglar shouldn't be told until it's been cracked.</summary>
        public IEnumerable<int> Contents(int safe) =>
            Enumerable.Range(0, House.Loot.Count).Where(i => House.Loot[i].Inside == House.Loot[safe] && StateOf(EntityKind.Loot, i) == LootState.InSafe);

        /// <summary>Safes being taken away without anyone knowing what's in them.</summary>
        public IEnumerable<int> LockedSafes =>
            Enumerable.Range(0, House.Loot.Count).Where(i => House.Loot[i].IsSafe && IsStolen(i) && !IsCracked(i));

        public int StolenValue => Stolen.Sum(l => l.Value);
        public int LockedValue => LockedSafes.SelectMany(Contents).Sum(i => House.Loot[i].Value);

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
            Time += dt;

            if (HasBothHandsFull) flags |= RobberFlags.Carrying;
            States[0] = new EntityState { Position = position, Yaw = yaw, Pitch = pitch, State = (int)flags };
            if (Held >= 0) CarryHeld(yaw);

            bool grounded = (flags & RobberFlags.Airborne) == 0;
            bool On(Tile tile, float rim = 0) => Math.Abs(position.Y - tile.Center.Y) < 0.1f && tile.Contains(position, rim);

            if (!_noticedInside && grounded && House.IsInside(position))
            {
                _noticedInside = true;
                Write("Movement inside");
            }

            if (grounded)
            {
                for (int i = 0; i < House.Plates.Count; i++)
                    if (On(House.Plates[i]))
                    {
                        Press(i);
                        _liveUntil[i] = Time + LiveSeconds;
                    }
            }
            for (int i = 0; i < House.Plates.Count; i++)
                if (StateOf(EntityKind.Plate, i) == 1 && Time > _liveUntil[i]) Release(i);

            if (grounded)
            {
                for (int i = 0; i < House.ElectricFloors.Count; i++)
                    if (StateOf(EntityKind.ElectricFloor, i) == 1 && On(House.ElectricFloors[i], ElectricRim))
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

            if (Proving && _checked.Count == House.Loot.Count && grounded && position.Y < 0.5f && !House.IsInside(position))
                Outcome = Outcome.Proved;
        }

        public bool TryUseDoor(int door)
        {
            if (Over || !InReach(EntityKind.Door, door)) return false;
            bool open = StateOf(EntityKind.Door, door) == 0;
            Set(EntityKind.Door, door, open ? 1 : 0);
            Write((Doors[door].Kind == EdgeKind.FrontDoor ? "Front door " : "Door ") + (open ? "opened" : "closed"));
            Did?.Invoke($"door {door}");
            return true;
        }

        public bool TrySmashWindow(int window)
        {
            if (Over || !CanSwing || StateOf(EntityKind.Window, window) == 1 || !InReach(EntityKind.Window, window)) return false;
            Set(EntityKind.Window, window, 1);
            Write("Window broken");
            Did?.Invoke($"window {window}");
            return true;
        }

        bool UseUp(string tool)
        {
            if (Over || !CanSwing || Toolbelt.Count(Tools, tool) == 0) return false;
            Toolbelt.Add(Tools, tool, -1);
            return true;
        }

        /// <summary>
        /// Throws a brick at a window, a camera or a pressure plate. Anything else it could hit is the robber, which
        /// stands for nothing in particular. Either way the brick is gone.
        /// </summary>
        public bool TryThrow(EntityKind kind, int index)
        {
            if (Over || !Has(kind, index)) return false;
            bool hits = kind == EntityKind.Window || kind == EntityKind.Plate || kind == EntityKind.Camera && House.Cameras[index].Smashable;
            if (!hits && kind != EntityKind.Robber) return false;
            if (hits && !InReach(kind, index, ThrowReach) || !UseUp(Toolbelt.Brick)) return false;
            if (kind == EntityKind.Plate)
            {
                Press(index);
                _liveUntil[index] = Time + LiveSeconds;
            }
            else if (hits && StateOf(kind, index) == 0)
            {
                Set(kind, index, 1);
                Write(kind == EntityKind.Window ? "Window broken" : $"Lost signal: {House.Cameras[index].Name} camera");
            }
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
            bool hung = House.HasAlarmPanel && IsOn(House.AlarmPanel, 0.2f) || House.Cameras.Any(c => IsOn(c.Mount, 0.1f)) ||
                House.Furniture.Any(f => Catalog.Find(f.Id) is { OnWall: true } && IsOn(f.Position, f.Box.X));
            for (int i = 0; i < House.Loot.Count && !hung; i++)
                hung = House.Loot[i].OnWall && StateOf(EntityKind.Loot, i) == LootState.Loose && IsOn(States[Id(EntityKind.Loot, i)].Position, House.Loot[i].Box.X);
            return hung ? "Something's hanging there" : null;
        }

        public bool CanSaw(int wall) =>
            !Over && CanSwing && Toolbelt.Count(Tools, Toolbelt.Saw) > 0 && StateOf(EntityKind.Wall, wall) == 0 && InReach(EntityKind.Wall, wall) && WhyNotSaw(wall) == null;

        /// <summary>Opens up a wall, which takes the saw with it.</summary>
        public bool TrySaw(int wall)
        {
            if (!CanSaw(wall) || !UseUp(Toolbelt.Saw)) return false;
            Set(EntityKind.Wall, wall, 1);
            Write("Something came through a wall");
            Did?.Invoke($"saw {wall}");
            return true;
        }

        public bool CanClimb(int window) =>
            !Over && Held < 0 && StateOf(EntityKind.Window, window) == 1 && InReach(EntityKind.Window, window);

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
            Did?.Invoke($"camera {camera}");
            return true;
        }

        public bool HasChecked(int loot) => _checked.Contains(loot);

        /// <summary>The owner touches one of their own things, to show it can be reached.</summary>
        public bool TryCheck(int loot)
        {
            if (Over || !Proving || !InReach(EntityKind.Loot, loot)) return false;
            if (House.Loot[loot].IsSafe) _checked.UnionWith(Contents(loot));
            if (!_checked.Add(loot)) return false;
            Did?.Invoke($"check {loot}");
            return true;
        }

        public bool CanTake(int loot)
        {
            if (Over || Proving || !InReach(EntityKind.Loot, loot) || House.Loot[loot].Id == Catalog.UnknownSlot) return false;
            int state = StateOf(EntityKind.Loot, loot);
            if (state == LootState.InSafe ? !IsCracked(SafeOf(loot)) || StateOf(EntityKind.Loot, SafeOf(loot)) != LootState.Loose : state != LootState.Loose) return false;
            return House.Loot[loot].Size == LootSize.Small || Held < 0;
        }

        public bool TryTake(int loot)
        {
            if (!CanTake(loot)) return false;
            if (House.Loot[loot].Size == LootSize.Small)
            {
                Set(EntityKind.Loot, loot, LootState.Pocketed);
            }
            else
            {
                Held = loot;
                Set(EntityKind.Loot, loot, LootState.Held);
                CarryHeld(States[0].Yaw);
            }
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
            Did?.Invoke($"crack {loot}");
            return true;
        }

        /// <summary>Puts down or tosses what's in hand. The game works out where it lands.</summary>
        public bool TryDrop(Vector3 landing, float yaw)
        {
            if (Over || Held < 0 || Flat(landing - States[0].Position).Length() > 2.2f) return false;
            int id = Id(EntityKind.Loot, Held);
            States[id] = new EntityState { Position = landing, Yaw = yaw, State = LootState.Loose };
            MoveContents(Held);
            Held = -1;
            Did?.Invoke(FormattableString.Invariant($"drop {landing.X:0.###} {landing.Y:0.###} {landing.Z:0.###} {yaw:0.#}"));
            return true;
        }

        public bool NearVan => Flat(House.Van - States[0].Position).Length() < VanReach;

        public bool TryLoadVan()
        {
            if (Over || Held < 0 || !NearVan) return false;
            Set(EntityKind.Loot, Held, LootState.InVan);
            Held = -1;
            Did?.Invoke("load");
            return true;
        }

        public bool TryDriveOff()
        {
            if (Over || !NearVan) return false;
            Outcome = Outcome.Escaped;
            Did?.Invoke("drive");
            return true;
        }

        /// <summary>The robber is gone, and left everything behind.</summary>
        public void Abandon()
        {
            if (!Over) Die("Gave up", "Whoever it was has gone");
        }

        // What a server says happened, when that isn't what the game thought.

        public void Correct(EntityKind kind, int index, EntityState state)
        {
            if (Has(kind, index)) States[Id(kind, index)] = state;
        }

        public void CorrectRobber(EntityState state, int held)
        {
            States[0] = state;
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
            if (outcome == Outcome.Died) States[0].State |= (int)RobberFlags.Dead;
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
            if (StateOf(EntityKind.Plate, plate) == 1) return;
            Set(EntityKind.Plate, plate, 1);
            bool any = false;
            foreach (var wire in House.Wires)
            {
                int trap = House.ElectricFloors.IndexOf(wire.Trap);
                if (trap < 0 || !wire.Plate.Equals(House.Plates[plate])) continue;
                Set(EntityKind.ElectricFloor, trap, 1);
                any = true;
            }
            Write("Pressure plate stepped on" + (any ? ". Electric floor live" : ""));
        }

        void Release(int plate)
        {
            Set(EntityKind.Plate, plate, 0);
            foreach (var wire in House.Wires.Where(w => w.Plate.Equals(House.Plates[plate])))
            {
                // Another plate may still be holding it on.
                int trap = House.ElectricFloors.IndexOf(wire.Trap);
                if (trap >= 0 && !House.Wires.Any(w => w.Trap.Equals(wire.Trap) && House.Plates.IndexOf(w.Plate) is int p && p >= 0 && StateOf(EntityKind.Plate, p) == 1))
                    Set(EntityKind.ElectricFloor, trap, 0);
            }
        }

        void Die(string cause, string log)
        {
            Outcome = Outcome.Died;
            CauseOfDeath = cause;
            States[0].State |= (int)RobberFlags.Dead;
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
            States[id].Position = States[0].Position + offset;
            States[id].Yaw = yaw;
            MoveContents(Held);
        }

        /// <summary>Keeps a safe's door and what's in it with the safe.</summary>
        void MoveContents(int loot)
        {
            if (!House.Loot[loot].IsSafe) return;
            var safe = States[Id(EntityKind.Loot, loot)];
            States[Id(EntityKind.SafeDoor, loot)].Position = safe.Position + Vector3.UnitY * 0.25f;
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
            var eye = States[0].Position + Vector3.UnitY * EyeHeight;
            return (States[Id(kind, index)].Position - eye).Length() <= reach;
        }

        void Set(EntityKind kind, int index, int state) => States[Id(kind, index)].State = state;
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
