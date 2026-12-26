using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Marks an object the robber can use, and which entity it is. -1 is the van.</summary>
    public sealed class Usable : MonoBehaviour
    {
        public const int Van = -1, Panel = -2, Board = -4, Shelf = -5, Frame = -6, Tools = -7;
        public int Entity, Pile; // which pile of tools, if it's one of those
    }

    /// <summary>
    /// Builds a house from its layout and shows any set of entity states in it. The live break-in and
    /// the tapes both draw through here, so a tape can only show what is in the tape.
    /// </summary>
    public sealed class HouseView : MonoBehaviour
    {
        static readonly Color WallColor = new Color(0.86f, 0.78f, 0.66f), GlassColor = new Color(0.6f, 0.75f, 0.85f, 0.22f);
        static readonly Color TrimColor = new Color(0.42f, 0.36f, 0.3f);
        static readonly Color FloorColor = new Color(0.46f, 0.38f, 0.3f);
        static readonly Color CeilingColor = new Color(0.7f, 0.68f, 0.64f);
        public static readonly Color GrassColor = new Color(0.16f, 0.24f, 0.13f);
        static readonly Color FurnitureColor = new Color(0.45f, 0.45f, 0.48f);
        static readonly Color LootColor = new Color(0.86f, 0.64f, 0.2f);

        const float Wall = 0.2f, Post = 0.24f, Story = HouseLayout.StoryHeight, Slab = 0.2f;
        const float OpeningWidth = 0.7f, DoorTop = 2.1f, Sill = 0.9f, WindowTop = 2.1f;
        const float PitDepth = 3f;

        sealed class Item
        {
            public EntityInfo Info;
            public Transform Body;
            public string Dressed; // another burglar's outfit
            public GameObject Whole, Broken;
            public Renderer[] Glowing;
            public TvScreen Tv;
            public ApplianceView Works;
            public int Appliance; // the entity that says whether it's on, if it's something that works
            public Transform Hinge;
            public Quaternion Shut, Open; // for a safe's door
            public Transform Panel; // a steel door's, which comes down from the top
            public Transform[] Leaves; // a trapdoor's
            public GameObject Extra; // whatever a burglar has left there
            public float Since = -1; // seconds since it was set off, or less than nothing
            public Collider[] Colliders;
            public bool Hidden; // on a story that isn't made while building, so there's nothing to show
        }

        HouseLayout _house;
        Item[] _items;
        readonly Dictionary<(int, int, int, bool), Transform> _walls = new Dictionary<(int, int, int, bool), Transform>();
        EntityState[] _now; // what each thing was last shown as
        BreakIn _ids;
        Material _electricOff, _electricOn;
        Transform _van, _parent, _inside;
        bool _onStreet;
        Vector3? _byDoor; // where the house number goes
        Vector3? _mailbox;
        GameObject _post; // the mailbox itself
        Vector3 _doorOut;
        readonly List<Light> _porchLamps = new List<Light>(), _roomLamps = new List<Light>();
        readonly Dictionary<int, Bounds> _load = new Dictionary<int, Bounds>(); // what's in the van, and the space it takes up there
        Transform _vaultDoor;
        Quaternion _vaultShut, _vaultOpen;
        GameObject _vaultCash;
        float _cashLeft; // seconds until the burglar has grabbed it
        Text _logText;
        readonly Dictionary<Transform, Quaternion> _hinges = new Dictionary<Transform, Quaternion>();
        readonly HashSet<Transform> _drops = new HashSet<Transform>(), _heavy = new HashSet<Transform>(); // trapdoors, and the vault and safes
        readonly Dictionary<Transform, float> _plates = new Dictionary<Transform, float>(); // how tall each pressure plate is going to be

        readonly Dictionary<Transform, float> _panels = new Dictionary<Transform, float>();
        bool _lightsOut, _powerOut;
        GameObject _threshold; // keeps people from strolling in where the front door's been left open
        readonly Dictionary<FurnitureDef, Transform> _pieces = new Dictionary<FurnitureDef, Transform>();
        static readonly Color SteelColor = new Color(0.5f, 0.53f, 0.56f);

        // While building, only one story and the one under it are made, without ceilings or lamps.
        int _story = -1;
        float _wallHeight = 1;

        bool Building => _story >= 0;
        bool Shown(int story) => !Building || story == _story || story == _story - 1;

        public RobberBody Robber { get; private set; }

        /// <summary>In the owner's own game, the other one is the burglar. Anywhere else it's the owner, who's got nothing on them.</summary>
        public bool OtherIsBurglar { get; set; }

        /// <summary>What the other person looks like.</summary>
        public string OtherSkin { get; set; } = Skins.Burglar;

        /// <summary>Where the house stands. Everybody in it is put where they are in the house, wherever that is.</summary>
        public HouseFrame Frame => new HouseFrame(transform.position.ToRules(), transform.eulerAngles.y);

        RobberBody _other;
        string _burglarSkin = Skins.Burglar;

        /// <summary>What the other burglars in here are wearing, by slot, once the server's said. (Issue 34 gaps)</summary>
        public Dictionary<int, string> Wearing;

        /// <summary>And which piece each one's can of paint is for, and one more. (0.8.11)</summary>
        public Dictionary<int, int> Cans;

        /// <summary>And who's on the phone.</summary>
        public HashSet<int> OnPhones;

        /// <summary>Whether whoever lives or works here has the phone to their ear. (0.8.11)</summary>
        public bool OtherOnPhone { get; set; }
        float _otherTime = TapeDeck.Interval;

        /// <summary>On a street, it makes only its own plot, and the van isn't there until it's called for.</summary>
        public static HouseView Build(BreakIn breakIn, int onlyStory = -1, bool tallWalls = true, bool onStreet = false, string burglar = null)
        {
            var view = Begin(breakIn, onlyStory, tallWalls, onStreet, burglar);
            for (var steps = view.Steps(breakIn); steps.MoveNext();) { }
            return view;
        }

        /// <summary>
        /// The same, a step at a time: the house is only finished once every step of Steps has been taken. For one down the street,
        /// so that putting it up doesn't hold up the game.
        /// </summary>
        public static HouseView Begin(BreakIn breakIn, int onlyStory = -1, bool tallWalls = true, bool onStreet = false, string burglar = null)
        {
            var view = new GameObject("House").AddComponent<HouseView>();
            view._house = breakIn.House;
            view._burglarSkin = Outfits.OnTape(burglar);
            view._story = onlyStory;
            view._wallHeight = tallWalls ? 1 : 0.4f;
            view._items = new Item[breakIn.Entities.Length];
            view._now = (EntityState[])breakIn.States.Clone();
            view._ids = breakIn;
            ToolPilesView.Add(view.gameObject, breakIn);
            view._onStreet = onStreet;
            view._parent = view.transform;
            view._inside = view.Root("Inside", Vector3.zero, 0);
            return view;
        }

        /// <summary>Builds what Begin started, a piece at each step. None of them takes much more than a frame.</summary>
        public System.Collections.IEnumerator Steps(BreakIn breakIn)
        {
            BuildYard();
            yield return null;
            BuildFloors();
            yield return null;
            BuildStairs();
            foreach (var _ in BuildWalls()) yield return null;
            Repaint();
            yield return null;
            LayFloorings();
            yield return null;
            _parent = _inside;
            BuildFurniture();
            BuildAlarmPanel();
            if (!Building) BuildWires();
            yield return null;
            for (int id = 0; id < breakIn.Entities.Length; id++)
            {
                _items[id] = BuildItem(id, breakIn);
                if (id % 12 == 11) yield return null;
            }
            _parent = transform;
            yield return null;
            foreach (var _ in Merge()) yield return null;
            Physics.SyncTransforms();
        }

        Merged _merged; // null while building, when it's all made again at every change

        /// <summary>Makes a few big pieces of the house itself. Whatever can move, break or be carried off is left alone.</summary>
        IEnumerable<int> Merge()
        {
            if (Building) yield break;
            var loose = new HashSet<Transform> { _inside };
            foreach (var item in _items)
            {
                if (item.Info.Kind == EntityKind.Wall) continue; // let go of when somebody saws through one
                foreach (var part in new[] { item.Body, item.Whole ? item.Whole.transform : null, item.Broken ? item.Broken.transform : null })
                    if (part) loose.Add(part);
            }
            foreach (var roll in _shutters.Values) loose.Add(roll.parent);
            foreach (var gate in GetComponentsInChildren<SwingGate>()) loose.Add(gate.Door); // or it'd swing without being seen to (Issue 55)
            _merged = gameObject.AddComponent<Merged>();
            foreach (int story in _merged.TakeIn(loose)) yield return story;
        }

        /// <summary>While building, leaves only what's on the story being worked on and the one below.</summary>
        public void HideOtherStories()
        {
            Robber.gameObject.SetActive(false);
            for (int id = 1; id < _items.Length; id++)
                if (!_items[id].Hidden && _items[id].Info.Kind != EntityKind.Wall && !Shown(HouseLayout.StoryOf(_items[id].Body.localPosition.y))) _items[id].Body.gameObject.SetActive(false);
        }

        /// <summary>Which story something's on, or -1 for what's never left out.</summary>
        int StoryOf(EntityInfo info, BreakIn breakIn)
        {
            int At(System.Numerics.Vector3 p) => HouseLayout.StoryOf(p.Y);
            switch (info.Kind)
            {
                case EntityKind.Loot: return At((_house.Loot[info.Index].Inside ?? _house.Loot[info.Index]).Position);
                case EntityKind.Appliance: return At(breakIn.Appliances[info.Index].Position);
                case EntityKind.Door: return breakIn.Doors[info.Index].Y;
                case EntityKind.Window: return breakIn.Windows[info.Index].Y;
                case EntityKind.Plate: return _house.Plates[info.Index].Y;
                case EntityKind.ElectricFloor: return _house.ElectricFloors[info.Index].Y;
                case EntityKind.Tripwire: return _house.Tripwires[info.Index].Tile.Y;
                case EntityKind.Snare: return _house.Snares[info.Index].Y;
                case EntityKind.Trapdoor: return _house.Trapdoors[info.Index].Y;
                case EntityKind.Pit: return _house.Pits[info.Index].Y;
                case EntityKind.Gear: return At(_house.Gears[info.Index].Mount);
                case EntityKind.Hanging: return _house.Hangings[info.Index].Tile.Y;
                case EntityKind.Camera: return At(_house.Cameras[info.Index].Mount);
                default: return -1;
            }
        }

        /// <summary>A copy of a model to show where it would go, with nothing to bump into.</summary>
        public static GameObject Ghost(string model)
        {
            if (Model(model)) return AddModel(Model(model), null, Vector3.zero, FurnitureColor);
            if (Catalog.Find(model) is not { OnWindow: true }) return null;
            var ghost = new GameObject(model);
            Hang(model, ghost.transform);
            return ghost;
        }

        void BuildYard()
        {
            var h = _house;
            const float top = -0.03f, thick = 0.4f, yard = HouseLayout.Yard;
            float far = _onStreet ? yard : 18;
            void Ground(string name, float x0, float x1, float z0, float z1, Color color, float y = top) =>
                Look.Box(name, transform, new Vector3((x0 + x1) / 2, y - thick / 2, (z0 + z1) / 2),
                    new Vector3(x1 - x0, thick, z1 - z0), color);

            const int lot = HouseLayout.LotSize;
            var shop = h.Business;
            var ground = shop != null ? PavedColor : GrassColor;
            Ground(shop != null ? "Street" : "Lawn south", -far, lot + far, -yard, 0, ground);
            Ground("Lawn north", -far, lot + far, lot, lot + far, GrassColor);
            Ground("Lawn west", -far, 0, 0, lot, GrassColor);
            Ground("Lawn east", lot, lot + far, 0, lot, GrassColor);
            // On the lot, grass only where there's no house, so pits aren't filled in by the lawn.
            for (int z = 0; z < lot; z++)
                for (int x = 0; x < lot; x++)
                {
                    int from = x;
                    while (x < lot && !h.Rooms.Contains(new Tile(x, z))) x++;
                    if (x > from) Ground(shop != null && z < shop.Front ? "Street" : "Lawn", from, x, z, z + 1, shop != null && z < shop.Front ? PavedColor : GrassColor);
                }
            if (!_onStreet)
            {
                Ground("Sidewalk", -far, lot + far, -yard - SidewalkWidth, -yard, SidewalkColor);
                Ground("Street", -far, lot + far, -far, -yard - SidewalkWidth, StreetColor);
            }
            if (h.TryGetFrontDoor(out var door, out var outward))
            {
                var out3 = outward.ToUnity();
                bool clear = out3.z < -0.5f;
                for (int z = 0; z < door.Z; z++) clear &= !h.Rooms.Contains(new Tile(door.X, z));
                if (clear && shop == null) Ground("Path", door.X, door.X + 1, -yard, door.Z - 0.1f, PathColor, 0f);
                // On the wall beside the door, whichever side has one.
                bool Wall(int step) => h.Edges.Any(e => e.IsWall && e.SamePlace(
                    new Edge(door.X + (door.AlongX ? step : 0), door.Z + (door.AlongX ? 0 : step), door.AlongX, EdgeKind.Wall)));
                var beside = (door.AlongX ? Vector3.right : Vector3.forward) * (Wall(1) || !Wall(-1) ? 0.9f : -0.9f);
                var warm = new Color(1f, 0.85f, 0.6f);
                var spot = door.Center.ToUnity() + out3 * 0.1f + beside + Vector3.up * 2;
                if (Wall(1) || Wall(-1))
                {
                    _doorOut = out3;
                    _byDoor = spot + out3 * 0.005f + Vector3.down * 0.45f;
                }
                var step = door.Center.ToUnity() + out3 * 0.5f;
                if (shop == null && Model("porch_step") && !h.Rooms.Contains(Tile.At(step.ToRules())))
                    AddModel(Model("porch_step"), Root("Porch step", step + Vector3.down * 0.19f, Quaternion.LookRotation(out3).eulerAngles.y), Vector3.zero, TrimColor);
                bool modeled = shop != null || Fixture("porch_light", spot, Quaternion.LookRotation(out3).eulerAngles.y, warm);
                Lamp("Porch light", spot + out3 * 0.7f, warm, 3.5f, 8, !modeled); // any closer, and the wall behind it burns out to white
            }

            BuildFences();

            if (shop != null) BuildOutside(shop);
            else if (FrontYard.Mailbox(h) is { } mailbox)
            {
                _mailbox = new Vector3(mailbox.X, top, mailbox.Y);
                _post = AddProp("mailbox", Root("Mailbox", _mailbox.Value, 180), Layers.Solid);
            }
            if (shop == null && !_onStreet) AddProp("trash_can", Root("Trash can", new Vector3(-0.8f, top, 1.5f), 90), Layers.Solid);
            foreach (var (x, z, yaw) in new[] { (1.2f, -0.9f, 0), (2.4f, -1.1f, 130), (16.8f, 6f, 60), (-0.8f, 11f, 200) }.Where(b => shop == null || b.Item2 > shop.Front))
                AddProp("bush", Root("Bush", new Vector3(x, top, z), yaw), Layers.Solid);
            foreach (var (at, yaw) in FrontYard.Trees(h))
            {
                var tree = Root("Tree", new Vector3(at.X, top, at.Y), yaw);
                if (!Model("tree")) continue;
                AddModel(Model("tree"), tree, Vector3.zero, GrassColor);
                Look.Box("Trunk", tree, Vector3.up, new Vector3(0.3f, 2, 0.3f), TrimColor).GetComponent<Renderer>().enabled = false;
            }

            // Keeps the player on the block.
            if (!_onStreet) foreach (var (center, size) in new[]
            {
                (new Vector3(8, 18, -10f), new Vector3(60, 40, 0.2f)),
                (new Vector3(8, 18, 19.5f), new Vector3(60, 40, 0.2f)),
                (new Vector3(-6f, 18, 4), new Vector3(0.2f, 40, 60)),
                (new Vector3(22f, 18, 4), new Vector3(0.2f, 40, 60)),
            })
            {
                var edge = Look.Box("Edge of the block", transform, center, size, Color.black, Layers.Glass);
                edge.GetComponent<Renderer>().enabled = false;
            }

            // Stands beside the street with its arm over it.
            var sodium = new Color(1f, 0.72f, 0.42f);
            var post = new Vector3(FrontYard.Light.X, top, FrontYard.Light.Y);
            bool streetlight = Fixture("streetlight", post, 180, sodium);
            if (streetlight) Look.Box("Post", transform, post + Vector3.up * 2, new Vector3(0.2f, 4, 0.2f), TrimColor).GetComponent<Renderer>().enabled = false;
            Lamp("Streetlight", post + new Vector3(0, 4.1f, -1.3f), sodium, 14, 22, !streetlight);
            if (!_onStreet) ParkVan();
            if (_van && _burglarSkin == Outfits.Krampus) _van.gameObject.SetActive(false); // he came on foot
        }

        static readonly Color PavedColor = new Color(0.3f, 0.3f, 0.31f);

        /// <summary>Signs, pumps and shopping carts.</summary>
        void BuildOutside(Business shop)
        {
            foreach (var (model, at, yaw) in shop.Outside)
            {
                if (!Model(model) || _onStreet && model == "trash_can") continue; // TrashCans has the ones out there
                bool sign = model.StartsWith("sign_"), canopy = model == "gas_canopy";
                var root = Root(model, at.ToUnity() + (at.Y == 0 ? Vector3.down * 0.03f : Vector3.zero), yaw);
                if (!sign && !canopy)
                {
                    AddProp(model, root, Layers.Solid);
                    continue;
                }
                AddModel(Model(model), root, Vector3.zero, TrimColor);
                var white = new Color(1f, 0.96f, 0.86f);
                if (sign) Lamp("Sign light", at.ToUnity() + new Vector3(0, 0.6f, -1.2f), white, 5, 9, false);
                if (!canopy) continue;
                foreach (int x in new[] { -3, 3 })
                    foreach (float z in new[] { -1.5f, 1.5f })
                        Look.Box("Canopy post", root, new Vector3(x, 2.3f, z), new Vector3(0.4f, 4.6f, 0.4f), TrimColor).GetComponent<Renderer>().enabled = false;
                foreach (int x in new[] { -2, 2 }) Lamp("Canopy light", at.ToUnity() + new Vector3(x, 4.3f, 0), white, 9, 11, false);
            }

            // An awning's pieces are open at the sides, so they run on as one. Its ends get a flap each, the right one flipped.
            var run = shop.Outside.Where(o => o.Item1.StartsWith("awning_") && !o.Item1.EndsWith("_endcap")).OrderBy(o => o.Item2.X).ToList();
            if (run.Count == 0 || !(Model(run[0].Item1 + "_endcap") is { } cap)) return;
            foreach (var (end, flipped) in new[] { (run[^1], false), (run[0], true) })
            {
                var root = Root("Awning end", end.Item2.ToUnity(), end.Item3);
                var flap = AddModel(cap, root, new Vector3(flipped ? 0.5f : -0.5f, 0, 0), Color.white);
                if (flipped) flap.transform.localScale = new Vector3(-1, 1, 1);
            }
        }

        /// <summary>True for the glass across the front of a shop, and the door in it.</summary>
        bool IsShopFront(Edge e) => _house.Business != null && e.AlongX && e.Y == 0 && e.Z == _house.Business.Front && (e.Kind == EdgeKind.Window || e.Kind == EdgeKind.FrontDoor) && Model("wall_storefront");

        /// <summary>Parked with its back to the front path and the doors thrown open. On a tape it's the plain one, so it never says whose it was.</summary>
        public void ParkVan(string skin = null)
        {
            var van = Root("Van", _house.Van.ToUnity(), 270);
            van.gameObject.AddComponent<Usable>().Entity = Usable.Van;
            var body = Look.Box("Body", van, new Vector3(0, 1.15f, 0), new Vector3(1.8f, 2, 4), new Color(0.75f, 0.75f, 0.72f));
            var model = Model("van");
            if (!model) return;
            body.GetComponent<Renderer>().enabled = false;
            var copy = AddModel(model, van, Vector3.zero, Color.white).transform;
            if (Model("van_cab")) AddModel(Model("van_cab"), van, Vector3.zero, Color.white);
            foreach (var (name, turn) in new[] { ("van_door_left", 165), ("van_door_right", -165) })
                if (copy.Find(name) is Transform door && door) door.localRotation = Quaternion.Euler(0, turn, 0);
            (_van, _vanOut) = (van, false);
            if (skin != null) Skins.Paint(van, skin);
            Lamp("Cargo light", van.localPosition + van.localRotation * new Vector3(0, 2.02f, -0.7f), new Color(1f, 0.9f, 0.7f), 1.6f, 3.5f);
        }

        bool _vanOut;

        /// <summary>The one outside, whether or not it's to be seen just now.</summary>
        public Transform Van => _van;

        /// <summary>While somebody's driving it, it's one of the street's, and this one isn't there. Nor is what's in it, with the doors shut. (docs/plan-seamless.md, step 4)</summary>
        public void TakeVan(bool away)
        {
            if (!_van || _vanOut == away) return;
            _vanOut = away;
            _van.gameObject.SetActive(!away);
            foreach (int id in _load.Keys) _items[id].Body.gameObject.SetActive(!away);
            if (CargoLight is { } bulb) bulb.gameObject.SetActive(!away);
        }

        Transform CargoLight => transform.Cast<Transform>().FirstOrDefault(part => part.name.StartsWith("Cargo light"));

        /// <summary>Somewhere else on the lot, with everything that's in it.</summary>
        public void MoveVan(Vector3 at, float yaw)
        {
            if (!_van) return;
            var (was, turned) = (_van.localPosition, _van.localRotation);
            var turn = Quaternion.Euler(0, yaw, 0);
            if ((was - at).sqrMagnitude < 1e-6f && Quaternion.Angle(turned, turn) < 0.05f) return;
            var by = turn * Quaternion.Inverse(turned);
            _van.SetLocalPositionAndRotation(at, turn);
            foreach (int id in _load.Keys) Along(_items[id].Body);
            if (CargoLight is { } bulb) Along(bulb);

            void Along(Transform part) => part.SetLocalPositionAndRotation(at + by * (part.localPosition - was), by * part.localRotation);
        }

        public const float SidewalkWidth = 1.5f;
        public static readonly Color PathColor = new Color(0.41f, 0.4f, 0.4f), SidewalkColor = new Color(0.36f, 0.36f, 0.35f), StreetColor = new Color(0.13f, 0.13f, 0.15f);

        // From too far away to see in, a lit room is just a warm window.
        readonly List<(Edge edge, Renderer pane)> _warmWindows = new List<(Edge, Renderer)>();
        bool _warm;
        const float LightsUp = 6.5f; // this far from a lamp

        void AddWarmWindow(Edge edge, Transform piece, bool insideIsFront)
        {
            if (!_onStreet || !_house.Lights.Any(l => HouseLayout.StoryOf(l.Y) == edge.Y && new Vector2(l.X - edge.Center.X, l.Z - edge.Center.Z).magnitude < LightsUp)) return;
            var pane = Look.Box("Warm window", piece, new Vector3(0, (Sill + WindowTop) / 2, insideIsFront ? 0.2f : -0.2f), new Vector3(OpeningWidth + 0.1f, WindowTop - Sill + 0.1f, 0.01f), Color.black, 0, "Glow", collides: false).GetComponent<Renderer>();
            pane.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pane.enabled = false;
            _warmWindows.Add((edge, pane));
        }

        /// <summary>Outdoor lamps come on when it's dark. Indoor ones are lit only for someone near enough to see in.</summary>
        public void SetLamps(bool dark, bool near)
        {
            foreach (var lamp in _porchLamps) lamp.enabled = dark;
            foreach (var lamp in _roomLamps) lamp.enabled = dark && near && !_lightsOut;
            bool warm = dark && !near && !_lightsOut;
            if (warm != _warm)
            {
                _warm = warm;
                foreach (var (edge, pane) in _warmWindows)
                {
                    pane.enabled = warm;
                    if (!warm) continue;
                    bool covered = Front.CoveringOn(_house, Front.NameOf(edge)) is { } hung && Catalog.Find(hung.Id).IsShut;
                    pane.sharedMaterial = Look.Material(covered ? new Color(0.2f, 0.13f, 0.06f) : new Color(0.44f, 0.31f, 0.15f), "Glow");
                }
            }
            foreach (var item in _items)
                if (item.Works) item.Works.Near = near;
        }

        Light _lookout;

        /// <summary>The light somebody's put on to look out by. It lands on their front lawn, so it can be seen from over the road.</summary>
        public void LightLookout(bool on)
        {
            if (!on && !_lookout) return;
            if (!_lookout)
            {
                _lookout = new GameObject("Lookout light").AddComponent<Light>();
                _lookout.transform.SetParent(transform, false);
                _lookout.transform.localPosition = BreakIn.LookoutOf(_house).ToUnity() + new Vector3(0, 2.2f, -0.2f);
                (_lookout.type, _lookout.range, _lookout.intensity, _lookout.color, _lookout.shadows) = (LightType.Point, 10, 10, new Color(1f, 0.85f, 0.6f), LightShadows.None);
            }
            _lookout.enabled = on;
        }

        /// <summary>Lets somebody in by an open front door.</summary>
        public void LetIn()
        {
            if (_threshold) _threshold.SetActive(false);
        }

        /// <summary>
        /// You've just left, and it's only the house on the street until it's been put up again: nobody's in it, the front door's not
        /// for strolling in by, and the van that was parked outside has gone, with whatever was in it.
        /// </summary>
        public void Vacate()
        {
            PocketsTo = null;
            if (_threshold) _threshold.SetActive(true);
            foreach (var body in GetComponentsInChildren<RobberBody>())
                if (body.name == LeftOfficer || body.name == LeftResident) _staying.Add(body);
                else body.gameObject.SetActive(false);
            if (!_van) return;
            _van.gameObject.SetActive(false);
            foreach (int id in _load.Keys) _items[id].Body.gameObject.SetActive(false);
            foreach (Transform part in transform)
                if (part.name.StartsWith("Cargo light")) part.gameObject.SetActive(false); // and its bulb
        }

        readonly List<RobberBody> _staying = new List<RobberBody>();

        public const string LeftOfficer = "Officer from the job";
        const string LeftResident = "Resident from the job";

        /// <summary>Whether there's anybody left from the job, outside or with an officer's hands on them.</summary>
        public bool HasPeopleLeft => _staying.Count > 0;

        /// <summary>They go once the street has the police to show instead, or whoever lives there.</summary>
        public void SendOff(bool police, bool resident)
        {
            foreach (var body in _staying.ToArray())
            {
                if (body && !(body.name == LeftResident ? resident : police)) continue;
                if (body) body.gameObject.SetActive(false);
                _staying.Remove(body);
            }
        }

        /// <summary>Whoever lives here came out after somebody, and they're still standing there.</summary>
        public void LeaveResident()
        {
            if (_other && _other.gameObject.activeInHierarchy && !OtherIsBurglar && !_house.IsInside(transform.InverseTransformPoint(_other.transform.position).ToRules())) _other.name = LeftResident;
        }

        /// <summary>Everything loose in the house, which can't be made out from far away.</summary>
        public void ShowInside(bool show)
        {
            if (_inside.gameObject.activeSelf != show) _inside.gameObject.SetActive(show);
        }

        // The van's cargo space, and the boxes over its back wheels.
        static readonly Bounds Cargo = Span(-0.83f, 0.83f, 0.5f, 2.05f, -1.9f, 0.48f);
        static readonly Bounds[] WheelArches = { Span(-0.86f, -0.62f, 0.5f, 0.78f, -1.78f, -0.92f), Span(0.62f, 0.86f, 0.5f, 0.78f, -1.78f, -0.92f) };

        static Bounds Span(float x0, float x1, float y0, float y1, float z0, float z1)
        {
            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1));
            return bounds;
        }

        /// <summary>Stacks something in the van, filling it from the front. False if there's no room.</summary>
        bool Load(int id, Transform body)
        {
            if (_load.ContainsKey(id)) return true;
            if (!_van || !FindRoom(_load.Values, body, out var spot, out var at, out var turned)) return false;
            _load[id] = spot;
            body.SetLocalPositionAndRotation(_van.localPosition + _van.localRotation * at, _van.localRotation * turned);
            return true;
        }

        /// <summary>Where something goes in a van with this much in it already, from the van. False if there's no room.</summary>
        internal static bool FindRoom(IEnumerable<Bounds> load, Transform body, out Bounds spot, out Vector3 at, out Quaternion turned)
        {
            var taken = load.Concat(WheelArches).ToList();
            float best = float.MaxValue;
            (spot, at, turned) = (new Bounds(), Vector3.zero, Quaternion.identity);
            foreach (int yaw in new[] { 180, 90 })
            {
                var turn = Quaternion.Euler(0, yaw, 0);
                var size = BoundsOf(body, turn).size;
                for (float z = Cargo.max.z - size.z / 2; z >= Cargo.min.z + size.z / 2; z -= 0.05f)
                    for (float x = Cargo.min.x + size.x / 2; x <= Cargo.max.x - size.x / 2; x += 0.05f)
                    {
                        // Low and toward the front, but sooner on top of something than far back.
                        float cost = (Cargo.max.z - z - size.z / 2) * 1.2f + Mathf.Abs(x) * 0.02f;
                        if (cost >= best) continue;
                        float y = RestingHeight(taken, x, z, size);
                        if (y + size.y > Cargo.max.y) continue;
                        cost += y - Cargo.min.y;
                        if (cost >= best) continue;
                        best = cost;
                        spot = new Bounds(new Vector3(x, y + size.y / 2, z), size);
                        turned = turn;
                    }
            }
            if (best == float.MaxValue) return false;
            at = spot.center - BoundsOf(body, turned).center;
            return true;
        }

        /// <summary>How high something would sit here, or infinity if it would topple off.</summary>
        static float RestingHeight(List<Bounds> taken, float x, float z, Vector3 size)
        {
            float height = Cargo.min.y;
            foreach (var other in taken)
                if (Mathf.Abs(other.center.x - x) < other.extents.x + size.x / 2 - 0.005f &&
                    Mathf.Abs(other.center.z - z) < other.extents.z + size.z / 2 - 0.005f)
                    height = Mathf.Max(height, other.max.y);
            if (height <= Cargo.min.y) return height;
            int held = 0;
            for (int i = 0; i < 25; i++)
            {
                float px = x + (i % 5 - 2) * 0.22f * size.x, pz = z + (i / 5 - 2) * 0.22f * size.z;
                if (taken.Any(o => o.max.y > height - 0.02f && Mathf.Abs(o.center.x - px) <= o.extents.x && Mathf.Abs(o.center.z - pz) <= o.extents.z)) held++;
                else if (i == 12) return float.PositiveInfinity; // nothing under its middle
            }
            return held >= 15 ? height : float.PositiveInfinity;
        }

        /// <summary>The space something takes up around its pivot when it's turned this way.</summary>
        static Bounds BoundsOf(Transform body, Quaternion turn)
        {
            var bounds = new Bounds();
            bool any = false;
            foreach (var part in body.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!part.sharedMesh || !part.GetComponent<Renderer>().enabled) continue;
                var box = part.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = box.center + Vector3.Scale(box.extents, new Vector3(i & 1, i >> 1 & 1, i >> 2) * 2 - Vector3.one);
                    corner = turn * body.InverseTransformPoint(part.transform.TransformPoint(corner));
                    if (any) bounds.Encapsulate(corner);
                    else bounds = new Bounds(corner, Vector3.zero);
                    any = true;
                }
            }
            return bounds;
        }

        static string ModelOf(FenceStyle style) => style switch
        {
            FenceStyle.Chain => "fence_chain_panel", FenceStyle.Picket => "fence_picket_panel",
            FenceStyle.Hedge => "hedge", FenceStyle.Gate => "fence_gate", _ => "fence_panel",
        };

        /// <summary>The gate that goes with a fence. (Issue 101)</summary>
        static string GateOf(FenceStyle fence) => fence switch
        {
            FenceStyle.Chain => "fence_gate_chain", FenceStyle.Picket => "fence_gate_picket", FenceStyle.Hedge => "fence_gate_hedge", _ => "fence_gate",
        };

        static string SoundOf(FenceStyle fence) => fence switch
        {
            FenceStyle.Chain => "gate_chain", FenceStyle.Picket => "gate_picket", FenceStyle.Hedge => "gate_hedge", _ => "gate",
        };

        void BuildFences()
        {
            var middle = new Vector3(HouseLayout.LotSize / 2f, 0, HouseLayout.LotSize / 2f);
            foreach (var f in _house.Fences)
            {
                // The good side faces out, toward the street and the neighbors, and the rails face the house. (Issue 102)
                var at = f.Line.Center.ToUnity();
                bool flip = Vector3.Dot(f.Line.Normal.ToUnity(), middle - at) > 0;
                var root = Root("Fence", at, (f.Line.AlongX ? 0 : 90) + (flip ? 180 : 0));
                var like = f.IsGate ? Fence.GateLike(_house.Fences, f.Line) : f.Style;
                var model = Model(f.IsGate ? GateOf(like) : ModelOf(f.Style));
                if (model) AddModel(model, root, Vector3.zero, TrimColor);
                if (f.IsGate)
                {
                    foreach (var door in root.GetComponentsInChildren<Transform>().Where(t => t.name == "fence_gate_door").ToList()) SwingGate.Add(door.parent.gameObject, SoundOf(like));
                    continue;
                }
                var box = Look.Box("Fence", root, Vector3.up * f.Height / 2, new Vector3(1, f.Height, f.Thickness), TrimColor, f.Style == FenceStyle.Chain ? Layers.Glass : Layers.Solid);
                if (model) box.GetComponent<Renderer>().enabled = false;
            }

            // One post every other tile along a run, and one wherever it turns, ends or changes.
            var lines = _house.Fences.GroupBy(f => (f.Line.X, f.Line.Z, f.Line.AlongX)).ToDictionary(g => g.Key, g => g.First().Style);
            foreach (var (x, z) in lines.Keys.SelectMany(f => new[] { (f.X, f.Z), f.AlongX ? (f.X + 1, f.Z) : (f.X, f.Z + 1) }).Distinct().ToList())
            {
                FenceStyle? On(int lineX, int lineZ, bool alongX) => lines.TryGetValue((lineX, lineZ, alongX), out var style) ? style : (FenceStyle?)null;
                FenceStyle? west = On(x - 1, z, true), east = On(x, z, true), south = On(x, z - 1, false), north = On(x, z, false);
                var all = new[] { west, east, south, north }.Where(s => s != null).Select(s => s.Value).OrderBy(s => s == FenceStyle.Gate).ToList();
                bool straight = all.Count == 2 && (west != null && east != null || south != null && north != null);
                if (all.Count(s => s == FenceStyle.Hedge) > 1 && !straight)
                    AddModel(Model("hedge"), Scaled(Root("Hedge corner", new Vector3(x, 0, z), 0), new Vector3(0.6f, 0.998f, 1)), Vector3.zero, TrimColor);
                all.RemoveAll(s => s == FenceStyle.Hedge);
                // Between two gates, or at the end of one: the same as the rest of the fence.
                if (all.Count > 0 && all[0] == FenceStyle.Gate)
                {
                    var gate = west == FenceStyle.Gate ? (x - 1, z, true) : east == FenceStyle.Gate ? (x, z, true) : south == FenceStyle.Gate ? (x, z - 1, false) : (x, z, false);
                    all[0] = Fence.GateLike(_house.Fences, new Edge(gate.Item1, gate.Item2, gate.Item3, EdgeKind.Wall));
                    if (all[0] == FenceStyle.Hedge) continue; // its gate has posts of its own
                }
                if (all.Count == 0 || straight && west == east && south == north && ((x + z) & 1) != 0) continue;
                var post = Model(all[0] == FenceStyle.Chain ? "fence_chain_post" : all[0] == FenceStyle.Picket ? "fence_picket_post" : "fence_post");
                if (post) AddModel(post, Root("Post", new Vector3(x, 0, z), 0), Vector3.zero, TrimColor);
            }
        }

        static Transform Scaled(Transform root, Vector3 scale)
        {
            root.localScale = scale;
            return root;
        }

        /// <summary>Puts the police tape up, or takes it down because somebody's opened the door.</summary>
        public void ShowTape(bool up)
        {
            var tape = transform.Find("Police tape");
            if (up && !tape) TapeOff();
            else if (!up && tape) Destroy(tape.gameObject);
        }

        readonly List<GameObject> _mail = new List<GameObject>();
        int _mailDays;

        /// <summary>What's come while whoever lives here's been away, by how many days that is: the mailbox won't shut, and there's a paper a day on the walk. (docs/plan-people.md)</summary>
        public void ShowMail(int days)
        {
            if (days == _mailDays || !(_mailbox is { } box) || !_post) return;
            _mailDays = days;
            foreach (var thing in _mail) Destroy(thing);
            _mail.Clear();
            bool full = days > 0 && Model("mailbox_open_full");
            if (_merged) _merged.LetGo(_post.transform);
            foreach (var part in _post.GetComponentsInChildren<Renderer>()) part.enabled = !full;
            GameObject Put(string model, Vector3 at, float yaw)
            {
                var root = Root(model, at, yaw);
                AddProp(model, root, 0);
                _mail.Add(root.gameObject);
                return root.gameObject;
            }
            if (full) Put("mailbox_open_full", box, 180);
            for (int i = 0; i < Mathf.Min(days, 3); i++) Put("newspaper", new Vector3(box.x - 1.1f - i % 2 * 0.45f, box.y, box.z + 0.5f + i * 0.55f), 25 + i * 70);
        }

        int? _frontDoor;
        int FrontDoor => _frontDoor ??= _ids.Doors.FindIndex(d => d.Kind == EdgeKind.FrontDoor);

        /// <summary>Where the front door is, if there's one.</summary>
        public Vector3? FrontDoorAt => FrontDoor < 0 ? (Vector3?)null : transform.TransformPoint(_ids.Doors[FrontDoor].Center.ToUnity());
        EntityState _frontWas;
        bool _lettingThrough;

        /// <summary>Whoever lives here's going in or out of the front door, or isn't any more, and it goes back how it was. (docs/plan-people.md)</summary>
        public void LetThrough(bool somebody)
        {
            if (somebody == _lettingThrough) return;
            int door = FrontDoor;
            if (door < 0) return;
            _lettingThrough = somebody;
            int id = _ids.Id(EntityKind.Door, door);
            var at = transform.TransformPoint(_ids.Doors[door].Center.ToUnity() + Vector3.up);
            if (somebody)
            {
                _frontWas = _now[id];
                if (_frontWas.State is DoorState.Open or DoorState.Smashed or DoorState.Wedged) return;
                Show(id, new EntityState { Position = _frontWas.Position, Yaw = _frontWas.Yaw, State = DoorState.Open });
                Sounds.Play("door_open", at);
            }
            else if (_now[id].State != _frontWas.State)
            {
                Show(id, _frontWas);
                Sounds.Play("door_close", at);
            }
        }

        /// <summary>
        /// A barricade across the front walk and a road closed sign out by the curb, once the police have gone. They go with the tape, under the same
        /// object, so they come down when it does. (docs/plan-unused-models.md)
        /// </summary>
        void Cordon(Transform tape, Vector3 door, Vector3 outward)
        {
            var flat = Quaternion.LookRotation(outward);
            var cordon = tape.gameObject.AddComponent<PoliceSigns>();
            void Put(string model, Vector3 at, Quaternion facing)
            {
                if (Model(model) is not { } found) return;
                var thing = new GameObject(model).transform;
                thing.SetParent(transform, false);
                thing.SetLocalPositionAndRotation(new Vector3(at.x, 0, at.z), facing);
                thing.SetParent(tape, true);
                AddModel(found, thing, Vector3.zero, Color.white);
                Barricade.Open(thing);
                cordon.Hold(thing.gameObject);
            }
            var across = door + outward * 2.6f;
            if (_mailbox is { } box) // it's right beside the walk, so the barricade goes toward the other side of it (Issue 99)
            {
                var clear = Placing.ClearOf(new System.Numerics.Vector2(across.x, across.z), new System.Numerics.Vector2(outward.x, outward.z),
                    new System.Numerics.Vector2(1, 0.33f), new System.Numerics.Vector2(box.x, box.z), 0.4f);
                (across.x, across.z) = (clear.X, clear.Y);
            }
            Put("police_barricade", across, flat);
            var curb = _house.Van.ToUnity();
            Put("road_closed", new Vector3(curb.x + 3.5f, 0, curb.z), Quaternion.Euler(0, 90, 0));
        }

        /// <summary>The police have been, and crossed the front door off.</summary>
        /// <summary>
        /// Nice things inside show from the street: a porch light, then a car out front, then a shiny one. Worth keeping them for,
        /// and worth robbing them for. (0.8)
        /// </summary>
        public void LooksWellOff(int tier, int lot)
        {
            if (transform.Find("Well off")) return;
            var root = new GameObject("Well off").transform;
            root.SetParent(transform, false);
            if (_house.TryGetFrontDoor(out var door, out var outward))
            {
                var o = outward.ToUnity();
                var side = Vector3.Cross(Vector3.up, o).normalized;
                var at = door.Center.ToUnity() + o * 0.15f + side * 0.85f;
                if (Model("porch_light") is { } light) AddModel(light, Scaled(Root("Porch light", at + Vector3.up * 1.9f, 0), Vector3.one), Vector3.zero, Color.white).transform.SetParent(root, true);
                var glow = new GameObject("Porch glow").AddComponent<Light>();
                glow.transform.SetParent(root, false);
                glow.transform.localPosition = at + Vector3.up * 2 + o * 0.65f;
                (glow.type, glow.range, glow.intensity, glow.color) = (LightType.Point, 6, 1.6f, new Color(1, 0.8f, 0.55f));
            }
        }

        /// <summary>The car that goes with it, once the street's own is out of its spot.</summary>
        public void ParkTheirCar(int tier, int lot)
        {
            if (transform.Find("Well off") is not { } root || root.Find("Their car")) return;
            if (Model(ParkedCars.Nice(lot, tier >= 3, Winter.IsHere)) is { } car)
            {
                var spot = new GameObject("Their car").transform;
                spot.SetParent(root, false);
                spot.SetLocalPositionAndRotation(_house.Van.ToUnity() + Vector3.left * 7, Quaternion.Euler(0, 270, 0));
                var parked = AddModel(car, spot, Vector3.zero, Color.white);
                if (tier >= 3) PaintPearl(parked); // the shiny one's pearl
            }
        }

        static readonly Dictionary<string, Material> Pearls = new Dictionary<string, Material>();

        /// <summary>
        /// Pearl paint on a car's body only. The body is whichever palette square covers the most of it; the rims, bumpers, lights,
        /// and glass are other squares, so they keep their own color. Cars of the same model share one material.
        /// </summary>
        internal static void PaintPearl(GameObject car)
        {
            foreach (var part in car.GetComponentsInChildren<MeshRenderer>())
            {
                if (!part.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh || !filter.sharedMesh.isReadable) continue;
                var palette = part.sharedMaterial ? part.sharedMaterial.mainTexture : null;
                if (!palette) continue;
                if (!Pearls.TryGetValue(car.name, out var pearl) || !pearl)
                {
                    if (Resources.Load<Shader>("Prototype/Pearl") is not { } shader) return;
                    var mesh = filter.sharedMesh;
                    var (uv, at, tris) = (mesh.uv, mesh.vertices, mesh.triangles);
                    var area = new Dictionary<Vector2Int, float>();
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        var middle = (uv[tris[t]] + uv[tris[t + 1]] + uv[tris[t + 2]]) / 3;
                        var cell = new Vector2Int(Mathf.FloorToInt(Mathf.Clamp01(middle.x) * 7.999f), Mathf.FloorToInt(Mathf.Clamp01(middle.y) * 7.999f)); // 8 squares by 8
                        area[cell] = area.GetValueOrDefault(cell) + Vector3.Cross(at[tris[t + 1]] - at[tris[t]], at[tris[t + 2]] - at[tris[t]]).magnitude;
                    }
                    var body = area.OrderByDescending(a => a.Value).First().Key;
                    Pearls[car.name] = pearl = new Material(shader) { mainTexture = palette };
                    pearl.SetVector("_BodyCell", new Vector4(body.x, body.y));
                }
                part.sharedMaterial = pearl;
            }
        }

        /// <summary>A red X sprayed on the front door: somebody who robbed you, face showing, lives here. Only you see it. (0.8)</summary>
        public void MarkedForEven()
        {
            if (transform.Find("Marked") || !_house.TryGetFrontDoor(out var door, out var outward)) return;
            var root = new GameObject("Marked").transform;
            root.SetParent(transform, false);
            var o = outward.ToUnity();
            root.localPosition = door.Center.ToUnity() + o * 0.09f + Vector3.up * 1.3f;
            root.localRotation = Quaternion.LookRotation(o);
            var paint = Look.Material(new Color(0.75f, 0.05f, 0.05f));
            foreach (float tilt in new[] { 45f, -45f })
            {
                var stroke = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(stroke.GetComponent<Collider>());
                stroke.transform.SetParent(root, false);
                stroke.transform.localRotation = Quaternion.Euler(0, 180, tilt); // facing the street
                stroke.transform.localScale = new Vector3(0.9f, 0.11f, 1);
                stroke.GetComponent<Renderer>().sharedMaterial = paint;
            }
        }

        public void TapeOff()
        {
            if (!_house.TryGetFrontDoor(out var door, out var outward)) return;
            var at = new GameObject("Police tape").transform;
            at.SetParent(transform, false);
            at.SetLocalPositionAndRotation(door.Center.ToUnity() + outward.ToUnity() * 0.16f, Quaternion.LookRotation(-outward.ToUnity()));
            if (Model("police_tape_door"))
            {
                at.SetLocalPositionAndRotation(door.Center.ToUnity() + outward.ToUnity() * 0.13f, Quaternion.LookRotation(outward.ToUnity()));
                AddModel(Model("police_tape_door"), at, Vector3.zero, Color.yellow);
                Cordon(at, door.Center.ToUnity(), outward.ToUnity()); // once the tape's turned the right way, or they'd turn with it, into the backyard (Issue 46)
                return;
            }
            Cordon(at, door.Center.ToUnity(), outward.ToUnity());
            var yellow = new Color(1, 0.8f, 0.05f);
            foreach (var (height, tilt) in new[] { (0.95f, 14f), (1.25f, -18f), (1.65f, 6f) })
            {
                var strip = new GameObject("Strip").transform;
                strip.SetParent(at, false);
                strip.SetLocalPositionAndRotation(new Vector3(0, height, height * -0.005f), Quaternion.Euler(0, 0, tilt));
                Look.Box("Tape", strip, Vector3.zero, new Vector3(1.15f, 0.085f, 0.004f), yellow, collides: false);
                StreetSign.Write(strip, "Police line", 0.06f, 0.95f, 0.05f, Color.black, (Vector3.back, 0));
            }
        }

        /// <summary>Puts brass numbers on the wall beside the front door.</summary>
        public void ShowNumber(int number)
        {
            if (_house.Business != null || !(_byDoor is Vector3 spot)) return;
            string digits = number.ToString();
            const float size = 1.4f, apart = 0.035f;
            var right = Vector3.Cross(Vector3.up, -_doorOut);
            var models = digits.Select(d => Model("house_number_" + d)).ToArray();
            // A 1 is a lot thinner than the rest. (Issue 100)
            var middles = Placing.InARow(models.Select(m => m && m.GetComponentInChildren<MeshFilter>() is { } shape && shape && shape.sharedMesh ? shape.sharedMesh.bounds.size.x * size : 0.168f).ToArray(), apart);
            for (int i = 0; i < digits.Length; i++)
            {
                var model = models[i];
                if (model) AddModel(model, Scaled(Root("Number", spot + right * middles[i], Quaternion.LookRotation(_doorOut).eulerAngles.y), Vector3.one * size), Vector3.zero, LootColor);
            }
        }

        /// <summary>Adds a light's model with its lamp glowing. The light itself is separate. False if there's no model.</summary>
        bool Fixture(string name, Vector3 at, float yaw, Color glow)
        {
            var model = Model(name);
            if (!model) return false;
            foreach (var part in AddModel(model, Root(name, at, yaw), Vector3.zero, TrimColor).GetComponentsInChildren<Renderer>())
            {
                part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // or it would block its own light
                if (part.name.EndsWith("_lamp")) part.sharedMaterial = Look.Material(glow, "Glow");
            }
            return true;
        }

        void Lamp(string name, Vector3 at, Color color, float intensity, float range, bool bulb = true)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(transform, false);
            light.transform.localPosition = at;
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.enabled = !Building;
            (name == "Ceiling light" ? _roomLamps : _porchLamps).Add(light);
            light.shadows = LightShadows.None; // until it's one of the nearest, which Lamps decides
            // A point light draws six shadow maps, so keep each one small.
            if (Application.isPlaying) light.gameObject.AddComponent<UniversalAdditionalLightData>().additionalLightsShadowResolutionTier =
                UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow;
            Lamps.Add(light, name == "Ceiling light");
            if (!bulb) return;
            var box = Look.Box(name + " bulb", transform, at + Vector3.up * 0.15f, new Vector3(0.2f, 0.08f, 0.2f),
                color, 0, "Glow", collides: false);
            box.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>Puts up houses a piece and a box for every floor tile, the way a house being built is. Only for comparing the two.</summary>
        public static bool TileByTile;

        void BuildFloors()
        {
            if (!TileByTile && Model("floor_plain") is { } plain)
            {
                // The same as below, laid all at once.
                var tiles = _house.Floors.Where(t => Shown(t.Y) && !_house.Trapdoors.Contains(t)).ToList();
                if (!Building) Slabs.Solid(transform, "Floor", tiles, Slab); // nobody stands on it in the builder
                bool electric = Model("floor_electric");
                Slabs.Lay(transform, "Floor", plain, tiles.Where(t => !electric || !_house.ElectricFloors.Contains(t))
                    .Select(t => (t.Center.ToUnity(), (t.X + t.Z) % 2 == 0 ? FloorColor : FloorColor * 1.12f)));
            }
            else foreach (var tile in _house.Floors.Where(t => Shown(t.Y) && !_house.Trapdoors.Contains(t)))
            {
                var c = tile.Center.ToUnity();
                bool dark = (tile.X + tile.Z) % 2 == 0; // makes the grid visible
                var box = Look.Box("Floor", transform, c + Vector3.down * Slab / 2, new Vector3(1, Slab, 1), FloorColor);
                if (Model("floor_electric") && _house.ElectricFloors.Contains(tile)) box.GetComponent<Renderer>().enabled = false;
                else Dress(box, Model("floor_plain"), transform, c, dark ? FloorColor : FloorColor * 1.12f);
            }

            var pits = new HashSet<Tile>(_house.Pits.Concat(_house.Trapdoors).Where(p => p.Y == 0 && Shown(0)));
            foreach (var pit in pits)
            {
                var c = pit.Center.ToUnity();
                var earth = new Color(0.12f, 0.1f, 0.09f);
                var bottom = Look.Box("Pit bottom", transform, c + Vector3.down * (PitDepth + 0.1f), new Vector3(1, 0.2f, 1), earth);
                Dress(bottom, Model("pit_bottom"), transform, c + Vector3.down * PitDepth, earth);
                foreach (var side in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                {
                    var next = new Tile(Mathf.FloorToInt(c.x + side.x), Mathf.FloorToInt(c.z + side.z));
                    if (pits.Contains(next)) continue;
                    var size = new Vector3(side.x != 0 ? 0.1f : 1, PitDepth - Slab, side.z != 0 ? 0.1f : 1);
                    var wall = Look.Box("Pit side", transform, c + side * 0.55f + Vector3.down * (PitDepth + Slab) / 2, size, earth);
                    var face = Root("Pit face", c + side * 0.5f + Vector3.down * Slab, Quaternion.LookRotation(-side).eulerAngles.y);
                    Dress(wall, Model("pit_side"), face, Vector3.zero, earth);
                }
                for (int i = 0; i < 9 && !Model("pit_bottom"); i++)
                    Look.Box("Spike", transform, c + new Vector3(i % 3 * 0.3f - 0.3f, 0.25f - PitDepth, i / 3 * 0.3f - 0.3f),
                        new Vector3(0.05f, 0.5f, 0.05f), new Color(0.5f, 0.5f, 0.5f), collides: false);
            }

            // The ceiling is the next story's floor, or a roof if there isn't one: top at 3, body hanging below it.
            if (!Building)
            {
                var floors = new HashSet<Tile>(_house.Floors);
                var open = new List<Tile>();
                foreach (var tile in _house.Enclosed())
                {
                    if (floors.Contains(tile.Above) || _house.Rooms.Contains(tile.Above)) continue;
                    open.Add(tile);
                    if (!TileByTile && Model("roof_flat")) continue; // laid all at once, below
                    var top = tile.Above.Center.ToUnity();
                    var box = Look.Box("Ceiling", transform, top + Vector3.down * Slab / 2, new Vector3(1, Slab, 1), CeilingColor);
                    // A hair above the wall tops, or the two flicker.
                    Dress(box, Model("roof_flat"), transform, top + Vector3.up * 0.003f, CeilingColor);
                }
                if (!TileByTile && Model("roof_flat") is { } flat)
                {
                    Slabs.Solid(transform, "Ceiling", open.Select(t => t.Above), Slab);
                    // A hair above the wall tops, or the two flicker.
                    Slabs.Lay(transform, "Ceiling", flat, open.Select(t => (t.Above.Center.ToUnity() + Vector3.up * 0.003f, CeilingColor)));
                }
                var flatOnes = _house.FlatRoof ? open : Roofs.Build(transform, open, _house.Rooms);
                if (_house.RoofLights) Festive.LightRoof(transform, _house);
                if (Winter.IsHere && flatOnes.Count > 0 && Model("snow_roof_flat") is { } snowed)
                    Slabs.Lay(transform, "Snow", snowed, flatOnes.Select(t => (t.Above.Center.ToUnity() + Vector3.up * 0.006f, CeilingColor)));
            }

            foreach (var light in _house.Lights.Where(l => Shown(HouseLayout.StoryOf(l.Y))))
            {
                var color = new Color(1f, 0.82f, 0.58f);
                var at = light.ToUnity();
                var ceiling = new Vector3(at.x, (HouseLayout.StoryOf(light.Y) + 1) * Story - Slab, at.z);
                Lamp("Ceiling light", at, color, 4.5f, 8.5f, !Fixture("ceiling_light", ceiling, 0, color));
            }
        }

        void BuildStairs()
        {
            foreach (var stairs in _house.Stairs.Where(s => Shown(s.Foot.Y)))
            {
                if (stairs.Spiral)
                {
                    BuildSpiral(stairs);
                    continue;
                }
                var root = Root("Stairs", stairs.Center.ToUnity(), stairs.Turn * 90);
                // What you walk on is a plain ramp from the floor to the next story.
                const float thick = 0.2f;
                float angle = Mathf.Atan2(Story, Rules.Stairs.Length), length = new Vector2(Story, Rules.Stairs.Length).magnitude;
                var ramp = Look.Box("Ramp", root, new Vector3(0, Story / 2 - thick / 2 * Mathf.Cos(angle), thick / 2 * Mathf.Sin(angle)),
                    new Vector3(0.98f, thick, length), TrimColor);
                ramp.transform.localRotation = Quaternion.Euler(-angle * Mathf.Rad2Deg, 0, 0);
                var model = Model("stairs_straight");
                if (!model) continue;
                ramp.GetComponent<Renderer>().enabled = false;
                // The model climbs toward its back.
                AddModel(model, root, Vector3.zero, TrimColor).transform.localRotation = Quaternion.Euler(0, 180, 0);
            }
        }

        /// <summary>
        /// Round a post, a full turn to the story: fifteen treads, each a fifth of a meter up and 24 degrees on, the way the model has them.
        /// The treads are what you walk on, so they're there even without the model. (Issue 24)
        /// </summary>
        void BuildSpiral(Stairs stairs)
        {
            var root = Root("Spiral stairs", stairs.Center.ToUnity(), stairs.Turn * 90);
            const int treads = 15;
            const float rise = 0.2f, thick = 0.2f;
            var model = Model("stairs_spiral");
            for (int i = 0; i < treads; i++)
            {
                float turn = -24 * i, top = rise * (i + 1);
                var tread = Look.Box("Tread", root, Vector3.zero, new Vector3(0.44f, thick, 0.9f), TrimColor);
                var facing = Quaternion.Euler(0, turn, 0);
                tread.transform.SetLocalPositionAndRotation(facing * new Vector3(0, 0, 0.5f) + Vector3.up * (top - thick / 2), facing);
                if (model) tread.GetComponent<Renderer>().enabled = false;
            }
            if (model) AddModel(model, root, Vector3.zero, TrimColor);
        }

        const int WallsAStep = 24;

        /// <summary>A few walls at a time, with a chance to stop for a moment after each few.</summary>
        IEnumerable<int> BuildWalls()
        {
            var enclosed = _house.Enclosed();
            var paper = Wallpapers(enclosed);
            int built = 0;
            foreach (var edge in _house.Edges.Where(e => Shown(e.Y)))
            {
                if (built++ % WallsAStep == WallsAStep - 1) yield return built;
                var piece = EdgeRoot(edge, edge.Kind.ToString());
                if (edge.IsWall) _walls[(edge.X, edge.Z, edge.Y, edge.AlongX)] = piece;
                if (HeightOn(edge.Y) < 1 && Model("wall_cap") is { } cap)
                {
                    // Cut down to see over: a clean top on it, not a sawn-off edge. (docs/plan-unused-models.md)
                    var top = new GameObject("Cap").transform;
                    top.SetParent(transform, false);
                    top.SetLocalPositionAndRotation(piece.localPosition + Vector3.up * Story * HeightOn(edge.Y), piece.localRotation);
                    AddModel(cap, top, Vector3.zero, TrimColor);
                }
                // Outside walls are plain on the inside, and turned so the siding or brick faces out.
                bool front = enclosed.Contains(edge.Front), outside = front != enclosed.Contains(edge.Back);
                var model = !outside || _house.Walls == WallStyle.Plain ? null :
                    Model((_house.Walls == WallStyle.Brick ? "wall_brick" : "wall_siding") + (edge.IsWall ? "" : edge.Kind == EdgeKind.Window ? "_window" : "_doorway"));
                bool shopFront = IsShopFront(edge);
                if (shopFront) model = Model(edge.Kind == EdgeKind.Window ? "wall_storefront" : "wall_storefront_door");
                bool driveThru = outside && _house.IsDriveThru(edge) && Model("wall_drive_thru");
                if (driveThru) (model, shopFront) = (Model("wall_drive_thru"), false);
                if (outside && edge.Kind == EdgeKind.Window) AddWarmWindow(edge, piece, front);
                var face = piece;
                if (model && front)
                {
                    face = new GameObject("Face").transform;
                    face.SetParent(piece, false);
                    face.localRotation = Quaternion.Euler(0, 180, 0);
                }
                if (!model) model = Model(edge.IsWall ? "wall_plain" : edge.Kind == EdgeKind.Window ? "wall_window" : "doorway_plain");
                if (model) AddModel(model, face, Vector3.zero, WallColor, driveThru ? "wall_drive_thru_window" : shopFront ? edge.Kind == EdgeKind.Window ? "wall_storefront_glass" : "wall_storefront_door_" : edge.Kind == EdgeKind.Window ? "glass_window" : "door_plain");
                if (shopFront && Model("store_shutter") is { } shutter)
                {
                    // Rolled down over the glass while the shop's shut. (docs/plan-unused-models.md)
                    const float tall = 2.95f; // as it's modeled, which is taller than there's room for
                    var down = new GameObject("Shutter");
                    down.transform.SetParent(face, false);
                    down.transform.localScale = new Vector3(1, _house.Business.ShutterTop / tall, 1);
                    // It rolls up to the top, the way a steel door does, once there's a way in behind it.
                    var roll = new GameObject("Roll").transform;
                    roll.SetParent(down.transform, false);
                    roll.localPosition = Vector3.up * tall;
                    AddModel(shutter, roll, Vector3.down * tall, new Color(0.6f, 0.62f, 0.65f));
                    foreach (var c in down.GetComponentsInChildren<Collider>()) c.enabled = false;
                    // Nobody walks through it, and whatever's behind it can still be looked at and worked on, which is what that layer's for.
                    Look.Box("Slats", roll, new Vector3(0, -tall / 2, 0.14f), new Vector3(1, tall, 0.08f), Color.gray, 0).GetComponent<Renderer>().enabled = false;
                    down.SetActive(_shownOpen == false);
                    _openSigns.Add((null, down));
                    _shutters[edge.X] = roll;
                    _panels[roll] = 1;
                }
                void Part(string name, float x, float bottom, float top, float width, Color color)
                {
                    if (!Building || !model) // only to bump into once there's a model, and there's nobody to do that in the builder
                    {
                        var box = Look.Box(name, piece, new Vector3(x, (bottom + top) / 2, 0), new Vector3(width, top - bottom, Wall), color);
                        if (model) box.GetComponent<Renderer>().enabled = false;
                    }
                    foreach (var tile in new[] { edge.Front, edge.Back })
                        if (paper.TryGetValue(tile, out var material)) Paper(piece, tile, material, x, bottom, top, width);
                }

                float side = (1 - OpeningWidth) / 2, sideX = (1 - side) / 2;
                if (edge.IsWall)
                {
                    Part("Wall", 0, 0, Story, 1, WallColor);
                    continue;
                }
                float openingTop = edge.Kind == EdgeKind.Window ? WindowTop : DoorTop;
                Part("Left", -sideX, 0, Story, side, WallColor);
                Part("Right", sideX, 0, Story, side, WallColor);
                Part("Above", 0, openingTop, Story, OpeningWidth, WallColor);
                if (edge.Kind == EdgeKind.Window) Part("Sill", 0, 0, Sill, OpeningWidth, WallColor);
            }

            // A post wherever walls turn, meet or end. Straight runs join by themselves.
            var arms = new Dictionary<(int x, int z, int y), HashSet<Vector2Int>>();
            void Arm(int x, int z, int y, Vector2Int direction)
            {
                if (!arms.TryGetValue((x, z, y), out var set)) arms[(x, z, y)] = set = new HashSet<Vector2Int>();
                set.Add(direction);
            }
            foreach (var e in _house.Edges.Where(e => Shown(e.Y)))
            {
                Arm(e.X, e.Z, e.Y, e.AlongX ? Vector2Int.right : Vector2Int.up);
                Arm(e.AlongX ? e.X + 1 : e.X, e.AlongX ? e.Z : e.Z + 1, e.Y, e.AlongX ? Vector2Int.left : Vector2Int.down);
            }
            foreach (var at in arms)
            {
                bool straight = at.Value.Count == 2 && at.Value.Aggregate(Vector2Int.zero, (a, b) => a + b) == Vector2Int.zero;
                if (straight) continue;
                if (built++ % (WallsAStep * 2) == 0) yield return built;
                var post = Root("Post", new Vector3(at.Key.x, at.Key.y * Story, at.Key.z), 0);
                post.localScale = new Vector3(1, HeightOn(at.Key.y), 1);
                if (Building && Model("post_corner") is { } corner)
                {
                    AddModel(corner, post, Vector3.zero, TrimColor);
                    continue;
                }
                var box = Look.Box("Post", post, Vector3.up * Story / 2, new Vector3(Post, Story, Post), TrimColor);
                Dress(box, Model("post_corner"), post, Vector3.zero, TrimColor);
            }
        }

        // Wallpaper

        static List<(Texture2D picture, int from, int to)> _papers;
        static readonly Dictionary<(float, float, float, float), Mesh> Sheets = new Dictionary<(float, float, float, float), Mesh>();

        /// <summary>Every wallpaper there is, with the decades it'd be up in: 60 to 90 for "1960s-90s".</summary>
        static List<(Texture2D picture, int from, int to)> Papers
        {
            get
            {
                if (_papers != null && _papers.All(p => p.picture)) return _papers;
                var eras = new Dictionary<string, (int, int)>();
                foreach (string line in (Resources.Load<TextAsset>("Prototype/wallpaper_eras")?.text ?? "").Split('\n'))
                {
                    var parts = line.Trim().Split(' ');
                    if (parts.Length < 2) continue;
                    var decades = parts[1].Replace("s", "").Split('-');
                    int from = int.Parse(decades[0]) % 100, to = decades.Length > 1 ? int.Parse(decades[1]) % 100 : from;
                    eras[parts[0]] = (from, to);
                }
                return _papers = ModelSet.Current.Art.Where(a => a && eras.ContainsKey(a.name)).Select(a => (a, eras[a.name].Item1, eras[a.name].Item2)).ToList();
            }
        }

        static int Mix(int a, int b, int c)
        {
            unchecked
            {
                int h = a * 73856093 ^ b * 19349663 ^ c * 83492791;
                h ^= h >> 13;
                return (h * 0x5bd1e995) & int.MaxValue;
            }
        }

        /// <summary>
        /// The paper on each room's walls, by the tiles inside it. A house is all from one decade, and each room is papered on its
        /// own: a room's everywhere you can get to without going through a wall, a door or a window. Shops are painted.
        /// </summary>
        Dictionary<Tile, Material> Wallpapers(HashSet<Tile> enclosed)
        {
            var papered = new Dictionary<Tile, Material>();
            if (_house.Business != null || Papers.Count == 0) return papered;
            var shut = Shut(_house);
            var door = _house.Edges.FirstOrDefault(e => e.Kind == EdgeKind.FrontDoor);
            int decade = new[] { 60, 70, 80, 90 }[Mix(door.X, door.Z, 1) % 4];
            var fits = Papers.Where(p => p.from <= decade && decade <= p.to).ToList();
            if (fits.Count == 0) fits = Papers;
            var seen = new HashSet<Tile>();
            foreach (var start in enclosed.OrderBy(t => t.Y).ThenBy(t => t.X).ThenBy(t => t.Z))
            {
                if (seen.Contains(start)) continue;
                var room = RoomOf(enclosed, shut, start);
                seen.UnionWith(room);
                var (picked, _) = _house.Papers.LastOrDefault(p => room.Contains(p.room));
                if (picked == HouseLayout.Bare) continue;
                var picture = PaperNamed(picked) ?? fits[Mix(start.X, start.Z, start.Y + 2) % fits.Count].picture;
                var material = Look.Picture(picture, Look.Material(Color.white));
                foreach (var tile in room) papered[tile] = material;
            }
            return papered;
        }

        /// <summary>Every wallpaper there is to pick, by name, in order.</summary>
        public static IEnumerable<Texture2D> AllPapers => Papers.Select(p => p.picture).OrderBy(p => p.name);

        public static Texture2D PaperNamed(string name) => name == null ? null : Papers.FirstOrDefault(p => p.picture.name == name).picture;

        /// <summary>What a wall or a door between two tiles keeps apart, both ways round.</summary>
        public static HashSet<(Tile, Tile)> Shut(HouseLayout house)
        {
            var shut = new HashSet<(Tile, Tile)>();
            foreach (var e in house.Edges)
            {
                shut.Add((e.Front, e.Back));
                shut.Add((e.Back, e.Front));
            }
            return shut;
        }

        /// <summary>The room a tile's in: everywhere you can get to from it without going through a wall, a door or a window.</summary>
        public static HashSet<Tile> RoomOf(HashSet<Tile> enclosed, HashSet<(Tile, Tile)> shut, Tile start)
        {
            var room = new HashSet<Tile>();
            if (!enclosed.Contains(start)) return room;
            var reach = new Stack<Tile>();
            reach.Push(start);
            room.Add(start);
            while (reach.Count > 0)
            {
                var tile = reach.Pop();
                foreach (var next in new[] { new Tile(tile.X + 1, tile.Z, tile.Y), new Tile(tile.X - 1, tile.Z, tile.Y), new Tile(tile.X, tile.Z + 1, tile.Y), new Tile(tile.X, tile.Z - 1, tile.Y) })
                    if (enclosed.Contains(next) && !room.Contains(next) && !shut.Contains((tile, next)))
                    {
                        room.Add(next);
                        reach.Push(next);
                    }
            }
            return room;
        }

        // Floors

        static List<(Texture2D picture, int from, int to, string[] where)> _floorings;

        /// <summary>The floors in Models/art/floors, with the years they were laid in and the kinds of places they were laid.</summary>
        static List<(Texture2D picture, int from, int to, string[] where)> Floors
        {
            get
            {
                if (_floorings != null && _floorings.All(f => f.picture)) return _floorings;
                var eras = new Dictionary<string, (int, int, string[])>();
                foreach (string line in (Resources.Load<TextAsset>("Prototype/floor_eras")?.text ?? "").Split('\n'))
                {
                    var parts = line.Trim().Split(' ');
                    if (parts.Length < 4) continue;
                    eras[parts[0]] = (int.Parse(parts[1]), int.Parse(parts[2]), parts[3].Split(','));
                }
                return _floorings = ModelSet.Current.Art.Where(a => a && eras.ContainsKey(a.name))
                    .Select(a => (a, eras[a.name].Item1, eras[a.name].Item2, eras[a.name].Item3)).OrderBy(f => f.a.name).ToList();
            }
        }

        /// <summary>Every floor there is to pick besides plain.</summary>
        public static IEnumerable<Texture2D> AllFloorings => Floors.Select(f => f.picture);

        public static Texture2D FlooringNamed(string name) => name == null ? null : Floors.FirstOrDefault(f => f.picture.name == name).picture;

        /// <summary>Where each kind of shop's floors came from, for picking one: the words in the catalog's "where".</summary>
        static readonly Dictionary<string, string[]> ShopFloors = new Dictionary<string, string[]>
        {
            ["grocery"] = new[] { "grocery" }, ["gas"] = new[] { "gas_station" }, ["bank"] = new[] { "bank", "bank_lobby" },
            ["jeweler"] = new[] { "jeweler" }, ["pharmacy"] = new[] { "pharmacy" }, ["video"] = new[] { "video_store" },
            ["arcade"] = new[] { "arcade" }, ["tvrepair"] = new[] { "workshop" }, ["pizza"] = new[] { "pizza_place", "restaurant" },
            ["donut"] = new[] { "diner" }, ["diner"] = new[] { "diner" }, ["florist"] = new[] { "florist" }, ["laundry"] = new[] { "laundromat" },
            ["barber"] = new[] { "barber" }, ["hardware"] = new[] { "hardware", "hardware_store" },
        };

        /// <summary>
        /// The floor for a room nobody picked one for. A house's rooms get home floors from its decade; a shop gets one floor for
        /// the room you walk into, from what that kind of shop had, and bare concrete in the back.
        /// </summary>
        Texture2D FloorFor(HashSet<Tile> room, Tile first, HashSet<Tile> front)
        {
            var all = Floors;
            if (all.Count == 0) return null;
            IEnumerable<(Texture2D picture, int from, int to, string[] where)> fits;
            int seed;
            if (_house.Business != null)
            {
                var job = _house.Business.Id;
                bool shopFloor = room.Overlaps(front);
                var words = shopFloor ? ShopFloors.TryGetValue(job, out var w) ? w : new[] { "shop" } : new[] { "back_room" };
                fits = all.Where(f => f.to >= 1975 && f.where.Any(words.Contains));
                seed = job.Aggregate(7, (h, c) => h * 31 + c) + (shopFloor ? 0 : 1);
            }
            else
            {
                var door = _house.Edges.FirstOrDefault(e => e.Kind == EdgeKind.FrontDoor);
                int year = 1900 + new[] { 60, 70, 80, 90 }[Mix(door.X, door.Z, 1) % 4];
                // What's in the room says what it is: a kitchen gets kitchen floors, a bathroom bathroom ones.
                var has = new HashSet<string>(_house.Furniture.Where(f => room.Contains(Tile.At(f.Position))).Select(f => f.Id));
                string kind = has.Overlaps(new[] { "toilet", "bathtub", "bathroom_sink" }) ? "bathroom"
                    : has.Overlaps(new[] { "fridge", "stove", "counter", "counter_sink" }) ? "kitchen"
                    : has.Contains("washing_machine") ? "laundromat" : "home";
                fits = all.Where(f => f.from <= year + 9 && f.to >= year && f.where.Contains(kind));
                seed = Mix(first.X, first.Z, first.Y + 5);
            }
            var list = fits.ToList();
            if (list.Count == 0) list = all;
            return list[(seed & int.MaxValue) % list.Count].picture;
        }

        /// <summary>
        /// Wood, carpet or whatever was picked for each room, laid over its plain floor as one sheet a room, a meter of picture to a
        /// tile. Not over what has its own look: trapdoors, pits and electric floors.
        /// </summary>
        void LayFloorings()
        {
            if (Floors.Count == 0) return;
            var enclosed = _house.Enclosed();
            var shut = Shut(_house);
            var own = new HashSet<Tile>(_house.Trapdoors.Concat(_house.Pits).Concat(_house.ElectricFloors));
            var floors = new HashSet<Tile>(_house.Floors);
            var entry = _house.Edges.FirstOrDefault(e => e.Kind == EdgeKind.FrontDoor);
            var front = new HashSet<Tile> { entry.Front, entry.Back };
            var seen = new HashSet<Tile>();
            foreach (var start in enclosed.OrderBy(t => t.Y).ThenBy(t => t.X).ThenBy(t => t.Z))
            {
                if (seen.Contains(start) || !Shown(start.Y)) continue;
                var room = RoomOf(enclosed, shut, start);
                seen.UnionWith(room);
                var (name, _) = _house.Floorings.LastOrDefault(f => room.Contains(f.room));
                if (name == HouseLayout.Bare) continue;
                var picture = FlooringNamed(name) ?? FloorFor(room, start, front);
                var tiles = room.Where(t => floors.Contains(t) && !own.Contains(t)).ToList();
                if (!picture || tiles.Count == 0) continue;
                var vertices = new List<Vector3>();
                var uv = new List<Vector2>();
                var triangles = new List<int>();
                foreach (var t in tiles)
                {
                    int first = vertices.Count;
                    float y = t.Center.ToUnity().y + 0.004f; // a hair over the floor, or the two flicker
                    foreach (var (x, z) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
                    {
                        vertices.Add(new Vector3(t.X + x, y, t.Z + z));
                        uv.Add(new Vector2(t.X + x, t.Z + z));
                    }
                    triangles.AddRange(new[] { first, first + 2, first + 1, first + 2, first + 3, first + 1 });
                }
                var mesh = new Mesh { name = "Flooring", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                var sheet = new GameObject("Flooring");
                sheet.transform.SetParent(transform, false);
                sheet.AddComponent<MeshFilter>().sharedMesh = mesh;
                var face = sheet.AddComponent<MeshRenderer>();
                face.sharedMaterial = Look.Picture(picture, Look.Material(Color.white));
                face.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (!TryGetComponent(out Slabs.Owned owner)) owner = gameObject.AddComponent<Slabs.Owned>();
                owner.Meshes.Add(mesh);
            }
        }

        // Paint

        /// <summary>The colors of the palette the models are colored from, in its order: a cell to a color.</summary>
        public static readonly (string name, Color color)[] PaletteColors =
        {
            ("paint", new Color(0.86f, 0.8f, 0.68f)),
            ("trim", new Color(0.95f, 0.93f, 0.86f)),
            ("carpet", new Color(0.62f, 0.52f, 0.42f)),
            ("ceiling", new Color(0.92f, 0.91f, 0.88f)),
            ("slab", new Color(0.55f, 0.54f, 0.52f)),
            ("post", new Color(0.8f, 0.74f, 0.62f)),
            ("door", new Color(0.55f, 0.36f, 0.2f)),
            ("door_dark", new Color(0.42f, 0.27f, 0.15f)),
            ("brass", new Color(0.8f, 0.64f, 0.25f)),
            ("glass", new Color(0.68f, 0.84f, 0.9f)),
            ("roof", new Color(0.34f, 0.33f, 0.33f)),
            ("insulation", new Color(0.93f, 0.6f, 0.64f)),
            ("splinter", new Color(0.82f, 0.66f, 0.44f)),
            ("metal", new Color(0.3f, 0.31f, 0.33f)),
            ("metal_light", new Color(0.6f, 0.62f, 0.64f)),
            ("black", new Color(0.07f, 0.07f, 0.08f)),
            ("plastic_grey", new Color(0.52f, 0.52f, 0.53f)),
            ("plastic_beige", new Color(0.82f, 0.78f, 0.66f)),
            ("red", new Color(0.8f, 0.12f, 0.1f)),
            ("led_green", new Color(0.25f, 0.9f, 0.35f)),
            ("cash", new Color(0.55f, 0.67f, 0.47f)),
            ("gold", new Color(0.86f, 0.68f, 0.22f)),
            ("silver", new Color(0.8f, 0.81f, 0.82f)),
            ("wood_tv", new Color(0.4f, 0.26f, 0.15f)),
            ("oak", new Color(0.72f, 0.54f, 0.33f)),
            ("fabric_teal", new Color(0.28f, 0.5f, 0.5f)),
            ("fabric_mauve", new Color(0.66f, 0.44f, 0.52f)),
            ("mauve_dark", new Color(0.5f, 0.32f, 0.4f)),
            ("blanket", new Color(0.4f, 0.45f, 0.68f)),
            ("lampshade", new Color(0.96f, 0.88f, 0.68f)),
            ("brick", new Color(0.64f, 0.27f, 0.19f)),
            ("velvet", new Color(0.5f, 0.1f, 0.18f)),
            ("skin", new Color(0.85f, 0.65f, 0.52f)),
            ("sweater", new Color(0.17f, 0.19f, 0.25f)),
            ("jeans", new Color(0.24f, 0.3f, 0.42f)),
            ("glove", new Color(0.22f, 0.16f, 0.12f)),
            ("sneaker", new Color(0.86f, 0.86f, 0.83f)),
            ("copper", new Color(0.74f, 0.45f, 0.22f)),
            ("dirt", new Color(0.34f, 0.27f, 0.2f)),
            ("concrete", new Color(0.62f, 0.61f, 0.58f)),
            ("hazard", new Color(0.9f, 0.75f, 0.15f)),
            ("van_paint", new Color(0.8f, 0.76f, 0.64f)),
            ("tire", new Color(0.11f, 0.11f, 0.12f)),
            ("sodium", new Color(1f, 0.74f, 0.38f)),
            ("fence_wood", new Color(0.56f, 0.42f, 0.28f)),
            ("leaf", new Color(0.25f, 0.42f, 0.18f)),
            ("leaf_dark", new Color(0.16f, 0.3f, 0.13f)),
            ("bark", new Color(0.33f, 0.24f, 0.16f)),
            ("bin_green", new Color(0.2f, 0.34f, 0.23f)),
            ("appliance", new Color(0.91f, 0.87f, 0.77f)),
            ("porcelain", new Color(0.96f, 0.96f, 0.94f)),
            ("laminate", new Color(0.8f, 0.74f, 0.6f)),
            ("car_maroon", new Color(0.42f, 0.11f, 0.14f)),
            ("siding_blue", new Color(0.56f, 0.64f, 0.72f)),
            ("siding_yellow", new Color(0.86f, 0.78f, 0.52f)),
            ("siding_green", new Color(0.55f, 0.63f, 0.5f)),
            ("window_lit", new Color(1f, 0.84f, 0.5f)),
            ("terracotta", new Color(0.7f, 0.38f, 0.24f)),
            ("curtain", new Color(0.55f, 0.24f, 0.27f)),
            ("sunburst", new Color(0.78f, 0.36f, 0.1f)),
            ("rug_teal", new Color(0.15f, 0.55f, 0.55f)),
            ("sign_green", new Color(0.08f, 0.4f, 0.22f)),
            ("flamingo", new Color(0.96f, 0.45f, 0.62f)),
            ("storage_orange", new Color(1f, 0.42f, 0.04f)),
        };

        static readonly Dictionary<string, Mesh> Painted = new Dictionary<string, Mesh>();

        /// <summary>
        /// Paints the outside the colors picked for it, by moving the parts of each model that are in one color of the palette over to
        /// another: the siding or brick, the trim, the roof, the front door and the foundation.
        /// </summary>
        void Repaint()
        {
            if (_house.Business != null || _house.Paint.All(p => p < 0)) return;
            foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (!mesh || !mesh.isReadable) continue;
                string name = mesh.name.Replace(" Instance", "");
                var swaps = new SortedDictionary<int, int>();
                void Swap(int from, int part)
                {
                    if (_house.Paint[part] >= 0) swaps[from] = _house.Paint[part];
                }
                const int walls = 0, trim = 1, roof = 2, door = 3, foundation = 4;
                if (name.StartsWith("wall_siding")) Swap(1, walls);
                else if (name.StartsWith("wall_brick")) Swap(30, walls);
                else if (_house.Walls == WallStyle.Plain && (name == "wall_plain" || name == "wall_window" || name == "doorway_plain")) Swap(0, walls);
                if (name.StartsWith("wall_siding") || name.StartsWith("wall_brick")) Swap(39, foundation);
                if (name == "porch_step")
                {
                    Swap(4, foundation);
                    Swap(39, foundation);
                }
                if (name.StartsWith("roof_"))
                {
                    Swap(10, roof);
                    Swap(1, trim);
                    if (name.StartsWith("roof_gable")) Swap(4, walls);
                    else if (name == "roof_ridge") Swap(4, trim);
                }
                if (name == "post_corner") Swap(5, trim);
                if (name == "door_plain" && filter.GetComponentsInParent<Transform>().Any(t => t.name == nameof(EdgeKind.FrontDoor)))
                {
                    Swap(6, door);
                    Swap(7, door);
                }
                if (swaps.Count == 0) continue;
                string key = name + ":" + string.Join(",", swaps.Select(s => s.Key + ">" + s.Value));
                if (!Painted.TryGetValue(key, out var painted) || !painted)
                {
                    painted = Instantiate(mesh);
                    painted.name = key;
                    var uv = painted.uv;
                    for (int i = 0; i < uv.Length; i++)
                    {
                        int column = Mathf.Clamp(Mathf.FloorToInt(uv[i].x * 8), 0, 7), row = Mathf.Clamp(Mathf.FloorToInt((1 - uv[i].y) * 8), 0, 7);
                        if (!swaps.TryGetValue(column + row * 8, out int to)) continue;
                        uv[i] += new Vector2(to % 8 - column, -(to / 8 - row)) / 8;
                    }
                    painted.uv = uv;
                    Painted[key] = painted;
                }
                filter.sharedMesh = painted;
            }
        }

        /// <summary>A sheet of wallpaper on the face of part of a wall toward a tile, a meter of paper to a meter of wall.</summary>
        void Paper(Transform piece, Tile tile, Material material, float x, float bottom, float top, float width)
        {
            var toward = Quaternion.Inverse(piece.localRotation) * (tile.Center.ToUnity() - piece.localPosition);
            bool back = toward.z > 0; // the sheet's turned round to face that way, which flips which side it's on
            var sheet = new GameObject("Wallpaper");
            sheet.transform.SetParent(piece, false);
            sheet.transform.localPosition = new Vector3(0, 0, (back ? 1 : -1) * (Wall / 2 + 0.006f));
            if (back) sheet.transform.localRotation = Quaternion.Euler(0, 180, 0);
            sheet.AddComponent<MeshFilter>().sharedMesh = Sheet(back ? -x : x, bottom, top, width);
            var face = sheet.AddComponent<MeshRenderer>();
            face.sharedMaterial = material;
            face.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Mesh Sheet(float x, float bottom, float top, float width)
        {
            if (Sheets.TryGetValue((x, bottom, top, width), out var found) && found) return found;
            float left = x - width / 2, right = x + width / 2;
            var mesh = new Mesh
            {
                vertices = new[] { new Vector3(left, bottom), new Vector3(right, bottom), new Vector3(left, top), new Vector3(right, top) },
                uv = new[] { new Vector2(left + 0.5f, bottom), new Vector2(right + 0.5f, bottom), new Vector2(left + 0.5f, top), new Vector2(right + 0.5f, top) },
                normals = Enumerable.Repeat(Vector3.back, 4).ToArray(),
                triangles = new[] { 0, 2, 1, 2, 3, 1 },
            };
            mesh.RecalculateBounds();
            return Sheets[(x, bottom, top, width)] = mesh;
        }

        internal static GameObject Model(string name) => name == null ? null : ModelSet.Current.Find(name) ?? Prints.Model(name);

        /// <summary>Hides a box and shows the real model in its place. The box stays as the collision shape.</summary>
        // The card on a shop's glass door says OPEN or CLOSED, and the sticker under it has the hours.
        readonly List<(GameObject open, GameObject closed)> _openSigns = new List<(GameObject, GameObject)>();
        readonly Dictionary<int, Transform> _shutters = new Dictionary<int, Transform>(); // by how far along the front they are
        bool? _shownOpen;

        void DressShopDoor(Transform hinge)
        {
            GameObject open = null, closed = null;
            Transform hours = null;
            foreach (var t in hinge.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("wall_storefront_door_sign") && t.name != "wall_storefront_door_hours") continue;
                t.localRotation = Quaternion.identity; // the file has them lying flat, poking out of the door
                if (t.name.EndsWith("_open")) open = t.gameObject;
                else if (t.name.EndsWith("_closed")) closed = t.gameObject;
                else hours = t;
            }
            if (open && closed)
            {
                _openSigns.Add((open, closed));
                open.SetActive(_shownOpen == true);
                closed.SetActive(_shownOpen != true);
            }
            if (hours && _house.Business is { } shop) WriteHours(hours.parent, shop);
        }

        /// <summary>The same every day, on each of the sticker's seven lines.</summary>
        static void WriteHours(Transform leaf, Business shop)
        {
            static string Clock(int h) => $"{(h + 11) % 12 + 1}{(h % 24 < 12 ? "AM" : "PM")}";
            string hours = shop.Opens == 0 && shop.Closes >= 24 ? "24 HOURS" : $"{Clock(shop.Opens)}-{Clock(shop.Closes)}";
            var board = new GameObject("Hours").transform;
            board.SetParent(leaf, false);
            board.localPosition = new Vector3(-0.48f, 0, 0); // the middle of where they're written, from the hinge
            var lines = new[] { 1.302f, 1.264f, 1.226f, 1.188f, 1.150f, 1.112f, 1.074f };
            StreetSign.Write(board, hours, 0.0095f, 0.2f, 0.022f, new Color(0.1f, 0.1f, 0.1f), lines.Select(l => (Vector3.forward, l + 0.013f)).ToArray()); // the street side of the door model is +Z (Issue 33)
        }

        /// <summary>A shutter's forced up along with whatever it was covering, so nobody ever goes through one that's down.</summary>
        void ForceShutter(EntityInfo info, int state)
        {
            if (_shutters.Count == 0) return;
            var edge = info.Kind == EntityKind.Door ? _ids.Doors[info.Index] : _ids.Windows[info.Index];
            if (IsShopFront(edge) && _shutters.TryGetValue(edge.X, out var roll)) _panels[roll] = Business.IsShutterUp(info.Kind, state) ? PanelUp : 1;
        }

        /// <summary>Turns the card on the door over, when the shop opens or shuts.</summary>
        public void ShowOpen(bool open)
        {
            if (_shownOpen == open) return;
            _shownOpen = open;
            foreach (var (o, c) in _openSigns)
            {
                if (o) o.SetActive(open);
                if (c) c.SetActive(!open);
            }
        }

        static void Dress(GameObject box, GameObject model, Transform parent, Vector3 at, Color color)
        {
            if (!model) return;
            box.GetComponent<Renderer>().enabled = false;
            AddModel(model, parent, at, color);
        }

        static void AddGlass(GameObject window, string name, Transform parent)
        {
            var glass = window ? window.transform.Find(name) : null;
            if (!glass) return;
            var copy = AddModel(glass.gameObject, parent, glass.localPosition, GlassColor);
            // Glass has to be see-through, whatever material the model came in with.
            foreach (var part in copy.GetComponentsInChildren<Renderer>(true))
            {
                part.sharedMaterial = Reflections.Window(null, GlassColor) ?? Look.Material(GlassColor, "Glass");
                part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        internal static GameObject AddModel(GameObject model, Transform parent, Vector3 at, Color color, string without = null)
        {
            var upright = model.transform.parent ? Quaternion.identity : model.transform.localRotation;
            if (upright != Quaternion.identity)
            {
                // Some files stand the model up with a turn of its own. Keep that, and hand back something untilted.
                var holder = new GameObject(model.name).transform;
                holder.SetParent(parent, false);
                parent = holder;
                holder.localPosition = at;
                at = Vector3.zero;
            }
            var copy = Instantiate(model, parent);
            if (model.name == Catalog.KrampusBasket)
            {
                // It's made to go on his back, so it hangs from there. This stands it on the floor, without whoever's legs those are.
                at += new Vector3(0, 0.5f, 0.32f);
                if (copy.transform.Find(Catalog.KrampusBasket + "_legs") is { } legs) DestroyImmediate(legs.gameObject);
            }
            copy.transform.SetLocalPositionAndRotation(at, upright);
            foreach (var part in copy.GetComponentsInChildren<Renderer>(true))
            {
                if (without != null && part.name.StartsWith(without)) part.enabled = false; // some are numbered, like door_plain.001
                // Models are colored from the palette image. Tint any that lost it.
                var material = part.sharedMaterial;
                if (!material || material.name == "palette" && !material.mainTexture) part.sharedMaterial = Look.Material(color);
                else if (material.name.StartsWith("palette_glass")) part.sharedMaterial = (IsVehicle(model.name) ? Reflections.Windshield(material) : Reflections.Window(null, GlassColor)) ?? material;
                else if (IsVehicle(model.name))
                {
                    Reflections.Glaze(part, false);
                    // The van's back doors have their windows in the same piece as the door.
                    var all = part.sharedMaterials;
                    bool glazed = false;
                    for (int i = 1; i < all.Length; i++)
                        if (all[i] && all[i].name.StartsWith("palette_glass") && Reflections.Windshield(all[i]) is { } glass) (all[i], glazed) = (glass, true);
                    if (glazed) part.sharedMaterials = all;
                }
                else if (model.name.StartsWith("neighbor_house") && part.name.EndsWith("_windows")) Reflections.Glaze(part, true);
            }
            Winter.Cap(model, copy);
            return upright == Quaternion.identity ? copy : parent.gameObject;
        }

        internal static bool IsVehicle(string model) => Vehicles.Contains(model) || ParkedCars.Is(model);

        /// <summary>Anything with a windshield. Their glass is darker, and shinier, than a window's. (Reflections)</summary>
        static readonly HashSet<string> Vehicles = new HashSet<string>
        {
            "van", "van_cab", "car_parked", "police_car", "police_wagon", "unmarked_car", "cable_van", "telecom_van",
            "bucket_truck", "garbage_truck", "gas_truck", "oil_truck", "sewer_truck", "water_truck",
        };
        Transform EdgeRoot(Edge edge, string name)
        {
            var root = new GameObject(name).transform;
            root.SetParent(transform, false);
            root.localPosition = edge.Center.ToUnity();
            root.localRotation = Quaternion.Euler(0, edge.AlongX ? 0 : 90, 0);
            root.localScale = new Vector3(1, HeightOn(edge.Y), 1);
            return root;
        }

        /// <summary>Walls can be cut down on the story being built, to see over them.</summary>
        float HeightOn(int story) => story == _story ? _wallHeight : 1;

        /// <summary>
        /// Adds a model with one box around it to bump into or use. Returns null if there's no such model.
        /// </summary>
        internal static GameObject AddProp(string name, Transform parent, int layer)
        {
            var model = Model(name);
            if (!model) return null;
            var copy = AddModel(model, parent, Vector3.zero, FurnitureColor);
            var bounds = new Bounds();
            bool any = false;
            foreach (var part in copy.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = part.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var sign = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner >> 1 & 2) - 1);
                    var at = copy.transform.InverseTransformPoint(part.transform.TransformPoint(mesh.center + Vector3.Scale(mesh.extents, sign)));
                    if (any) bounds.Encapsulate(at);
                    else bounds = new Bounds(at, Vector3.zero);
                    any = true;
                }
            }
            copy.layer = layer;
            if (layer == 0) return copy; // only to look at: a falling piano with a box on it shoves people out from under itself
            var box = copy.AddComponent<BoxCollider>();
            box.center = bounds.center;
            // Tiny things get a bit extra, so they can be pointed at.
            box.size = layer == Layers.Touchable ? Vector3.Max(bounds.size, Vector3.one * 0.12f) : bounds.size;
            return copy;
        }

        Transform Root(string name, Vector3 at, float yaw)
        {
            var root = new GameObject(name).transform;
            root.SetParent(_parent, false);
            root.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            return root;
        }

        readonly Dictionary<FurnitureDef, Transform> _coverings = new Dictionary<FurnitureDef, Transform>(); // blinds and curtains

        /// <summary>Shows blinds or curtains the way they are now, once they've been pulled.</summary>
        public void Pulled(FurnitureDef covering)
        {
            if (!_coverings.TryGetValue(covering, out var root)) return;
            foreach (Transform part in root) Destroy(part.gameObject);
            Hang(covering.Id, root);
        }

        /// <summary>Until there are models, blinds are made of slats.</summary>
        static void Hang(string id, Transform root)
        {
            if (Model(id))
            {
                AddModel(Model(id), root, Vector3.zero, FurnitureColor);
                return;
            }
            bool shut = Catalog.Find(id).IsShut;
            const int slats = 27;
            const float top = 0.72f, wide = 0.98f;
            var (white, cord) = (new Color(0.86f, 0.84f, 0.77f), new Color(0.7f, 0.67f, 0.58f));
            Look.Box("Rail", root, new Vector3(0, top, 0.03f), new Vector3(1, 0.06f, 0.06f), white, collides: false);
            for (int i = 0; i < slats; i++)
            {
                // Pulled up, they all sit in a stack under the rail.
                float y = top - 0.05f - i * (shut ? 0.0525f : 0.007f);
                var slat = Look.Box("Slat", root, new Vector3(0, y, 0.03f), new Vector3(wide, 0.004f, 0.056f), white, collides: false);
                if (shut) slat.transform.localRotation = Quaternion.Euler(68, 0, 0);
            }
            Look.Box("Cord", root, new Vector3(0.43f, shut ? 0.25f : 0.05f, 0.07f), new Vector3(0.008f, shut ? 0.85f : 1.25f, 0.008f), cord, collides: false);
        }

        // Stand-ins, until there are models

        static void BuildBoard(Transform root, Vector3 size)
        {
            Look.Box("Frame", root, Vector3.forward * size.z / 2, size, new Color(0.3f, 0.18f, 0.1f), Layers.Touchable);
            Look.Box("Cork", root, Vector3.forward * size.z, new Vector3(size.x - 0.06f, size.y - 0.06f, 0.006f), new Color(0.62f, 0.44f, 0.27f), collides: false);
            for (int i = 0; i < 4; i++)
            {
                var at = new Vector3(-0.28f + i * 0.19f, i % 2 == 0 ? 0.07f : -0.06f, size.z + 0.005f);
                Look.Box("Card", root, at, new Vector3(0.13f, 0.17f, 0.002f), new Color(0.93f, 0.91f, 0.82f), collides: false);
                Look.Box("Pin", root, at + new Vector3(0, 0.075f, 0.004f), Vector3.one * 0.012f, new Color(0.8f, 0.13f, 0.1f), collides: false);
            }
        }

        static void BuildShelf(Transform root, Vector3 size)
        {
            var wood = new Color(0.34f, 0.22f, 0.13f);
            const float thick = 0.02f;
            Look.Box("Back", root, new Vector3(0, size.y / 2, (thick - size.z) / 2), new Vector3(size.x, size.y, thick), wood);
            foreach (int side in new[] { -1, 1 }) Look.Box("Side", root, new Vector3(side * (size.x - thick) / 2, size.y / 2, 0), new Vector3(thick, size.y, size.z), wood);
            for (int shelf = 0; shelf < 5; shelf++)
            {
                float y = thick / 2 + shelf * (size.y - thick) / 4;
                Look.Box("Shelf", root, new Vector3(0, y, 0), new Vector3(size.x, thick, size.z), wood);
                for (int i = 0; i < 18 - shelf * 4 && shelf < 4; i++)
                {
                    float x = -size.x / 2 + 0.045f + i * 0.03f;
                    Look.Box("Tape", root, new Vector3(x, y + 0.105f, 0.02f), new Vector3(0.026f, 0.19f, 0.11f), new Color(0.09f, 0.09f, 0.1f), collides: false);
                    Look.Box("Label", root, new Vector3(x, y + 0.11f, 0.076f), new Vector3(0.018f, 0.13f, 0.002f), new Color(0.93f, 0.91f, 0.82f), collides: false);
                }
            }
        }

        static Material _yours;

        /// <summary>Makes something that was stolen from you glow, so you can spot it from the street.</summary>
        static void MakeGlow(Transform thing)
        {
            if (!_yours) _yours = new Material(Resources.Load<Shader>("Prototype/Yours"));
            foreach (var part in thing.GetComponentsInChildren<MeshRenderer>())
            {
                if (!part.enabled || !part.TryGetComponent<MeshFilter>(out var mesh) || !mesh.sharedMesh) continue;
                var over = new GameObject("Yours") { layer = part.gameObject.layer };
                over.transform.SetParent(part.transform, false);
                over.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                var glow = over.AddComponent<MeshRenderer>();
                glow.sharedMaterials = Enumerable.Repeat(_yours, mesh.sharedMesh.subMeshCount).ToArray();
                glow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        void BuildFurniture()
        {
            foreach (var coal in _house.Coal.Where(c => Shown(HouseLayout.StoryOf(c.Y))))
                if (Model("coal_pile")) AddModel(Model("coal_pile"), Root("Coal", coal.ToUnity(), coal.X * 97 % 360), Vector3.zero, Color.black);
            if (_house.Card is { } card && Shown(HouseLayout.StoryOf(card.at.Y)) && Model("krampus_card")) AddModel(Model("krampus_card"), Root("Card", card.at.ToUnity(), card.yaw), Vector3.zero, Color.white);
            foreach (var f in _house.Furniture.Where(f => Shown(HouseLayout.StoryOf(f.Position.Y))))
            {
                var root = Root(f.Name, f.Position.ToUnity(), f.Yaw);
                var kind = Catalog.Find(f.Id);
                if (kind.OnWindow)
                {
                    _coverings[f] = root;
                    Hang(f.Id, root);
                    continue;
                }
                _pieces[f] = root;
                if (f.Id == Catalog.Board)
                {
                    if (!AddProp(f.Model, root, Layers.Touchable)) BuildBoard(root, f.Box.ToUnity());
                    root.gameObject.AddComponent<Usable>().Entity = Usable.Board;
                    continue;
                }
                if (f.Id == Catalog.TapeShelf)
                {
                    if (!AddProp(f.Model, root, Layers.Solid)) BuildShelf(root, f.Box.ToUnity());
                    root.gameObject.AddComponent<Usable>().Entity = Usable.Shelf;
                    continue;
                }
                if (f.Id == Catalog.Mirror)
                {
                    MirrorGlass.Hang(root, f.Box.ToUnity());
                    continue;
                }
                if (f.Id == Catalog.Frame)
                {
                    PictureFrame.Build(root, f);
                    continue;
                }
                if (kind.Flat || kind.OnWall)
                {
                    if (Model(f.Model)) AddModel(Model(f.Model), root, Vector3.zero, FurnitureColor);
                    else Look.Box(f.Name, root, kind.Flat ? Vector3.up * f.Box.Y / 2 : Vector3.forward * f.Box.Z / 2, f.Box.ToUnity(), FurnitureColor, collides: false);
                    continue;
                }
                var prop = AddProp(f.Model, root, Layers.Solid);
                if (prop && kind.Group == Catalog.Christmas && Appliance.Of(f.Id) == null) Festive.Light(prop, true); // a tree has a switch
                if (prop && kind.Group == Catalog.Flags)
                {
                    // Only the pole's in the way, and not the air under the flag.
                    var pole = prop.GetComponent<BoxCollider>();
                    (pole.center, pole.size) = (Vector3.up * f.Box.Y / 2, f.Box.ToUnity());
                }
                if (prop && kind.Group == Pets.Group) HousePet.MoveIn(this, root, f);
                if (prop && kind.Group == Catalog.ShopFittings)
                {
                    // Some of these were made to be put down by their backs.
                    var solid = prop.GetComponent<BoxCollider>();
                    var middle = solid.center;
                    // A light on a pole over a counter shouldn't keep anybody from reaching what's on it.
                    if (kind.Box.Y < solid.size.y - 0.1f) (solid.center, solid.size) = (new Vector3(middle.x, kind.Box.Y / 2, middle.z), new Vector3(solid.size.x, kind.Box.Y, solid.size.z));
                    prop.transform.localPosition -= new Vector3(middle.x, 0, middle.z);
                }
                if (!prop) Look.Box(f.Name, root, Vector3.up * f.Box.Y / 2, f.Box.ToUnity(), FurnitureColor);
                var door = prop ? prop.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "vault_door") : null;
                if (!door) continue;
                // Bake Axis Conversion turns the model back to front. Turn it round again if so.
                if (root.InverseTransformPoint(door.position).z < 0) prop.transform.localRotation = Quaternion.Euler(0, 180, 0);
                _vaultDoor = door;
                _vaultShut = _hinges[door] = door.localRotation;
                _heavy.Add(door);
                _vaultOpen = Quaternion.AngleAxis(105, door.parent.InverseTransformDirection(Vector3.up)) * _vaultShut;
                var box = prop.GetComponent<BoxCollider>();
                box.center = new Vector3(0, 0.65f, 0.04f);
                box.size = new Vector3(0.9f, 1.3f, 0.88f);
                FillVault(root);
            }
        }

        /// <summary>The panel by the front door, with the live alarm log on its screen.</summary>
        void BuildAlarmPanel()
        {
            if (!_house.HasAlarmPanel || !Shown(HouseLayout.StoryOf(_house.AlarmPanel.Y))) return;
            var panel = Root("Alarm panel", _house.AlarmPanel.ToUnity(), _house.AlarmPanelYaw);
            panel.gameObject.AddComponent<Usable>().Entity = Usable.Panel;
            var prop = AddProp("alarm_panel", panel, Layers.Touchable);
            var screen = prop ? prop.transform.Find("alarm_panel_screen") : null;
            if (!screen) return;
            var canvas = new GameObject("Log").AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var area = (RectTransform)canvas.transform;
            area.SetParent(screen, false);
            area.sizeDelta = new Vector2(280, 280);
            area.localScale = Vector3.one * 0.0005f;
            area.SetLocalPositionAndRotation(new Vector3(0, 0, 0.005f), Quaternion.Euler(0, 180, 0));
            _logText = canvas.gameObject.AddComponent<Text>();
            _logText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            _logText.fontSize = 24;
            _logText.color = new Color(0.45f, 1f, 0.55f);
            _logText.alignment = TextAnchor.UpperLeft;
            _logText.verticalOverflow = VerticalWrapMode.Truncate;
            _logText.raycastTarget = false;
        }

        /// <summary>Shows the newest alarms as of a moment in the break-in, latest at the top.</summary>
        public void ShowLog(IReadOnlyList<LogLine> log, float time)
        {
            if (!_logText) return;
            string text = _ids.Disarmed ? "HOME" : "ARMED";
            for (int i = log.Count - 1, shown = 0; i >= 0 && shown < 4 && !_ids.Disarmed; i--)
            {
                if (log[i].Time > time) continue;
                text = shown++ == 0 ? "" : text + "\n";
                text += _ids.ClockAt(log[i].Time).Replace(" AM", "").Replace(" PM", "") + " " + log[i].Text;
            }
            if (_logText.text != text) _logText.text = text;
        }

        Item BuildItem(int id, BreakIn breakIn)
        {
            var info = breakIn.Entities[id];
            var item = new Item { Info = info };
            if (info.Kind == EntityKind.Wall)
            {
                var wall = breakIn.Walls[info.Index];
                if (_walls.TryGetValue((wall.X, wall.Z, wall.Y, wall.AlongX), out var piece)) item.Body = piece;
                return item;
            }
            if (Building && StoryOf(info, breakIn) is var story && story >= 0 && !Shown(story))
            {
                // In a tower that's most of it, and it's all made again at every change.
                item.Hidden = true;
                item.Body = new GameObject(info.Kind + " " + info.Index).transform;
                item.Body.SetParent(_inside, false);
                item.Body.gameObject.SetActive(false);
                item.Colliders = new Collider[0];
                return item;
            }
            if (info.Kind == EntityKind.Appliance && BuildAppliance(item, breakIn.Appliances[info.Index], id)) return item;
            var root = new GameObject(info.Kind + " " + info.Index);
            bool loose = info.Kind == EntityKind.Loot || info.Kind == EntityKind.Plate || info.Kind == EntityKind.ElectricFloor || info.Kind == EntityKind.Tripwire || info.Kind == EntityKind.Snare || info.Kind == EntityKind.Gear;
            root.transform.SetParent(loose ? _inside : transform, false);
            item.Body = root.transform;
            if (info.Kind == EntityKind.Other || info.Kind == EntityKind.Appliance || info.Kind == EntityKind.Dog || info.Kind == EntityKind.Treat) return item; // not until there's somebody to show
            if (info.Kind == EntityKind.Robber && info.Index > 0) return item; // another burglar, once one comes in (Issue 34)
            if (info.Kind != EntityKind.Robber) root.AddComponent<Usable>().Entity = id;

            switch (info.Kind)
            {
                case EntityKind.Robber:
                    Robber = root.AddComponent<RobberBody>();
                    Robber.Build(_burglarSkin);
                    (Robber.IsYou, Robber.InHouse) = (true, true);
                    break;

                case EntityKind.Loot:
                    var loot = _house.Loot[info.Index];
                    if (AddProp(loot.Model, root.transform, Layers.Touchable) is GameObject thing)
                    {
                        if (loot.OnWall) HangArt(thing, loot.Id, info.Index);
                        if ((loot.Model.Contains("tv") || loot.Id == "arcade_cabinet") && thing.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name.EndsWith("_screen")) is Renderer glass && glass)
                        {
                            item.Tv = TvScreen.Add(glass, root.transform, info.Index);
                            item.Tv.IsGame = loot.Id == "arcade_cabinet";
                        }
                        if (loot.IsSafe && thing.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name.EndsWith("safe_door")) is Transform safeDoor && safeDoor)
                        {
                            item.Hinge = safeDoor;
                            item.Shut = _hinges[safeDoor] = safeDoor.localRotation;
                            _heavy.Add(safeDoor);
                            item.Open = Quaternion.AngleAxis(105, safeDoor.parent.InverseTransformDirection(root.transform.up)) * item.Shut;
                        }
                        if (loot.Yours) MakeGlow(root.transform);
                        break;
                    }
                    var stand = Look.Box(loot.Name, root.transform, Vector3.up * loot.Box.Y / 2, loot.Box.ToUnity(), LootColor, Layers.Touchable);
                    if (loot.InVault) stand.GetComponent<Renderer>().enabled = false;
                    if (loot.Yours) MakeGlow(root.transform);
                    break;

                case EntityKind.Door:
                    var doorEdge = breakIn.Doors[info.Index];
                    Place(root.transform, doorEdge);
                    if (doorEdge.Kind == EdgeKind.SlamDoor)
                    {
                        BuildSteelDoor(item);
                        break;
                    }
                    if (_onStreet && doorEdge.Kind == EdgeKind.FrontDoor && _house.FrontOpen)
                    {
                        _threshold = Look.Box("Threshold", root.transform, Vector3.up * DoorTop / 2, new Vector3(OpeningWidth, DoorTop, 0.1f), Color.white, Layers.Glass);
                        _threshold.GetComponent<Renderer>().enabled = false;
                    }
                    root.transform.localRotation *= Quaternion.Euler(0, 180, 0); // opens against the near wall, not across the hall
                    // Hinged on the +X side, like the model.
                    var hinge = new GameObject("Hinge").transform;
                    hinge.SetParent(root.transform, false);
                    hinge.localPosition = new Vector3(OpeningWidth / 2, 0, 0);
                    var doorColor = new Color(0.45f, 0.2f, 0.14f);
                    var leaf = Look.Box("Leaf", hinge, new Vector3(-OpeningWidth / 2, DoorTop / 2, 0), new Vector3(OpeningWidth, DoorTop, 0.05f), doorColor);
                    var doorway = Model("doorway_plain");
                    var doorModel = doorway ? doorway.transform.Find("door_plain") : null;
                    if (IsShopFront(doorEdge) && Model("wall_storefront_door").transform.Find("wall_storefront_door_leaf") is { } glassDoor)
                    {
                        Dress(leaf, glassDoor.gameObject, hinge, Vector3.right * 0.1f, doorColor);
                        DressShopDoor(hinge);
                    }
                    else if (doorModel) Dress(leaf, doorModel.gameObject, hinge, Vector3.zero, doorColor);
                    if (doorEdge.Kind == EdgeKind.LockedDoor)
                        foreach (int z in new[] { -1, 1 })
                        {
                            if (Model("deadbolt"))
                            {
                                var bolt = new GameObject("Deadbolt").transform;
                                bolt.SetParent(hinge, false);
                                bolt.SetLocalPositionAndRotation(new Vector3(-OpeningWidth + 0.08f, 1.22f, z * 0.025f), Quaternion.Euler(0, z > 0 ? 0 : 180, 0));
                                AddModel(Model("deadbolt"), bolt, Vector3.zero, Color.yellow);
                                continue;
                            }
                            Look.Box("Deadbolt", hinge, new Vector3(-OpeningWidth + 0.08f, 1.22f, z * 0.035f), new Vector3(0.09f, 0.13f, 0.03f), new Color(0.85f, 0.65f, 0.2f), collides: false);
                            Look.Box("Keyhole", hinge, new Vector3(-OpeningWidth + 0.08f, 1.22f, z * 0.052f), new Vector3(0.018f, 0.05f, 0.004f), Color.black, collides: false);
                        }
                    item.Hinge = hinge;
                    _hinges[hinge] = Quaternion.identity;
                    break;

                case EntityKind.Window:
                    Place(root.transform, breakIn.Windows[info.Index]);
                    float mid = (Sill + WindowTop) / 2, tall = WindowTop - Sill;
                    item.Whole = new GameObject("Glass");
                    item.Whole.transform.SetParent(root.transform, false);
                    var pane = Look.Box("Pane", item.Whole.transform, new Vector3(0, mid, 0), new Vector3(OpeningWidth, tall, 0.03f),
                        GlassColor, Layers.Glass, "Glass");
                    bool shopWindow = IsShopFront(breakIn.Windows[info.Index]);
                    if (breakIn.House.IsDriveThru(breakIn.Windows[info.Index]) && Model("wall_drive_thru")) AddGlass(Model("wall_drive_thru"), "wall_drive_thru_window", item.Whole.transform); // the slider (docs/plan-unused-models.md)
                    else if (shopWindow) AddGlass(Model("wall_storefront"), "wall_storefront_glass", item.Whole.transform);
                    else AddGlass(Model("wall_window"), "glass_window", item.Whole.transform);
                    if (breakIn.House.Business == null) Winter.Frost(item.Whole.transform, mid, OpeningWidth, tall);
                    if (Model("wall_window")) pane.GetComponent<Renderer>().enabled = false;
                    else Look.Box("Bar", item.Whole.transform, new Vector3(0, mid, 0), new Vector3(0.04f, tall, 0.05f), TrimColor, 0, collides: false);
                    item.Broken = new GameObject("Smashed");
                    item.Broken.transform.SetParent(root.transform, false);
                    var shard = new Color(0.7f, 0.85f, 0.95f, 0.4f);
                    if (shopWindow)
                    {
                        // What's left along the bottom is what has to be climbed over.
                        Look.Box("Pane", item.Broken.transform, new Vector3(0, 0.68f, 0), new Vector3(0.9f, 0.36f, 0.02f), GlassColor, Layers.Glass, "Glass", collides: false);
                        for (int i = 0; i < 8; i++)
                            Look.Box("Shard", item.Broken.transform, new Vector3(i * 0.12f - 0.42f, 0.87f + i % 3 * 0.03f, 0), new Vector3(0.08f, 0.06f + i % 3 * 0.06f, 0.02f), shard, Layers.Glass, "Glass", collides: false);
                    }
                    else AddGlass(Model("wall_window_broken"), "glass_window_broken", item.Broken.transform);
                    for (int i = 0; i < 6 && !shopWindow && !Model("wall_window_broken"); i++)
                        Look.Box("Shard", item.Broken.transform, new Vector3(i * 0.12f - 0.3f, Sill + 0.03f, 0),
                            new Vector3(0.08f, 0.06f + i % 3 * 0.05f, 0.02f), shard, Layers.Glass, "Glass", collides: false);
                    // Lets the empty frame be looked at and used, without being in the way.
                    var opening = item.Broken.AddComponent<BoxCollider>();
                    opening.isTrigger = true;
                    opening.center = new Vector3(0, mid, 0);
                    opening.size = new Vector3(OpeningWidth, tall, 0.1f);
                    item.Broken.layer = Layers.Touchable;
                    break;

                case EntityKind.Plate:
                    root.transform.localPosition = _house.Plates[info.Index].Center.ToUnity();
                    if (Model("plate_pressure")) AddModel(Model("plate_pressure"), root.transform, Vector3.zero, TrimColor);
                    else item.Glowing = new[]
                    {
                        Look.Box("Plate", root.transform, Vector3.up * 0.01f, new Vector3(0.7f, 0.02f, 0.7f),
                            new Color(0.3f, 0.27f, 0.24f), 0, collides: false).GetComponent<Renderer>(),
                    };
                    break;

                case EntityKind.ElectricFloor:
                    root.transform.localPosition = _house.ElectricFloors[info.Index].Center.ToUnity();
                    _electricOff = Look.Material(new Color(0.34f, 0.36f, 0.38f));
                    _electricOn = Look.Material(new Color(0.35f, 0.75f, 1f), "Glow");
                    if (Model("floor_electric"))
                    {
                        item.Glowing = AddModel(Model("floor_electric"), root.transform, Vector3.zero, FloorColor)
                            .GetComponentsInChildren<Renderer>().Where(part => part.name == "floor_electric_strips").ToArray();
                        _electricOff = item.Glowing[0].sharedMaterial;
                    }
                    else item.Glowing = Enumerable.Range(0, 5).Select(i => Look.Box("Strip", root.transform,
                        new Vector3(0, 0.008f, i * 0.18f - 0.36f), new Vector3(0.96f, 0.016f, 0.06f),
                        new Color(0.34f, 0.36f, 0.38f), 0, collides: false).GetComponent<Renderer>()).ToArray();
                    break;

                case EntityKind.Tripwire:
                    BuildTripwire(item, _house.Tripwires[info.Index]);
                    break;

                case EntityKind.Snare:
                    root.transform.localPosition = _house.Snares[info.Index].Center.ToUnity();
                    SnareView.Add(root.transform, Building);
                    break;

                case EntityKind.Trapdoor:
                    BuildTrapdoor(item, _house.Trapdoors[info.Index]);
                    break;

                case EntityKind.Pit:
                    root.transform.localPosition = _house.Pits[info.Index].Center.ToUnity();
                    break;

                case EntityKind.Gear:
                    BuildGear(item, _house.Gears[info.Index]);
                    break;

                case EntityKind.PhoneLine:
                    root.transform.SetLocalPositionAndRotation(breakIn.States[id].Position.ToUnity(), Quaternion.Euler(0, breakIn.States[id].Yaw, 0));
                    (item.Whole, item.Broken) = (PhoneBox(root.transform, false), PhoneBox(root.transform, true));
                    break;

                case EntityKind.AlarmWire:
                    root.transform.SetLocalPositionAndRotation(breakIn.States[id].Position.ToUnity(), Quaternion.Euler(0, breakIn.States[id].Yaw, 0));
                    (item.Whole, item.Broken) = (AlarmBox(root.transform, _house.IsMonitored, false), AlarmBox(root.transform, _house.IsMonitored, true));
                    break;

                case EntityKind.Hanging:
                    BuildHanging(item, _house.Hangings[info.Index]);
                    break;

                case EntityKind.Camera:
                    var camera = _house.Cameras[info.Index];
                    root.transform.SetLocalPositionAndRotation(camera.Mount.ToUnity(), Quaternion.Euler(0, camera.MountYaw, 0));
                    item.Whole = CameraBody(camera, camera.Model, "camera_indoor_head", root.transform);
                    item.Broken = CameraBody(camera, camera.Model + "_broken", "camera_indoor_head_broken", root.transform);
                    break;
            }

            if (info.Kind == EntityKind.Loot) item.Colliders = root.GetComponentsInChildren<Collider>().Where(c => c.enabled).ToArray();
            return item;
        }

        /// <summary>The thing itself is already there, so this only adds what it does. False if it's on a story that isn't being shown.</summary>
        bool BuildAppliance(Item item, Placed thing, int id)
        {
            if (thing is LootDef loot)
            {
                var same = _items[_ids.Id(EntityKind.Loot, _house.Loot.IndexOf(loot))];
                (item.Body, item.Tv, same.Appliance) = (same.Body, same.Tv, id);
            }
            else if (!_pieces.TryGetValue((FurnitureDef)thing, out item.Body)) return false;
            else item.Body.gameObject.AddComponent<Usable>().Entity = id;
            item.Works = ApplianceView.Add(item.Body, thing);
            return true;
        }

        // How far over each cutout's gone, from 0 to 1. (Issue 38)
        readonly Dictionary<Item, (Quaternion upright, float over)> _cutouts = new Dictionary<Item, (Quaternion, float)>();

        /// <summary>Knocked over, a cutout goes flat on its back and stays there.</summary>
        void ShowCutout(Item item, bool down)
        {
            if (!_cutouts.TryGetValue(item, out var was)) was = (item.Body.localRotation, down ? 1 : 0); // already down when it's first seen
            float over = Mathf.MoveTowards(was.over, down ? 1 : 0, Time.deltaTime * 2.5f);
            _cutouts[item] = (was.upright, over);
            item.Body.localRotation = was.upright * Quaternion.Euler(-86 * over * over, 0, 0); // it speeds up as it goes
        }

        /// <summary>The fake safe's boxing glove shoots out through the door. (Issue 38)</summary>
        public void Punch(int safe, bool mousetrap)
        {
            var body = _items[_ids.Id(EntityKind.Loot, safe)].Body;
            if (body.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "fake_safe_glove") is { } glove) glove.gameObject.AddComponent<GlovePunch>();
            // What was on the shelf behind the glove comes flying out with it. (Issue 38, docs/plan-unused-models.md)
            if (Model(mousetrap ? "mousetrap" : "glitter_bomb") is { } model)
            {
                var it = Instantiate(model, body.position + body.forward * 0.35f + Vector3.up * 0.45f, body.rotation);
                it.AddComponent<Popped>().Fly = body.forward * 1.6f + Vector3.up * 1.8f;
            }
            if (!mousetrap) Burst.Glitter(transform, body.position + body.forward * 0.4f + Vector3.up * 0.45f, body.forward, body.position.y);
        }

        sealed class Popped : MonoBehaviour
        {
            public Vector3 Fly;
            float _t, _floor = float.NaN;

            void Update()
            {
                _t += Time.deltaTime;
                if (float.IsNaN(_floor)) _floor = transform.position.y - 0.42f; // the floor the safe stands on
                if (transform.position.y > _floor || Fly.y > 0)
                {
                    Fly += Physics.gravity * Time.deltaTime;
                    transform.position += Fly * Time.deltaTime;
                    transform.Rotate(Vector3.right, 540 * Time.deltaTime);
                    if (transform.position.y < _floor && Fly.y < 0) Fly = Vector3.zero;
                }
                if (_t > 6) Destroy(gameObject);
            }
        }

        sealed class GlovePunch : MonoBehaviour
        {
            Vector3 _home;
            float _t;

            void Start() => _home = transform.localPosition;

            void Update()
            {
                _t += Time.deltaTime;
                // Out 0.45 m in a tenth of a second, a moment there, then back slowly on its spring.
                float out_ = _t < 0.1f ? _t / 0.1f : _t < 0.6f ? 1 : Mathf.Max(0, 1 - (_t - 0.6f) / 0.8f);
                transform.localPosition = _home + Vector3.forward * 0.45f * out_;
                if (_t > 1.4f) Destroy(this);
            }
        }

        void ShowAppliance(Item item)
        {
            var placed = _ids.Appliances[item.Info.Index];
            if (Appliance.IsCutout(placed.Id))
            {
                ShowCutout(item, (_now[_ids.Id(EntityKind.Appliance, item.Info.Index)].State & Appliance.On) != 0);
                return;
            }
            if (!item.Works) return;
            var thing = _ids.Appliances[item.Info.Index];
            var kind = Appliance.Of(thing.Id);
            int state = _now[_ids.Id(EntityKind.Appliance, item.Info.Index)].State;
            bool standing = true, hookedUp = true;
            if (thing is LootDef loot)
            {
                var now = _now[_ids.Id(EntityKind.Loot, _house.Loot.IndexOf(loot))];
                standing = now.State == LootState.Loose;
                hookedUp = standing && now.Position == loot.Position;
            }
            bool on = (state & Appliance.On) != 0 && hookedUp && !(kind.Electric && _powerOut) && !(kind.IsLamp && _lightsOut);
            bool open = standing && (Building ? _house.StoredIn(thing).Any() : (state & Appliance.Open) != 0);
            if (kind.IsRadio) item.Works.Channel = Appliance.ChannelOf(state);
            item.Works.Show(on && !Building, open);
            if (item.Tv)
            {
                item.Tv.Channel = Appliance.ChannelOf(state);
                if (item.Tv.On != on) item.Tv.On = on;
            }
            if (kind.Hides != null) ShowBox(thing);
        }

        /// <summary>Puts a picture on a painting's canvas. The same house always gets the same ones.</summary>
        internal static void HangArt(GameObject painting, string id, int index)
        {
            var art = ModelSet.Current.Art.Where(a => a && a.name.StartsWith(id == "painting_large" ? "art_large" : id == "family_photo" ? id : "art_small")).ToList();
            var canvas = painting.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name.EndsWith("_canvas"));
            if (art.Count > 0 && canvas) canvas.sharedMaterial = Look.Picture(art[index % art.Count], canvas.sharedMaterial);
        }

        static GameObject CameraBody(CameraDef camera, string model, string headName, Transform root)
        {
            var body = new GameObject(model);
            body.transform.SetParent(root, false);
            if (AddProp(model, body.transform, Layers.Touchable) is GameObject prop)
            {
                var head = prop.transform.Find(headName);
                if (head) head.rotation = root.rotation * Quaternion.Euler(0, -camera.MountYaw, 0) * Quaternion.LookRotation((camera.LookAt - camera.Position).ToUnity());
                // Roomy enough to hit wherever the head is turned.
                var box = prop.GetComponent<BoxCollider>();
                box.center = new Vector3(0, 0, 0.2f);
                box.size = new Vector3(0.36f, 0.36f, 0.4f);
            }
            else if (!model.EndsWith("_broken"))
                Look.Box("Housing", body.transform, Vector3.forward * 0.15f, new Vector3(0.12f, 0.12f, 0.3f), FurnitureColor, Layers.Touchable);
            return body;
        }

        void Place(Transform t, Edge edge)
        {
            t.localPosition = edge.Center.ToUnity();
            t.localRotation = Quaternion.Euler(0, edge.AlongX ? 0 : 90, 0);
            t.localScale = new Vector3(1, HeightOn(edge.Y), 1);
        }

        /// <summary>Frames of steel either side, and a panel that drops. It's squashed up at the top while it's open.</summary>
        void BuildSteelDoor(Item item)
        {
            bool framed = Model("slam_door_frame");
            if (framed) AddModel(Model("slam_door_frame"), item.Body, Vector3.zero, SteelColor);
            foreach (int x in new[] { -1, 1 })
                if (!framed) Look.Box("Rail", item.Body, new Vector3(x * (OpeningWidth / 2 - 0.02f), DoorTop / 2, 0), new Vector3(0.05f, DoorTop, Wall + 0.04f), SteelColor, Layers.Touchable, collides: false);
            if (!framed) Look.Box("Housing", item.Body, new Vector3(0, DoorTop + 0.07f, 0), new Vector3(OpeningWidth + 0.16f, 0.16f, Wall + 0.1f), SteelColor * 0.8f, collides: false);
            item.Panel = new GameObject("Panel").transform;
            item.Panel.SetParent(item.Body, false);
            item.Panel.localPosition = Vector3.up * DoorTop;
            var steel = Look.Box("Steel", item.Panel, new Vector3(0, -DoorTop / 2, 0), new Vector3(OpeningWidth, DoorTop, 0.06f), SteelColor);
            var panel = Model("slam_door_panel");
            if (panel) Dress(steel, panel, item.Panel, Vector3.zero, SteelColor);
            for (int i = 1; i < 6 && !panel; i++) Look.Box("Rib", item.Panel, new Vector3(0, -DoorTop * i / 6, 0), new Vector3(OpeningWidth, 0.03f, 0.08f), SteelColor * 0.7f, collides: false);
            _panels[item.Panel] = PanelUp;
            item.Panel.localScale = new Vector3(1, PanelUp, 1);
        }

        const float PanelUp = 0.03f;

        void BuildTripwire(Item item, Tripwire wire)
        {
            item.Body.localPosition = wire.Tile.Center.ToUnity();
            item.Body.localRotation = Quaternion.Euler(0, wire.AlongX ? 0 : 90, 0);
            var peg = new Color(0.25f, 0.22f, 0.2f);
            foreach (int x in new[] { -1, 1 })
                if (Model("tripwire_peg")) AddModel(Model("tripwire_peg"), item.Body, new Vector3(x * 0.38f, 0, 0), peg);
                else Look.Box("Peg", item.Body, new Vector3(x * 0.38f, 0.07f, 0), new Vector3(0.025f, 0.14f, 0.025f), peg, collides: false);
            item.Whole = Look.Box("Wire", item.Body, new Vector3(0, 0.12f, 0), new Vector3(0.76f, Building ? 0.03f : 0.005f, Building ? 0.03f : 0.005f), Building ? Color.red : new Color(0.55f, 0.55f, 0.55f), collides: false);
            item.Broken = new GameObject("Snapped");
            item.Broken.transform.SetParent(item.Body, false);
            foreach (int x in new[] { -1, 1 })
                Look.Box("End", item.Broken.transform, new Vector3(x * 0.25f, 0.006f, x * 0.06f), new Vector3(0.3f, 0.005f, 0.005f), new Color(0.55f, 0.55f, 0.55f), collides: false).transform.localRotation = Quaternion.Euler(0, 24, 0);
        }

        /// <summary>Two flaps that drop, with a seam that shows if you're looking for it.</summary>
        void BuildTrapdoor(Item item, Tile tile)
        {
            item.Body.localPosition = tile.Center.ToUnity();
            var color = Building ? new Color(0.62f, 0.3f, 0.2f) : FloorColor * ((tile.X + tile.Z) % 2 == 0 ? 0.94f : 1.04f);
            item.Leaves = new[] { -1, 1 }.Select(x =>
            {
                var leaf = new GameObject("Leaf").transform;
                leaf.SetParent(item.Body, false);
                leaf.localPosition = new Vector3(x * 0.5f, 0, 0);
                if (!Building && Model("trapdoor_flap"))
                {
                    var turned = new GameObject("Turned").transform;
                    turned.SetParent(leaf, false);
                    turned.localRotation = Quaternion.Euler(0, x > 0 ? 0 : 180, 0);
                    AddModel(Model("trapdoor_flap"), turned, Vector3.zero, color);
                }
                else Look.Box("Flap", leaf, new Vector3(x * -0.249f, -0.03f, 0), new Vector3(0.49f, 0.06f, 0.988f), color, collides: false);
                _hinges[leaf] = Quaternion.identity;
                _drops.Add(leaf);
                return leaf;
            }).ToArray();
            if (!Building && Model("floor_plain"))
            {
                // Shut, it's the same floor as everywhere else, with a hairline down the middle.
                item.Whole = new GameObject("Shut");
                item.Whole.transform.SetParent(item.Body, false);
                AddModel(Model("floor_plain"), item.Whole.transform, Vector3.zero, FloorColor);
                Look.Box("Seam", item.Whole.transform, Vector3.up * 0.001f, new Vector3(0.006f, 0.002f, 1), Color.black, collides: false);
            }
            item.Colliders = new[] { item.Body.gameObject.AddComponent<BoxCollider>() };
            ((BoxCollider)item.Colliders[0]).center = Vector3.down * Slab / 2;
            ((BoxCollider)item.Colliders[0]).size = new Vector3(1, Slab, 1);
            item.Body.gameObject.layer = Layers.Solid;
        }

        /// <summary>The phone company's box, with the cable coming out of the bottom of it. Cut, its cover hangs open and there are bare wires. (0.8.11)</summary>
        static GameObject PhoneBox(Transform parent, bool cut)
        {
            var box = new GameObject(cut ? "Cut" : "Whole");
            box.transform.SetParent(parent, false);
            box.transform.localPosition = Vector3.back * 0.06f; // against the wall
            if (AddProp(cut ? "phone_box_cut" : "phone_box", box.transform, Layers.Touchable)) return box;
            var gray = new Color(0.55f, 0.56f, 0.54f);
            var black = new Color(0.07f, 0.07f, 0.08f);
            Look.Box("Box", box.transform, new Vector3(0, 0, 0.05f), new Vector3(0.2f, 0.3f, 0.1f), gray, Layers.Touchable);
            Look.Box("Cable", box.transform, new Vector3(0, cut ? -0.19f : -0.4f, 0.03f), new Vector3(0.025f, cut ? 0.08f : 0.5f, 0.025f), black, collides: false);
            if (!cut)
            {
                Look.Box("Lid", box.transform, new Vector3(0, 0.01f, 0.103f), new Vector3(0.17f, 0.24f, 0.01f), gray * 1.15f, collides: false);
                return box;
            }
            Look.Box("Stub", box.transform, new Vector3(0, -0.5f, 0.03f), new Vector3(0.025f, 0.3f, 0.025f), black, collides: false);
            Look.Box("Inside", box.transform, new Vector3(0, 0.01f, 0.101f), new Vector3(0.17f, 0.24f, 0.004f), black, collides: false);
            Look.Box("Lid", box.transform, new Vector3(-0.15f, -0.03f, 0.14f), new Vector3(0.01f, 0.24f, 0.17f), gray * 1.15f, collides: false).transform.localRotation = Quaternion.Euler(0, 25, 12);
            var wires = new[] { new Color(0.8f, 0.12f, 0.1f), new Color(0.1f, 0.55f, 0.2f), new Color(0.9f, 0.75f, 0.1f), new Color(0.15f, 0.3f, 0.8f) };
            for (int i = 0; i < wires.Length; i++)
                Look.Box("Wire", box.transform, new Vector3(i * 0.03f - 0.045f, -0.08f, 0.13f), new Vector3(0.008f, 0.09f, 0.008f), wires[i], collides: false).transform.localRotation = Quaternion.Euler(-40, 0, i * 16 - 24);
            return box;
        }

        /// <summary>
        /// The alarm company's box, white where the phone company's is gray, with its pipe going up instead of down. One that's monitored
        /// says so in red, with a lamp on top, and the lamp goes out when it's cut. (0.8.11)
        /// </summary>
        static GameObject AlarmBox(Transform parent, bool monitored, bool cut)
        {
            var box = new GameObject(cut ? "Cut" : "Whole");
            box.transform.SetParent(parent, false);
            box.transform.localPosition = Vector3.back * 0.06f; // against the wall
            if (AddProp((monitored ? "alarm_box_monitored" : "alarm_box") + (cut ? "_cut" : ""), box.transform, Layers.Touchable) is { } made && made)
            {
                var lamp = made.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name == "alarm_box_monitored_lamp");
                if (lamp) lamp.sharedMaterial = Look.Material(new Color(0.75f, 0.05f, 0.03f), "Glow");
                return box;
            }
            var white = new Color(0.86f, 0.85f, 0.8f);
            var black = new Color(0.07f, 0.07f, 0.08f);
            var red = new Color(0.75f, 0.08f, 0.06f);
            Look.Box("Box", box.transform, new Vector3(0, 0, 0.05f), new Vector3(0.26f, 0.22f, 0.1f), white, Layers.Touchable);
            Look.Box("Pipe", box.transform, new Vector3(0, cut ? 0.36f : 0.31f, 0.03f), new Vector3(0.03f, cut ? 0.3f : 0.4f, 0.03f), white * 0.7f, collides: false);
            if (monitored)
            {
                Look.Box("Lamp", box.transform, new Vector3(0.09f, 0.125f, 0.06f), new Vector3(0.035f, 0.03f, 0.035f), cut ? red * 0.25f : new Color(1, 0.15f, 0.1f), collides: false);
                if (!cut) Look.Box("Sticker", box.transform, new Vector3(0, 0.02f, 0.109f), new Vector3(0.2f, 0.07f, 0.002f), red, collides: false);
            }
            if (!cut)
            {
                Look.Box("Lid", box.transform, new Vector3(0, 0, 0.103f), new Vector3(0.23f, 0.18f, 0.01f), white * 1.08f, collides: false);
                return box;
            }
            Look.Box("Inside", box.transform, new Vector3(0, 0, 0.101f), new Vector3(0.23f, 0.18f, 0.004f), black, collides: false);
            Look.Box("Lid", box.transform, new Vector3(0.18f, -0.03f, 0.14f), new Vector3(0.01f, 0.18f, 0.2f), white, collides: false).transform.localRotation = Quaternion.Euler(0, -25, -12);
            var wires = new[] { red, black * 3, new Color(0.9f, 0.75f, 0.1f) };
            for (int i = 0; i < wires.Length; i++)
                Look.Box("Wire", box.transform, new Vector3(i * 0.04f - 0.04f, 0.05f, 0.13f), new Vector3(0.008f, 0.08f, 0.008f), wires[i], collides: false).transform.localRotation = Quaternion.Euler(40, 0, i * 20 - 20);
            return box;
        }

        void BuildGear(Item item, Gear gear)
        {
            item.Body.SetLocalPositionAndRotation(gear.Mount.ToUnity(), Quaternion.Euler(0, gear.Yaw, 0));
            if (gear.Kind == GearKind.Smoke)
            {
                // On the floor in front of the wall, with its nozzle to the room. (Issue 25)
                if (!AddProp("smoke_machine", item.Body, Layers.Touchable))
                    Look.Box("Smoke machine", item.Body, new Vector3(0, 0.12f, 0.05f), new Vector3(0.36f, 0.24f, 0.5f), new Color(0.12f, 0.12f, 0.13f), Layers.Touchable);
                item.Glowing = new[] { Look.Box("Lamp", item.Body, new Vector3(0.12f, 0.2f, 0.26f), new Vector3(0.03f, 0.03f, 0.02f), Color.black, collides: false).GetComponent<Renderer>() };
                return;
            }
            if (gear.IsLight)
            {
                string light = gear.Kind switch { GearKind.Floodlight => "floodlight", GearKind.Strobe => "strobe_light", GearKind.Beacon => "beacon_light", _ => "searchlight" };
                var made = AddProp(light, item.Body, Layers.Touchable);
                if (!made) Look.Box(light, item.Body, Vector3.forward * 0.06f, new Vector3(0.24f, 0.2f, 0.12f), SteelColor, Layers.Touchable);
                if (gear.Kind == GearKind.Beacon) // it's made to stand on something
                {
                    if (made) made.transform.localPosition += Vector3.forward * 0.12f;
                    Look.Box("Shelf", item.Body, new Vector3(0, -0.01f, 0.11f), new Vector3(0.2f, 0.02f, 0.22f), SteelColor, collides: false);
                }
                GearLight.Add(item.Body, gear.Kind, made);
                return;
            }
            bool big = gear.LooksLikeBreaker;
            var size = big ? new Vector3(0.4f, 0.55f, 0.12f) : new Vector3(0.24f, 0.3f, 0.07f);
            string name = big ? "gear_breaker" : "gear_" + gear.Kind.ToString().ToLowerInvariant();
            if (!AddProp(name, item.Body, Layers.Touchable))
            {
                Look.Box(name, item.Body, Vector3.forward * size.z / 2, size, gear.ByHand ? SteelColor : new Color(0.3f, 0.34f, 0.3f), Layers.Touchable);
                string word = gear.Kind == GearKind.Blackout ? "Lights" : big ? "Power" : gear.Kind == GearKind.Sensor ? "Motion" : gear.Kind.ToString();
                StreetSign.Write(item.Body, word, size.z + 0.002f, size.x * 0.86f, big ? 0.06f : 0.05f, Color.white, (Vector3.forward, size.y * 0.36f));
            }
            if (Building && gear.Kind == GearKind.Decoy)
            {
                // Only you get to know which one's fake.
                var orange = new Color(1f, 0.5f, 0.05f);
                Look.Box("Decoy", item.Body, new Vector3(0, size.y / 2 + 0.03f, size.z / 2), new Vector3(size.x + 0.04f, 0.06f, size.z + 0.04f), orange, collides: false);
                StreetSign.Write(item.Body, "Decoy", size.z + 0.002f, size.x * 0.86f, 0.06f, orange, (Vector3.forward, -size.y / 2 - 0.06f));
            }
            if (gear.Kind == GearKind.Timer)
                for (int i = 0; i < gear.Seconds; i++) // a mark for each second, in rows of ten
                    Look.Box("Second", item.Body, new Vector3(0.09f - i % 10 * 0.02f, 0.04f - i / 10 * 0.035f, size.z + 0.002f), new Vector3(0.01f, 0.024f, 0.004f), Color.white, collides: false);
            if (gear.ByHand)
            {
                item.Hinge = new GameObject("Lever").transform;
                item.Hinge.SetParent(item.Body, false);
                item.Hinge.localPosition = new Vector3(0, -0.03f, size.z);
                Look.Box("Lever", item.Hinge, new Vector3(0, 0, 0.04f), new Vector3(0.035f, 0.035f, 0.1f), new Color(0.75f, 0.12f, 0.1f), collides: false);
                _hinges[item.Hinge] = Quaternion.identity;
            }
            item.Glowing = new[] { Look.Box("Lamp", item.Body, new Vector3(0, -size.y * 0.36f, size.z), new Vector3(0.035f, 0.035f, 0.02f), Color.black, collides: false).GetComponent<Renderer>() };
        }

        /// <summary>Everything hangs from a point on the ceiling. The item itself is on the floor, on the story it belongs to.</summary>
        void BuildHanging(Item item, Hanging h)
        {
            item.Body.SetLocalPositionAndRotation(h.Tile.Center.ToUnity(), Quaternion.Euler(0, h.Yaw, 0));
            item.Hinge = new GameObject("Hanging").transform;
            item.Hinge.SetParent(item.Body, false);
            item.Hinge.localPosition = Vector3.up * Hanging.Ceiling;
            item.Whole = item.Hinge.gameObject;
            var rope = new Color(0.72f, 0.6f, 0.4f);
            if (h.Kind == HangingKind.Cans)
            {
                // Tied up out of the way at one end until they're let go.
                foreach (int x in new[] { -1, 1 })
                {
                    Look.Box("Rope", item.Hinge, new Vector3(x * 0.17f, -Hanging.Rope / 2, 0), new Vector3(0.015f, Hanging.Rope, 0.015f), rope, collides: false);
                    var can = new GameObject("Can").transform;
                    can.SetParent(item.Hinge, false);
                    can.localPosition = new Vector3(x * 0.17f, -Hanging.Rope, 0);
                    if (AddProp("paint_can", can, 0)) continue;
                    Look.Box("Can", can, Vector3.zero, new Vector3(0.2f, 0.24f, 0.2f), new Color(0.75f, 0.76f, 0.78f), collides: false);
                    Look.Box("Label", can, Vector3.zero, new Vector3(0.205f, 0.12f, 0.205f), x < 0 ? new Color(0.8f, 0.2f, 0.15f) : new Color(0.15f, 0.4f, 0.75f), collides: false);
                    Look.Box("Drips", can, new Vector3(0.03f, 0.09f, 0), new Vector3(0.12f, 0.07f, 0.208f), x < 0 ? new Color(0.8f, 0.2f, 0.15f) : new Color(0.15f, 0.4f, 0.75f), collides: false);
                }
                return;
            }
            var size = Hanging.Piano.ToUnity();
            Color wood = new Color(0.16f, 0.08f, 0.05f), ivory = new Color(0.93f, 0.9f, 0.82f);
            var solid = item.Body.gameObject.AddComponent<BoxCollider>(); // only so nobody can jump into it
            (solid.center, solid.size) = (new Vector3(0, Hanging.Ceiling - size.y / 2, 0), size);
            item.Body.gameObject.layer = Layers.Solid;
            item.Colliders = new Collider[] { solid };
            foreach (int x in new[] { -1, 1 })
                Look.Box("Rope", item.Hinge, new Vector3(x * 0.5f, -size.y / 2 + 0.02f, 0), new Vector3(0.04f, size.y + 0.03f, size.z + 0.03f), rope, collides: false);
            var piano = new GameObject("Piano").transform;
            piano.SetParent(item.Hinge, false);
            piano.localPosition = Vector3.down * size.y; // its feet
            if (!AddProp("piano", piano, 0))
            {
                Look.Box("Back", piano, new Vector3(0, 0.47f, -0.12f), new Vector3(size.x, size.y - 0.06f, 0.3f), wood, collides: false);
                Look.Box("Shelf", piano, new Vector3(0, 0.5f, 0.15f), new Vector3(size.x, 0.12f, 0.28f), wood * 1.3f, collides: false);
                Look.Box("Keys", piano, new Vector3(0, 0.565f, 0.2f), new Vector3(size.x - 0.12f, 0.02f, 0.15f), ivory, collides: false);
                for (int i = 0; i < 18; i++)
                    if (i % 7 != 2 && i % 7 != 6) Look.Box("Black key", piano, new Vector3(-0.6f + i * 0.07f, 0.58f, 0.165f), new Vector3(0.03f, 0.02f, 0.08f), Color.black, collides: false);
                foreach (int x in new[] { -1, 1 }) Look.Box("Leg", piano, new Vector3(x * (size.x / 2 - 0.05f), 0.22f, 0.22f), new Vector3(0.08f, 0.44f, 0.08f), wood, collides: false);
            }
            var wreck = new GameObject("Wreck").transform;
            wreck.SetParent(item.Body, false);
            item.Broken = wreck.gameObject;
            if (!AddProp("piano_wreck", wreck, 0))
                for (int i = 0; i < 26; i++)
                {
                    // The same mess every time.
                    float a = Mathf.Repeat(i * 0.618f, 1), b = Mathf.Repeat(i * 0.383f + 0.2f, 1);
                    bool key = i % 3 == 0;
                    Look.Box(key ? "Key" : "Splinter", wreck, new Vector3((a - 0.5f) * 1.5f, 0.05f + (1 - Mathf.Abs(a - 0.5f) * 2) * b * 0.28f, (b - 0.5f) * 0.9f), key ? new Vector3(0.03f, 0.02f, 0.16f) : new Vector3(0.2f + b * 0.5f, 0.035f, 0.1f + a * 0.16f), key ? ivory : wood * (1 + b * 0.6f), collides: false)
                        .transform.localRotation = Quaternion.Euler(a * 50 - 25, i * 67, b * 60 - 30);
                }
            var pile = Look.Box("Pile", wreck, Vector3.up * Hanging.Wreck.Y * 0.4f, new Vector3(Hanging.Wreck.X, Hanging.Wreck.Y * 0.8f, Hanging.Wreck.Z), wood);
            pile.GetComponent<Renderer>().enabled = false;
            wreck.gameObject.SetActive(false);
        }

        /// <summary>Wherever it would be by now.</summary>
        void PoseHanging(Item item)
        {
            var h = _house.Hangings[item.Info.Index];
            int state = _now[_ids.Id(EntityKind.Hanging, item.Info.Index)].State;
            float time = Mathf.Max(0, item.Since);
            if (h.Kind == HangingKind.Cans)
            {
                float over = state == 0 ? Hanging.SwingAt(0) : state == 2 && item.Since < 0 ? 0 : Hanging.SwingAt(time);
                item.Hinge.localRotation = Quaternion.Euler(-over * Mathf.Rad2Deg, 0, 0);
                return;
            }
            bool down = state == 2;
            float fall = Mathf.Max(0, time - Hanging.CreakTime), drop = Hanging.DropAt(time);
            item.Hinge.SetLocalPositionAndRotation(Vector3.up * (Hanging.Ceiling - drop), Quaternion.Euler(0, 0, state == 1 ? Mathf.Sin(time * 45) * 1.2f + fall * 9 : 0));
            if (item.Whole.activeSelf == down) item.Whole.SetActive(!down);
            if (item.Broken.activeSelf != down) item.Broken.SetActive(down);
            if (item.Colliders[0].enabled != (state == 0)) item.Colliders[0].enabled = state == 0;
        }

        /// <summary>How much of somebody there's room for, under a piano. (See BreakIn.LeftOf.)</summary>
        float LeftOf(EntityState who) => _ids.LeftOf(who, _now, i => _items[_ids.Id(EntityKind.Hanging, i)]?.Since ?? 0);

        void ShowHanging(Item item, EntityState state)
        {
            if (state.State == 0) item.Since = -1;
            else if (state.State == 1) item.Since = Mathf.Max(item.Since, state.Pitch);
            PoseHanging(item);
        }

        // Gas and smoke are something you stand in. Fog.cs draws them both. (Issue 25)
        Fog _fog;
        readonly List<Tile> _gasTiles = new List<Tile>(), _smokeTiles = new List<Tile>();
        readonly Dictionary<Item, AudioSource> _pumping = new Dictionary<Item, AudioSource>();

        void ShowGas()
        {
            bool any = false;
            _gasTiles.Clear();
            _smokeTiles.Clear();
            foreach (var item in _items)
            {
                if (item.Info.Kind != EntityKind.Gear || !_house.Gears[item.Info.Index].Fills) continue;
                var state = _now[_ids.Id(EntityKind.Gear, item.Info.Index)];
                item.Since = state.State != 1 ? -1 : Mathf.Max(item.Since + Time.deltaTime, state.Pitch);
                bool smoke = _house.Gears[item.Info.Index].Kind == GearKind.Smoke;
                if (smoke) Pump(item, state.State == 1);
                if (item.Since < 0) continue;
                any = true;
                (smoke ? _smokeTiles : _gasTiles).AddRange(_ids.GasFrom(item.Info.Index, item.Since, _now));
            }
            if (!any && !_fog) return;
            if (!_fog) _fog = Fog.Make(_inside, _house);
            if (!_fog) return;
            _fog.Show(_gasTiles, _smokeTiles, Time.deltaTime);
            if (_fog.Any) Stir();
        }

        // Anyone moving through it leaves a wake, and a swing shoves it aside.
        readonly Dictionary<int, Vector3> _wakes = new Dictionary<int, Vector3>();
        readonly HashSet<int> _swinging = new HashSet<int>();

        void Stir()
        {
            for (int id = 0; id < _now.Length; id++)
            {
                var kind = _ids.Entities[id].Kind;
                if (kind is EntityKind.Robber or EntityKind.Other) Wake(id, _now[id], 0.9f, 0.55f, true);
                else if (kind == EntityKind.Dog) Wake(id, _now[id], 0.4f, 0.4f, false);
            }
            for (int c = 0; c < _ids.Cops.Length; c++) Wake(1000 + c, _ids.Cops[c], 0.9f, 0.55f, true);
        }

        void Wake(int key, EntityState state, float height, float radius, bool swings)
        {
            if ((state.State & (int)RobberFlags.Absent) != 0)
            {
                _wakes.Remove(key);
                _swinging.Remove(key);
                return;
            }
            var feet = state.Position.ToUnity();
            var at = _inside.TransformPoint(feet + Vector3.up * height);
            if (!_wakes.TryGetValue(key, out var from)) _wakes[key] = at;
            else if ((at - from).sqrMagnitude > 0.36f)
            {
                Fog.Push(from, at, radius, 0.9f, 2.5f);
                _wakes[key] = at;
            }
            bool swinging = swings && (state.State & (int)RobberFlags.Swinging) != 0;
            if (!swinging)
            {
                _swinging.Remove(key);
                return;
            }
            if (!_swinging.Add(key)) return;
            // Across in front of them, at about chest height.
            var ahead = Quaternion.Euler(0, state.Yaw, 0) * Vector3.forward;
            var side = Vector3.Cross(Vector3.up, ahead) * 0.6f;
            var middle = feet + Vector3.up * 1.2f + ahead * 0.75f;
            Fog.Push(_inside.TransformPoint(middle - side), _inside.TransformPoint(middle + side), 0.6f, 1.6f, 1.8f);
        }

        /// <summary>The smoke machine's motor, for as long as it runs.</summary>
        void Pump(Item item, bool running)
        {
            _pumping.TryGetValue(item, out var loop);
            if (running && !loop)
            {
                _pumping[item] = loop = Sounds.Loop("smoke_machine_loop", item.Body, Vector3.up * 0.15f);
                loop.Play();
            }
            else if (!running && loop)
            {
                loop.Stop();
                Destroy(loop.gameObject);
                _pumping.Remove(item);
            }
        }


        static readonly Color LampOn = new Color(0.3f, 1f, 0.35f), LampOff = new Color(0.16f, 0.05f, 0.04f);

        bool _sawPower, _powered = true, _blackout;

        /// <summary>Whether there's power, for all of the gear at once, and only when some of it has changed.</summary>
        void SeePower()
        {
            if (_sawPower) return;
            _sawPower = _items[^1] != null; // or the rest of the lights are still to come
            bool power = true, dark = false;
            for (int i = 0; i < _house.Gears.Count; i++)
            {
                bool on = _now[_ids.Id(EntityKind.Gear, i)].State == 1;
                power &= !on || _house.Gears[i].Kind != GearKind.Breaker;
                dark |= on && _house.Gears[i].Kind == GearKind.Blackout;
            }
            (_powered, _blackout) = (power, dark);
            for (int i = 0; i < _house.Gears.Count; i++) // all of them, since a blackout takes these out too
                if (_house.Gears[i].IsLight && _items[_ids.Id(EntityKind.Gear, i)]?.Body is Transform body && body && body.TryGetComponent(out GearLight light))
                    light.Show(!Building && !dark && power && _now[_ids.Id(EntityKind.Gear, i)].State == 1);
            if (_lightsOut == (dark || !power) && _powerOut == !power) return;
            (_lightsOut, _powerOut) = (dark || !power, !power);
            foreach (var each in _items)
                if (each?.Info.Kind == EntityKind.Appliance) ShowAppliance(each);
            if (!_onStreet) foreach (var lamp in _roomLamps) lamp.enabled = !_lightsOut && !Building;
        }

        void ShowGear(Item item, int state)
        {
            var gear = _house.Gears[item.Info.Index];
            bool breaker = gear.LooksLikeBreaker;
            if (gear.Kind == GearKind.Sensor) item.Body.localRotation = Quaternion.Euler(0, gear.Yaw, state == FloorState.Cut ? 24 : 0); // after a brick, it's hanging by one screw
            if (item.Hinge) _hinges[item.Hinge] = Quaternion.Euler(state == 1 == breaker ? 35 : -35, 0, 0);
            SeePower();
            bool lit = _powered && state == 1 != breaker;
            if (item.Glowing != null) item.Glowing[0].sharedMaterial = lit ? Look.Material(LampOn, "Glow") : Look.Material(LampOff);
        }

        /// <summary>A plank over a hole, with its ends on whatever floor there is.</summary>
        void ShowPlank(Item item, Tile tile, bool there)
        {
            if (there && !item.Extra)
            {
                item.Extra = new GameObject("Plank");
                item.Extra.transform.SetParent(item.Body, false);
                bool Hole(int x, int z) => _house.Pits.Contains(new Tile(tile.X + x, tile.Z + z, tile.Y)) || _house.Trapdoors.Contains(new Tile(tile.X + x, tile.Z + z, tile.Y));
                item.Extra.transform.localRotation = Quaternion.Euler(0, Hole(0, 1) || Hole(0, -1) ? 90 : 0, 0);
                if (Model("plank_laid")) AddModel(Model("plank_laid"), item.Extra.transform, Vector3.zero, Color.gray);
                else for (int i = -1; i <= 1; i++)
                    Look.Box("Board", item.Extra.transform, new Vector3(i * 0.2f, 0.02f, 0), new Vector3(0.18f, 0.04f, 1.24f), new Color(0.68f, 0.5f, 0.3f) * (1 + i * 0.06f), collides: false);
                // All of the tile holds you up, so nobody dies by a finger's width.
                var box = Look.Box("Solid", item.Extra.transform, Vector3.down * 0.02f, new Vector3(1, 0.06f, 1), Color.white);
                box.GetComponent<Renderer>().enabled = false;
            }
            if (item.Extra && item.Extra.activeSelf != there) item.Extra.SetActive(there);
        }

        /// <summary>Thin cables along the floor, so a careful burglar can work out what does what.</summary>
        void BuildWires()
        {
            foreach (var wire in _house.Wires)
            {
                // Along Z first, then along X.
                var from = wire.From.Point.ToUnity();
                var to = wire.To.Point.ToUnity();
                var turn = new Vector3(from.x, from.y, to.z);
                float z = Mathf.Sign(from.z - to.z), x = Mathf.Sign(to.x - from.x);
                var corner = Model("wire_corner");
                if (!corner || from.x == to.x || from.z == to.z)
                {
                    Cable(from, turn);
                    Cable(turn, to);
                    continue;
                }
                Cable(from, turn + Vector3.forward * z / 2);
                // The model joins -X to +Z.
                AddModel(corner, Root("Wire", turn, z > 0 ? x < 0 ? 0 : 90 : x > 0 ? 180 : 270), Vector3.zero, TrimColor);
                Cable(turn + Vector3.right * x / 2, to);
            }
        }

        /// <summary>A straight run, in one-tile lengths with whatever's left at the end.</summary>
        void Cable(Vector3 from, Vector3 to)
        {
            float left = Vector3.Distance(from, to);
            var way = (to - from).normalized;
            for (; left > 0.01f; left -= 1, from += way)
            {
                float length = Mathf.Min(1, left);
                var piece = Root("Wire", from + way * length / 2, way.x != 0 ? 90 : 0);
                piece.localScale = new Vector3(1, 1, length);
                var model = Model("wire_straight");
                if (model) AddModel(model, piece, Vector3.zero, TrimColor);
                else Look.Box("Cable", piece, Vector3.up * 0.005f, new Vector3(0.03f, 0.01f, 1), new Color(0.15f, 0.13f, 0.12f), 0, collides: false);
            }
        }

        DogBody _dog;
        EntityState? _petted; // where the dog is, while somebody's petting it
        GameObject _steak;
        string _steakIs; // which treat _steak is

        /// <summary>It's a recording, and whoever's playing it makes the noise.</summary>
        public bool DogIsMuted;

        /// <summary>You can see it, or hear where it is.</summary>
        public bool DogIsOut => _dog && _dog.gameObject.activeInHierarchy;

        /// <summary>The top of its head, or null if it can't be seen.</summary>
        public Vector3? DogsHead => DogIsOut ? _dog.Head : (Vector3?)null;

        /// <summary>The dog that lives here, this long after the last time.</summary>
        public void ShowDog(EntityState state, float time, bool happy = false, bool petted = false, bool barks = false)
        {
            _petted = petted ? state : (EntityState?)null;
            bool here = (state.State & (int)RobberFlags.Absent) == 0 && _house.Dog != null;
            if (here && !_dog)
            {
                _dog = DogBody.Make(_house.Dog.Coat, transform);
                _dog.Muted = DogIsMuted;
            }
            if (!_dog) return;
            if (_dog.gameObject.activeSelf != here) _dog.gameObject.SetActive(here);
            if (!here) return;
            (_dog.Happy, _dog.Barks) = (happy, barks);
            _dog.Show(state.Position.ToUnity(), state.Yaw, (DogMode)(state.State & 15), time);
        }

        /// <summary>
        /// Who's on the floor, and who's over them. Nobody's told when somebody's being helped up, but standing still over a crewmate and
        /// facing them is what it looks like.
        /// </summary>
        void MindTheFloor(int id, EntityState state, RobberBody body)
        {
            const int down = (int)RobberFlags.Down, out_ = (int)(RobberFlags.Absent | RobberFlags.Dead);
            bool Over(EntityState up, EntityState floored) => (up.State & (down | out_)) == 0 && (floored.State & down) != 0 && (floored.State & out_) == 0 &&
                (floored.Position - up.Position).ToUnity() is var to && to.magnitude < BreakIn.HelpReach && Vector3.Angle(Quaternion.Euler(0, up.Yaw, 0) * Vector3.forward, new Vector3(to.x, 0, to.z)) < 50;
            bool isDown = (state.State & down) != 0, helped = false;
            body.Helping = false;
            body.Petting = !isDown && (state.State & out_) == 0 && _petted is { } dog && (dog.Position - state.Position).ToUnity() is var toDog && toDog.magnitude < 2.2f &&
                Vector3.Angle(Quaternion.Euler(0, state.Yaw, 0) * Vector3.forward, new Vector3(toDog.x, 0, toDog.z)) < 40;
            if (isDown) _floored.Add(id);
            else _floored.Remove(id);
            if (_floored.Count == 0) return;
            for (int i = 0; i < _items.Length; i++)
            {
                if (i == id || _items[i] == null || _items[i].Info.Kind != EntityKind.Robber) continue;
                helped |= isDown && Over(_now[i], state);
                body.Helping |= !isDown && Over(state, _now[i]);
            }
            if (isDown) body.Helped = helped; // and it's still so once they're getting up
        }

        readonly HashSet<int> _floored = new HashSet<int>();

        /// <summary>The body of one of the other burglars in here, or null.</summary>
        public RobberBody RivalBody(int id) => _items[id]?.Body is { } body && body ? body.GetComponent<RobberBody>() : null;

        /// <summary>Another burglar in here, by about where they are in the world, or null.</summary>
        public RobberBody RivalAt(Vector3 feet)
        {
            RobberBody found = null;
            float nearest = 2.5f;
            foreach (var item in _items)
            {
                if (item == null || item.Info.Kind != EntityKind.Robber || item.Info.Index == 0 || !item.Body) continue;
                var body = item.Body.GetComponent<RobberBody>();
                if (!body || !body.gameObject.activeSelf || Vector3.Distance(body.transform.position, feet) is var away && away > nearest) continue;
                (found, nearest) = (body, Vector3.Distance(body.transform.position, feet));
            }
            return found;
        }

        public void Show(int id, EntityState state)
        {
            var item = _items[id];
            if (item.Info.Kind == EntityKind.Gear && _now[id].State != state.State) _sawPower = false;
            _now[id] = state;
            if (item.Hidden) return;
            switch (item.Info.Kind)
            {
                case EntityKind.Robber when item.Info.Index > 0:
                    // Another burglar in here with you. (Issue 34)
                    bool in_ = (state.State & (int)RobberFlags.Absent) == 0;
                    var rival = item.Body.GetComponent<RobberBody>();
                    string dressed = Wearing != null && Wearing.TryGetValue(item.Info.Index, out var now) ? now : null;
                    if ((state.State & (int)RobberFlags.Shopping) != 0)
                    {
                        // On a tape, nobody knows what they had on, but it wasn't a ski mask.
                        dressed ??= item.Dressed ?? Outfits.FreeHome[item.Info.Index % Outfits.FreeHome.Length];
                        state.State &= ~(int)RobberFlags.Shopping;
                    }
                    if (in_ && rival && dressed != null && dressed != item.Dressed)
                    {
                        // Somebody else, now that the last one's gone. A body's only dressed when it's built.
                        var next = new GameObject(item.Body.name).transform;
                        next.SetParent(item.Body.parent, false);
                        Destroy(item.Body.gameObject);
                        (item.Body, rival) = (next, null);
                    }
                    if (in_ && !rival)
                    {
                        rival = item.Body.gameObject.AddComponent<RobberBody>();
                        (rival.InHouse, rival.IsPlayer) = (true, true);
                        rival.Build(dressed != null ? Outfits.Worn(dressed) : _burglarSkin);
                        item.Dressed = dressed;
                    }
                    if (!rival) break;
                    if (rival.gameObject.activeSelf != in_) rival.gameObject.SetActive(in_);
                    (rival.StrungUp, rival.Left) = (_ids.IsHanging(state, _now), LeftOf(state));
                    MindTheFloor(id, state, rival);
                    rival.CanColor = Cans != null && Cans.TryGetValue(item.Info.Index, out int can) ? Graffiti.CanFor(can) : null;
                    PutOnPhone(rival, in_ && OnPhones != null && OnPhones.Contains(item.Info.Index));
                    if (in_) rival.Show(state, _otherTime);
                    break;
                case EntityKind.Robber:
                    (Robber.StrungUp, Robber.Left) = (_ids.IsHanging(state, _now), LeftOf(state));
                    MindTheFloor(id, state, Robber);
                    Robber.Show(state);
                    break;
                case EntityKind.Other:
                    bool here = (state.State & (int)RobberFlags.Absent) == 0;
                    if (here && !_other)
                    {
                        _other = item.Body.gameObject.AddComponent<RobberBody>();
                        (_other.InHouse, _other.IsPlayer) = (true, true); // it could be the owner, back early
                        _other.EmptyHanded = !OtherIsBurglar;
                        _other.Build(OtherSkin);
                    }
                    if (!_other) break;
                    if (_other.gameObject.activeSelf != here) _other.gameObject.SetActive(here);
                    (_other.StrungUp, _other.Left) = (_ids.IsHanging(state, _now), LeftOf(state));
                    if (here) _other.Show(state, _otherTime);
                    break;
                case EntityKind.Dog:
                    ShowDog(state, TapeDeck.Interval);
                    break;
                case EntityKind.Treat:
                    // The steak, or chips or a hot dog. (Issue 26)
                    string treat = BreakIn.TreatOf(state.State);
                    bool lying = treat != null;
                    if (lying && treat != _steakIs && _steak) Destroy(_steak);
                    if (lying && !_steak) (_steak, _steakIs) = (RobberBody.AddTool(treat, item.Body), treat);
                    if (!_steak) break;
                    _steak.SetActive(lying);
                    item.Body.SetLocalPositionAndRotation(state.Position.ToUnity() + Vector3.up * 0.02f, Quaternion.Euler(0, 40, 0));
                    break;
                case EntityKind.SafeDoor:
                    ShowBox(_house.Loot[item.Info.Index]);
                    break;
                case EntityKind.Appliance:
                    ShowAppliance(item);
                    break;
                case EntityKind.Loot:
                    var def = _house.Loot[item.Info.Index];
                    if (def.IsSafe) ShowBox(def);
                    if (state.State == LootState.InSafe)
                    {
                        foreach (var c in item.Colliders) c.enabled = false; // the safe itself is what gets pointed at
                        ShowBox(def.Inside);
                        break;
                    }
                    if (def.InVault && _vaultDoor)
                    {
                        bool shut = state.State == LootState.Loose && state.Position == def.Position; // it can also be all over the floor
                        _hinges[_vaultDoor] = shut ? _vaultShut : _vaultOpen;
                        if (shut && _vaultCash)
                        {
                            _vaultCash.SetActive(true);
                            _cashLeft = CashTime;
                        }
                    }
                    bool visible = state.State == LootState.Loose || state.State == LootState.Held;
                    bool loaded = state.State == LootState.InVan;
                    if (loaded) visible = Load(id, item.Body) && !_vanOut;
                    else _load.Remove(id);
                    if (visible && _pocketing.Remove(item.Body, out var was)) item.Body.localScale = was.scale; // dropped again on the way
                    if (!visible && state.State == LootState.Pocketed && PocketsTo && item.Body.gameObject.activeSelf && !_pocketing.ContainsKey(item.Body))
                        _pocketing[item.Body] = (0, item.Body.position, item.Body.localScale); // it goes to the hand first, then out of sight
                    else if (item.Body.gameObject.activeSelf != visible && !_pocketing.ContainsKey(item.Body)) item.Body.gameObject.SetActive(visible);
                    foreach (var c in item.Colliders) c.enabled = state.State == LootState.Loose;
                    if (item.Appliance > 0) ShowAppliance(_items[item.Appliance]);
                    if (!visible || loaded) break;
                    // A painting that's been put down lies on its back.
                    bool flat = def.OnWall && state.State == LootState.Loose && state.Position != def.Position;
                    item.Body.SetLocalPositionAndRotation(state.Position.ToUnity(), Quaternion.Euler(flat ? -90 : 0, state.Yaw, 0));
                    break;
                case EntityKind.Door:
                    ForceShutter(item.Info, state.State);
                    if (!item.Panel)
                    {
                        _hinges[item.Hinge] = Quaternion.Euler(0, state.State == DoorState.Open ? -88 : 0, 0);
                        ShowSmashed(item, state.State == DoorState.Smashed);
                        break;
                    }
                    _panels[item.Panel] = state.State == DoorState.Shut ? 1 : PanelUp;
                    bool wedged = state.State == DoorState.Wedged;
                    if (wedged && !item.Extra)
                    {
                        item.Extra = new GameObject("Doorstop");
                        item.Extra.transform.SetParent(item.Body, false);
                        RobberBody.AddTool(Toolbelt.Doorstop, item.Extra.transform);
                        foreach (var part in item.Extra.GetComponentsInChildren<Transform>()) part.gameObject.layer = 0;
                        item.Extra.transform.localPosition = new Vector3(OpeningWidth / 2 - 0.07f, DoorTop - 0.12f, 0); // jammed in the rail, up under the panel
                    }
                    if (item.Extra) item.Extra.SetActive(wedged);
                    break;
                case EntityKind.Tripwire:
                    if (item.Whole.activeSelf != (state.State == 0)) item.Whole.SetActive(state.State == 0);
                    if (item.Broken.activeSelf != (state.State != 0)) item.Broken.SetActive(state.State != 0);
                    break;
                case EntityKind.PhoneLine:
                case EntityKind.AlarmWire:
                    if (item.Whole.activeSelf != (state.State == 0)) item.Whole.SetActive(state.State == 0);
                    if (item.Broken.activeSelf != (state.State != 0)) item.Broken.SetActive(state.State != 0);
                    break;
                case EntityKind.Snare:
                    item.Body.GetComponent<SnareView>().Show(state.State);
                    break;
                case EntityKind.Trapdoor:
                    bool down = (state.State & FloorState.On) != 0;
                    _hinges[item.Leaves[0]] = Quaternion.Euler(0, 0, down ? -86 : 0);
                    _hinges[item.Leaves[1]] = Quaternion.Euler(0, 0, down ? 86 : 0);
                    if (item.Colliders[0].enabled == down) item.Colliders[0].enabled = !down;
                    if (item.Whole)
                    {
                        item.Whole.SetActive(!down);
                        foreach (var leaf in item.Leaves) leaf.gameObject.SetActive(down);
                    }
                    ShowPlank(item, _house.Trapdoors[item.Info.Index], (state.State & FloorState.Planked) != 0);
                    break;
                case EntityKind.Pit:
                    ShowPlank(item, _house.Pits[item.Info.Index], (state.State & FloorState.Planked) != 0);
                    break;
                case EntityKind.Gear:
                    ShowGear(item, state.State);
                    break;
                case EntityKind.Hanging:
                    ShowHanging(item, state);
                    break;
                case EntityKind.Window:
                case EntityKind.Camera:
                    if (item.Info.Kind == EntityKind.Window) ForceShutter(item.Info, state.State);
                    if (_shown && item.Info.Kind == EntityKind.Window && state.State == 1 && item.Whole.activeSelf)
                    {
                        // Just now, not one that was already broken when the house went up.
                        float mid = (Sill + WindowTop) / 2;
                        Shards.Burst(item.Whole.transform.parent, Vector3.up * mid, Vector3.forward, OpeningWidth, mid, new Color(0.7f, 0.85f, 0.95f, 0.55f));
                    }
                    if (item.Whole.activeSelf != (state.State == 0)) item.Whole.SetActive(state.State == 0);
                    if (item.Broken.activeSelf != (state.State == 1)) item.Broken.SetActive(state.State == 1);
                    break;
                case EntityKind.Wall:
                    ShowSawn(item, state.State == 1);
                    break;
                case EntityKind.Plate:
                    _plates[item.Body] = (state.State & FloorState.On) != 0 ? 0.3f : 1; // it goes down under a foot, quickly but not in no time
                    break;
                case EntityKind.ElectricFloor:
                    foreach (var strip in item.Glowing)
                        strip.sharedMaterial = state.State == 1 ? _electricOn : _electricOff;
                    break;
            }
        }

        /// <summary>A door taken in with a sledgehammer: what's left of it hangs there, and nothing stops you walking through.</summary>
        void ShowSmashed(Item item, bool smashed)
        {
            if (!item.Hinge || smashed == (item.Broken && item.Broken.activeSelf)) return;
            if (smashed && !item.Broken)
            {
                item.Broken = new GameObject("Smashed");
                item.Broken.transform.SetParent(item.Hinge.parent, false);
                if (_house.IsGlassDoor(_ids.Doors[item.Info.Index]) && Model("wall_storefront_door") is { } shopDoor && shopDoor.transform.Find("wall_storefront_door_leaf") is { } leaf)
                    SmashGlassDoor(leaf.gameObject, item.Hinge.localPosition, item.Broken.transform);
                else if (Model("doorway_plain_broken") is { } model && model.transform.Find("door_plain_broken") is { } wreck)
                    AddModel(wreck.gameObject, item.Broken.transform, Vector3.zero, new Color(0.45f, 0.2f, 0.14f));
            }
            if (smashed && _shown && _house.IsGlassDoor(_ids.Doors[item.Info.Index]))
                Shards.Burst(item.Broken.transform, Vector3.up * 1.2f, Vector3.forward, OpeningWidth, 1.2f, new Color(0.7f, 0.85f, 0.95f, 0.55f)); // just now, like a window
            item.Hinge.gameObject.SetActive(!smashed);
            if (item.Broken) item.Broken.SetActive(smashed);
            foreach (var c in item.Broken ? item.Broken.GetComponentsInChildren<Collider>() : new Collider[0]) c.enabled = false;
        }

        /// <summary>A shop's front door with the glass gone: the frame's been knocked open, with some still stuck in it and the rest on the ground. (Issue 114)</summary>
        static void SmashGlassDoor(GameObject leaf, Vector3 hinge, Transform broken)
        {
            var glass = new Color(0.7f, 0.85f, 0.95f, 0.4f);
            void Shard(Transform parent, Vector3 at, Vector3 size, Quaternion turned) =>
                Look.Box("Shard", parent, at, size, glass, Layers.Glass, "Glass", collides: false).transform.localRotation = turned;
            var swung = new GameObject("Frame").transform;
            swung.SetParent(broken, false);
            swung.SetLocalPositionAndRotation(hinge, Quaternion.Euler(0, -76, 0));
            var frame = AddModel(leaf, swung, Vector3.right * 0.1f, Color.gray).transform;
            foreach (Transform part in frame) part.gameObject.SetActive(false); // the glass, and the signs that were on it
            // Points sticking out of the frame, as it's modeled: two panes, 0.76 m wide, with a bar between them.
            var point = Quaternion.Euler(0, 0, 45);
            for (int i = 0; i < 7; i++)
            {
                float x = -0.13f - i * 0.107f, big = 0.05f + i * 5 % 4 * 0.022f;
                Shard(frame, new Vector3(x, 0.2f, 0), new Vector3(big, big, 0.012f), point);
                Shard(frame, new Vector3(x, 1.06f, 0), new Vector3(0.12f - big * 0.6f, 0.12f - big * 0.6f, 0.012f), point);
                if (i % 3 != 1) Shard(frame, new Vector3(x, 2.12f, 0), new Vector3(big * 1.3f, big * 1.3f, 0.012f), point);
            }
            Shard(frame, new Vector3(-0.45f, 1.86f, 0), new Vector3(0.22f, 0.52f, 0.012f), Quaternion.identity); // the hook the sign was on is stuck to this one
            for (int i = 0; i < 22; i++)
            {
                float along = i * 0.618f % 1, out_ = i * 0.382f % 1, size = 0.03f + i * 7 % 5 * 0.018f;
                Shard(broken, new Vector3((along - 0.5f) * 0.9f, 0.012f, (i % 2 == 0 ? 1 : -1) * (0.05f + out_ * out_ * 0.75f)), new Vector3(size, 0.006f, size * 0.7f), Quaternion.Euler(0, i * 47, 0));
            }
        }

        /// <summary>A hole the size of a person, with rough edges. It's only made once somebody saws one.</summary>
        void ShowSawn(Item item, bool sawn)
        {
            if (!item.Body || !sawn && !item.Broken) return;
            if (!item.Broken) SawOpen(item);
            if (item.Whole.activeSelf == sawn) item.Whole.SetActive(!sawn);
            if (item.Broken.activeSelf != sawn) item.Broken.SetActive(sawn);
        }

        // On its own, because what's in here costs memory just by starting, and every wall's asked about every frame.
        void SawOpen(Item item)
        {
            if (_merged) _merged.LetGo(item.Body);
            var sawnModel = Model(_ids.Walls[item.Info.Index].Kind == EdgeKind.SteelWall && Model("wall_plain_broken") ? "wall_plain_broken" : "wall_plain_sawn"); // a torch leaves it ragged
            GameObject Part(string name, Vector3 at, Vector3 size, Color color, bool solid = true)
            {
                if (sawnModel && !solid) return null;
                var part = Look.Box(name, item.Broken.transform, at, size, color, collides: solid);
                if (sawnModel) part.GetComponent<Renderer>().enabled = false; // only to bump into
                return part;
            }
            item.Whole = new GameObject("Whole");
            item.Whole.transform.SetParent(item.Body, false);
            foreach (var part in item.Body.Cast<Transform>().Where(t => t != item.Whole.transform).ToList()) part.SetParent(item.Whole.transform, false);
            item.Broken = new GameObject("Sawn");
            var hole = item.Broken.transform;
            hole.SetParent(item.Body, false);
            var wood = new Color(0.78f, 0.6f, 0.38f);
            const float side = (1 - OpeningWidth) / 2;
            foreach (int x in new[] { -1, 1 })
            {
                Part("Wall", new Vector3(x * (1 - side) / 2, Story / 2, 0), new Vector3(side, Story, Wall), WallColor);
                for (int i = 0; i < 7; i++) // it wasn't a careful job
                    Part("Edge", new Vector3(x * (OpeningWidth / 2 - 0.008f), (i + 0.5f) * DoorTop / 7, 0), new Vector3(0.02f + i * 5 % 3 * 0.012f, DoorTop / 7, Wall * 0.96f), wood, false);
            }
            Part("Wall", new Vector3(0, (DoorTop + Story) / 2, 0), new Vector3(OpeningWidth, Story - DoorTop, Wall), WallColor);
            for (int i = 0; i < 5; i++)
                Part("Edge", new Vector3((i - 2) * OpeningWidth / 5, DoorTop - 0.01f, 0), new Vector3(OpeningWidth / 5, 0.02f + i * 3 % 4 * 0.014f, Wall * 0.96f), wood, false);
            foreach (int z in new[] { -1, 1 })
                Part("Sawdust", new Vector3(0.05f * z, 0.008f, z * 0.2f), new Vector3(0.55f, 0.012f, 0.22f), wood, false);
            if (sawnModel)
            {
                AddModel(sawnModel, hole, Vector3.zero, WallColor);
                if (Model("wall_plain_sawn_debris")) AddModel(Model("wall_plain_sawn_debris"), hole, Vector3.zero, wood);
            }
        }

        /// <summary>Somebody who's really here, and not on a tape, this long after the last time.</summary>
        public void ShowOther(int id, EntityState state, float time, string doing = null)
        {
            _otherTime = time;
            if (_other) _other.Doing = doing;
            if (_other) PutOnPhone(_other, OtherOnPhone);
            if (_other && _other.Skin != null && _other.Skin.Contains("_clerk")) _other.InLeftHand = doing == null && !OtherOnPhone ? "price_gun" : null; // pricing the shelves, until something happens
            Show(id, state);
            _otherTime = TapeDeck.Interval;
        }

        /// <summary>Another burglar in here right now, this long after the last time.</summary>
        public void ShowRival(int id, EntityState state, float time)
        {
            _otherTime = time;
            Show(id, state);
            _otherTime = TapeDeck.Interval;
        }

        /// <summary>The break-in it was made from, for telling what's what.</summary>
        public BreakIn Plan => _ids;

        /// <summary>Somebody partway between two places, for slow motion.</summary>
        public void ShowPerson(int id, EntityState state, float time)
        {
            if (id == 0) Robber.Show(state, time);
            else ShowOther(id, state, time);
        }

        public void Show(EntityState[] states)
        {
            for (int id = 0; id < states.Length; id++) Show(id, states[id]);
            _shown = true;
        }

        /// <summary>However it is now is how it's been, with nothing breaking or swinging to get there.</summary>
        public void ShowAfresh(EntityState[] states)
        {
            _shown = false;
            Show(states);
            Settle();
        }

        bool _shown; // once, so what was already so when it went up isn't shown happening

        /// <summary>How long the cash can be seen once the vault starts to open.</summary>
        public const float CashTime = 1.1f;

        /// <summary>As many stacks as there's money for, up to twenty: the floor of the vault first, then its shelf.</summary>
        void FillVault(Transform vault)
        {
            var stack = Model("cash_stack");
            int stacks = _house.VaultStacks;
            if (!stack || stacks == 0) return;
            _vaultCash = new GameObject("Cash");
            _vaultCash.transform.SetParent(vault, false);
            for (int i = 0; i < stacks; i++)
            {
                bool onShelf = i >= 12;
                int n = onShelf ? i - 12 : i, across = onShelf ? 4 : 3, row = n / across;
                var at = new Vector3((n % across - (across - 1) / 2f) * (onShelf ? 0.17f : 0.2f),
                    (onShelf ? 0.69f : 0.21f) + (onShelf ? row : row / 2) * 0.04f, 0.24f - (onShelf ? 0 : row % 2 * 0.13f));
                var copy = AddModel(stack, _vaultCash.transform, at, LootColor);
                copy.transform.localRotation = Quaternion.Euler(0, i * 37 % 13 - 6, 0) * copy.transform.localRotation;
            }
        }

        /// <summary>Sets a safe's door, and shows what's inside while it's open. It's kept shut while it's being moved.</summary>
        void ShowBox(Placed box)
        {
            int index = box is LootDef loot ? _house.Loot.IndexOf(loot) : -1;
            int id = index >= 0 ? _ids.Id(EntityKind.Loot, index) : _ids.Id(EntityKind.Appliance, _ids.ApplianceOf(box));
            var safe = _items[id];
            bool standing = index < 0 || _now[id].State == LootState.Loose, isSafe = Catalog.IsSafe(box.Id);
            bool stocked = false;
            for (int i = 0; i < _house.Loot.Count; i++)
                stocked |= _house.Loot[i].Inside == box;
            bool open = standing && (Building ? stocked : isSafe ? _now[_ids.Id(EntityKind.SafeDoor, index)].State == 1 : (_now[_ids.Id(EntityKind.Appliance, _ids.ApplianceOf(box))].State & Appliance.Open) != 0);
            if (safe.Hinge)
            {
                _hinges[safe.Hinge] = open ? safe.Open : safe.Shut;
                if (!standing) safe.Hinge.localRotation = safe.Shut;
            }
            int slot = 0;
            for (int i = 0; i < _house.Loot.Count && stocked; i++)
            {
                if (_house.Loot[i].Inside != box) continue;
                int thing = _ids.Id(EntityKind.Loot, i);
                var body = _items[thing].Body;
                var at = HouseLayout.SlotIn(box, slot++, _now[id].Yaw).ToUnity();
                if (_now[thing].State != LootState.InSafe) continue;
                if (body.gameObject.activeSelf != open) body.gameObject.SetActive(open);
                body.SetLocalPositionAndRotation(_now[id].Position.ToUnity() + at, Quaternion.Euler(0, _now[id].Yaw, 0));
            }
        }

        /// <summary>Swaps in the real model for something that was a mystery until now.</summary>
        public void Refit(int id, BreakIn breakIn)
        {
            if (_items[id].Info.Kind != EntityKind.Loot) return;
            Destroy(_items[id].Body.gameObject);
            _items[id] = BuildItem(id, breakIn);
            _items[id].Body.gameObject.SetActive(false);
            Show(id, breakIn.States[id]);
        }

        /// <summary>Somebody else in here, on the nearest phone.</summary>
        void PutOnPhone(RobberBody who, bool on)
        {
            if (!on || who.OnPhone != null)
            {
                if (!on) who.OnPhone = null;
                return;
            }
            var phones = _ids.House.Loot.Where(l => Catalog.IsPhone(l.Id)).OrderBy(l => Vector3.Distance(transform.TransformPoint(l.Position.ToUnity()), who.transform.position)).ToList();
            who.OnPhone = phones.Count > 0 ? PhoneCord.HandsetFor(phones[0].Id) : PhoneCord.Wall;
            if (phones.Count > 0) PhoneCord.Hang(who, transform.TransformPoint(phones[0].Position.ToUnity()), false);
        }

        public Transform BodyOf(int id) => _items[id].Body;

        /// <summary>Finishes any swinging door at once, for jumping around in a tape.</summary>
        /// <summary>
        /// A trapdoor drops all at once. A door swings fast and slows as it gets there, done in about a third of a second. A vault door
        /// or a safe's is heavy: never fast, and slower still as it comes to a stop.
        /// </summary>
        void Swing(Transform hinge, Quaternion to, float dt)
        {
            var now = hinge.localRotation;
            float left = Quaternion.Angle(now, to);
            if (left < 0.01f) return;
            float speed = _drops.Contains(hinge) ? 900 : _heavy.Contains(hinge) ? Mathf.Clamp(left * 2.2f, 12, 110) : Mathf.Max(left * 10, 40);
            hinge.localRotation = Quaternion.RotateTowards(now, to, speed * dt);
        }

        /// <summary>Where this door's handle is, on the side you're standing on, or null if it isn't that sort of door.</summary>
        public Vector3? HandleOf(int door, Vector3 from) => HingeOf(door) is { } hinge
            ? hinge.TransformPoint(new Vector3(-OpeningWidth + 0.08f, 1.02f, hinge.InverseTransformPoint(from).z < 0 ? -0.07f : 0.07f)) : (Vector3?)null;

        Transform HingeOf(int door) => _items[door].Hinge ? _items[door].Hinge : null;

        /// <summary>It gives this many degrees and swings back, with somebody pulling at it.</summary>
        public void Rattle(int door, float gives)
        {
            if (HingeOf(door) is { } hinge) hinge.localRotation = _hinges[hinge] * Quaternion.Euler(0, gives, 0);
        }

        public void Settle()
        {
            foreach (var hinge in _hinges) hinge.Key.localRotation = hinge.Value;
            foreach (var panel in _panels) panel.Key.localScale = new Vector3(1, panel.Value, 1);
            foreach (var plate in _plates) if (plate.Key) plate.Key.localScale = new Vector3(1, plate.Value, 1);
            if (VaultIsOpen) TakeCash(float.MaxValue);
        }

        bool VaultIsOpen => _vaultDoor && _hinges[_vaultDoor] == _vaultOpen;

        void TakeCash(float dt)
        {
            _cashLeft -= dt;
            if (_cashLeft <= 0 && _vaultCash) _vaultCash.SetActive(false);
        }

        /// <summary>Whose hand something goes to when it's pocketed. Without one, it's just gone.</summary>
        public Transform PocketsTo;

        const float PocketTime = 0.15f;
        readonly Dictionary<Transform, (float t, Vector3 from, Vector3 scale)> _pocketing = new Dictionary<Transform, (float, Vector3, Vector3)>();
        readonly List<Transform> _pocketed = new List<Transform>();

        void Pocket(float dt)
        {
            _pocketed.Clear();
            foreach (var body in _pocketing.Keys) _pocketed.Add(body);
            foreach (var body in _pocketed)
            {
                var (t, from, scale) = _pocketing[body];
                t += dt / PocketTime;
                if (!body || !PocketsTo || t >= 1)
                {
                    _pocketing.Remove(body);
                    if (!body) continue;
                    body.localScale = scale;
                    body.gameObject.SetActive(false);
                    continue;
                }
                _pocketing[body] = (t, from, scale);
                // Low and in front of the eyes, where a hand would take it.
                var hand = PocketsTo.position + PocketsTo.forward * 0.35f - PocketsTo.up * 0.25f;
                float k = t * t;
                body.position = Vector3.Lerp(from, hand, k);
                body.localScale = scale * Mathf.Lerp(1, 0.6f, k);
            }
        }

        void Update()
        {
            // Steps builds the things in the house a few a frame, and until the last one's there, there's nothing here to run.
            if (_items.Length > 0 && _items[^1] == null) return;
            if (_pocketing.Count > 0) Pocket(Time.deltaTime);
            if (VaultIsOpen) TakeCash(Time.deltaTime);
            foreach (var item in _items)
                if (item.Info.Kind == EntityKind.Hanging && item.Since >= 0)
                {
                    item.Since += Time.deltaTime;
                    PoseHanging(item);
                }
            if (!Building) ShowGas();
            foreach (var hinge in _hinges) Swing(hinge.Key, hinge.Value, Time.deltaTime);
            foreach (var plate in _plates)
                if (plate.Key) plate.Key.localScale = new Vector3(1, Mathf.MoveTowards(plate.Key.localScale.y, plate.Value, 0.7f / 0.08f * Time.deltaTime), 1);
            foreach (var panel in _panels)
                panel.Key.localScale = new Vector3(1, Mathf.MoveTowards(panel.Key.localScale.y, panel.Value, (panel.Value == 1 ? 7 : 1.5f) * Time.deltaTime), 1);
        }
    }
}
