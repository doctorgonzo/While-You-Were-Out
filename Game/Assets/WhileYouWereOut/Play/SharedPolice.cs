using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The police at other people's break-ins, as the server has them, so everybody on the street sees the same ones: the car out
    /// front with its lights going, and the officers wherever they've got to. (Issue 34, step 4)
    /// </summary>
    public sealed class SharedPolice : MonoBehaviour
    {
        sealed class Scene
        {
            public Transform Car, Second;
            public float SecondLeft = BreakIn.SecondCarBehind;
            public Vector2 Spots = new(0, BreakIn.SecondCar), SpotsTo = new(0, BreakIn.SecondCar); // where they're shown stopping, and where that is (BreakIn.SpotOf)
            public FlashingLights Lights;
            public readonly List<RobberBody> Cops = new();
            public readonly List<RobberBody> Burglars = new();
            public readonly List<string> Wearing = new();
            public readonly List<int> Whose = new(); // the number each of them's known by on the street. There are as many as there are burglars out
            public float Heard;
            public Neighborhood.Lot Lot;
            public bool Beeping, Parked, Quiet, OtherWay;
            public int Number;
            public float Sirens = -1, NextBeep;

            /// <summary>There's a car there or on its way, and when the server last said there was any reason for one.</summary>
            public bool HasCar;
            public float Needed;
            public AudioSource Siren;

            /// <summary>Where the server last had each of them, and where they're shown, which catches up smoothly. (Issue 34 gaps)</summary>
            public readonly Dictionary<RobberBody, (EntityState to, EntityState at)> Moving = new();
            public readonly Dictionary<RobberBody, Sidestep> Aside = new();
        }

        readonly Dictionary<int, Scene> _scenes = new();
        Neighborhood _street;

        /// <summary>A lot whose police this game is already showing itself: the one you're in, or one you've just left.</summary>
        public System.Func<Neighborhood.Lot, bool> ShownElsewhere = _ => false;

        public static SharedPolice For(Neighborhood street)
        {
            var police = street.gameObject.GetComponent<SharedPolice>() ?? street.gameObject.AddComponent<SharedPolice>();
            police._street = street;
            return police;
        }

        /// <summary>It stands still while the server says nothing, so nobody goes anywhere because of a bad connection. (NewsClock)</summary>
        float Now => _street.Passersby ? _street.Passersby.News.Now : Time.time;

        readonly Dictionary<int, int> _taken = new();

        /// <summary>Which of the cars at a lot have left for the jail with somebody in them: 1 for the first, and 2 for the one behind it. They're drawn as that ride from then on. (JailCars)</summary>
        public int Taken(int lot) => _taken.TryGetValue(lot, out int taken) ? taken : 0;

        public void TakeCar(int lot, bool second)
        {
            _taken[lot] = Taken(lot) | (second ? 2 : 1);
            if (_scenes.TryGetValue(lot, out var scene)) HideTaken(scene);
        }

        void HideTaken(Scene scene)
        {
            int taken = Taken(scene.Number);
            if (scene.Car) scene.Car.gameObject.SetActive(scene.HasCar && (taken & 1) == 0);
            if ((taken & 2) != 0 && scene.Second)
            {
                Destroy(scene.Second.gameObject);
                scene.Second = null;
            }
        }

        public void Hear(OnlineHouse.PoliceText[] police)
        {
            float now = Now;
            _street.Life.Away(police);
            foreach (var at in police ?? System.Array.Empty<OnlineHouse.PoliceText>())
            {
                if (at.lot < 0 || at.lot >= _street.Lots.Count) continue;
                var lot = _street.Lots[at.lot];
                _taken[at.lot] = at.taken;
                // The car from a job you've just left has got there, and there are officers out of it. Everybody's sees those from here.
                bool arrived = lot.View && at.cops != null && at.cops.Length > (at.round != 0 ? 1 : 0) && lot.View.GetComponentInChildren<PoliceCar>() is { HasPulledUp: true };
                if (arrived) DestroyImmediate(lot.View.GetComponentInChildren<PoliceCar>().gameObject);
                if (!lot.View || ShownElsewhere(lot))
                {
                    Forget(at.lot);
                    continue;
                }
                if (!_scenes.TryGetValue(at.lot, out var scene) || !scene.Car) _scenes[at.lot] = scene = Build(lot);
                scene.Heard = now;
                at.cops ??= System.Array.Empty<OnlineHouse.CopText>();
                // On its way with the siren going, then parked out front. Neither, for a burglar out in the yard nobody's called about.
                bool needed = at.sirens >= 0 || at.cops.Length > (at.round != 0 ? 1 : 0);
                if (needed) (scene.HasCar, scene.Needed) = (true, now);
                // Called off on the way, it still comes by. It only turns off the siren.
                float sirens = !needed && scene.Sirens > 0 ? scene.Sirens : at.sirens;
                (scene.Beeping, scene.Sirens, scene.Parked) = (at.beeping, sirens, at.cops.Length > (at.round != 0 ? 1 : 0)); // one off their round didn't come in this car
                (scene.Quiet, scene.OtherWay, scene.Number) = (at.quiet || !needed, at.otherWay, at.lot);
                if (at.spots is { Length: 2 } spots) scene.SpotsTo = new Vector2(spots[0], spots[1]);
                if (scene.Sirens < 0 && !scene.Parked) scene.Spots = scene.SpotsTo; // nobody's there to see it
                if (IsDone(scene)) SendOff(scene);
                HideTaken(scene);
                var burglars = at.burglars ?? System.Array.Empty<OnlineHouse.BurglarText>();
                for (int i = 0; i < burglars.Length; i++)
                {
                    var b = burglars[i];
                    if (i == scene.Burglars.Count || scene.Wearing[i] != b.outfit)
                    {
                        if (i < scene.Burglars.Count) Destroy(scene.Burglars[i].gameObject);
                        var body = new GameObject("Burglar " + (i + 1)).AddComponent<RobberBody>();
                        body.transform.SetParent(lot.View.transform, false);
                        body.Build(string.IsNullOrEmpty(b.outfit) ? Skins.Burglar : Outfits.Worn(b.outfit));
                        (body.IsPlayer, body.InHouse) = (true, true); // or they'd be this far from the middle of the world, and not in this house
                        if (i == scene.Burglars.Count) { scene.Burglars.Add(body); scene.Wearing.Add(b.outfit); }
                        else (scene.Burglars[i], scene.Wearing[i]) = (body, b.outfit);
                    }
                    if (i == scene.Whose.Count) scene.Whose.Add(b.key);
                    else scene.Whose[i] = b.key;
                    scene.Burglars[i].CanColor = Graffiti.CanFor(b.can);
                    // Once they're in the van, that's the middle of it. They stay by the door till they're shown getting in.
                    if (IsShown(b.key) && scene.Moving.ContainsKey(scene.Burglars[i]) && _street.Passersby.HasSatDown(b.key)) continue;
                    Head(scene, scene.Burglars[i], new EntityState { Position = new System.Numerics.Vector3(b.x, b.y, b.z), Yaw = b.yaw, State = b.state });
                }
                if (scene.Whose.Count > burglars.Length) scene.Whose.RemoveRange(burglars.Length, scene.Whose.Count - burglars.Length);
                ShowBurglars(scene);
                for (int i = burglars.Length; i < scene.Burglars.Count; i++) scene.Burglars[i].gameObject.SetActive(false);
                bool more = at.cops.Length - (at.round != 0 ? 1 : 0) > BreakIn.Responders; // some of them came in another car
                if (more && !scene.Second && (at.taken & 2) == 0) PoliceCar.SecondCar(ref scene.Second, lot.View.transform, _street, at.lot, lot.House.Van, scene.SecondLeft = BreakIn.SecondCarBehind, scene.Quiet, scene.Spots.y);
                foreach (var cop in scene.Cops) cop.gameObject.SetActive(false);
                for (int n = 0; n < at.cops.Length; n++)
                {
                    int one = at.who != null && n < at.who.Length ? at.who[n] : n; // the same officer every time, whoever's left before them
                    for (int i = scene.Cops.Count; i <= one; i++)
                    {
                        var body = new GameObject("Officer " + (i + 1)).AddComponent<RobberBody>();
                        body.transform.SetParent(lot.View.transform, false);
                        body.Build(i % 2 == 0 ? $"male_police_officer_{1 + at.lot % 3}" : $"female_police_officer_{1 + at.lot % 3}");
                        (body.EmptyHanded, body.InHouse) = (true, true);
                        body.gameObject.SetActive(false);
                        scene.Cops.Add(body);
                    }
                    var c = at.cops[n];
                    scene.Cops[one].gameObject.SetActive(true);
                    Head(scene, scene.Cops[one], new EntityState { Position = new System.Numerics.Vector3(c.x, c.y, c.z), Yaw = c.yaw, Pitch = 12, State = c.state == (int)CopMode.Down ? (int)RobberFlags.Down : 0 });
                }
            }
        }

        /// <summary>Not while they're in a van, or getting in or out of one. (Climbing)</summary>
        bool IsShown(int key) => !_street.Passersby || !_street.Passersby.IsInOrAt(key);

        void ShowBurglars(Scene scene)
        {
            for (int i = 0; i < scene.Whose.Count; i++)
            {
                var body = scene.Burglars[i];
                bool shown = IsShown(scene.Whose[i]);
                if (!body || body.gameObject.activeSelf == shown) continue;
                body.gameObject.SetActive(shown);
                // Right where they are by now, and not gliding out of the van.
                if (!shown || !scene.Moving.TryGetValue(body, out var moving)) continue;
                scene.Moving[body] = (moving.to, moving.to);
                body.Show(moving.to, Time.deltaTime);
            }
        }

        /// <summary>Whether there are officers out at this one, as the server has them.</summary>
        public bool HasOfficers(Neighborhood.Lot lot) => _scenes.Values.Any(s => s.Lot == lot && s.Cops.Any(c => c && c.gameObject.activeSelf));

        Scene Build(Neighborhood.Lot lot)
        {
            var scene = new Scene { Lot = lot, Number = _street.NumberOf(lot) };
            AddCar(scene);
            return scene;
        }

        void AddCar(Scene scene)
        {
            var lot = scene.Lot;
            scene.Car = new GameObject("Police car (shared)").transform;
            scene.Car.SetParent(lot.View.transform, false);
            scene.Car.SetLocalPositionAndRotation(lot.House.Van.ToUnity() + Vector3.right * 6.5f, Quaternion.Euler(0, 270, 0));
            if (HouseView.Model("police_car") is { } model) HouseView.AddModel(model, scene.Car, Vector3.zero, Color.white);
            Wheels.Add(scene.Car);
            scene.Lights = FlashingLights.Add(scene.Car, "police_car");
            Headlights.WhenDark(scene.Car, "police_car");
            scene.Siren = Sounds.Loop("siren", scene.Car, Vector3.up * 1.5f);
            (scene.Siren.minDistance, scene.Siren.maxDistance, scene.Siren.dopplerLevel) = (12, Police.SirensFor * Police.Speed + 30, 0.4f);
        }

        const float SitsFor = 4; // back in the car, before they set off

        bool IsDone(Scene scene) => scene.HasCar && scene.Sirens <= 0 && Now - scene.Needed > SitsFor;

        /// <summary>They're all back in, and that's that. It drives off, and there's another one if they're ever called again.</summary>
        void SendOff(Scene scene)
        {
            Destroy(scene.Siren.gameObject);
            bool left = (Taken(scene.Number) & 1) != 0;
            if (left) Destroy(scene.Car.gameObject); // that's the one with somebody in the back
            PoliceLeaving.Go(left ? null : scene.Car, scene.Second, _street, scene.Lot, scene.Lot.House.Van, scene.OtherWay, scene.Spots.x, scene.Spots.y);
            (scene.Car, scene.Second, scene.SecondLeft, scene.HasCar, scene.Sirens) = (null, null, BreakIn.SecondCarBehind, false, -1);
            AddCar(scene);
            scene.Car.gameObject.SetActive(false);
        }

        /// <summary>Somewhere new for one of them to go. A long way off, and they're just there.</summary>
        static void Head(Scene scene, RobberBody body, EntityState to)
        {
            bool far = !scene.Moving.TryGetValue(body, out var was) || (to.Position - was.at.Position).Length() > SnapPast;
            scene.Moving[body] = (to, far ? to : was.at);
            if (far) body.Show(to, Time.deltaTime);
        }

        const float SnapPast = 5, CatchUp = 12;

        /// <summary>Everybody shown a little nearer where the server last had them, every frame.</summary>
        void Glide(Scene scene)
        {
            float k = 1 - Mathf.Exp(-CatchUp * Time.deltaTime);
            foreach (var body in new List<RobberBody>(scene.Moving.Keys))
            {
                if (!body || !body.gameObject.activeSelf) continue;
                var (to, at) = scene.Moving[body];
                at.Position = System.Numerics.Vector3.Lerp(at.Position, to.Position, k);
                at.Yaw = Mathf.LerpAngle(at.Yaw, to.Yaw, k);
                (at.Pitch, at.State) = (to.Pitch, to.State);
                scene.Moving[body] = (to, at);
                if (scene.Cops.Contains(body) && (at.State & (int)RobberFlags.Down) == 0)
                {
                    // Around whoever's van is outside, or out of the way of it.
                    if (!scene.Aside.TryGetValue(body, out var aside)) scene.Aside[body] = aside = new Sidestep();
                    var turn = Quaternion.Euler(0, scene.Lot.Yaw, 0);
                    var out_ = _street.Traffic.Dodge(aside, scene.Lot.At + turn * at.Position.ToUnity(), Time.deltaTime, out bool leaps, body: body);
                    at.Position = scene.Lot.FromStreet(out_).ToRules();
                    if (leaps) at.State |= (int)RobberFlags.Airborne;
                }
                body.Show(at, Time.deltaTime);
            }
        }

        void Place(Scene scene, float left) => PoliceCar.Drive(scene.Car, _street, scene.Number, scene.Lot.House.Van, left, scene.Spots.x, scene.OtherWay);

        /// <summary>The car coming down the street, with its siren on if it was an alarm, and the panel beeping inside, as their own game would have them.</summary>
        void Run(Scene scene)
        {
            scene.Spots = Vector2.MoveTowards(scene.Spots, scene.SpotsTo, PoliceCar.MovesUp * Time.deltaTime);
            if (scene.Sirens >= 0)
            {
                scene.Sirens = Mathf.Max(0, scene.Sirens - Time.deltaTime);
                Place(scene, scene.Sirens);
                if (!scene.Quiet && !scene.Siren.isPlaying) scene.Siren.Play();
                else if (scene.Quiet && scene.Siren.isPlaying) scene.Siren.Stop();
            }
            else
            {
                Place(scene, 0);
                if (scene.Siren.isPlaying) scene.Siren.Stop(); // pulled up: the siren goes off, the lights stay on
            }
            if (scene.Second)
            {
                scene.Second.gameObject.SetActive(scene.HasCar);
                scene.SecondLeft = Mathf.Max(0, scene.SecondLeft - Time.deltaTime);
                PoliceCar.SecondCar(ref scene.Second, scene.Lot.View.transform, _street, scene.Number, scene.Lot.House.Van, scene.SecondLeft, scene.Quiet, scene.Spots.y);
            }
            if (scene.Beeping && Time.time >= scene.NextBeep && scene.Lot.View)
            {
                Sounds.Play("alarm_beep", scene.Lot.View.transform.TransformPoint(scene.Lot.House.AlarmPanel.ToUnity()));
                scene.NextBeep = Time.time + 1;
            }
        }

        /// <summary>The house there is being replaced by a newer one. Whoever's out front stays where they are.</summary>
        public void Move(Neighborhood.Lot lot, Transform to)
        {
            if (!_scenes.TryGetValue(_street.NumberOf(lot), out var scene)) return;
            if (scene.Car) scene.Car.SetParent(to, false);
            if (scene.Second) scene.Second.SetParent(to, false);
            foreach (var body in scene.Cops.Concat(scene.Burglars))
                if (body) body.transform.SetParent(to, false);
        }

        /// <summary>Whether somebody robbing the place on this lot is drawn from here, so nothing else should draw them as well.</summary>
        public bool ShowsBurglar(int lot, int key)
        {
            if (!_scenes.TryGetValue(lot, out var scene) || !scene.Car) return false;
            int i = scene.Whose.IndexOf(key);
            return i >= 0 && i < scene.Burglars.Count && scene.Burglars[i] && scene.Burglars[i].gameObject.activeInHierarchy;
        }

        public void Forget(int lot)
        {
            if (!_scenes.TryGetValue(lot, out var scene)) return;
            if (scene.Car) Destroy(scene.Car.gameObject);
            if (scene.Second) Destroy(scene.Second.gameObject);
            foreach (var cop in scene.Cops) if (cop) Destroy(cop.gameObject);
            foreach (var burglar in scene.Burglars) if (burglar) Destroy(burglar.gameObject);
            _scenes.Remove(lot);
        }

        /// <summary>Nobody's looking for a while. Whoever's still out there then gets put back by what the server says.</summary>
        public void ForgetAll()
        {
            foreach (int lot in _scenes.Keys.ToList()) Forget(lot);
            foreach (var car in _street.GetComponentsInChildren<PoliceLeaving>(true)) Destroy(car.gameObject);
        }

        readonly List<int> _gone = new();

        void Update()
        {
            _gone.Clear();
            foreach (var (lot, scene) in _scenes)
            {
                // Nothing about it for a few seconds: they've left, and the car's next, once it's got here.
                (scene.Heard, scene.Needed) = (Mathf.Min(scene.Heard, Now), Mathf.Min(scene.Needed, Now)); // a new street starts it over
                bool over = Now - scene.Heard > 4;
                if (over)
                {
                    foreach (var body in scene.Cops.Concat(scene.Burglars)) if (body && body.gameObject.activeSelf) body.gameObject.SetActive(false);
                    scene.Whose.Clear();
                    (scene.Beeping, scene.Quiet) = (false, true);
                    if (scene.Car && scene.Lot.View && IsDone(scene)) SendOff(scene);
                }
                if (!scene.Car || over && !scene.HasCar) _gone.Add(lot);
                else
                {
                    scene.Lights.On = !(scene.Quiet && scene.Sirens > 0); // nobody's to know till they're there
                    Run(scene);
                    ShowBurglars(scene);
                    Glide(scene);
                }
            }
            foreach (int lot in _gone) Forget(lot);
        }
    }
}
