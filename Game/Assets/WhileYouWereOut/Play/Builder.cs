using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Build mode: looks down at one story at a time, and changes the house with whichever tool is picked.
    /// Every change is saved at once, and can be undone.
    /// </summary>
    public sealed partial class Builder : MonoBehaviour
    {
        public enum Wish { None, Prove, Rob, Outside, Inside }

        const int Slots = 5;
        const float PanelWidth = 150, RowHeight = 25;
        const float MountHeight = 1.5f, CameraHeight = 2.45f, LightHeight = 2.4f;
        static readonly Color Good = new Color(0.3f, 1f, 0.45f, 0.35f), Wrong = new Color(1f, 0.25f, 0.2f, 0.45f);

        /// <summary>What a tool does while the mouse moves and when it's clicked or let go.</summary>
        sealed class Tool
        {
            public string Name, Tip;
            public string[] Pieces; // what it puts up, for the price
            public bool OnWalls; // goes on a wall, so the walls have to be up
            public bool InYard; // reaches past the lot, as far as a fence can go
            public bool Drags; // acts on release, over everything dragged across
            public Catalog Item;
            public Action Preview, Use;
            public Action Now; // changes the whole house as soon as it's picked
            public Func<bool> On;
        }

        struct Button
        {
            public Rect Area;
            public string Label;
            public bool On, Faded;
            public bool Keeps; // can be pressed with something in hand
            public Action Press;
        }

        readonly List<(string name, Tool[] tools)> _groups = new List<(string, Tool[])>();
        readonly List<Button> _buttons = new List<Button>();
        readonly Stack<string> _undo = new Stack<string>(), _redo = new Stack<string>();
        List<string> _problems = new List<string>();
        List<Tile> _floating = new List<Tile>();
        string _why; // what's wrong with the spot under the mouse
        HashSet<Tile> _enclosed = new HashSet<Tile>();
        Camera _eyes;
        Mesh _cube;
        HouseView _view;
        GameObject _ghost;
        Tool _tool;
        int _group, _story, _slot, _turn, _wokeOn;
        bool _tallWalls, _dragging;
        float _yaw, _pitch = 62, _distance = 19;
        Vector3 _pivot = new Vector3(8, 0, 7), _point, _dragFrom;
        Ray _ray; // from your eyes through the mouse
        bool _onLot, _canGoIn;
        Node? _wireFrom;
        CameraDef _aiming;
        MoneyScreen _money;
        string _sorry;
        float _sorryUntil;
        bool _isGood; // what it's saying is good news
        OnlineHouse _home; // where the house is kept, or null for the slots on this computer

        public HouseLayout House { get; private set; }
        public Wish Wants { get; private set; }

        public static Builder Open(OnlineHouse home = null)
        {
            var builder = new GameObject("Builder").AddComponent<Builder>();
            builder._home = home;
            builder.Setup();
            return builder;
        }

        void Setup()
        {
            _eyes = new GameObject("Builder's eyes").AddComponent<Camera>();
            _eyes.transform.SetParent(transform, false);
            _eyes.gameObject.AddComponent<AudioListener>();
            _eyes.fieldOfView = 45;
            _eyes.clearFlags = CameraClearFlags.SolidColor;
            _eyes.backgroundColor = new Color(0.45f, 0.58f, 0.68f);
            _cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            bool opened = _home?.AtShop == true && _home.House?.Business?.Opened == true; // one you build from nothing
            if (_home?.AtShop == true && !opened) MakeShopTools();
            else MakeTools(opened);
            _mover = MoveTool();
            _group = _home?.AtShop == true ? 0 : 1; // past the ready-made houses
            Pick(_groups[_group].tools[0]);
            if (_home == null)
            {
                LoadSlot(Mathf.Clamp(PlayerPrefs.GetInt("Slot", 0), 0, Slots - 1));
                return;
            }
            House = _home.House;
            Rebuild();
        }

        void OnEnable() => _wokeOn = Time.frameCount;

        void OnDestroy()
        {
            if (_view) Destroy(_view.gameObject);
            if (_ghost) Destroy(_ghost);
            if (_money) Destroy(_money.gameObject);
        }

        // Saving

        static string PathOf(int slot) => Path.Combine(Application.persistentDataPath, $"house-{slot + 1}.txt");

        void LoadSlot(int slot)
        {
            _slot = slot;
            PlayerPrefs.SetInt("Slot", slot);
            _undo.Clear();
            _redo.Clear();
            House = ReadSlot(slot);
            _story = 0;
            Rebuild();
        }

        /// <summary>The house you were last working on.</summary>
        public static bool NothingSaved => Enumerable.Range(0, Slots).All(i => !File.Exists(PathOf(i)));

        /// <summary>Puts up one of the ready-made houses for somebody with an empty lot, if they can pay for it.</summary>
        public void GiveStarter()
        {
            if (_home == null ? !NothingSaved : House.Floors.Count > 0) return;
            if (_home == null) House = new HouseLayout();
            Change(() =>
            {
                House = HouseFile.Read(HouseFile.Write(StandIns.Starters[0].house));
                House.Gears.Add(new Gear(GearKind.Breaker, new Tile(8, 9), 3)); // cameras need one, and nobody would know that yet
            });
            _undo.Clear();
            _sorryUntil = 0;
        }

        public static HouseLayout Current() => ReadSlot(Mathf.Clamp(PlayerPrefs.GetInt("Slot", 0), 0, Slots - 1));

        static HouseLayout ReadSlot(int slot)
        {
            string path = PathOf(slot);
            if (File.Exists(path))
            {
                try
                {
                    return HouseFile.Read(File.ReadAllText(path));
                }
                catch (Exception e) when (e is FormatException || e is OverflowException || e is IOException)
                {
                    // Set it aside instead of saving over it.
                    Debug.LogWarning($"Couldn't read {path}: {e.Message}");
                    File.Copy(path, path + ".broken", true);
                }
            }
            // The first slot starts with the example house, and the rest with an empty lot.
            return slot == 0 ? DemoHouse.Create() : new HouseLayout();
        }

        public void Save()
        {
            if (_home != null)
            {
                _home.Save(House);
                return;
            }
            Keep(_slot, House);
        }

        /// <summary>Saves the house you were last working on, when there's no server to do it.</summary>
        public static void Keep(HouseLayout house) => Keep(Mathf.Clamp(PlayerPrefs.GetInt("Slot", 0), 0, Slots - 1), house);

        static void Keep(int slot, HouseLayout house)
        {
            // Written beside the old file and swapped in, so a crash can't leave half a house.
            string path = PathOf(slot), fresh = path + ".new";
            File.WriteAllText(fresh, HouseFile.Write(house));
            if (File.Exists(path)) File.Replace(fresh, path, null);
            else File.Move(fresh, path);
        }

        public void MarkProved()
        {
            House.Proved = true;
            Save();
        }

        // Changing the house

        void Change(Action edit)
        {
            string before = HouseFile.Write(_lift?.From ?? House);
            edit();
            _lift?.Settle?.Invoke();
            HouseRules.Tidy(House);
            bool wasProved = House.Proved;
            House.Proved = false;
            string after = HouseFile.Write(House), old = before.Replace("proved\n", "");
            bool same = after == old;
            string no = same ? null : House.Business?.Refusal(House);
            if (!same && no == null && HouseRules.CamerasAreDead(House))
            {
                // A house from before this rule can still be changed, as long as it doesn't get any worse.
                var had = HouseFile.Read(before);
                if (!HouseRules.CamerasAreDead(had) || House.Cameras.Count > had.Cameras.Count) no = "The cameras need the breaker box. Take them out first, or move it instead";
            }
            if (no != null) (_sorry, _sorryUntil, _isGood) = (no, Time.unscaledTime + 4, false);
            if (same || no != null || !Pay(HouseFile.Read(before), House))
            {
                if (!same) Sounds.PlayFlat("ui_denied");
                if (_lift != null) PutBack();
                else House = HouseFile.Read(before);
                return;
            }
            Sounds.PlayFlat(_lift != null ? "build_place" : SoundOf(HouseFile.Read(before), House));
            if (_lift != null)
            {
                _lift = null;
                Pick(_mover);
            }
            House.Proved = wasProved && HouseFile.WithoutLook(after) == HouseFile.WithoutLook(old); // only repainted
            _undo.Push(before);
            _redo.Clear();
            Save();
            Rebuild();
        }

        void Step(Stack<string> from, Stack<string> to)
        {
            if (from.Count == 0) return;
            var house = HouseFile.Read(from.Peek());
            if (!Pay(House, house)) return;
            from.Pop();
            to.Push(HouseFile.Write(House));
            Sounds.PlayFlat(SoundOf(House, house));
            House = house;
            Save();
            Rebuild();
        }

        static string SoundOf(HouseLayout before, HouseLayout after)
        {
            int Walls(HouseLayout h) => h.Floors.Count + h.Edges.Count + h.Fences.Count + h.Stairs.Count + h.Pits.Count;
            int Things(HouseLayout h) => Shop.Count(h).Values.Sum();
            int walls = Walls(after) - Walls(before), things = Things(after) - Things(before);
            if (walls == 0 && things == 0 && after.Wires.Count != before.Wires.Count) return "build_wire";
            return walls > 0 ? "build_wall" : walls < 0 || things < 0 ? "build_remove" : "build_place";
        }

        /// <summary>Online, new things cost money. Says so and returns false if there isn't enough.</summary>
        bool Pay(HouseLayout before, HouseLayout after)
        {
            if (_home == null) return true;
            int Kept() => _home.Purse.Storage.Values.Sum();
            int kept = Kept();
            bool paid = _home.Purse.TryRebuild(Shop.Count(before), Shop.Count(after), out int bill);
            _isGood = paid;
            string back = bill < 0 ? $"You got ${-bill:n0} back" : "";
            if (paid && Kept() > kept) back += (back == "" ? "It" : ". What") + " wasn't bought" + (back == "" ? ", so it's" : " is") + " in storage";
            _sorry = paid ? back : $"That comes to ${bill:n0}, and you have ${_home.Purse.Cash:n0}";
            _sorryUntil = _sorry == "" ? 0 : Time.unscaledTime + 3;
            return paid;
        }

        /// <summary>What the tool in hand costs, and how many are already paid for.</summary>
        string PriceTag()
        {
            if (_home == null || _tool.Pieces == null) return "";
            return "    " + string.Join(", ", _tool.Pieces.Select(p => $"{Shop.NameOf(p)} ${Shop.PriceOf(p):n0}" + (_home.Purse.Stored(p) > 0 ? $" ({_home.Purse.Stored(p)} in storage)" : "")));
        }

        void Rebuild()
        {
            _wireFrom = null;
            _aiming = null;
            _problems = HouseRules.Problems(House);
            _floating = HouseRules.Floating(House);
            _enclosed = House.Enclosed();
            _canGoIn = House.Business == null && Homebody.CanLive(House);
            if (_view) Destroy(_view.gameObject);
            var breakIn = new BreakIn(House);
            _view = HouseView.Build(breakIn, _story, _builtUp = WallsUp);
            _view.Show(breakIn.States);
            _view.Settle();
            _view.HideOtherStories();
            if (House.DogHome is not { } home || HouseLayout.StoryOf(home.Position.Y) != _story) return;
            // It sits by its bed, so there's something to pick a color by.
            _view.DogIsMuted = true;
            var beside = home.Position + HouseLayout.Facing(home.Yaw) * (home.Box.Z / 2 + 0.45f);
            _view.ShowDog(new EntityState { Position = beside, Yaw = home.Yaw, State = (int)DogMode.Sitting }, 0);
        }

        void GoTo(int story)
        {
            story = Mathf.Clamp(story, 0, HouseLayout.MaxStories - 1);
            if (story == _story) return;
            _story = story;
            _dragging = false;
            Rebuild();
        }

        // Tools

        void Pick(Tool tool)
        {
            bool puttingBack = _lift != null && tool != _lift.Tool;
            if (puttingBack)
            {
                House = _lift.From;
                _lift = null;
            }
            _tool = tool;
            _dragging = false;
            _wireFrom = null;
            _aiming = null;
            if (_ghost) Destroy(_ghost);
            _ghost = tool.Item == null ? null : HouseView.Ghost(tool.Item.Model);
            if (_view && (puttingBack || WallsUp != _builtUp)) Rebuild();
        }

        /// <summary>You can't hang something on a wall that's been cut off at the knees.</summary>
        bool WallsUp => _tallWalls || _tool != null && _tool.OnWalls;
        bool _builtUp;

        void MakeTools(bool shop)
        {
            if (!shop) _groups.Add(("Ready-made", StandIns.Starters.Select(s => LookTool($"{s.name}  ${Shop.Count(s.house).Sum(p => p.Value * Shop.PriceOf(p.Key)):n0}", () => false, () =>
            {
                House = HouseFile.Read(HouseFile.Write(s.house));
                _story = 0;
            })).Append(EraseTool()).ToArray()));
            _groups.Add(("Building", new[]
            {
                new Tool { Name = "Room", Pieces = new[] { "floor", "wall" }, Tip = "Drag out a room: floor, with walls around it", Drags = true, Preview = ShowTiles, Use = () => { AddFloor(); AddWallsAround(); } },
                new Tool { Name = "Floor", Pieces = new[] { "floor" }, Tip = "Drag out some floor", Drags = true, Preview = ShowTiles, Use = AddFloor },
                new Tool { Name = "Wall", Pieces = new[] { "wall" }, Tip = "Drag along the grid lines", Drags = true, Preview = ShowWalls, Use = () => { foreach (var e in DraggedWalls()) AddEdge(e, false); } },
                new Tool { Name = "Steel wall", Pieces = new[] { "steel_wall" }, Tip = "Drag along the grid lines. Looks like any wall, until somebody tries to saw through it", Drags = true, Preview = ShowWalls,
                    Use = () => { foreach (var e in DraggedWalls().ToList()) if (!House.Edges.Any(o => o.SamePlace(e) && !o.IsWall)) AddEdge(new Edge(e.X, e.Z, e.AlongX, EdgeKind.SteelWall, e.Y), true); } },
                EdgeTool("Window", "Click a grid line", EdgeKind.Window),
                EdgeTool("Doorway", "Click a grid line", EdgeKind.Doorway),
                EdgeTool("Door", "Click a grid line", EdgeKind.Door),
                EdgeTool("Locked door", "Click a grid line. You have the key. A burglar needs picks, or another way in", EdgeKind.LockedDoor),
                EdgeTool("Front door", "Click an outside wall on the ground floor. A house has one", EdgeKind.FrontDoor),
                new Tool { Name = "Stairs", Pieces = new[] { "stairs" }, Tip = "Click to place    R turn    Needs four floor tiles, and opens the floor above them", Preview = ShowStairs, Use = AddStairs },
                EraseTool(),
            }));
            _groups.Add(("Outside", new[]
            {
                FenceTool("Wood fence", "Blocks the view. Leave a gap or a gate to get in through", FenceStyle.Wood),
                FenceTool("Chain link", "Too tall to jump, but anyone can see through it", FenceStyle.Chain),
                FenceTool("White picket", "Low enough to jump over and see over", FenceStyle.Picket),
                FenceTool("Hedge", "The tallest, and it blocks the view", FenceStyle.Hedge),
                FenceTool("Gate", "Opens for anyone", FenceStyle.Gate),
                LookTool("Siding walls", () => House.Walls == WallStyle.Siding, () => House.Walls = WallStyle.Siding),
                LookTool("Brick walls", () => House.Walls == WallStyle.Brick, () => House.Walls = WallStyle.Brick),
                LookTool("Plain walls", () => House.Walls == WallStyle.Plain, () => House.Walls = WallStyle.Plain),
                LookTool("Pitched roof", () => !House.FlatRoof, () => House.FlatRoof = !House.FlatRoof),
                EraseTool(),
            }));
            // The register's a valuable like any other, but a shop can't do without one.
            var kind = House.Business;
            bool IsFitting(Catalog c) => c.Id == "cash_register" || c.Group == Catalog.ShopFittings && (kind == null || kind.Fits(c.Id));
            if (shop) _groups.Add((Catalog.ShopFittings, Catalog.All.Where(IsFitting).OrderBy(c => Business.IsCounter(c.Id) ? 0 : c.IsLoot ? 1 : 2).Select(ItemTool).Append(EraseTool()).ToArray()));
            MakeTrapTools();
            foreach (var group in Catalog.All.Where(c => !c.IsShut && c.Group != Catalog.ShopFittings && !(shop && (c.Id == Catalog.Vault || c.Id == "cash_register" || Catalog.IsCash(c.Id)))).GroupBy(c => c.Group)) _groups.Add((group.Key, group.Select(ItemTool).Concat(group.Key == Dogs.Group ? DogTools() : new Tool[0]).Append(EraseTool()).ToArray()));
        }

        /// <summary>In a shop it's only the back that's yours to change.</summary>
        void MakeShopTools()
        {
            MakeTrapTools();
            _groups.Add((Dogs.Group, DogTools().Prepend(ItemTool(Catalog.Find(Dogs.Bed))).Append(EraseTool()).ToArray()));
            _groups.Add(("Doors", new[]
            {
                EdgeTool("Doorway", "Click one of the doors to the back", EdgeKind.Doorway),
                EdgeTool("Door", "Click one of the doors to the back", EdgeKind.Door),
                EdgeTool("Locked door", "Click one of the doors to the back. You have the key. A burglar needs picks, or another way in", EdgeKind.LockedDoor),
                EdgeTool("Slamming door", "Click one of the doors to the back. Steel, and open until something it's wired to goes off", EdgeKind.SlamDoor),
                new Tool { Name = "Steel wall", Pieces = new[] { "steel_wall" }, Tip = "Drag along the walls in the back. Looks like any wall, until somebody tries to saw through it", Drags = true, Preview = ShowWalls,
                    Use = () => { foreach (var e in DraggedWalls().ToList()) if (House.Edges.Any(o => o.SamePlace(e) && o.IsWall)) AddEdge(new Edge(e.X, e.Z, e.AlongX, EdgeKind.SteelWall, e.Y), true); } },
                EraseTool(),
            }));
        }

        void MakeTrapTools()
        {
            _groups.Add(("Traps", new[]
            {
                new Tool { Name = "Pit", Pieces = new[] { "pit" }, Tip = "Drag. Deadly on the ground floor. Upstairs, it drops people into the room below", Drags = true, Preview = ShowTiles, Use = AddPits },
                new Tool { Name = "Trapdoor", Pieces = new[] { "trapdoor" }, Tip = "Drag over floor. Looks like floor until something it's wired to goes off", Drags = true, Preview = ShowTiles,
                    Use = () => { foreach (var t in DraggedTiles()) AddTrap(t, House.Trapdoors); } },
                EdgeTool("Slamming door", "Click a grid line. Steel, and open until something it's wired to goes off", EdgeKind.SlamDoor),
                new Tool { Name = "Tripwire", Pieces = new[] { "tripwire" }, Tip = "Click a floor tile    R turn    Works once. Easy to jump, if they see it", Preview = ShowTripwire, Use = AddTripwire },
                new Tool { Name = "Pressure plate", Pieces = new[] { "plate" }, Tip = "Click a floor tile. Wire it to something, or leave it as a bluff", Preview = ShowTile, Use = () => { if (_onLot) Change(() => AddTrap(Under, House.Plates)); } },
                new Tool { Name = "Electric floor", Pieces = new[] { "electric" }, Tip = "Drag over floor. Harmless until something it's wired to goes off", Drags = true, Preview = ShowTiles,
                    Use = () => { foreach (var t in DraggedTiles()) AddTrap(t, House.ElectricFloors); } },
                HangTool("Falling piano", "Waits at the ceiling until something it's wired to goes off. Works once, and anyone who looks up can see it", HangingKind.Piano),
                HangTool("Paint cans", "Swing through when something they're wired to goes off, and knock people flat. They can be ducked", HangingKind.Cans),
                GearTool("Gas", "Fills a closed room when something it's wired to goes off. An open way outside lets it all out", GearKind.Gas),
                GearTool("Motion sensor", "Goes off when somebody moves in front of it, unless they crouch", GearKind.Sensor),
                WireTool(),
                EraseTool(),
            }));
            _groups.Add(("Wiring", new[]
            {
                WireTool(),
                GearTool("Switch", "Passes it on for as long as it's on. Anybody can flip it", GearKind.Switch),
                GearTool("Timer", "Waits, then passes it on    R how long", GearKind.Timer),
                GearTool("Both", "Passes it on only while everything wired to it is going off", GearKind.Both),
                GearTool("Not", "On until something wired to it goes off", GearKind.Not),
                GearTool("Blackout", "Puts out every light in the house", GearKind.Blackout),
                GearTool("Breaker box", "Anything electric needs one, and stops if somebody finds it. A house has one", GearKind.Breaker),
                GearTool("Decoy breaker box", "Looks and sounds like the real one. Does nothing at all", GearKind.Decoy),
                EraseTool(),
            }));
            _groups.Add(("Security", new[]
            {
                new Tool { Name = "Camera", Pieces = new[] { "camera" }, Tip = $"Click a wall, then click what it should watch. Needs a breaker box. Up to {HouseLayout.MaxCameras - 1}", OnWalls = true, Preview = ShowCamera, Use = UseCamera },
                new Tool { Name = "Alarm panel", Pieces = new[] { "panel" }, Tip = "Calls the police when somebody breaks in. Click a wall. A house has one", OnWalls = true, Preview = () => ShowMounted(MountHeight, new Vector3(0.2f, 0.26f, 0.05f)), Use = AddPanel },
                new Tool { Name = "Ceiling light", Pieces = new[] { "light" }, Tip = $"Click a floor tile. Up to {HouseLayout.MaxLights}", Preview = ShowTile, Use = AddLight },
                EraseTool(),
            }));
        }

        Tool FenceTool(string name, string tip, FenceStyle style) => new Tool
        {
            Name = name, Tip = "Drag along the grid lines in the yard. " + tip, Drags = true, InYard = true, Pieces = new[] { Shop.PieceOf(style) },
            Preview = () => ShowFence(style), Use = () => AddFence(style),
        };

        static readonly int[] Waits = { 3, 5, 10, 15, 30, 1, 2 };
        int Wait => Waits[_turn % Waits.Length];

        Tool WireTool() => new Tool { Name = "Wire", Tip = "Click what sets it off, then each thing it should do. Do it again to unwire them", Preview = ShowWire, Use = UseWire };

        Tool GearTool(string name, string tip, GearKind kind) => new Tool
        {
            Name = name, Tip = "Click a wall. " + tip, Pieces = new[] { Shop.PieceOf(kind) }, OnWalls = true,
            Preview = () =>
            {
                bool good = GearHere(kind, out var gear);
                if (_onLot && kind == GearKind.Sensor)
                    foreach (int side in new[] { -53, 0, 53 })
                    {
                        var eye = gear.Mount.ToUnity();
                        Line(eye, eye + Quaternion.Euler(0, gear.Yaw + side, 0) * Vector3.forward * BreakIn.SensorRange, good ? Good : Wrong, 0.03f);
                    }
                if (_onLot) Block(gear.Mount.ToUnity() + Quaternion.Euler(0, gear.Yaw, 0) * Vector3.forward * 0.05f, new Vector3(0.26f, 0.32f, 0.1f), good ? Good : Wrong, gear.Yaw);
            },
            Use = () =>
            {
                if (!GearHere(kind, out var gear)) return;
                Change(() =>
                {
                    if (kind == GearKind.Breaker) House.Gears.RemoveAll(g => g.Kind == kind);
                    House.Gears.Add(gear);
                });
            },
        };

        Tool HangTool(string name, string tip, HangingKind kind) => new Tool
        {
            Name = name, Tip = "Click a floor tile    R turn    " + tip, Pieces = new[] { Shop.PieceOf(kind) },
            Preview = () =>
            {
                ShowTile();
                if (!_onLot) return;
                var h = new Hanging(kind, Under, _turn);
                var color = CanHang(h) ? Good : Wrong;
                if (kind == HangingKind.Piano) Block(h.Point.ToUnity() + Vector3.down * Hanging.Piano.Y / 2, Hanging.Piano.ToUnity(), color, h.Yaw);
                else Block(h.Tile.Center.ToUnity() + Vector3.up * 1.35f, new Vector3(0.55f, 0.3f, h.Box.Z), color, h.Yaw);
            },
            Use = () =>
            {
                var h = new Hanging(kind, Under, _turn);
                if (!_onLot || !CanHang(h)) return;
                Change(() =>
                {
                    House.Hangings.RemoveAll(o => o.Tile.Equals(h.Tile));
                    House.Hangings.Add(h);
                });
            },
        };

        bool CanHang(Hanging h)
        {
            _why = !_onLot ? "That's off your property" : House.Hangings.Count >= Hanging.Most ? $"A house can have {Hanging.Most} pianos and paint cans, and this one does" :
                !House.Floors.Contains(h.Tile) ? "There has to be floor under it" : House.Lights.Any(l => Tile.At(l).Equals(h.Tile)) ? "There's a ceiling light in the way" :
                !HouseRules.CanHang(House, h) ? "It needs solid ceiling above it, clear of walls, stairs and anything else that's hanging" : null;
            return _why == null;
        }

        bool GearHere(GearKind kind, out Gear gear)
        {
            bool good = OnWall(Gear.Height, out var at, out float yaw);
            var tile = Tile.At((at + Quaternion.Euler(0, yaw, 0) * Vector3.forward * 0.4f).ToRules());
            gear = new Gear(kind, tile, Mathf.RoundToInt(yaw / 90), kind == GearKind.Timer ? Wait : 0);
            if (!good) return false;
            _why = House.Gears.Count >= Gear.Most ? $"A house can have {Gear.Most} wiring boxes, and this one does" : !House.Floors.Contains(tile) ? "It has to go on the inside of a wall, over floor" :
                House.Gears.Any(g => g.Tile.Equals(tile) && (kind != GearKind.Breaker || g.Kind != kind)) ? "There's already a wiring box over this floor tile" : null;
            return _why == null;
        }

        IEnumerable<Tool> DogTools()
        {
            foreach (var (id, name) in Dogs.Coats)
                yield return LookTool(name, () => House.DogHome != null && House.Dog?.Coat == id, () => { if (HasDog()) House.Dog = new DogDef(id, House.Dog.Name); });
            yield return LookTool("Name it", () => _naming != null, () => { if (HasDog()) StartNaming(); });
        }

        bool HasDog()
        {
            if (House.DogHome != null && House.Dog != null) return true;
            (_sorry, _sorryUntil, _isGood) = ("Put down a bed or a doghouse first. The dog comes with it", Time.unscaledTime + 4, false);
            return false;
        }

        string _naming;

        void StartNaming()
        {
            if (_naming == null) Keys.Typed += TypeName;
            _naming = House.Dog.Name;
        }

        void StopNaming()
        {
            if (_naming != null) Keys.Typed -= TypeName;
            _naming = null;
        }

        void TypeName(char c)
        {
            if (_naming != null && !char.IsControl(c) && _naming.Length < Dogs.LongestName) _naming += c;
        }

        /// <summary>True while somebody's typing, so that nothing else hears the keys. Clicking anywhere is as good as Enter.</summary>
        bool NameTheDog()
        {
            if (_naming == null) return false;
            if (Keys.Backspace && _naming.Length > 0) _naming = _naming.Substring(0, _naming.Length - 1);
            if (!Keys.Enter && !Keys.Click) return true;
            string name = _naming;
            StopNaming();
            if (House.Dog != null && name.Trim() != "") Change(() => House.Dog = new DogDef(House.Dog.Coat, Dogs.Clean(name)));
            return true;
        }

        static Tool LookTool(string name, Func<bool> on, Action now) => new Tool { Name = name, On = on, Now = now };

        Tool EraseTool() => new Tool { Name = "Remove", Tip = "Click one thing, or drag over everything you want gone" + (_home != null ? ". You get back what you paid" : ""), Drags = true, InYard = true, Preview = ShowTiles, Use = Erase };

        Tool EdgeTool(string name, string tip, EdgeKind kind) => new Tool
        {
            Name = name, Tip = tip, Pieces = new[] { Shop.PieceOf(kind) },
            Preview = () => { if (NearestEdge(kind, out var e)) ShowEdge(e, kind != EdgeKind.FrontDoor || _story == 0); if (kind == EdgeKind.FrontDoor && _story > 0) _why = "The front door goes on story 1"; },
            Use = () =>
            {
                if (!NearestEdge(kind, out var e) || kind == EdgeKind.FrontDoor && _story > 0) return;
                Change(() =>
                {
                    if (kind == EdgeKind.FrontDoor)
                    {
                        // Moving the door closes up the old hole.
                        foreach (var old in House.Edges.Where(o => o.Kind == EdgeKind.FrontDoor).ToList())
                            AddEdge(new Edge(old.X, old.Z, old.AlongX, EdgeKind.Wall, old.Y), true);
                    }
                    AddEdge(e, true);
                });
            },
        };

        Tool ItemTool(Catalog item) => new Tool
        {
            Name = item.IsLoot ? $"{item.Name}  ${item.Value:n0}" : item.Name, Item = item, Pieces = new[] { item.Id }, OnWalls = item.OnWall || item.OnWindow,
            Tip = item.OnWall ? "Click a wall" : item.OnWindow ? "Click a window, from the side they go on. Pull them when you're in there" : item.IsLoot ? item.FitsInSafe ? "Click the floor, a piece of furniture, or a safe, fridge, oven, toilet or microwave to hide it in    R turn" : "Click the floor or a piece of furniture    R turn" : item.Id == Catalog.Vault ? "Click to place    R turn    A house has one" : Dogs.IsHome(item.Id) ? (item.Outdoors ? "Click the grass" : "Click the floor") + "    R turn    The dog comes with it, and you can have one" : item.Outdoors ? "Click the grass    R turn    Nobody says there has to be a dog" : "Click to place    R turn",
            Preview = () =>
            {
                if (BoxHere(item) is Placed safe)
                {
                    _why = House.StoredIn(safe).Count() < safe.Room ? null : safe.Room == 1 ? $"There's already something in that {Arranging.NameOf(safe)}" : $"That safe's full. It holds {safe.Room} things";
                    int stored = House.StoredIn(safe).Count();
                    bool room = stored < safe.Room;
                    if (_ghost) _ghost.transform.SetPositionAndRotation((safe.Position + HouseLayout.SlotIn(safe, Mathf.Min(stored, safe.Room - 1), safe.Yaw)).ToUnity(), Quaternion.Euler(0, safe.Yaw, 0));
                    Block(safe.Position.ToUnity() + Vector3.up * safe.Box.Y / 2, safe.Box.ToUnity() + Vector3.one * 0.06f, room ? Good : Wrong, safe.Yaw);
                    return;
                }
                bool fits = PlaceFor(item, out var at, out float yaw);
                if (_ghost) _ghost.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
                var size = item.Box.ToUnity();
                var middle = item.OnWall || item.OnWindow ? Vector3.forward * size.z / 2 : Vector3.up * size.y / 2;
                Block(at + Quaternion.Euler(0, yaw, 0) * middle, size + Vector3.one * 0.04f, fits ? Good : Wrong, yaw);
            },
            Use = () =>
            {
                if (BoxHere(item) is Placed safe)
                {
                    Change(() => House.Store(safe, item));
                    return;
                }
                if (!PlaceFor(item, out var at, out float yaw)) return;
                bool newDog = Dogs.IsHome(item.Id) && House.DogHome == null;
                Change(() =>
                {
                    if (Dogs.IsHome(item.Id)) House.Furniture.RemoveAll(f => Dogs.IsHome(f.Id));
                    if (item.Id == Catalog.Vault) House.Furniture.RemoveAll(f => f.Id == Catalog.Vault);
                    item.Place(House, at.ToRules(), yaw);
                });
                if (newDog && House.DogHome != null && House.Dog != null) StartNaming();
            },
        };

        // Where the mouse is

        float FloorHeight => _story * HouseLayout.StoryHeight;
        Tile Under => new Tile(Mathf.FloorToInt(_point.x), Mathf.FloorToInt(_point.z), _story);

        void Point()
        {
            var mouse = Keys.Pointer;
            var ray = _eyes.ScreenPointToRay(new Vector3(mouse.x, mouse.y));
            _onLot = false;
            _ray = ray;
            if (!new Plane(Vector3.up, Vector3.up * FloorHeight).Raycast(ray, out float far)) return;
            _point = ray.GetPoint(far);
            float min = (_tool.InYard || _tool.Item?.Outdoors == true) && _story == 0 ? -HouseLayout.Yard : 0, max = HouseLayout.LotSize - min;
            _onLot = _point.x >= min - 0.3f && _point.z >= min - 0.3f && _point.x <= max + 0.3f && _point.z <= max + 0.3f;
            _point.x = Mathf.Clamp(_point.x, min, max - 0.001f);
            _point.z = Mathf.Clamp(_point.z, min, max - 0.001f);
        }

        IEnumerable<Tile> DraggedTiles()
        {
            var from = _dragging ? _dragFrom : _point;
            int x0 = Mathf.FloorToInt(Mathf.Min(from.x, _point.x)), x1 = Mathf.FloorToInt(Mathf.Max(from.x, _point.x));
            int z0 = Mathf.FloorToInt(Mathf.Min(from.z, _point.z)), z1 = Mathf.FloorToInt(Mathf.Max(from.z, _point.z));
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    yield return new Tile(x, z, _story);
        }

        IEnumerable<Edge> DraggedWalls()
        {
            if (!_dragging) yield break;
            int x0 = Mathf.RoundToInt(_dragFrom.x), z0 = Mathf.RoundToInt(_dragFrom.z);
            int x1 = Mathf.RoundToInt(_point.x), z1 = Mathf.RoundToInt(_point.z);
            if (Mathf.Abs(x1 - x0) >= Mathf.Abs(z1 - z0))
                for (int x = Mathf.Min(x0, x1); x < Mathf.Max(x0, x1); x++) yield return new Edge(x, z0, true, EdgeKind.Wall, _story);
            else
                for (int z = Mathf.Min(z0, z1); z < Mathf.Max(z0, z1); z++) yield return new Edge(x0, z, false, EdgeKind.Wall, _story);
        }

        bool NearestEdge(EdgeKind kind, out Edge edge)
        {
            int lineX = Mathf.RoundToInt(_point.x), lineZ = Mathf.RoundToInt(_point.z);
            bool alongX = Mathf.Abs(_point.z - lineZ) < Mathf.Abs(_point.x - lineX);
            edge = alongX ? new Edge(Mathf.FloorToInt(_point.x), lineZ, true, kind, _story) : new Edge(lineX, Mathf.FloorToInt(_point.z), false, kind, _story);
            return _onLot;
        }

        /// <summary>
        /// The wall or window you're pointing at, and which side of it. That's whichever one the mouse is really over. If it isn't
        /// over one, it's the closest to where it meets the floor. Things go on the inside, unless it's a camera.
        /// </summary>
        bool PointedWall(EdgeKind kind, bool outsideToo, out Edge wall, out Vector3 normal)
        {
            (wall, normal) = (default, default);
            float closest = float.MaxValue, beside = 1.3f;
            bool found = false;
            foreach (var e in House.Edges)
            {
                if (e.Y != _story || e.Kind != kind && !(kind == EdgeKind.Wall && e.IsWall)) continue;
                var center = e.Center.ToUnity();
                var out1 = e.Normal.ToUnity();
                if (!new Plane(out1, center).Raycast(_ray, out float far) || far >= closest) continue;
                var hit = _ray.GetPoint(far) - center;
                float up = _ray.GetPoint(far).y - FloorHeight;
                if (Mathf.Abs(e.AlongX ? hit.x : hit.z) > 0.5f || up < 0 || up > HouseLayout.StoryHeight) continue;
                (closest, found, wall, normal) = (far, true, e, Vector3.Dot(_ray.origin - center, out1) < 0 ? -out1 : out1);
            }
            if (!found && _onLot)
                foreach (var e in House.Edges)
                {
                    if (e.Y != _story || e.Kind != kind && !(kind == EdgeKind.Wall && e.IsWall)) continue;
                    var off = _point - e.Center.ToUnity();
                    float along = Mathf.Max(0, Mathf.Abs(e.AlongX ? off.x : off.z) - 0.5f), away = new Vector2(along, e.AlongX ? off.z : off.x).magnitude;
                    if (away >= beside) continue;
                    var out1 = e.Normal.ToUnity();
                    (beside, found, wall, normal) = (away, true, e, Vector3.Dot(off, out1) < 0 ? -out1 : out1);
                }
            if (!found || outsideToo) return found;
            var middle = wall.Center.ToUnity();
            middle.y = FloorHeight;
            bool Indoors(Vector3 way) => House.Rooms.Contains(Tile.At((middle + way * 0.4f).ToRules()));
            if (!Indoors(normal) && Indoors(-normal)) normal = -normal;
            return true;
        }

        /// <summary>A spot on the wall you're pointing at.</summary>
        bool OnWall(float height, out Vector3 at, out float yaw, EdgeKind kind = EdgeKind.Wall)
        {
            bool wall = PointedWall(kind, height == CameraHeight, out var edge, out var normal);
            if (!wall)
            {
                NearestEdge(kind, out edge);
                normal = edge.Normal.ToUnity();
            }
            var center = edge.Center.ToUnity();
            at = center + normal * 0.1f + Vector3.up * height;
            yaw = Mathf.Repeat(Mathf.Atan2(normal.x, normal.z) * Mathf.Rad2Deg, 360);
            var spot = at;
            bool taken = House.Cameras.Select(c => c.Mount).Concat(House.Gears.Select(g => g.Mount)).Concat(House.Loot.Where(l => l.OnWall).Select(l => l.Position))
                .Concat(House.Furniture.Where(Hangs).Select(f => f.Position))
                .Append(House.HasAlarmPanel ? House.AlarmPanel : new System.Numerics.Vector3(0, -99, 0))
                .Any(p => Vector3.Distance(p.ToUnity(), spot) < 0.5f);
            _why = !wall ? !_onLot ? "That's off your property" : kind == EdgeKind.Window ? "There's no window there. Point at one" : "There's no wall there. Point at one" : taken ? "Something's already hanging there" : null;
            return _why == null;
        }

        static bool Hangs(FurnitureDef f) => Catalog.Find(f.Id).OnWall || Catalog.Find(f.Id).OnWindow;

        /// <summary>The safe or hiding place under the mouse, if this is small enough to go in one.</summary>
        Placed BoxHere(Catalog item) => !_onLot || !item.FitsInSafe ? null : BoxUnderMouse();

        Placed BoxUnderMouse()
        {
            // Aim at the middle of the safe itself, not at the floor behind it.
            var mouse = Keys.Pointer;
            var ray = _eyes.ScreenPointToRay(new Vector3(mouse.x, mouse.y));
            return House.Loot.Where(l => l.Inside == null).Concat(House.Furniture.Cast<Placed>()).Where(l => l.Room > 0 && HouseLayout.StoryOf(l.Position.Y) == _story)
                .FirstOrDefault(l => Vector3.Cross(ray.direction, l.Position.ToUnity() + Vector3.up * l.Box.Y / 2 - ray.origin).magnitude < 0.32f);
        }

        bool PlaceFor(Catalog item, out Vector3 at, out float yaw)
        {
            if (item.OnWall) return OnWall(MountHeight, out at, out yaw);
            if (item.OnWindow) return OnWall(MountHeight, out at, out yaw, EdgeKind.Window);
            yaw = _turn * (item.IsLoot ? 45 : 90) % 360;
            float snap = item.IsLoot ? 0.05f : 0.25f;
            at = new Vector3(Mathf.Round(_point.x / snap) * snap, item.Outdoors ? -0.03f : FloorHeight, Mathf.Round(_point.z / snap) * snap);
            if (!item.IsLoot)
            {
                if (!item.Flat) at = AgainstWall(item, at, yaw);
                return CanStand(item, at, yaw);
            }
            foreach (var f in House.Furniture)
            {
                var kind = Catalog.Find(f.Id);
                if (kind.Surface <= 0 || HouseLayout.StoryOf(f.Position.Y) != _story || !HouseRules.Covers(f, at.ToRules())) continue;
                at.y = f.Position.Y + kind.Surface;
                _why = null;
                return _onLot;
            }
            return CanStand(item, at, yaw);
        }

        bool CanStand(Catalog item, Vector3 at, float yaw)
        {
            _why = _onLot ? HouseRules.WhyNotFit(House, item.Box, at.ToRules(), yaw, null, item.Flat, item.Outdoors) : "That's off your property";
            return _why == null;
        }

        /// <summary>Nudges furniture that's touching a wall until it stands flush against it.</summary>
        Vector3 AgainstWall(Catalog item, Vector3 at, float yaw)
        {
            if (item.Outdoors || HouseRules.Fits(House, item.Box, at.ToRules(), yaw)) return at;
            for (float nudge = 0.02f; nudge < 0.6f; nudge += 0.02f)
                foreach (var way in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                    if (HouseRules.Fits(House, item.Box, (at + way * nudge).ToRules(), yaw)) return at + way * nudge;
            // In a corner, it has to move both ways at once.
            for (float x = -0.5f; x <= 0.5f; x += 0.1f)
                for (float z = -0.5f; z <= 0.5f; z += 0.1f)
                    if (HouseRules.Fits(House, item.Box, (at + new Vector3(x, 0, z)).ToRules(), yaw)) return at + new Vector3(x, 0, z);
            return at;
        }

        // What each tool does

        void AddFloor()
        {
            foreach (var t in DraggedTiles())
            {
                House.Pits.Remove(t);
                if (!House.Floors.Contains(t)) House.Floors.Add(t);
            }
        }

        void AddPits()
        {
            foreach (var t in DraggedTiles())
            {
                // A pit belongs in a floor, so it can't be dug into the lawn.
                if (House.Floors.Remove(t)) House.Pits.Add(t);
            }
        }

        void AddWallsAround()
        {
            var tiles = new HashSet<Tile>(DraggedTiles());
            foreach (var t in tiles)
            {
                if (!tiles.Contains(new Tile(t.X - 1, t.Z, _story))) AddEdge(new Edge(t.X, t.Z, false, EdgeKind.Wall, _story), false);
                if (!tiles.Contains(new Tile(t.X + 1, t.Z, _story))) AddEdge(new Edge(t.X + 1, t.Z, false, EdgeKind.Wall, _story), false);
                if (!tiles.Contains(new Tile(t.X, t.Z - 1, _story))) AddEdge(new Edge(t.X, t.Z, true, EdgeKind.Wall, _story), false);
                if (!tiles.Contains(new Tile(t.X, t.Z + 1, _story))) AddEdge(new Edge(t.X, t.Z + 1, true, EdgeKind.Wall, _story), false);
            }
        }

        void AddEdge(Edge edge, bool replace)
        {
            int old = House.Edges.FindIndex(e => e.SamePlace(edge));
            if (old >= 0 && !replace) return;
            if (old >= 0) House.Edges.RemoveAt(old);
            House.Edges.Add(edge);
        }

        IEnumerable<Edge> DraggedFence() => DraggedWalls().Where(HouseLayout.InYard);

        void AddFence(FenceStyle style)
        {
            foreach (var e in DraggedFence().ToList())
            {
                House.Fences.RemoveAll(f => f.Line.SamePlace(e));
                House.Fences.Add(new Fence(e, style));
            }
        }

        bool StairsHere(out Stairs stairs)
        {
            var here = stairs = new Stairs(Under, _turn);
            return _onLot && _story < HouseLayout.MaxStories - 1 && stairs.Tiles.All(t => House.Floors.Contains(t) && !House.Stairs.Any(s => s.Tiles.Contains(t)));
        }

        void AddStairs()
        {
            if (StairsHere(out var stairs)) Change(() => House.Stairs.Add(stairs));
        }

        /// <summary>A tile has room for one thing that does something.</summary>
        void AddTrap(Tile tile, List<Tile> to)
        {
            if (!House.Floors.Contains(tile) || to.Contains(tile)) return;
            ClearTrap(tile);
            to.Add(tile);
        }

        bool ClearTrap(Tile tile) =>
            House.Plates.Remove(tile) | House.ElectricFloors.Remove(tile) | House.Trapdoors.Remove(tile) | House.Tripwires.RemoveAll(t => t.Tile.Equals(tile)) > 0;

        void AddTripwire()
        {
            var tile = Under;
            if (!_onLot || !House.Floors.Contains(tile)) return;
            Change(() =>
            {
                ClearTrap(tile);
                House.Tripwires.Add(new Tripwire(tile, _turn % 2 == 0));
            });
        }

        void ShowTripwire()
        {
            ShowTile();
            if (_onLot) Block(Under.Center.ToUnity() + Vector3.up * 0.14f, _turn % 2 == 0 ? new Vector3(0.8f, 0.05f, 0.05f) : new Vector3(0.05f, 0.05f, 0.8f), Good);
        }

        /// <summary>The box on a wall that the mouse is over.</summary>
        int GearUnderMouse()
        {
            var mouse = Keys.Pointer;
            var ray = _eyes.ScreenPointToRay(new Vector3(mouse.x, mouse.y));
            return Enumerable.Range(0, House.Gears.Count).Where(i => House.Gears[i].Tile.Y == _story && Vector3.Cross(ray.direction, House.Gears[i].Mount.ToUnity() - ray.origin).magnitude < 0.3f)
                .OrderBy(i => Vector3.Dot(House.Gears[i].Mount.ToUnity() - ray.origin, ray.direction)).DefaultIfEmpty(-1).First();
        }

        /// <summary>The piano or paint cans that the mouse is over, up at the ceiling.</summary>
        int HangingUnderMouse()
        {
            var mouse = Keys.Pointer;
            var ray = _eyes.ScreenPointToRay(new Vector3(mouse.x, mouse.y));
            return Enumerable.Range(0, House.Hangings.Count).Where(i => House.Hangings[i].Tile.Y == _story && Vector3.Cross(ray.direction, MiddleOf(House.Hangings[i]) - ray.origin).magnitude < 0.45f)
                .OrderBy(i => Vector3.Dot(MiddleOf(House.Hangings[i]) - ray.origin, ray.direction)).DefaultIfEmpty(-1).First();
        }

        static Vector3 MiddleOf(Hanging h) => h.Point.ToUnity() + (h.Kind == HangingKind.Piano ? Vector3.down * Hanging.Piano.Y / 2 : Quaternion.Euler(0, h.Yaw, 0) * new Vector3(0, -0.35f, 1.3f));

        /// <summary>Whatever there is to join a wire to at the mouse.</summary>
        Node? NodeUnderMouse()
        {
            if (!_onLot) return null;
            var nodes = House.Nodes();
            if (GearUnderMouse() is int gear && gear >= 0) return nodes.ContainsKey(House.Gears[gear].Node) ? House.Gears[gear].Node : (Node?)null;
            if (HangingUnderMouse() is int hanging && hanging >= 0) return House.Hangings[hanging].Node;
            NearestEdge(EdgeKind.SlamDoor, out var edge);
            var off = _point - edge.Center.ToUnity();
            if (Mathf.Abs(edge.AlongX ? off.z : off.x) < 0.3f && nodes.ContainsKey(Node.Of(edge))) return Node.Of(edge);
            return nodes.ContainsKey(Under) ? Under : (Node?)null;
        }

        /// <summary>Where a wire's drawn to while building. Boxes on walls are up where you can see them.</summary>
        Vector3 EndOf(Node node)
        {
            if (node.Part == Node.OnCeiling && House.Hangings.FindIndex(h => h.Tile.Equals(node.Tile)) is int hanging && hanging >= 0) return MiddleOf(House.Hangings[hanging]);
            if (node.Part != Node.OnWall) return node.Point.ToUnity() + Vector3.up * 0.12f;
            int gear = House.Gears.FindIndex(g => g.Tile.Equals(node.Tile));
            return gear < 0 ? node.Point.ToUnity() : House.Gears[gear].Mount.ToUnity() + Quaternion.Euler(0, House.Gears[gear].Yaw, 0) * Vector3.forward * 0.1f;
        }

        void UseWire()
        {
            if (!(NodeUnderMouse() is Node here)) return;
            var (sends, listens) = House.Nodes()[here];
            if (!(_wireFrom is Node from) || !listens || from.Equals(here))
            {
                if (sends) _wireFrom = _wireFrom is Node old && old.Equals(here) ? (Node?)null : here;
                return;
            }
            Change(() =>
            {
                if (House.Wires.RemoveAll(w => w.From.Equals(from) && w.To.Equals(here)) == 0) House.Wires.Add(new Wire(from, here));
            });
            _wireFrom = from; // ready for the next one
        }

        void UseCamera()
        {
            if (_aiming != null)
            {
                if (!Aim(out var target)) return;
                int number = 1;
                while (House.Cameras.Any(c => c.Name == "Camera " + number)) number++;
                var mount = _aiming;
                Change(() => House.Cameras.Add(CameraDef.Indoor("Camera " + number, 75, mount.Mount, mount.MountYaw, target.ToRules())));
            }
            else if (House.Cameras.Count < HouseLayout.MaxCameras && OnWall(CameraHeight, out var at, out float yaw) && HasPower())
                _aiming = new CameraDef { Mount = at.ToRules(), MountYaw = yaw };
        }

        bool HasPower()
        {
            if (House.Gears.Any(g => g.Kind == GearKind.Breaker)) return true;
            _why = "Cameras need a breaker box. Put one in first, under Wiring";
            return false;
        }

        bool Aim(out Vector3 target)
        {
            target = _point + Vector3.up * 0.8f;
            var away = target - _aiming.Mount.ToUnity();
            away.y = 0;
            return away.magnitude > 0.4f && Vector3.Dot(away.normalized, Quaternion.Euler(0, _aiming.MountYaw, 0) * Vector3.forward) > 0.15f;
        }

        void AddPanel()
        {
            if (!OnWall(MountHeight, out var at, out float yaw)) return;
            Change(() =>
            {
                House.HasAlarmPanel = true;
                House.AlarmPanel = at.ToRules();
                House.AlarmPanelYaw = yaw;
            });
        }

        void AddLight()
        {
            var tile = Under;
            if (!_onLot || House.Lights.Count >= HouseLayout.MaxLights || !House.Floors.Contains(tile) || House.Lights.Any(l => Tile.At(l).Equals(tile)) || House.Hangings.Any(h => h.Tile.Equals(tile))) return;
            Change(() => House.Lights.Add(tile.Center + System.Numerics.Vector3.UnitY * LightHeight));
        }

        void Erase()
        {
            var tiles = new HashSet<Tile>(DraggedTiles());
            if (tiles.Count == 1)
            {
                EraseOne();
                return;
            }
            House.Loot.RemoveAll(l => l.Inside == null && tiles.Contains(Tile.At(l.Position)));
            House.Furniture.RemoveAll(f => tiles.Contains(Tile.At(f.Position)));
            House.Cameras.RemoveAll(c => tiles.Contains(Tile.At(c.Mount)));
            House.Lights.RemoveAll(l => tiles.Contains(Tile.At(l)));
            if (tiles.Contains(Tile.At(House.AlarmPanel))) House.HasAlarmPanel = false;
            foreach (var t in tiles) ClearTrap(t);
            House.Gears.RemoveAll(g => tiles.Contains(g.Tile));
            House.Hangings.RemoveAll(h => tiles.Contains(h.Tile));
            House.Stairs.RemoveAll(s => s.Tiles.Any(tiles.Contains));
            House.Floors.RemoveAll(tiles.Contains);
            House.Pits.RemoveAll(tiles.Contains);
            if (_story == 0) House.Fences.RemoveAll(f => tiles.Contains(f.Line.Front) || tiles.Contains(f.Line.Back));
            // Walls shared with floor that's staying, stay.
            var rooms = new HashSet<Tile>(House.Floors.Concat(House.Pits));
            House.Edges.RemoveAll(e => (tiles.Contains(e.Front) || tiles.Contains(e.Back)) && !rooms.Contains(e.Front) && !rooms.Contains(e.Back));
        }

        /// <summary>Removes the one thing that's most on top at the mouse.</summary>
        void EraseOne()
        {
            var here = _point.ToRules();
            float Away(System.Numerics.Vector3 p) => HouseLayout.StoryOf(p.Y) != _story ? 99 : new Vector2(p.X - _point.x, p.Z - _point.z).magnitude;

            // A safe gets emptied first, last thing in first.
            if (BoxUnderMouse() is Placed safe && (House.StoredIn(safe).LastOrDefault() ?? safe as LootDef) is LootDef first)
            {
                House.Loot.Remove(first);
                return;
            }
            var loot = House.Loot.Where(l => !l.InVault && l.Inside == null).OrderBy(l => Away(l.Position)).FirstOrDefault();
            if (loot != null && Away(loot.Position) < Mathf.Max(0.2f, loot.Box.X / 2)) { House.Loot.Remove(loot); return; }
            var camera = House.Cameras.Where(c => c.Smashable).OrderBy(c => Away(c.Mount)).FirstOrDefault();
            if (camera != null && Away(camera.Mount) < 0.3f) { House.Cameras.Remove(camera); return; }
            if (GearUnderMouse() is int gear && gear >= 0) { House.Gears.RemoveAt(gear); return; }
            if (HangingUnderMouse() is int hanging && hanging >= 0) { House.Hangings.RemoveAt(hanging); return; }
            if (House.HasAlarmPanel && Away(House.AlarmPanel) < 0.3f) { House.HasAlarmPanel = false; return; }
            var furniture = House.Furniture.Where(f => HouseLayout.StoryOf(f.Position.Y) == _story && (Hangs(f) ? Away(f.Position) < 0.3f : HouseRules.Covers(f, here)))
                .OrderBy(f => Catalog.Find(f.Id).Flat).FirstOrDefault(); // rugs last
            if (furniture != null) { House.Furniture.Remove(furniture); return; }

            NearestEdge(EdgeKind.Wall, out var edge);
            var off = _point - edge.Center.ToUnity();
            if (Mathf.Abs(edge.AlongX ? off.z : off.x) < 0.2f && House.Edges.RemoveAll(e => e.SamePlace(edge)) > 0) return;

            if (_story == 0 && Mathf.Abs(edge.AlongX ? off.z : off.x) < 0.3f && House.Fences.RemoveAll(f => f.Line.SamePlace(edge)) > 0) return;

            var tile = Under;
            int light = House.Lights.FindIndex(l => Tile.At(l).Equals(tile));
            if (light >= 0) { House.Lights.RemoveAt(light); return; }
            if (ClearTrap(tile)) return;
            if (House.Stairs.RemoveAll(s => s.Tiles.Contains(tile)) > 0) return;
            if (House.Pits.Remove(tile)) { House.Floors.Add(tile); return; }
            House.Floors.Remove(tile);
        }

        // Previews

        void Block(Vector3 center, Vector3 size, Color color, float yaw = 0) =>
            Graphics.RenderMesh(new RenderParams(Look.Material(color, "Glass")), _cube, 0, Matrix4x4.TRS(center, Quaternion.Euler(0, yaw, 0), size));

        void Line(Vector3 from, Vector3 to, Color color, float width = 0.05f)
        {
            if ((to - from).sqrMagnitude < 0.001f) return;
            Graphics.RenderMesh(new RenderParams(Look.Material(color, "Glow")), _cube, 0,
                Matrix4x4.TRS((from + to) / 2, Quaternion.LookRotation(to - from), new Vector3(width, width, (to - from).magnitude)));
        }

        void ShowTiles()
        {
            if (!_onLot && !_dragging) return;
            var tiles = DraggedTiles().ToList();
            var a = tiles[0].Center.ToUnity();
            var b = tiles[tiles.Count - 1].Center.ToUnity();
            Block((a + b) / 2 + Vector3.up * 0.06f, new Vector3(b.x - a.x + 1, 0.1f, b.z - a.z + 1), _tool.Name == "Remove" ? Wrong : Good);
        }

        void ShowTile()
        {
            if (_onLot) Block(Under.Center.ToUnity() + Vector3.up * 0.06f, new Vector3(1, 0.1f, 1), House.Floors.Contains(Under) ? Good : Wrong);
        }

        void ShowEdge(Edge edge, bool good = true)
        {
            float tall = WallsUp ? HouseLayout.StoryHeight : 1.2f;
            Block(edge.Center.ToUnity() + Vector3.up * tall / 2, edge.AlongX ? new Vector3(1, tall, 0.3f) : new Vector3(0.3f, tall, 1), good ? Good : Wrong);
        }

        void ShowWalls()
        {
            if (!_dragging)
            {
                if (_onLot) Block(new Vector3(Mathf.Round(_point.x), FloorHeight + 0.5f, Mathf.Round(_point.z)), new Vector3(0.25f, 1, 0.25f), Good);
                return;
            }
            foreach (var edge in DraggedWalls()) ShowEdge(edge);
        }

        void ShowFence(FenceStyle style)
        {
            if (!_dragging) ShowWalls();
            var fence = new Fence(default, style);
            float tall = fence.Height, thick = fence.Thickness + 0.1f;
            foreach (var e in DraggedFence()) Block(e.Center.ToUnity() + Vector3.up * tall / 2, e.AlongX ? new Vector3(1, tall, thick) : new Vector3(thick, tall, 1), Good);
        }

        void ShowStairs()
        {
            if (!_onLot) return;
            bool good = StairsHere(out var stairs);
            int step = 0;
            foreach (var t in stairs.Tiles)
            {
                float tall = 0.75f * ++step;
                Block(t.Center.ToUnity() + Vector3.up * tall / 2, new Vector3(0.95f, tall, 0.95f), good ? Good : Wrong);
            }
        }

        void ShowMounted(float height, Vector3 size)
        {
            bool good = OnWall(height, out var at, out float yaw);
            if (_onLot) Block(at + Quaternion.Euler(0, yaw, 0) * Vector3.forward * size.z / 2, size, good ? Good : Wrong, yaw);
        }

        void ShowCamera()
        {
            if (_aiming == null)
            {
                ShowMounted(CameraHeight, new Vector3(0.2f, 0.2f, 0.4f));
                if (_why == null) HasPower();
                return;
            }
            bool good = Aim(out var target);
            Line(_aiming.Mount.ToUnity(), target, good ? Gui.Accent : Gui.Bad);
        }

        void ShowWire()
        {
            if (NodeUnderMouse() is Node here) Block(EndOf(here), here.Part == Node.OnWall || here.Part == Node.OnCeiling ? Vector3.one * 0.36f : new Vector3(0.8f, 0.1f, 0.8f), Good);
            else ShowTile();
            if (_wireFrom is Node from) Line(EndOf(from) + Vector3.up * 0.08f, _point + Vector3.up * 0.2f, Gui.Accent);
        }

        void ShowPlans()
        {
            foreach (var t in _floating.Where(t => t.Y == _story)) Block(t.Center.ToUnity() + Vector3.up * 0.04f, new Vector3(0.96f, 0.1f, 0.96f), Wrong);
            foreach (var w in House.Wires.Where(w => w.From.Tile.Y == _story || w.To.Tile.Y == _story))
            {
                Vector3 from = EndOf(w.From), to = EndOf(w.To);
                Line(from, to, new Color(0.3f, 0.7f, 1f), 0.035f);
                // Fatter toward the end it goes to.
                Line(Vector3.Lerp(from, to, 0.6f), Vector3.Lerp(from, to, 0.72f), new Color(0.3f, 0.7f, 1f), 0.09f);
            }
            foreach (var c in House.Cameras.Where(c => HouseLayout.StoryOf(c.Mount.Y) == _story))
                Line(c.Position.ToUnity(), Vector3.MoveTowards(c.Position.ToUnity(), c.LookAt.ToUnity(), 1.5f), Gui.Accent, 0.025f);
        }

        // Every frame

        void Update()
        {
            if (Wants != Wish.None) return;
            if (_money)
            {
                if (_money.Done) Destroy(_money.gameObject);
                _wokeOn = Time.frameCount;
                return;
            }
            MoveCamera();
            LayOutButtons();

            if (NameTheDog()) return;
            HearPutBack();
            if (_lift != null && Keys.Down(Act.Undo)) PutBack();
            else if (Keys.Down(Act.Undo)) Step(_undo, _redo);
            else if (Keys.Down(Act.Redo) && _lift == null) Step(_redo, _undo);
            else if (Keys.Down(Act.Move)) Pick(_mover);
            else if (Keys.Down(Act.FloorDown)) GoTo(_story - 1);
            else if (Keys.Down(Act.FloorUp)) GoTo(_story + 1);
            else if (Keys.Down(Act.Turn)) _turn++;
            else if (Keys.Down(Act.Remove)) Pick(_groups[_group].tools.Last());
            else if (Keys.Down(Act.WallHeight))
            {
                _tallWalls = !WallsUp;
                Rebuild();
            }

            Point();
            bool overPanel = _buttons.Any(b => b.Area.Contains(Gui.Pointer));
            if (_ghost) _ghost.SetActive(_onLot && !overPanel);
            ShowPlans();
            _why = null;
            if (!overPanel || _dragging) _tool.Preview();

            bool fresh = Time.frameCount <= _wokeOn + 1; // the click that closed the pause screen
            if (Keys.Click && !fresh)
            {
                if (overPanel)
                {
                    var button = _buttons.Last(b => b.Area.Contains(Gui.Pointer));
                    if (!button.Faded && !button.Keeps) PutBack();
                    if (!button.Faded) button.Press?.Invoke();
                }
                else if (_tool.Drags && _onLot)
                {
                    _dragging = true;
                    _dragFrom = _point;
                }
                else if (!_tool.Drags)
                {
                    bool bad = _why != null;
                    int done = _undo.Count;
                    _tool.Use();
                    if (bad && _undo.Count == done) Sounds.PlayFlat("ui_denied");
                }
            }
            if (Keys.ClickUp && _dragging)
            {
                Change(_tool.Use);
                _dragging = false;
            }
            if (Keys.OtherClick)
            {
                _dragging = false;
                _aiming = null;
                _wireFrom = null;
            }
        }

        void MoveCamera()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                var turn = mouse.delta.ReadValue() * (0.25f * Settings.MouseSpeed);
                _yaw += turn.x;
                _pitch = Mathf.Clamp(_pitch - turn.y, 25, 89);
            }
            float wheel = mouse != null ? mouse.scroll.y.ReadValue() : 0;
            if (wheel != 0) _distance = Mathf.Clamp(_distance * (wheel > 0 ? 0.88f : 1.14f), 5, 34);
            if (Keys.OnPad)
            {
                // The left stick is the pointer here. The D-pad turns the view, and the triggers bring it closer or take it back.
                int Held(GamepadButton more, GamepadButton less) => (Keys.PadHeld(more) ? 1 : 0) - (Keys.PadHeld(less) ? 1 : 0);
                _yaw += Held(GamepadButton.DpadRight, GamepadButton.DpadLeft) * 100 * dt;
                _pitch = Mathf.Clamp(_pitch + Held(GamepadButton.DpadUp, GamepadButton.DpadDown) * 55 * dt, 25, 89);
                _distance = Mathf.Clamp(_distance * Mathf.Pow(3.5f, -Held(GamepadButton.RightTrigger, GamepadButton.LeftTrigger) * dt), 5, 34);
            }
            if (keys == null || !keys.leftCtrlKey.isPressed)
            {
                var slide = Keys.MoveKeys + Keys.Stick(true);
                _pivot += Quaternion.Euler(0, _yaw, 0) * new Vector3(slide.x, 0, slide.y) * _distance * 0.7f * dt;
            }
            _pivot = new Vector3(Mathf.Clamp(_pivot.x, -2, 18), Mathf.MoveTowards(_pivot.y, FloorHeight, 20 * dt), Mathf.Clamp(_pivot.z, -4, 18));
            var look = Quaternion.Euler(_pitch, _yaw, 0);
            _eyes.transform.SetPositionAndRotation(_pivot - look * Vector3.forward * _distance, look);
        }

        // The panels

        void LayOutButtons()
        {
            _buttons.Clear();
            void Add(float x, float y, float w, string label, Action press, bool on = false, bool faded = false, bool keeps = false) =>
                _buttons.Add(new Button { Area = new Rect(x, y, w, RowHeight - 2), Label = label, Press = press, On = on, Faded = faded, Keeps = keeps });

            float y = 14;
            for (int i = 0; i < _groups.Count; i++, y += RowHeight)
            {
                int group = i;
                Add(14, y, PanelWidth, _groups[i].name, () => { _group = group; Pick(_groups[group].tools.First(t => t.Now == null)); }, i == _group);
            }
            y += 10;
            foreach (var tool in _groups[_group].tools)
            {
                var pick = tool;
                Add(26, y, PanelWidth - 12, tool.Name, pick.Now != null ? () => Change(pick.Now) : (Action)(() => Pick(pick)), tool == _tool || tool.On?.Invoke() == true);
                y += RowHeight;
            }

            float x = Gui.Width - 14 - PanelWidth, half = PanelWidth / 2 - 1;
            y = 14;
            Add(x, y, half, "Go inside", () => { Save(); Wants = Wish.Inside; }, false, !_canGoIn);
            Add(x + half + 2, y, half, "Go out", () => { Save(); Wants = Wish.Outside; });
            Add(x, y += RowHeight, PanelWidth, House.Proved ? "Proved" : "Prove it", () => { Save(); Wants = Wish.Prove; }, false, _problems.Count > 0 || House.Proved);
            Add(x, y += RowHeight, PanelWidth, "Rob it", () => Wants = Wish.Rob, false, !House.Proved);
            y += RowHeight + 10;
            Add(x, y, half, "Down  " + Keys.Name(Act.FloorDown), () => GoTo(_story - 1), false, _story == 0, true);
            Add(x + half + 2, y, half, "Up  " + Keys.Name(Act.FloorUp), () => GoTo(_story + 1), false, _story == HouseLayout.MaxStories - 1, true);
            y += RowHeight;
            Add(x, y, half, "Undo", () => Step(_undo, _redo), false, _undo.Count == 0);
            Add(x + half + 2, y, half, "Redo", () => Step(_redo, _undo), false, _redo.Count == 0);
            y += RowHeight + 10;
            float slotWidth = PanelWidth / Slots;
            bool shop = House.Business != null;
            if (_home != null && !shop) Add(x, y, PanelWidth, "Copy offline house", () => Replace(Current()));
            for (int i = 0; i < Slots && _home == null; i++)
            {
                int slot = i;
                Add(x + i * slotWidth, y, slotWidth - 2, (i + 1).ToString(), () => LoadSlot(slot), i == _slot);
            }
            y += RowHeight;
            if (_home == null) Add(x, y, PanelWidth, "Example house", () => Replace(DemoHouse.Create()));
            else Add(x, y, PanelWidth, "Money and storage", () => _money = MoneyScreen.Open(_home));
            if (!shop || House.Business.Opened) Add(x, y + RowHeight, PanelWidth, "Empty lot", () => Replace(new HouseLayout { Business = House.Business?.After(new HouseLayout()) }));
            y += RowHeight * 2 + 10;
            Add(x, y, half, "Move  " + (Keys.OnPad ? "" : Keys.Name(Act.Move)), () => Pick(_mover), _tool == _mover || _lift != null);
            Add(x + half + 2, y, half, "Remove  " + (Keys.OnPad ? "" : Keys.Name(Act.Remove)), () => Pick(_groups[_group].tools.Last()), _tool.Name == "Remove");
        }

        /// <summary>Swaps in a whole different house. Undo brings the old one back.</summary>
        void Replace(HouseLayout house)
        {
            if (!Pay(House, house)) return;
            house.Proved &= _home == null;
            _undo.Push(HouseFile.Write(House));
            _redo.Clear();
            House = house;
            _story = 0;
            Save();
            Rebuild();
        }

        /// <summary>The first sentence on a line of its own, and the rest in lines short enough to read.</summary>
        static IEnumerable<string> Lines(string text, int most)
        {
            int end = text.IndexOf(". ", StringComparison.Ordinal);
            if (end > 0)
            {
                foreach (string line in Lines(text.Substring(0, end + 1), most)) yield return line;
                text = text.Substring(end + 2);
            }
            var now = new System.Text.StringBuilder();
            foreach (string word in text.Split(' '))
            {
                if (now.Length > 0 && now.Length + 1 + word.Length > most)
                {
                    yield return now.ToString();
                    now.Clear();
                }
                now.Append(now.Length > 0 ? " " : "").Append(word);
            }
            if (now.Length > 0) yield return now.ToString();
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || _money) return;
            Gui.Begin();
            foreach (var b in _buttons)
            {
                bool over = Gui.Over(b.Area, b.Label, b.Faded);
                Gui.Fill(b.Area, b.On ? new Color(0.55f, 0.36f, 0.08f, 0.95f) : over ? new Color(0.3f, 0.3f, 0.32f, 0.95f) : new Color(0.12f, 0.12f, 0.14f, 0.85f));
                Gui.Text(b.Area, b.Label, 14, b.Faded ? Gui.Dim : Gui.Ink, TextAnchor.MiddleCenter, b.On);
            }

            float w = Gui.Width, x = w - 14 - PanelWidth, y = 280;
            Gui.Text(new Rect(x, y, PanelWidth, 22), $"Story {_story + 1} of {HouseLayout.MaxStories}", 16, Gui.Ink, bold: true);
            Gui.Text(new Rect(x, y += 24, PanelWidth, 22), _home != null ? $"Vault  ${_home.Purse.Vault:n0}" : $"House {_slot + 1}   ${House.Loot.Sum(l => l.Value):n0}", 14, Gui.Ink);
            if (_home != null) Gui.Text(new Rect(x, y += 20, PanelWidth, 22), $"Bank  ${_home.Purse.Bank:n0}", 14, Gui.Ink);
            if (_home != null && _home.Purse.Debt > 0) Gui.Text(new Rect(x, y += 20, PanelWidth, 22), $"You owe  ${_home.Purse.Debt:n0}", 14, Gui.Bad, bold: true);
            y += 30;
            if (_home?.Trouble != null)
            {
                Say(_home.Trouble);
            }
            foreach (var problem in _problems) Say(problem);

            // What's wrong in bold, and what to do about it underneath.
            void Say(string text)
            {
                bool first = true;
                foreach (string line in Lines(text, 78))
                {
                    Gui.Text(new Rect(x - 550, y, PanelWidth + 550, 20), line, 13, first ? Gui.Bad : Gui.Ink, TextAnchor.UpperRight, first);
                    first = false;
                    y += 17;
                }
                y += 6;
            }
            if (House.Rooms.Any(t => t.Y == _story && !_enclosed.Contains(t)))
                Gui.Text(new Rect(x - 250, y, PanelWidth + 250, 20), "Some floor here isn't walled in, so it has no roof", 13, Gui.Dim, TextAnchor.UpperRight);

            if (_naming != null) Gui.Text(new Rect(0, 590, w, 30), $"Its name is  {_naming}{(Time.unscaledTime % 1 < 0.5f ? "|" : " ")}     Enter", 22, Gui.Accent, TextAnchor.MiddleCenter, true);
            if (_why != null && Time.unscaledTime >= _sorryUntil) Gui.Text(new Rect(0, 632, w, 24), _why, 17, Gui.Bad, TextAnchor.MiddleCenter, true);
            if (Time.unscaledTime < _sorryUntil) Gui.Text(new Rect(0, 626, w, 28), _sorry, 20, _isGood ? Gui.Accent : Gui.Bad, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(0, 660, w, 24), _aiming != null ? $"Now click what it should watch    {(Keys.OnPad ? Keys.PadName(GamepadButton.East) : "Right-click")} cancel"
                : (_tool.Name == "Timer" ? $"{Wait} seconds.    " : "") + _tool.Tip.Replace("R turn", Keys.Name(Act.Turn) + " turn") + PriceTag(), 16, Gui.Ink, TextAnchor.MiddleCenter, true);
            Gui.Text(new Rect(0, 686, w, 22), Keys.OnPad
                ? $"Left stick point    Right stick move    D-pad turn    LT RT closer and back    {Keys.Name(Act.Remove)} remove    {Keys.Name(Act.WallHeight)} wall height    {Keys.Name(Act.Undo)} undo    {Keys.PauseName} pause"
                : $"{Keys.MoveName} move    Right-drag turn    Wheel zoom    {Keys.Name(Act.Move)} move something    {Keys.Name(Act.Remove)} remove    {Keys.Name(Act.WallHeight)} wall height    {Keys.Name(Act.Undo)} undo    {Keys.PauseName} pause", 13, Gui.Ink, TextAnchor.MiddleCenter);
        }
    }
}
