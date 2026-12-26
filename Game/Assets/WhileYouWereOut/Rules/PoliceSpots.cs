using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Where the police stop outside a house. It used to be the same spot every time, whoever's van was in it. Now whoever keeps the time picks
    /// the nearest room there is, and everybody's told, so the car, the officers, and whoever drives off in it are all in the one place.
    /// </summary>
    public sealed partial class BreakIn
    {
        /// <summary>How far behind the one in front the wagon stops.</summary>
        public const float WagonBehind = 7;

        const float PicksFrom = 14, Looks = 0.2f, FarthestOff = 34; // seconds till they're here, seconds, and meters

        /// <summary>Everybody's van, on the map. The server fills it in, and it needs no locks.</summary>
        public Func<IReadOnlyList<InTheRoad>> InRoadNow = () => Array.Empty<InTheRoad>();

        readonly float[] _spots = { 0, SecondCar, SecondCar + WagonBehind };
        float _spotsAt = float.MinValue;

        /// <summary>How far behind the usual spot each of them stops: the first car, the second, and the wagon. (Police.Coming)</summary>
        public float SpotOf(int car) => _spots[car];

        /// <summary>The server's word on it.</summary>
        public void HearSpots(float first, float second, float wagon) => (_spots[0], _spots[1], _spots[2]) = (first, second, wagon);

        /// <summary>Till they've stopped, somebody can still park there.</summary>
        void PickSpots(bool now = false)
        {
            if (PoliceTake == null || OnLot < 0 || PoliceAt == float.MaxValue || PoliceAt - Time > PicksFrom || PoliceGaveUp) return;
            if (!now && Time - _spotsAt < Looks && Time >= _spotsAt) return;
            _spotsAt = Time;
            LearnTheHouse();
            var things = new List<InTheRoad>(InRoadNow());
            foreach (var car in ParkedCars.Near(Road.From(Road.Lot(OnLot).at.X, Road.Lot(OnLot).at.Y).along))
                things.Add(new InTheRoad { At = Road.At(car.Along, car.Left), Yaw = Road.Turned(car.Along, car.Yaw), HalfWide = car.HalfWide, HalfLong = car.HalfLong });
            if (!PoliceHere) _spots[0] = Pick(0, 0, both: true);
            bool two = CopsSent > Responders;
            if (!two || Time < _copJoined[Responders])
            {
                _spots[1] = Pick(1, _spots[0] + SecondCar, both: false);
                if (two)
                    for (int i = Responders; i < CopsSent; i++)
                        if (CopThinks[i] == CopMind.Waiting) Cops[i].Position = OutOf(i);
            }
            _spots[2] = Pick(2, _spots[two ? 1 : 0] + WagonBehind, both: false);

            float Pick(int car, float usual, bool both)
            {
                // The same as before if it's still all right, so it isn't forever changing its mind.
                foreach (float gap in new[] { 0.8f, 0.2f })
                {
                    if ((both || _spots[car] >= usual - 0.01f) && _spots[car] <= usual + FarthestOff && CanStop(car, _spots[car], things, gap > 0.5f && _spots[car] != usual ? 0.2f : gap)) return _spots[car];
                    for (float off = 0; off <= FarthestOff; off += 0.5f)
                        for (int way = 1; way >= (both && off > 0 ? -1 : 1); way -= 2)
                            if (CanStop(car, usual + way * off, things, gap)) return usual + way * off;
                }
                return usual;
            }
        }

        /// <summary>Whether one of them fits there, on the road, with somewhere for whoever's in it to get out.</summary>
        bool CanStop(int car, float spot, List<InTheRoad> things, float gap)
        {
            var (at, yaw) = OnMap(car, spot);
            float half = car == 2 ? 2.8f : 2.4f;
            var (along, _) = Road.From(at.X, at.Y);
            if (Road.SideAt(along) != Road.SideAt(Road.From(Road.Lot(OnLot).at.X, Road.Lot(OnLot).at.Y).along)) return false;
            float turn = yaw * MathF.PI / 180;
            Vector2 ahead = new Vector2(MathF.Sin(turn), MathF.Cos(turn)), right = new Vector2(ahead.Y, -ahead.X);
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 })
                    if (!Road.IsTarmac(at + right * x * 0.9f + ahead * z * half, 0.8f)) return false;
            foreach (var thing in things)
                if (Parking.Overlap(at, yaw, thing.At, thing.Yaw, 0.97f, half, thing.HalfWide, thing.HalfLong, gap)) return false;
            if (car == 2) return true;
            for (int i = 0; i < 2; i++)
            {
                var door = OutOf(car * 2 + i, spot);
                if (!_copMap.IsFree(door)) return false;
                var stands = Road.OutOfLot(OnLot, door.X, door.Z);
                foreach (var thing in things)
                    if (Parking.Overlap(stands, yaw, thing.At, thing.Yaw, 0.25f, 0.25f, thing.HalfWide, thing.HalfLong, 0)) return false;
            }
            return true;
        }

        (Vector2 at, float yaw) OnMap(int car, float spot)
        {
            var at = Police.Coming(OnLot, House.Van, 0, car == 0 && Answering?.OtherWay == true, out float yaw, spot);
            return (Road.OutOfLot(OnLot, at.X, at.Z), (yaw + Road.Lot(OnLot).yaw + 360) % 360);
        }

        /// <summary>Where one of them stands when they've just got out, on the house's side of the car they came in.</summary>
        Vector3 OutOf(int cop, float? spot = null)
        {
            bool otherWay = cop / 2 == 0 && Answering?.OtherWay == true;
            var car = Police.Coming(OnLot, House.Van, 0, otherWay, out float yaw, spot ?? _spots[cop / 2]);
            float turn = (yaw - (otherWay ? 90 : 270)) * MathF.PI / 180, x = cop % 2 == 0 ? -0.6f : 0.6f, z = 1.3f;
            return car + new Vector3(x * MathF.Cos(turn) + z * MathF.Sin(turn), 0, z * MathF.Cos(turn) - x * MathF.Sin(turn));
        }

        Vector3 CarAt(int car) => Police.Coming(OnLot, House.Van, 0, car == 0 && Answering?.OtherWay == true, out _, _spots[car]);
    }
}
