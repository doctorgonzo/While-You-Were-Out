using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// One street with a house on every lot, which grows as people move in. Houses on the south side are turned around to face the road.
    /// The rules always have a house at the middle of the world, so for a robbery the whole street is
    /// moved until the house being robbed is there.
    /// </summary>
    public sealed class Neighborhood : MonoBehaviour
    {
        const int FewestPerSide = 3;
        public const float RoadHalf = 4, Plot = HouseLayout.LotSize + 2 * HouseLayout.Yard;
        const float Beyond = 11; // how far you can go past the last house
        const float Front = RoadHalf + HouseView.SidewalkWidth + HouseLayout.Yard; // from the middle of the road to the lot
        const float SeeInside = 24, SeeThings = 42;

        public sealed class Lot
        {
            public int Number;
            public bool IsMine, CanRob;
            public OnlineHouse.Neighbor Neighbor; // whose it is, or null for yours and ours
            public string Label => IsMine ? "Your house" : Neighbor != null ? $"{Neighbor.Name}, number {Number}" : "Number " + Number;
            public HouseLayout House;
            public HouseView View;
            public BreakIn Job;
            public Vector3 At; // of the lot's own corner, on the street
            public float Yaw;

            public Vector3 ToStreet(Vector3 p) => At + Quaternion.Euler(0, Yaw, 0) * p;
            public Vector3 FromStreet(Vector3 p) => Quaternion.Euler(0, -Yaw, 0) * (p - At);

            /// <summary>Just outside the front door, or the front of the yard if there isn't one.</summary>
            public Vector3 Doorstep => House.TryGetFrontDoor(out var door, out var outward)
                ? ToStreet((door.Center + outward * 1.2f).ToUnity())
                : ToStreet(new Vector3(HouseLayout.LotSize / 2f, 0, -1.5f));
        }

        readonly List<Lot> _lots = new List<Lot>();
        float _nextLook;
        int _perSide;

        public float HalfLength => _perSide * Plot / 2;

        public IReadOnlyList<Lot> Lots => _lots;
        public Lot Mine { get; private set; }

        /// <summary>What the server calls it.</summary>
        public int NumberOf(Lot lot) => _lots.IndexOf(lot);

        /// <summary>How far the street is turned at the moment.</summary>
        public float Turn => transform.eulerAngles.y;

        /// <summary>Lots are numbered along the road, with even ones on the north side. Without a plan, you're offline.</summary>
        public static Neighborhood Open(HouseLayout mine, OnlineHouse.StreetPlan plan = null)
        {
            int myLot = plan?.MyLot ?? 2, last = plan == null ? myLot : plan.Neighbors.Select(n => n.Lot).Append(myLot).Max();
            var street = new GameObject("Neighborhood").AddComponent<Neighborhood>();
            street._perSide = Mathf.Max(FewestPerSide, last / 2 + 1);
            street.BuildGround();
            for (int i = 0; i < street._perSide * 2; i++)
            {
                bool north = i % 2 == 0, isMine = i == myLot;
                int along = i / 2;
                var neighbor = plan?.Neighbors.Find(n => n.Lot == i);
                var lot = new Lot
                {
                    IsMine = isMine,
                    Neighbor = neighbor,
                    CanRob = !isMine && (neighbor == null || neighbor.CanRob),
                    Number = 100 + along * 4 + (north ? 1 : 2),
                    House = isMine ? mine : neighbor != null ? neighbor.House : StandIns.For(i),
                    Yaw = north ? 0 : 180,
                    At = north ? new Vector3(-street.HalfLength + along * Plot + HouseLayout.Yard, 0, Front)
                        : new Vector3(-street.HalfLength + (along + 1) * Plot - HouseLayout.Yard, 0, -Front),
                };
                if (isMine) street.Mine = lot;
                street._lots.Add(lot);
                street.Rebuild(lot);
            }
            return street;
        }

        /// <summary>Puts a lot's house up again, with everything back where it was.</summary>
        public void Rebuild(Lot lot)
        {
            if (lot.View) Destroy(lot.View.gameObject);
            lot.Job = new BreakIn(lot.House);
            lot.View = HouseView.Build(lot.Job, onStreet: true);
            lot.View.transform.SetParent(transform, false);
            lot.View.transform.SetLocalPositionAndRotation(lot.At, Quaternion.Euler(0, lot.Yaw, 0));
            lot.View.Show(lot.Job.States);
            lot.View.Settle();
            lot.View.Robber.gameObject.SetActive(false);
            Physics.SyncTransforms();
            _nextLook = 0;
        }

        /// <summary>Moves the street so this lot is where the rules expect a house to be. Null puts it back.</summary>
        public void Center(Lot lot)
        {
            if (lot == null) transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            else
            {
                var turn = Quaternion.Euler(0, -lot.Yaw, 0);
                transform.SetPositionAndRotation(turn * -lot.At, turn);
            }
            Physics.SyncTransforms();
            _nextLook = 0;
        }

        /// <summary>The lot this spot on the street belongs to, yard included, or null on the road and sidewalk.</summary>
        public Lot LotAt(Vector3 p) => Mathf.Abs(p.z) < RoadHalf + HouseView.SidewalkWidth ? null : LotBeside(p);

        /// <summary>The lot on this side of the road, level with this spot, or null past the ends.</summary>
        public Lot LotBeside(Vector3 p)
        {
            int along = Mathf.FloorToInt((p.x + HalfLength) / Plot);
            return along < 0 || along >= _perSide || Mathf.Abs(p.z) > Front + HouseLayout.LotSize + HouseLayout.Yard ? null : _lots[along * 2 + (p.z > 0 ? 0 : 1)];
        }

        /// <summary>Lights what's worth lighting from here, and leaves out what's too far off to see.</summary>
        public void Look(Vector3 eyes, bool dark)
        {
            if (Time.time < _nextLook) return;
            _nextLook = Time.time + 0.25f;
            var here = transform.InverseTransformPoint(eyes);
            foreach (var lot in _lots)
            {
                var p = lot.FromStreet(here);
                const float size = HouseLayout.LotSize;
                var away = new Vector2(p.x - Mathf.Clamp(p.x, 0, size), p.z - Mathf.Clamp(p.z, 0, size));
                lot.View.SetLamps(dark, away.magnitude < SeeInside);
                lot.View.ShowInside(away.magnitude < SeeThings);
            }
        }

        void BuildGround()
        {
            float end = HalfLength + 50;
            const float top = -0.03f, back = Front + HouseLayout.LotSize + HouseLayout.Yard;
            var grass = new Color(0.16f, 0.24f, 0.13f);
            void Ground(string name, float x0, float x1, float z0, float z1, Color color) =>
                Play.Look.Box(name, transform, new Vector3((x0 + x1) / 2, top - 0.2f, (z0 + z1) / 2), new Vector3(x1 - x0, 0.4f, z1 - z0), color);

            // In lengths, because only so many lamps can light one piece.
            for (float x = -end; x < end - 1; x += Plot / 2)
            {
                float to = Mathf.Min(x + Plot / 2, end);
                Ground("Street", x, to, -RoadHalf, RoadHalf, HouseView.StreetColor);
                Ground("Sidewalk", x, to, RoadHalf, RoadHalf + HouseView.SidewalkWidth, HouseView.SidewalkColor);
                Ground("Sidewalk", x, to, -RoadHalf - HouseView.SidewalkWidth, -RoadHalf, HouseView.SidewalkColor);
                Play.Look.Box("Line", transform, new Vector3(x + 2, top + 0.005f, 0), new Vector3(2.4f, 0.01f, 0.14f), new Color(0.75f, 0.62f, 0.2f), collides: false);
            }
            const float verge = RoadHalf + HouseView.SidewalkWidth;
            foreach (int side in new[] { -1, 1 })
            {
                void Grass(float x0, float x1, float near, float far) => Ground("Lawn", x0, x1, side > 0 ? near : -far, side > 0 ? far : -near, grass);
                Grass(-end, -HalfLength, verge, back + 45);
                Grass(HalfLength, end, verge, back + 45);
                Grass(-HalfLength, HalfLength, back, back + 45);
            }

            // You can't go past these.
            float reach = HalfLength + Beyond;
            foreach (var (center, size) in new[]
            {
                (new Vector3(reach, 18, 0), new Vector3(0.2f, 40, 100)), (new Vector3(-reach, 18, 0), new Vector3(0.2f, 40, 100)),
                (new Vector3(0, 18, back + 2), new Vector3(end * 2, 40, 0.2f)), (new Vector3(0, 18, -back - 2), new Vector3(end * 2, 40, 0.2f)),
            })
                Play.Look.Box("Edge of the block", transform, center, size, Color.black, Layers.Glass).GetComponent<Renderer>().enabled = false;

            // Woods all the way around, the same ones every time.
            var tree = HouseView.Model("tree");
            if (!tree) return;
            var random = new System.Random(1992);
            float Any(float from, float to) => Mathf.Lerp(from, to, (float)random.NextDouble());
            void Tree(float x, float z)
            {
                var root = new GameObject("Tree").transform;
                root.SetParent(transform, false);
                root.SetLocalPositionAndRotation(new Vector3(x, top, z), Quaternion.Euler(0, Any(0, 360), 0));
                root.localScale = Vector3.one * Any(1.1f, 1.9f);
                HouseView.AddModel(tree, root, Vector3.zero, grass);
            }
            for (float x = -reach - 8; x <= reach + 8; x += 4.5f)
                foreach (int side in new[] { -1, 1 }) Tree(x + Any(-1.5f, 1.5f), side * (back + Any(4.5f, 11)));
            for (float z = -back; z <= back; z += 4.5f)
                foreach (int side in new[] { -1, 1 })
                    Tree(side * (reach + (Mathf.Abs(z) < verge + 2 ? 18 : 0) + Any(3, 9)), z + Any(-1, 1));
        }
    }
}
