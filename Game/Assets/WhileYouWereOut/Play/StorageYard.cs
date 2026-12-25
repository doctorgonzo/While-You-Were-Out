using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The self-storage lot past the west end of the street, and the inside of your own unit. The unit is bigger
    /// than the space behind its door, so it's really a room far below the street.
    /// </summary>
    public sealed class StorageYard : MonoBehaviour
    {
        public const float HalfWidth = StorageLot.PavedHalf, FrontAt = StorageLot.FrontAt; // how wide the forecourt is, and where the doors are
        const float RowWidth = StorageLot.RowHalf, RowDepth = StorageLot.RowDepth, RowHeight = StorageLot.RowHeight, DoorSize = 2.6f, DoorApart = 3, RollTime = 0.7f;
        const float Down = -40, RoomHalfWidth = 2.5f, RoomHalfDepth = 3, RoomHeight = 3;
        const float ShelfWidth = 2, ShelfDepth = 0.5f, RolledUp = 0.08f, HalfOpen = 0.5f;
        const int MostOfEach = 4, PiecesToABox = 25, MostBoxes = 6;

        static readonly float[] Boards = { 0.12f, 0.68f, 1.24f, 1.8f };
        static readonly (float side, float z)[] Shelves = { (-1, 1.9f), (1, 1.9f), (1, -0.3f) };
        static readonly Color Orange = new Color(0.85f, 0.36f, 0.08f), Steel = new Color(0.45f, 0.47f, 0.5f), Concrete = new Color(0.42f, 0.42f, 0.4f),
            Cardboard = new Color(0.6f, 0.45f, 0.28f), Block = new Color(0.55f, 0.54f, 0.5f);

        readonly List<Transform> _doors = new List<Transform>();
        readonly List<Light> _lamps = new List<Light>();
        Transform _room, _things, _bench;
        Light _bulb;
        int _mine;

        /// <summary>Where the things nobody came back for are, from the middle of the lot. It's just off the pavement.</summary>
        public static readonly Vector3 Pallet = new Vector3(RowWidth + 1, 0, FrontAt + 0.8f);

        /// <summary>Which of the doors is yours, from 1.</summary>
        public int Number => _mine + 1;

        /// <summary>Just outside your door, and just inside it.</summary>
        public Vector3 Outside => transform.localPosition + new Vector3(DoorX(_mine), 0, FrontAt - 1.2f);
        public Vector3 Inside => transform.localPosition + _room.localPosition + new Vector3(0, 0.02f, -RoomHalfDepth + 0.9f);
        public Transform PhoneBody { get; private set; }
        public Vector3 Phone => _room.position + new Vector3(RoomHalfWidth - 0.1f, 1.45f, -RoomHalfDepth + 0.9f);
        public Vector3 Bench => _bench.position + Vector3.up * BenchHeight;
        const float BenchHeight = 0.9f, BenchDepth = 0.6f, PegsOut = 0.09f; // clear of the ribs on the wall
        public bool IsOpening { get; private set; }

        /// <summary>At is the middle of the lot, along the road.</summary>
        public static StorageYard Build(Transform street, float at, int myLot)
        {
            var yard = new GameObject("Storage").AddComponent<StorageYard>();
            yard.transform.SetParent(street, false);
            yard.transform.localPosition = new Vector3(at, 0, 0);
            yard._mine = StorageLot.DoorOf(myLot) - 1;
            yard.BuildOutside();
            yard.BuildRoom();
            return yard;
        }

        static float DoorX(int door) => (door < 4 ? -1 : 1) * (RowWidth / 2) + (door % 4 - 1.5f) * DoorApart;

        /// <summary>The paved part, where vans can go.</summary>
        public bool IsPaved(Vector3 p) => Mathf.Abs(p.x - transform.localPosition.x) < HalfWidth && p.z > 0 && p.z < FrontAt - 0.4f;

        public bool Contains(Vector3 p) => StorageLot.Contains(p.x, p.z);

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

        static bool HasRow => HouseView.Model("storage_row");
        static float DoorAt => FrontAt + (HasRow ? 0.1f : -0.04f); // in the middle of the wall, on the real one

        void BuildOutside()
        {
            bool boxes = !HasRow;
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * (RowWidth / 2);
                Put("storage_row", transform, new Vector3(x, 0, FrontAt + 2.9f), 180);
                Hull(boxes, "Storage building", transform, new Vector3(x, RowHeight / 2 - 0.1f, FrontAt + RowDepth / 2), new Vector3(RowWidth, RowHeight, RowDepth), Block);
                if (boxes) Box("Roof", transform, new Vector3(x, RowHeight - 0.05f, FrontAt + RowDepth / 2 - 0.2f), new Vector3(RowWidth + 0.2f, 0.14f, RowDepth + 0.6f), Steel);
                Box("Lamp", transform, new Vector3(x, RowHeight - 0.25f, FrontAt - 0.3f), new Vector3(0.5f, 0.1f, 0.2f), new Color(1, 0.85f, 0.6f), false, "Glow");
                AddLamp(transform, new Vector3(x, RowHeight - 0.5f, FrontAt - 1.4f), 14, 11, new Color(1, 0.8f, 0.55f));
            }
            for (int i = 0; i < StorageLot.Doors; i++)
            {
                float x = DoorX(i);
                if (boxes) Box("Opening", transform, new Vector3(x, DoorSize / 2, FrontAt - 0.005f), new Vector3(DoorSize, DoorSize, 0.02f), new Color(0.02f, 0.02f, 0.025f), false);
                _doors.Add(MakeDoor(transform, new Vector3(x, DoorSize, DoorAt)));
                if (i == _mine) LeaveOpen(x);
                var digit = HouseView.Model("house_number_" + (i + 1));
                if (!digit) continue;
                var number = new GameObject("Door number").transform;
                number.SetParent(transform, false);
                number.SetLocalPositionAndRotation(new Vector3(x, DoorSize + 0.25f, FrontAt - 0.02f), Quaternion.Euler(0, 180, 0));
                number.localScale = Vector3.one * 2.2f;
                HouseView.AddModel(digit, number, Vector3.zero, Color.white);
            }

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

        /// <summary>Yours is the one that's half open with the light on. Everyone sees their own like that, and nobody else's.</summary>
        void LeaveOpen(float x)
        {
            _doors[_mine].localScale = new Vector3(1, HalfOpen, 1);
            float back = HasRow ? FrontAt + 0.135f : FrontAt - 0.01f;
            Box("Light inside", transform, new Vector3(x, DoorSize / 2, back), new Vector3(DoorSize - 0.04f, DoorSize, 0.02f), new Color(0.42f, 0.3f, 0.16f), false, "Glow");
            // A few things, against the light.
            foreach (var (at, wide, high) in new[] { (-0.85f, 0.6f, 0.5f), (-0.8f, 0.42f, 0.85f), (0.35f, 0.5f, 0.38f), (0.95f, 0.36f, 1.1f) })
                Box("Shape inside", transform, new Vector3(x + at, high / 2, back - 0.01f), new Vector3(wide, high, 0.01f), new Color(0.1f, 0.07f, 0.05f), false);
            MakeLight(transform, new Vector3(x, 0.7f, FrontAt - 0.7f), 5, 4.5f, new Color(1, 0.8f, 0.5f));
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

        void BuildRoom()
        {
            _room = new GameObject("Your unit").transform;
            _room.SetParent(transform, false);
            _room.localPosition = new Vector3(0, Down, FrontAt);
            const float w = RoomHalfWidth, d = RoomHalfDepth, h = RoomHeight, thick = 0.2f;
            bool boxes = !Put("storage_unit", _room, Vector3.zero, 180);
            Hull(boxes, "Sidewalk", _room, new Vector3(0, -thick / 2, 0), new Vector3(w * 2 + 1, thick, d * 2 + 1), Concrete); // sounds like one underfoot
            Hull(boxes, "Ceiling", _room, new Vector3(0, h + thick / 2, 0), new Vector3(w * 2 + 1, thick, d * 2 + 1), Steel * 0.8f);
            foreach (int side in new[] { -1, 1 })
            {
                Hull(boxes, "Wall", _room, new Vector3(side * (w + thick / 2), h / 2, 0), new Vector3(thick, h, d * 2 + 1), Steel);
                Hull(boxes, "Wall", _room, new Vector3(0, h / 2, side * (d + thick / 2)), new Vector3(w * 2 + 1, h, thick), Steel);
                for (float z = -d + 0.25f; boxes && z < d; z += 0.5f) // corrugated
                    Box("Rib", _room, new Vector3(side * (w - 0.01f), h / 2, z), new Vector3(0.04f, h, 0.2f), Steel * 0.9f, false);
            }
            for (float x = -w + 0.25f; boxes && x < w; x += 0.5f) Box("Rib", _room, new Vector3(x, h / 2, d - 0.01f), new Vector3(0.2f, h, 0.04f), Steel * 0.9f, false);
            MakeDoor(_room, new Vector3(0, DoorSize, boxes ? -d + 0.05f : -d - 0.1f)).localRotation = Quaternion.Euler(0, 180, 0);

            var hanging = Put("storage_bulb", _room, new Vector3(0, h, 0));
            if (hanging)
            {
                var glass = hanging.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name == "storage_bulb_lamp");
                if (glass) glass.sharedMaterial = Look.Material(new Color(1, 0.85f, 0.6f), "Glow");
            }
            else
            {
                Box("Cord", _room, new Vector3(0, h - 0.25f, 0), new Vector3(0.02f, 0.5f, 0.02f), Color.black, false);
                Box("Bulb", _room, new Vector3(0, h - 0.55f, 0), new Vector3(0.09f, 0.12f, 0.09f), new Color(1, 0.85f, 0.6f), false, "Glow");
            }
            _bulb = MakeLight(_room, new Vector3(0, h - 0.7f, 0), 7, 9, new Color(1, 0.86f, 0.66f));
            _bulb.enabled = false;

            foreach (var (side, z) in Shelves)
            {
                var shelf = new GameObject("Shelf").transform;
                shelf.SetParent(_room, false);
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
            _bench = new GameObject("Workbench").transform;
            _bench.SetParent(_room, false);
            _bench.SetLocalPositionAndRotation(new Vector3(-(w - BenchDepth / 2 - 0.05f), 0, -0.35f), FromWall(-1));
            var plank = new Color(0.5f, 0.36f, 0.22f);
            bool benched = Put("workbench", _bench, Vector3.zero), pegged = Put("pegboard", _bench, new Vector3(0, 1.6f, -BenchDepth / 2 + PegsOut - 0.06f)), lit = Put("work_light", _bench, new Vector3(0, 2.58f, 0.05f));
            if (benched) Look.Box("Solid", _bench, Vector3.up * BenchHeight / 2, new Vector3(1.8f, BenchHeight, BenchDepth), plank).GetComponent<Renderer>().enabled = false;
            else Box("Top", _bench, new Vector3(0, BenchHeight - 0.04f, 0), new Vector3(1.8f, 0.08f, BenchDepth), plank);
            if (!benched) Box("Low shelf", _bench, new Vector3(0, 0.25f, 0), new Vector3(1.7f, 0.04f, BenchDepth - 0.1f), plank * 0.8f);
            foreach (int x in new[] { -1, 1 })
                foreach (int deep in new[] { -1, 1 })
                    if (!benched) Box("Leg", _bench, new Vector3(x * 0.84f, BenchHeight / 2 - 0.04f, deep * (BenchDepth / 2 - 0.05f)), new Vector3(0.09f, BenchHeight - 0.08f, 0.09f), plank * 0.8f);
            if (!pegged) Box("Pegboard", _bench, new Vector3(0, 1.6f, -BenchDepth / 2 + PegsOut), new Vector3(1.8f, 0.95f, 0.03f), new Color(0.62f, 0.47f, 0.3f), false);
            // Hung up between jobs.
            if (Put("toolbelt", _bench, new Vector3(-0.69f, 1.86f, -BenchDepth / 2 + PegsOut + 0.065f)) is { } belt)
            {
                // It's made to go around somebody. Off them it hangs flat, from a peg, in the corner the saws don't reach. (Issue 116)
                belt.localScale = new Vector3(0.8f, 1, 0.32f);
                foreach (int x in new[] { -1, 1 }) Box("Peg", _bench, new Vector3(-0.69f + x * 0.09f, 1.9f, -BenchDepth / 2 + PegsOut + 0.03f), new Vector3(0.015f, 0.015f, 0.1f), Steel, false);
            }
            foreach (float x in new[] { -0.6f, 0.6f }) if (!lit) Box("Cord", _bench, new Vector3(x, 2.35f, 0.05f), new Vector3(0.015f, 0.5f, 0.015f), Color.black, false);
            if (!lit) Box("Work light", _bench, new Vector3(0, 2.1f, 0.05f), new Vector3(1.3f, 0.05f, 0.1f), new Color(1, 0.92f, 0.75f), false, "Glow");

            var phone = new GameObject("Payphone").transform;
            phone.SetParent(_room, false);
            phone.position = Phone;
            phone.localRotation = FromWall(1);
            PhoneBody = phone;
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

        /// <summary>Puts what's in storage on the shelves, the good stuff first, and what doesn't fit there on the floor.</summary>
        public void Stock(Purse purse)
        {
            if (_things) Destroy(_things.gameObject);
            _things = new GameObject("Things").transform;
            _things.SetParent(_room, false);

            // Eye level first.
            var spots = new List<(float side, float z, float y, float from)>();
            foreach (float y in new[] { Boards[2], Boards[1], Boards[3], Boards[0] })
                foreach (var (side, z) in Shelves) spots.Add((side, z, y, -ShelfWidth / 2 + 0.06f));
            const float widest = 1.75f;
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
                        if (floorZ - depth < -0.4f || floorX + wide > widest) break; // leave room to stand
                        at = new Vector3(floorX + wide / 2, leans ? kind.Box.Y / 2 + 0.04f : 0, floorZ - depth / 2);
                        turn = Quaternion.Euler(leans ? -12 : 0, 180, 0);
                        floorX += wide + 0.1f;
                        deepest = Mathf.Max(deepest, depth);
                    }
                    var thing = AddThing(id, count, at, turn);
                    var copy = HouseView.AddProp(kind.Model, thing, Layers.Touchable);
                    if (kind.IsLoot && kind.OnWall) HouseView.HangArt(copy, id, n);
                }
            }

            LayOutTools(purse);

            // Walls, floors and the rest come flat-packed.
            for (int i = 0; i < Mathf.Min(MostBoxes, (pieces + PiecesToABox - 1) / PiecesToABox); i++)
            {
                var box = AddThing(null, pieces, new Vector3(-2.15f + i / 3 * 0.55f, i % 3 * 0.4f, -2.3f), Quaternion.Euler(0, i * 37 % 9 - 4, 0));
                bool taped = Put("cardboard_box", box, Vector3.zero);
                Look.Box("Cardboard box", box, new Vector3(0, 0.2f, 0), new Vector3(0.5f, 0.39f, 0.4f), Cardboard, Layers.Touchable).GetComponent<Renderer>().enabled = !taped;
                if (!taped) Box("Tape", box, new Vector3(0, 0.395f, 0), new Vector3(0.5f, 0.005f, 0.06f), Cardboard * 1.3f, false);
            }
            Physics.SyncTransforms();
        }

        /// <summary>What's staying lies at the back of the bench or hangs over it. What's coming along is lined up in front.</summary>
        void LayOutTools(Purse purse)
        {
            void Put(string id, Vector3 at, Quaternion turn)
            {
                var spot = new GameObject("Tool").transform;
                spot.SetParent(_things, false);
                spot.SetPositionAndRotation(_bench.TransformPoint(at), _bench.rotation * turn);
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

        Transform AddThing(string id, int count, Vector3 at, Quaternion turn)
        {
            var thing = new GameObject(id ?? "Building supplies").AddComponent<Stored>();
            thing.transform.SetParent(_things, false);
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

        /// <summary>Rolls your door up or down, then does what's next.</summary>
        public void Roll(bool up, System.Action then = null)
        {
            Sounds.Play(up ? "storage_door_up" : "storage_door_down", transform.TransformPoint(new Vector3(DoorX(_mine), 1, FrontAt)));
            StartCoroutine(Rolling(up, then));
        }

        System.Collections.IEnumerator Rolling(bool up, System.Action then)
        {
            IsOpening = true;
            for (float t = 0; t < 1; t += Time.deltaTime / RollTime)
            {
                _doors[_mine].localScale = new Vector3(1, Mathf.Lerp(up ? HalfOpen : RolledUp, up ? RolledUp : HalfOpen, t), 1);
                yield return null;
            }
            _doors[_mine].localScale = new Vector3(1, up ? RolledUp : HalfOpen, 1);
            IsOpening = false;
            then?.Invoke();
        }

        public void SetBulb(bool on) => _bulb.enabled = on;
    }
}
