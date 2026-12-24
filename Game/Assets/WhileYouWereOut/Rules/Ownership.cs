using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What it means for a shop to be somebody's. Money comes in while it's open, and stays in the register and the safe until they come
    /// by for it. The building and the shelves stay as they are. The back is theirs to fill with traps.
    /// </summary>
    public sealed partial class Business
    {
        /// <summary>The register holds one lot of till money, and the safe gets the rest.</summary>
        const string Till = "till_cash", Bag = "deposit_bag", Stack = "cash_stack";

        /// <summary>Days of takings before there's nowhere left to put any more.</summary>
        public const int MostDays = 5;

        public int MostTakings => PerDay * MostDays;

        readonly Func<Vector3, bool> _back;

        /// <summary>The rooms behind the shop, where nobody goes but the owner and burglars.</summary>
        public bool IsBack(Vector3 at) => _back(at);

        /// <summary>The shop with nothing in the register or the safe, which is how it's kept between break-ins.</summary>
        public HouseLayout Empty()
        {
            var house = Layout();
            house.Loot.RemoveAll(l => Catalog.IsCash(l.Id));
            house.Settle();
            return house;
        }

        /// <summary>What somebody got out of a shop, with the cash cut down to what there really was. Everything that isn't cash is as it was.</summary>
        public static List<LootDef> NoMoreCashThan(int there, IEnumerable<LootDef> stolen)
        {
            var got = new List<LootDef>();
            foreach (var l in stolen)
            {
                if (!Catalog.IsCash(l.Id) || l.Value <= there) got.Add(l);
                else if (there > 0) got.Add(new LootDef { Id = l.Id, Name = l.Name, Size = l.Size, Position = l.Position, Inside = l.Inside, Value = there });
                if (Catalog.IsCash(l.Id)) there = Math.Max(0, there - l.Value);
            }
            return got;
        }

        /// <summary>Puts the takings where a burglar would find them, as near as bags and bundles can get to it.</summary>
        public static void Stock(HouseLayout house, int takings)
        {
            house.Loot.RemoveAll(l => Catalog.IsCash(l.Id));
            void Fill(LootDef box, string id)
            {
                var kind = Catalog.Find(id);
                while (box != null && takings >= kind.Value && house.Store(box, kind)) takings -= kind.Value;
            }
            Fill(house.Loot.Find(l => l.Id == "cash_register"), Till);
            var safe = house.Loot.Find(l => l.Id == Catalog.OfficeSafe);
            Fill(safe, Bag);
            Fill(safe, Stack);
            house.Settle();
        }

        /// <summary>How long it was open between two times, in real seconds since 1970. The town's days start on the hour.</summary>
        public double OpenBetween(double from, double to)
        {
            double Until(double time)
            {
                const double hour = TownClock.DaySeconds / 24.0;
                return Math.Floor(time / TownClock.DaySeconds) * (Closes - Opens) * hour + Math.Clamp(time % TownClock.DaySeconds - Opens * hour, 0, (Closes - Opens) * hour);
            }
            return Math.Max(0, Until(to) - Until(from));
        }

        /// <summary>What's there now, if this much was there then.</summary>
        public double TakingsAt(double then, double from, double to) =>
            Math.Min(MostTakings, then + PerDay * OpenBetween(from, to) / (86400.0 * (Closes - Opens) / 24));

        static bool IsInnerDoor(EdgeKind kind) => kind is EdgeKind.Doorway or EdgeKind.Door or EdgeKind.LockedDoor or EdgeKind.SlamDoor;

        /// <summary>Why the owner can't have their shop like this, or null if they can.</summary>
        public string Refusal(HouseLayout house)
        {
            if (Opened) return NotMine(house);
            const string building = "The building stays as it is. You can swap a door in the back for another kind, and that's all.", stock = "The shelves and the stock stay where they are. Only the safe can move, as long as it's in the back.";
            var shop = Empty();
            if (house.Business != this || house.Walls != shop.Walls || house.FlatRoof != shop.FlatRoof || house.Stairs.Count > 0) return building;
            if (!new HashSet<Tile>(house.Floors.Concat(house.Pits)).SetEquals(shop.Floors.Concat(shop.Pits))) return building;
            if (!new HashSet<(Tile, bool, FenceStyle)>(house.Fences.Select(f => (f.Line.Front, f.Line.AlongX, f.Style))).SetEquals(shop.Fences.Select(f => (f.Line.Front, f.Line.AlongX, f.Style)))) return building;
            if (house.Edges.Count != shop.Edges.Count) return building;
            foreach (var edge in shop.Edges)
            {
                int i = house.Edges.FindIndex(e => e.SamePlace(edge));
                if (i < 0) return building;
                var now = house.Edges[i].Kind;
                if (now == edge.Kind || IsInnerDoor(edge.Kind) && IsInnerDoor(now)) continue;
                bool back = IsBack(edge.Center + edge.Normal * 0.5f) || IsBack(edge.Center - edge.Normal * 0.5f);
                if (!(back && edge.Kind is EdgeKind.Wall or EdgeKind.SteelWall && now is EdgeKind.Wall or EdgeKind.SteelWall)) return building;
            }

            // Where things are, to the nearest couple of centimeters.
            static string Spot(Placed p) => FormattableString.Invariant($"{p.Id} {MathF.Round(p.Position.X * 50)} {MathF.Round(p.Position.Y * 50)} {MathF.Round(p.Position.Z * 50)}");
            static IEnumerable<string> Fixed(HouseLayout h) => h.Furniture.Where(f => Catalog.Find(f.Id).Group != Dogs.Group).Cast<Placed>().Concat(h.Loot.Where(l => !l.IsSafe)).Select(Spot).OrderBy(s => s, StringComparer.Ordinal);
            if (!Fixed(house).SequenceEqual(Fixed(shop))) return stock;
            if (house.Furniture.Any(f => Catalog.Find(f.Id).Group == Dogs.Group && (f.Id != Dogs.Bed || !IsBack(f.Position)))) return "A dog bed can go in the back, and that's where the dog stays while you're open. The rest of the dog things are for home.";
            if (house.Loot.Count(l => l.IsSafe) != 1 || !IsBack(house.Loot.Find(l => l.IsSafe).Position)) return stock;

            return Traps(house).Any(t => !IsBack(t.Center)) ? "Traps and wiring go in the back. You can't go electrocuting customers." : null;
        }
    }
}
