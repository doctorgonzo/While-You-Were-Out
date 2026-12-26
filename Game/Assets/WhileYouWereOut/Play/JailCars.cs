using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The police cars taking people to the jail. Where one goes is settled before it sets off, so every game works that out for itself, and
    /// only has to be told where it began and how long ago. Everybody sees the same drive, and it's smooth from the back seat. (JailRide)
    /// </summary>
    public sealed partial class StreetLife
    {
        const float FromTheBack = 0.3f; // how loud its own siren is in there

        readonly List<int> _inTheBack = new List<int>();

        /// <summary>The one you're in the back of, or 0. It's kept for as long as you are, whatever's heard about it.</summary>
        public int RidingIn { get; set; }

        /// <summary>One of them, or null if it isn't around.</summary>
        public Transform JailCar(int id) => _pursuers.TryGetValue(id, out var car) && car.Ride != null ? car.Car.Root : null;

        void SetOff(Pursuer car)
        {
            car.Ride = new JailRide(new System.Numerics.Vector2(car.Now.fromX, car.Now.fromZ), car.Now.isParked ? car.Now.facing : (float?)null);
            // The one that was parked there is this one now, from the same frame on.
            if (car.Now.isParked) SharedPolice.For(_street).TakeCar(car.Now.parkedAt, car.Now.isSecond);
            var (at, yaw, _) = car.Ride.At(car.Now.so);
            (car.At, car.Yaw) = (At(at.X, at.Y), yaw);
            car.Car.Root.SetLocalPositionAndRotation(car.At, Quaternion.Euler(0, yaw, 0));
            car.Clock = new RideClock(car.Now.so);
            car.Cabin = CopCabin.Open(car.Car.Root);
            if (car.Cabin) car.Cabin.Seat(CopCar.Driver, $"{(car.Now.id % 2 == 0 ? "male" : "female")}_police_officer_{1 + car.Now.id % 3}");
        }

        void DriveToJail(int id, Pursuer car, bool dark, float dt)
        {
            car.Clock.Run(dt);
            bool on = car.Now.after != 0, mine = id == RidingIn;
            // It never drives off again with you in it, however long the server takes to say you're there.
            var (at, yaw, speed) = car.Ride.At(mine ? Mathf.Min(car.Clock.Now, car.Ride.Takes) : car.Clock.Now);
            (car.At, car.Yaw) = (At(at.X, at.Y), yaw);
            var parts = car.Car;
            parts.Root.SetLocalPositionAndRotation(car.At, Quaternion.Euler(0, yaw, 0));
            (parts.Lights.On, parts.Headlights.enabled) = (on, dark);
            car.Siren.volume = Mathf.MoveTowards(car.Siren.volume, on ? car.Loud * (mine ? FromTheBack : 1) : 0, car.Loud * dt / 0.6f);
            parts.Engine.pitch = 1.1f + 0.7f * speed / CarChase.Top;
            if (!car.Cabin) return;
            car.Cabin.LampOn = on;
            _inTheBack.Clear();
            if (_street.Passersby)
                foreach (var (which, key, _) in _street.Passersby.TakenIn())
                    if (which == id) _inTheBack.Add(key);
            int full = 0;
            if (_inTheBack.Count > 0)
                foreach (var (which, key, wears) in _street.Passersby.TakenIn())
                {
                    if (which != id || CopCar.SeatOf(_inTheBack, key, mine) is not (>= 0 and var seat)) continue;
                    car.Cabin.Seat(seat, wears);
                    full |= 1 << seat;
                }
            for (int seat = 0; seat < CopCar.Driver; seat++)
                if ((full & 1 << seat) == 0) car.Cabin.Seat(seat, null);
        }
    }
}
