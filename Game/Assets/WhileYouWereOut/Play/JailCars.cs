using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The police cars taking people to the jail. Where one goes is settled before it sets off, so every game works that out for itself, and
    /// only has to be told where it began, how far along it is, and how far it's had to move over. Everybody sees the same drive, and it's smooth from the back seat. (JailRide)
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
            car.Ride = new JailRide(new System.Numerics.Vector2(car.Now.fromX, car.Now.fromZ), car.Now.isParked ? car.Now.facing : (float?)null, car.Now.comes);
            // The one that was parked there is this one now, from the same frame on.
            if (car.Now.parkedAt >= 0 && car.Now.isParked) SharedPolice.For(_street).TakeCar(car.Now.parkedAt, car.Now.isSecond);
            (car.Side, car.Leans) = (car.Now.side, car.Now.leans);
            var (at, yaw, _) = RideAround.Beside(car.Ride.At(car.Now.so), car.Side, car.Leans);
            (car.At, car.Yaw) = (At(at.X, at.Y), yaw);
            car.Car.Root.SetLocalPositionAndRotation(car.At, Quaternion.Euler(0, yaw, 0));
            car.Clock = new RideClock(car.Now.so);
            car.Cabin = CopCabin.Open(car.Car.Root);
            if (car.Car.Out == null) SeatDriver(car);
            else
            {
                // They'd got out to get hold of somebody.
                var from = (Quaternion.Euler(0, -yaw, 0) * (car.CopAt - car.At)).ToRules();
                from.Y = 0;
                (car.Back, car.BackFor) = (Boarding.CopsOwn(from), 0);
            }
        }

        static void SeatDriver(Pursuer car)
        {
            int id = car.Now.was != 0 ? car.Now.was : car.Now.id; // the same one as before
            if (car.Cabin) car.Cabin.Seat(CopCar.Driver, $"{(id % 2 == 0 ? "male" : "female")}_police_officer_{1 + id % 3}");
        }

        /// <summary>Back in the car before it goes, however far they'd run.</summary>
        void GetBackIn(Pursuer car, bool dark, float dt)
        {
            const float by = JailRide.Loads - 0.2f;
            float hurries = Mathf.Max(1, car.Back.Takes / by);
            if ((car.BackFor += dt * hurries) >= car.Back.Takes)
            {
                Destroy(car.Car.Out.Body.gameObject);
                (car.Car.Out, car.Back, car.WasOut) = (null, null, false);
                SeatDriver(car);
                return;
            }
            var (local, way, slides) = car.Back.At(car.BackFor);
            car.CopAt = car.At + Quaternion.Euler(0, car.Yaw, 0) * local.ToUnity();
            car.Car.Out.Body.Doing = null;
            Show(car.Car.Out, car.CopAt, car.Yaw + Mathf.Atan2(way.X, way.Z) * Mathf.Rad2Deg, (slides ? RobberFlags.Crouched : 0) | (dark ? RobberFlags.Light : 0), dt);
        }

        void DriveToJail(int id, Pursuer car, bool dark, float dt)
        {
            car.Clock.Run(dt);
            float eases = 1 - Mathf.Exp(-9 * dt);
            (car.Side, car.Leans) = (Mathf.Lerp(car.Side, car.Now.side, eases), Mathf.Lerp(car.Leans, car.Now.leans, eases));
            bool on = car.Now.after != 0, mine = id == RidingIn;
            // It never drives off again with you in it, however long the server takes to say you're there.
            var (at, yaw, speed) = RideAround.Beside(car.Ride.At(mine ? Mathf.Min(car.Clock.Now, car.Ride.Takes) : car.Clock.Now), car.Side, car.Leans);
            speed *= car.Now.rate;
            (car.At, car.Yaw) = (At(at.X, at.Y), yaw);
            var parts = car.Car;
            parts.Root.SetLocalPositionAndRotation(car.At, Quaternion.Euler(0, yaw, 0));
            (parts.Lights.On, parts.Headlights.enabled) = (on, dark);
            car.Siren.volume = Mathf.MoveTowards(car.Siren.volume, on ? car.Loud * (mine ? FromTheBack : 1) : 0, car.Loud * dt / 0.6f);
            parts.Engine.pitch = 1.1f + 0.7f * speed / CarChase.Top;
            if (car.Back != null) GetBackIn(car, dark, dt);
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
