using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Picking something up and putting it somewhere else. While it's in hand it isn't in the house, so it can't be in its own way.
    /// Nothing's saved until it's put down, and putting it back leaves everything as it was. What's on it, in it or wired to it comes along.
    /// </summary>
    public sealed partial class Builder
    {
        sealed class Lift
        {
            public Tool Tool; // puts it down
            public HouseLayout From; // the house, from before it was picked up
            public Action Settle; // called once it's down, to bring along what belongs with it
        }

        struct Found
        {
            public object Thing;
            public string Name;
            public Vector3 Center, Size;
            public float Yaw, Far;
        }

        Lift _lift;
        Tool _mover;
        float _swung; // how far the view has turned since the other button went down

        Tool MoveTool() => new Tool { Name = "Move", Tip = "Click something to pick it up, then click where it goes", Preview = ShowMovable, Use = PickUp };

        /// <summary>Leaves it where it was.</summary>
        void PutBack()
        {
            if (_lift == null) return;
            Sounds.PlayFlat("build_place");
            Pick(_mover);
        }

        void ShowMovable()
        {
            if (FindMovable() is Found found) Block(found.Center, found.Size + Vector3.one * 0.06f, Good, found.Yaw);
            else if (_onLot) Block(_point + Vector3.up * 0.04f, new Vector3(0.2f, 0.08f, 0.2f), new Color(1, 1, 1, 0.35f));
        }

        /// <summary>Whatever the mouse is really over, closest first. Walls, floors and fences don't move, since drawing new ones costs nothing.</summary>
        Found? FindMovable()
        {
            if (!_onLot) return null;
            Found? best = null;
            void Try(object thing, string name, Vector3 center, Vector3 size, float yaw, float behind = 0)
            {
                var turn = Quaternion.Inverse(Quaternion.Euler(0, yaw, 0));
                var ray = new Ray(turn * (_ray.origin - center), turn * _ray.direction);
                // Tiny things get a bit extra, so they can be pointed at.
                if (!new Bounds(Vector3.zero, Vector3.Max(size, Vector3.one * 0.2f)).IntersectRay(ray, out float far)) return;
                far += behind;
                if (best is Found found && found.Far <= far) return;
                best = new Found { Thing = thing, Name = name, Center = center, Size = size, Yaw = yaw, Far = far };
            }
            bool Here(float y) => HouseLayout.StoryOf(y) == _story;

            foreach (var thing in House.Loot.Where(l => !l.InVault && l.Inside == null).Cast<Placed>().Concat(House.Furniture).Where(t => Here(t.Position.Y)))
            {
                var kind = Catalog.Find(thing.Id);
                var middle = kind.OnWall || kind.OnWindow ? Vector3.forward * thing.Box.Z / 2 : Vector3.up * thing.Box.Y / 2;
                Try(thing, thing.Name, thing.Position.ToUnity() + Quaternion.Euler(0, thing.Yaw, 0) * middle, thing.Box.ToUnity(), thing.Yaw, kind.Flat ? 50 : 0);
            }
            foreach (var camera in House.Cameras.Where(c => c.Smashable && Here(c.Mount.Y)))
                Try(camera, "camera", camera.Mount.ToUnity() + Quaternion.Euler(0, camera.MountYaw, 0) * Vector3.forward * 0.15f, new Vector3(0.25f, 0.25f, 0.35f), camera.MountYaw);
            foreach (var gear in House.Gears.Where(g => g.Tile.Y == _story))
                Try(gear, Shop.PieceOf(gear.Kind), gear.Mount.ToUnity() + Quaternion.Euler(0, gear.Yaw, 0) * Vector3.forward * 0.05f, new Vector3(0.26f, 0.32f, 0.12f), gear.Yaw);
            foreach (var hanging in House.Hangings.Where(h => h.Tile.Y == _story))
                Try(hanging, Shop.PieceOf(hanging.Kind), MiddleOf(hanging), hanging.Kind == HangingKind.Piano ? Hanging.Piano.ToUnity() : new Vector3(0.6f, 0.4f, 0.4f), hanging.Yaw);
            if (House.HasAlarmPanel && Here(House.AlarmPanel.Y)) Try("panel", Shop.PanelOf(House), House.AlarmPanel.ToUnity(), new Vector3(0.22f, 0.28f, 0.12f), House.AlarmPanelYaw);
            foreach (var light in House.Lights.Where(l => Here(l.Y))) Try(light, "light", light.ToUnity(), Vector3.one * 0.4f, 0);
            float tall = WallsUp ? HouseLayout.StoryHeight : 1.2f;
            foreach (var edge in House.Edges.Where(e => e.Y == _story && !e.IsWall))
                // You can see right through a doorway, so anything behind it goes first.
                Try(edge, Shop.PieceOf(edge.Kind), edge.Center.ToUnity() + Vector3.up * tall / 2, new Vector3(1, tall, 0.24f), edge.AlongX ? 0 : 90, edge.Kind == EdgeKind.Doorway ? 40 : 0);
            foreach (var stairs in House.Stairs.Where(s => s.Foot.Y == _story && s.Tiles.Contains(Under)))
            {
                var tiles = stairs.Tiles.Select(t => t.Center.ToUnity()).ToList();
                // Round all of it, for a spiral that isn't in a line. (Issue 24)
                var (a, b) = (new Vector3(tiles.Min(t => t.x), 0, tiles.Min(t => t.z)), new Vector3(tiles.Max(t => t.x), 0, tiles.Max(t => t.z)));
                Try(stairs, "stairs", (a + b) / 2 + Vector3.up * 0.75f, new Vector3(b.x - a.x + 1, 1.5f, b.z - a.z + 1), 0);
            }
            if (best != null) return best;

            var tile = Under;
            string trap = House.Tripwires.Any(t => t.Tile.Equals(tile)) ? "tripwire" : new[] { "plate", "electric", "trapdoor", "snare", "pit" }.FirstOrDefault(n => TilesOf(n).Contains(tile));
            if (trap == null) return null;
            return new Found { Thing = tile, Name = trap, Center = tile.Center.ToUnity() + Vector3.up * 0.06f, Size = new Vector3(0.94f, 0.1f, 0.94f) };
        }

        List<Tile> TilesOf(string trap) => trap switch { "plate" => House.Plates, "electric" => House.ElectricFloors, "trapdoor" => House.Trapdoors, "snare" => House.Snares, _ => House.Pits };

        void PickUp()
        {
            if (FindMovable() == null) return;
            var from = House;
            House = HouseFile.Read(HouseFile.Write(from)); // a copy to work on, so there's always the old one to go back to
            if (!(FindMovable() is Found found))
            {
                House = from;
                return;
            }
            Sounds.PlayFlat("take");
            _lift = new Lift { From = from };
            var tool = _lift.Tool = found.Thing is Placed thing ? LiftItem(thing) : LiftPart(found);
            tool.Tip = "Click where it goes    " + (Turns(found) ? "R turn    " : "") + (Keys.OnPad ? Keys.PadName(GamepadButton.East) : "Right-click") + " puts it back";
            Pick(tool);
            Rebuild();
        }

        static bool Turns(Found found) => found.Thing is Placed item ? !(Catalog.Find(item.Id) is { } kind && (kind.OnWall || kind.OnWindow)) : found.Thing is Hanging || found.Thing is Stairs || found.Name == "tripwire";

        /// <summary>The tool that puts up one of these, without its price.</summary>
        Tool Same(string piece)
        {
            var usual = _groups.SelectMany(g => g.tools).First(t => t.Pieces != null && t.Pieces.Length == 1 && t.Pieces[0] == piece);
            return new Tool { Name = usual.Name, OnWalls = usual.OnWalls, Preview = usual.Preview, Use = usual.Use };
        }

        /// <summary>Anything from the catalog. What's standing on it or stored in it stays that way.</summary>
        Tool LiftItem(Placed thing)
        {
            var item = Catalog.Find(thing.Id);
            List<LootDef> loot = House.Loot.ToList();
            List<FurnitureDef> furniture = House.Furniture.ToList();
            var along = new List<Placed>();
            if (item.Surface > 0 && thing is FurnitureDef table)
                along.AddRange(loot.Where(l => !l.OnWall && !l.InVault && l.Inside == null && Mathf.Abs(l.Position.Y - table.Position.Y - item.Surface) < 0.05f && HouseRules.Covers(table, l.Position)));
            House.Loot.RemoveAll(l => l == thing || along.Contains(l) || l.Inside != null && (l.Inside == thing || along.Contains(l.Inside)));
            if (thing is FurnitureDef f) House.Furniture.Remove(f);

            _turn = Mathf.RoundToInt(Mathf.Repeat(thing.Yaw, 360) / (item.IsLoot ? 45 : 90));
            var (was, faced) = (thing.Position.ToUnity(), thing.Yaw);
            var offs = along.Select(a => (a.Position.ToUnity() - was, a.Yaw - faced)).ToList();
            void PutDown(Vector3 at, float yaw, Placed box)
            {
                Change(() =>
                {
                    // In the same places in the lists, so nothing looks changed that isn't.
                    House.Loot.Clear();
                    House.Loot.AddRange(loot);
                    House.Furniture.Clear();
                    House.Furniture.AddRange(furniture);
                    (thing.Position, thing.Yaw) = (at.ToRules(), yaw);
                    if (thing is LootDef small) small.Inside = box;
                    for (int i = 0; i < along.Count; i++)
                        (along[i].Position, along[i].Yaw) = ((at + Quaternion.Euler(0, yaw - faced, 0) * offs[i].Item1).ToRules(), Mathf.Repeat(yaw + offs[i].Item2, 360));
                });
            }
            return new Tool
            {
                Name = "Moving", Item = item, OnWalls = item.OnWall || item.OnWindow, Preview = ItemTool(item).Preview,
                Use = () =>
                {
                    if (BoxHere(item) is Placed box)
                    {
                        if (House.StoredIn(box).Count() < box.Room) PutDown(box.Position.ToUnity(), box.Yaw, box);
                    }
                    else if (PlaceFor(item, out var at, out float yaw)) PutDown(at, yaw, null);
                },
            };
        }

        /// <summary>Part of the house itself, or something built into it.</summary>
        Tool LiftPart(Found found)
        {
            switch (found.Thing)
            {
                case CameraDef camera:
                    House.Cameras.Remove(camera);
                    break;
                case Gear gear:
                    House.Gears.RemoveAll(g => g.Tile.Equals(gear.Tile));
                    if (gear.Kind == GearKind.Timer) _turn = Mathf.Max(0, Array.IndexOf(Waits, gear.Seconds));
                    Rewire(gear.Node, () => House.Gears.Last().Node);
                    break;
                case Hanging hanging:
                    House.Hangings.RemoveAll(h => h.Tile.Equals(hanging.Tile));
                    _turn = hanging.Turn;
                    Rewire(hanging.Node, () => House.Hangings.Last().Node);
                    break;
                case System.Numerics.Vector3 light:
                    House.Lights.Remove(light);
                    break;
                case Stairs stairs:
                    House.Stairs.Remove(stairs);
                    _turn = stairs.Turn;
                    _lift.Settle = () =>
                    {
                        // The floor they came up through closes, if there's a floor up there at all.
                        var hole = stairs.Open.Select(t => t.Above).Where(t => !House.Floors.Contains(t) && !House.Pits.Contains(t)).ToList();
                        if (House.Floors.Any(f => hole.Any(h => h.Y == f.Y && Mathf.Abs(h.X - f.X) + Mathf.Abs(h.Z - f.Z) == 1))) House.Floors.AddRange(hole);
                    };
                    break;
                case Edge edge:
                    LiftEdge(edge);
                    break;
                case Tile tile when found.Name == "tripwire":
                    _turn = House.Tripwires.First(t => t.Tile.Equals(tile)).AlongX ? 0 : 1;
                    House.Tripwires.RemoveAll(t => t.Tile.Equals(tile));
                    Rewire(tile, () => House.Tripwires.Last().Tile);
                    break;
                case Tile tile:
                    TilesOf(found.Name).Remove(tile);
                    if (found.Name == "pit") House.Floors.Add(tile); // the floor closes up behind it
                    Rewire(tile, () => Under);
                    return new Tool
                    {
                        Name = "Moving", Preview = ShowTile,
                        Use = () =>
                        {
                            if (!_onLot || !House.Floors.Contains(Under)) return;
                            Change(() =>
                            {
                                if (found.Name != "pit") AddTrap(Under, TilesOf(found.Name));
                                else if (House.Floors.Remove(Under)) House.Pits.Add(Under);
                            });
                        },
                    };
                default:
                    House.HasAlarmPanel = false;
                    break;
            }
            return Same(found.Name);
        }

        /// <summary>A door or a window leaves plain wall behind it, and takes its blinds along.</summary>
        void LiftEdge(Edge edge)
        {
            var old = edge.Center.ToUnity();
            var out1 = edge.Normal.ToUnity();
            AddEdge(new Edge(edge.X, edge.Z, edge.AlongX, EdgeKind.Wall, edge.Y), true);
            var blinds = House.Furniture.Where(f => Catalog.Find(f.Id).OnWindow && HouseLayout.StoryOf(f.Position.Y) == edge.Y && new Vector2(f.Position.X - old.x, f.Position.Z - old.z).magnitude < 0.25f).ToList();
            House.Furniture.RemoveAll(blinds.Contains);
            if (edge.Kind == EdgeKind.SlamDoor) Rewire(Node.Of(edge), () => NearestEdge(EdgeKind.SlamDoor, out var now) ? Node.Of(now) : default);
            if (blinds.Count == 0) return;
            _lift.Settle = () =>
            {
                NearestEdge(edge.Kind, out var now);
                foreach (var f in blinds)
                {
                    var way = now.Normal.ToUnity() * (Vector3.Dot(f.Position.ToUnity() - old, out1) < 0 ? -1 : 1);
                    bool Indoors(Vector3 side) => House.Rooms.Contains(Tile.At((now.Center.ToUnity() + side * 0.4f).ToRules()));
                    if (!Indoors(way) && Indoors(-way)) way = -way;
                    f.Position = (now.Center.ToUnity() + way * 0.1f + Vector3.up * MountHeight).ToRules();
                    f.Yaw = Mathf.Repeat(Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 360);
                    House.Furniture.Add(f);
                }
            };
        }

        /// <summary>Takes the wires off something, and puts them back on wherever it ends up.</summary>
        void Rewire(Node old, Func<Node> where)
        {
            var wires = House.Wires.Where(w => w.From.Equals(old) || w.To.Equals(old)).ToList();
            House.Wires.RemoveAll(wires.Contains);
            _lift.Settle = () =>
            {
                var now = where();
                foreach (var w in wires) House.Wires.Add(new Wire(w.From.Equals(old) ? now : w.From, w.To.Equals(old) ? now : w.To));
            };
        }

        /// <summary>The other button puts it back, unless it was held to turn the view.</summary>
        void HearPutBack()
        {
            if (_lift == null) return;
            if (Keys.OnPad && Keys.OtherClick && _aiming == null) PutBack();
            if (Mouse.current == null) return;
            if (Mouse.current.rightButton.wasPressedThisFrame) _swung = _aiming != null ? 99 : 0;
            else if (Mouse.current.rightButton.isPressed) _swung += Mouse.current.delta.ReadValue().magnitude;
            else if (Mouse.current.rightButton.wasReleasedThisFrame && _swung < 6) PutBack();
        }
    }
}
