using System;
using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The police cars after somebody's van, as the server has them, so everybody on the street sees the same chase. They're kept a little ahead
    /// of what was last heard, since a car at full speed covers a meter in the time it takes to hear about it. (docs/plan-cops.md)
    /// </summary>
    public sealed partial class StreetLife
    {
        const float AheadAtMost = 0.35f, SnapsPast = 9, StaysFor = 3;

        sealed class Pursuer
        {
            public Car Car;
            public OnlineHouse.CarText Now;
            public AudioSource Siren;
            public Vector3 At, CopAt;
            public float Yaw, Heard, Loud, SpeedWas;
            public bool WasOut;

            // Only for one that's taking somebody to the jail.
            public JailRide Ride;
            public RideClock Clock;
            public CopCabin Cabin;
            public Boarding Back; // whoever was driving, getting back in
            public float BackFor, Side, Leans; // the last two are for getting around something (RideAround)
        }

        readonly Dictionary<int, Pursuer> _pursuers = new Dictionary<int, Pursuer>();
        readonly List<int> _lostTrackOf = new List<int>();

        /// <summary>One of them's out of the car and this close, or at the door already.</summary>
        public bool IsPulledOver(Vector3 world, float meters)
        {
            foreach (var car in _pursuers.Values)
                if (car.Now.isOut && car.Now.after != 0 && Vector3.Distance(transform.TransformPoint(car.CopAt), world) < meters) return true;
            return false;
        }

        public void HearPursuit(OnlineHouse.CarText[] cars)
        {
            foreach (var now in cars ?? Array.Empty<OnlineHouse.CarText>())
            {
                if (Array.Exists(cars, c => c.was == now.id)) continue; // it's got somebody in the back, and another number
                if (!_pursuers.TryGetValue(now.id, out var car) && now.was != 0 && _pursuers.TryGetValue(now.was, out car))
                {
                    _pursuers.Remove(now.was);
                    _pursuers[now.id] = car;
                    car.Now = now;
                    SetOff(car);
                }
                else if (car == null)
                {
                    _pursuers[now.id] = car = new Pursuer { Car = MakeCar(true), At = At(now.x, now.z), CopAt = At(now.copX, now.copZ) + Vector3.up * now.copY, Yaw = now.yaw };
                    car.Siren = Sounds.Loop("siren", car.Car.Root, Vector3.up * 1.5f);
                    (car.Siren.minDistance, car.Siren.maxDistance, car.Siren.dopplerLevel) = (12, Police.SirensFor * Police.Speed + 30, 0.4f);
                    (car.Loud, car.Siren.volume) = (car.Siren.volume, 0);
                    car.Siren.Play();
                    car.Now = now;
                    if (now.lot < 0) SetOff(car);
                }
                car.Clock?.Hear(now.so, now.rate);
                (car.Now, car.Heard) = (now, _street.Passersby.News.Now);
            }
            _lostTrackOf.Clear();
            foreach (var (id, car) in _pursuers)
                if (id != RidingIn && (cars == null || !Array.Exists(cars, c => c.id == id))) _lostTrackOf.Add(id);
            foreach (int id in _lostTrackOf) Forget(id);
        }

        void Forget(int id)
        {
            var car = _pursuers[id];
            Destroy(car.Car.Root.gameObject);
            if (car.Car.Out != null) Destroy(car.Car.Out.Body.gameObject);
            _pursuers.Remove(id);
        }

        void RunPursuit(bool dark, float dt)
        {
            _lostTrackOf.Clear();
            foreach (var (id, car) in _pursuers)
            {
                float age = _street.Passersby.News.Now - car.Heard;
                if (age > StaysFor && id != RidingIn)
                {
                    _lostTrackOf.Add(id); // the server's gone
                    continue;
                }
                if (car.Ride != null)
                {
                    DriveToJail(id, car, dark, dt);
                    continue;
                }
                var now = car.Now;
                var to = At(now.x, now.z) + Quaternion.Euler(0, now.yaw, 0) * Vector3.forward * (now.speed * Mathf.Min(age, AheadAtMost));
                car.At = Vector3.Distance(car.At, to) > SnapsPast ? to : Vector3.Lerp(car.At, to, 1 - Mathf.Exp(-10 * dt));
                car.Yaw = Mathf.LerpAngle(car.Yaw, now.yaw, 1 - Mathf.Exp(-9 * dt));
                var parts = car.Car;
                parts.Root.SetLocalPositionAndRotation(car.At, Quaternion.Euler(0, car.Yaw, 0));
                bool on = now.after != 0;
                (parts.Lights.On, parts.Headlights.enabled) = (on, dark);
                if (parts.RoofLight) parts.RoofLight.SetActive(on);
                // Off once they're out of it. The lights stay on.
                car.Siren.volume = Mathf.MoveTowards(car.Siren.volume, now.siren && !now.isOut ? car.Loud : 0, car.Loud * dt / 0.6f);
                parts.Engine.pitch = 1.1f + 0.7f * now.speed / CarChase.Top;
                if (car.SpeedWas > 6 && now.speed < car.SpeedWas - 2) Sounds.Play("van_brake", parts.Root.position);
                car.SpeedWas = Mathf.MoveTowards(car.SpeedWas, now.speed, 6 * dt);
                if (now.speed > car.SpeedWas || now.speed < 3) car.SpeedWas = now.speed;
                ShowDriver(car, dark, dt);
            }
            foreach (int id in _lostTrackOf) Forget(id);
        }

        /// <summary>Whoever was driving, once they're out: running for the van, pulling at its door, or standing over somebody.</summary>
        void ShowDriver(Pursuer car, bool dark, float dt)
        {
            var (now, parts) = (car.Now, car.Car);
            if (!now.isOut)
            {
                if (parts.Out != null) Destroy(parts.Out.Body.gameObject);
                (parts.Out, car.WasOut) = (null, false);
                return;
            }
            var to = At(now.copX, now.copZ) + Vector3.up * now.copY;
            bool isNew = !car.WasOut;
            car.CopAt = isNew || Vector3.Distance(car.CopAt, to) > 6 ? to : Vector3.Lerp(car.CopAt, to, 1 - Mathf.Exp(-9 * dt));
            parts.Out ??= Make($"{(now.id % 2 == 0 ? "male" : "female")}_police_officer_{1 + now.id % 3}");
            car.WasOut = true;
            if (isNew)
            {
                Sounds.Play("van_door", transform.TransformPoint(car.CopAt) + Vector3.up);
                Sounds.Play("police_radio", transform.TransformPoint(car.CopAt) + Vector3.up * 1.4f);
            }
            parts.Out.Body.Doing = !now.holds ? null : now.after == 0 ? "freeze_point" : "shove";
            Show(parts.Out, car.CopAt, now.copYaw, dark ? RobberFlags.Light : 0, dt);
        }
    }
}
