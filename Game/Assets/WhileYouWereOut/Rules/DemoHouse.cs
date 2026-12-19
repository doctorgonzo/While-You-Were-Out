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
            var h = new HouseLayout { Proved = true };
            const int min = 3, max = 13;

            h.Pits.Add(new Tile(8, 10));
            h.Pits.Add(new Tile(9, 10));
            for (int x = min; x < max; x++)
                for (int z = min; z < max; z++)
                    if (!h.Pits.Contains(new Tile(x, z)))
                        h.Floors.Add(new Tile(x, z));

            h.Plates.Add(new Tile(8, 6));
            h.ElectricFloors.Add(new Tile(8, 4));
            h.ElectricFloors.Add(new Tile(9, 4));
            foreach (var trap in h.ElectricFloors) h.Wires.Add(new Wire(h.Plates[0], trap));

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
            Put(h, "couch", 5.5f, 0, 4.9f, 0);
            Put(h, "armchair", 3.75f, 0, 6.35f, 90);
            Put(h, "coffee_table", 5.5f, 0, 5.95f, 0);
            Put(h, "tv_stand", 5.5f, 0, 7.65f, 180);
            Put(h, "floor_lamp", 3.4f, 0, 7.5f, 0);
            Put(h, "bed", 12.15f, 0, 5.82f, 180);
            Put(h, "dresser", 10.7f, 0, 6.63f, 180);
            Put(h, "dining_table", 4.2f, 0, 12.48f, 180);
            Put(h, "dining_chair", 4.2f, 0, 11.85f, 0);
            Put(h, "bookshelf", 12.71f, 0, 8f, 270);
            Put(h, "bookshelf", 12.71f, 0, 9f, 270);
            Put(h, "vault", 12.4f, 0, 12.47f, 180);

            Put(h, "tv_crt", 5.3f, 0.5f, 7.6f, 180);
            Put(h, "vcr", 5.82f, 0.5f, 7.62f, 180);
            Put(h, "boombox", 4.35f, 0.75f, 12.5f, 180);
            Put(h, "watch", 3.85f, 0.75f, 12.35f, 30);
            Put(h, "painting_large", 7.9f, 1.5f, 11f, 270);
            Put(h, "jewelry_box", 10.7f, 0.85f, 6.6f, 180);
            h.Cameras.Add(CameraDef.Indoor("Living room", 75, new Vector3(7.5f, 2.45f, 3.1f), 0, new Vector3(5.2f, 0.8f, 6.8f)));
            h.Cameras.Add(CameraDef.Indoor("Hall", 55, new Vector3(9f, 2.45f, 12.9f), 180, new Vector3(9f, 0.9f, 5f)));

            h.HasAlarmPanel = true;
            h.AlarmPanel = new Vector3(9.55f, 1.5f, 3.1f);

            h.Lights.Add(new Vector3(5.5f, 2.4f, 5.5f));
            h.Lights.Add(new Vector3(9f, 2.4f, 6.5f));
            h.Lights.Add(new Vector3(11.5f, 2.4f, 5f));
            h.Lights.Add(new Vector3(5.5f, 2.4f, 10.5f));
            h.Lights.Add(new Vector3(10.8f, 2.4f, 11.6f));

            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(11, 12), 2)); // back by the vault
            FenceIn(h);
            h.Settle();
            return h;
        }

        /// <summary>Down both sides and across the back, leaving the front open.</summary>
        internal static void FenceIn(HouseLayout h, FenceStyle style = FenceStyle.Wood)
        {
            for (int z = -1; z < 18; z++)
            {
                h.Fences.Add(new Fence(new Edge(-2, z, false, EdgeKind.Wall), style));
                h.Fences.Add(new Fence(new Edge(18, z, false, EdgeKind.Wall), style));
            }
            for (int x = -2; x < 18; x++) h.Fences.Add(new Fence(new Edge(x, 18, true, EdgeKind.Wall), style));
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

        static void Put(HouseLayout h, string id, float x, float y, float z, float yaw) =>
            Catalog.Find(id).Place(h, new Vector3(x, y, z), yaw);
    }
}
