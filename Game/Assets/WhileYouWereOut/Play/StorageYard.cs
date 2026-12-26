using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The self-storage lot by the first crossing of a square, with everybody's units in it. They're really there: a door rolls up, and the
    /// room's behind it, for whoever's going by to see into. Nobody but its owner can go in. (docs/plan-seamless.md, step 2)
    /// </summary>
    public sealed class StorageYard : MonoBehaviour
    {
        public const float HalfWidth = StorageLot.PavedHalf, FrontAt = StorageLot.FrontAt; // how wide the forecourt is, and where the doors are
        const float RowWidth = StorageLot.RowHalf, RowDepth = StorageLot.RowDepth, RowHeight = StorageLot.RowHeight, DoorSize = StorageLot.DoorWide, DoorApart = StorageLot.DoorApart, RollTime = 0.7f;
        const float RoomHalfWidth = StorageLot.RoomHalf, RoomHalfDepth = StorageLot.RoomDeep / 2, RoomHeight = 3, FloorTop = 0.02f;
        const float ShelfWidth = 2, ShelfDepth = 0.5f, RolledUp = 0.08f, Wall = 0.2f;
        const int MostOfEach = StorageLot.MostOfEach, PiecesToABox = 25, MostBoxes = 6;

        static readonly float[] Boards = { 0.12f, 0.68f, 1.24f, 1.8f };
        static readonly (float side, float z)[] Shelves = { (-1, 1.75f), (1, 1.75f), (1, -0.35f) };
        static readonly Color Orange = new Color(0.85f, 0.36f, 0.08f), Steel = new Color(0.45f, 0.47f, 0.5f), Concrete = new Color(0.42f, 0.42f, 0.4f),
            Cardboard = new Color(0.6f, 0.45f, 0.28f), Block = new Color(0.55f, 0.54f, 0.5f);

        /// <summary>A unit: its door, and the room behind it once there's been a reason to furnish it.</summary>
        sealed class Bay
        {
            public Transform Door, Room, Things, Bench, Phone;
            public GameObject Shut; // what's in the doorway
            public Light Bulb;
            public bool Opens;
            public float Up; // 1 is rolled all the way up
            public int Stock; // which of the server's lists is on the shelves
        }

        readonly Dictionary<int, Bay> _bays = new Dictionary<int, Bay>(); // by unit
        readonly List<Light> _lamps = new List<Light>();
        GameObject _yours;
        int _square, _floors;

        /// <summary>Where the things nobody came back for are, from the middle of the lot. It's just off the pavement.</summary>
        public static readonly Vector3 Pallet = new Vector3(RowWidth + 1, 0, FrontAt + 0.8f);

        /// <summary>Your unit, if it's in this lot, or -1.</summary>
        public int Mine { get; private set; } = -1;
        public bool IsMine => Mine >= 0;
        Bay My => _bays[Mine];

        /// <summary>Which of the doors is yours, from 1.</summary>
        public int Number => StorageLot.NumberOf(Mine);

        /// <summary>Just outside your door, or the middle of the lot if yours isn't here.</summary>
        public Vector3 Outside => IsMine ? StorageLot.Doorstep(Mine).ToUnity() : transform.localPosition + Vector3.forward * (FrontAt - 4);
        public Transform PhoneBody => My.Phone;
        public Vector3 Phone => My.Phone.position;
        public Vector3 Bench => My.Bench.position + Vector3.up * BenchHeight;
        const float BenchHeight = 0.9f, BenchDepth = 0.6f, PegsOut = 0.09f; // clear of the ribs on the wall

        /// <summary>Your door's up, or on its way there.</summary>
        public bool IsUp => IsMine && My.Opens;

        /// <summary>You're in your own unit, by where your feet are on the street.</summary>
        public bool IsIn(Vector3 p) => IsMine && StorageLot.UnitAt(new System.Numerics.Vector2(p.x, p.z), p.y) == Mine;

        public static StorageYard Build(Transform street, int square, int floors)
        {
            var yard = new GameObject("Storage").AddComponent<StorageYard>();
            yard.transform.SetParent(street, false);
            var middle = StorageLot.Middle(square);
            yard.transform.localPosition = new Vector3(middle.X, 0, middle.Y);
            yard._square = square;
            yard.BuildOutside();
            yard.Grow(floors);
            return yard;
        }

        /// <summary>Puts up as many floors as there are now. They never come down again.</summary>
        public void Grow(int floors)
        {
            for (floors = Mathf.Min(floors, StorageLot.MostFloors); _floors < floors; _floors++) BuildFloor(_floors);
        }

        /// <summary>Which one's yours, if it's here: there's a light over the door, for nobody but you.</summary>
        public void Settle(int unit)
        {
            if (!_bays.ContainsKey(unit)) unit = -1;
            if (unit == Mine) return;
            Mine = unit;
            if (_yours) Destroy(_yours);
            if (unit < 0) return;
            Furnish(unit);
            _yours = new GameObject("Yours");
            _yours.transform.SetParent(transform, false);
            _yours.transform.localPosition = new Vector3(StorageLot.DoorX(unit), StorageLot.FloorOf(unit) * RowHeight, 0);
            Box("Lamp", _yours.transform, new Vector3(0, DoorSize + 0.06f, FrontAt - 0.05f), new Vector3(DoorSize - 0.2f, 0.05f, 0.05f), new Color(1, 0.8f, 0.5f), false, "Glow");
            MakeLight(_yours.transform, new Vector3(0, DoorSize - 0.2f, FrontAt - 0.7f), 4, 4, new Color(1, 0.8f, 0.5f));
        }

        static void Box(string name, Transform parent, Vector3 center, Vector3 size, Color color, bool collides = true, string kind = "Solid") =>
            Look.Box(name, parent, center, size, color, kind: kind, collides: collides);

        /// <summary>One of the real models, or null if there isn't one yet.</summary>
        static Transform Put(string model, Transform parent, Vector3 at, float yaw = 0)
        {
            if (!HouseView.Model(model)) return null;
            var spot = new GameObject(model).transform;
            spot.SetParent(parent, false);
            spot.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            HouseView.AddModel(HouseView.Model(model), spot, Vector3.zero, Color.gray);
            return spot;
        }

        /// <summary>A box to bump into, that only shows if there's no model in its place.</summary>
        static void Hull(bool seen, string name, Transform parent, Vector3 center, Vector3 size, Color color) =>
            Look.Box(name, parent, center, size, color).GetComponent<Renderer>().enabled = seen;

        static Mesh _row; // with the backs of the doorways out
        static bool HasRow => HouseView.Model("storage_row") && OpenRow();
        static float DoorAt => FrontAt + (HasRow ? 0.1f : -0.04f); // in the middle of the wall, on the real one

        /// <summary>
        /// The model of the building is hollow, with a black panel across the back of each doorway from when nobody could go in. This is the
        /// same one without those. Null if it can't be read.
        /// </summary>
        static Mesh OpenRow()
        {
            if (_row) return _row;
            var model = HouseView.Model("storage_row").transform;
            var filter = model.GetComponentInChildren<MeshFilter>();
            var whole = filter ? filter.sharedMesh : null;
            if (!whole || !whole.isReadable) return null;
            // As it stands once it's put up, whichever way the file has it lying.
            var at = whole.vertices.Select(v => filter.transform.TransformPoint(v) - model.position).ToArray();
            bool IsBehind(int i) => at[i] is { y: < DoorSize + 0.01f, z: > 2.54f and < 2.71f };
            // Only what is across a doorway, and not the posts between them.
            bool IsPanel(int a, int b, int c) => IsBehind(a) && IsBehind(b) && IsBehind(c) && Mathf.Abs(Mathf.Repeat((at[a].x + at[b].x + at[c].x) / 3, DoorApart) - DoorApart / 2) < DoorSize / 2 + 0.01f;
            _row = Instantiate(whole);
            for (int part = 0; part < whole.subMeshCount; part++)
            {
                var all = whole.GetTriangles(part);
                var kept = new List<int>();
                for (int i = 0; i < all.Length; i += 3)
                    if (!IsPanel(all[i], all[i + 1], all[i + 2])) kept.AddRange(new[] { all[i], all[i + 1], all[i + 2] });
                _row.SetTriangles(kept, part);
            }
            return _row;
        }

        /// <summary>Eight units side by side, and for all but the first eight, the way up to them.</summary>
        void BuildFloor(int floor)
        {
            bool boxes = !HasRow;
            float low = floor * RowHeight, back = FrontAt + RowDepth - 0.1f;
            void Solid(string name, float x, float y, float z, float wide, float high, float deep, Color color) => Hull(boxes, name, transform, new Vector3(x, low + y, z), new Vector3(wide, high, deep), color);
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * (RowWidth / 2);
                if (!boxes) foreach (var filter in Put("storage_row", transform, new Vector3(x, low, FrontAt + 2.9f), 180).GetComponentsInChildren<MeshFilter>()) filter.sharedMesh = OpenRow();
                Solid("Storage building", side * (RowWidth - Wall / 2), RowHeight / 2, FrontAt + RowDepth / 2, Wall, RowHeight, RowDepth, Block);
                Box("Lamp", transform, new Vector3(x, low + RowHeight - 0.25f, FrontAt - 0.3f), new Vector3(0.5f, 0.1f, 0.2f), new Color(1, 0.85f, 0.6f), false, "Glow");
                AddLamp(transform, new Vector3(x, low + RowHeight - 0.5f, FrontAt - 1.4f), 14, 11, new Color(1, 0.8f, 0.55f));
            }
            Solid("Storage building", 0, RowHeight / 2, back, 2 * RowWidth, RowHeight, Wall, Block);
            Solid("Storage building", 0, (DoorSize + RowHeight) / 2, FrontAt + Wall / 2, 2 * RowWidth, RowHeight - DoorSize, Wall, Block);
            Solid("Roof", 0, RowHeight - 0.1f, FrontAt + RowDepth / 2, 2 * RowWidth, 0.16f, RowDepth, Steel);
            // What's underfoot goes right up to the door, a little over the pavement.
            Box("Sidewalk", transform, new Vector3(0, low + FloorTop - 0.05f, FrontAt + RowDepth / 2), new Vector3(2 * RowWidth - 0.02f, 0.1f, RowDepth - 0.02f), Concrete); // sounds like one underfoot
            for (int i = 0; i <= StorageLot.Doors; i++)
            {
                float x = -RowWidth + i * DoorApart, half = (DoorApart - DoorSize) / 2;
                bool end = i == 0 || i == StorageLot.Doors;
                Solid("Storage building", i == 0 ? x + half / 2 : end ? x - half / 2 : x, DoorSize / 2, FrontAt + Wall / 2, end ? half : 2 * half, DoorSize, Wall, Block);
                if (!end) Box("Wall", transform, new Vector3(x, low + RowHeight / 2 - 0.1f, StorageLot.RoomFrom + RoomHalfDepth), new Vector3(DoorApart - 2 * RoomHalfWidth, RowHeight - 0.2f, StorageLot.RoomDeep), Steel);
            }
            for (int i = 0; i < StorageLot.Doors; i++) BuildDoor(_square * StorageLot.PerSquare + floor * StorageLot.Doors + i);
            if (floor == 0) return;
            foreach (var part in StorageLot.WayUpTo(floor)) BuildWalk(part);
            BuildRails(floor);
        }

        void BuildDoor(int unit)
        {
            float x = StorageLot.DoorX(unit), low = StorageLot.FloorOf(unit) * RowHeight;
            var bay = _bays[unit] = new Bay { Door = MakeDoor(transform, new Vector3(x, low + DoorSize, DoorAt)) };
            bay.Shut = Look.Box("Storage door", transform, new Vector3(x, low + DoorSize / 2, FrontAt + 0.1f), new Vector3(DoorSize, DoorSize, 0.1f), Orange);
            bay.Shut.GetComponent<Renderer>().enabled = false;
            string number = StorageLot.NumberOf(unit).ToString();
            const float apart = 0.3f;
            for (int d = 0; d < number.Length; d++)
            {
                var digit = HouseView.Model("house_number_" + number[d]);
                if (!digit) continue;
                var at = new GameObject("Door number").transform;
                at.SetParent(transform, false);
                at.SetLocalPositionAndRotation(new Vector3(x + (d - (number.Length - 1) / 2f) * apart, low + DoorSize + 0.25f, FrontAt - 0.02f), Quaternion.Euler(0, 180, 0));
                at.localScale = Vector3.one * 2.2f;
                HouseView.AddModel(digit, at, Vector3.zero, Color.white);
            }
        }

        // Upstairs

        /// <summary>A walkway, or a flight of steps with a slope under it to walk on.</summary>
        void BuildWalk(StorageLot.Surface s)
        {
            const float thick = 0.12f;
            float x = (s.X0 + s.X1) / 2, wide = s.X1 - s.X0, deep = s.Z1 - s.Z0;
            if (!s.IsSteps)
            {
                Box("Sidewalk", transform, new Vector3(x, s.Y0 - thick / 2, (s.Z0 + s.Z1) / 2), new Vector3(wide, thick, deep), Steel);
                return;
            }
            float rise = s.Y1 - s.Y0, tilt = Mathf.Atan2(rise, deep) * Mathf.Rad2Deg;
            var turn = Quaternion.Euler(-tilt, 0, 0);
            var slope = Look.Box("Sidewalk", transform, new Vector3(x, (s.Y0 + s.Y1) / 2, (s.Z0 + s.Z1) / 2) - turn * Vector3.up * thick / 2, new Vector3(wide, thick, new Vector2(rise, deep).magnitude), Steel);
            slope.transform.localRotation = turn;
            slope.GetComponent<Renderer>().enabled = false;
            int steps = Mathf.RoundToInt(Mathf.Abs(rise) / 0.17f);
            for (int i = 0; i < steps; i++)
            {
                float z = Mathf.Lerp(s.Z0, s.Z1, (i + 0.5f) / steps);
                Box("Step", transform, new Vector3(x, s.At(z) - 0.03f, z), new Vector3(wide - 0.04f, 0.05f, deep / steps + 0.03f), Steel * 0.9f, false);
            }
            foreach (float side in new[] { s.X0 + 0.03f, s.X1 - 0.03f })
                Look.Box("Stringer", transform, new Vector3(side, (s.Y0 + s.Y1) / 2 - 0.1f, (s.Z0 + s.Z1) / 2), new Vector3(0.05f, 0.2f, new Vector2(rise, deep).magnitude), Steel * 0.7f, collides: false).transform.localRotation = turn;
        }

        readonly List<GameObject> _topRail = new List<GameObject>(); // where the next flight starts, once there is one

        void BuildRails(int floor)
        {
            foreach (var piece in _topRail) Destroy(piece);
            _topRail.Clear();
            var way = StorageLot.WayUpTo(floor).ToArray();
            var (outer, turn, inner, deck) = (way[0], way[1], way[2], way[3]);
            Rail(new Vector3(outer.X0, outer.Y1, outer.Z1), new Vector3(outer.X0, outer.Y0, outer.Z0));
            Rail(new Vector3(turn.X0, turn.Y0, turn.Z1), new Vector3(turn.X0, turn.Y0, turn.Z0));
            Rail(new Vector3(turn.X0, turn.Y0, turn.Z0), new Vector3(turn.X1, turn.Y0, turn.Z0));
            Rail(new Vector3(turn.X1, turn.Y0, turn.Z0), new Vector3(turn.X1, turn.Y0, turn.Z1));
            Rail(new Vector3(inner.X1, inner.Y0, inner.Z0), new Vector3(inner.X1, inner.Y1, inner.Z1));
            Rail(new Vector3(inner.X0, inner.Y0, inner.Z0), new Vector3(inner.X0, inner.Y1, inner.Z1));
            Rail(new Vector3(deck.X0, deck.Y0, deck.Z0), new Vector3(deck.X0, deck.Y0, deck.Z1));
            Rail(new Vector3(deck.X0, deck.Y0, deck.Z1), new Vector3(-RowWidth, deck.Y0, deck.Z1));
            Rail(new Vector3(inner.X1, deck.Y0, deck.Z0), new Vector3(deck.X1, deck.Y0, deck.Z0));
            Rail(new Vector3(deck.X1, deck.Y0, deck.Z0), new Vector3(deck.X1, deck.Y0, deck.Z1));
            Rail(new Vector3(outer.X0, deck.Y0, deck.Z0), new Vector3(outer.X1, deck.Y0, deck.Z0), _topRail);
        }

        /// <summary>Too high to hop, and nothing you can't see through.</summary>
        void Rail(Vector3 from, Vector3 to, List<GameObject> into = null)
        {
            const float high = 1.05f;
            var way = to - from;
            var turn = Quaternion.LookRotation(way);
            GameObject Bar(float up, float thick, float tall, int layer, bool solid)
            {
                var bar = Look.Box("Rail", transform, (from + to) / 2 + Vector3.up * up, new Vector3(thick, tall, way.magnitude), Steel * 0.8f, layer, collides: solid);
                bar.transform.localRotation = turn;
                into?.Add(bar);
                return bar;
            }
            Bar(high / 2, 0.06f, high, Layers.Glass, true).GetComponent<Renderer>().enabled = false;
            Bar(high, 0.05f, 0.05f, Layers.Solid, false);
            Bar(high / 2, 0.03f, 0.03f, Layers.Solid, false);
            int posts = Mathf.Max(1, Mathf.CeilToInt(way.magnitude / 1.6f));
            for (int i = 0; i <= posts; i++)
            {
                var post = Look.Box("Rail", transform, Vector3.Lerp(from, to, i / (float)posts) + Vector3.up * high / 2, new Vector3(0.04f, high, 0.04f), Steel * 0.8f, collides: false);
                into?.Add(post);
            }
        }

        void BuildOutside()
        {
            // By the road, and read from along it.
            var sign = new GameObject("Storage sign").transform;
            sign.SetParent(transform, false);
            sign.SetLocalPositionAndRotation(new Vector3(HalfWidth + 1, 0, Neighborhood.RoadHalf + HouseView.SidewalkWidth + 1.8f), Quaternion.Euler(0, 90, 0));
            bool painted = Put("storage_sign", sign, Vector3.zero);
            foreach (float x in new[] { -1.2f, 1.2f }) Hull(!painted, "Post", sign, new Vector3(x, 1.6f, 0), new Vector3(0.14f, 3.2f, 0.14f), Steel);
            if (!painted) Box("Board", sign, new Vector3(0, 3.6f, 0), new Vector3(3, 1.8f, 0.3f), Orange);
            if (!painted) foreach (var (words, height, tall) in new[] { ("Self", 4.1f, 0.4f), ("Storage", 3.6f, 0.4f), ("No questions", 3.05f, 0.2f) })
                StreetSign.Write(sign, words, 0.16f, 2.6f, tall, new Color(1, 0.95f, 0.85f), (Vector3.back, height), (Vector3.forward, height));
            foreach (int side in new[] { -1, 1 }) AddLamp(sign, new Vector3(0, 3.4f, side * 2.2f), 5, 6, Color.white);

            // At the other end, and flying in over the forecourt. You can see it from most of the street.
            var flag = new Vector3(-HalfWidth - 1, 0, Neighborhood.RoadHalf + HouseView.SidewalkWidth + 1.8f);
            SnekFlag.Raise(transform, flag);
            foreach (int side in new[] { -1, 1 }) AddLamp(transform, flag + new Vector3(SnekFlag.Wide / 2, SnekFlag.Middle - 1, side * 3), 9, 8, new Color(1, 0.95f, 0.85f));

            BuildBoard();

            // Somebody never came back for these.
            float end = Pallet.x;
            if (Put("storage_pallet", transform, Pallet, 6))
                Hull(false, "Pallet", transform, new Vector3(end, 0.3f, FrontAt + 0.8f), new Vector3(1.2f, 0.6f, 1), Cardboard);
            Put("cardboard_box", transform, new Vector3(end - 0.25f, 0.15f, FrontAt + 0.9f), 14);
            Put("cardboard_box_open", transform, new Vector3(end + 0.3f, 0.15f, FrontAt + 0.7f), -20);
        }

        /// <summary>Where the crew board is, about as high as you'd look at it.</summary>
        public Vector3 CrewBoard => transform.TransformPoint(BoardAt + Vector3.up * 1.5f);

        static readonly Vector3 BoardAt = new Vector3(HalfWidth + 1, 0, FrontAt - 5); // on the grass past the paving, clear of the vans

        /// <summary>Two posts and a cork board, facing the paving, until there's a model of its own.</summary>
        void BuildBoard()
        {
            var board = new GameObject("Crew board").transform;
            board.SetParent(transform, false);
            board.SetLocalPositionAndRotation(BoardAt, Quaternion.Euler(0, 270, 0));
            bool made = Put("crew_board", board, Vector3.zero);
            var wood = new Color(0.36f, 0.25f, 0.16f);
            Hull(false, "Solid", board, new Vector3(0, 1.1f, 0), new Vector3(1.6f, 2.2f, 0.2f), wood);
            if (!made)
            {
                foreach (int side in new[] { -1, 1 }) Box("Post", board, new Vector3(side * 0.76f, 1.05f, 0), new Vector3(0.1f, 2.1f, 0.1f), wood, false);
                Box("Frame", board, new Vector3(0, 1.5f, 0), new Vector3(1.44f, 1.02f, 0.05f), wood * 0.8f, false);
                Box("Cork", board, new Vector3(0, 1.5f, 0.03f), new Vector3(1.34f, 0.92f, 0.02f), new Color(0.68f, 0.48f, 0.28f), false);
                Box("Roof", board, new Vector3(0, 2.15f, 0.08f), new Vector3(1.8f, 0.06f, 0.5f), wood * 0.7f, false);
                var paper = new[] { new Color(0.93f, 0.9f, 0.8f), new Color(0.95f, 0.88f, 0.55f), new Color(0.75f, 0.86f, 0.9f) };
                for (int i = 0; i < 9; i++)
                {
                    var card = new Vector3(-0.5f + i % 5 * 0.25f + i * 13 % 7 * 0.008f, 1.68f - i / 5 * 0.36f + i * 5 % 3 * 0.02f, 0.044f);
                    Look.Box("Card", board, card, new Vector3(0.15f, 0.19f, 0.004f), paper[i * 2 % 3], collides: false).transform.localRotation = Quaternion.Euler(0, 0, i * 37 % 13 - 6);
                    Box("Pin", board, card + new Vector3(0, 0.075f, 0.006f), Vector3.one * 0.016f, new Color(0.75f, 0.12f, 0.1f), false);
                }
            }
            else
            {
                for (int i = 0; i < 9; i++)
                    if (Put("crew_card", board, new Vector3(-0.44f + i % 5 * 0.22f + i * 13 % 7 * 0.008f, 1.7f - i / 5 * 0.34f + i * 5 % 3 * 0.02f, 0.032f)) is { } card)
                        card.localRotation = Quaternion.Euler(0, 0, i * 37 % 13 - 6);
            }
            AddLamp(board, new Vector3(0, 2.6f, 1.1f), 4, 5, new Color(1, 0.85f, 0.6f));
        }

        static Transform MakeDoor(Transform parent, Vector3 top)
        {
            var door = new GameObject("Roll-up door").transform;
            door.SetParent(parent, false);
            door.localPosition = top;
            if (Put("storage_door", door, Vector3.zero, 180)) return door;
            Box("Door", door, new Vector3(0, -DoorSize / 2, 0), new Vector3(DoorSize, DoorSize, 0.05f), Orange, false);
            for (float y = 0.2f; y < DoorSize; y += 0.2f) Box("Rib", door, new Vector3(0, -y, 0), new Vector3(DoorSize, 0.025f, 0.07f), Orange * 0.7f, false);
            Box("Handle", door, new Vector3(0, -DoorSize + 0.3f, 0), new Vector3(0.3f, 0.05f, 0.14f), Steel, false);
            return door;
        }

        void AddLamp(Transform parent, Vector3 at, float intensity, float range, Color color) => _lamps.Add(MakeLight(parent, at, intensity, range, color));

        static Light MakeLight(Transform parent, Vector3 at, float intensity, float range, Color color)
        {
            var lamp = new GameObject("Light").AddComponent<Light>();
            lamp.transform.SetParent(parent, false);
            lamp.transform.localPosition = at;
            (lamp.type, lamp.intensity, lamp.range, lamp.color, lamp.shadows) = (LightType.Point, intensity, range, color, LightShadows.None);
            return lamp;
        }

        public void SetLamps(bool on)
        {
            foreach (var lamp in _lamps) lamp.enabled = on;
        }

        // Inside

        /// <summary>The room behind a door, the first time there's a reason to look in it. Everybody's has the same in it, apart from what's theirs.</summary>
        void Furnish(int unit)
        {
            var bay = _bays[unit];
            if (bay.Room) return;
            var room = bay.Room = new GameObject("Unit").transform;
            room.SetParent(transform, false);
            room.localPosition = new Vector3(StorageLot.DoorX(unit), StorageLot.FloorOf(unit) * RowHeight + FloorTop, StorageLot.RoomFrom + RoomHalfDepth);
            const float w = RoomHalfWidth, d = RoomHalfDepth, h = RoomHeight;
            foreach (int side in new[] { -1, 1 })
                for (float z = -d + 0.25f; z < d; z += 0.5f) // corrugated
                    Box("Rib", room, new Vector3(side * (w - 0.01f), h / 2, z), new Vector3(0.04f, h, 0.2f), Steel * 0.9f, false);
            for (float x = -w + 0.2f; x < w; x += 0.5f) Box("Rib", room, new Vector3(x, h / 2, d - 0.01f), new Vector3(0.2f, h, 0.04f), Steel * 0.9f, false);

            var hanging = Put("storage_bulb", room, new Vector3(0, h, 0));
            if (hanging)
            {
                var glass = hanging.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name == "storage_bulb_lamp");
                if (glass) glass.sharedMaterial = Look.Material(new Color(1, 0.85f, 0.6f), "Glow");
            }
            else
            {
                Box("Cord", room, new Vector3(0, h - 0.25f, 0), new Vector3(0.02f, 0.5f, 0.02f), Color.black, false);
                Box("Bulb", room, new Vector3(0, h - 0.55f, 0), new Vector3(0.09f, 0.12f, 0.09f), new Color(1, 0.85f, 0.6f), false, "Glow");
            }
            bay.Bulb = MakeLight(room, new Vector3(0, h - 0.7f, 0), 7, 6, new Color(1, 0.86f, 0.66f));

            foreach (var (side, z) in Shelves)
            {
                var shelf = new GameObject("Shelf").transform;
                shelf.SetParent(room, false);
                shelf.SetLocalPositionAndRotation(OnShelf(side, z, 0, 0), FromWall(side));
                bool made = Put("storage_shelf", shelf, Vector3.zero);
                if (!made) foreach (float y in Boards) Box("Board", shelf, new Vector3(0, y - 0.02f, 0), new Vector3(ShelfWidth, 0.04f, ShelfDepth), Steel * 1.1f, false);
                if (!made) foreach (int x in new[] { -1, 1 })
                    foreach (int deep in new[] { -1, 1 })
                        Box("Post", shelf, new Vector3(x * (ShelfWidth / 2 - 0.02f), 1, deep * (ShelfDepth / 2 - 0.02f)), new Vector3(0.04f, 2, 0.04f), Steel * 0.6f, false);
                // To bump into, without getting in the way of pointing at what's on it.
                Look.Box("Solid", shelf, Vector3.up, new Vector3(ShelfWidth, 2, ShelfDepth), Steel, Layers.Glass).GetComponent<Renderer>().enabled = false;
            }

            // The workbench, with a board over it to hang the saws on.
            var bench = bay.Bench = new GameObject("Workbench").transform;
            bench.SetParent(room, false);
            bench.SetLocalPositionAndRotation(new Vector3(-(w - BenchDepth / 2 - 0.05f), 0, -0.35f), FromWall(-1));
            var plank = new Color(0.5f, 0.36f, 0.22f);
            bool benched = Put("workbench", bench, Vector3.zero), pegged = Put("pegboard", bench, new Vector3(0, 1.6f, -BenchDepth / 2 + PegsOut - 0.06f)), lit = Put("work_light", bench, new Vector3(0, 2.58f, 0.05f));
            if (benched) Look.Box("Solid", bench, Vector3.up * BenchHeight / 2, new Vector3(1.8f, BenchHeight, BenchDepth), plank).GetComponent<Renderer>().enabled = false;
            else Box("Top", bench, new Vector3(0, BenchHeight - 0.04f, 0), new Vector3(1.8f, 0.08f, BenchDepth), plank);
            if (!benched) Box("Low shelf", bench, new Vector3(0, 0.25f, 0), new Vector3(1.7f, 0.04f, BenchDepth - 0.1f), plank * 0.8f);
            foreach (int x in new[] { -1, 1 })
                foreach (int deep in new[] { -1, 1 })
                    if (!benched) Box("Leg", bench, new Vector3(x * 0.84f, BenchHeight / 2 - 0.04f, deep * (BenchDepth / 2 - 0.05f)), new Vector3(0.09f, BenchHeight - 0.08f, 0.09f), plank * 0.8f);
            if (!pegged) Box("Pegboard", bench, new Vector3(0, 1.6f, -BenchDepth / 2 + PegsOut), new Vector3(1.8f, 0.95f, 0.03f), new Color(0.62f, 0.47f, 0.3f), false);
            // Hung up between jobs.
            if (Put("toolbelt", bench, new Vector3(-0.69f, 1.86f, -BenchDepth / 2 + PegsOut + 0.065f)) is { } belt)
            {
                // It's made to go around somebody. Off them it hangs flat, from a peg, in the corner the saws don't reach. (Issue 116)
                belt.localScale = new Vector3(0.8f, 1, 0.32f);
                foreach (int x in new[] { -1, 1 }) Box("Peg", bench, new Vector3(-0.69f + x * 0.09f, 1.9f, -BenchDepth / 2 + PegsOut + 0.03f), new Vector3(0.015f, 0.015f, 0.1f), Steel, false);
            }
            foreach (float x in new[] { -0.6f, 0.6f }) if (!lit) Box("Cord", bench, new Vector3(x, 2.35f, 0.05f), new Vector3(0.015f, 0.5f, 0.015f), Color.black, false);
            if (!lit) Box("Work light", bench, new Vector3(0, 2.1f, 0.05f), new Vector3(1.3f, 0.05f, 0.1f), new Color(1, 0.92f, 0.75f), false, "Glow");

            var phone = new GameObject("Payphone").transform;
            phone.SetParent(room, false);
            phone.localPosition = new Vector3(w - 0.1f, 1.45f, -d + 0.9f);
            phone.localRotation = FromWall(1);
            bay.Phone = phone;
            Put("phone_book_chained", phone, new Vector3(0, -0.355f, -0.1f));
            if (Put("payphone", phone, new Vector3(0, 0, -0.1f))) return;
            Box("Case", phone, Vector3.zero, new Vector3(0.4f, 0.7f, 0.2f), new Color(0.12f, 0.13f, 0.16f), false);
            Box("Plate", phone, new Vector3(0.06f, 0.02f, 0.105f), new Vector3(0.22f, 0.5f, 0.01f), Steel * 1.3f, false);
            for (int i = 0; i < 12; i++) Box("Key", phone, new Vector3(0.12f - i % 3 * 0.055f, 0.12f - i / 3 * 0.055f, 0.115f), new Vector3(0.04f, 0.04f, 0.015f), new Color(0.2f, 0.2f, 0.22f), false);
            Box("Receiver", phone, new Vector3(-0.13f, 0.06f, 0.13f), new Vector3(0.06f, 0.3f, 0.06f), Color.black, false);
        }

        static Quaternion FromWall(float side) => Quaternion.Euler(0, side > 0 ? 270 : 90, 0);

        static Vector3 OnShelf(float side, float z, float y, float along) =>
            new Vector3(side * (RoomHalfWidth - ShelfDepth / 2 - 0.05f), y, z) + FromWall(side) * new Vector3(along, 0, 0);

        /// <summary>Puts what's in your storage on the shelves.</summary>
        public void Stock(Purse purse)
        {
            Furnish(Mine);
            Stock(My, purse);
        }

        /// <summary>The good stuff first, and what doesn't fit on the shelves on the floor.</summary>
        void Stock(Bay bay, Purse purse)
        {
            if (bay.Things) Destroy(bay.Things.gameObject);
            var things = bay.Things = new GameObject("Things").transform;
            things.SetParent(bay.Room, false);

            // Eye level first.
            var spots = new List<(float side, float z, float y, float from)>();
            foreach (float y in new[] { Boards[2], Boards[1], Boards[3], Boards[0] })
                foreach (var (side, z) in Shelves) spots.Add((side, z, y, -ShelfWidth / 2 + 0.06f));
            const float widest = 0.85f; // between the shelves
            float floorX = -widest, floorZ = RoomHalfDepth - 0.1f, deepest = 0;
            int pieces = 0;
            foreach (var (id, count) in purse.Storage.OrderByDescending(s => Shop.WorthOf(s.Key)).Select(s => (s.Key, s.Value)))
            {
                var kind = Catalog.Find(id);
                if (kind == null || kind.Flat || kind.OnWindow || kind.Box.Y > 2.2f || kind.OnWall && kind.Box.Z > 0.5f || // too tall, or it'd poke somebody's eye out
                     !HouseView.Model(kind.Model))
                {
                    pieces += count;
                    continue;
                }
                bool leans = kind.OnWall && kind.Box.Y > 0.3f;
                float wide = kind.Box.X, depth = leans ? 0.3f : kind.Box.Z;
                for (int n = 0; n < Mathf.Min(count, MostOfEach); n++)
                {
                    int spot = leans || depth > ShelfDepth || kind.Box.Y > 0.5f ? -1 : spots.FindIndex(s => s.from + wide + 0.04f < ShelfWidth / 2);
                    Vector3 at;
                    Quaternion turn;
                    if (spot >= 0)
                    {
                        var (side, z, y, from) = spots[spot];
                        (at, turn) = (OnShelf(side, z, y, from + wide / 2), FromWall(side));
                        spots[spot] = (side, z, y, from + wide + 0.08f);
                    }
                    else
                    {
                        // Rows along the back, coming forward.
                        if (floorX + wide > widest) (floorX, floorZ, deepest) = (-widest, floorZ - deepest - 0.1f, 0);
                        if (floorZ - depth < 0.5f || floorX + wide > widest) break; // leave room to stand
                        at = new Vector3(floorX + wide / 2, leans ? kind.Box.Y / 2 + 0.04f : 0, floorZ - depth / 2);
                        turn = Quaternion.Euler(leans ? -12 : 0, 180, 0);
                        floorX += wide + 0.1f;
                        deepest = Mathf.Max(deepest, depth);
                    }
                    var thing = AddThing(things, id, count, at, turn);
                    var copy = HouseView.AddProp(kind.Model, thing, Layers.Touchable);
                    if (kind.IsLoot && kind.OnWall) HouseView.HangArt(copy, id, n);
                }
            }

            LayOutTools(bay, purse);

            // Walls, floors and the rest come flat-packed.
            for (int i = 0; i < Mathf.Min(MostBoxes, (pieces + PiecesToABox - 1) / PiecesToABox); i++)
            {
                var box = AddThing(things, null, pieces, new Vector3(-RoomHalfWidth + 0.3f, i % 3 * 0.4f, -1.95f + i / 3 * 0.45f), Quaternion.Euler(0, i * 37 % 9 - 4, 0));
                bool taped = Put("cardboard_box", box, Vector3.zero);
                Look.Box("Cardboard box", box, new Vector3(0, 0.2f, 0), new Vector3(0.5f, 0.39f, 0.4f), Cardboard, Layers.Touchable).GetComponent<Renderer>().enabled = !taped;
                if (!taped) Box("Tape", box, new Vector3(0, 0.395f, 0), new Vector3(0.5f, 0.005f, 0.06f), Cardboard * 1.3f, false);
            }
            Physics.SyncTransforms();
        }

        /// <summary>What's staying lies at the back of the bench or hangs over it. What's coming along is lined up in front.</summary>
        void LayOutTools(Bay bay, Purse purse)
        {
            var bench = bay.Bench;
            void Put(string id, Vector3 at, Quaternion turn)
            {
                var spot = new GameObject("Tool").transform;
                spot.SetParent(bay.Things, false);
                spot.SetPositionAndRotation(bench.TransformPoint(at), bench.rotation * turn);
                foreach (var part in RobberBody.AddTool(id, spot).GetComponentsInChildren<Transform>()) part.gameObject.layer = 0;
            }
            int spare = Toolbelt.Count(purse.Bench, Toolbelt.Brick);
            for (int i = 0; i < spare; i++) // stacked four wide
                Put(Toolbelt.Brick, new Vector3(-0.72f + i % 4 * 0.235f, BenchHeight + 0.035f + i / 4 * 0.068f, -0.2f), Quaternion.Euler(0, i * 37 % 7 - 3, 0));
            for (int i = 0; i < Mathf.Min(Toolbelt.Count(purse.Bench, Toolbelt.Saw), 6); i++)
                Put(Toolbelt.Saw, new Vector3(i % 2 == 0 ? 0.08f : 0.83f, 1.9f - i / 2 * 0.28f, -BenchDepth / 2 + PegsOut + 0.04f), Quaternion.identity);

            // The rest goes on the low shelf, in a row, with what's packed up on the bench.
            // The bench's model has a case, cans, and a toolbox on that shelf already, so they lie along the front of it, clear of those
            // and of the legs, and in piles. up is how far above what it's on, high how much each one adds, and off where its middle is. (Issue 115)
            const float shelf = 0.16f, front = 0.19f;
            var flat = Quaternion.Euler(90, 0, 0);
            var others = new[]
            {
                (id: Toolbelt.Cutters, at: new Vector3(-0.36f, shelf, front), off: 0.045f, up: 0.012f, high: 0.021f, most: 4, turn: flat),
                (id: Toolbelt.Picks, at: new Vector3(-0.06f, shelf, front), off: 0.025f, up: 0.012f, high: 0.021f, most: 4, turn: flat),
                (id: Toolbelt.Doorstop, at: new Vector3(0.16f, shelf, front), off: 0, up: 0.036f, high: 0.071f, most: 2, turn: flat),
                (id: Toolbelt.Mask, at: new Vector3(0.62f, shelf, 0.12f), off: 0, up: 0.116f, high: 0, most: 1, turn: Quaternion.identity),
                (id: Toolbelt.Steak, at: new Vector3(0.36f, shelf, front), off: 0, up: 0.016f, high: 0.038f, most: 4, turn: Quaternion.identity),
            };
            for (int t = 0; t < others.Length; t++)
            {
                var (id, at, off, up, high, most, turn) = others[t];
                var lengthwise = turn == flat ? Quaternion.Euler(0, 90, 0) : Quaternion.identity; // the long ones lie the long way
                for (int i = 0; i < Mathf.Min(Toolbelt.Count(purse.Bench, id), most); i++)
                    Put(id, at + new Vector3(-off, up + i * high, 0), Quaternion.Euler(0, i * 23 % 7 - 3, 0) * lengthwise * turn);
                for (int i = 0; i < Toolbelt.Count(purse.Belt, id); i++)
                    Put(id, id == Toolbelt.Mask ? new Vector3(0.36f + i * 0.04f, BenchHeight + up, -0.22f) : id == Toolbelt.Steak ? new Vector3(0.68f, BenchHeight + up + i * high, -0.19f)
                        : new Vector3(-0.1f + t * 0.16f + i * 0.04f, BenchHeight + up + i * 0.02f, 0.02f), turn); // the big ones behind the rest
            }
            for (int i = 0; i < Mathf.Min(Toolbelt.Count(purse.Bench, Toolbelt.Plank), 4); i++)
                Put(Toolbelt.Plank, new Vector3(1.08f, 0.52f, -0.2f + i * 0.045f), Quaternion.Euler(-6, 0, 0)); // leaning on the wall at the end
            for (int i = 0; i < Toolbelt.Count(purse.Belt, Toolbelt.Plank); i++)
                Put(Toolbelt.Plank, new Vector3(0, BenchHeight + 0.03f + i * 0.04f, -0.06f), Quaternion.Euler(90, 90, 0));

            float along = -0.75f;
            Put(Toolbelt.Crowbar, new Vector3(along + 0.35f, BenchHeight + 0.02f, 0.2f), Quaternion.Euler(0, 0, 90));
            along += 0.95f;
            for (int i = 0; i < Toolbelt.Count(purse.Belt, Toolbelt.Brick); i++)
                Put(Toolbelt.Brick, new Vector3(along + i % 3 * 0.13f, BenchHeight + 0.035f + i / 3 * 0.068f, 0.18f), Quaternion.Euler(0, 90, 0));
            for (int i = 0; i < Toolbelt.Count(purse.Belt, Toolbelt.Saw); i++)
                Put(Toolbelt.Saw, new Vector3(0.85f, BenchHeight + 0.015f + i * 0.03f, 0.02f + i * 0.04f), Quaternion.Euler(90, 0, 0));
        }

        Transform AddThing(Transform things, string id, int count, Vector3 at, Quaternion turn)
        {
            var thing = new GameObject(id ?? "Building supplies").AddComponent<Stored>();
            thing.transform.SetParent(things, false);
            thing.transform.SetLocalPositionAndRotation(at, turn);
            thing.Label = id == null ? "Building supplies" : Shop.NameOf(id) + (count > 1 ? $"  x{count}" : ""); // how many there are in here, not which one this is
            thing.Detail = id == null ? count + (count == 1 ? " piece" : " pieces") : $"The man on the phone pays ${Shop.WorthOf(id):n0}";
            return thing.transform;
        }

        /// <summary>Something in storage, to look at.</summary>
        public sealed class Stored : MonoBehaviour
        {
            public string Label, Detail;
        }

        /// <summary>Rolls your door up or down.</summary>
        public void Roll(bool up)
        {
            if (IsMine) Roll(Mine, up);
        }

        void Roll(int unit, bool up)
        {
            var bay = _bays[unit];
            if (bay.Opens == up) return;
            if (up) Furnish(unit);
            bay.Opens = up;
            Sounds.Play(up ? "storage_door_up" : "storage_door_down", transform.TransformPoint(new Vector3(StorageLot.DoorX(unit), StorageLot.FloorOf(unit) * RowHeight + 1, FrontAt)));
        }

        /// <summary>Whose doors are up besides yours, as the server has it. Everybody else's here are down.</summary>
        public void Hear(ICollection<int> up)
        {
            foreach (int unit in _bays.Keys) if (unit != Mine) Roll(unit, up.Contains(unit));
        }

        /// <summary>Whether there's something else on somebody's shelves than what's shown.</summary>
        public bool IsStale(int unit, int stock) => _bays.TryGetValue(unit, out var bay) && bay.Stock != stock;

        public void Stock(int unit, string best, int stock)
        {
            if (unit == Mine || !_bays.TryGetValue(unit, out var bay)) return;
            var purse = new Purse();
            purse.ReadStorage(best ?? "");
            Furnish(unit);
            Stock(bay, purse);
            bay.Stock = stock;
        }

        /// <summary>You're in yours, so the light's on whether the door's up or not.</summary>
        public bool AreIn { get; set; }

        void Update()
        {
            foreach (var (unit, bay) in _bays)
            {
                float to = bay.Opens ? 1 : 0;
                bool mine = unit == Mine;
                if (bay.Up != to)
                {
                    bay.Up = Mathf.MoveTowards(bay.Up, to, Time.deltaTime / RollTime);
                    bay.Door.localScale = new Vector3(1, Mathf.Lerp(1, RolledUp, bay.Up), 1);
                }
                // Nothing but the door's in your way, and there's something in it for everybody else that they can see through.
                bool open = bay.Up > 0.75f;
                if (bay.Shut.activeSelf != !(mine && open)) bay.Shut.SetActive(!(mine && open));
                int layer = open ? Layers.Glass : Layers.Solid;
                if (bay.Shut.layer != layer) bay.Shut.layer = layer;
                if (!bay.Room) continue;
                bool shown = bay.Up > 0 || mine && AreIn;
                if (bay.Room.gameObject.activeSelf != shown) bay.Room.gameObject.SetActive(shown);
            }
        }
    }
}
