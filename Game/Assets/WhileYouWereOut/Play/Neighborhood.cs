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
    public sealed partial class Neighborhood : MonoBehaviour
    {
        public const string StreetName = "Larceny Lane";
        const int DevelopersNumber = 420; // on your own house, while playing in the editor
        public const float RoadHalf = Road.Half, Plot = Road.Plot;
        const float SeeInside = 24, SeeThings = 42;

        public sealed class Lot
        {
            public int Number;
            public bool IsMine, CanRob, HasSign, Taped, Insured;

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

        /// <summary>As far along the street as you can go.</summary>
        public float End => Road.NorthEnd(_perSide);

        /// <summary>The middle of the storage lot, on the road.</summary>
        static readonly Vector3 StorageAt = new Vector3(-StorageLot.Length / 2, 0, 0);

        /// <summary>How far along the street the phone booth is.</summary>
        public const float PayphoneAt = -2.5f;

        /// <summary>Everything in every house is put out and lit, however far off. For the wall of screens, which looks at all of it.</summary>
        public bool ShowAll { get; set; }

        public bool IsCentered(Lot lot) => lot == _centered;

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

        /// <summary>Lots are numbered along the road, with even ones on the outside of the square. Without a plan, you're offline.</summary>
        public static Neighborhood Open(HouseLayout mine, OnlineHouse.StreetPlan plan = null)
        {
            int myLot = plan?.MyLot ?? 2, last = plan == null ? myLot : plan.Neighbors.Select(n => n.Lot).Append(myLot).Max();
            var street = new GameObject("Neighborhood").AddComponent<Neighborhood>();
            street._perSide = Patrols.SideOf(last);
            street.BuildGround();
            street.Crews = CrewsAtWork.Open(street);
            street.Life = StreetLife.Open(street, street._perSide);
            Skins.MyLot = myLot;
            street.Storage = StorageYard.Build(street.transform, StorageAt.x, myLot);
            for (int i = 0; i < street._perSide * 2; i++)
            {
                bool isMine = i == myLot;
                var (corner, yaw) = Road.Lot(i);
                var neighbor = plan?.Neighbors.Find(n => n.Lot == i);
                var lot = new Lot
                {
                    IsMine = isMine, HasSign = i == plan?.YardLot,
                    Neighbor = neighbor,
                    Insured = neighbor?.Insured == true,
                    CanRob = !isMine && (neighbor == null || neighbor.CanRob), Taped = isMine ? plan?.MyTaped == true : neighbor?.Taped == true,
                    Number = isMine && Application.isEditor ? DevelopersNumber : (isMine ? plan?.MyNumber : neighbor?.Number) is int given and > 0 ? given : AddressOf(i),
                    House = isMine ? mine : neighbor != null ? neighbor.House : StandIns.For(i),
                    Yaw = yaw, At = new Vector3(corner.X, 0, corner.Y),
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
            if (lot == null || !lot.SprinklersOn) return false;
            var (along, left) = Road.From(p.x, p.z);
            return Rules.Front.Sprays(NumberOf(lot), along, p.y, left);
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
        public Lot LotAt(Vector3 p) => Mathf.Abs(Road.From(p.x, p.z).left) < Road.Edge ? null : LotBeside(p);

        /// <summary>The lot on this side of the road, level with this spot, or null at the corners and past the ends.</summary>
        public Lot LotBeside(Vector3 p)
        {
            var (along, left) = Road.From(p.x, p.z);
            int house = Road.HouseAt(along);
            return house < 0 || house >= _perSide || Mathf.Abs(left) > Road.Back ? null : _lots[house * 2 + (left > 0 ? 0 : 1)];
        }

        /// <summary>Lights what's worth lighting from here, and leaves out what's too far off to see.</summary>
        public void Look(Vector3 eyes, bool dark)
        {
            if (Time.time < _nextLook) return;
            _nextLook = Time.time + 0.25f;
            var here = transform.InverseTransformPoint(eyes);
            float inside = SeeInside * Settings.Reach, things = SeeThings * Settings.Reach;
            Storage.SetLamps(dark && (here - StorageAt).magnitude < StorageLot.Length / 2 + SeeThings);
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

        readonly List<(float along, float left)> _cars = new List<(float, float)>();

        /// <summary>True if one of the parked cars is here.</summary>
        public bool HitsCar(Vector3 p)
        {
            var (along, left) = Road.From(p.x, p.z);
            return Crews.IsInTheWay(p) || _cars.Any(c => Mathf.Abs(along - c.along) < 2.3f && Mathf.Abs(left - c.left) < 1);
        }

        /// <summary>True on the road, or this much over the curb, and not past either end.</summary>
        public bool IsRoad(Vector3 p, float over)
        {
            var (along, left) = Road.From(p.x, p.z);
            return Mathf.Abs(left) < RoadHalf + over && along > Road.WestEnd + 1 && along < End - 1;
        }
    }
}
