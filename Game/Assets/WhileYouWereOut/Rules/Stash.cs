using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Finds somewhere in a house for what its owner stole. It goes on the ground floor where it shows through a window, if it can, so
    /// that whoever's looking for their TV has a chance of seeing it.
    /// </summary>
    public static class Stash
    {
        const float Gap = 0.12f, ClearOfDoors = 1.1f, HangsAt = 1.5f;

        /// <summary>Puts them in, and says what each one became. Null is one there wasn't room for. The same ones always go in the same places.</summary>
        public static List<LootDef> Put(HouseLayout house, IEnumerable<string> items)
        {
            var seen = Outside.FloorSeen(house);
            var enclosed = house.Enclosed();
            var traps = new HashSet<Tile>(house.Plates.Concat(house.ElectricFloors).Concat(house.Trapdoors).Concat(house.Pits).Concat(house.Tripwires.Select(t => t.Tile)).Concat(house.Snares));
            var ways = house.Edges.Where(e => e.Y == 0 && !e.IsWall).Select(e => e.Center).Concat(house.Stairs.Where(s => s.Foot.Y == 0).SelectMany(s => s.Tiles).Select(t => t.Center)).ToList();
            float ToWindow(Vector3 p) => house.Edges.Where(e => e.Y == 0 && e.Kind == EdgeKind.Window).Select(e => (e.Center - p).Length()).DefaultIfEmpty(0).Min();

            var floor = (from t in house.Floors where t.Y == 0 && enclosed.Contains(t) && !traps.Contains(t)
                         from i in new[] { 0.25f, 0.75f } from j in new[] { 0.25f, 0.75f }
                         let p = new Vector3(t.X + i, 0, t.Z + j)
                         where ways.All(w => new Vector2(w.X - p.X, w.Z - p.Z).Length() > ClearOfDoors)
                         orderby p.X, p.Z
                         select (at: p, isSeen: seen.Contains(t), far: ToWindow(p))).ToList();
            var walls = (from e in house.Edges where e.Y == 0 && e.Kind == EdgeKind.Wall
                         from n in new[] { e.Normal, -e.Normal }
                         let inside = Tile.At(e.Center + n * 0.5f + Vector3.UnitY * 0.1f)
                         where enclosed.Contains(inside)
                         let at = e.Center + n * 0.1f + Vector3.UnitY * HangsAt
                         where !house.HasAlarmPanel || (at - house.AlarmPanel).Length() > 0.9f
                         where house.Gears.All(g => (at - g.Mount).Length() > 0.9f) && house.Cameras.All(c => (at - c.Mount).Length() > 0.9f)
                         orderby seen.Contains(inside) ? 0 : 1, ToWindow(e.Center), at.X, at.Z
                         select (at, yaw: (MathF.Atan2(n.X, n.Z) * 180 / MathF.PI + 360) % 360)).ToList();

            var put = new List<LootDef>();
            foreach (string id in items)
            {
                put.Add(null);
                if (Catalog.Find(id) is not { IsLoot: true } kind) continue;
                if (kind.OnWall)
                {
                    foreach (var (at, yaw) in walls)
                    {
                        // As wide as it is, so it isn't half over a window or in front of a bookcase.
                        var side = new Vector3(MathF.Abs(MathF.Cos(yaw * MathF.PI / 180)), 0, MathF.Abs(MathF.Sin(yaw * MathF.PI / 180))) * (kind.Box.X / 2 - 0.02f);
                        if (!new[] { at - side, at + side }.All(p => HouseRules.TryGetEdgeBehind(house, p, yaw, EdgeKind.Wall, out _))) continue;
                        if (house.Furniture.Cast<Placed>().Concat(house.Loot).Any(f => (Catalog.Find(f.Id)?.OnWall == true || f.Position.Y + f.Box.Y > 1) && (f.Position - at) is var off && MathF.Abs(off.Y) < 1.7f &&
                            new Vector2(off.X, off.Z).Length() < (f.Box.X + kind.Box.X) / 2 + 0.2f)) continue;
                        kind.Place(house, at, yaw);
                        put[put.Count - 1] = house.Loot[house.Loot.Count - 1];
                        break;
                    }
                    continue;
                }
                // From the sidewalk, the sill hides the floor right behind it. Small things show better farther in.
                float best = kind.Box.Y < 0.7f ? 3 : 1;
                foreach (var (at, _, _) in floor.OrderBy(f => f.isSeen ? 0 : 1).ThenBy(f => MathF.Abs(f.far - best)))
                {
                    if (HouseRules.WhyNotFit(house, kind.Box + new Vector3(Gap, 0, Gap), at, 0) != null) continue;
                    if (house.Loot.Any(l => !l.InVault && l.Inside == null && !l.OnWall && HouseLayout.StoryOf(l.Position.Y) == 0 && Overlaps(l, at, kind.Box))) continue;
                    kind.Place(house, at, 0);
                    put[put.Count - 1] = house.Loot[house.Loot.Count - 1];
                    break;
                }
            }
            return put;
        }

        static bool Overlaps(LootDef l, Vector3 at, Vector3 box)
        {
            var (mine, other) = (HouseRules.Footprint(box, 0), HouseRules.Footprint(l.Box, l.Yaw));
            return MathF.Abs(l.Position.X - at.X) < mine.X + other.X + Gap && MathF.Abs(l.Position.Z - at.Z) < mine.Z + other.Z + Gap;
        }
    }
}
