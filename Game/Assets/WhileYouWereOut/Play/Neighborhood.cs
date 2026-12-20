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
        public const string StreetName = "Larceny Lane";
        const int DevelopersNumber = 420; // on your own house, while playing in the editor
        public const float RoadHalf = 4, Plot = HouseLayout.LotSize + 2 * HouseLayout.Yard;
        const float Beyond = 11; // how far you can go past the last house
        const float Front = RoadHalf + HouseView.SidewalkWidth + HouseLayout.Yard; // from the middle of the road to the lot
        const float SeeInside = 24, SeeThings = 42;

        public sealed class Lot
        {
            public int Number;
            public bool IsMine, CanRob, HasSign, Taped;

            /// <summary>Why you can't rob it for now, or null. The server has the last word.</summary>
            public string Closed => _closed == null || _opensAt == 0 ? _closed
                : Time.unscaledTime >= _opensAt ? null : $"{_closed}, try again in {Mathf.CeilToInt((_opensAt - Time.unscaledTime) / 60)} min";
            string _closed;
            float _opensAt; // or 0 for tomorrow

            public OnlineHouse.Neighbor Neighbor; // whose it is, or null for yours and ours
            public bool IsMyShop => Neighbor?.IsMyShop == true;
            public string Label => IsMine ? "Your house" : IsMyShop ? "Your shop" : House.Business?.Name ?? "Number " + Number;

            /// <summary>With whose it is, for the wall of screens.</summary>
            public string FullLabel => IsMine || string.IsNullOrEmpty(Neighbor?.Name) ? Label : $"{Neighbor.Name}, number {Number}";
            public HouseLayout House
            {
                get => _house;
                set => (_house, _round) = (value, null);
            }
            HouseLayout _house;
            DogRound _round;

            /// <summary>What the dog here gets up to, as far as anybody out here can tell. Null if there's none.</summary>
            public DogRound DogsDay => House == null || House.DogSeen == null && House.DogHome == null ? null : _round ??= House.DogSeen ?? BreakIn.RoundOf(House);
            public HouseView View;
            public BreakIn Job;
            public Vector3 At; // of the lot's own corner, on the street
            public float Yaw;

            /// <summary>What there is to photograph, and what you have. It goes by the house as it looks from outside.</summary>
            public Casing Casing => _casing ??= new Casing(House);
            Casing _casing;

            /// <summary>Which version of a neighbor's house this is, and the newest there is.</summary>
            public int Look, NewestLook;

            /// <summary>The break-in an operator's being shown in here, as the server names it, or null.</summary>
            public string Watched;

            public Sprinklers Sprinklers;
            public bool SprinklersOn => Sprinklers;

            /// <summary>For this many seconds, or until tomorrow if it's 0.</summary>
            public void Close(bool died, int seconds) => (_closed, _opensAt) =
                ((died ? "you died in there" : "you've cleaned it out") + (seconds == 0 ? " today" : ""), seconds == 0 ? 0 : Time.unscaledTime + seconds);

            /// <summary>They've drawn the curtains, or moved something.</summary>
            public void Becomes(HouseLayout house, int look) => (House, Look, _casing) = (house, look, null);

            public readonly HashSet<string> Filmed = new HashSet<string>();

            public Vector3 ToStreet(Vector3 p) => At + Quaternion.Euler(0, Yaw, 0) * p;
            public Vector3 FromStreet(Vector3 p) => Quaternion.Euler(0, -Yaw, 0) * (p - At);

            /// <summary>Just outside the front door, or the front of the yard if there isn't one.</summary>
            public Vector3 Doorstep => House.TryGetFrontDoor(out var door, out var outward)
                ? ToStreet((door.Center + outward * 1.2f).ToUnity())
                : ToStreet(new Vector3(HouseLayout.LotSize / 2f, 0, -1.5f));
        }

        readonly List<Lot> _lots = new List<Lot>();
        float _nextLook;
        Lot _centered; // being robbed
        int _perSide;

        public float HalfLength => _perSide * Plot / 2;

        /// <summary>Everything in every house is put out and lit, however far off. For the wall of screens, which looks at all of it.</summary>
        public bool ShowAll { get; set; }

        public bool IsCentered(Lot lot) => lot == _centered;

        /// <summary>The far end of the storage lot. The houses start at its other end.</summary>
        public float West => -HalfLength - StorageLot.Length;

        public StorageYard Storage { get; private set; }

        public IReadOnlyList<Lot> Lots => _lots;
        public Lot Mine { get; private set; }

        /// <summary>What the server calls it.</summary>
        /// <summary>The number on the house there, unless it's been given one.</summary>
        public static int AddressOf(int lot) => 100 + lot / 2 * 4 + (lot % 2 == 0 ? 1 : 2);

        public int NumberOf(Lot lot) => _lots.IndexOf(lot);

        /// <summary>How far the street is turned at the moment.</summary>
        public float Turn => transform.eulerAngles.y;

        /// <summary>The bank and the bosses take calls from it. The fence only picks up for a number he knows.</summary>
        public Transform Payphone { get; private set; }

        /// <summary>The people from the power company, and the rest of them.</summary>
        public CrewsAtWork Crews { get; private set; }

        public StreetLife Life { get; private set; }

        /// <summary>Lots are numbered along the road, with even ones on the north side. Without a plan, you're offline.</summary>
        public static Neighborhood Open(HouseLayout mine, OnlineHouse.StreetPlan plan = null)
        {
            int myLot = plan?.MyLot ?? 2, last = plan == null ? myLot : plan.Neighbors.Select(n => n.Lot).Append(myLot).Max();
            var street = new GameObject("Neighborhood").AddComponent<Neighborhood>();
            street._perSide = Patrols.SideOf(last);
            street.BuildGround();
            street.Crews = CrewsAtWork.Open(street);
            street.Life = StreetLife.Open(street, street._perSide);
            Skins.MyLot = myLot;
            street.Storage = StorageYard.Build(street.transform, street.West + StorageLot.Length / 2, myLot);
            for (int i = 0; i < street._perSide * 2; i++)
            {
                bool north = i % 2 == 0, isMine = i == myLot;
                int along = i / 2;
                var neighbor = plan?.Neighbors.Find(n => n.Lot == i);
                var lot = new Lot
                {
                    IsMine = isMine, HasSign = i == plan?.YardLot,
                    Neighbor = neighbor,
                    CanRob = !isMine && (neighbor == null || neighbor.CanRob), Taped = isMine ? plan?.MyTaped == true : neighbor?.Taped == true,
                    Number = isMine && Application.isEditor ? DevelopersNumber : (isMine ? plan?.MyNumber : neighbor?.Number) is int given and > 0 ? given : AddressOf(i),
                    House = isMine ? mine : neighbor != null ? neighbor.House : StandIns.For(i),
                    Yaw = north ? 0 : 180,
                    At = north ? new Vector3(-street.HalfLength + along * Plot + HouseLayout.Yard, 0, Front)
                        : new Vector3(-street.HalfLength + (along + 1) * Plot - HouseLayout.Yard, 0, -Front),
                };
                lot.Look = lot.NewestLook = neighbor?.Look ?? (isMine ? plan?.MyLook ?? 0 : 0);
                if (plan != null && System.Array.Find(plan.Closed, c => c.lot == i) is { } closed) lot.Close(closed.died, closed.left);
                if (isMine) street.Mine = lot;
                street._lots.Add(lot);
                street.Rebuild(lot);
            }
            return street;
        }

        /// <summary>Turns on people's sprinklers, and notes whose houses look different by now.</summary>
        public void Hear(OnlineHouse.FrontText[] fronts)
        {
            for (int i = 0; i < _lots.Count; i++)
            {
                var lot = _lots[i];
                bool living = lot == _centered && lot.Job.Living;
                if (lot == _centered && !living) continue;
                var front = System.Array.Find(fronts, f => f.lot == i);
                if (front != null) lot.NewestLook = front.look;
                if (front == null || front.sprinklers <= 0) continue;
                float until = Time.unscaledTime + front.sprinklers;
                if (lot.Sprinklers) lot.Sprinklers.Until = until;
                else lot.Sprinklers = Sprinklers.TurnOn(transform, lot.At, lot.Yaw, until);
            }
        }

        /// <summary>A house that's changed since it was put up here, or null. If it's yours, that wasn't you.</summary>
        public Lot OutOfDate => _lots.Find(l => (l.Neighbor != null || l.IsMine) && l != _centered && l.Watched == null && l.NewestLook > l.Look);

        /// <summary>Has every neighbor's house fetched again, because how much of them we're given has changed.</summary>
        public void MarkAllStale()
        {
            foreach (var lot in _lots)
                if (lot.Neighbor != null && lot != _centered) lot.Look = -1;
        }

        /// <summary>The break-in that was being shown here is over. The house goes back up as it is now.</summary>
        public void StopShowing(Lot lot)
        {
            lot.Watched = null;
            if (lot == _centered) return;
            Rebuild(lot);
            lot.Look = -1;
        }

        /// <summary>True if somebody's sprinklers are hitting this spot.</summary>
        public bool IsSprayed(Vector3 p)
        {
            var lot = LotBeside(p);
            return lot != null && lot.SprinklersOn && Rules.Front.Sprays(NumberOf(lot), p.x + HalfLength, p.y, p.z);
        }

        /// <summary>Puts a lot's house up again, with everything back where it was. Showing is somebody else's break-in, to put up in its place.</summary>
        public void Rebuild(Lot lot, bool living = false, BreakIn showing = null, string burglar = null)
        {
            if (lot.View) Destroy(lot.View.gameObject);
            lot.Watched = null;
            lot.Job = showing ?? new BreakIn(lot.House, living: living);
            lot.View = HouseView.Build(lot.Job, onStreet: true, burglar: burglar);
            lot.View.ShowNumber(lot.Number);
            lot.View.transform.SetParent(transform, false);
            lot.View.transform.SetLocalPositionAndRotation(lot.At, Quaternion.Euler(0, lot.Yaw, 0));
            if (lot.HasSign)
            {
                // On the lawn, off to the side of the front door that has more room.
                var sign = new GameObject("Yard of the Month").transform;
                sign.SetParent(lot.View.transform, false);
                float door = lot.House.TryGetFrontDoor(out var edge, out _) ? edge.Center.X : 0;
                sign.SetLocalPositionAndRotation(new Vector3(door + (door < HouseLayout.LotSize / 2f ? 2.5f : -2.5f), -0.03f, -1.4f), Quaternion.Euler(0, 180, 0));
                StreetSign.PutUpYardOfTheMonth(sign);
            }
            if (lot.Taped && !living) lot.View.TapeOff();
            lot.View.Show(lot.Job.States);
            lot.View.Settle();
            lot.View.Robber.gameObject.SetActive(false);
            Physics.SyncTransforms();
            _nextLook = 0;
        }

        /// <summary>Moves the street so this lot is where the rules expect a house to be. Null puts it back.</summary>
        public void Center(Lot lot)
        {
            _centered = lot;
            if (lot == null) transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            else
            {
                var turn = Quaternion.Euler(0, -lot.Yaw, 0);
                transform.SetPositionAndRotation(turn * -lot.At, turn);
                lot.View.LetIn();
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
            float inside = SeeInside * Settings.Reach, things = SeeThings * Settings.Reach;
            Storage.SetLamps(dark && here.x < -HalfLength + SeeThings);
            foreach (var lot in _lots)
            {
                var p = lot.FromStreet(here);
                const float size = HouseLayout.LotSize;
                var away = new Vector2(p.x - Mathf.Clamp(p.x, 0, size), p.z - Mathf.Clamp(p.z, 0, size));
                lot.View.SetLamps(dark, ShowAll || away.magnitude < inside);
                lot.View.ShowInside(ShowAll || away.magnitude < things);
            }
        }

        /// <summary>Whoever's at work in the shops, for anyone looking in.</summary>
        public void StaffShops(float hour, Vector3 eyes, float dt)
        {
            var here = transform.InverseTransformPoint(eyes);
            for (int i = 0; i < _lots.Count; i++)
            {
                var lot = _lots[i];
                if (lot != _centered && lot.Watched == null && lot.DogsDay is { } day)
                {
                    bool near = ShowAll || (lot.At - here).magnitude < (SeeThings + HouseLayout.LotSize) * Settings.Reach;
                    var (dog, hidden) = day.At(BreakIn.ShiftTime(hour));
                    lot.View.ShowDog(near && !hidden && lot.House.Business?.IsOpenAt(hour) != true ? dog : new EntityState { State = (int)RobberFlags.Absent }, dt);
                }
                if (lot.House.Business is not { } shop || lot == _centered || lot.Watched != null) continue;
                lot.View.OtherSkin = shop.ClerkOn(i);
                var clerk = ShowAll || (lot.At - here).magnitude < (SeeThings + HouseLayout.LotSize) * Settings.Reach ? BreakIn.ClerkAt(shop, hour) : null;
                lot.View.ShowOther(lot.Job.OtherId, clerk ?? new EntityState { State = (int)RobberFlags.Absent }, dt);
            }
        }

        readonly List<Vector3> _cars = new List<Vector3>();

        /// <summary>True if one of the parked cars is here.</summary>
        public bool HitsCar(Vector3 p) => Crews.IsInTheWay(p) || _cars.Any(c => Mathf.Abs(p.x - c.x) < 2.3f && Mathf.Abs(p.z - c.z) < 1);

        /// <summary>What's on the street that isn't anybody's: curbs, power lines, hydrants and a couple of parked cars.</summary>
        void Furnish(float end, float top)
        {
            GameObject Put(string name, Vector3 at, float yaw, Vector3 size = default, float stretch = 1)
            {
                var model = HouseView.Model(name);
                if (!model) return null;
                var root = new GameObject(name).transform;
                root.SetParent(transform, false);
                root.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
                root.localScale = new Vector3(stretch, 1, 1);
                HouseView.AddModel(model, root, Vector3.zero, Color.gray);
                if (size != default) Play.Look.Box("Solid", root, Vector3.up * size.y / 2, size, Color.gray).GetComponent<Renderer>().enabled = false;
                return root.gameObject;
            }

            const float curb = 4; // one piece stretched to this, or there'd be hundreds
            float court = West + StorageLot.Length / 2; // no curb where vans drive in
            for (float x = court - StorageYard.HalfWidth - 10 * curb; x < end - 1; x += curb)
            {
                if (Mathf.Abs(x + curb / 2 - court) > StorageYard.HalfWidth) Put("curb", new Vector3(x + curb / 2, top, RoadHalf + 0.1f), 180, stretch: curb);
                Put("curb", new Vector3(x + curb / 2, top, -RoadHalf - 0.1f), 0, stretch: curb);
            }

            const float edge = RoadHalf + HouseView.SidewalkWidth - 0.25f, sag = 0.7f;
            var ends = new[] { -0.95f, -0.45f, 0.45f, 0.95f };
            for (float x = -HalfLength; x <= HalfLength + 1; x += Plot)
            {
                if (!Put("power_pole", new Vector3(x, top, edge), 90, new Vector3(0.3f, 8, 0.3f)) || x > HalfLength - 1) continue;
                foreach (float z in ends)
                {
                    var cable = new GameObject("Cable").AddComponent<LineRenderer>();
                    cable.transform.SetParent(transform, false);
                    cable.useWorldSpace = false;
                    cable.sharedMaterial = Play.Look.Material(new Color(0.03f, 0.03f, 0.03f));
                    cable.widthMultiplier = 0.03f;
                    cable.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    cable.positionCount = 11;
                    for (int i = 0; i <= 10; i++)
                    {
                        float t = i / 10f;
                        cable.SetPosition(i, new Vector3(x + t * Plot, top + 7.6f - sag * 4 * t * (1 - t), edge + z));
                    }
                }
            }

            for (float x = -HalfLength + Plot * 0.75f; x < HalfLength; x += Plot * 2) Put("manhole", new Vector3(x, top, 1.9f), 0);
            Put("neighborhood_watch_sign", new Vector3(-HalfLength + 1, top, -RoadHalf - 0.6f), 90, new Vector3(0.1f, 2.3f, 0.1f)); // watching the storage lot

            // By the storage lot, for anyone whose own phone's been stolen.
            Payphone = new GameObject("Phone booth").transform;
            Payphone.SetParent(transform, false);
            Payphone.SetLocalPositionAndRotation(new Vector3(-HalfLength - 2.5f, top, -RoadHalf - HouseView.SidewalkWidth - 0.7f), Quaternion.identity);
            bool booth = HouseView.Model("phone_booth");
            void Side(string name, Vector3 at, Vector3 size) =>
                Play.Look.Box(name, Payphone, at, size, new Color(0.1f, 0.2f, 0.45f), Layers.Glass).GetComponent<Renderer>().enabled = !booth;
            Side("Back", new Vector3(0, 1.25f, -0.55f), new Vector3(1.16f, 2.5f, 0.06f));
            foreach (int side in new[] { -1, 1 }) Side("Side", new Vector3(side * 0.55f, 1.25f, 0), new Vector3(0.06f, 2.5f, 1.16f));
            Side("Roof", new Vector3(0, 2.4f, 0), new Vector3(1.16f, 0.2f, 1.16f));
            if (booth)
            {
                var built = HouseView.AddModel(HouseView.Model("phone_booth"), Payphone, Vector3.zero, Color.gray);
                // The door's propped open, for good.
                if (built.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "phone_booth_door") is { } door)
                    door.RotateAround(door.position, Vector3.up, 100);
            }
            else HouseView.AddModel(HouseView.Model("payphone"), Payphone, new Vector3(0, 1.45f, -0.5f), Color.gray);
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.SetParent(Payphone, false);
            lamp.transform.localPosition = new Vector3(0, 2.1f, 0);
            (lamp.type, lamp.range, lamp.intensity, lamp.color, lamp.shadows) = (LightType.Point, 4, 0.5f, new Color(1, 0.95f, 0.8f), LightShadows.None);

            // In the gap between two yards, away from the cars.
            Put("fire_hydrant", new Vector3(HalfLength - Plot + 2, top, RoadHalf + 0.5f), 180, new Vector3(0.35f, 0.75f, 0.35f));
            Put("fire_hydrant", new Vector3(-HalfLength + Plot - 2, top, -RoadHalf - 0.5f), 0, new Vector3(0.35f, 0.75f, 0.35f));

            // One at each end, on the right, facing whoever's about to drive off the edge of the world.
            float stop = HalfLength + Beyond - 2.5f, westStop = West - Beyond + 2.5f;
            Put("stop_sign", new Vector3(stop, top, -RoadHalf - 0.6f), 270, new Vector3(0.1f, 2.4f, 0.1f));
            Put("stop_sign", new Vector3(westStop, top, RoadHalf + 0.6f), 90, new Vector3(0.1f, 2.4f, 0.1f));

            // Across the road from each of those.
            foreach (var at in new[] { new Vector3(stop, top, RoadHalf + 0.6f), new Vector3(westStop, top, -RoadHalf - 0.6f) })
            {
                var sign = Put("street_sign", at, 0, new Vector3(0.1f, 2.6f, 0.1f));
                if (sign) StreetSign.Write(sign.transform, StreetName);
            }

            // Between two lots, so they're never where the van has to stop.
            foreach (var car in new[] { new Vector3(-HalfLength + Plot, top, RoadHalf - 1.05f), new Vector3(HalfLength - Plot, top, -RoadHalf + 1.05f) })
                if (Put("car_parked", car, car.z > 0 ? 270 : 90, new Vector3(1.8f, 1.35f, 4.4f))) _cars.Add(car);
        }

        void BuildGround()
        {
            float end = HalfLength + 50, westEnd = West - 50;
            const float top = -0.03f, back = Front + HouseLayout.LotSize + HouseLayout.Yard;
            var grass = new Color(0.16f, 0.24f, 0.13f);
            void Ground(string name, float x0, float x1, float z0, float z1, Color color) =>
                Play.Look.Box(name, transform, new Vector3((x0 + x1) / 2, top - 0.2f, (z0 + z1) / 2), new Vector3(x1 - x0, 0.4f, z1 - z0), color);

            // In lengths, because only so many lamps can light one piece.
            for (float x = westEnd; x < end - 1; x += Plot / 2)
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
                if (side < 0) Grass(westEnd, -HalfLength, verge, back + 45);
                else
                {
                    float court = West + StorageLot.Length / 2, from = court - StorageYard.HalfWidth, to = court + StorageYard.HalfWidth;
                    Grass(westEnd, from, verge, back + 45);
                    Grass(to, -HalfLength, verge, back + 45);
                    Grass(from, to, StorageYard.FrontAt, back + 45);
                    Ground("Street", from, to, verge, StorageYard.FrontAt, HouseView.StreetColor);
                }
                Grass(HalfLength, end, verge, back + 45);
                Grass(-HalfLength, HalfLength, back, back + 45);
            }

            Furnish(end, top);

            // You can't go past these.
            float reach = HalfLength + Beyond, westReach = West - Beyond, middle = (reach + westReach) / 2, whole = reach - westReach;
            foreach (var (center, size) in new[]
            {
                (new Vector3(reach, 18, 0), new Vector3(0.2f, 40, 100)), (new Vector3(westReach, 18, 0), new Vector3(0.2f, 40, 100)),
                (new Vector3(middle, 18, back + 2), new Vector3(whole, 40, 0.2f)), (new Vector3(middle, 18, -back - 2), new Vector3(whole, 40, 0.2f)),
            })
                Play.Look.Box("Edge of the block", transform, center, size, Color.black, Layers.Glass).GetComponent<Renderer>().enabled = false;

            // Woods all the way around, the same ones every time.
            var trees = new[] { "tree", "tree_02", "tree_03" }.Select(HouseView.Model).Where(t => t).ToList();
            if (trees.Count == 0) return;
            var random = new System.Random(1992);
            float Any(float from, float to) => Mathf.Lerp(from, to, (float)random.NextDouble());
            void Tree(float x, float z)
            {
                var root = new GameObject("Tree").transform;
                root.SetParent(transform, false);
                root.SetLocalPositionAndRotation(new Vector3(x, top, z), Quaternion.Euler(0, Any(0, 360), 0));
                root.localScale = Vector3.one * Any(1.1f, 1.9f);
                HouseView.AddModel(trees[random.Next(trees.Count)], root, Vector3.zero, grass);
            }
            for (float x = westReach - 8; x <= reach + 8; x += 4.5f)
                foreach (int side in new[] { -1, 1 }) Tree(x + Any(-1.5f, 1.5f), side * (back + Any(4.5f, 11)));
            for (float z = -back; z <= back; z += 4.5f)
                foreach (int side in new[] { -1, 1 })
                    Tree((side > 0 ? reach : westReach) + side * ((Mathf.Abs(z) < verge + 2 ? 18 : 0) + Any(3, 9)), z + Any(-1, 1));
            for (int i = 0; i < 9; i++) Tree(West + Any(1, StorageLot.Length - 2), -Any(verge + 3, back - 2)); // across from the storage lot
        }
    }
}
