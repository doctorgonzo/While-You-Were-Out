using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// One of ours, who robs a house badly. He goes straight for whatever he wants and never looks at the floor, and he loses his
    /// nerve if he gets there. It comes out the same every time for the same house, so nobody has to remember how it went.
    /// </summary>
    public sealed class Amateur
    {
        const float Step = 0.25f, Dt = 1 / 30f, Walk = 2.1f, Run = 4.2f, ArmsLength = 1f, Longest = 120;
        const int From = -24, To = 80; // quarters of a meter, either way

        public BreakIn Job { get; private set; }
        public List<Tape> Tapes { get; private set; }

        /// <summary>The house got him.</summary>
        public bool Caught => Job.Outcome == Outcome.Died || Job.Outcome == Outcome.Busted;

        /// <summary>He got as far as something worth taking.</summary>
        public bool GotThere { get; private set; }

        /// <summary>Sends him after each thing in the house until something gets him.</summary>
        public static Amateur Rob(HouseLayout house, float hour)
        {
            Amateur best = null;
            // Nobody breaks in for the phone if there's anything else.
            foreach (var wanted in house.Loot.Where(l => !l.InVault && l.Inside == null && HouseLayout.StoryOf(l.Position.Y) == 0).OrderBy(l => Catalog.IsPhone(l.Id)).ThenByDescending(l => l.Value))
            {
                var one = new Amateur();
                if (!one.GoFor(house, hour, wanted.Position)) continue;
                if (best == null || one.Caught && !best.Caught) best = one;
                if (best.Caught) return best;
            }
            if (best != null) return best;
            best = new Amateur();
            best.GoFor(house, hour, null);
            return best;
        }

        Solids _solids;
        TapeDeck _deck;
        Vector3 _at;
        float _yaw, _fall;

        /// <summary>False if there's no way there without breaking something.</summary>
        bool GoFor(HouseLayout house, float hour, Vector3? wanted)
        {
            var start = house.Start;
            bool something = wanted != null;
            if (wanted == null && house.TryGetFrontDoor(out var door, out var outward)) wanted = door.Center + outward * 0.8f;
            var way = wanted is { } goal ? Route(house, start, goal) : null;
            if (way == null && something) return false; // with nothing he's after, he looks at it from the curb

            Job = new BreakIn(house) { StartHour = hour, PoliceTake = 150 };
            _solids = new Solids(Job);
            _deck = new TapeDeck(Job, _solids);
            (_at, _yaw) = (start, 0);
            Wait(1.5f);
            if (way != null)
            {
                bool there = Follow(way, Walk);
                GotThere = there && house.IsInside(_at);
                if (there) Wait(2.5f, wanted);
                way.Reverse();
                if (there) Follow(way, Run);
            }
            Wait(Math.Max(0.3f, Job.VanTakes));
            if (!Job.Over && !Job.TryDriveOff()) Job.End(Outcome.Busted, "Busted"); // shut in until they came for him
            _deck.Watch();
            _deck.Finish();
            Tapes = _deck.Tapes;
            return true;
        }

        void Wait(float seconds, Vector3? lookAt = null)
        {
            for (float t = 0; t < seconds && !Job.Over; t += Dt) Move(_at, lookAt is { } p ? p - _at : Vector3.Zero, RobberFlags.None);
        }

        void Move(Vector3 to, Vector3 facing, RobberFlags flags)
        {
            if (MathF.Abs(facing.X) + MathF.Abs(facing.Z) > 0.01f)
            {
                float turn = (MathF.Atan2(facing.X, facing.Z) * 180 / MathF.PI - _yaw + 540) % 360 - 180;
                _yaw = (_yaw + Math.Clamp(turn, -300 * Dt, 300 * Dt) + 360) % 360;
            }
            _at = to;
            Job.MoveRobber(_at, _yaw, 8, flags | RobberFlags.Light, Dt);
            _deck.Watch();
        }

        bool Follow(List<Vector3> way, float speed)
        {
            foreach (var next in way)
            {
                float stuck = 0;
                while (!Job.Over)
                {
                    if (Job.Time > Longest) return false;
                    if (_fall > 0 || _at.Y == 0 && _solids.Support(_at) < -1)
                    {
                        // Nothing under him.
                        _fall += 9.8f * Dt;
                        Move(_at - Vector3.UnitY * _fall * Dt, Vector3.Zero, RobberFlags.Airborne);
                        continue;
                    }
                    var off = next - _at;
                    float left = off.Length();
                    if (left < 0.02f) break;
                    if (Job.IsDown)
                    {
                        Move(_at, Vector3.Zero, RobberFlags.None);
                        continue;
                    }
                    if (_solids.StopsWalking(_at, next, -1))
                    {
                        for (int i = 0; i < Job.Doors.Count; i++)
                            if (!Job.IsOpen(i) && (Job.Doors[i].Center - _at).Length() < 1.2f && Job.TryUseDoor(i)) break;
                        Move(_at, off, RobberFlags.None);
                        if ((stuck += Dt) > 8) return false;
                        continue;
                    }
                    Move(_at + off * Math.Min(1, speed * Dt / left), off, RobberFlags.None);
                }
                if (Job.Over) return false;
            }
            return true;
        }

        // Finding his way

        static Vector3 Spot((int x, int z) cell) => new Vector3((cell.x + 0.5f) * Step, 0, (cell.z + 0.5f) * Step);

        /// <summary>
        /// The shortest way, through any door that opens, and over anything that's only a floor as far as he can tell. Ground floor
        /// only. Locked says which doors are locked now, for someone who knows; otherwise it's as the house was left. The test bots
        /// (Bots/) find their way with it too, and give it the tiles to keep off, which he never does.
        /// </summary>
        public static List<Vector3> Route(HouseLayout house, Vector3 start, Vector3 goal, Func<int, bool> locked = null, ICollection<Tile> avoid = null)
        {
            var plan = new BreakIn(house);
            for (int i = 0; i < plan.Doors.Count; i++)
            {
                if (locked?.Invoke(i) ?? plan.IsLocked(i)) continue;
                var state = plan.States[plan.Id(EntityKind.Door, i)];
                state.State = DoorState.Open;
                plan.Correct(EntityKind.Door, i, state);
            }
            var solids = new Solids(plan);
            var inTheWay = house.Furniture.Cast<Placed>().Concat(house.Loot.Where(l => l.Inside == null && !l.InVault))
                .Where(f => Catalog.Find(f.Id) is { } kind && !kind.Flat && !kind.OnWall && !kind.OnWindow && f.Position.Y < 1.5f)
                .Select(f => (at: f.Position, half: HouseRules.Footprint(f.Box, f.Yaw) / 2)).ToList();

            float Price((int x, int z) cell)
            {
                var p = Spot(cell);
                if (avoid != null && avoid.Any(t => HouseLayout.StoryOf(t.Center.Y) == 0 && t.Contains(p, -0.1f))) return -1;
                if (inTheWay.Any(f => MathF.Abs(p.X - f.at.X) < f.half.X + 0.2f && MathF.Abs(p.Z - f.at.Z) < f.half.Z + 0.2f)) return -1;
                // Not along the walls, if there's room.
                foreach (var side in new[] { new Vector3(0.3f, 0, 0), new Vector3(-0.3f, 0, 0), new Vector3(0, 0, 0.3f), new Vector3(0, 0, -0.3f) })
                    if (solids.StopsWalking(p, p + side, -1)) return 3;
                return 1;
            }

            var prices = new Dictionary<(int, int), float>();
            float PriceOf((int x, int z) cell) => prices.TryGetValue(cell, out float price) ? price : prices[cell] = Price(cell);
            var first = ((int)MathF.Floor(start.X / Step), (int)MathF.Floor(start.Z / Step));
            var far = new Dictionary<(int x, int z), float> { [first] = 0 };
            var before = new Dictionary<(int x, int z), (int x, int z)>();
            var open = new SortedSet<(float far, int x, int z)> { (0, first.Item1, first.Item2) };
            while (open.Count > 0)
            {
                var nearest = open.Min;
                open.Remove(nearest);
                var here = (nearest.x, nearest.z);
                var p = Spot(here);
                if (new Vector2(p.X - goal.X, p.Z - goal.Z).Length() < ArmsLength && !solids.StopsWalking(p, new Vector3(goal.X, 0, goal.Z), -1))
                {
                    var way = new List<Vector3>();
                    for (var at = here; ; at = before[at])
                    {
                        way.Add(Spot(at));
                        if (at == first) break;
                    }
                    way.Reverse();
                    return way;
                }
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        var next = (x: here.x + dx, z: here.z + dz);
                        if (next == here || next.x < From || next.z < From || next.x > To || next.z > To) continue;
                        float price = PriceOf(next);
                        if (price < 0 || solids.StopsWalking(p, Spot(next), -1)) continue;
                        if (dx != 0 && dz != 0 && (solids.StopsWalking(p, Spot((here.x + dx, here.z)), -1) || solids.StopsWalking(p, Spot((here.x, here.z + dz)), -1))) continue;
                        float total = nearest.far + price * (dx != 0 && dz != 0 ? 1.414f : 1);
                        if (avoid != null && dx != 0 && dz != 0 && (PriceOf((here.x + dx, here.z)) < 0 || PriceOf((here.x, here.z + dz)) < 0 ||
                            solids.StopsWalking(Spot((here.x + dx, here.z)), Spot(next), -1) || solids.StopsWalking(Spot((here.x, here.z + dz)), Spot(next), -1))) continue; // no clipping a trap's corner, or slipping through where walls meet
                        if (far.TryGetValue(next, out float was) && was <= total) continue;
                        if (far.ContainsKey(next)) open.Remove((was, next.x, next.z));
                        far[next] = total;
                        before[next] = here;
                        open.Add((total, next.x, next.z));
                    }
            }
            return null;
        }
    }
}
