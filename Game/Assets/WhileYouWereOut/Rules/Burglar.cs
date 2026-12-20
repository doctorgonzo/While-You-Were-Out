using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace WhileYouWereOut.Rules
{
    /// <summary>One of our own burglars: what he's like, and what he wears. Players never see the name.</summary>
    public sealed class Crook
    {
        public readonly int Id; // never changes, since it's how the cards and the tapes know him
        public readonly string Name, Outfit;

        /// <summary>How fast he goes on the way in, and how long he stands looking at a thing before he grabs it.</summary>
        public readonly float Speed, Dithers;

        /// <summary>What going through a window or opening an outside door is worth avoiding, in quarters of a meter of walking.</summary>
        public readonly float WindowPrice, DoorPrice;

        /// <summary>Takes whatever's closest, and not whatever's worth the most.</summary>
        public readonly bool GrabsNearest;

        /// <summary>An alarm makes him settle for one thing.</summary>
        public readonly bool ScaresEasily;

        Crook(int id, string name, string outfit, float speed, float dithers, float windowPrice, float doorPrice, bool grabsNearest, bool scaresEasily) =>
            (Id, Name, Outfit, Speed, Dithers, WindowPrice, DoorPrice, GrabsNearest, ScaresEasily) = (id, name, outfit, speed, dithers, windowPrice, doorPrice, grabsNearest, scaresEasily);

#pragma warning disable UAL0010, UAL0013 // the list never changes, so there's nothing to clean up
        public static readonly Crook[] All =
        {
            new Crook(1, "the amateur", Outfits.Job[0], 2.1f, 2.5f, 2000, 1, false, true),
            new Crook(2, "the smasher", Outfits.Job[Outfits.Job.Length - 1], 3.9f, 0.2f, 1, 400, true, false),
        };
#pragma warning restore UAL0010, UAL0013
    }

    /// <summary>
    /// Plays a whole break-in for one of our own. He sends a Referee the same lines a player's game would, so he can't do
    /// anything a player couldn't, and it comes out as the same kind of tape. He knows his way around, but to him a floor's a floor.
    /// </summary>
    public sealed class Burglar
    {
        const float Step = 0.25f, Dt = 0.05f, Loaded = 1.8f, Away = 3.9f, ArmsLength = 1.4f, ClimbTime = 1, Longest = 240;
        const int From = -24, To = 80; // quarters of a meter, either way

        readonly Crook _who;
        readonly Referee _referee;
        readonly Random _luck;
        readonly Solids _solids;
        readonly StringBuilder _reports = new StringBuilder();
        readonly HashSet<Tile> _fellAt = new HashSet<Tile>(); // nobody falls for the same one twice in a night
        Vector3 _at;
        float _yaw, _fall;

        BreakIn Job => _referee.Job;

        /// <summary>Everything he did, as a player's game would have said it.</summary>
        public string Reports => _reports.ToString();

        Burglar(Crook who, Referee referee, int seed)
        {
            (_who, _referee, _luck) = (who, referee, new Random(seed));
            _solids = new Solids(referee.Job);
            _at = referee.Job.States[0].Position;
        }

        /// <summary>Sends him in. When it comes back the break-in's over, one way or another.</summary>
        public static Burglar Rob(Crook who, Referee referee, int seed)
        {
            var burglar = new Burglar(who, referee, seed);
            burglar.Rob();
            return burglar;
        }

        void Rob()
        {
            Wait(1 + (float)_luck.NextDouble());
            int took = 0;
            for (int changes = 0; changes < 3 && took == 0 && !Job.Over; changes++) // if he can't get to it, he'll settle for something else
            {
                var map = Explore(true);
                var plan = Pick(map);
                if (plan.Count == 0 && changes == 0) LookAround(map);
                foreach (int loot in plan)
                {
                    if (Job.Over || _who.ScaresEasily && Job.AlarmAt >= 0 && took > 0) break;
                    if (!Grab(loot)) break;
                    took++;
                }
            }
            // Shut in with no way out, he waits for whoever comes first.
            while (!Job.Over && Job.Time < Longest)
            {
                if (GoTo(Job.House.Start, Away))
                {
                    if (Job.Held >= 0) Do("load");
                    Wait(0.4f);
                    Do("drive");
                }
                else Wait(2);
            }
            if (!Job.Over) _referee.Abandon();
        }

        bool Grab(int loot)
        {
            var at = Job.House.Loot[loot].Position;
            if (!GoTo(at, _who.Speed)) return false;
            Wait(Math.Max(_who.Dithers, Job.House.Loot[loot].HoldSeconds + 0.2f), at);
            for (int i = 0; i < 20 && !Job.CanTake(loot) && !Job.Over; i++) Wait(0.2f, at);
            return Job.CanTake(loot) && Do($"take {loot}");
        }

        /// <summary>One or two things, in the order he'll take them. Never the vault, a safe, or anything that might have something hidden in it.</summary>
        List<int> Pick(Map map)
        {
            var house = Job.House;
            var wanted = new List<(int loot, float far)>();
            Map byDoor = null;
            for (int i = 0; i < house.Loot.Count; i++)
            {
                var l = house.Loot[i];
                // Nobody breaks in for the phone.
                if (l.InVault || l.Inside != null || l.Room > 0 || l.StaysPut || l.Value <= 0 || l.Id == Catalog.Phone || map.WayTo(l.Position) is not { } way) continue;
                // It won't go out of a window, so there has to be a door.
                if (l.Size != LootSize.Small && (byDoor ??= Explore(false)).WayTo(l.Position) == null) continue;
                wanted.Add((i, map.CostOf(way)));
            }
            if (wanted.Count == 0) return new List<int>();
            var first = _who.GrabsNearest ? wanted.OrderBy(w => w.far).First() : wanted.OrderByDescending(w => house.Loot[w.loot].Value).First();
            var plan = new List<int> { first.loot };
            // A second one has to fit in a pocket, and he picks it up before his hands are full.
            if (_luck.NextDouble() < 0.6)
            {
                var small = wanted.Where(w => w.loot != first.loot && house.Loot[w.loot].Size == LootSize.Small);
                var second = _who.GrabsNearest ? small.Where(w => w.far < first.far + 16).OrderBy(w => w.far) : small.OrderByDescending(w => house.Loot[w.loot].Value);
                foreach (var (loot, _) in second.Take(1)) plan.Insert(0, loot);
            }
            return plan;
        }

        /// <summary>Nothing he can get at. He has a look anyway.</summary>
        void LookAround(Map map)
        {
            if (map.WayInside(Job.House) is { } way && Follow(way, _who.Speed)) Wait(3, _at + new Vector3(1, 0, 1));
        }

        // What he does with his hands and feet

        bool Do(string line)
        {
            if (Job.Over) return false;
            int refused = _referee.Refusals;
            _reports.Append(line).Append('\n');
            _referee.Hear(line, 1);
            _at = Job.States[0].Position;
            return _referee.Refusals == refused;
        }

        bool Move(Vector3 to, Vector3 facing, RobberFlags flags = RobberFlags.None)
        {
            if (MathF.Abs(facing.X) + MathF.Abs(facing.Z) > 0.01f)
            {
                float turn = (HouseLayout.YawOf(facing) - _yaw + 540) % 360 - 180;
                _yaw = (_yaw + Math.Clamp(turn, -400 * Dt, 400 * Dt) + 360) % 360;
            }
            return Do(FormattableString.Invariant($"move {Dt} {to.X:0.###} {to.Y:0.###} {to.Z:0.###} {_yaw:0.#} 8 {(int)(flags | RobberFlags.Light)}"));
        }

        void Wait(float seconds, Vector3? lookAt = null, RobberFlags flags = RobberFlags.None)
        {
            for (float t = 0; t < seconds && !Job.Over; t += Dt)
                if (!Fall()) Move(_at, lookAt is { } p ? p - _at : Vector3.Zero, flags);
        }

        /// <summary>True if there was nothing under him.</summary>
        bool Fall()
        {
            float support = _solids.Support(_at);
            if (_at.Y - support < (_fall > 0 ? 0.02f : 0.4f))
            {
                _fall = 0;
                return false;
            }
            if (_at.Y - support > 1.5f && _fall == 0) _fellAt.Add(Tile.At(_at));
            _fall += 25 * Dt;
            Move(new Vector3(_at.X, Math.Max(support, _at.Y - _fall * Dt), _at.Z), Vector3.Zero, RobberFlags.Airborne);
            return true;
        }

        /// <summary>Goes somewhere, and thinks again if something shuts in front of him or he ends up where he didn't mean to be.</summary>
        bool GoTo(Vector3 goal, float speed)
        {
            for (int tries = 0; tries < 4 && !Job.Over; tries++)
            {
                while (!Job.Over && Fall()) { }
                if (Job.Over || Explore(Job.Held < 0, goal).WayTo(goal) is not { } way) return false;
                if (Follow(way, speed)) return true;
                Wait(0.5f);
            }
            return false;
        }

        bool Follow(List<Node> way, float speed)
        {
            foreach (var next in way)
            {
                if (next.Window >= 0 && !Climb(next)) return false;
                for (int steps = 0; !Job.Over; steps++)
                {
                    if (steps > 400) return false;
                    if (Fall())
                    {
                        while (!Job.Over && Fall()) { }
                        return false; // he isn't where he thought he was
                    }
                    var off = new Vector3(next.At.X - _at.X, 0, next.At.Z - _at.Z);
                    float left = off.Length();
                    if (left < 0.02f) break;
                    if (Job.IsDown)
                    {
                        Move(_at, Vector3.Zero);
                        continue;
                    }
                    float pace = Job.HasBothHandsFull ? Loaded : speed;
                    var to = _at + off * Math.Min(1, pace * Dt / left);
                    if (_solids.StopsWalking(_at, to, -1) || _solids.StopsWalking(_at, new Vector3(next.At.X, _at.Y, next.At.Z), -1))
                    {
                        if (!OpenDoor(next.At)) return false;
                        Wait(0.2f);
                        continue;
                    }
                    float ground = _solids.Support(to);
                    if (ground > _at.Y - 0.4f) to.Y = ground;
                    if (!Move(to, off)) return false;
                }
                if (Job.Over) return false;
            }
            return true;
        }

        bool OpenDoor(Vector3 toward)
        {
            var between = (_at + toward) / 2 + Vector3.UnitY;
            int door = Enumerable.Range(0, Job.Doors.Count).Where(i => !Job.IsOpen(i) && Job.Doors[i].Kind != EdgeKind.SlamDoor && !Job.IsLocked(i) && Job.Doors[i].Y == HouseLayout.StoryOf(_at.Y))
                .OrderBy(i => (Job.Doors[i].Center + Vector3.UnitY - between).Length()).DefaultIfEmpty(-1).First();
            return door >= 0 && (Job.Doors[door].Center + Vector3.UnitY - between).Length() < 1.2f && Do($"door {door}");
        }

        bool Climb(Node next)
        {
            var from = _at;
            var way = new Vector3(next.At.X - from.X, 0, next.At.Z - from.Z);
            Wait(0.3f, next.At);
            if (Job.StateOf(EntityKind.Window, next.Window) == 0)
            {
                Wait(0.4f, next.At, RobberFlags.Swinging);
                if (!Do($"window {next.Window}")) return false;
                Wait(0.3f, next.At);
            }
            for (int i = 0; i < 20 && !Job.CanClimb(next.Window); i++) Wait(0.2f, next.At);
            if (!Job.CanClimb(next.Window) || !Do($"climb {next.Window}")) return false;
            for (float t = Dt; t < ClimbTime + Dt / 2 && !Job.Over; t += Dt)
            {
                float part = Math.Min(1, t / ClimbTime), up = Math.Min(1, Math.Min(part, 1 - part) / 0.15f);
                var to = new Vector3(from.X, next.At.Y + (from.Y - next.At.Y) * (1 - part) + 0.95f * up, from.Z) + way * part;
                to.Y = Math.Max(to.Y, _solids.Support(new Vector3(to.X, _at.Y, to.Z))); // not through the sill
                if (!Move(to, way, RobberFlags.Airborne)) return false;
            }
            while (!Job.Over && Fall()) { }
            Wait(0.3f, next.At + way);
            return !Job.Over;
        }

        // Finding his way

        readonly struct Node
        {
            public readonly Vector3 At;
            public readonly int Window; // he goes through this one to get here, or -1
            public Node(Vector3 at, int window) => (At, Window) = (at, window);
        }

        sealed class Map
        {
            public readonly Dictionary<(int x, int z, int y), (float far, Vector3 at, (int x, int z, int y) before, int window)> Found = new Dictionary<(int, int, int), (float, Vector3, (int, int, int), int)>();
            public (int x, int z, int y) First;
            public Solids Solids;

            /// <summary>Close enough to touch it, or null if there's no way.</summary>
            public List<Node> WayTo(Vector3 goal)
            {
                return Back(Found.Where(f => Touches(f.Value.at, goal)));
            }

            public bool Touches(Vector3 at, Vector3 goal)
            {
                int story = HouseLayout.StoryOf(goal.Y);
                return new Vector2(at.X - goal.X, at.Z - goal.Z).Length() < ArmsLength && HouseLayout.StoryOf(at.Y) == story && MathF.Abs(at.Y - story * HouseLayout.StoryHeight) < 0.3f &&
                    !Solids.StopsWalking(at, new Vector3(goal.X, at.Y, goal.Z), -1);
            }

            public List<Node> WayInside(HouseLayout house) => Back(Found.Where(f => house.IsInside(f.Value.at)));

            public float CostOf(List<Node> way) => Found[KeyOf(way[way.Count - 1].At)].far;

            List<Node> Back(IEnumerable<KeyValuePair<(int x, int z, int y), (float far, Vector3 at, (int x, int z, int y) before, int window)>> ends)
            {
                var nearest = ends.OrderBy(f => f.Value.far).ThenBy(f => f.Key).Take(1).ToList();
                if (nearest.Count == 0) return null;
                var way = new List<Node>();
                for (var key = nearest[0].Key; ; key = Found[key].before)
                {
                    way.Add(new Node(Found[key].at, Found[key].window));
                    if (key == First) break;
                }
                way.Reverse();
                return way;
            }
        }

        static (int x, int z, int y) KeyOf(Vector3 p) => ((int)MathF.Floor(p.X / Step), (int)MathF.Floor(p.Z / Step), (int)MathF.Round(p.Y));

        /// <summary>Everywhere he could get to from here, as far as he can tell, and what it'd cost him.</summary>
        Map Explore(bool windows, Vector3? goal = null)
        {
            var house = Job.House;
            var plan = new BreakIn(house);
            for (int i = 0; i < plan.Doors.Count; i++)
            {
                var state = Job.States[Job.Id(EntityKind.Door, i)];
                if (state.State == DoorState.Shut && plan.Doors[i].Kind != EdgeKind.SlamDoor) state.State = DoorState.Open;
                plan.Correct(EntityKind.Door, i, state);
            }
            // A floor's a floor. He won't find out which ones aren't until he's on them.
            for (int i = 0; i < house.Pits.Count; i++) Cover(EntityKind.Pit, i);
            for (int i = 0; i < house.Trapdoors.Count; i++) Cover(EntityKind.Trapdoor, i);
            void Cover(EntityKind kind, int i)
            {
                var state = plan.States[plan.Id(kind, i)];
                state.State |= FloorState.Planked;
                plan.Correct(kind, i, state);
            }
            for (int i = 0; i < house.Loot.Count; i++) plan.Correct(EntityKind.Loot, i, Job.States[Job.Id(EntityKind.Loot, i)]);

            var solids = new Solids(plan);
            var shutOutside = new HashSet<(int, int, int, bool)>(plan.Doors.Where((d, i) => d.Kind == EdgeKind.FrontDoor && !Job.IsOpen(i)).Select(d => (d.X, d.Z, d.Y, d.AlongX)));
            var panes = new Dictionary<(int, int, int, bool), int>();
            if (windows)
                for (int i = 0; i < plan.Windows.Count; i++) panes[(plan.Windows[i].X, plan.Windows[i].Z, plan.Windows[i].Y, plan.Windows[i].AlongX)] = i;
            var inTheWay = house.Furniture.Cast<Placed>().Concat(house.Loot.Where((l, i) => l.Inside == null && !l.InVault && Job.StateOf(EntityKind.Loot, i) == LootState.Loose))
                .Where(f => Catalog.Find(f.Id) is { } kind && !kind.Flat && !kind.OnWall && !kind.OnWindow)
                .Select(f => (at: f.Position, half: HouseRules.Footprint(f.Box, f.Yaw) / 2)).ToList();

            var prices = new Dictionary<(int, int, int), float>();
            float PriceOf(Vector3 p)
            {
                var key = KeyOf(p);
                if (prices.TryGetValue(key, out float known)) return known;
                float price = _fellAt.Contains(Tile.At(p)) ? -1 : 1;
                foreach (var (at, half) in inTheWay)
                    if (at.Y > p.Y - 0.5f && at.Y < p.Y + 1.5f && MathF.Abs(p.X - at.X) < half.X + 0.15f && MathF.Abs(p.Z - at.Z) < half.Z + 0.15f) price = -1;
                // Not along the walls, if there's room.
                if (price > 0)
                    foreach (var side in new[] { new Vector3(0.3f, 0, 0), new Vector3(-0.3f, 0, 0), new Vector3(0, 0, 0.3f), new Vector3(0, 0, -0.3f) })
                        if (solids.StopsWalking(p, p + side, -1)) price = 3;
                return prices[key] = price;
            }
            // The line on the grid between two spots in a row, if there is one.
            (int, int, int, bool)? LineBetween(Vector3 a, Vector3 b)
            {
                int ax = (int)MathF.Floor(a.X), az = (int)MathF.Floor(a.Z), bx = (int)MathF.Floor(b.X), bz = (int)MathF.Floor(b.Z), y = HouseLayout.StoryOf(a.Y);
                return ax != bx ? (Math.Max(ax, bx), az, y, false) : az != bz ? (ax, Math.Max(az, bz), y, true) : ((int, int, int, bool)?)null;
            }

            var first = KeyOf(_at);
            var map = new Map { First = first, Solids = solids };
            map.Found[first] = (0, new Vector3((first.x + 0.5f) * Step, _at.Y, (first.z + 0.5f) * Step), first, -1);
            var done = new HashSet<(int, int, int)>();
            var open = new SortedSet<(float far, int x, int z, int y)> { (0, first.x, first.z, first.y) };
            while (open.Count > 0)
            {
                var nearest = open.Min;
                open.Remove(nearest);
                var here = (nearest.x, nearest.z, nearest.y);
                if (!done.Add(here)) continue;
                var p = map.Found[here].at;
                if (goal is { } there && map.Touches(p, there)) break;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        Try(p + new Vector3(dx, 0, dz) * Step, dx != 0 && dz != 0, -1);
                        if (dx != 0 && dz != 0 || panes.Count == 0) continue;
                        var across = p + new Vector3(dx, 0, dz) * Step * 4;
                        if (LineBetween(p, across) is not { } line || !panes.TryGetValue(line, out int window)) continue;
                        // Half the way on each side of the sill.
                        if (MathF.Abs(MathF.Abs(dx != 0 ? p.X - line.Item1 : p.Z - line.Item2) - 0.5f) < 0.2f) Try(across, false, window);
                    }

                void Try(Vector3 to, bool corner, int window)
                {
                    int x = (int)MathF.Floor(to.X / Step), z = (int)MathF.Floor(to.Z / Step);
                    if (x < From || z < From || x > To || z > To || solids.StopsWalking(p, to, window)) return;
                    if (corner)
                        foreach (var by in new[] { new Vector3(to.X, p.Y, p.Z), new Vector3(p.X, p.Y, to.Z) })
                            if (solids.StopsWalking(p, by, -1) || solids.StopsWalking(by, to, -1)) return;
                    to.Y = solids.Support(to);
                    if (MathF.Abs(to.Y - p.Y) > 0.4f && !(here == first && to.Y < p.Y && to.Y > p.Y - 1.2f)) return;
                    var key = KeyOf(to);
                    if (done.Contains(key)) return;
                    float price = PriceOf(to);
                    if (price < 0) return;
                    float total = nearest.far + price * (corner ? 1.414f : 1) + (window >= 0 ? 4 + _who.WindowPrice : 0);
                    if (window < 0 && LineBetween(p, to) is { } crossed && shutOutside.Contains(crossed)) total += _who.DoorPrice;
                    if (map.Found.TryGetValue(key, out var was) && was.far <= total) return;
                    map.Found[key] = (total, to, here, window);
                    open.Add((total, key.x, key.z, key.y));
                }
            }
            return map;
        }
    }
}
