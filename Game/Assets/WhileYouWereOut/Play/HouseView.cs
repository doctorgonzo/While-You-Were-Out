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
        public const int Van = -1;
        public int Entity;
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
        static readonly Color GrassColor = new Color(0.16f, 0.24f, 0.13f);
        static readonly Color FurnitureColor = new Color(0.45f, 0.45f, 0.48f);
        static readonly Color LootColor = new Color(0.86f, 0.64f, 0.2f);

        const float Wall = 0.2f, Post = 0.24f, Story = HouseLayout.StoryHeight, Slab = 0.2f;
        const float OpeningWidth = 0.7f, DoorTop = 2.1f, Sill = 0.9f, WindowTop = 2.1f;
        const float PitDepth = 3f;

        sealed class Item
        {
            public EntityInfo Info;
            public Transform Body;
            public GameObject Whole, Broken;
            public Renderer[] Glowing;
            public Transform Hinge;
            public Collider[] Colliders;
        }

        HouseLayout _house;
        Item[] _items;
        Material _electricOff, _electricOn;
        Transform _vaultDoor;
        Text _logText;
        readonly Dictionary<Transform, Quaternion> _hinges = new Dictionary<Transform, Quaternion>();

        public RobberBody Robber { get; private set; }

        public static HouseView Build(BreakIn breakIn)
        {
            var view = new GameObject("House").AddComponent<HouseView>();
            view._house = breakIn.House;
            view._items = new Item[breakIn.Entities.Length];
            view.BuildYard();
            view.BuildFloors();
            view.BuildWalls();
            view.BuildFurniture();
            view.BuildAlarmPanel();
            for (int id = 0; id < breakIn.Entities.Length; id++)
                view._items[id] = view.BuildItem(id, breakIn);
            Physics.SyncTransforms();
            return view;
        }

        void BuildYard()
        {
            var h = _house;
            const float far = 18, top = -0.03f, thick = 0.4f;
            void Ground(string name, float x0, float x1, float z0, float z1, Color color, float y = top) =>
                Look.Box(name, transform, new Vector3((x0 + x1) / 2, y - thick / 2, (z0 + z1) / 2),
                    new Vector3(x1 - x0, thick, z1 - z0), color);

            // Four strips around the house, so pits aren't filled in by the lawn.
            Ground("Lawn south", -far, 16 + far, -3.5f, h.MinZ, GrassColor);
            Ground("Lawn north", -far, 16 + far, h.MaxZ, 16 + far, GrassColor);
            Ground("Lawn west", -far, h.MinX, h.MinZ, h.MaxZ, GrassColor);
            Ground("Lawn east", h.MaxX, 16 + far, h.MinZ, h.MaxZ, GrassColor);
            Ground("Street", -far, 16 + far, -far, -3.5f, new Color(0.13f, 0.13f, 0.15f));
            Ground("Path", 8, 9, -3.5f, h.MinZ - 0.1f, new Color(0.4f, 0.4f, 0.4f), 0f);

            var fence = new Color(0.4f, 0.32f, 0.24f);
            Look.Box("Fence west", transform, new Vector3(-0.1f, 0.6f, 6.5f), new Vector3(0.1f, 1.25f, 20), fence);
            Look.Box("Fence east", transform, new Vector3(16.1f, 0.6f, 6.5f), new Vector3(0.1f, 1.25f, 20), fence);
            Look.Box("Fence north", transform, new Vector3(8, 0.6f, 16.5f), new Vector3(16.2f, 1.25f, 0.1f), fence);

            // Keeps the player on the block.
            foreach (var (center, size) in new[]
            {
                (new Vector3(8, 2, -10f), new Vector3(60, 6, 0.2f)),
                (new Vector3(8, 2, 18f), new Vector3(60, 6, 0.2f)),
                (new Vector3(-6f, 2, 4), new Vector3(0.2f, 6, 60)),
                (new Vector3(22f, 2, 4), new Vector3(0.2f, 6, 60)),
            })
            {
                var edge = Look.Box("Edge of the block", transform, center, size, Color.black, Layers.Glass);
                edge.GetComponent<Renderer>().enabled = false;
            }

            Lamp("Streetlight", new Vector3(8.5f, 4.5f, -4f), new Color(1f, 0.72f, 0.42f), 14, 22);
            Lamp("Porch light", new Vector3(9.4f, 2.2f, 2.6f), new Color(1f, 0.85f, 0.6f), 5f, 8);

            var van = new GameObject("Van");
            van.transform.SetParent(transform, false);
            van.transform.localPosition = h.Van.ToUnity();
            var white = new Color(0.75f, 0.75f, 0.72f);
            Look.Box("Cargo", van.transform, new Vector3(-0.5f, 1.25f, 0), new Vector3(3, 1.8f, 1.8f), white, Layers.Solid);
            Look.Box("Cab", van.transform, new Vector3(1.5f, 0.95f, 0), new Vector3(1, 1.2f, 1.7f), white * 0.8f, Layers.Solid);
            foreach (float x in new[] { -1.3f, 1.2f })
                Look.Box("Axle", van.transform, new Vector3(x, 0.25f, 0), new Vector3(0.6f, 0.55f, 1.9f), new Color(0.08f, 0.08f, 0.08f));
            van.AddComponent<Usable>().Entity = Usable.Van;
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
            light.shadows = LightShadows.Soft;
            // A point light draws six shadow maps, so keep each one small.
            light.gameObject.AddComponent<UniversalAdditionalLightData>().additionalLightsShadowResolutionTier =
                UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow;
            if (!bulb) return;
            var box = Look.Box(name + " bulb", transform, at + Vector3.up * 0.15f, new Vector3(0.2f, 0.08f, 0.2f),
                color, 0, "Glow", collides: false);
            box.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void BuildFloors()
        {
            foreach (var tile in _house.Floors)
            {
                var c = tile.Center.ToUnity();
                bool dark = (tile.X + tile.Z) % 2 == 0; // makes the grid visible
                var box = Look.Box("Floor", transform, c + Vector3.down * Slab / 2, new Vector3(1, Slab, 1), FloorColor);
                Dress(box, Model("floor_plain"), transform, c, dark ? FloorColor : FloorColor * 1.12f);
            }

            foreach (var pit in _house.Pits)
            {
                var c = pit.Center.ToUnity();
                var earth = new Color(0.12f, 0.1f, 0.09f);
                Look.Box("Pit bottom", transform, c + Vector3.down * (PitDepth + 0.1f), new Vector3(1, 0.2f, 1), earth);
                foreach (var side in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                {
                    var next = new Tile(Mathf.FloorToInt(c.x + side.x), Mathf.FloorToInt(c.z + side.z));
                    if (_house.Pits.Contains(next)) continue;
                    var size = new Vector3(side.x != 0 ? 0.1f : 1, PitDepth - Slab, side.z != 0 ? 0.1f : 1);
                    Look.Box("Pit side", transform, c + side * 0.55f + Vector3.down * (PitDepth + Slab) / 2, size, earth);
                }
                for (int i = 0; i < 9; i++)
                    Look.Box("Spike", transform, c + new Vector3(i % 3 * 0.3f - 0.3f, 0.25f - PitDepth, i / 3 * 0.3f - 0.3f),
                        new Vector3(0.05f, 0.5f, 0.05f), new Color(0.5f, 0.5f, 0.5f), collides: false);
            }

            // The ceiling is the next story's floor: top at 3, body hanging below it.
            for (int x = _house.MinX; x < _house.MaxX; x++)
                for (int z = _house.MinZ; z < _house.MaxZ; z++)
                {
                    var box = Look.Box("Ceiling", transform, new Vector3(x + 0.5f, Story - Slab / 2, z + 0.5f), new Vector3(1, Slab, 1), CeilingColor);
                    // A hair above the wall tops, or the two flicker.
                    Dress(box, Model("roof_flat"), transform, new Vector3(x + 0.5f, Story + 0.003f, z + 0.5f), CeilingColor);
                }

            foreach (var light in _house.Lights)
                Lamp("Ceiling light", light.ToUnity(), new Color(1f, 0.82f, 0.58f), 4.5f, 8.5f);
        }

        void BuildWalls()
        {
            foreach (var edge in _house.Edges)
            {
                var piece = EdgeRoot(edge, edge.Kind.ToString());
                var model = Model(edge.Kind == EdgeKind.Wall ? "wall_plain" : edge.Kind == EdgeKind.Window ? "wall_window" : "doorway_plain");
                if (model) AddModel(model, piece, Vector3.zero, WallColor, edge.Kind == EdgeKind.Window ? "glass_window" : "door_plain");
                void Part(string name, float x, float bottom, float top, float width, Color color)
                {
                    var box = Look.Box(name, piece, new Vector3(x, (bottom + top) / 2, 0), new Vector3(width, top - bottom, Wall), color);
                    if (model) box.GetComponent<Renderer>().enabled = false;
                }

                float side = (1 - OpeningWidth) / 2, sideX = (1 - side) / 2;
                if (edge.Kind == EdgeKind.Wall)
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
            var arms = new Dictionary<(int, int), HashSet<Vector2Int>>();
            void Arm(int x, int z, Vector2Int direction)
            {
                if (!arms.TryGetValue((x, z), out var set)) arms[(x, z)] = set = new HashSet<Vector2Int>();
                set.Add(direction);
            }
            foreach (var e in _house.Edges)
            {
                Arm(e.X, e.Z, e.AlongX ? Vector2Int.right : Vector2Int.up);
                Arm(e.AlongX ? e.X + 1 : e.X, e.AlongX ? e.Z : e.Z + 1, e.AlongX ? Vector2Int.left : Vector2Int.down);
            }
            foreach (var at in arms)
            {
                bool straight = at.Value.Count == 2 && at.Value.Aggregate(Vector2Int.zero, (a, b) => a + b) == Vector2Int.zero;
                if (straight) continue;
                var box = Look.Box("Post", transform, new Vector3(at.Key.Item1, Story / 2, at.Key.Item2), new Vector3(Post, Story, Post), TrimColor);
                Dress(box, Model("post_corner"), transform, new Vector3(at.Key.Item1, 0, at.Key.Item2), TrimColor);
            }
        }

        static GameObject Model(string name) => name == null ? null : ModelSet.Current.Find(name);

        /// <summary>Hides a box and shows the real model in its place. The box stays as the collision shape.</summary>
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
                if (part.sharedMaterial.renderQueue < 3000) part.sharedMaterial = Look.Material(GlassColor, "Glass");
                part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        static GameObject AddModel(GameObject model, Transform parent, Vector3 at, Color color, string without = null)
        {
            var copy = Instantiate(model, parent);
            copy.transform.SetLocalPositionAndRotation(at, Quaternion.identity);
            foreach (var part in copy.GetComponentsInChildren<Renderer>(true))
            {
                if (part.name == without) part.enabled = false;
                // Models are colored from the palette image. Tint any that lost it.
                var material = part.sharedMaterial;
                if (!material || material.name == "palette" && !material.mainTexture) part.sharedMaterial = Look.Material(color);
            }
            return copy;
        }

        Transform EdgeRoot(Edge edge, string name)
        {
            var root = new GameObject(name).transform;
            root.SetParent(transform, false);
            root.localPosition = edge.Center.ToUnity();
            root.localRotation = Quaternion.Euler(0, edge.AlongX ? 0 : 90, 0);
            return root;
        }

        /// <summary>
        /// Adds a model with one box around it to bump into or use. Returns null if there's no such model.
        /// </summary>
        static GameObject AddProp(string name, Transform parent, int layer)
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
            var box = copy.AddComponent<BoxCollider>();
            box.center = bounds.center;
            // Tiny things get a bit extra, so they can be pointed at.
            box.size = layer == Layers.Touchable ? Vector3.Max(bounds.size, Vector3.one * 0.12f) : bounds.size;
            return copy;
        }

        Transform Root(string name, Vector3 at, float yaw)
        {
            var root = new GameObject(name).transform;
            root.SetParent(transform, false);
            root.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            return root;
        }

        void BuildFurniture()
        {
            foreach (var f in _house.Furniture)
            {
                var root = Root(f.Name, f.Position.ToUnity(), f.Yaw);
                var prop = AddProp(f.Model, root, Layers.Solid);
                if (!prop) Look.Box(f.Name, root, Vector3.up * f.Box.Y / 2, f.Box.ToUnity(), FurnitureColor);
                var door = prop ? prop.transform.Find("vault_door") : null;
                if (!door) continue;
                _vaultDoor = door;
                _hinges[door] = Quaternion.identity;
                // The wheel came in lying under the vault. Put it on the door until the model is fixed.
                var wheel = door.Find("vault_wheel");
                if (wheel && wheel.localPosition.y < 0) wheel.SetLocalPositionAndRotation(new Vector3(-0.335f, 0.48f, 0.11f), Quaternion.identity);
                var box = prop.GetComponent<BoxCollider>();
                box.center = new Vector3(0, 0.65f, 0.04f);
                box.size = new Vector3(0.9f, 1.3f, 0.88f);
            }
        }

        /// <summary>The panel by the front door, with the live alarm log on its screen.</summary>
        void BuildAlarmPanel()
        {
            var prop = AddProp("alarm_panel", Root("Alarm panel", _house.AlarmPanel.ToUnity(), _house.AlarmPanelYaw), Layers.Touchable);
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
            string text = "ARMED";
            for (int i = log.Count - 1, shown = 0; i >= 0 && shown < 4; i--)
            {
                if (log[i].Time > time) continue;
                text = shown++ == 0 ? "" : text + "\n";
                text += BreakIn.Clock(log[i].Time).Replace(" AM", "") + " " + log[i].Text;
            }
            if (_logText.text != text) _logText.text = text;
        }

        Item BuildItem(int id, BreakIn breakIn)
        {
            var info = breakIn.Entities[id];
            var item = new Item { Info = info };
            var root = new GameObject(info.Kind + " " + info.Index);
            root.transform.SetParent(transform, false);
            item.Body = root.transform;
            if (info.Kind != EntityKind.Robber) root.AddComponent<Usable>().Entity = id;

            switch (info.Kind)
            {
                case EntityKind.Robber:
                    Robber = root.AddComponent<RobberBody>();
                    Robber.Build();
                    break;

                case EntityKind.Loot:
                    var loot = _house.Loot[info.Index];
                    if (AddProp(loot.Model, root.transform, Layers.Touchable)) break;
                    var stand = Look.Box(loot.Name, root.transform, Vector3.up * loot.Box.Y / 2, loot.Box.ToUnity(), LootColor, Layers.Touchable);
                    if (loot.InVault) stand.GetComponent<Renderer>().enabled = false;
                    break;

                case EntityKind.Door:
                    var doorEdge = breakIn.Doors[info.Index];
                    Place(root.transform, doorEdge);
                    root.transform.localRotation *= Quaternion.Euler(0, 180, 0); // opens against the near wall, not across the hall
                    // Hinged on the +X side, like the model.
                    var hinge = new GameObject("Hinge").transform;
                    hinge.SetParent(root.transform, false);
                    hinge.localPosition = new Vector3(OpeningWidth / 2, 0, 0);
                    var doorColor = new Color(0.45f, 0.2f, 0.14f);
                    var leaf = Look.Box("Leaf", hinge, new Vector3(-OpeningWidth / 2, DoorTop / 2, 0), new Vector3(OpeningWidth, DoorTop, 0.05f), doorColor);
                    var doorway = Model("doorway_plain");
                    var doorModel = doorway ? doorway.transform.Find("door_plain") : null;
                    if (doorModel) Dress(leaf, doorModel.gameObject, hinge, Vector3.zero, doorColor);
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
                    AddGlass(Model("wall_window"), "glass_window", item.Whole.transform);
                    if (Model("wall_window")) pane.GetComponent<Renderer>().enabled = false;
                    else Look.Box("Bar", item.Whole.transform, new Vector3(0, mid, 0), new Vector3(0.04f, tall, 0.05f), TrimColor, 0, collides: false);
                    item.Broken = new GameObject("Smashed");
                    item.Broken.transform.SetParent(root.transform, false);
                    var shard = new Color(0.7f, 0.85f, 0.95f, 0.4f);
                    AddGlass(Model("wall_window_broken"), "glass_window_broken", item.Broken.transform);
                    for (int i = 0; i < 6 && !Model("wall_window_broken"); i++)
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
                    item.Glowing = new[]
                    {
                        Look.Box("Plate", root.transform, Vector3.up * 0.01f, new Vector3(0.7f, 0.02f, 0.7f),
                            new Color(0.3f, 0.27f, 0.24f), 0, collides: false).GetComponent<Renderer>(),
                    };
                    BuildWires(_house.Plates[info.Index].Center.ToUnity());
                    break;

                case EntityKind.ElectricFloor:
                    root.transform.localPosition = _house.ElectricFloors[info.Index].Center.ToUnity();
                    _electricOff = Look.Material(new Color(0.34f, 0.36f, 0.38f));
                    _electricOn = Look.Material(new Color(0.35f, 0.75f, 1f), "Glow");
                    item.Glowing = Enumerable.Range(0, 5).Select(i => Look.Box("Strip", root.transform,
                        new Vector3(0, 0.008f, i * 0.18f - 0.36f), new Vector3(0.96f, 0.016f, 0.06f),
                        new Color(0.34f, 0.36f, 0.38f), 0, collides: false).GetComponent<Renderer>()).ToArray();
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

        static GameObject CameraBody(CameraDef camera, string model, string headName, Transform root)
        {
            var body = new GameObject(model);
            body.transform.SetParent(root, false);
            if (AddProp(model, body.transform, Layers.Touchable) is GameObject prop)
            {
                var head = prop.transform.Find(headName);
                if (head) head.rotation = Quaternion.LookRotation((camera.LookAt - camera.Position).ToUnity());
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
        }

        /// <summary>A thin cable along the floor, so a careful burglar can work out what a plate does.</summary>
        void BuildWires(Vector3 from)
        {
            foreach (var tile in _house.ElectricFloors)
            {
                var to = tile.Center.ToUnity();
                var color = new Color(0.15f, 0.13f, 0.12f);
                Look.Box("Wire", transform, new Vector3(from.x, 0.005f, (from.z + to.z) / 2), new Vector3(0.03f, 0.01f, Mathf.Abs(from.z - to.z)), color, 0, collides: false);
            }
        }

        public void Show(int id, EntityState state)
        {
            var item = _items[id];
            switch (item.Info.Kind)
            {
                case EntityKind.Robber:
                    Robber.Show(state);
                    break;
                case EntityKind.Loot:
                    var def = _house.Loot[item.Info.Index];
                    if (def.InVault && _vaultDoor) _hinges[_vaultDoor] = Quaternion.Euler(0, state.State == LootState.Loose ? 0 : 105, 0);
                    bool visible = state.State == LootState.Loose || state.State == LootState.Held;
                    if (item.Body.gameObject.activeSelf != visible) item.Body.gameObject.SetActive(visible);
                    if (!visible) break;
                    // A painting that's been put down lies on its back.
                    bool flat = def.OnWall && state.State == LootState.Loose && state.Position != def.Position;
                    item.Body.SetLocalPositionAndRotation(state.Position.ToUnity(), Quaternion.Euler(flat ? -90 : 0, state.Yaw, 0));
                    foreach (var c in item.Colliders) c.enabled = state.State == LootState.Loose;
                    break;
                case EntityKind.Door:
                    _hinges[item.Hinge] = Quaternion.Euler(0, state.State == 1 ? -88 : 0, 0);
                    break;
                case EntityKind.Window:
                case EntityKind.Camera:
                    if (item.Whole.activeSelf != (state.State == 0)) item.Whole.SetActive(state.State == 0);
                    if (item.Broken.activeSelf != (state.State == 1)) item.Broken.SetActive(state.State == 1);
                    break;
                case EntityKind.Plate:
                    item.Body.localScale = new Vector3(1, state.State == 1 ? 0.3f : 1, 1);
                    break;
                case EntityKind.ElectricFloor:
                    foreach (var strip in item.Glowing)
                        strip.sharedMaterial = state.State == 1 ? _electricOn : _electricOff;
                    break;
            }
        }

        public void Show(EntityState[] states)
        {
            for (int id = 0; id < states.Length; id++) Show(id, states[id]);
        }

        public Transform BodyOf(int id) => _items[id].Body;

        /// <summary>Finishes any swinging door at once, for jumping around in a tape.</summary>
        public void Settle()
        {
            foreach (var hinge in _hinges) hinge.Key.localRotation = hinge.Value;
        }

        void Update()
        {
            foreach (var hinge in _hinges)
                hinge.Key.localRotation = Quaternion.RotateTowards(hinge.Key.localRotation, hinge.Value, 260 * Time.deltaTime);
        }
    }

    /// <summary>The burglar as other people see them, on tapes.</summary>
    public sealed class RobberBody : MonoBehaviour
    {
        Transform _figure, _head, _leftLeg, _rightLeg, _leftArm, _rightArm;
        Light _light;
        Vector3 _last;
        float _stride;

        public void Build()
        {
            var black = new Color(0.1f, 0.1f, 0.12f);
            var stripe = new Color(0.75f, 0.75f, 0.72f);
            var skin = new Color(0.75f, 0.56f, 0.44f);
            _figure = Joint("Figure", transform, Vector3.zero);
            Part(_figure, new Vector3(0, 1.12f, 0), new Vector3(0.42f, 0.6f, 0.24f), stripe);
            for (int i = 0; i < 3; i++) Part(_figure, new Vector3(0, 0.95f + i * 0.2f, 0), new Vector3(0.43f, 0.09f, 0.25f), black);
            _head = Joint("Head", _figure, new Vector3(0, 1.45f, 0));
            Part(_head, new Vector3(0, 0.16f, 0), new Vector3(0.24f, 0.3f, 0.25f), skin);
            Part(_head, new Vector3(0, 0.19f, 0.005f), new Vector3(0.26f, 0.08f, 0.26f), black);
            Part(_head, new Vector3(0, 0.31f, 0), new Vector3(0.27f, 0.1f, 0.28f), black);
            _leftLeg = Limb(new Vector3(-0.11f, 0.82f, 0), 0.82f, 0.17f, black);
            _rightLeg = Limb(new Vector3(0.11f, 0.82f, 0), 0.82f, 0.17f, black);
            _leftArm = Limb(new Vector3(-0.28f, 1.4f, 0), 0.62f, 0.12f, stripe);
            _rightArm = Limb(new Vector3(0.28f, 1.4f, 0), 0.62f, 0.12f, stripe);
            AddCrowbar(_rightArm, new Vector3(0, -0.6f, 0.03f), Quaternion.Euler(80, 0, 0));
            _light = new GameObject("Flashlight").AddComponent<Light>();
            _light.transform.SetParent(_head, false);
            _light.transform.localPosition = new Vector3(0, 0.15f, 0.2f);
            Flashlight(_light);
            gameObject.SetActive(false);
        }

        public static void AddCrowbar(Transform hand, Vector3 at, Quaternion rotation)
        {
            var model = ModelSet.Current.Find("crowbar");
            var crowbar = model
                ? Instantiate(model, hand)
                : Look.Box("Crowbar", hand, Vector3.zero, new Vector3(0.03f, 0.6f, 0.03f), Color.red, Layers.Robber, collides: false);
            crowbar.transform.SetLocalPositionAndRotation(at, rotation);
            foreach (var part in crowbar.GetComponentsInChildren<Transform>()) part.gameObject.layer = Layers.Robber;
        }

        public static void Flashlight(Light light)
        {
            light.type = LightType.Spot;
            light.spotAngle = 48;
            light.innerSpotAngle = 20;
            light.range = 14;
            light.intensity = 22;
            light.color = new Color(1f, 0.95f, 0.85f);
            light.shadows = LightShadows.Soft;
        }

        Transform Joint(string name, Transform parent, Vector3 at)
        {
            var joint = new GameObject(name).transform;
            joint.SetParent(parent, false);
            joint.localPosition = at;
            return joint;
        }

        Transform Limb(Vector3 at, float length, float width, Color color)
        {
            var limb = Joint("Limb", _figure, at);
            Part(limb, Vector3.down * length / 2, new Vector3(width, length, width), color);
            return limb;
        }

        void Part(Transform parent, Vector3 at, Vector3 size, Color color) =>
            Look.Box("Part", parent, at, size, color, Layers.Robber, collides: false);

        public void Show(EntityState state)
        {
            var flags = (RobberFlags)state.State;
            var position = state.Position.ToUnity();
            bool dead = (flags & RobberFlags.Dead) != 0;
            float moved = Vector3.Distance(new Vector3(position.x, 0, position.z), new Vector3(_last.x, 0, _last.z));
            _last = position;
            if (moved < 1) _stride += moved * 4.2f;

            transform.SetPositionAndRotation(position, Quaternion.Euler(0, state.Yaw, 0));
            _figure.localRotation = Quaternion.Euler(dead ? 88 : 0, 0, 0);
            _figure.localPosition = dead ? Vector3.up * 0.15f : Vector3.zero;
            _figure.localScale = new Vector3(1, (flags & RobberFlags.Crouched) != 0 && !dead ? 0.65f : 1, 1);
            _head.localRotation = Quaternion.Euler(Mathf.Clamp(state.Pitch, -60, 60), 0, 0);
            float swing = moved > 0.002f ? Mathf.Sin(_stride) * 32 : 0;
            _leftLeg.localRotation = Quaternion.Euler(swing, 0, 0);
            _rightLeg.localRotation = Quaternion.Euler(-swing, 0, 0);
            _leftArm.localRotation = Quaternion.Euler(-swing * 0.7f, 0, 0);
            _rightArm.localRotation = Quaternion.Euler((flags & RobberFlags.Swinging) != 0 ? -130 : swing * 0.7f - 15, 0, 0);
            _light.enabled = (flags & RobberFlags.Light) != 0 && !dead;
        }
    }
}
