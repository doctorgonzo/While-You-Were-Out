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

            Furnish(h, "Sofa", 5.5f, 5.2f, 2f, 0.8f, 0.8f);
            Furnish(h, "TV stand", 5.5f, 7.6f, 1.7f, 0.5f, 0.45f);
            Furnish(h, "Bed", 12f, 5.1f, 1.4f, 0.5f, 2f);
            Furnish(h, "Dresser", 10.7f, 6.65f, 0.8f, 0.9f, 0.4f);
            Furnish(h, "Desk", 4.3f, 12.5f, 1.6f, 0.75f, 0.6f);
            Furnish(h, "Shelves", 12.6f, 8.5f, 0.5f, 1.8f, 1.8f);
            Furnish(h, "Vault", 12.35f, 12.35f, 0.9f, 1.2f, 0.9f);

            Put(h, "TV", LootSize.Big, 600, 5.2f, 0.5f, 7.6f, 0.6f, 0.5f, 0.4f);
            Put(h, "VCR", LootSize.Medium, 250, 6f, 0.5f, 7.6f, 0.42f, 0.1f, 0.3f);
            Put(h, "Stereo", LootSize.Medium, 300, 4.1f, 0.75f, 12.5f, 0.45f, 0.2f, 0.3f);
            Put(h, "Watch", LootSize.Small, 150, 4.8f, 0.75f, 12.4f, 0.12f, 0.05f, 0.12f);
            Put(h, "Painting", LootSize.Big, 800, 7.8f, 0f, 11f, 0.08f, 0.7f, 1f);
            Put(h, "Jewelry box", LootSize.Small, 400, 10.7f, 0.9f, 6.65f, 0.2f, 0.12f, 0.15f);
            Put(h, "Vault cash", LootSize.Small, 2000, 12.35f, 0.3f, 11.88f, 0.6f, 0.6f, 0.06f, hold: 2.5f);

            h.Cameras.Add(new CameraDef
            {
                Name = "Front door", Smashable = false, FieldOfView = 85,
                Position = new Vector3(8.5f, 2.6f, 2.75f), LookAt = new Vector3(8f, 0.4f, -2.5f),
            });
            h.Cameras.Add(new CameraDef
            {
                Name = "Living room", Smashable = true,
                Position = new Vector3(7.75f, 2.5f, 3.25f), LookAt = new Vector3(5.2f, 0.8f, 6.8f),
            });
            h.Cameras.Add(new CameraDef
            {
                Name = "Hall", Smashable = true, FieldOfView = 55,
                Position = new Vector3(9f, 2.5f, 12.75f), LookAt = new Vector3(9f, 0.9f, 5f),
            });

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

        static void Furnish(HouseLayout h, string name, float x, float z, float w, float height, float d) =>
            h.Furniture.Add(new FurnitureDef { Name = name, Position = new Vector3(x, 0, z), Box = new Vector3(w, height, d) });

        static void Put(HouseLayout h, string name, LootSize size, int value,
            float x, float y, float z, float w, float height, float d, float hold = 0) =>
            h.Loot.Add(new LootDef
            {
                Name = name, Size = size, Value = value, HoldSeconds = hold,
                Position = new Vector3(x, y, z), Box = new Vector3(w, height, d),
            });
    }
}
