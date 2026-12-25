using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    public enum EdgeKind { Wall, Doorway, FrontDoor, Window, Door, LockedDoor, SlamDoor, SteelWall }

    /// <summary>
    /// One wall-sized piece on a grid line. AlongX pieces run from (X, Z) to (X + 1, Z);
    /// the others run from (X, Z) to (X, Z + 1). Y is the story, from 0.
    /// </summary>
    public readonly struct Edge
    {
        public readonly int X, Z, Y;
        public readonly bool AlongX;
        public readonly EdgeKind Kind;

        public Edge(int x, int z, bool alongX, EdgeKind kind, int y = 0)
        {
            X = x;
            Z = z;
            Y = y;
            AlongX = alongX;
            Kind = kind;
        }

        public Vector3 Center => AlongX
            ? new Vector3(X + 0.5f, Y * HouseLayout.StoryHeight, Z)
            : new Vector3(X, Y * HouseLayout.StoryHeight, Z + 0.5f);
        public Vector3 Normal => AlongX ? Vector3.UnitZ : Vector3.UnitX;

        /// <summary>The tiles on its two sides; Front is the one its normal points at.</summary>
        public Tile Front => new Tile(X, Z, Y);
        public Tile Back => AlongX ? new Tile(X, Z - 1, Y) : new Tile(X - 1, Z, Y);

        /// <summary>Steel looks the same as any other wall until somebody puts a saw to it.</summary>
        public bool IsWall => Kind == EdgeKind.Wall || Kind == EdgeKind.SteelWall;
        public bool IsDoor => Kind == EdgeKind.FrontDoor || Kind == EdgeKind.Door || Kind == EdgeKind.LockedDoor || Kind == EdgeKind.SlamDoor;

        public bool SamePlace(Edge other) => X == other.X && Z == other.Z && Y == other.Y && AlongX == other.AlongX;
    }

    public readonly struct Tile : IEquatable<Tile>
    {
        public readonly int X, Z, Y;

        public Tile(int x, int z, int y = 0)
        {
            X = x;
            Z = z;
            Y = y;
        }

        public Vector3 Center => new Vector3(X + 0.5f, Y * HouseLayout.StoryHeight, Z + 0.5f);
        public Tile Above => new Tile(X, Z, Y + 1);

        public static Tile At(Vector3 p) => new Tile((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z), HouseLayout.StoryOf(p.Y));

        /// <summary>True if a point is over this tile, ignoring a strip of the given width around its rim.</summary>
        public bool Contains(Vector3 p, float inset = 0) =>
            p.X >= X + inset && p.X <= X + 1 - inset && p.Z >= Z + inset && p.Z <= Z + 1 - inset;

        public bool Equals(Tile other) => X == other.X && Z == other.Z && Y == other.Y;
        public override bool Equals(object other) => other is Tile tile && Equals(tile);
        public override int GetHashCode() => (Y * 64 + Z) * 64 + X;
    }

    /// <summary>
    /// A flight up one story, four tiles of it. A straight one is four in a row: turn 0 climbs toward +Z, and each turn is 90 degrees
    /// clockwise. A spiral one goes round a post on a square of four, a quarter of the way up on each: at turn 0 it starts going toward
    /// -Z from the foot, comes round counterclockwise, and steps off at the top over the foot. (Issue 24)
    /// </summary>
    public readonly struct Stairs
    {
        public const int Length = 4;
        public readonly Tile Foot;
        public readonly int Turn;
        public readonly bool Spiral;

        public Stairs(Tile foot, int turn, bool spiral = false)
        {
            Foot = foot;
            Turn = turn & 3;
            Spiral = spiral;
        }

        /// <summary>A step on the grid, as it is at turn 0, turned the way these stairs are.</summary>
        public (int x, int z) Turned(int x, int z)
        {
            for (int i = 0; i < Turn; i++) (x, z) = (z, -x);
            return (x, z);
        }

        static readonly (int x, int z)[] Round = { (0, 0), (0, -1), (1, -1), (1, 0) }, RoundUp = { (0, -1), (1, 0), (0, 1), (-1, 0) };

        public IEnumerable<Tile> Tiles
        {
            get
            {
                for (int i = 0; i < Length; i++)
                {
                    var (x, z) = Turned(Spiral ? Round[i].x : 0, Spiral ? Round[i].z : i);
                    yield return new Tile(Foot.X + x, Foot.Z + z, Foot.Y);
                }
            }
        }

        /// <summary>Which way up is, going on from this step to the next one, or off the top of the last.</summary>
        public (int x, int z) Up(int step) => Spiral ? Turned(RoundUp[step].x, RoundUp[step].z) : Turned(0, 1);

        /// <summary>Where you step on from, at the bottom, and off onto at the top.</summary>
        public Tile Entry
        {
            get
            {
                var (x, z) = Up(Spiral ? 0 : 0);
                return new Tile(Foot.X - x, Foot.Z - z, Foot.Y);
            }
        }

        public Tile Exit
        {
            get
            {
                var top = Tiles.Last();
                var (x, z) = Up(Length - 1);
                return new Tile(top.X + x, top.Z + z, Foot.Y + 1);
            }
        }

        /// <summary>The steps with open space above them. A spiral's last one comes back round over its foot, which keeps its floor to land on.</summary>
        public IEnumerable<Tile> Open => Spiral ? Tiles.Skip(1) : Tiles;

        /// <summary>The middle of a straight flight, or the post a spiral goes round.</summary>
        public Vector3 Center
        {
            get
            {
                if (!Spiral)
                {
                    var (x, z) = Turned(0, 1);
                    return Foot.Center + new Vector3(x, 0, z) * ((Length - 1) / 2f);
                }
                // At turn 0 the post's at the foot's +X, -Z corner.
                var corner = new Vector3(0.5f, 0, -0.5f);
                for (int i = 0; i < Turn; i++) corner = new Vector3(corner.Z, 0, -corner.X);
                return Foot.Center + corner;
            }
        }

        /// <summary>How far up a spiral someone is, from 0 at the foot to 1 at the top, by how far round the post they are.</summary>
        public float RoundAt(Vector3 p)
        {
            var off = p - Center;
            for (int i = 0; i < Turn; i++) off = new Vector3(-off.Z, 0, off.X); // back to how it is at turn 0
            float degrees = MathF.Atan2(off.X, off.Z) * 180 / MathF.PI; // 0 toward +Z, -90 toward -X
            return Math.Clamp(((-degrees + 12) % 360 + 360) % 360 / 360, 0, 1);
        }
    }

    /// <summary>Small fits a pocket, Medium takes the off hand, Big takes both hands.</summary>
    public enum LootSize { Small, Medium, Big }

    /// <summary>Something that's been put somewhere in a house.</summary>
    public abstract class Placed
    {
        public string Id, Name, Model;
        public Vector3 Position; // bottom center, or center of the back for things on a wall
        public float Yaw; // which way its front faces
        public Vector3 Box; // stands in until there's a model
        public int? Left; // how it was left, for something that works. Null if nobody's touched it
        public string Called, Coat; // the name of the cat that comes with it, and which one it is. Null until somebody names it

        /// <summary>How many small things fit in it.</summary>
        public int Room => Catalog.IsSafe(Id) ? HouseLayout.SafeRoom : Appliance.Of(Id)?.Hides != null ? 1 : 0;
    }

    public sealed class LootDef : Placed
    {
        public LootSize Size;
        public int Value;
        public float HoldSeconds; // how long it takes to grab
        public bool OnWall;
        public bool InVault; // out of sight until the vault is opened
        public bool Yours; // stolen from whoever's looking at it, before it ended up here
        public Placed Inside; // the safe it's in, or whatever it's hidden in, or null
        public bool IsSafe => Catalog.IsSafe(Id);

        /// <summary>Too heavy for anybody to walk off with.</summary>
        public bool StaysPut => Id == Catalog.OfficeSafe || Id == Catalog.FakeSafe || Id == Catalog.FakeSafeMousetrap; // a fake one's bolted down, so it can't go out as a real one

        public void Become(Catalog item)
        {
            Id = item.Id;
            Model = item.Model;
            Name = item.Name;
            Size = item.Size;
            Value = item.Value;
            Box = item.Box;
        }
    }

    public sealed class CameraDef
    {
        public string Name, Model;
        public Vector3 Position, LookAt; // where the picture is taken from, and what it's aimed at
        public Vector3 Mount; // where it's fixed to the wall
        public float MountYaw;
        public bool Smashable;
        public float FieldOfView = 75;

        /// <summary>A camera whose head turns on a joint just off the wall.</summary>
        public static CameraDef Indoor(string name, float view, Vector3 mount, float yaw, Vector3 lookAt)
        {
            const float joint = 0.12f, lens = 0.24f; // out from the wall, then out along the head
            var head = mount + HouseLayout.Facing(yaw) * joint;
            return new CameraDef
            {
                Name = name, Model = "camera_indoor", Smashable = true, FieldOfView = view, Mount = mount, MountYaw = yaw,
                Position = head + Vector3.Normalize(lookAt - head) * lens, LookAt = lookAt,
            };
        }
    }

    public sealed class FurnitureDef : Placed
    {
    }

    /// <summary>A house as plain data: what a player builds, and what a server would store.</summary>
    public sealed class HouseLayout
    {
        public const float StoryHeight = 3f;
        public const int LotSize = 16, MaxStories = 5, MaxCameras = 8, MaxLights = 12;

        /// <summary>How wide the strip of yard around the lot is. Fences go in it, or along the lot's own edge.</summary>
        public const int Yard = 3;

        public readonly List<Tile> Floors = new List<Tile>();
        public readonly List<Tile> Pits = new List<Tile>(); // deadly on the ground floor, just holes above it
        public readonly List<Tile> Plates = new List<Tile>();
        public readonly List<Tile> ElectricFloors = new List<Tile>();
        public readonly List<Tile> Trapdoors = new List<Tile>(); // each is in Floors as well
        public readonly List<Tripwire> Tripwires = new List<Tripwire>();

        /// <summary>Whoever steps in one goes up by the ankle and hangs there. They work once, and need no power.</summary>
        public readonly List<Tile> Snares = new List<Tile>();
        public readonly List<Gear> Gears = new List<Gear>();
        public readonly List<Hanging> Hangings = new List<Hanging>();
        public readonly List<Wire> Wires = new List<Wire>();
        public readonly List<Edge> Edges = new List<Edge>();
        public readonly List<Fence> Fences = new List<Fence>();
        public readonly List<Stairs> Stairs = new List<Stairs>();
        public readonly List<LootDef> Loot = new List<LootDef>();
        public readonly List<CameraDef> Cameras = new List<CameraDef>();
        public readonly List<FurnitureDef> Furniture = new List<FurnitureDef>();
        public readonly List<Vector3> Lights = new List<Vector3>();
        public WallStyle Walls; // these three are only for looks
        public bool FlatRoof, RoofLights;

        /// <summary>What Krampus left: coal where each thing he took was, and his card on a wall. It's only for looks, till somebody sweeps it up.</summary>
        public readonly List<Vector3> Coal = new List<Vector3>();
        public (Vector3 at, float yaw)? Card;
        public const int MostCoal = 3;

        /// <summary>The paint on the outside, as cells of the palette (0 to 63), or -1 for a part left as it comes. In the order of PaintParts.</summary>
        public readonly int[] Paint = { -1, -1, -1, -1, -1 };

        public static readonly string[] PaintParts = { "Walls", "Trim", "Roof", "Front door", "Foundation" };

        public const int PaletteCells = 64;

        /// <summary>
        /// The wallpaper picked for a room, by any tile in it: the paper's name, or Bare for none. A room nobody's picked for gets one
        /// picked for it. The last one for a room is what's up.
        /// </summary>
        public readonly List<(string paper, Tile room)> Papers = new List<(string, Tile)>();

        public const string Bare = "bare";

        /// <summary>The floor picked for a room, by any tile in it: wood, carpet and the like, by name, or Bare for the plain floor. A room nobody's picked for gets one to go with the house.</summary>
        public readonly List<(string floor, Tile room)> Floorings = new List<(string, Tile)>();
        public const int MostPapers = 200;
        public Business Business; // null for a house
        public int VaultCash = 2000; // not saved with the house. Online, the server says how much there really is

        /// <summary>Online, where the burglar doesn't know how much is in there, how many stacks the server says to draw. Otherwise it goes by VaultCash. (Issue 31)</summary>
        public int? VaultShown;

        public const int MostStacks = 20, PerStack = 1000;

        /// <summary>A stack for every thousand or part of one, up to a vault full of them.</summary>
        public static int StacksFor(int cash) => cash <= 0 ? 0 : Math.Min(MostStacks, (cash + PerStack - 1) / PerStack);

        public int VaultStacks => VaultShown ?? StacksFor(VaultCash);

        public bool VaultEmpty => VaultStacks == 0;
        public bool FrontOpen; // somebody's left the front door standing open
        public bool HasAlarmPanel;

        /// <summary>It's the dearer kind of alarm, which calls the police whenever its wire's cut.</summary>
        public bool AlarmWatched;

        /// <summary>There's a box for the alarm's wire outside, in a house that's only for looking at. The panel itself may be out of sight.</summary>
        public bool AlarmBoxSeen;

        public bool HasAlarmWire => HasAlarmPanel || AlarmBoxSeen;

        public bool IsMonitored => HasAlarmWire && AlarmWatched;

        /// <summary>What the dog looks like and what it's called. There's only a dog if it has somewhere to sleep.</summary>
        public DogDef Dog;

        /// <summary>As much of the dog's day as somebody outside could see, in a house that's only for looking at.</summary>
        public DogRound DogSeen;

        /// <summary>The same thing, in a house that's only for looking at.</summary>
        public bool DoorsSeenOpen;

        /// <summary>Windows that are a drive-thru window. They work like any window, and only look different. (docs/plan-unused-models.md)</summary>
        public readonly HashSet<(int x, int z, int y, bool alongX)> DriveThrus = new HashSet<(int, int, int, bool)>();

        /// <summary>A shop's front door, which is a pane of glass in a metal frame.</summary>
        public bool IsGlassDoor(Edge e) => Business is { } shop && e.Kind == EdgeKind.FrontDoor && e.AlongX && e.Y == 0 && e.Z == shop.Front;

        public bool IsDriveThru(Edge e) => e.Kind == EdgeKind.Window && DriveThrus.Contains((e.X, e.Z, e.Y, e.AlongX));

        /// <summary>Whoever keeps a dog in the house leaves the doors inside it open, or it'd never get out of the one room. Locked ones stay locked.</summary>
        public bool LeavesDoorsOpen => DoorsSeenOpen || Business == null && DogHome?.Id == Dogs.Bed;

        public bool IsInnerDoor(Edge e) => e.Kind == EdgeKind.Door && Rooms.Contains(e.Front) && Rooms.Contains(e.Back);

        public FurnitureDef DogHome => Furniture.Find(f => Dogs.IsHome(f.Id));
        public Vector3 AlarmPanel;
        public float AlarmPanelYaw;

        public Vector3 Van = new Vector3(4f, 0, -5.5f), Start = Curb;

        /// <summary>Where a job usually starts: out of the van.</summary>
        public static readonly Vector3 Curb = new Vector3(7f, 0, -4.5f);

        /// <summary>
        /// Somebody who walks into a shop that's open starts on its doorstep, the way a customer would, not by the van. The server
        /// and the burglar's game both do this, so they agree on where the job starts.
        /// </summary>
        public void WalkIn()
        {
            if (Business == null || !TryGetFrontDoor(out var door, out var outward)) return;
            var at = door.Center + outward * 0.9f;
            Start = new Vector3(at.X, 0, at.Z);
        }

        /// <summary>The owner has made it to everything and back out, and nothing has changed since.</summary>
        public bool Proved;

        HashSet<Tile> _rooms;

        /// <summary>Everywhere that counts as being in the house: floors, holes, stairs and the space over them.</summary>
        public HashSet<Tile> Rooms
        {
            get
            {
                if (_rooms != null) return _rooms;
                _rooms = new HashSet<Tile>(Floors.Concat(Pits));
                foreach (var tile in Stairs.SelectMany(s => s.Tiles))
                {
                    _rooms.Add(tile);
                    _rooms.Add(tile.Above);
                }
                return _rooms;
            }
        }

        /// <summary>Tiles walled in on every side, which get a roof if there's nothing built above them.</summary>
        public HashSet<Tile> Enclosed()
        {
            var walls = new HashSet<(int, int, int, bool)>(Edges.Select(e => (e.X, e.Z, e.Y, e.AlongX)));
            var outside = new HashSet<Tile>();
            var next = new Stack<Tile>();
            void Reach(int x, int z, int y)
            {
                var tile = new Tile(x, z, y);
                if (x >= -1 && z >= -1 && x <= LotSize && z <= LotSize && outside.Add(tile)) next.Push(tile);
            }
            for (int y = 0; y <= MaxStories; y++)
            {
                Reach(-1, -1, y);
                while (next.Count > 0)
                {
                    var t = next.Pop();
                    if (!walls.Contains((t.X, t.Z, y, false))) Reach(t.X - 1, t.Z, y);
                    if (!walls.Contains((t.X + 1, t.Z, y, false))) Reach(t.X + 1, t.Z, y);
                    if (!walls.Contains((t.X, t.Z, y, true))) Reach(t.X, t.Z - 1, y);
                    if (!walls.Contains((t.X, t.Z + 1, y, true))) Reach(t.X, t.Z + 1, y);
                }
            }
            return new HashSet<Tile>(Rooms.Where(t => !outside.Contains(t)));
        }

        /// <summary>
        /// Where the phone line comes in: a box on the outside of the house, down low, and which way it faces. The phone company picked the
        /// spot, so nobody has to build one. On a side wall if there's room, as near the street as it goes. It only goes by what anybody
        /// can see from outside, so everybody's game puts it in the same place. A shop hasn't got one. Null if there's no room anywhere.
        /// </summary>
        public (Vector3 at, float yaw)? PhoneBox()
        {
            return Business != null ? null : BoxSpot(null, 0);
        }

        /// <summary>
        /// Where the alarm's wire comes in, found the same way, and well away from the phone's if there's room. Only a house with an alarm
        /// panel has one, and a shop never does.
        /// </summary>
        public (Vector3 at, float yaw)? AlarmBox()
        {
            if (!HasAlarmWire || Business != null) return null;
            var phones = PhoneBox()?.at;
            return BoxSpot(phones, 4) ?? BoxSpot(phones, 1.2f);
        }

        (Vector3 at, float yaw)? BoxSpot(Vector3? other, float apart)
        {
            var indoors = Enclosed();
            (Vector3 at, float yaw)? best = null;
            var least = (int.MaxValue, float.MaxValue, float.MaxValue);
            foreach (var wall in Edges)
            {
                if (!wall.IsWall || wall.Y != 0 || indoors.Contains(wall.Front) == indoors.Contains(wall.Back)) continue;
                var outward = indoors.Contains(wall.Front) ? -wall.Normal : wall.Normal;
                var at = wall.Center + outward * 0.16f + Vector3.UnitY * BoxHeight; // the middle of it. The wall's face is at 0.1
                var order = (outward.Z < -0.5f ? 2 : outward.Z > 0.5f ? 1 : 0, at.Z, at.X);
                if (order.CompareTo(least) >= 0 || other is { } phones && (at - phones).Length() < apart || !HasRoomOutside(at, outward, indoors)) continue;
                (best, least) = ((at, YawOf(outward)), order);
            }
            return best;
        }

        const float BoxHeight = 0.9f;

        /// <summary>Nothing else is on this bit of the outside wall, or standing in front of it.</summary>
        bool HasRoomOutside(Vector3 at, Vector3 outward, HashSet<Tile> indoors)
        {
            var feet = new Vector3(at.X, 0, at.Z) + outward * 0.4f;
            bool Near(Vector3 thing, Vector3 facing)
            {
                var off = thing + facing * 0.2f - at;
                return Math.Abs(off.Y) < 0.9f && off.X * off.X + off.Z * off.Z < 0.6f * 0.6f && !indoors.Contains(Tile.At(thing + facing * 0.2f));
            }
            var tile = Tile.At(feet);
            if (Stairs.Any(s => s.Tiles.Any(t => t.X == tile.X && t.Z == tile.Z)) || Pits.Contains(tile) || Trapdoors.Contains(tile)) return false;
            if (Gears.Any(g => Near(g.Mount, Facing(g.Yaw))) || Cameras.Any(c => Near(c.Mount, Facing(c.MountYaw)))) return false;
            if (Loot.Any(l => !l.InVault && l.Inside == null && Near(l.Position, l.OnWall ? Facing(l.Yaw) : Vector3.Zero))) return false;
            foreach (var f in Furniture)
            {
                var kind = Catalog.Find(f.Id);
                bool hung = kind.OnWall || kind.OnWindow;
                if (kind.Flat || f.Position.Y > 1.5f || indoors.Contains(Tile.At(f.Position + (hung ? Facing(f.Yaw) * 0.2f : Vector3.Zero)))) continue;
                var half = HouseRules.Footprint(f.Box, f.Yaw);
                if (Math.Abs(f.Position.X - feet.X) < half.X + 0.35f && Math.Abs(f.Position.Z - feet.Z) < half.Z + 0.35f) return false;
            }
            return true;
        }

        /// <summary>True if a fence is allowed on this line.</summary>
        public static bool InYard(Edge e)
        {
            int along = e.AlongX ? e.X : e.Z, across = e.AlongX ? e.Z : e.X;
            if (e.Y != 0 || along < -Yard || along >= LotSize + Yard || across < -Yard || across > LotSize + Yard) return false;
            return across <= 0 || across >= LotSize || along < 0 || along >= LotSize;
        }

        /// <summary>True if there's anything in it, apart from the lights, that somebody at the breaker box could turn off.</summary>
        public bool UsesPower => ElectricFloors.Count + Trapdoors.Count + Hangings.Count > 0 || Gears.Any(g => !g.LooksLikeBreaker) ||
            Edges.Any(e => e.Kind == EdgeKind.SlamDoor) || Cameras.Any(c => c.Smashable);

        /// <summary>Everything there is to join a wire to, and which ends of one it can take.</summary>
        public Dictionary<Node, (bool sends, bool listens)> Nodes()
        {
            var nodes = new Dictionary<Node, (bool, bool)>();
            foreach (var t in Plates) nodes[t] = (true, false);
            foreach (var t in Tripwires) nodes[t.Tile] = (true, false);
            foreach (var t in ElectricFloors.Concat(Trapdoors)) nodes[t] = (false, true);
            foreach (var e in Edges.Where(e => e.Kind == EdgeKind.SlamDoor)) nodes[Node.Of(e)] = (false, true);
            foreach (var h in Hangings) nodes[h.Node] = (false, true);
            foreach (var g in Gears.Where(g => g.Sends || g.Listens)) nodes[g.Node] = (g.Sends, g.Listens);
            return nodes;
        }

        public bool IsInside(Vector3 p) => Rooms.Contains(Tile.At(p));

        public static int StoryOf(float height) => Math.Max(0, (int)MathF.Floor((height + 0.2f) / StoryHeight));

        /// <summary>Which way somebody has to face to look along this.</summary>
        public static float YawOf(Vector3 way) => MathF.Atan2(way.X, way.Z) * 180 / MathF.PI;

        public static Vector3 Facing(float yaw) =>
            new Vector3(MathF.Sin(yaw * MathF.PI / 180), 0, MathF.Cos(yaw * MathF.PI / 180));

        /// <summary>The front door and the way out of it, or false if there isn't one that leads outside.</summary>
        public bool TryGetFrontDoor(out Edge door, out Vector3 outward)
        {
            foreach (var edge in Edges)
            {
                if (edge.Kind != EdgeKind.FrontDoor) continue;
                door = edge;
                bool front = Rooms.Contains(edge.Front), back = Rooms.Contains(edge.Back);
                outward = front ? -edge.Normal : edge.Normal;
                return front != back;
            }
            door = default;
            outward = default;
            return false;
        }

        /// <summary>A line on the end of a recorded house, from since there were places to hide things.</summary>
        public const string Hiding = "\nhiding";

        /// <summary>How many small things fit in a safe.</summary>
        public const int SafeRoom = 4;

        /// <summary>Everything in the house that does something, always in the same order.</summary>
        // Radios last, so everything else keeps the number it had before they played.
        public IEnumerable<Placed> Appliances => Furniture.Cast<Placed>().Concat(Loot.Where(l => l.Inside == null)).Where(p => Appliance.Of(p.Id) != null).OrderBy(p => Appliance.Of(p.Id).IsRadio);

        public IEnumerable<LootDef> StoredIn(Placed box) => Loot.Where(l => l.Inside == box);

        /// <summary>Puts a small thing in a safe, or somewhere to hide it. False if it won't go in.</summary>
        public bool Store(Placed box, Catalog item)
        {
            if (box == null || !item.FitsInSafe || StoredIn(box).Count() >= box.Room) return false;
            item.Place(this, box.Position, box.Yaw);
            Loot[Loot.Count - 1].Inside = box;
            return true;
        }

        /// <summary>
        /// Makes every safe hold as many things as it can, with stand-ins for what isn't there, and puts them
        /// last. Then everything else has the same number whether or not you know what's in the safes. The same
        /// goes for anywhere else something could be hidden, which there wasn't on the oldest tapes.
        /// </summary>
        public void FillSafes(string standIn, bool hiding = true)
        {
            var all = Loot.Where(l => l.Inside == null).ToList();
            foreach (var safe in all.Where(l => l.IsSafe).Concat(Appliances.Where(a => hiding && a.Room > 0)).ToList())
            {
                var stored = StoredIn(safe).ToList();
                while (stored.Count < safe.Room)
                    stored.Add(new LootDef { Id = standIn, Name = "Something", Size = LootSize.Small, Inside = safe, Position = safe.Position + SlotIn(safe, stored.Count, safe.Yaw), Yaw = safe.Yaw });
                all.AddRange(stored);
            }
            Loot.Clear();
            Loot.AddRange(all);
        }

        /// <summary>Takes out something that was stolen. If it has been moved since, any other one like it goes.</summary>
        public void Lose(LootDef stolen)
        {
            if (stolen.InVault) return;
            bool stored = stolen.Inside != null;
            var same = Loot.Where(l => l.Id == stolen.Id && !l.InVault).OrderBy(l => (l.Inside != null) == stored ? 0 : 1).ThenBy(l => (l.Position - stolen.Position).Length()).FirstOrDefault();
            if (same == null) return;
            Loot.RemoveAll(l => l == same || l.Inside == same);
            Settle();
        }

        /// <summary>Where something goes in a safe turned this way: two on the shelf, then two on the bottom.</summary>
        public static Vector3 SafeSlot(int slot, float yaw)
        {
            var front = Facing(yaw);
            var side = new Vector3(front.Z, 0, -front.X);
            return side * (slot % 2 == 0 ? -0.1f : 0.1f) + front * 0.08f + Vector3.UnitY * (slot < 2 ? 0.275f : 0.055f);
        }

        /// <summary>Where something goes in a safe, or wherever it's hidden.</summary>
        public static Vector3 SlotIn(Placed box, int slot, float yaw) =>
            Appliance.Of(box.Id) is { } kind ? Vector3.UnitY * kind.Nook.X + Facing(yaw) * kind.Nook.Y : SafeSlot(slot, yaw);

        /// <summary>
        /// Call after any change. Adds the things a house gets by itself: the front door camera, which is
        /// always first, and the cash in the vault, which is always last.
        /// </summary>
        public void Settle()
        {
            _rooms = null;
            DriveThrus.RemoveWhere(d => !Edges.Any(e => e.Kind == EdgeKind.Window && (e.X, e.Z, e.Y, e.AlongX) == d)); // a window that's gone takes its drive-thru with it
            if (Dog == null && DogHome is { } home) Dog = new DogDef(Dogs.Coats[0].id, Dogs.NameFor((int)(home.Position.X * 7 + home.Position.Z * 13)));
            Cameras.RemoveAll(c => !c.Smashable);
            if (TryGetFrontDoor(out var door, out var outward))
            {
                var mount = door.Center + outward * 0.1f + Vector3.UnitY * 2.5f;
                var left = new Vector3(outward.Z, 0, -outward.X);
                Cameras.Insert(0, new CameraDef
                {
                    Name = "Front door", Model = "camera_front_door", Smashable = false, FieldOfView = 85,
                    Mount = mount, MountYaw = MathF.Atan2(outward.X, outward.Z) * 180 / MathF.PI,
                    Position = mount + outward * 0.52f,
                    LookAt = door.Center + outward * 5.5f + left * 0.5f + Vector3.UnitY * 0.4f,
                });
            }

            foreach (var safe in Loot.Select(l => l.Inside).Where(b => b != null).Distinct().ToList())
            {
                int slot = 0;
                foreach (var thing in StoredIn(safe))
                {
                    thing.Position = safe.Position + SlotIn(safe, slot++, safe.Yaw);
                    thing.Yaw = safe.Yaw;
                }
            }

            Loot.RemoveAll(l => l.InVault);
            foreach (var vault in Furniture.Where(f => f.Id == Catalog.Vault))
                Loot.Add(new LootDef
                {
                    Id = "vault_cash", Name = "Vault cash", Size = LootSize.Small, Value = VaultCash, HoldSeconds = 2.5f, InVault = true,
                    Position = vault.Position + Facing(vault.Yaw) * 0.63f + Vector3.UnitY * 0.21f,
                    Yaw = vault.Yaw, Box = new Vector3(0.7f, 0.96f, 0.06f),
                });
        }
    }
}
