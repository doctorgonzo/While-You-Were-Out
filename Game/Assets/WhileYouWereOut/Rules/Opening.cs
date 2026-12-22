using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// A shop somebody built themselves, on a lot that could have had a house. Nothing about it is known ahead of time, so where the
    /// clerk stands, what's the back, and where the sign hangs all come from what was built. It's worked out from the file and nothing
    /// else, so a server and a game agree about it.
    /// </summary>
    public sealed partial class Business
    {
        /// <summary>Things on the shop floor for people to buy, and square meters for them to stand about in.</summary>
        public const int FewestGoods = 4, LeastRoom = 10;

        const string Register = "cash_register";

        /// <summary>Built by whoever owns it, and not one of the bank's.</summary>
        public readonly bool Opened;

        /// <summary>What the bank wants before you can put up one of your own.</summary>
        public int License => Id switch { "grocery" => 2500, "gas" => 4000, _ => 3000 };

        /// <summary>What counts as something to buy here.</summary>
        IReadOnlyList<string> Goods => _goods ?? Id switch
        {
            "grocery" => new[] { "grocery_shelf_double", "grocery_shelf_wall", "grocery_endcap_sale", "produce_bin", "freezer_chest", "cooler_wall" },
            "gas" => new[] { "snack_rack", "cooler_wall", "coffee_station", "cigarette_rack", "freezer_chest", "grocery_shelf_wall", "grocery_shelf_double" },
            _ => new[] { "flat_grill", "deep_fryer", "soda_fountain", "condiment_station", "booth_seat" },
        };

        string GoodsAre => _goodsAre ?? Id switch
        {
            "grocery" => "shelves, coolers, freezers, bins or sale displays",
            "gas" => "shelves, snack racks, coolers, or a coffee machine",
            _ => "grills, fryers, soda fountains, condiments or booths",
        };

        public static bool IsCounter(string id) => id is "checkout_counter" or "store_counter" or "fastfood_counter" or "bank_teller_counter" or "plexi_counter" or "pharmacy_counter"
            or "arcade_prize_counter" or "counter_with_stools";

        readonly HashSet<Tile> _indoors = new HashSet<Tile>(), _floor = new HashSet<Tile>(); // the second is where customers go
        readonly FurnitureDef _counter;
        readonly string _trouble;

        /// <summary>This one, the way somebody's built it. With nothing built yet, it's just the kind of shop it's going to be.</summary>
        public Business BuiltAs(HouseLayout house) => new Business(this, house);

        /// <summary>One of the bank's, built by hand, with everything else worked out from the building the way it is for anybody's.</summary>
        static Business Bank(Business kind) => new Business(kind, kind._build(), false);

        /// <summary>The same shop again after its building has changed, or itself if that can't happen.</summary>
        public Business After(HouseLayout house) => Opened ? BuiltAs(house) : this;

        Business(Business kind, HouseLayout house, bool opened = true)
        {
            (Id, Name, PerDay, Opens, Closes, Opened, Front) = (kind.Id, kind.Name, kind.PerDay, kind.Opens, kind.Closes, opened, -1);
            (Price, _sign, _awning, _goods, _goodsAre, _build, _dress) = (kind.Price, kind._sign, kind._awning, kind._goods, kind._goodsAre, kind._build, kind._dress);
            if (opened) _layout = () => new HouseLayout { Business = new Business(kind, new HouseLayout()) };
            else _layout = () =>
            {
                var built = kind._build();
                built.Business = this;
                return built;
            };
            _back = at => _indoors.Contains(Tile.At(at)) && !_floor.Contains(Tile.At(at));
            _forStaff = at => IsBack(at) || _counter != null && IsBehind(_counter, at);
            var outside = new List<(string, Vector3, float)>();
            Outside = outside;

            bool hasDoor = house.TryGetFrontDoor(out var door, out var outward);
            if (!hasDoor || outward.Z > -0.5f)
            {
                _trouble = hasDoor ? "The front door has to face the street, so people can find it." : null; // the rules for houses cover having none
                return;
            }
            Front = door.Z;
            bool IsClear(float x, float z) => !house.Rooms.Contains(Tile.At(new Vector3(x, 0, z)));
            float middle = door.X + 0.5f;
            outside.Add((_sign, new Vector3(middle, 3.05f, Front - 0.12f), 180));
            void Put(string model, float x, float z, float yaw)
            {
                if (x > 0.4f && x < HouseLayout.LotSize - 0.4f && IsClear(x, z)) outside.Add((model, new Vector3(x, 0, z), yaw));
            }
            Put("trash_can", middle - 2.5f, Front - 0.6f, 180);
            if (Id == "grocery")
            {
                Put("shopping_cart", middle + 3.6f, Front - 0.9f, 90);
                Put("shopping_cart", middle + 3.6f, Front - 1.7f, 94);
            }
            else if (Id == "gas")
            {
                if (HasForecourt(house)) outside.AddRange(Gas.Outside.Where(o => o.model is "gas_canopy" or "pump_island" or "gas_pump"));
                outside.Add(("gas_price_sign", new Vector3(0.6f, 0, -1.6f), 90));
                Put("ice_chest", middle + 3.2f, Front - 0.6f, 180);
            }
            else if (Id == "buzzys") outside.Add(("buzzys_pole_sign", new Vector3(1.6f, 0, -1.7f), 180));
            else Dress(house, middle, outside, Put);

            // Customers go wherever they can get to without a door in the way.
            _indoors.UnionWith(house.Enclosed());
            var walls = new HashSet<(int, int, bool)>(house.Edges.Where(e => e.Y == 0).Select(e => (e.X, e.Z, e.AlongX)));
            bool IsShut(Tile a, Tile b) => walls.Contains((Math.Max(a.X, b.X), Math.Max(a.Z, b.Z), a.X == b.X));
            var next = new Stack<Tile>();
            void Reach(Tile t)
            {
                if (_indoors.Contains(t) && _floor.Add(t)) next.Push(t);
            }
            Reach(door.Front);
            while (next.Count > 0)
            {
                var t = next.Pop();
                foreach (var n in new[] { new Tile(t.X - 1, t.Z), new Tile(t.X + 1, t.Z), new Tile(t.X, t.Z - 1), new Tile(t.X, t.Z + 1) })
                    if (!IsShut(t, n)) Reach(n);
            }

            // Then everything that's standing about on it, on a grid as fine as a person.
            var things = house.Furniture.Cast<Placed>().Concat(house.Loot.Where(l => l.Inside == null && !l.InVault)).Where(p => p.Position.Y < 0.3f && Catalog.Find(p.Id) is { OnWall: false, OnWindow: false, Flat: false }).ToList();
            static Vector3 Middle((int x, int z) c) => new Vector3(c.x * 0.5f + 0.25f, 0, c.z * 0.5f + 0.25f);
            bool IsOpen((int x, int z) c) => _floor.Contains(Tile.At(Middle(c))) && !things.Any(t => Covers(t, Middle(c), Body));
            var open = new HashSet<(int x, int z)>(Enumerable.Range(0, HouseLayout.LotSize * 2).SelectMany(z => Enumerable.Range(0, HouseLayout.LotSize * 2).Select(x => (x, z))).Where(IsOpen));
            Dictionary<(int, int), (int steps, (int, int) from)> Walk(Vector3 from)
            {
                var found = new Dictionary<(int, int), (int, (int, int))>();
                var home = Tile.At(from);
                var line = new Queue<(int x, int z)>();
                foreach (var c in open.Where(c => Flat(Middle(c) - from) < 0.75f && Tile.At(Middle(c)) is var t && (t.Equals(home) || t.X == home.X != (t.Z == home.Z) && !IsShut(t, home))).OrderBy(c => Flat(Middle(c) - from)).ThenBy(c => c.z).ThenBy(c => c.x).Take(1))
                {
                    found[c] = (0, c);
                    line.Enqueue(c);
                }
                while (line.Count > 0)
                {
                    var c = line.Dequeue();
                    foreach (var n in new[] { (x: c.x - 1, c.z), (x: c.x + 1, c.z), (c.x, z: c.z - 1), (c.x, z: c.z + 1) })
                    {
                        if (!open.Contains(n) || found.ContainsKey(n)) continue;
                        Tile a = Tile.At(Middle(c)), b = Tile.At(Middle(n));
                        if (!a.Equals(b) && IsShut(a, b)) continue;
                        found[n] = (found[c].Item1 + 1, c);
                        line.Enqueue(n);
                    }
                }
                return found;
            }

            var register = house.Loot.Find(l => l.Id == Register && l.Inside == null && CounterUnder(house, l) != null);
            _counter = register == null ? null : CounterUnder(house, register);
            if (_counter == null)
            {
                _trouble = "There's nowhere to pay. Put a counter on the ground floor, where people come in, and a cash register on top of it. Both are under Shop fittings.";
                return;
            }
            var ahead = HouseLayout.Facing(_counter.Yaw);
            var side = new Vector3(ahead.Z, 0, -ahead.X);
            var beside = _counter.Position + side * Math.Clamp(Vector3.Dot(register.Position - _counter.Position, side), 0.3f - _counter.Box.X / 2, _counter.Box.X / 2 - 0.3f);
            Vector3 post = beside - ahead * (_counter.Box.Z / 2 + 0.45f), till = beside + ahead * (_counter.Box.Z / 2 + 0.45f);
            if (!_floor.Contains(Tile.At(post)) || things.Any(t => Covers(t, post, 0.2f)))
            {
                _trouble = "Nobody can stand behind the register. Leave most of a meter behind the counter, on the side away from the customers. It may be the wrong way around: move it, and press R.";
                return;
            }
            var customers = Walk(door.Center + new Vector3(0, 0, 0.5f));
            int room = customers.Keys.Count(c => !IsBehind(_counter, Middle(c))) / 4;
            var goods = house.Furniture.Where(f => Goods.Contains(f.Id) && f.Position.Y < 0.3f && _floor.Contains(Tile.At(f.Position))).ToList();
            var safe = house.Loot.Find(l => l.Id == Catalog.OfficeSafe);
            int StepsTo(Vector3 at) => customers.Where(c => Flat(Middle(c.Key) - at) < 0.75f).Select(c => c.Value.steps).DefaultIfEmpty(int.MaxValue).Min();
            if (StepsTo(till) == int.MaxValue) _trouble = "Nobody can get from the front door to the register. Clear a way to the front of the counter.";
            else if (StepsTo(post) < StepsTo(till)) _trouble = "The counter's the wrong way around, so customers come in behind it. Move it, and press R to turn it.";
            else if (room < LeastRoom) _trouble = $"There's no room for customers. They have {room} square meters to walk around in, and it takes {LeastRoom}.";
            else if (goods.Count < FewestGoods) _trouble = $"There isn't enough to buy. It has {goods.Count} of the {FewestGoods} things it needs out front: {GoodsAre}.";
            else if (safe == null) _trouble = "There's no safe for the takings. Put an office safe in a room in the back. It's under Shop fittings.";
            else if (!IsBack(safe.Position)) _trouble = "The safe's out where the customers are. Put it in a room in the back, behind a door or a doorway.";
            else if (Id == "gas" && !HasForecourt(house)) _trouble = "There's no room for the pumps. Keep the shop at least 7 meters back from the street.";
            else if (Traps(house).Any(t => !IsBack(t.Center))) _trouble = "There are traps or wiring out where the customers are. They go in the back. You can't go electrocuting customers.";

            // Now and then they leave the register, and go and see to whatever's furthest off.
            var ways = Walk(post);
            var path = new List<Vector3> { post };
            float toward = _counter.Yaw;
            if (ways.Count > 0)
            {
                (int x, int z) stop = default;
                int far = 3;
                foreach (var f in goods)
                    foreach (var c in ways.Keys.Where(c => Flat(Middle(c) - f.Position) < MathF.Max(f.Box.X, f.Box.Z) / 2 + 0.6f).OrderBy(c => ways[c].steps).ThenBy(c => c.Item2).ThenBy(c => c.Item1).Take(1))
                        if (ways[c].steps > far && ways[c].steps < 50) (far, stop, toward) = (ways[c].steps, c, HouseLayout.YawOf(f.Position - Middle(c)));
                if (far > 3)
                {
                    var back = new List<Vector3>();
                    for (var c = stop; ; c = ways[c].from)
                    {
                        back.Add(Middle(c));
                        if (ways[c].steps == 0) break;
                    }
                    back.Reverse();
                    for (int i = 0; i < back.Count; i++)
                        if (i == 0 || i == back.Count - 1 || Flat(back[i] - back[i - 1] - (back[i + 1] - back[i])) > 0.01f) path.Add(back[i]); // only the corners
                }
            }
            Faces = _counter.Yaw;
            Shift = path.Count == 1 ? new Shift(path.ToArray(), (0, Faces, 12), (0, Faces + 70, 6), (0, Faces - 70, 6))
                : new Shift(path.ToArray(), (0, Faces, 12), (0, Faces + 70, 6), (path.Count - 1, toward, 14));
        }

        const float Body = 0.22f;

        static float Flat(Vector3 v) => new Vector2(v.X, v.Z).Length();

        /// <summary>The pumps go where they go at the other gas station.</summary>
        static bool HasForecourt(HouseLayout house) => !house.Rooms.Any(t => t.Z < 7 && t.X >= 3 && t.X <= 12);

        static bool Covers(Placed thing, Vector3 at, float room)
        {
            var ahead = HouseLayout.Facing(thing.Yaw);
            var way = at - thing.Position;
            return MathF.Abs(way.X * ahead.Z - way.Z * ahead.X) < thing.Box.X / 2 + room && MathF.Abs(way.X * ahead.X + way.Z * ahead.Z) < thing.Box.Z / 2 + room;
        }

        static FurnitureDef CounterUnder(HouseLayout house, LootDef register) =>
            register.Position.Y > 0.5f && register.Position.Y < 1.5f ? house.Furniture.Find(f => IsCounter(f.Id) && f.Position.Y < 0.3f && Covers(f, register.Position, 0)) : null;

        /// <summary>The strip of floor on the staff side of a counter.</summary>
        static bool IsBehind(FurnitureDef counter, Vector3 at)
        {
            var ahead = HouseLayout.Facing(counter.Yaw);
            var way = at - counter.Position;
            float behind = -(way.X * ahead.X + way.Z * ahead.Z);
            return at.Y < HouseLayout.StoryHeight / 2 && behind > 0 && behind < counter.Box.Z / 2 + 1.2f && MathF.Abs(way.X * ahead.Z - way.Z * ahead.X) < counter.Box.X / 2 + 0.2f;
        }

        static IEnumerable<Tile> Traps(HouseLayout house) => house.Pits.Concat(house.Plates).Concat(house.ElectricFloors).Concat(house.Trapdoors).Concat(house.Tripwires.Select(t => t.Tile)).Concat(house.Snares).Concat(house.Gears.Select(g => g.Tile)).Concat(house.Hangings.Select(h => h.Tile));

        /// <summary>The next thing that has to be put right before this one can open, or null.</summary>
        public string Trouble(HouseLayout house) => After(house)._trouble;

        /// <summary>Why a shop that was opened can't have come from the game.</summary>
        string NotMine(HouseLayout house)
        {
            if (house.Business is not { Opened: true } || house.Business.Id != Id) return $"This lot's for a {Name}.";
            if (house.Furniture.Any(f => f.Id == Catalog.Vault)) return "Your vault's at home. A shop has an office safe.";
            if (house.Loot.Any(l => Catalog.IsCash(l.Id))) return "The money in a shop comes from the customers.";
            return house.Loot.Any(l => l.Inside is LootDef { StaysPut: true } || l.Inside?.Id == Register) ? "The register and the safe are for the takings. Put that somewhere else." : null;
        }
    }
}
