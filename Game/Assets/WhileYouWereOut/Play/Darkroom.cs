using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Draws the photos in people's frames. Nobody sends a picture, only what was in front of the camera (Server/Shots.cs), so there's nothing to
    /// slip into one. The houses and the people in it are put together again far under the street, a little each frame. Then, for one
    /// picture, they trade places with whatever's there now, and the sky goes back to how it was. One photo at a time.
    /// </summary>
    public sealed class Darkroom : MonoBehaviour
    {
        /// <summary>What the server wrote down when the photo was taken.</summary>
        [Serializable]
        public sealed class Shot
        {
            public long at; // town time, in milliseconds since 1970
            public float hour, x, y, z, yaw, pitch;
            public bool flash;
            public House[] houses;
            public Someone[] people;
        }

        [Serializable] public sealed class House { public int lot; public string house; }

        /// <summary>A player who was there. (Server/WalkersInShot.cs)</summary>
        [Serializable]
        public sealed class Someone
        {
            public bool body, drives, dirty, drone, doors;
            public float x, y, z, yaw, pitch, pace, into, vanX, vanZ, vanYaw, droneX, droneY, droneZ, droneYaw;
            public int flags, can;
            public string outfit, arms, emote, van;
            public int[] seats;
            public string[] riders;
        }

        const int Width = 960, Height = 540;
        const float Ground = -0.03f, Near = 60, FrameTime = 4; // the last is milliseconds of building in one frame
        static readonly Vector3 Away = new Vector3(0, -3000, 0), Under = Vector3.down * 6000;

        Neighborhood _street;
        readonly Queue<(Shot shot, TaskCompletionSource<Texture2D> done)> _waiting = new Queue<(Shot, TaskCompletionSource<Texture2D>)>();
        TaskCompletionSource<Texture2D> _now;
        Transform _set;
        bool _busy;

        /// <summary>Draws it, when it's its turn. Null if there's no street to draw it on, or it's gone before it's done.</summary>
        public static Task<Texture2D> Develop(string text)
        {
            var street = FindAnyObjectByType<Neighborhood>();
            Shot shot = null;
            try
            {
                shot = JsonUtility.FromJson<Shot>(text);
            }
            catch (ArgumentException) { } // a picture from before 2026-12-25
            if (!street || shot == null || shot.at == 0) return Task.FromResult<Texture2D>(null);
            var room = street.GetComponent<Darkroom>();
            if (!room) (room = street.gameObject.AddComponent<Darkroom>())._street = street;
            var done = new TaskCompletionSource<Texture2D>();
            room._waiting.Enqueue((shot, done));
            return done.Task;
        }

        void Update()
        {
            if (_busy || _waiting.Count == 0) return;
            _busy = true;
            Shot shot;
            (shot, _now) = _waiting.Dequeue();
            StartCoroutine(Work(shot));
        }

        void OnDisable()
        {
            StopAllCoroutines();
            if (_set) Destroy(_set.gameObject);
            _now?.TrySetResult(null);
            foreach (var (_, done) in _waiting) done.TrySetResult(null);
            _waiting.Clear();
            (_busy, _now) = (false, null);
        }

        System.Collections.IEnumerator Work(Shot shot)
        {
            _set = new GameObject("Darkroom").transform;
            _set.position = Away;
            Texture2D picture = null;
            var steps = Build(shot);
            for (bool more = true; more;)
            {
                long began = Stopwatch.GetTimestamp();
                try
                {
                    do more = steps.MoveNext();
                    while (more && (Stopwatch.GetTimestamp() - began) * 1000f / Stopwatch.Frequency < FrameTime);
                }
                catch (Exception e) when (e is FormatException || e is ArgumentException || e is OverflowException)
                {
                    UnityEngine.Debug.LogWarning("Couldn't draw a photo: " + e.Message);
                    shot = null;
                    break;
                }
                yield return null;
            }
            yield return null; // everybody's settled into what they're doing
            if (shot != null) picture = Shoot(shot);
            Destroy(_set.gameObject);
            var done = _now;
            (_busy, _now, _set) = (false, null, null);
            done.TrySetResult(picture);
        }

        // Everything's put where it was on the street, measured from the street, and only the set as a whole is somewhere else.

        System.Collections.IEnumerator Build(Shot shot)
        {
            var town = DateTimeOffset.FromUnixTimeMilliseconds(shot.at).UtcDateTime;
            bool dark = Sky.IsDark(shot.hour);
            foreach (var one in shot.houses ?? Array.Empty<House>())
            {
                if (one.lot < 0 || one.lot >= _street.Lots.Count) continue; // the street was longer then
                var lot = _street.Lots[one.lot];
                var job = new BreakIn(HouseFile.Read(one.house)) { StartHour = shot.hour };
                yield return null;
                var view = HouseView.Begin(job, onStreet: true);
                view.DogIsMuted = true;
                view.transform.SetParent(_set, false);
                view.transform.SetLocalPositionAndRotation(lot.At, Quaternion.Euler(0, lot.Yaw, 0));
                for (var steps = view.Steps(job); steps.MoveNext();) yield return null;
                view.PeopleAreLocal = true;
                view.ShowNumber(lot.Number);
                bool ours = lot.Neighbor == null && !lot.IsMine;
                if (ours) Festive.Dress(view.transform, job.House, one.lot, town);
                Winter.Dress(view.transform, job.House, one.lot, ours, town);
                view.Show(job.States);
                view.Settle();
                view.SetLamps(dark, true);
                view.ShowInside(true);
                view.Robber.gameObject.SetActive(false);
                yield return null;
            }
            foreach (var one in shot.people ?? Array.Empty<Someone>())
            {
                Put(one, dark);
                yield return null;
            }
            foreach (var _ in PutLocals(shot, town, dark)) yield return null;
        }

        void Put(Someone one, bool dark)
        {
            var van = StreetPlayer.MakeVan("Van in a photo", _set, out var headlights, one.van);
            van.SetLocalPositionAndRotation(Neighborhood.OnStreet(one.vanX, 0, one.vanZ), Quaternion.Euler(0, one.vanYaw, 0));
            headlights.enabled = dark && one.drives;
            if (van.TryGetComponent<VanDoors>(out var doors)) doors.Theirs = one.doors;
            StreetPlayer.SetDriver(van, one.drives, Outfits.Worn(one.outfit));
            for (int i = 0; i < (one.riders?.Length ?? 0) && i < one.seats.Length; i++) StreetPlayer.SetSeat(van, one.seats[i], true, Outfits.Worn(one.riders[i]));
            if (one.drone) Drone.Build(_set).transform.SetLocalPositionAndRotation(Neighborhood.OnStreet(one.droneX, one.droneY, one.droneZ), Quaternion.Euler(0, one.droneYaw, 0));
            if (!one.body) return;

            var body = Person(Outfits.Worn(one.outfit));
            body.IsPlayer = true;
            // The same as Passersby.ShowBody.
            var given = (RobberFlags)one.flags;
            bool flashing = (given & (RobberFlags.Filming | RobberFlags.Swinging)) == (RobberFlags.Filming | RobberFlags.Swinging);
            var flags = given & (RobberFlags.Crouched | RobberFlags.Airborne | RobberFlags.Light | RobberFlags.Filming | RobberFlags.Down | (RobberFlags)Toolbelt.WornMask);
            bool can = Toolbelt.InHand(given)?.Id == Toolbelt.Can;
            if (can) flags |= given & (Toolbelt.Find(Toolbelt.Can).Flag | (flashing ? 0 : RobberFlags.Swinging));
            body.Arms = string.IsNullOrEmpty(one.arms) ? null : one.arms;
            if (Catalog.Find(body.Arms) is { Size: LootSize.Big }) flags |= RobberFlags.Carrying;
            body.Doing = one.drone ? "fly_drone" : !can && !flashing && (given & RobberFlags.Swinging) != 0 ? "pick_lock" : null;
            body.Petting = (given & RobberFlags.Petting) != 0;
            body.CanColor = Graffiti.CanFor(one.can);
            body.IsDirty = one.dirty;
            Pose(body, Neighborhood.OnStreet(one.x, one.y, one.z), one.yaw, one.pitch, flags, one.pace, string.IsNullOrEmpty(one.emote) ? null : one.emote, one.into);
        }

        /// <summary>The neighbors, the kids, and the police on foot. They all go by the town's clock, so they're where they were.</summary>
        IEnumerable<int> PutLocals(Shot shot, DateTime town, bool dark)
        {
            var eye = Neighborhood.OnStreet(shot.x, 0, shot.z);
            bool IsNear(float x, float z) => (new Vector3(x, 0, z) - eye).sqrMagnitude < Near * Near;
            int side = _street.Life.Patrols.PerSide;
            foreach (var cop in new Patrols(side).At(town, _ => 0).Where(o => o.Kind == PatrolKind.OnFoot && IsNear(o.X, o.Z)).ToList())
            {
                var body = Person(cop.Skin);
                body.Doing = cop.Doing == "flashlight_aim" && !dark ? null : cop.Doing;
                Pose(body, new Vector3(cop.X, Ground, cop.Z), cop.Yaw, 16, dark ? RobberFlags.Light : 0, cop.Speed);
                if (cop.HasDog)
                    DogBody.Make(cop.Id % 3 == 0 ? "k9_shepherd_police_black" : "k9_shepherd_police", _set).Show(new Vector3(cop.X, Ground, cop.Z) + Quaternion.Euler(0, cop.Yaw, 0) * new Vector3(-0.6f, 0, 0.25f),
                        cop.Yaw, cop.Speed > 0 ? DogMode.Walking : DogMode.Sitting, 0.1f);
                yield return 0;
            }
            foreach (var kid in new Kids(side).At(town).Where(k => IsNear(k.X, k.Z)).ToList())
            {
                Pose(Person(kid.Skin), new Vector3(kid.X, Ground, kid.Z), kid.Yaw, 16, 0, kid.Speed);
                yield return 0;
            }
            var folk = new Townsfolk(side) { LivesThere = _street.IsOurs, IsThere = _street.IsNobodys };
            foreach (var one in folk.At(town).Where(o => IsNear(o.X, o.Z)).ToList())
            {
                Pose(Person(one.Skin), new Vector3(one.X, Ground, one.Z), one.Yaw, 16, 0, one.Speed);
                yield return 0;
            }
        }

        RobberBody Person(string skin)
        {
            var body = new GameObject("Person in a photo").AddComponent<RobberBody>();
            body.transform.SetParent(_set, false);
            body.Build(skin);
            body.EmptyHanded = true;
            body.InHouse = true; // measured from the set
            body.gameObject.SetActive(true);
            return body;
        }

        /// <summary>A few steps up to where they are, or a while into whatever they're doing there.</summary>
        static void Pose(RobberBody body, Vector3 at, float yaw, float pitch, RobberFlags flags, float pace, string emote = null, float into = 0)
        {
            const int steps = 5;
            const float time = 0.12f;
            var stride = Quaternion.Euler(0, yaw, 0) * Vector3.forward * pace * time;
            EntityState Then(int left) => new EntityState { Position = (at - stride * left).ToRules(), Yaw = yaw, Pitch = pitch, State = (int)flags };
            for (int left = steps; left >= 0; left--) body.Show(Then(left), time);
            if (emote == null) return;
            body.Emote(emote);
            for (float t = 0; t <= Mathf.Min(into, 3); t += time) body.Show(Then(0), time);
        }

        /// <summary>One picture, all in this frame. Whatever's moved for it is back before anything else is drawn.</summary>
        Texture2D Shoot(Shot shot)
        {
            var moved = new List<(Transform what, Vector3 at)>();
            void Sink(Component what)
            {
                if (!what || what.transform.IsChildOf(_set)) return;
                moved.Add((what.transform, what.transform.position));
                what.transform.position += Under;
            }
            var paper = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var old = RenderTexture.active;
            var camera = new GameObject("Darkroom camera") { hideFlags = HideFlags.DontSave }.AddComponent<Camera>();
            var sky = Sky.Keep();
            try
            {
                // Everybody who's out there now, and the houses that are in the picture as they were.
                foreach (var one in shot.houses ?? Array.Empty<House>())
                    if (one.lot >= 0 && one.lot < _street.Lots.Count) Sink(_street.Lots[one.lot].View);
                foreach (var body in FindObjectsByType<RobberBody>()) Sink(body);
                foreach (var dog in FindObjectsByType<DogBody>()) Sink(dog);
                foreach (var van in FindObjectsByType<VanWheels>()) Sink(van);
                Sink(_street.Life);
                if (_street.Crews)
                    foreach (Transform one in _street.Crews.transform)
                        if (!one.name.EndsWith(" box")) Sink(one); // their boxes are always there
                Sink(_street.Prowling);
                Sink(_street.Passersby);
                _set.SetPositionAndRotation(_street.transform.position, _street.transform.rotation);

                camera.enabled = false;
                camera.transform.SetPositionAndRotation(_street.transform.TransformPoint(Neighborhood.OnStreet(shot.x, shot.y, shot.z)), Quaternion.Euler(shot.pitch, shot.yaw + _street.Turn, 0));
                (camera.fieldOfView, camera.aspect, camera.nearClipPlane, camera.cullingMask) = (Casing.ZoomedView, (float)Width / Height, 0.05f, ~(1 << Layers.Yours));
                camera.GetUniversalAdditionalCameraData().renderPostProcessing = Settings.Quality != Settings.Detail.Low;
                if (shot.flash)
                {
                    var flash = new GameObject("Flash").AddComponent<Light>();
                    flash.transform.SetParent(camera.transform, false);
                    (flash.type, flash.spotAngle, flash.range, flash.intensity) = (LightType.Spot, 70, 18, 45); // StreetPlayer.Shoot
                }
                Sky.Set(shot.hour, _street.Blinds.Moon, camera, _street.Turn, Weather.FallAt(DateTimeOffset.FromUnixTimeMilliseconds(shot.at).UtcDateTime));
                camera.targetTexture = paper;
                camera.Render();
                RenderTexture.active = paper;
                var picture = new Texture2D(Width, Height, TextureFormat.RGB24, true);
                picture.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                picture.Apply(true, true);
                return picture;
            }
            finally
            {
                RenderTexture.active = old;
                camera.targetTexture = null;
                Destroy(camera.gameObject);
                RenderTexture.ReleaseTemporary(paper);
                _set.position = Away;
                for (int i = moved.Count - 1; i >= 0; i--) moved[i].what.position = moved[i].at;
                sky();
            }
        }
    }
}
