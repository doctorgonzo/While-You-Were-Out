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
        static readonly Color Good = new Color(0.5f, 0.84f, 0.64f, 0.4f), Wrong = new Color(1f, 0.48f, 0.48f, 0.5f), Loose = new Color(1f, 0.77f, 0.3f, 0.45f);

        /// <summary>What a tool does while the mouse moves and when it's clicked or let go.</summary>
        sealed class Tool
        {
            public string Name, Tip;
            public string Label; // what it says on its tile, when that isn't its name
            public Color? Swatch; // a paint
            public Texture2D Paper; // a wallpaper
            public string[] Pieces; // what it puts up, for the price
            public Func<string> Also; // one more piece, if the house hasn't got it yet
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
            public bool On, Faded, Needed;
            public bool Keeps; // can be pressed with something in hand
            public Action Press;
            public Kind Kind;
            public string Model, Key, Why; // why it's faded
            public string Icon; // from Resources/Menu
            public bool Both; // the icon and the word, not the icon in place of the word
            public Color? Swatch;
            public Texture2D Paper;
            public bool Chip; // shows its color at the right
            public int Price, Stored, Arrow;
            public bool CantPay;
        }

        readonly List<(string name, Tool[] tools)> _groups = new List<(string, Tool[])>();
        readonly List<Button> _buttons = new List<Button>();
        readonly Stack<string> _undo = new Stack<string>(), _redo = new Stack<string>();
        List<string> _problems = new List<string>();
        List<Tile> _floating = new List<Tile>();
        List<(string text, List<Node> nodes)> _loose = new List<(string, List<Node>)>(); // traps that would never go off
        bool _toldOld; // that burglars still get the old house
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
            try
            {
                builder.Setup();
            }
            catch
            {
                Destroy(builder.gameObject); // or its camera stays up, with nothing but blue in it
                throw;
            }
            return builder;
        }

        void Setup()
        {
            _eyes = new GameObject("Builder's eyes").AddComponent<Camera>();
            Look.Bloom(_eyes);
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
            _eraser = EraseTool();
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
            StopNaming();
            if (_view) Destroy(_view.gameObject);
            if (_ghost) Destroy(_ghost);
            if (_money) Destroy(_money.gameObject);
        }

        // Saving

        static string PathOf(int slot) => Path.Combine(Servers.Folder, $"house-{slot + 1}.txt");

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
            string no = same ? null : HouseRules.Blocks(HouseFile.Read(before), House);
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
        void Rebuild()
        {
            _wireFrom = null;
            _aiming = null;
            _problems = HouseRules.Problems(House);
            _floating = HouseRules.Floating(House);
            _loose = LooseWires.Find(House);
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

        /// <summary>There's a house, and no way into it yet. Nothing else matters until there is.</summary>
        bool NeedsDoor => House.Rooms.Count > 0 && !House.TryGetFrontDoor(out _, out _) && FrontDoor != null;

        Tool FrontDoor => _groups.SelectMany(g => g.tools).FirstOrDefault(t => t.Name == "Front door");

        /// <summary>Straight to it, wherever they were.</summary>
        void PickFrontDoor()
        {
            var door = FrontDoor;
            _group = _groups.FindIndex(g => g.tools.Contains(door));
            _scroll = 0;
            Pick(door);
            GoTo(0);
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
                EdgeTool("Front door", "Click an outside wall on the ground floor. A house has one", EdgeKind.FrontDoor),
                new Tool { Name = "Floor", Pieces = new[] { "floor" }, Tip = "Drag out some floor", Drags = true, Preview = ShowTiles, Use = AddFloor },
                new Tool { Name = "Wall", Pieces = new[] { "wall" }, Tip = "Drag along the grid lines", Drags = true, Preview = ShowWalls, Use = () => { foreach (var e in DraggedWalls()) AddEdge(e, false); } },
                new Tool { Name = "Steel wall", Pieces = new[] { "steel_wall" }, Tip = "Drag along the grid lines. Looks like any wall, until somebody tries to saw through it", Drags = true, Preview = ShowWalls,
                    Use = () => { foreach (var e in DraggedWalls().ToList()) if (!House.Edges.Any(o => o.SamePlace(e) && !o.IsWall)) AddEdge(new Edge(e.X, e.Z, e.AlongX, EdgeKind.SteelWall, e.Y), true); } },
                EdgeTool("Window", "Click a grid line", EdgeKind.Window),
                shop ? DriveThruTool() : null, // (Issue 51)
                EdgeTool("Doorway", "Click a grid line", EdgeKind.Doorway),
                EdgeTool("Door", "Click a grid line", EdgeKind.Door),
                EdgeTool("Locked door", "Click a grid line. You have the key. A burglar needs picks, or another way in", EdgeKind.LockedDoor),
                new Tool { Name = "Stairs", Pieces = new[] { "stairs" }, Tip = "Click to place    R turn    Needs four floor tiles, and opens the floor above them", Preview = () => ShowStairs(false), Use = () => AddStairs(false) },
                new Tool { Name = "Spiral stairs", Pieces = new[] { "stairs" }, Tip = "Click to place    R turn    Needs a square of four floor tiles", Preview = () => ShowStairs(true), Use = () => AddStairs(true) },
                EraseTool(),
            }.Where(t => t != null).ToArray()));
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
            }.Concat(shop ? new Tool[0] : new[] { LookTool("Christmas lights", () => House.RoofLights, () => House.RoofLights = !House.RoofLights) })
                .Concat(!(_home?.House is { } mine) || mine.Coal.Count == 0 && mine.Card == null ? new Tool[0] : new[] { LookTool(SweepUp, () => House.Coal.Count == 0 && House.Card == null, () => { House.Coal.Clear(); House.Card = null; Sounds.PlayFlat("coal_drop"); }) }).ToArray()));
            if (!shop)
            {
                _groups.Add((Painting, PaintTools().ToArray()));
                _groups.Add((Papering, PaperTools().ToArray()));
                if (HouseView.AllFloorings.Any()) _groups.Add((Flooring, FloorTools().ToArray()));
            }
            // The register's a valuable like any other, but a shop can't do without one.
            var kind = House?.Business;
            bool IsFitting(Catalog c) => c.Id == "cash_register" || c.Group == Catalog.ShopFittings && (kind == null || kind.Fits(c.Id));
            if (shop) _groups.Add((Catalog.ShopFittings, Catalog.All.Where(IsFitting).OrderBy(c => Business.IsCounter(c.Id) ? 0 : c.IsLoot ? 1 : 2).Select(ItemTool).Append(EraseTool()).ToArray()));
            MakeTrapTools();
            foreach (var group in Catalog.All.Where(c => !c.IsShut && (!c.IsTrophy || _home != null && _home.Purse.Stored(c.Id) > 0 || _home?.House?.Furniture.Any(f => f.Id == c.Id) == true) && c.Group != Catalog.ShopFittings && (c.Group != Catalog.Christmas || Season.IsChristmas(DateTime.UtcNow)) && !(shop && (c.Id == Catalog.Vault || c.Id == "cash_register" || Catalog.IsCash(c.Id)))).GroupBy(c => c.Group)) _groups.Add((group.Key, group.Select(ItemTool).Concat(group.Key == Dogs.Group ? DogTools() : group.Key == Pets.Group ? new[] { CatTool() } : new Tool[0]).Append(EraseTool()).ToArray()));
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
            _groups.Add(("Traps", TrapKit.All.Select(KitTool).Concat(new[]
            {
                new Tool { Name = "Pit", Pieces = new[] { "pit" }, Tip = "Drag. Deadly on the ground floor. Upstairs, it drops people into the room below", Drags = true, Preview = () => ShowTraps(House.Pits), Use = AddPits },
                new Tool { Name = "Trapdoor", Pieces = new[] { "trapdoor" }, Tip = "Drag over floor. Looks like floor until something it's wired to goes off", Drags = true, Preview = () => ShowTraps(House.Trapdoors),
                    Use = () => { foreach (var t in DraggedTiles()) AddTrap(t, House.Trapdoors); } },
                EdgeTool("Slamming door", "Click a grid line. Steel, and open until something it's wired to goes off", EdgeKind.SlamDoor),
                new Tool { Name = "Tripwire", Pieces = new[] { "tripwire" }, Tip = "Click a floor tile    R turn    Once per break-in. Easy to jump, if they see it", Preview = ShowTripwire, Use = AddTripwire },
                new Tool { Name = "Snare", Pieces = new[] { "snare" }, Tip = "Click a floor tile. Strings people up by the ankle. Once per break-in, and needs no power", Preview = () => ShowTrap(House.Snares), Use = () => { if (_onLot) Change(() => AddTrap(Under, House.Snares)); } },
                new Tool { Name = "Pressure plate", Pieces = new[] { "plate" }, Tip = "Click a floor tile. Wire it to something, or leave it as a bluff", Preview = () => ShowTrap(House.Plates), Use = () => { if (_onLot) Change(() => AddTrap(Under, House.Plates)); } },
                new Tool { Name = "Electric floor", Pieces = new[] { "electric" }, Tip = "Drag over floor. Harmless until something it's wired to goes off", Drags = true, Preview = () => ShowTraps(House.ElectricFloors),
                    Use = () => { foreach (var t in DraggedTiles()) AddTrap(t, House.ElectricFloors); } },
                HangTool("Falling piano", "Waits at the ceiling until something it's wired to goes off. Once per break-in, and anyone who looks up can see it", HangingKind.Piano),
                HangTool("Paint cans", "Swing through when something they're wired to goes off, and knock people flat. They can be ducked", HangingKind.Cans),
                GearTool("Gas", "Fills a closed room when something it's wired to goes off. An open way outside clears it in seconds", GearKind.Gas),
                GearTool("Smoke machine", "Sits on the floor in front of it. Fills the room with smoke nobody can see through when something it's wired to goes off", GearKind.Smoke),
                GearTool("Motion sensor", "Goes off when somebody moves in front of it, unless they crouch", GearKind.Sensor),
                WireTool(),
                EraseTool(),
            }).ToArray()));
            _groups.Add(("Wiring", new[]
            {
                WireTool(),
                GearTool("Switch", "Passes it on for as long as it's on. Anybody can flip it", GearKind.Switch),
                GearTool("Timer", "Waits, then passes it on    R how long", GearKind.Timer),
                GearTool("Only if all", "Passes it on only while everything wired to it is going off", GearKind.Both),
                GearTool("Opposite", "On until something wired to it goes off, then off", GearKind.Not),
                GearTool("Blackout", "Puts out every light in the house", GearKind.Blackout),
                GearTool("Breaker box", "Anything electric needs one, and stops if somebody finds it. A house has one", GearKind.Breaker),
                GearTool("Decoy breaker box", "Looks and sounds like the real one. Does nothing at all", GearKind.Decoy),
                EraseTool(),
            }));
            _groups.Add(("Security", new[]
            {
                new Tool { Name = "Camera", Pieces = new[] { "camera" }, Tip = $"Click a wall or a corner, then click what it should watch. Needs a breaker box. Up to {HouseLayout.MaxCameras - 1}", OnWalls = true, Preview = ShowCamera, Use = UseCamera },
                new Tool { Name = "Alarm panel", Pieces = new[] { "panel" }, Tip = "Calls the police when somebody breaks in. Click a wall. A house has one", OnWalls = true, Preview = () => ShowMounted(MountHeight, new Vector3(0.2f, 0.26f, 0.05f)), Use = () => AddPanel(false) },
                new Tool { Name = "Monitored alarm", Pieces = new[] { "panel_watched" }, Tip = "An alarm panel that also calls the police if somebody cuts its wire outside. Click a wall. A house has one", OnWalls = true, Preview = () => { ShowMounted(MountHeight, new Vector3(0.2f, 0.26f, 0.05f)); if (House.Business != null) _why = NoWire; }, Use = () => AddPanel(true) },
                new Tool { Name = "Ceiling light", Pieces = new[] { "light" }, Tip = $"Click a floor tile. Up to {HouseLayout.MaxLights}", Preview = ShowLight, Use = AddLight },
                GearTool("Flood light", "Lights up everything in front of it when something it's wired to goes off. Nobody can hide in it", GearKind.Floodlight),
                GearTool("Strobe light", "Flashes when something it's wired to goes off", GearKind.Strobe),
                GearTool("Beacon", "A red light that goes round when something it's wired to goes off", GearKind.Beacon),
                GearTool("Search light", "Stands on the floor and sweeps the room when something it's wired to goes off. Nobody can hide in it", GearKind.Searchlight),
                WireTool(),
                EraseTool(),
            }));
        }

        /// <summary>A trap that comes wired. The arrow's the way they'd have to be walking.</summary>
        Tool KitTool(TrapKit kit) => new Tool
        {
            Name = kit.Name, Tip = (kit.OnWall ? "Click a wall. " : "Click a floor tile    R turn    ") + kit.Tip + ". Already wired", Pieces = kit.Pieces, OnWalls = kit.OnWall,
            Also = () => TrapKit.NeedsBreaker(House) ? Shop.PieceOf(GearKind.Breaker) : null,
            Preview = () =>
            {
                KitHere(kit, out var spot, out _, out _);
                if (spot == null) return;
                var color = spot.Why == null ? Good : Wrong;
                if (kit.OnWall)
                {
                    foreach (var gear in new[] { spot.Sensor, spot.Gas }) Block(gear.Mount.ToUnity() + Quaternion.Euler(0, gear.Yaw, 0) * Vector3.forward * 0.05f, new Vector3(0.26f, 0.32f, 0.1f), color, gear.Yaw);
                    if (spot.Why == null) Line(spot.Sensor.Mount.ToUnity(), spot.Gas.Mount.ToUnity(), Gui.Accent);
                    return;
                }
                Vector3 from = spot.Trigger.Tile.Center.ToUnity(), to = spot.Trap.Tile.Center.ToUnity(), ahead = (to - from).normalized, side = Quaternion.Euler(0, 90, 0) * ahead, up = Vector3.up * 0.25f;
                foreach (var at in new[] { from, to }) Block(at + Vector3.up * 0.06f, new Vector3(0.96f, 0.1f, 0.96f), color);
                Vector3 tip = to + ahead * 0.3f + up;
                Line(from - ahead * 0.9f + up, tip, Gui.Accent);
                foreach (int way in new[] { -1, 1 }) Line(tip, tip - ahead * 0.3f + side * way * 0.25f, Gui.Accent);
            },
            Use = () =>
            {
                if (!KitHere(kit, out _, out var at, out int turn)) return;
                bool breaker = TrapKit.NeedsBreaker(House);
                int done = _undo.Count;
                Change(() => kit.Place(House, at, turn));
                if (_undo.Count == done || !breaker) return;
                var box = House.Gears.FindIndex(g => g.Kind == GearKind.Breaker);
                if (box >= 0) (_sorry, _sorryUntil, _isGood) = ($"It came with a breaker box ({HouseRules.Place(House.Gears[box].Mount)})", Time.unscaledTime + 5, true);
            },
        };

        /// <summary>Spot is null if it isn't over anything a kit could go on.</summary>
        bool KitHere(TrapKit kit, out TrapKit.Spot spot, out Tile at, out int turn)
        {
            (spot, at, turn) = (null, Under, _turn & 3);
            if (kit.OnWall)
            {
                if (!GearHere(GearKind.Sensor, out var sensor)) return false;
                (at, turn) = (sensor.Tile, sensor.Turn);
            }
            else if (!_onLot)
            {
                _why = "That's off your property";
                return false;
            }
            spot = kit.Find(House, at, turn);
            _why = spot.Why;
            return _why == null;
        }

        Tool FenceTool(string name, string tip, FenceStyle style) => new Tool
        {
            Name = name, Tip = "Drag along the grid lines in the yard. " + tip, Drags = true, InYard = true, Pieces = new[] { Shop.PieceOf(style) },
            Preview = () => ShowFence(style), Use = () => AddFence(style),
        };

        static readonly int[] Waits = { 3, 5, 10, 15, 30, 1, 2 };
        int Wait => Waits[_turn % Waits.Length];

        Tool WireTool() => new Tool { Name = "Wire", Tip = "Click a trap and what sets it off, either one first. Do it again to unwire them", Preview = ShowWire, Use = UseWire };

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

        /// <summary>Names the cat in whichever bed or tree gets clicked. (Issue 79)</summary>
        Tool CatTool() => new Tool
        {
            Name = "Name a cat", Tip = "Click its bed or its tree",
            Preview = () =>
            {
                if (CatUnderMouse() is { } home) Block(home.Position.ToUnity() + Vector3.up * home.Box.Y / 2, home.Box.ToUnity() + Vector3.one * 0.06f, Good, home.Yaw);
            },
            Use = () => { if (CatUnderMouse() is { } home) StartNaming(home); },
        };

        Placed CatUnderMouse() => FindMovable()?.Thing is Placed thing && Pets.HasCat(thing) ? thing : null;

        Placed _cat; // whose name it is, or null for the dog's
        string _naming;

        /// <summary>Your keys are going somewhere else.</summary>
        public bool HasScreen => _money || _naming != null;

        /// <summary>Esc: closes whatever's open over the house. False if nothing is.</summary>
        public bool Back()
        {
            if (_money) return _money.PutAway();
            if (_naming != null) StopNaming();
            else if (_menu) _menu = false;
            else return false;
            return true;
        }

        void StartNaming(Placed cat = null)
        {
            if (_naming == null) Keys.Typed += TypeName;
            _cat = cat;
            _naming = cat != null ? cat.Called ?? "" : House.Dog.Name;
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
        bool NameThePet()
        {
            if (_naming == null) return false;
            if (Keys.Backspace && _naming.Length > 0) _naming = _naming.Substring(0, _naming.Length - 1);
            if (!Keys.Enter && !Keys.Click) return true;
            string name = _naming;
            StopNaming();
            if (_cat != null) Change(() => Pets.Name(_cat, name));
            else if (House.Dog != null && name.Trim() != "") Change(() => House.Dog = new DogDef(House.Dog.Coat, Dogs.Clean(name)));
            return true;
        }

        const string SweepUp = "Sweep up the coal";

        static Tool LookTool(string name, Func<bool> on, Action now) => new Tool { Name = name, On = on, Now = now };

        const string Painting = "Paint", Papering = "Wallpaper", Flooring = "Floors", ForMe = "Pick for me";
        int _part; // which part of the house the paint's for

        /// <summary>A tile for every color there is, and one for leaving the part as it comes.</summary>
        IEnumerable<Tool> PaintTools()
        {
            yield return new Tool { Name = "As built", Tip = "The color it comes in", On = () => House.Paint[_part] < 0, Now = () => House.Paint[_part] = -1 };
            for (int i = 0; i < HouseView.PaletteColors.Length; i++)
            {
                int cell = i;
                var (name, color) = HouseView.PaletteColors[i];
                yield return new Tool
                {
                    Name = char.ToUpperInvariant(name[0]) + name.Substring(1).Replace('_', ' '), Tip = "Pick a part, then a color", Swatch = color,
                    On = () => House.Paint[_part] == cell, Now = () => House.Paint[_part] = cell,
                };
            }
        }

        /// <summary>A tile for every wallpaper, and for bare walls, and for leaving it up to the house.</summary>
        IEnumerable<Tool> PaperTools()
        {
            yield return PaperTool(ForMe, null);
            yield return PaperTool("Bare walls", HouseLayout.Bare);
            foreach (var paper in HouseView.AllPapers)
            {
                var words = paper.name.Split('_').Skip(2).ToList(); // wallpaper_012_polka_small_2: polka small, the second
                string name = string.Join(" ", words.Take(words.Count - 1));
                yield return PaperTool(char.ToUpperInvariant(name[0]) + name.Substring(1), paper.name, paper);
            }
        }

        /// <summary>A tile for plain floor, and one for every kind of floor there's a picture of.</summary>
        IEnumerable<Tool> FloorTools()
        {
            yield return PaperTool(ForMe, null, null, true);
            yield return PaperTool("Plain floor", HouseLayout.Bare, null, true);
            foreach (var floor in HouseView.AllFloorings)
            {
                var words = floor.name.Split('_').Skip(2).ToList(); // floor_075_shag_carpet_1: shag carpet
                string name = string.Join(" ", words.Take(words.Count - 1)).Replace(" 9in ", " 9\" ").Replace("vct", "VCT");
                yield return PaperTool(char.ToUpperInvariant(name[0]) + name.Substring(1), floor.name, floor, true);
            }
        }

        /// <summary>Puts up a wallpaper or lays a floor in the room that's clicked. Null takes it back to how it'd be.</summary>
        Tool PaperTool(string name, string id, Texture2D paper = null, bool floor = false) => new Tool
        {
            Name = name, Paper = paper,
            Tip = id == null ? "Click a room. It gets one to go with the house" : floor ? "Click a room to lay it" : "Click a room to paper it",
            Preview = ShowRoom,
            Use = () =>
            {
                var room = RoomUnder();
                if (room.Count == 0) return;
                var looks = floor ? House.Floorings : House.Papers;
                Change(() =>
                {
                    looks.RemoveAll(p => room.Contains(p.Item2));
                    if (id != null) looks.Add((id, Under));
                });
            },
        };

        HashSet<Tile> RoomUnder() => _onLot ? HouseView.RoomOf(_enclosed, HouseView.Shut(House), Under) : new HashSet<Tile>();

        void ShowRoom()
        {
            var room = RoomUnder();
            if (room.Count == 0)
            {
                if (_onLot) _why = "That has to go in a room with walls all the way round";
                ShowTile();
                return;
            }
            foreach (var t in room) Block(t.Center.ToUnity() + Vector3.up * 0.04f, new Vector3(0.96f, 0.1f, 0.96f), Good);
        }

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

        /// <summary>A shop's window, made a drive-thru: an outside wall on the ground floor. (docs/plan-unused-models.md)</summary>
        Tool DriveThruTool() => new Tool
        {
            Name = "Drive-thru window", Tip = "Click an outside wall on the ground floor. Shops only", Pieces = new[] { Shop.PieceOf(EdgeKind.Window) },
            Preview = () =>
            {
                if (House.Business == null) _why = "Only a shop has a drive-thru";
                else if (_story > 0) _why = "It goes on the ground floor";
                else if (NearestEdge(EdgeKind.Window, out var e)) ShowEdge(e, true);
            },
            Use = () =>
            {
                if (House.Business == null || _story > 0 || !NearestEdge(EdgeKind.Window, out var e)) return;
                Change(() =>
                {
                    AddEdge(e, true);
                    House.DriveThrus.Add((e.X, e.Z, e.Y, e.AlongX));
                });
            },
        };

        Tool ItemTool(Catalog item) => new Tool
        {
            Name = item.IsLoot ? $"{item.Shown}  ${Shop.PriceOf(item.Id):n0}" : item.Shown, Label = item.Shown, Item = item, Pieces = new[] { item.Id }, OnWalls = item.OnWall || item.OnWindow,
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
        bool OnWall(float height, out Vector3 at, out float yaw, EdgeKind kind = EdgeKind.Wall, Catalog item = null)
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
            bool narrow = false, full = false;
            if (wall && item != null)
            {
                var (fits, clear, y) = (at.ToRules(), at.ToRules(), at.y);
                narrow = !HouseRules.FitOnWall(House, ref fits, yaw, item.Box.X);
                full = !narrow && !HouseRules.FitOnWall(House, ref clear, yaw, item.Box.X, House.Loot.Where(l => l.OnWall && !l.InVault && l.Inside == null).Cast<Placed>().Concat(House.Furniture.Where(Hangs))
                    .Where(p => Mathf.Abs(p.Position.Y - y) < (p.Box.Y + item.Box.Y) / 2).Select(p => (p.Position, p.Box.X)));
                if (!narrow) at = (full ? fits : clear).ToUnity();
            }
            var spot = at;
            bool taken = full || House.Cameras.Select(c => c.Mount).Concat(House.Gears.Select(g => g.Mount)).Concat(House.Loot.Where(l => l.OnWall).Select(l => l.Position))
                .Concat(House.Furniture.Where(Hangs).Select(f => f.Position))
                .Append(House.HasAlarmPanel ? House.AlarmPanel : new System.Numerics.Vector3(0, -99, 0))
                .Any(p => Vector3.Distance(p.ToUnity(), spot) < 0.5f);
            _why = !wall ? !_onLot ? "That's off your property" : kind == EdgeKind.Window ? "There's no window there. Point at one" : "There's no wall there. Point at one" : narrow ? "It's too wide for that bit of wall" : taken ? "Something's already hanging there" : null;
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
            if (item.OnWall) return OnWall(item.HangsAt, out at, out yaw, item: item);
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

        bool StairsHere(bool spiral, out Stairs stairs)
        {
            var here = stairs = new Stairs(Under, _turn, spiral);
            return _onLot && _story < HouseLayout.MaxStories - 1 && stairs.Tiles.All(t => House.Floors.Contains(t) && !House.Stairs.Any(s => s.Tiles.Contains(t)));
        }

        void AddStairs(bool spiral)
        {
            if (StairsHere(spiral, out var stairs)) Change(() => House.Stairs.Add(stairs));
        }

        /// <summary>A tile has room for one thing that does something.</summary>
        void AddTrap(Tile tile, List<Tile> to)
        {
            if (!House.Floors.Contains(tile) || to.Contains(tile)) return;
            ClearTrap(tile);
            to.Add(tile);
        }

        bool ClearTrap(Tile tile) =>
            House.Plates.Remove(tile) | House.ElectricFloors.Remove(tile) | House.Trapdoors.Remove(tile) | House.Snares.Remove(tile) | House.Tripwires.RemoveAll(t => t.Tile.Equals(tile)) > 0;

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
            ShowTrap(House.Tripwires.Where(t => t.AlongX == (_turn % 2 == 0)).Select(t => t.Tile).ToList());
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
            if (!(NodeUnderMouse() is Node here))
            {
                if (_why == null) Refuse("Click a trap, or something that sets one off");
                return;
            }
            var nodes = House.Nodes();
            var (sends, listens) = nodes[here];
            var (first, second) = _wireFrom is Node picked && nodes.TryGetValue(picked, out var its) && !picked.Equals(here)
                ? its.sends && listens ? (picked, here) : sends && its.listens ? (here, picked) : (here, here) : (here, here);
            if (first.Equals(second))
            {
                // Nothing to join yet, or two that can't be, so it starts again from this one.
                _wireFrom = _wireFrom is Node old && old.Equals(here) ? (Node?)null : here;
                return;
            }
            var from = _wireFrom;
            Change(() =>
            {
                if (House.Wires.RemoveAll(w => w.From.Equals(first) && w.To.Equals(second)) == 0) House.Wires.Add(new Wire(first, second));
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
            else if (House.Cameras.Count < HouseLayout.MaxCameras && CameraSpot(out var at, out float yaw) && HasPower())
                _aiming = new CameraDef { Mount = at.ToRules(), MountYaw = yaw };
        }

        /// <summary>Where a camera would go: in the corner nearest the mouse if there's one close by, or else on the wall.</summary>
        bool CameraSpot(out Vector3 at, out float yaw)
        {
            var corner = new Vector3(Mathf.Round(_point.x), FloorHeight, Mathf.Round(_point.z));
            var off = _point - corner;
            if (_onLot && new Vector2(off.x, off.z).magnitude < 0.45f && Mathf.Abs(off.x) > 0.01f && Mathf.Abs(off.z) > 0.01f)
            {
                var way = new Vector3(Mathf.Sign(off.x), 0, Mathf.Sign(off.z));
                at = corner + way * HouseRules.CornerOut + Vector3.up * CameraHeight;
                yaw = Mathf.Repeat(Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 360);
                var spot = at;
                if (HouseRules.InACorner(House, at.ToRules(), yaw))
                {
                    bool taken = House.Cameras.Any(c => Vector3.Distance(c.Mount.ToUnity(), spot) < 0.4f);
                    _why = taken ? "Something's already hanging there" : null;
                    return !taken;
                }
            }
            return OnWall(CameraHeight, out at, out yaw);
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

        const string NoWire = "A shop's alarm has no wire outside. Use a plain one";

        void AddPanel(bool watched)
        {
            if (watched && House.Business != null || !OnWall(MountHeight, out var at, out float yaw)) return;
            Change(() =>
            {
                (House.HasAlarmPanel, House.AlarmWatched) = (true, watched);
                House.AlarmPanel = at.ToRules();
                House.AlarmPanelYaw = yaw;
            });
        }

        void ShowLight()
        {
            ShowTile();
            _why = !_onLot ? "That's off your property" : House.Lights.Count >= HouseLayout.MaxLights ? $"A house can have {HouseLayout.MaxLights} ceiling lights, and this one does" : !House.Floors.Contains(Under) ? "It has to go over some floor"
                : House.Lights.Any(l => Tile.At(l).Equals(Under)) ? "There's already a light there" : House.Hangings.Any(h => h.Tile.Equals(Under)) ? "There's something hanging there" : null;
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

        /// <summary>Says why, for a click that did nothing.</summary>
        void Refuse(string why)
        {
            (_sorry, _sorryUntil, _isGood) = (why, Time.unscaledTime + 3, false);
            Sounds.PlayFlat("ui_denied");
        }

        string WhyNoTrap(Tile tile, List<Tile> same) => House.Stairs.Any(s => s.Tiles.Contains(tile)) ? "It can't go on the stairs" : same.Contains(tile) ? "There's already one there"
            : !House.Floors.Contains(tile) ? House.Pits.Contains(tile) ? "There's a pit there" : "It has to go on some floor" : null;

        void ShowTrap(List<Tile> same)
        {
            ShowTile();
            _why = _onLot ? WhyNoTrap(Under, same) : "That's off your property";
        }

        /// <summary>One that's dragged out. It's only wrong if none of it can go there.</summary>
        void ShowTraps(List<Tile> same)
        {
            ShowTiles();
            if (!_onLot && !_dragging) return;
            var each = DraggedTiles().Select(t => WhyNoTrap(t, same)).ToList();
            _why = each.All(w => w != null) ? each[0] : null;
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

        void ShowStairs(bool spiral)
        {
            if (!_onLot) return;
            bool good = StairsHere(spiral, out var stairs);
            if (!good)
                _why = _story >= HouseLayout.MaxStories - 1 ? "That's as high as it goes" : stairs.Tiles.Any(t => House.Stairs.Any(s => s.Tiles.Contains(t))) ? "There are already stairs there"
                    : spiral ? "It needs a square of four floor tiles" : "It needs four floor tiles in a row";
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
                bool spot = CameraSpot(out var at, out float yaw);
                if (House.Cameras.Count >= HouseLayout.MaxCameras) (spot, _why) = (false, $"A house can have {HouseLayout.MaxCameras - 1} cameras, and this one does");
                if (_onLot) Block(at + Quaternion.Euler(0, yaw, 0) * Vector3.forward * 0.2f, new Vector3(0.2f, 0.2f, 0.4f), spot ? Good : Wrong, yaw);
                if (_why == null) HasPower();
                return;
            }
            bool good = Aim(out var target);
            if (!good) _why = "It can't see that from there";
            Line(_aiming.Mount.ToUnity(), target, good ? Gui.Accent : Gui.Bad);
        }

        void ShowWire()
        {
            if (NodeUnderMouse() is Node here) Block(EndOf(here), here.Part == Node.OnWall || here.Part == Node.OnCeiling ? Vector3.one * 0.36f : new Vector3(0.8f, 0.1f, 0.8f), Good);
            else
            {
                ShowTile();
                if (_onLot && (House.Pits.Contains(Under) || House.Snares.Contains(Under))) _why = "This one works by itself";
            }
            if (_wireFrom is Node from) Line(EndOf(from) + Vector3.up * 0.08f, _point + Vector3.up * 0.2f, Gui.Accent);
        }

        void ShowPlans()
        {
            foreach (var t in _floating.Where(t => t.Y == _story)) Block(t.Center.ToUnity() + Vector3.up * 0.04f, new Vector3(0.96f, 0.1f, 0.96f), Wrong);
            if (_story == 0 && _tool.Name == "Front door" && NeedsDoor)
                foreach (var e in HouseRules.DoorSpots(House))
                {
                    ShowEdge(e);
                    // And a bright strip along the top, which is most of what there is to see from up here.
                    var top = e.Center.ToUnity() + Vector3.up * ((WallsUp ? HouseLayout.StoryHeight : 1.2f) + 0.12f);
                    var half = (e.AlongX ? Vector3.right : Vector3.forward) * 0.44f;
                    Line(top - half, top + half, new Color(0.03f, 0.36f, 0.1f), 0.24f); // dark, because a glow comes out two and a half times as bright
                }
            foreach (var node in _loose.SelectMany(l => l.nodes).Where(n => n.Tile.Y == _story))
                Block(EndOf(node), node.Part == Node.OnWall || node.Part == Node.OnCeiling ? Vector3.one * 0.4f : new Vector3(0.96f, 0.1f, 0.96f), Loose);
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
            Photograph();
            LayOutButtons();

            if (NameThePet()) return;
            HearPutBack();
            if (_lift != null && Keys.Down(Act.Undo)) PutBack();
            else if (Keys.Down(Act.Undo)) Step(_undo, _redo);
            else if (Keys.Down(Act.Redo) && _lift == null) Step(_redo, _undo);
            else if (Keys.Down(Act.Move)) Pick(_mover);
            else if (Keys.Down(Act.FloorDown)) GoTo(_story - 1);
            else if (Keys.Down(Act.FloorUp)) GoTo(_story + 1);
            else if (Keys.Down(Act.Turn)) _turn++;
            else if (Keys.Down(Act.Remove)) Pick(Eraser);
            else if (Keys.Down(Act.WallHeight))
            {
                _tallWalls = !WallsUp;
                Rebuild();
            }

            Point();
            bool overPanel = OverPanels();
            if (_ghost) _ghost.SetActive(_onLot && !overPanel);
            ShowPlans();
            _why = null;
            if (!overPanel || _dragging) _tool.Preview();

            bool fresh = Time.frameCount <= _wokeOn + 1; // the click that closed the pause screen
            if (Keys.Click && !fresh)
            {
                if (_menu && !_menuArea.Contains(Gui.Pointer) && !_housesButton.Contains(Gui.Pointer)) _menu = false;
                if (overPanel)
                {
                    int hit = _buttons.FindLastIndex(b => b.Area.Contains(Gui.Pointer));
                    var button = hit >= 0 ? _buttons[hit] : default;
                    if (hit >= 0 && !button.Faded && !button.Keeps) PutBack();
                    if (hit >= 0 && !button.Faded) button.Press?.Invoke();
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
                bool bad = _why != null;
                int done = _undo.Count;
                Change(_tool.Use);
                if (bad && _undo.Count == done) Sounds.PlayFlat("ui_denied");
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
            if (wheel != 0 && new Rect(Margin, Shelf.y + 40, TabSide, Shelf.height - 40).Contains(Gui.Pointer))
            {
                _tabScroll -= Math.Sign(wheel); // the tabs down the side (Issue 41)
                wheel = 0;
            }
            if (wheel != 0 && Shelf.Contains(Gui.Pointer))
            {
                _scroll -= Math.Sign(wheel);
                wheel = 0;
            }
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

        const float Margin = 10, TabSide = 46, TileWidth = 86, TileHeight = 124, Gap = 6, SideWidth = 290;
        const int Columns = 3;

        /// <summary>Where the pieces you can build are, by the tabs down the left.</summary>
        Rect Shelf => new Rect(Margin + TabSide - 2, Margin, Columns * TileWidth + (Columns - 1) * Gap + 24, 720 - Margin * 2 - 26);

        Rect Grid => new Rect(Shelf.x + 12, Shelf.y + 40, Shelf.width - 24, Shelf.height - 40 - 58);

        /// <summary>The house: what's wrong with it, and proving it.</summary>
        Rect Side => new Rect(Gui.Width - Margin - SideWidth, 66, SideWidth, 470);

        /// <summary>Not enough room across the top for the stories and the money side by side.</summary>
        bool Narrow => Side.x - Shelf.xMax - 24 < StoryWidth;

        const float StoryWidth = 580;

        Rect StoryBar => Narrow ? new Rect(Shelf.xMax + 12, Margin, StoryWidth, 48) : new Rect((Shelf.xMax + Side.x - StoryWidth) / 2, Margin, StoryWidth, 48);

        Rect MoneyBox => Narrow ? new Rect(Side.x, Side.yMax + 8, SideWidth, 48) : new Rect(Side.x, Margin, SideWidth, 48);

        Rect ToolBar
        {
            get
            {
                float left = Shelf.xMax + 12, right = Side.x - 12, wide = Mathf.Min(640, right - left);
                return new Rect((left + right - wide) / 2, 720 - Margin - 24 - 78, wide, 78);
            }
        }

        /// <summary>The corner under the house, with nothing else in it. The first night's note goes there, and while it's up it's a panel like the rest.</summary>
        public Rect NoteSpot
        {
            get
            {
                float top = (Narrow ? MoneyBox.yMax : Side.yMax) + 8;
                return new Rect(Side.x, top, SideWidth, 720 - Margin - top);
            }
        }
        public bool HasNote;

        /// <summary>Between the panels and above the tool, for whatever the man on the phone's saying.</summary>
        public Rect TalkSpot => new Rect(Shelf.xMax + 12, StoryBar.yMax, Side.x - Shelf.xMax - 24, ToolBar.y - 10 - StoryBar.yMax);

        enum Kind { Plain, Tile, Tab, Main, Arrow, Swatch }

        readonly List<Rect> _panels = new List<Rect>();
        int _scroll, _tabScroll, _photographed = -1;
        bool _menu; // the houses you can start from are showing
        Rect _menuArea, _housesButton;

        /// <summary>The groups that get a tab. The ready-made houses are for starting over, behind a button.</summary>
        List<int> Tabs => Enumerable.Range(0, _groups.Count).Where(i => _groups[i].name != "Ready-made").ToList();

        /// <summary>What a group has in it to put down. Remove has its own button.</summary>
        Tool _eraser;

        /// <summary>What Remove picks up. Paint, wallpaper, and floors have none of their own.</summary>
        Tool Eraser => _groups[_group].tools.FirstOrDefault(t => t.Name == "Remove") ?? _eraser;

        List<Tool> Placeable => _groups[_group].tools.Where(t => t.Name != "Remove").ToList();

        bool OverPanels() => _panels.Any(p => p.Contains(Gui.Pointer)) || _buttons.Any(b => b.Area.Contains(Gui.Pointer));

        int PriceOf(Tool tool) => _home == null || tool.Pieces == null ? 0 : tool.Pieces.Sum(Shop.PriceOf) + (tool.Also?.Invoke() is { } also && _home.Purse.Stored(also) == 0 ? Shop.PriceOf(also) : 0);

        int StoredOf(Tool tool) => _home == null || tool.Pieces == null || tool.Also?.Invoke() is { } also && _home.Purse.Stored(also) == 0 ? 0 : tool.Pieces.Min(p => _home.Purse.Stored(p));

        /// <summary>The model a piece is photographed as, for its tile.</summary>
        static string ModelOf(Tool tool) => tool.Item?.Model ?? tool.Name switch
        {
            "Room" or "Floor" => "floor_plain",
            "Wall" or "Steel wall" or "Plain walls" => "wall_plain",
            SweepUp => "coal_pile",
            "Window" => "wall_window",
            "Drive-thru window" => "wall_drive_thru",
            "Doorway" or "Door" => "doorway_plain",
            "Locked door" => "deadbolt",
            "Front door" => "wall_brick_doorway",
            "Slamming door" => "slam_door_panel",
            "Stairs" => "stairs_straight",
            "Spiral stairs" => "stairs_spiral",
            "Smoke machine" => "smoke_machine",
            "Wood fence" => "fence_panel",
            "Chain link" => "fence_chain_panel",
            "White picket" => "fence_picket_panel",
            "Hedge" => "hedge",
            "Gate" => "fence_gate",
            "Siding walls" => "wall_siding",
            "Brick walls" => "wall_brick",
            "Pitched roof" => "roof_gable",
            "Pit" => "pit_side",
            "Trapdoor" or "Trapdoor kit" => "trapdoor_flap",
            "Tripwire" => "tripwire_peg",
            "Pressure plate" => "plate_pressure",
            "Snare" => "snare_trap",
            "Flood light" => "floodlight",
            "Strobe light" => "strobe_light",
            "Beacon" => "beacon_light",
            "Search light" => "searchlight",
            "Electric floor" => "floor_electric",
            "Falling piano" => "piano",
            "Paint cans" or "Paint can kit" => "paint_can",
            "Gas kit" => "gear_gas",
            "Wire" => "wire_straight",
            "Camera" => "camera_indoor",
            "Alarm panel" or "Monitored alarm" => "alarm_panel",
            "Ceiling light" => "ceiling_light",
            "Decoy breaker box" => "gear_breaker",
            _ => tool.Pieces?.FirstOrDefault(),
        };

        /// <summary>The picture on a group's tab.</summary>
        static string GroupIcon(string group) => group switch
        {
            "Building" => "walls",
            "Outside" => "outside",
            "Traps" => "traps",
            "Wiring" => "wiring",
            "Security" => "security",
            "Vault" => "vault",
            "Furniture" => "furniture",
            "Kitchen and bath" => "kitchen",
            "Decor" => "decor",
            "Dog" => "dogs",
            "Valuables" => "loot",
            "Doors" => "doors",
            Painting => "paint",
            Papering => "decor",
            Flooring => "rooms",
            _ => group == Catalog.ShopFittings ? "shop_fittings" : null,
        };

        /// <summary>A drawing for the pieces that don't photograph: a wire's too thin to make out.</summary>
        static string IconOf(Tool tool) => tool.Name switch
        {
            "Wire" => "wire_link",
            "Remove" => "erase",
            _ => null,
        };

        string GroupModel(int group) => _groups[group].name switch
        {
            Painting or Papering or Flooring => null,
            "Building" => "wall_window",
            "Outside" => "fence_picket_panel",
            "Traps" => "piano",
            "Wiring" => "gear_switch",
            "Security" => "camera_indoor",
            "Doors" => "slam_door_panel",
            "Dog" => "doghouse",
            _ => _groups[group].tools.Select(ModelOf).FirstOrDefault(m => m != null),
        };

        /// <summary>Photographs the group tabs and the pieces in the group that's open, the first time they're needed.</summary>
        void Photograph()
        {
            if (_photographed == _group) return;
            var models = _groups[_group].tools.Append(_tool).Select(ModelOf);
            if (_photographed < 0) models = models.Concat(Tabs.Select(GroupModel));
            ToolPictures.TakeModels(models.Where(m => m != null).Distinct());
            _photographed = _group;
        }

        void LayOutButtons()
        {
            _buttons.Clear();
            _panels.Clear();
            void Add(Rect area, string label, Action press, Kind kind = Kind.Plain, bool on = false, bool faded = false, bool keeps = false, string key = null, string why = null, int arrow = 0,
                string icon = null, bool both = false) =>
                _buttons.Add(new Button { Area = area, Label = label, Press = press, Kind = kind, On = on, Faded = faded, Keeps = keeps, Key = key, Why = why, Arrow = arrow, Icon = icon, Both = both });

            // Left: the groups, as tabs, and what's in the one that's open
            var shelf = Shelf;
            _panels.Add(shelf);
            var tabs = Tabs;
            // More groups than fit scroll, with arrows at either end when there's more that way. (Issue 41)
            float tab = TabSide, top = shelf.y + 40;
            int fit = Mathf.Max(1, (int)((shelf.height - 48) / (tab + 2)));
            if (tabs.Count > fit)
            {
                fit = Mathf.Max(1, (int)((shelf.height - 48 - 2 * 24) / (tab + 2)));
                _tabScroll = Mathf.Clamp(_tabScroll, 0, tabs.Count - fit);
                Add(new Rect(Margin, top, tab, 22), "More tabs above", () => _tabScroll--, Kind.Arrow, faded: _tabScroll == 0, keeps: true, arrow: 1);
                Add(new Rect(Margin, top + 24 + fit * (tab + 2), tab, 22), "More tabs below", () => _tabScroll++, Kind.Arrow, faded: _tabScroll >= tabs.Count - fit, keeps: true, arrow: -1);
                top += 24;
            }
            else _tabScroll = 0;
            for (int i = _tabScroll; i < tabs.Count && i < _tabScroll + fit; i++)
            {
                int group = tabs[i];
                _buttons.Add(new Button
                {
                    Area = new Rect(Margin, top + (i - _tabScroll) * (tab + 2), tab, tab), Label = _groups[group].name, Kind = Kind.Tab, On = group == _group, Model = GroupModel(group),
                    Icon = GroupIcon(_groups[group].name), Needed = NeedsDoor && _groups[group].tools.Contains(FrontDoor),
                    Press = () =>
                    {
                        _group = group;
                        _scroll = 0;
                        // Paint is all buttons, with nothing to hold.
                        Pick(_groups[group].tools.FirstOrDefault(t => t.Now == null) ?? _mover);
                    },
                });
            }
            var pieces = Placeable;
            var grid = Grid;
            string open = _groups[_group].name;
            if (open == Painting)
            {
                for (int i = 0; i < HouseLayout.PaintParts.Length; i++)
                {
                    int part = i;
                    int cell = House.Paint[i];
                    _buttons.Add(new Button
                    {
                        Area = new Rect(grid.x, grid.y + i * 38, grid.width, 34), Label = HouseLayout.PaintParts[i], Kind = Kind.Plain, On = _part == i, Keeps = true,
                        Swatch = cell >= 0 ? HouseView.PaletteColors[cell].color : (Color?)null, Chip = true, Press = () => _part = part,
                    });
                }
                grid = new Rect(grid.x, grid.y + 5 * 38 + 8, grid.width, grid.height - 5 * 38 - 8);
            }
            bool swatches = open == Painting || open == Papering || open == Flooring;
            int columns = open == Painting ? 6 : swatches ? 4 : Columns;
            float gap = swatches ? 4 : Gap, across = swatches ? (grid.width - gap * (columns - 1)) / columns : TileWidth, down = swatches ? across : TileHeight;
            int rows = Mathf.Max(1, Mathf.FloorToInt((grid.height + gap) / (down + gap)));
            int most = Mathf.Max(0, (pieces.Count + columns - 1) / columns - rows);
            _scroll = Mathf.Clamp(_scroll, 0, most);
            for (int i = _scroll * columns; i < pieces.Count && i < (_scroll + rows) * columns; i++)
            {
                var tool = pieces[i];
                int at = i - _scroll * columns, price = PriceOf(tool), stored = StoredOf(tool);
                _buttons.Add(new Button
                {
                    Area = new Rect(grid.x + at % columns * (across + gap), grid.y + at / columns * (down + gap), across, down),
                    Label = tool.Label ?? tool.Name, Kind = swatches ? Kind.Swatch : Kind.Tile, Model = ModelOf(tool), Icon = IconOf(tool), On = tool == _tool || tool.On?.Invoke() == true,
                    Price = price, Stored = stored, CantPay = _home != null && price > _home.Purse.Cash && stored == 0, Swatch = tool.Swatch, Paper = tool.Paper, Needed = tool.Name == "Front door" && NeedsDoor,
                    Press = tool.Now != null ? () => Change(tool.Now) : (Action)(() => Pick(tool)),
                });
            }
            float x = grid.x, y = shelf.yMax - 12 - 38, half = (grid.width - 84 - 6) / 2;
            Add(new Rect(x, y, 36, 38), "Back up the list", () => _scroll--, Kind.Arrow, faded: _scroll == 0, keeps: true, arrow: 1);
            Add(new Rect(x + 40, y, 36, 38), "Further down the list", () => _scroll++, Kind.Arrow, faded: _scroll >= most, keeps: true, arrow: -1);
            Add(new Rect(x + 84, y, half, 38), "Move", () => Pick(_mover), on: _tool == _mover || _lift != null, key: Keys.OnPad ? null : Keys.Name(Act.Move));
            Add(new Rect(x + 84 + half + 6, y, half, 38), "Remove", () => Pick(Eraser), on: _tool.Name == "Remove", key: Keys.Name(Act.Remove));

            // Top: which story, and undo
            var bar = StoryBar;
            _panels.Add(bar);
            x = bar.x + 8;
            y = bar.y + 6;
            Add(new Rect(x, y, 64, 36), "Down a story", () => GoTo(_story - 1), faded: _story == 0, keeps: true, key: Keys.Name(Act.FloorDown), icon: "story_down", why: "You're on the ground floor");
            Add(new Rect(x + 172, y, 64, 36), "Up a story", () => GoTo(_story + 1), faded: _story == HouseLayout.MaxStories - 1, keeps: true, key: Keys.Name(Act.FloorUp), icon: "story_up", why: "That's as high as it goes");
            Add(new Rect(x + 244, y, 84, 36), "Walls", () =>
            {
                _tallWalls = !WallsUp;
                Rebuild();
            }, on: WallsUp, keeps: true, key: Keys.Name(Act.WallHeight));
            Add(new Rect(x + 336, y, 112, 36), "Undo", () => Step(_undo, _redo), faded: _undo.Count == 0, key: Keys.Name(Act.Undo), why: "Nothing to undo", icon: "undo");
            Add(new Rect(x + 452, y, 112, 36), "Redo", () => Step(_redo, _undo), faded: _redo.Count == 0, key: Keys.OnPad ? null : Keys.Name(Act.Redo), why: "Nothing to redo", icon: "redo");

            _panels.Add(MoneyBox);
            _panels.Add(ToolBar);
            if (HasNote) _panels.Add(NoteSpot);

            // Right: the house, and proving it
            var side = Side;
            _panels.Add(side);
            x = side.x + 10;
            float wide = side.width - 20, halfWide = (wide - 6) / 2;
            y = side.y + 39 + 226;
            bool shop = House.Business != null;
            if (NeedsDoor) Add(new Rect(x, y, wide, 52), House.Edges.Any(e => e.Kind == EdgeKind.FrontDoor) ? "Move front door" : "Add front door", PickFrontDoor, Kind.Main, icon: "doors", both: true);
            else Add(new Rect(x, y, wide, 52), House.Proved ? "Proved" : "Prove it", () =>
            {
                Save();
                Wants = Wish.Prove;
            }, Kind.Main, faded: _problems.Count > 0 || House.Proved, why: House.Proved ? "It's proved. Change something and it needs proving again" : "Fix the problems first", icon: "prove", both: true);
            y += 62;
            Add(new Rect(x, y, halfWide, 36), "Go inside", () =>
            {
                Save();
                Wants = Wish.Inside;
            }, faded: !_canGoIn, why: shop ? "You can't go in your shop yet" : "Put a front door in first", icon: "go_in", both: true);
            Add(new Rect(x + halfWide + 6, y, halfWide, 36), "Go out", () =>
            {
                if (HasOldLive && !_toldOld)
                {
                    _toldOld = true;
                    Refuse("Burglars still see the old one. Prove it first, or press Go out again");
                    return;
                }
                Save();
                Wants = Wish.Outside;
            }, icon: "go_out", both: true);
            y += 42;
            Add(new Rect(x, y, halfWide, 36), "Test it", () => Wants = Wish.Rob, faded: _problems.Count > 0, why: "Fix the problems first", icon: "rob", both: true);
            if (_home != null) Add(new Rect(x + halfWide + 6, y, halfWide, 36), "Money", () => _money = MoneyScreen.Open(_home), icon: "money", both: true);
            y += 42;
            var menu = MenuItems(shop);
            _housesButton = new Rect(x, y, wide, 36);
            if (menu.Count > 0) Add(_housesButton, _home == null ? "Houses" : "Start over", () => _menu = !_menu, on: _menu, keeps: true, icon: "slots", both: true);
            else _menu = false;

            // The houses to start from, over everything else
            _menuArea = Rect.zero;
            if (!_menu) return;
            float tall = 40 + menu.Count * 40;
            _menuArea = new Rect(side.x - 258, Mathf.Max(Margin, _housesButton.yMax - tall), 250, tall);
            _panels.Add(_menuArea);
            y = _menuArea.y + 38;
            foreach (var (label, on, press) in menu)
            {
                Add(new Rect(_menuArea.x + 10, y, _menuArea.width - 20, 34), label, () =>
                {
                    _menu = false;
                    press();
                }, on: on);
                y += 40;
            }
        }

        /// <summary>The houses there are to start again from: the save slots, the ready-made ones and an empty lot.</summary>
        List<(string label, bool on, Action press)> MenuItems(bool shop)
        {
            var items = new List<(string, bool, Action)>();
            if (_home == null)
                for (int i = 0; i < Slots; i++)
                {
                    int slot = i;
                    items.Add(($"House {i + 1}", i == _slot, () => LoadSlot(slot)));
                }
            if (_home == null) items.Add(("Example house", false, () => Replace(DemoHouse.Create())));
            if (_home != null && !shop) items.Add(("Copy offline house", false, () => Replace(Current())));
            int ready = _groups.FindIndex(g => g.name == "Ready-made");
            if (ready >= 0)
                foreach (var tool in _groups[ready].tools.Where(t => t.Now != null))
                    items.Add((tool.Name, false, () => Change(tool.Now)));
            if (!shop || House.Business.Opened) items.Add(("Empty lot", false, () => Replace(new HouseLayout { Business = House.Business?.After(new HouseLayout()) })));
            return items;
        }

        /// <summary>Swaps in a whole different house. Undo brings the old one back.</summary>
        void Replace(HouseLayout house)
        {
            if (HouseRules.Blocks(House, house) is { } no)
            {
                (_sorry, _sorryUntil, _isGood) = (no, Time.unscaledTime + 4, false);
                return;
            }
            if (!Pay(House, house)) return;
            house.Proved &= _home == null;
            _undo.Push(HouseFile.Write(House));
            _redo.Clear();
            House = house;
            _story = 0;
            Save();
            Rebuild();
        }

        /// <summary>What something you can wire up is called.</summary>
        string NameOf(Node node)
        {
            if (node.Part == Node.OnWall)
            {
                int gear = House.Gears.FindIndex(g => g.Tile.Equals(node.Tile));
                return gear < 0 ? "that" : House.Gears[gear].Kind switch
                {
                    GearKind.Gas => "the gas",
                    GearKind.Smoke => "the smoke machine",
                    GearKind.Sensor => "the motion sensor",
                    GearKind.Switch => "the switch",
                    GearKind.Timer => "the timer",
                    GearKind.Both => "an Only-if-all box",
                    GearKind.Not => "an Opposite box",
                    GearKind.Blackout => "the blackout",
                    GearKind.Floodlight => "the floodlight",
                    GearKind.Strobe => "the strobe light",
                    GearKind.Beacon => "the beacon",
                    GearKind.Searchlight => "the searchlight",
                    _ => "the breaker box",
                };
            }
            if (node.Part == Node.OnCeiling)
            {
                int hanging = House.Hangings.FindIndex(h => h.Tile.Equals(node.Tile));
                return hanging >= 0 && House.Hangings[hanging].Kind == HangingKind.Piano ? "the piano" : "the paint cans";
            }
            if (node.Part != Node.OnFloor) return "the slamming door";
            var tile = node.Tile;
            return House.Plates.Contains(tile) ? "the plate" : House.ElectricFloors.Contains(tile) ? "the electric floor" : House.Trapdoors.Contains(tile) ? "the trapdoor"
                : House.Tripwires.Any(w => w.Tile.Equals(tile)) ? "the tripwire" : House.Pits.Contains(tile) ? "the pit" : "that";
        }

        /// <summary>What the thing under the pointer is wired to, in words.</summary>
        string WiringHere()
        {
            if (_wireFrom is Node from) return House.Nodes().TryGetValue(from, out var start) && start.sends ? $"Now click what {NameOf(from)} sets off" : $"Now click what sets off {NameOf(from)}";
            if (!(NodeUnderMouse() is Node here)) return null;
            var sets = House.Wires.Where(w => w.From.Equals(here)).Select(w => NameOf(w.To)).Distinct().ToList();
            var setBy = House.Wires.Where(w => w.To.Equals(here)).Select(w => NameOf(w.From)).Distinct().ToList();
            string name = NameOf(here);
            name = char.ToUpperInvariant(name[0]) + name.Substring(1);
            if (sets.Count > 0) return $"{name} sets off {And(sets)}";
            if (setBy.Count > 0) return $"{name} is set off by {And(setBy)}";
            return $"{name} {(name.EndsWith("cans") ? "aren't" : "isn't")} wired to anything. Click to start";
        }

        static string And(List<string> things) => things.Count == 1 ? things[0] : string.Join(", ", things.Take(things.Count - 1)) + " and " + things.Last();

        static Color InkOf(Gui.Look look) => look switch
        {
            Gui.Look.Hover => Gui.Palette.Pink,
            Gui.Look.Picked or Gui.Look.Main or Gui.Look.MainHover => Gui.Palette.Bg,
            Gui.Look.Disabled => Gui.Palette.Faint,
            _ => Gui.Palette.Ink,
        };

        static Gui.Look LookOf(Button b, bool over) => b.Faded ? Gui.Look.Disabled : b.On ? Gui.Look.Picked : over && Keys.ClickHeld ? Gui.Look.Pressed
            : b.Kind == Kind.Main ? over ? Gui.Look.MainHover : Gui.Look.Main : over ? Gui.Look.Hover : Gui.Look.Normal;

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || _money) return;
            Gui.Begin();
            Gui.Panel(Shelf, _groups[_group].name);
            DrawStories();
            DrawMoney();
            DrawHouse();
            DrawTool();
            DrawControls();
            bool menuDrawn = false;
            foreach (var b in _buttons)
            {
                if (_menu && !menuDrawn && _menuArea.Contains(b.Area.center))
                {
                    Gui.Panel(_menuArea, _home == null ? "Houses" : "Start over");
                    menuDrawn = true;
                }
                Draw(b);
            }
            DrawByPointer();

            if (Time.unscaledTime < _sorryUntil && !string.IsNullOrEmpty(_sorry))
            {
                float wide = Mathf.Min(560, Gui.Width - 40);
                var at = new Rect(StoryBar.center.x - wide / 2, StoryBar.yMax + 10, wide, 34);
                Gui.Note(at, _sorry, _isGood ? Gui.Palette.Green : Gui.Palette.Red, _isGood ? "+" : "!");
            }
            if (_naming != null)
            {
                var at = new Rect(Gui.Width / 2 - 220, 300, 440, 60);
                Gui.Shadow(at);
                Gui.Bevel(at, Gui.Palette.Panel);
                Gui.Plain(new Rect(at.x + 16, at.y, 300, at.height), $"{_naming}{(Time.unscaledTime % 1 < 0.5f ? "|" : " ")}", 22, Gui.Palette.Pink, TextAnchor.MiddleLeft, true);
                KeyCaps.Draw(new Vector2(at.xMax - 80, at.center.y - 12 + 12), 24, "Enter", Color.white);
            }
            Gui.Tip();
        }

        void Draw(Button b)
        {
            bool over = b.Kind != Kind.Tab || !b.On ? Gui.Over(b.Area, b.Label, b.Faded) : b.Area.Contains(Gui.Pointer);
            if (b.Faded && b.Why != null && b.Area.Contains(Gui.Pointer)) Gui.TipFor(b.Area, b.Why);
            var look = LookOf(b, over);
            switch (b.Kind)
            {
                case Kind.Tab:
                    DrawTab(b, over);
                    break;
                case Kind.Tile:
                    DrawTile(b, look);
                    if (over && b.Stored > 0) Gui.TipFor(b.Area, $"{b.Stored} in storage");
                    break;
                case Kind.Swatch:
                    DrawSwatch(b, look);
                    if (over) Gui.TipFor(b.Area, b.Label);
                    break;
                case Kind.Arrow:
                    Gui.Face(b.Area, "", look, 14, null, b.Key);
                    float key = b.Key == null ? 0 : KeyCaps.Wide(b.Key, Gui.KeyTall) + 8;
                    Gui.Arrow(new Rect(b.Area.x + 8, b.Area.y + 9, b.Area.width - 16 - key, b.Area.height - 18), b.Arrow, InkOf(look));
                    if (over && !b.Faded) Gui.TipFor(b.Area, b.Label);
                    break;
                default:
                    // Proving it is the one that says something when it can't be pressed, so it has to be readable. (Issue 121)
                    var tint = b.Kind != Kind.Main || !b.Faded ? (Color?)null : House.Proved ? Gui.Palette.Green : Gui.Palette.Dim;
                    Gui.Face(b.Area, b.Label, look, b.Kind == Kind.Main ? 22 : 15, Gui.Icon(b.Icon), b.Key, b.Both, tint);
                    if (b.Chip)
                    {
                        var dab = new Rect(b.Area.xMax - 34, b.Area.y + 7, 24, b.Area.height - 14);
                        if (b.Swatch is Color paint) Gui.Fill(dab, paint);
                        else Gui.Plain(dab, "-", 12, Gui.Palette.Faint, TextAnchor.MiddleCenter, true);
                        Gui.Outline(dab, Gui.Palette.Bg, 1);
                    }
                    if (over && !b.Faded && b.Icon != null && !b.Both) Gui.TipFor(b.Area, b.Label);
                    break;
            }
        }

        void DrawTab(Button b, bool over)
        {
            var area = b.On ? new Rect(b.Area.x, b.Area.y, b.Area.width + 2 + Gui.Edge, b.Area.height) : new Rect(b.Area.x + 4, b.Area.y, b.Area.width - 4, b.Area.height);
            var face = b.On ? Gui.Palette.Panel : over ? Gui.Palette.Line : Gui.Palette.Panel2;
            if (!b.On) Gui.Shadow(area, 2);
            Gui.Fill(area, face);
            var light = Color.Lerp(face, Gui.Palette.Ink, 0.42f);
            Gui.Fill(new Rect(area.x, area.y, area.width, Gui.Edge), light);
            Gui.Fill(new Rect(area.x, area.y, Gui.Edge, area.height), light);
            Gui.Fill(new Rect(area.x, area.yMax - Gui.Edge, area.width, Gui.Edge), Gui.Palette.Bg);
            if (b.On) Gui.Fill(new Rect(area.x + Gui.Edge, area.y + Gui.Edge, 3, area.height - Gui.Edge * 2), Gui.Palette.Pink);
            var icon = Gui.Icon(b.Icon);
            var picture = icon ? icon : ToolPictures.OfModel(b.Model);
            var inside = new Rect(b.Area.x + 7, b.Area.y + 5, b.Area.width - 10, b.Area.height - 10);
            if (icon) inside = new Rect(b.Area.x + 11, b.Area.y + 9, b.Area.width - 18, b.Area.height - 18);
            if (picture)
            {
                var old = GUI.color;
                GUI.color = icon ? b.On ? Gui.Palette.Pink : over ? Gui.Palette.Ink : Gui.Palette.Dim : new Color(1, 1, 1, b.On || over ? 1 : 0.6f);
                GUI.DrawTexture(inside, picture, ScaleMode.ScaleToFit);
                GUI.color = old;
            }
            else Gui.Plain(inside, b.Label.Substring(0, 1), 20, b.On ? Gui.Palette.Ink : Gui.Palette.Dim, TextAnchor.MiddleCenter, true);
            if (b.Needed) Need(new Rect(area.xMax - 17, area.y + 3, 14, 15), "!");
            if (over) Gui.TipFor(b.Area, b.Label);
        }

        /// <summary>A red tag on what the house can't do without.</summary>
        static void Need(Rect at, string text)
        {
            Gui.Fill(at, Gui.Palette.Red);
            Gui.Plain(at, text, 11, Gui.Palette.Bg, TextAnchor.MiddleCenter, true);
        }

        void DrawSwatch(Button b, Gui.Look look)
        {
            var a = b.Area;
            Gui.Face(a, "", look);
            var inside = new Rect(a.x + 5, a.y + 5, a.width - 10, a.height - 10);
            if (b.Swatch is Color color) Gui.Fill(inside, color);
            else if (b.Paper) GUI.DrawTextureWithTexCoords(inside, b.Paper, new Rect(0, 0, 1.5f, 1.5f));
            else
            {
                Gui.Fill(inside, Gui.Palette.Bg);
                Gui.Plain(inside, b.Label, 10, InkOf(Gui.Look.Normal), TextAnchor.MiddleCenter, true, true);
            }
            Gui.Outline(inside, Gui.Palette.Bg, 1);
        }

        void DrawTile(Button b, Gui.Look look)
        {
            var a = b.Area;
            Gui.Face(a, "", look);
            var ink = InkOf(look);
            var frame = new Rect(a.x + 7, a.y + 7, a.width - 14, 54);
            Gui.Fill(frame, Gui.Palette.Bg);
            Gui.Outline(frame, look == Gui.Look.Picked ? Gui.Palette.Bg : Gui.Palette.Line, 1);
            var picture = b.Icon != null ? null : ToolPictures.OfModel(b.Model);
            if (picture) GUI.DrawTexture(new Rect(frame.x + 3, frame.y + 3, frame.width - 6, frame.height - 6), picture, ScaleMode.ScaleToFit);
            else if (Gui.Icon(b.Icon) is { } icon)
            {
                var old = GUI.color;
                GUI.color = Gui.Palette.Ink;
                GUI.DrawTexture(new Rect(frame.x + 10, frame.y + 6, frame.width - 20, frame.height - 12), icon, ScaleMode.ScaleToFit);
                GUI.color = old;
            }
            else Gui.Plain(frame, string.Concat(b.Label.Split(' ').Where(w => w.Length > 0).Take(2).Select(w => char.ToUpperInvariant(w[0]))), 20, Gui.Palette.Faint, TextAnchor.MiddleCenter, true);
            if (b.Stored > 0)
            {
                var badge = new Rect(frame.xMax - 24, frame.y + 2, 22, 16);
                Gui.Fill(badge, Gui.Palette.Green);
                Gui.Plain(badge, b.Stored > 9 ? "9+" : b.Stored.ToString(), 11, Gui.Palette.Bg, TextAnchor.MiddleCenter, true);
            }
            if (b.Needed)
            {
                Gui.Outline(a, Gui.Palette.Red, 2);
                Need(new Rect(frame.x, frame.y, frame.width, 16), "NEEDED");
            }
            int size = 13;
            while (size > 9 && Gui.TallnessOf(b.Label, a.width - 8, size, true) > 32) size--;
            Gui.Plain(new Rect(a.x + 4, a.y + 62, a.width - 8, 32), b.Label, size, ink, TextAnchor.MiddleCenter, true, true);
            if (b.Price <= 0) return;
            if (b.Stored > 0)
            {
                // It's theirs already, so there's nothing to pay.
                Gui.PriceTag(new Vector2(a.center.x - (Gui.Measure("Free", 12, true).x + 22) / 2, a.yMax - 27), "Free", Gui.Palette.Green, 12);
                return;
            }
            float tag = Gui.Measure("$" + b.Price.ToString("n0"), 12, true).x + 22;
            Gui.Price(new Vector2(a.center.x - tag / 2, a.yMax - 27), b.Price, b.CantPay, 12);
        }

        void DrawStories()
        {
            var bar = StoryBar;
            Gui.Shadow(bar);
            Gui.Bevel(bar, Gui.Palette.Panel);
            var number = new Rect(bar.x + 80, bar.y + 4, 44, 40);
            Gui.Plain(new Rect(number.x, number.y - 1, number.width, 14), "STORY", 9, Gui.Palette.Dim, TextAnchor.MiddleCenter, true);
            Gui.Plain(new Rect(number.x, number.y + 11, number.width, 30), (_story + 1).ToString(), 24, Gui.Palette.Ink, TextAnchor.MiddleCenter, true);
            // The stories as a little stack, the ground floor at the bottom. What's built on shows, and the one you're on is pink.
            for (int s = 0; s < HouseLayout.MaxStories; s++)
            {
                var floor = new Rect(bar.x + 130, bar.y + 37 - s * 7, 40, 5);
                if (s == _story) Gui.Fill(floor, Gui.Palette.Pink);
                else if (House.Floors.Any(t => t.Y == s)) Gui.Fill(floor, Gui.Palette.Dim);
                else Gui.Outline(floor, Gui.Palette.Line, 1);
            }
        }

        void DrawMoney()
        {
            var box = MoneyBox;
            Gui.Shadow(box);
            Gui.Bevel(box, Gui.Palette.Panel);
            int stuff = House.Loot.Sum(l => l.Value);
            var cells = _home == null
                ? new[] { ($"HOUSE {_slot + 1}", "", Gui.Palette.Ink), ("STUFF", $"${stuff:n0}", Gui.Palette.Gold) }
                : new[] { ("VAULT", $"${_home.Purse.Vault:n0}", Gui.Palette.Gold), ("BANK", $"${_home.Purse.Bank:n0}", Gui.Palette.Gold),
                    // What keeping it here is worth: it's paid every day, and more the longer nobody robs you. (0.8)
                    _home.Purse.Debt > 0 ? ("YOU OWE", $"${_home.Purse.Debt:n0}", Gui.Palette.Red) : ("STUFF PAYS", $"${NiceThings.Pay(NiceThings.Value(House), _home.CleanDays):n0}/day", Gui.Palette.Green) };
            float wide = (box.width - 16) / cells.Length;
            for (int i = 0; i < cells.Length; i++)
            {
                var (label, amount, color) = cells[i];
                var cell = new Rect(box.x + 8 + i * wide, box.y, wide, box.height);
                if (i > 0) Gui.Fill(new Rect(cell.x, cell.y + 10, 1, cell.height - 20), Gui.Palette.Line);
                if (amount == "") Gui.Plain(cell, label, 15, color, TextAnchor.MiddleCenter, true);
                else
                {
                    Gui.Plain(new Rect(cell.x, cell.y + 5, cell.width, 14), label, 9, Gui.Palette.Dim, TextAnchor.MiddleCenter, true);
                    Gui.Plain(new Rect(cell.x, cell.y + 18, cell.width, 26), amount, 16, color, TextAnchor.MiddleCenter, true);
                }
            }
        }

        /// <summary>There's one they proved before, and it's the one that gets robbed until this one is.</summary>
        bool HasOldLive => _home?.HasLive == true && !House.Proved;

        void DrawHouse()
        {
            var side = Side;
            var inside = Gui.Panel(side, House.Business != null ? "Your shop" : "Your house");
            var box = new Rect(inside.x, inside.y, inside.width, 218);
            Gui.Bevel(box, Gui.Palette.Bg, true);
            var problems = new List<string>();
            if (_home?.Trouble != null) problems.Add(_home.Trouble);
            problems.AddRange(_problems);
            float y = box.y + 8;
            if (problems.Count == 0)
                y += (HasOldLive ? Gui.Note(new Rect(box.x + 8, y, box.width - 16, 30), $"Burglars still see the old {(House.Business != null ? "shop" : "house")}. Prove it.", Gui.Palette.Gold, "!", 13)
                    : Gui.Note(new Rect(box.x + 8, y, box.width - 16, 30), House.Proved ? "Proved. It's open for business." : "Nothing's wrong with it. Prove it.", Gui.Palette.Green, "+", 13)) + 5;
            for (int i = 0; i < problems.Count; i++)
            {
                // What's wrong, in one sentence. What to do about it comes up when it's pointed at.
                string text = problems[i];
                int end = text.IndexOf(". ", StringComparison.Ordinal);
                string first = end > 0 ? text.Substring(0, end + 1) : text, rest = end > 0 ? text.Substring(end + 2) : null;
                var at = new Rect(box.x + 8, y, box.width - 16, 30);
                float tall = Gui.TallnessOf(first, at.width - 48, 13) + 12;
                if (y + tall > box.yMax - 30 && i < problems.Count - 1)
                {
                    Gui.Plain(new Rect(at.x, y, at.width, 22), $"And {problems.Count - i} more", 13, Gui.Palette.Red, TextAnchor.MiddleLeft, true);
                    break;
                }
                tall = Gui.Warning(at, first, 13);
                var whole = new Rect(at.x, at.y, at.width, tall);
                if (rest != null && whole.Contains(Gui.Pointer)) Gui.TipFor(whole, rest);
                y += tall + 5;
            }
            // Traps that would never go off. They can still prove it like that.
            for (int i = 0; i < _loose.Count && problems.Count == 0; i++)
            {
                int end = _loose[i].text.IndexOf(". ", StringComparison.Ordinal);
                string first = _loose[i].text.Substring(0, end + 1);
                var at = new Rect(box.x + 8, y, box.width - 16, 30);
                if (y + Gui.TallnessOf(first, at.width - 48, 13) + 12 > box.yMax - 30)
                {
                    Gui.Plain(new Rect(at.x, y, at.width, 22), $"And {_loose.Count - i} more", 13, Gui.Palette.Gold, TextAnchor.MiddleLeft, true);
                    break;
                }
                float tall = Gui.Note(at, first, Gui.Palette.Gold, "!", 13);
                var whole = new Rect(at.x, at.y, at.width, tall);
                if (whole.Contains(Gui.Pointer)) Gui.TipFor(whole, _loose[i].text.Substring(end + 2));
                y += tall + 5;
            }
            if (House.Rooms.Any(t => t.Y == _story && !_enclosed.Contains(t)))
                Gui.Plain(new Rect(box.x + 10, box.yMax - 24, box.width - 20, 18), "Some floor here has no walls, so no roof", 12, Gui.Palette.Faint, TextAnchor.MiddleLeft);
        }

        void DrawTool()
        {
            var bar = ToolBar;
            Gui.Shadow(bar);
            Gui.Bevel(bar, Gui.Palette.Panel);
            var frame = new Rect(bar.x + 10, bar.y + 10, 58, 58);
            Gui.Bevel(frame, Gui.Palette.Bg, true);
            var shown = _aiming != null ? _groups.SelectMany(g => g.tools).FirstOrDefault(t => t.Name == "Camera") ?? _tool : _tool;
            var picture = IconOf(shown) is { } drawn ? Gui.Icon(drawn) : ToolPictures.OfModel(ModelOf(shown));
            var old = GUI.color;
            if (IconOf(shown) != null) GUI.color = Gui.Palette.Ink;
            if (picture) GUI.DrawTexture(new Rect(frame.x + 8, frame.y + 8, frame.width - 16, frame.height - 16), picture, ScaleMode.ScaleToFit);
            GUI.color = old;

            // Its own keys, at the right.
            var keys = new List<(string key, string does)>();
            string tip = _tool.Tip ?? "";
            if (_aiming != null) keys.Add((Keys.OnPad ? Keys.PadName(GamepadButton.East) : "Right-click", "Cancel"));
            else if (tip.Contains("R how long")) keys.Add((Keys.Name(Act.Turn), $"{Wait} seconds"));
            else if (tip.Contains("R turn")) keys.Add((Keys.Name(Act.Turn), "Turn"));
            float right = bar.xMax - 12;
            foreach (var (key, does) in keys)
            {
                float said = Gui.Measure(does, 13).x + 4;
                Gui.Plain(new Rect(right - said, bar.y, said, bar.height), does, 13, Gui.Palette.Dim, TextAnchor.MiddleLeft);
                float cap = KeyCaps.Wide(key, 28);
                KeyCaps.Draw(new Vector2(right - said - cap - 6, bar.center.y), 28, key, Color.white);
                right -= said + cap + 20;
            }

            string name = _aiming != null ? "Camera" : _tool.Label ?? _tool.Name;
            string says = _aiming != null ? "Now click what it should watch" : string.Join(". ", tip.Split(new[] { "    " }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s != "R turn" && s != "R how long"));
            if (Keys.OnPad) says = says.Replace("Click", Keys.PadName(GamepadButton.South)).Replace("click", Keys.PadName(GamepadButton.South)); // the button that does it
            var words = new Rect(frame.xMax + 12, bar.y + 8, right - frame.xMax - 16, bar.height - 14);
            Gui.Plain(new Rect(words.x, words.y, words.width, 22), name, 16, Gui.Palette.Ink, TextAnchor.MiddleLeft, true);
            Gui.Plain(new Rect(words.x, words.y + 24, words.width, words.height - 24), says, 13, Gui.Palette.Dim, TextAnchor.UpperLeft, false, true);
        }

        /// <summary>How to look around, as keys along the bottom.</summary>
        void DrawControls()
        {
            var keys = Keys.OnPad
                ? new[] { (KeyCaps.Of(Keys.PadName(GamepadButton.LeftStick)), "Point"), (KeyCaps.Of("RS"), "Move"), (KeyCaps.Of("D-pad"), "Turn"), (KeyCaps.Of("LT") + KeyCaps.Of("RT"), "Zoom"), (KeyCaps.Pause, "Pause") }
                : new[] { (KeyCaps.MoveInARow, "Move"), (KeyCaps.Of("Right-drag"), "Turn"), (KeyCaps.Of("Wheel"), "Zoom"), (KeyCaps.Pause, "Pause") };
            KeyCaps.Line(new Rect(ToolBar.x, 720 - Margin - 23, ToolBar.width, 24), string.Join("     ", keys.Select(k => k.Item1 + k.Item2)), 13, Gui.Palette.Dim, TextAnchor.MiddleCenter);
        }

        /// <summary>By the pointer: what it costs, why it can't go there, and what's wired to what.</summary>
        void DrawByPointer()
        {
            if (OverPanels() || _naming != null) return;
            var at = Gui.Pointer + new Vector2(24, 20);
            string wiring = _tool.Name == "Wire" ? WiringHere() : null;
            int price = PriceOf(_tool);
            if (_why != null && Time.unscaledTime >= _sorryUntil) Tag(_why, Gui.Palette.Red, Gui.Palette.Bg);
            else if (_onLot && price > 0 && StoredOf(_tool) > 0) Tag("From storage", Gui.Palette.Green, Gui.Palette.Bg);
            else if (_onLot && price > 0)
            {
                Gui.Price(at, price, price > _home.Purse.Cash, 13);
                at.y += 30;
            }
            if (wiring != null) Tag(wiring, Gui.Palette.Ink, Gui.Palette.Bg);

            void Tag(string text, Color back, Color ink)
            {
                float wide = Gui.Measure(text, 13, true).x + 16;
                var tag = new Rect(Mathf.Min(at.x, Gui.Width - wide - 6), at.y, wide, 24);
                Gui.Shadow(tag, 2);
                Gui.Fill(tag, back);
                Gui.Plain(tag, text, 13, ink, TextAnchor.MiddleCenter, true);
                at.y += 30;
            }
        }
    }
}
