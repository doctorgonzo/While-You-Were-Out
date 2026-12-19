using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The prototype's one hard-coded house. North is +Z; the street is to the south.
    ///
    ///   z13 +-------------+----------------+
    ///       | study       | vault room     |
    ///       |             | pit pit        |
    ///   z10 |             +  -  -  +-------+
    ///       |             | hall   | utility
    ///   z8  +-------------+        |       |
    ///       | living room          +-------+ z7
    ///       |            PLATE     | bedroom
    ///       |             |        |       |
    ///       |             | ~  ~   |       |   ~ electric floor, live once the plate is stepped on
    ///   z3  +-------------+-DOOR---+-------+
    ///       x3            x8       x10     x13
    /// </summary>
    public static class DemoHouse
    {
        public static HouseLayout Create()
        {
            var h = new HouseLayout { MinX = 3, MinZ = 3, MaxX = 13, MaxZ = 13 };

            h.Pits.Add(new Tile(8, 10));
            h.Pits.Add(new Tile(9, 10));
            for (int x = h.MinX; x < h.MaxX; x++)
                for (int z = h.MinZ; z < h.MaxZ; z++)
                    if (!h.Pits.Contains(new Tile(x, z)))
                        h.Floors.Add(new Tile(x, z));

            h.Plates.Add(new Tile(8, 6));
            h.ElectricFloors.Add(new Tile(8, 4));
            h.ElectricFloors.Add(new Tile(9, 4));

            // Outside walls
            Row(h, 3, 3, 13, (4, EdgeKind.Window), (6, EdgeKind.Window), (8, EdgeKind.FrontDoor), (11, EdgeKind.Window));
            Row(h, 13, 3, 13, (5, EdgeKind.Window));
            Column(h, 3, 3, 13, (5, EdgeKind.Window), (10, EdgeKind.Window));
            Column(h, 13, 3, 13, (3, EdgeKind.Window));

            // Inside walls
            Column(h, 8, 3, 13, (6, EdgeKind.Doorway), (8, EdgeKind.Doorway));
            Column(h, 10, 3, 10, (5, EdgeKind.Doorway), (8, EdgeKind.Doorway));
            Row(h, 8, 3, 8);
            Row(h, 7, 10, 13);
            Row(h, 10, 10, 13);

            // Furniture and loot face +Z at yaw 0, and turn clockwise seen from above.
            Furnish(h, "Couch", "couch", 5.5f, 4.9f, 0, 2f, 0.86f, 0.9f);
            Furnish(h, "Armchair", "armchair", 3.75f, 6.35f, 90, 0.9f, 0.86f, 0.9f);
            Furnish(h, "Coffee table", "coffee_table", 5.5f, 5.95f, 0, 1.1f, 0.42f, 0.6f);
            Furnish(h, "TV stand", "tv_stand", 5.5f, 7.65f, 180, 1f, 0.5f, 0.44f);
            Furnish(h, "Lamp", "floor_lamp", 3.4f, 7.5f, 0, 0.42f, 1.7f, 0.42f);
            Furnish(h, "Bed", "bed", 12.15f, 5.82f, 180, 1.44f, 1.05f, 2.1f);
            Furnish(h, "Dresser", "dresser", 10.7f, 6.63f, 180, 1f, 0.85f, 0.5f);
            Furnish(h, "Desk", "dining_table", 4.2f, 12.48f, 180, 1.2f, 0.75f, 0.8f);
            Furnish(h, "Chair", "dining_chair", 4.2f, 11.85f, 0, 0.44f, 0.92f, 0.44f);
            Furnish(h, "Bookshelf", "bookshelf", 12.71f, 8f, 270, 0.9f, 1.8f, 0.34f);
            Furnish(h, "Bookshelf", "bookshelf", 12.71f, 9f, 270, 0.9f, 1.8f, 0.34f);
            Furnish(h, "Vault", "vault", 12.4f, 12.47f, 180, 0.9f, 1.3f, 0.8f);

            Put(h, "TV", "tv_crt", LootSize.Big, 600, 5.3f, 0.5f, 7.6f, 180, 0.6f, 0.5f, 0.5f);
            Put(h, "VCR", "vcr", LootSize.Medium, 250, 5.82f, 0.5f, 7.62f, 180, 0.43f, 0.09f, 0.3f);
            Put(h, "Boombox", "boombox", LootSize.Medium, 300, 4.35f, 0.75f, 12.5f, 180, 0.48f, 0.33f, 0.15f);
            Put(h, "Watch", "watch", LootSize.Small, 150, 3.85f, 0.75f, 12.35f, 30, 0.05f, 0.02f, 0.2f);
            Put(h, "Painting", "painting_large", LootSize.Big, 800, 7.9f, 1.5f, 11f, 270, 1f, 0.7f, 0.05f).OnWall = true;
            Put(h, "Jewelry box", "jewelry_box", LootSize.Small, 400, 10.7f, 0.85f, 6.6f, 180, 0.18f, 0.09f, 0.12f);
            var cash = Put(h, "Vault cash", null, LootSize.Small, 2000, 12.4f, 0.21f, 11.84f, 180, 0.7f, 0.96f, 0.06f);
            cash.HoldSeconds = 2.5f;
            cash.InVault = true;

            // The front door camera is fixed; the others turn on a joint just off the wall.
            h.Cameras.Add(new CameraDef
            {
                Name = "Front door", Model = "camera_front_door", Smashable = false, FieldOfView = 85,
                Mount = new Vector3(8.5f, 2.5f, 2.9f), MountYaw = 180,
                Position = new Vector3(8.5f, 2.5f, 2.38f), LookAt = new Vector3(8f, 0.4f, -2.5f),
            });
            Camera(h, "Living room", 75, new Vector3(7.5f, 2.45f, 3.1f), 0, new Vector3(5.2f, 0.8f, 6.8f));
            Camera(h, "Hall", 55, new Vector3(9f, 2.45f, 12.9f), 180, new Vector3(9f, 0.9f, 5f));

            h.AlarmPanel = new Vector3(9.55f, 1.5f, 3.1f);

            h.Lights.Add(new Vector3(5.5f, 2.4f, 5.5f));
            h.Lights.Add(new Vector3(9f, 2.4f, 6.5f));
            h.Lights.Add(new Vector3(11.5f, 2.4f, 5f));
            h.Lights.Add(new Vector3(5.5f, 2.4f, 10.5f));
            h.Lights.Add(new Vector3(10.8f, 2.4f, 11.6f));

            h.Van = new Vector3(4f, 0, -5.5f);
            h.Start = new Vector3(7f, 0, -4.5f);
            return h;
        }

        static void Row(HouseLayout h, int z, int fromX, int toX, params (int x, EdgeKind kind)[] special)
        {
            for (int x = fromX; x < toX; x++)
                h.Edges.Add(new Edge(x, z, true, KindAt(x, special)));
        }

        static void Column(HouseLayout h, int x, int fromZ, int toZ, params (int z, EdgeKind kind)[] special)
        {
            for (int z = fromZ; z < toZ; z++)
                h.Edges.Add(new Edge(x, z, false, KindAt(z, special)));
        }

        static EdgeKind KindAt(int at, (int at, EdgeKind kind)[] special)
        {
            foreach (var s in special)
                if (s.at == at)
                    return s.kind;
            return EdgeKind.Wall;
        }

        static void Furnish(HouseLayout h, string name, string model, float x, float z, float yaw, float w, float height, float d) =>
            h.Furniture.Add(new FurnitureDef
            {
                Name = name, Model = model, Position = new Vector3(x, 0, z), Yaw = yaw, Box = new Vector3(w, height, d),
            });

        static LootDef Put(HouseLayout h, string name, string model, LootSize size, int value,
            float x, float y, float z, float yaw, float w, float height, float d)
        {
            var loot = new LootDef
            {
                Name = name, Model = model, Size = size, Value = value,
                Position = new Vector3(x, y, z), Yaw = yaw, Box = new Vector3(w, height, d),
            };
            h.Loot.Add(loot);
            return loot;
        }

        static void Camera(HouseLayout h, string name, float view, Vector3 mount, float yaw, Vector3 lookAt)
        {
            const float joint = 0.12f, lens = 0.24f; // out from the wall, then out along the head
            var head = mount + new Vector3(MathF.Sin(yaw * MathF.PI / 180), 0, MathF.Cos(yaw * MathF.PI / 180)) * joint;
            h.Cameras.Add(new CameraDef
            {
                Name = name, Model = "camera_indoor", Smashable = true, FieldOfView = view, Mount = mount, MountYaw = yaw,
                Position = head + Vector3.Normalize(lookAt - head) * lens, LookAt = lookAt,
            });
        }
    }
}
