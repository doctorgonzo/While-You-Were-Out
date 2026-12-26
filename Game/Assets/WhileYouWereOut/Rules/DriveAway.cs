using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>Where a burglar's van is, on the lot's own terms, and how fast it's going. Never changed, only swapped for another.</summary>
    public sealed class JobVan
    {
        /// <summary>The same as the van out on the street has. (YourVan)</summary>
        public const float TopSpeed = 10, Pull = 5, TurningCircle = 4.2f;

        public readonly Vector3 At;
        public readonly float Yaw, Speed;

        public JobVan(Vector3 at, float yaw, float speed) => (At, Yaw, Speed) = (at, yaw, speed);

        /// <summary>Whether it's where every house has it, as near as anybody could see.</summary>
        public static bool IsUsual(JobVan van, Vector3 usual) => Vector3.Distance(van.At, usual) < 0.1f && Math.Abs((van.Yaw - 270 + 540) % 360 - 180) < 1;

        public IEnumerable<Vector3> Corners
        {
            get
            {
                var ahead = HouseLayout.Facing(Yaw);
                var side = new Vector3(ahead.Z, 0, -ahead.X);
                foreach (int along in new[] { 1, -1 })
                    foreach (int across in new[] { 1, -1 }) yield return At + ahead * (Parking.HalfLong * along) + side * (Parking.HalfWide * across);
            }
        }
    }

    /// <summary>
    /// Getting in the van and driving away with the job still going: it's over once the whole van's off the lot. Until then the police can drag them
    /// out of it, and they can get out again. Off for anybody the server hasn't said it's on for. (docs/plan-seamless.md, step 4)
    /// </summary>
    public sealed partial class BreakIn
    {
        /// <summary>Besides the driver's, which is 0: 1 is up front, and 2 and 3 are in the back.</summary>
        public const int MostSeats = 3;

        const float GetsOutAt = 1, LooksInVan = 5, OverCurb = 0.8f, FarCurb = 11, PulledFrom = CuffReach + Parking.HalfWide + 0.2f;

        readonly Dictionary<int, JobVan> _vans = new Dictionary<int, JobVan>();
        readonly HashSet<int> _heardStart = new HashSet<int>();

        /// <summary>A crew shares one van, and anybody else has their own.</summary>
        int VanKey(Robber robber) => robber.Crew != 0 ? robber.Crew : -1 - Robbers.IndexOf(robber);

        /// <summary>The van they came in, wherever on the lot it's got to.</summary>
        public JobVan VanOf(Robber robber)
        {
            lock (_vans) return _vans.TryGetValue(VanKey(robber), out var van) ? van : new JobVan(House.Van, 270, 0);
        }

        void PutVan(Robber robber, JobVan van)
        {
            lock (_vans) _vans[VanKey(robber)] = van;
        }

        /// <summary>
        /// Whoever has it parked it here, before going in or while the rest of their crew were in there. Not from under anybody who's sitting in it.
        /// </summary>
        public void BringVan(Robber robber, JobVan to)
        {
            var van = VanOf(robber);
            if (van.At == to.At && van.Yaw == to.Yaw || Aboard(robber).Any()) return;
            PutVan(robber, to);
            _heardStart.Remove(VanKey(robber)); // that was the last time it left
        }

        /// <summary>Nobody's heard from whoever's driving, so it rolls to a stop. They're still at the wheel, and the rest can get out.</summary>
        public void StopVan(Robber robber)
        {
            var van = VanOf(robber);
            if (van.Speed > 0) PutVan(robber, new JobVan(van.At, van.Yaw, 0));
        }

        /// <summary>Whoever has the van was done with the job already, and drove off with them in it.</summary>
        public bool TryRideOff()
        {
            if (Over || Me.Seat <= 0) return false;
            Outcome = Outcome.Escaped;
            return true;
        }

        /// <summary>Driven off the lot, and not back yet.</summary>
        public bool IsVanGone(Robber robber) => VanOf(robber).Corners.All(IsPast);

        bool ShareVan(Robber a, Robber b) => a == b || a.Crew != 0 && a.Crew == b.Crew;

        /// <summary>Whoever's in a van with them, and them too if they're in it, as places in Robbers.</summary>
        public IEnumerable<int> Aboard(Robber robber) => Enumerable.Range(0, Robbers.Count).Where(r => !Robbers[r].Left && Robbers[r].Seat >= 0 && ShareVan(Robbers[r], robber));

        /// <summary>Whether somebody drove this one off the lot with them in it.</summary>
        public bool LeftWithMe(int robber) => Me.Seat >= 0 && Me.Outcome == Outcome.Escaped && Robbers[robber].Outcome == Outcome.Escaped && Robbers[robber].Seat >= 0 && ShareVan(Robbers[robber], Me);

        /// <summary>
        /// Whether the van's been given time to start. A game can hear that the police have pulled up a moment late, so whoever was leaving right
        /// then still gets to.
        /// </summary>
        bool HasStarted => !(CopsAbout && Time > (PoliceHere && !PoliceGaveUp ? _copsAt : ChasedAt) + JustPulledUp && (Me.ByVanAt < 0 || Me.Time - Me.ByVanAt < HurriedStart * 0.9f));

        /// <summary>Gets in: 0 is the driver's seat, which is the only one for whoever has the van. For the rest of a crew, it's one of the others.</summary>
        public bool TryGetIn(int seat)
        {
            if (Over || Proving || !Me.DrivesAway || Me.Customer || Me.Seat >= 0 || IsStuck || Held >= 0 || !NearVan || seat < 0 || seat > MostSeats || seat == 0 == Me.RidesAlong) return false;
            // Nobody gets in one that's going by.
            if (VanOf(Me).Speed > GetsOutAt || seat == 0 && !HasStarted) return false;
            if (Aboard(Me).Any(r => Robbers[r].Seat == seat)) return false;
            Me.Seat = seat;
            SitTight(Me);
            if (seat == 0) HearVan();
            Did?.Invoke("getin " + seat);
            return true;
        }

        /// <summary>The van, if it can be on the job right where it was parked, in the house's terms. Null if it's too far off or up on the grass, and it goes in the usual spot.</summary>
        public static JobVan CanStay(Vector3 at, float yaw)
        {
            var van = new JobVan(new Vector3(at.X, 0, at.Z), yaw, 0);
            const float near = -HouseLayout.Yard, far = HouseLayout.LotSize + HouseLayout.Yard;
            bool outside = Vector2.Distance(new Vector2(at.X, at.Z), new Vector2(Math.Clamp(at.X, near, far), Math.Clamp(at.Z, near, far))) <= Parking.WithinReach;
            return outside && !IsAway(van) && van.Corners.All(IsOnRoad) ? van : null; // off the road, it couldn't be driven away
        }

        /// <summary>The server's word on where a van is, for whoever isn't driving it or got it wrong.</summary>
        public void HearVanAt(JobVan van)
        {
            PutVan(Me, van);
            if (Me.Seat >= 0) SitTight(Me);
        }

        readonly Dictionary<int, int> _seats = new Dictionary<int, int>(); // everybody else's, by their slot

        /// <summary>And on who's in which seat. Slot 0 is whoever's game this is.</summary>
        public void HearSeat(int slot, int seat)
        {
            if (slot == 0) Me.Seat = seat;
            else _seats[slot] = seat;
        }

        /// <summary>The seat somebody else is in, or -1.</summary>
        public int SeatOf(int slot) => _seats.TryGetValue(slot, out int seat) ? seat : -1;

        /// <summary>The seat they'd get from where they're standing, or -1 with none left: one in the back from behind, or up front, and the other if that's taken.</summary>
        public int SeatFrom(bool back)
        {
            if (!Me.RidesAlong) return 0;
            foreach (int seat in back ? new[] { 2, 3, 1 } : new[] { 1, 2, 3 })
                if (!Mates.Any(m => SeatOf(m) == seat)) return seat;
            return -1;
        }

        /// <summary>How long the van's door has to be held before they're in.</summary>
        public float GetsInAfter => Me.RidesAlong || !CopsAbout ? 0 : HurriedStart;

        /// <summary>Whether they got away by driving off in it, or riding along.</summary>
        public bool DroveOff => Outcome == Outcome.Escaped && Me.Seat >= 0;

        /// <summary>The whole of it is past the edge of the lot.</summary>
        public static bool IsAway(JobVan van) => van.Corners.All(IsPast);

        /// <summary>Where getting out puts them: beside it, on the house's side.</summary>
        public Vector3 StepOut
        {
            get
            {
                var van = VanOf(Me);
                var ahead = HouseLayout.Facing(van.Yaw);
                var side = new Vector3(ahead.Z, 0, -ahead.X) * (Parking.HalfWide + 0.5f);
                return side.Z >= 0 ? van.At + side : van.At - side;
            }
        }

        /// <summary>Gets out again, and the job's still on. Not while it's moving.</summary>
        public bool TryGetOut()
        {
            if (Over || Me.Seat < 0 || VanOf(Me).Speed > GetsOutAt) return false;
            var at = StepOut;
            LeaveSeat(Me);
            var me = States[Me.Id];
            me.Position = at;
            States[Me.Id] = me;
            Did?.Invoke("getout");
            return true;
        }

        /// <summary>Nobody's at the wheel once the driver's out of it, however that came about.</summary>
        void LeaveSeat(Robber robber)
        {
            if (robber.Seat == 0)
            {
                var van = VanOf(robber);
                if (van.Speed > 0) PutVan(robber, new JobVan(van.At, van.Yaw, 0));
                _heardStart.Remove(VanKey(robber));
            }
            robber.Seat = -1;
        }

        void SitTight(Robber robber)
        {
            var van = VanOf(robber);
            var there = States[robber.Id];
            (there.Position, there.Yaw) = (van.At, van.Yaw);
            States[robber.Id] = there;
        }

        /// <summary>Whether a van could have got there in that long, on the road and not through anybody's yard.</summary>
        public static bool CanRoll(JobVan from, Vector3 to, float yaw, float dt)
        {
            float far = Flat(to - from.At).Length(), turned = Math.Abs(((yaw - from.Yaw) % 360 + 540) % 360 - 180) * MathF.PI / 180;
            // Asked this way round, so something that isn't a number is no.
            if (!(dt > 0 && far / dt <= Math.Min(JobVan.TopSpeed, from.Speed + JobVan.Pull * dt) + 0.1f)) return false;
            if (!(turned <= far / JobVan.TurningCircle * 1.1f + 0.01f)) return false; // it doesn't spin on the spot
            return new JobVan(to, yaw, 0).Corners.All(IsOnRoad);
        }

        static bool IsOnRoad(Vector3 corner) => IsPast(corner) || corner.Z < OverCurb - HouseLayout.Yard - Sidewalk;

        const float Sidewalk = Road.Edge - Road.Half;

        /// <summary>Past either side of the lot, or over the road from it.</summary>
        static bool IsPast(Vector3 p) => p.X < -HouseLayout.Yard || p.X > HouseLayout.LotSize + HouseLayout.Yard || p.Z < -HouseLayout.Yard - FarCurb;

        /// <summary>The driver's own report of where it is now. Everybody in it goes with it, and off the lot, that's all of them away.</summary>
        public bool TryRoll(Vector3 to, float yaw, float dt)
        {
            if (Over || Me.Seat != 0 || !CanRoll(VanOf(Me), to, yaw, dt)) return false;
            var driver = Me;
            PutVan(driver, new JobVan(new Vector3(to.X, 0, to.Z), yaw, Flat(to - VanOf(driver).At).Length() / dt));
            foreach (int r in Aboard(driver)) if (Robbers[r] != driver) SitTight(Robbers[r]);
            MoveRobber(VanOf(driver).At, yaw, 0, RobberFlags.None, dt);
            if (Over) return true; // dragged out of it, and that did happen
            HearVan();
            if (!IsAway(VanOf(driver))) return true;
            Pursued = _heardStart.Contains(VanKey(driver));
            foreach (int r in Aboard(driver).ToList())
                if (Robbers[r].Outcome == Outcome.InProgress) Robbers[r].Outcome = Outcome.Escaped;
            return true;
        }

        /// <summary>The rest of a crew sit there while time goes by.</summary>
        public bool TrySit(float dt)
        {
            if (Over || Me.Seat < 0) return false;
            var van = VanOf(Me);
            if (Me.Seat == 0 && van.Speed > GetsOutAt) return false; // that's for the one driving to say
            MoveRobber(van.At, van.Yaw, 0, RobberFlags.None, dt);
            return true;
        }

        /// <summary>Whether any of the police know it's leaving, from when it starts until it's gone.</summary>
        void HearVan()
        {
            int acting = Acting;
            foreach (int r in Aboard(Robbers[acting]).ToList())
            {
                Acting = r;
                if (IsVanHeard) _heardStart.Add(VanKey(Me));
            }
            Acting = acting;
        }
    }
}
