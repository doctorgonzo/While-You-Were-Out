using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// For looking at smoke: a big empty-ish room with a smoke machine on the far wall, wired to a plate just inside the front door.
    /// The editor's While You Were Out > Smoke Test menu starts a break-in of it. (Issue 25)
    /// </summary>
    public static class SmokeTest
    {
        public const string Key = "wywo.smoketest";

        public static bool Wanted
        {
            get
            {
#if UNITY_EDITOR
                return UnityEditor.SessionState.GetBool(Key, false);
#else
                return false;
#endif
            }
        }

        public static HouseLayout House()
        {
            var h = new HouseLayout { Proved = true };
            const int low = 3, high = 17;
            for (int x = low; x < high; x++)
                for (int z = low; z < high; z++) h.Floors.Add(new Tile(x, z));
            for (int i = low; i < high; i++)
            {
                h.Edges.Add(new Edge(i, low, true, i == 9 ? EdgeKind.FrontDoor : EdgeKind.Wall));
                h.Edges.Add(new Edge(i, high, true, EdgeKind.Wall));
                h.Edges.Add(new Edge(low, i, false, EdgeKind.Wall));
                h.Edges.Add(new Edge(high, i, false, EdgeKind.Wall));
            }
            Catalog.Find("couch").Place(h, new Vector3(6, 0, 12).ToRules(), 0);
            Catalog.Find("coffee_table").Place(h, new Vector3(6, 0, 10).ToRules(), 0);
            Catalog.Find("watch").Place(h, new Vector3(6, 0.45f, 10).ToRules(), 0);

            // Step on the plate coming in, and the machine on the far wall goes.
            var plate = new Tile(9, 4);
            var smoke = new Gear(GearKind.Smoke, new Tile(10, high - 1), 2);
            h.Plates.Add(plate);
            h.Gears.Add(smoke);
            h.Wires.Add(new Wire(new Node(plate, Node.OnFloor), smoke.Node));
            h.Settle();
            return h;
        }
    }
}
