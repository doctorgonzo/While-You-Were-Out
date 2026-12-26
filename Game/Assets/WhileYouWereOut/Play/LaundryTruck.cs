using System;
using UnityEngine;
using WhileYouWereOut.Rules;
using V2 = System.Numerics.Vector2;

namespace WhileYouWereOut.Play
{
    /// <summary>The jail's laundry truck, whoever drives it, and the carts. LaundryRun says where they all are, and this draws them. (docs/plan-jailbreak.md, step 1)</summary>
    public sealed class LaundryTruck : MonoBehaviour
    {
        const float SeeTruck = 160, SeeCarts = 60, Bed = 0.8f, Ajar = 105;

        Transform _truck, _left, _right;
        Quaternion _leftShut, _rightShut;
        readonly Transform[] _carts = new Transform[3];
        Collider _solid;
        RobberBody _driver;
        AudioSource _engine, _rolls;
        float _doors;
        bool _wereOpen, _toldOnce;
        long _trip;
        int _last, _next = -1;

        public LaundryRun.Scene Scene { get; private set; }

        /// <summary>A bit for each cart somebody could climb into right now.</summary>
        public int Home { get; private set; }

        public static LaundryTruck Build(Transform street)
        {
            var made = new GameObject("Laundry").AddComponent<LaundryTruck>();
            made.transform.SetParent(street, false);
            made._truck = Make("laundry_truck", made.transform);
            Wheels.Add(made._truck, LaundryRun.HalfWide, LaundryRun.HalfLong);
            (made._left, made._right) = (Part(made._truck, "laundry_truck_back_door_left"), Part(made._truck, "laundry_truck_back_door_right"));
            if (made._left) made._leftShut = made._left.localRotation;
            if (made._right) made._rightShut = made._right.localRotation;
            made._solid = Solid(made._truck, new Vector3(LaundryRun.HalfWide * 2, 2.9f, LaundryRun.HalfLong * 2), Layers.Solid);
            made._engine = Sounds.Loop("laundry_truck_idle", made._truck, new Vector3(0, 1, 2));
            (made._engine.minDistance, made._engine.maxDistance) = (3, 34);
            for (int i = 0; i < made._carts.Length; i++)
            {
                made._carts[i] = Make("jail_laundry_cart", made.transform);
                Solid(made._carts[i], new Vector3(1.5f, 1, 0.85f), Layers.Glass);
            }
            made._rolls = Sounds.Loop("laundry_cart_roll_loop", made.transform, Vector3.zero);
            made._rolls.maxDistance = 16;
            return made;
        }

        static Transform Make(string model, Transform parent)
        {
            var spot = new GameObject(model).transform;
            spot.SetParent(parent, false);
            if (HouseView.Model(model)) HouseView.AddModel(HouseView.Model(model), spot, Vector3.zero, Color.white);
            return spot;
        }

        static Transform Part(Transform of, string name) => Array.Find(of.GetComponentsInChildren<Transform>(true), t => t.name == name);

        static Collider Solid(Transform on, Vector3 size, int layer)
        {
            var box = Look.Box("Solid", on, new Vector3(0, size.y / 2, 0), size, Color.gray, layer);
            box.GetComponent<Renderer>().enabled = false;
            return box.GetComponent<Collider>();
        }

        /// <summary>What the server says about the carts. It only says so to people near the jail.</summary>
        public void Hear(OnlineHouse.StationText now) => (_trip, _last, _next, _toldOnce) = (now.trip, now.last, now.next, true);

        static Vector3 Up(V2 at, float up = 0) => new Vector3(at.X, up, at.Y);

        /// <summary>Where you are if you're in one of the carts: how far that's got, and whether it's in the truck.</summary>
        public (Vector3 at, float yaw, bool truck) Hidden(int cart, bool boarded)
        {
            var now = Scene;
            if (boarded || now.InTruck == cart) return (Up(now.Truck), now.TruckYaw, true);
            if (now.Pushing == cart) return (Up(now.CartAt), now.CartYaw, false);
            return (Up(LaundryRun.Carts[cart].at), LaundryRun.Carts[cart].yaw, false);
        }

        public void Run(DateTime town, Vector3 here, float dt)
        {
            var (trip, into) = LaundryRun.Now(town);
            if (!_toldOnce) _trip = trip;
            // It's set off again since the server last said, so what he picked is what he took.
            for (int missed = 0; _trip < trip && missed < 6; missed++) (_last, _next, _trip) = (_next >= 0 ? _next : LaundryRun.Usual(_last), -1, _trip + 1);
            var now = Scene = LaundryRun.At(into, _last, _next);
            Home = LaundryRun.Home(into, _last, _next);

            bool near = Vector3.Distance(here, Up(now.Truck)) < SeeTruck;
            if (_truck.gameObject.activeSelf != near) _truck.gameObject.SetActive(near);
            if (near)
            {
                _truck.localPosition = Up(now.Truck);
                _truck.localRotation = Quaternion.Euler(0, now.TruckYaw, 0);
                if (_solid.enabled == now.Moving) _solid.enabled = !now.Moving; // Traffic sees to it while it's going, the same as any other
                bool open = now.DoorsOpen;
                if (open != _wereOpen) Sounds.Play("laundry_truck_doors", _truck.TransformPoint(new Vector3(0, 1.5f, -LaundryRun.HalfLong)));
                _wereOpen = open;
                _doors = Mathf.MoveTowards(_doors, open ? 1 : 0, dt * 2);
                if (_left) _left.localRotation = Quaternion.Euler(0, -Ajar * _doors, 0) * _leftShut;
                if (_right) _right.localRotation = Quaternion.Euler(0, Ajar * _doors, 0) * _rightShut;
                bool runs = !now.DriverOut;
                if (runs && !_engine.isPlaying) _engine.Play();
                _engine.volume = Mathf.MoveTowards(_engine.volume, runs ? (now.Moving ? 1.3f : 0.7f) * Sounds.Level("laundry_truck_idle") : 0, dt);
                _engine.pitch = Mathf.MoveTowards(_engine.pitch, now.Moving ? 1.35f : 1, dt);
            }

            bool inside = Jail.FarFrom(new V2(here.x, here.z)) < SeeCarts;
            for (int i = 0; i < _carts.Length; i++)
            {
                bool rides = now.InTruck == i, shows = rides ? near : inside;
                if (_carts[i].gameObject.activeSelf != shows) _carts[i].gameObject.SetActive(shows);
                if (!shows) continue;
                var (at, yaw, _) = Hidden(i, false);
                if (rides) _carts[i].SetPositionAndRotation(_truck.TransformPoint(new Vector3(0, Bed, -1.4f)), _truck.rotation * Quaternion.Euler(0, 90, 0));
                else
                {
                    _carts[i].localPosition = at;
                    _carts[i].localRotation = Quaternion.Euler(0, yaw, 0);
                }
            }
            bool rolls = inside && now.Pushing >= 0 && now.DriverSpeed > 0;
            if (rolls) _rolls.transform.localPosition = Up(now.CartAt, 0.4f);
            if (rolls && !_rolls.isPlaying) _rolls.Play();
            else if (!rolls && _rolls.isPlaying) _rolls.Stop();

            bool out_ = inside && now.DriverOut;
            if (out_ && !_driver)
            {
                _driver = new GameObject("Laundry driver").AddComponent<RobberBody>();
                _driver.transform.SetParent(transform, false);
                _driver.Build(LaundryRun.Skin);
                _driver.EmptyHanded = true;
            }
            if (!_driver) return;
            if (_driver.gameObject.activeSelf != out_) _driver.gameObject.SetActive(out_);
            if (!out_) return;
            _driver.Doing = now.Pushing >= 0 ? "cart_push_walk" : null;
            _driver.Show(new EntityState { Position = transform.TransformPoint(Up(now.Driver)).ToRules(), Yaw = now.DriverYaw + transform.eulerAngles.y }, dt);
        }
    }
}
