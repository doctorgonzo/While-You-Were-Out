using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>You, out in the neighborhood: on foot, or behind the wheel of the van.</summary>
    public sealed partial class StreetPlayer : MonoBehaviour
    {
        public enum Wish { None, Home, Shop, Rob, Visit }

        const float TopSpeed = 10, ReverseSpeed = 3.5f, Pull = 5, Brakes = 12, Roll = 2.5f, TurningCircle = 4.2f;
        const float VanHalfWidth = 0.9f, VanHalfLength = 2, KerbOverlap = 0.8f;

        readonly KeyboardAndMouse _controls = new KeyboardAndMouse();
        Neighborhood _street;
        RobberMotor _motor;
        Transform _van;
        Light _flashlight, _headlights;
        AudioSource _hum, _idle, _engine;
        VanRadio _radio, _outside; // the van's: all around you in it, and coming out of it once you've got out
        bool _leftOn; // you got out with it playing, and it stays that way until you go in somewhere
        int _station = -1, _onRadio = -1; // what your van's radio is on, and what you're hearing in whoever's you're in, or -1 with it off
        float _stationUntil; // how long the station's name stays up after the dial's turned
        const float RadioLevel = 1; // of a radio's usual level: right beside you, and well over the engine and the score (Issue 19)
        WetLens _lens;
        float _started = -9, _nextBump;
        bool _braking;
        float _jolted = -10;
        float _yaw, _pitch, _vanYaw, _speed, _strideLeft, _chaseYaw;
        bool _settled;

        public Camera Eyes { get; private set; }
        public bool Driving { get; private set; }

        /// <summary>Which seat of the crew van you're in, with somebody else driving: 1 is up front, and 2 and 3 are in the back. 0 isn't in it.</summary>
        public int Seat { get; private set; }
        public bool Riding => Seat > 0;
        public bool InVan => Driving || Riding;
        public Transform OwnVan => _van;
        public Wish Wants { get; private set; }

        /// <summary>The house to rob, once that's what's wanted.</summary>
        public Neighborhood.Lot Target { get; private set; }

        /// <summary>The lot you're at, or null.</summary>
        public Neighborhood.Lot Nearby { get; private set; }

        public string Prompt { get; private set; }
        public string OtherPrompt { get; private set; }

        /// <summary>What the can of spray paint would do, and how far along it is, or scrubbing one off. (0.8.10)</summary>
        public string ToolPrompt { get; private set; }
        public float HoldProgress { get; private set; }
        SprayHands _hands;
        bool _canOut;
        float _noWall, _scrubbed, _nextRub;
        long _scrubbing;

        SprayCan Paint => _street.Murals ? _street.Murals.Can : null;
        bool HasCan => Home != null && Toolbelt.Count(Home.Purse.Belt, Toolbelt.Can) > 0;

        int _heatWas;

        /// <summary>The first thing they say, once one of them's decided to come along. (docs/plan-cops.md)</summary>
        void MindTheCops()
        {
            int heat = _street.Passersby ? _street.Passersby.Heat : 0;
            if (heat == 2 && _heatWas < 2 && !InVan && _street.Life.IsNearCop(Feet, 16))
                Tell(_pats > 1 ? "\"Step away from the dog.\"" : $"\"{(Hour >= 17 || Hour < 4 ? "Evening" : Hour < 12 ? "Morning" : "Afternoon")}. Live around here?\"");
            _heatWas = heat;
        }

        /// <summary>The can comes out on the wheel, and goes away by itself once they've had no wall in front of them for a while.</summary>
        void MindTheCan(RobberInput input, float dt)
        {
            bool can = InArms == null && Time.time > _choosingUntil && Paint != null && HasCan && !Aiming && !InUnit && !IsDown && !(Album && Album.Open);
            if (_canOut && !can && !(Paint?.Painting ?? false)) _canOut = false;
            if (!can || _canOut && (input.CrackHeld || Paint.Painting) || input.Next == 0 && input.Slot == 0) return;
            (_canOut, _noWall) = (!_canOut, 0);
            Sounds.PlayFlat(_canOut ? "spray_can_pickup" : "tool_switch");
        }

        /// <summary>True if the keys are for the paint just now, and nothing else.</summary>
        bool Spray(RobberInput input, float dt)
        {
            if (!_canOut) return false;
            bool busy = Paint.Run(input, Eyes, null, dt);
            _noWall = busy ? 0 : _noWall + dt;
            if (_noWall > 8) _canOut = false;
            if (!busy) return false;
            (ToolPrompt, HoldProgress) = (Paint.Prompt, Paint.Progress);
            OtherPrompt = Paint.OtherPrompt;
            return true;
        }

        /// <summary>Something on your own wall that you'd sooner wasn't there.</summary>
        bool Scrub(RobberInput input, float dt)
        {
            if (_canOut || Paint?.ToScrub(Eyes) is not { } scrawl) return false;
            Prompt = "Hold to scrub it off";
            if (!input.UseHeld || scrawl.Id != _scrubbing) _scrubbed = 0;
            _scrubbing = scrawl.Id;
            if (!input.UseHeld) return true;
            _scrubbed += dt;
            HoldProgress = Mathf.Clamp01(_scrubbed / Graffiti.CleanTakes);
            if (Time.time >= _nextRub)
            {
                _nextRub = Time.time + 0.4f;
                Sounds.PlayVaried("grass_rustle", Eyes.transform.position + Eyes.transform.forward, 0.6f);
            }
            if (_scrubbed < Graffiti.CleanTakes) return true;
            _scrubbed = 0;
            Paint.Scrub(scrawl);
            return true;
        }

        float _mended;
        bool _mending;

        /// <summary>Your own phone box, or the alarm's, if somebody's cut it. You're on the street as soon as you're out of the door, so it's fixed from here. (0.8.11)</summary>
        bool MendLine(Usable touching, RobberInput input, float dt) =>
            MendBox(EntityKind.PhoneLine, Home?.CutLine, touching, input, dt) | MendBox(EntityKind.AlarmWire, Home?.CutWire, touching, input, dt); // both, so they both look right

        bool MendBox(EntityKind box, string broken, Usable touching, RobberInput input, float dt)
        {
            if (Nearby is not { IsMine: true } || !Nearby.View || !Nearby.Job.Has(box, 0)) return false;
            int id = Nearby.Job.Id(box, 0), looks = broken != null ? FloorState.Cut : 0;
            if (Nearby.Job.States[id].State != looks)
            {
                Nearby.Job.States[id].State = looks;
                Nearby.View.Show(id, Nearby.Job.States[id]);
            }
            if (looks == 0 || !touching || touching.Entity != id) return false;
            int cost = Leftovers.RepairCost(box);
            string what = Leftovers.RepairPrompt(box);
            bool can = Home.Purse.Cash >= cost;
            Prompt = _mending ? "Hammering..." : can ? Leftovers.HoldPrompt(box) : $"{what}: you need ${cost} for materials";
            if (!input.UseHeld || !can || _mending) _mended = 0;
            else if ((HoldProgress = Mathf.Clamp01((_mended += dt) / Homebody.HammerFor)) >= 1) Mend(broken);
            return true;
        }

        async void Mend(string key)
        {
            _mending = true;
            try
            {
                await Home.Repair(key);
                if (!this) return;
                Tell("Good as new");
                Sounds.PlayFlat("repair_done");
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (this) Tell(Online.Explain(e));
            }
            finally
            {
                _mending = false;
            }
        }

        public bool Dark { get; set; } = true;

        /// <summary>The hour on the town clock, for whether a shop's open.</summary>
        public float Hour { get; set; } = 12;

        /// <summary>They went in a shop's front door on foot, rather than pulling up to rob it.</summary>
        public bool WalkingIn { get; private set; }

        /// <summary>Your money and storage, or null offline, where there's no storage unit.</summary>
        public OnlineHouse Home { get; set; }

        /// <summary>For things to say that aren't about what's in front of you.</summary>
        public System.Action<string> Tell = _ => { };

        /// <summary>For whoever runs the server, while you're on foot.</summary>
        public bool Flies { get; set; }

        /// <summary>For whoever runs a server that lets them watch: flying goes through walls, and into houses.</summary>
        public bool Ghost { get; set; }

        /// <summary>The wall of screens is up, so you stay where you are.</summary>
        public bool Watching { get; set; }

        public bool InUnit { get; private set; }

        /// <summary>The payphone in the booth, or the one in your unit.</summary>
        public PhoneBook Phone { get; private set; }
        public PackingScreen Packing { get; private set; }

        /// <summary>Your crew, over the street.</summary>
        public CrewScreen CrewUp { get; private set; }

        public bool CanOpenCrew => Home != null && !LockedUp && !InVan && !Flying && !Aiming && !HasScreen;
        public void OpenCrew()
        {
            if (CanOpenCrew) CrewUp = CrewScreen.Open(Home);
        }

        /// <summary>The crew board at storage.</summary>
        public BoardScreen Board { get; private set; }

        /// <summary>The newspaper off your doorstep. (0.8.10)</summary>
        public NewspaperScreen Paper { get; private set; }
        Transform _paper;
        float _nextPaper;

        /// <summary>Something on screen needs the pointer.</summary>
        public bool HasScreen => Phone && !Phone.InView || Packing || CrewUp || Board || Paper || Watching;

        /// <summary>Esc: closes whatever's open. False if nothing is, or it won't.</summary>
        public bool Back()
        {
            if (Phone) return Phone.Back();
            if (CrewUp) CrewUp.Back();
            else if (Board) Board.Back();
            else if (Paper) Paper.Back();
            else if (Packing) Packing.Back();
            else return false;
            return true;
        }

        public bool AtStorage => _street.YardAt(Feet);

        /// <summary>What you're looking at in storage, and what it's worth. Null if it's nothing.</summary>
        public string Looking { get; private set; }
        public string LookingDetail { get; private set; }
        bool _unloading, _held;

        void OnDestroy()
        {
            if (_paper) Destroy(_paper.gameObject);
            EmptyArms();
        }

        // Casing a house

        const float BetweenPhotos = 1.1f;
        static float Unzoomed => Settings.FieldOfView;
        float _nextPhoto, _nextLook;
        Light _flash;

        // The drone

        const float DroneSpeed = 5.5f, DroneClimb = 3, DroneRange = 45, DroneCeiling = 14, DroneSize = 0.24f;
        public const float BatterySeconds = 60, ChargeSeconds = 90;
        const float EnoughToFly = 0.25f;
        Drone _drone;
        CharacterController _droneBody;
        Vector3 _droneMove;
        float _droneYaw, _dronePitch;

        /// <summary>You're looking out of the drone. Your body's still standing where you left it.</summary>
        public bool Flying { get; private set; }

        /// <summary>From 1 to 0. It charges whenever the drone's with you.</summary>
        public float Battery { get; private set; } = 1;

        /// <summary>From 1, right beside you, to 0, as far as it goes.</summary>
        public float Signal { get; private set; } = 1;

        /// <summary>Offline, everyone has one.</summary>
        public bool HasDrone => Home == null || Home.Purse.HasDrone;

        /// <summary>How many seconds until your camera dries out.</summary>
        public float Wet { get; private set; }

        float LookYaw => Flying ? _droneYaw : _yaw;
        float LookPitch => Flying ? _dronePitch : _pitch;

        void RunDrone(RobberInput input, float dt)
        {
            if (!_drone)
            {
                Battery = Mathf.Min(1, Battery + dt / ChargeSeconds);
                if (!input.Drone || InArms != null || InVan || InUnit || Aiming || !_motor.Grounded) return;
                if (!HasDrone) Tell($"You don't have a drone. The man on the phone sells them, for ${Shop.DronePrice:n0}.");
                else if (Battery < EnoughToFly) Tell("The drone's still charging.");
                else Launch();
                return;
            }
            if (Flying)
            {
                Battery = Mathf.Max(0, Battery - dt / BatterySeconds);
                if (input.Drone) BringHome();
                else if (_street.IsSprayed(_drone.transform.position))
                {
                    Battery = 0;
                    BringHome();
                    Sounds.PlayFlat("drone_soaked");
                    Tell("The sprinklers got your drone. It's limping home.");
                }
                else if (Battery <= 0)
                {
                    BringHome();
                    Tell("The drone's battery is dying, so it's coming home.");
                }
                return;
            }
            // On its way back, over whatever's in between.
            if (_droneLost > 0)
            {
                // It couldn't find a way.
                _droneLost -= dt;
                _drone.transform.localScale = Vector3.one * Mathf.Clamp01(_droneLost / DroneFades);
                if (_droneLost > 0) return;
            }
            else
            {
                _drone.transform.position = _homing.Step(_drone.transform.position.ToRules(), (Feet + Vector3.up * 1.8f).ToRules(), dt).ToUnity();
                if (_homing.GaveUp) _droneLost = DroneFades;
                if (!_homing.Done) return;
            }
            Destroy(_drone.gameObject);
            (_drone, _homing, _droneLost) = (null, null, 0);
        }

        const float DroneFades = 0.5f;
        FlyHome _homing;
        float _droneLost;

        /// <summary>How far the drone gets toward somewhere before it hits something, or goes into a house.</summary>
        float DroneRoom(System.Numerics.Vector3 a, System.Numerics.Vector3 b)
        {
            Vector3 from = a.ToUnity(), way = b.ToUnity() - from;
            float far = way.magnitude;
            if (far < 0.001f) return far;
            float room = Physics.SphereCast(from, DroneSize, way, out var hit, far, Layers.UseMask, QueryTriggerInteraction.Ignore) ? Mathf.Max(0, hit.distance - 0.02f) : far;
            for (float d = 0.5f; d < room; d += 0.5f)
            {
                var p = from + way / far * d;
                // Not even where somebody left a wall out.
                if (_street.LotBeside(p) is { } lot && lot.House.IsInside(lot.FromStreet(p).ToRules())) return d - 0.5f;
            }
            return room;
        }

        void Launch()
        {
            _drone = Drone.Build(transform);
            _drone.transform.position = _motor.transform.position + Vector3.up * 2.1f;
            _droneBody = _drone.gameObject.AddComponent<CharacterController>();
            (_droneBody.radius, _droneBody.height, _droneBody.stepOffset, _droneBody.skinWidth, _droneBody.minMoveDistance) = (DroneSize, DroneSize * 2, 0, 0.02f, 0);
            _drone.gameObject.layer = Layers.Robber;
            Physics.IgnoreCollision(_droneBody, _motor.GetComponent<Collider>());
            _drone.ShowBody(false);
            (Flying, _droneYaw, _dronePitch, _droneMove) = (true, _yaw, 0, Vector3.zero);
            Sounds.PlayFlat("drone_up");
        }

        void BringHome()
        {
            Flying = false;
            Destroy(_droneBody);
            _drone.ShowBody(true);
            _homing = new FlyHome(DroneRoom);
        }

        void Fly(RobberInput input, float dt)
        {
            _motor.Step(default, _yaw, dt);
            MindTheVans(dt);
            if (Aiming) input.Turn *= Casing.ZoomedView / Unzoomed;
            _droneYaw = Mathf.Repeat(_droneYaw + input.Turn.x, 360);
            _dronePitch = Mathf.Clamp(_dronePitch + input.Turn.y, -60, 89);
            if (input.Light)
            {
                _flashlight.enabled = !_flashlight.enabled;
                Sounds.PlayFlat("flashlight");
            }

            bool busy = Album && Album.Open; // it hovers
            var wish = busy ? Vector3.zero : Vector3.ClampMagnitude(Quaternion.Euler(0, _droneYaw, 0) * new Vector3(input.Move.Direction.x, 0, input.Move.Direction.y), 1) * DroneSpeed + Vector3.up * input.Climb * DroneClimb;
            _droneMove = Vector3.Lerp(_droneMove, wish, 1 - Mathf.Exp(-3 * dt)); // it drifts
            var before = _drone.transform.position;
            _droneBody.Move(_droneMove * dt);
            var at = _drone.transform.position;
            var lot = _street.LotBeside(at);
            var away = Vector3.ProjectOnPlane(at - Feet, Vector3.up);
            bool tooFar = away.magnitude > DroneRange && away.magnitude > Vector3.ProjectOnPlane(before - Feet, Vector3.up).magnitude;
            // It can look in, but there's no flying in, even where somebody left a wall out.
            if (tooFar || at.y > DroneCeiling && at.y > before.y || at.y < 0.2f && at.y < before.y || lot != null && lot.House.IsInside(lot.FromStreet(at).ToRules()))
            {
                _droneBody.enabled = false;
                _drone.transform.position = before;
                _droneBody.enabled = true;
                _droneMove = Vector3.zero;
            }
            Signal = 1 - Mathf.Clamp01(away.magnitude / DroneRange);
            _drone.transform.rotation = Quaternion.Euler(0, _droneYaw, 0);
            Nearby = lot;
            Eyes.transform.SetPositionAndRotation(_drone.transform.position, Quaternion.Euler(_dronePitch, _droneYaw, -Vector3.Dot(_droneMove, _drone.transform.right) * 1.2f));
            Photograph(input, dt);
        }

        /// <summary>The camera's up.</summary>
        public bool Aiming { get; private set; }

        /// <summary>The house in the picture, and what's worth having in it.</summary>
        public Neighborhood.Lot Framed { get; private set; }
        public List<Casing.Subject> InFrame { get; private set; } = new List<Casing.Subject>();

        /// <summary>How the last photo came out, and how long ago it was taken.</summary>
        public string PhotoNote { get; private set; }

        /// <summary>Whether the camera flashes in the dark. Without it a night photo is dark, but nobody sees you take it.</summary>
        public bool FlashOn { get; private set; } = true;

        /// <summary>The last photo went off with a flash.</summary>
        public bool Flashed { get; private set; }

        /// <summary>Long enough to be sent to everyone else at least once.</summary>
        const float FlashSeenFor = 0.4f;
        public float PhotoAge { get; private set; } = 99;

        public PhotoAlbum Album { get; set; }
        public string AlbumOwner => Home?.Id ?? "offline";

        /// <summary>The controls, for tests to drive with instead of a keyboard.</summary>
        public System.Func<RobberInput> Controls;

        /// <summary>Somewhere on the street, and which way it's turned.</summary>
        public struct Pose
        {
            public Vector3 At;
            public float Yaw, Pitch;
        }

        /// <summary>Where you've left the van.</summary>
        public Pose Parked => new Pose { At = _van.position, Yaw = _vanYaw };

        /// <summary>Starts in the van outside somebody's house, or at a spot on foot, which is beside your own front door if nothing else.</summary>
        public static StreetPlayer Open(Neighborhood street, Neighborhood.Lot drivingFrom = null, Pose? at = null, Pose? van = null)
        {
            var player = new GameObject("You").AddComponent<StreetPlayer>();
            player._street = street;
            player.Setup(drivingFrom, at, van);
            return player;
        }

        void Setup(Neighborhood.Lot drivingFrom, Pose? at, Pose? van)
        {
            Eyes = new GameObject("Eyes").AddComponent<Camera>();
            Play.Look.Bloom(Eyes);
            Eyes.transform.SetParent(transform, false);
            Eyes.fieldOfView = Settings.FieldOfView;
            Eyes.nearClipPlane = 0.05f;
            Eyes.clearFlags = CameraClearFlags.SolidColor;
            Eyes.gameObject.AddComponent<AudioListener>();
            _idle = Sounds.FlatLoop("van_idle", transform);
            _engine = Sounds.FlatLoop("van_drive", transform);
            _hum = Sounds.FlatLoop("storage_inside", transform);
            _radio = new VanRadio(transform, true);
            _station = Stations.Last;
            _flashlight = new GameObject("Flashlight").AddComponent<Light>();
            _flashlight.transform.SetParent(Eyes.transform, false);
            _flashlight.transform.localPosition = new Vector3(0, 0.1f, 0.05f); // the headlamp
            RobberBody.Flashlight(_flashlight);
            _flashlight.enabled = false;

            var parked = drivingFrom ?? _street.Mine;
            var left = van ?? new Pose { At = parked.ToStreet(parked.House.Van.ToUnity()), Yaw = parked.Yaw + 270 };
            if (_street.Passersby)
            {
                // Somebody else's may be there already. The server says so too, but not until it's heard from you.
                var (along, across) = Road.From(left.At.x, left.At.z);
                var clear = Parking.Near(along, across, left.Yaw, _street.Passersby.Vans().ToList());
                left = new Pose { At = Neighborhood.OnStreet(clear.along, left.At.y, clear.left), Yaw = clear.yaw };
            }
            _vanYaw = left.Yaw;
            BuildVan(left.At);
            if (drivingFrom != null)
            {
                Driving = true;
                _headlights.enabled = true;
            }
            else
            {
                var stand = at ?? new Pose { At = parked.Doorstep, Yaw = parked.Yaw + 180 };
                StandAt(stand.At);
                (_yaw, _pitch) = (stand.Yaw, stand.Pitch);
            }
        }

        void BuildVan(Vector3 at)
        {
            _van = MakeVan(Yours, transform, out _headlights, Skins.Van);
            _van.SetPositionAndRotation(at, Quaternion.Euler(0, _vanYaw, 0));
            _outside = new VanRadio(_van, false);
        }

        public const string Yours = "Your van";

        /// <summary>Paints the one outside, after another one's been picked.</summary>
        public static void Repaint()
        {
            foreach (var van in FindObjectsByType<VanWheels>())
                if (van.name == Yours) Skins.Paint(van.transform, Skins.Van);
        }

        /// <summary>A van, with its headlights off.</summary>
        public static Transform MakeVan(string name, Transform parent, out Light headlights, string skin)
        {
            var van = new GameObject(name).transform;
            van.SetParent(parent, false);
            var body = Look.Box("Body", van, new Vector3(0, 1.15f, 0), new Vector3(1.8f, 2, 4), new Color(0.75f, 0.75f, 0.72f));
            if (HouseView.Model("van"))
            {
                body.GetComponent<Renderer>().enabled = false;
                HouseView.AddModel(HouseView.Model("van"), van, Vector3.zero, Color.white);
                if (HouseView.Model("van_cab")) HouseView.AddModel(HouseView.Model("van_cab"), van, Vector3.zero, Color.white);
                van.gameObject.AddComponent<VanWheels>();
                van.gameObject.AddComponent<VanDoors>();
                Skins.Paint(van, skin);
            }
            headlights = Headlights.Add(van, "van", new Vector3(0.62f, 0.78f, 2), 9, 62, 30, 90, new Color(1f, 0.93f, 0.78f));
            headlights.enabled = false;
            return van;
        }

        /// <summary>Shows or hides somebody at the wheel.</summary>
        public static void SetDriver(Transform van, bool driving, string skin = null) => SetSeat(van, 0, driving, skin);

        // The cab's floor, the driver on the left, and then the two in the back.
        static readonly Vector3[] SeatsAt = { new Vector3(-0.42f, 0.55f, 0.8f), new Vector3(0.42f, 0.55f, 0.8f), new Vector3(-0.42f, 0.55f, -0.7f), new Vector3(0.42f, 0.55f, -0.7f) };

        /// <summary>Shows or hides somebody in one of the seats. 0 is the driver's.</summary>
        public static void SetSeat(Transform van, int seat, bool driving, string skin = null)
        {
            if (seat < 0 || seat >= SeatsAt.Length) return;
            string who = seat == 0 ? "Driver" : seat == 1 ? "Rider 1" : seat == 2 ? "Rider 2" : "Rider 3";
            skin ??= Skins.AtHome; // you, in your own clothes, until you're on a job (Issue 11)
            var driver = van.Find(who);
            if (driver && driving && driver.GetComponent<RobberBody>() is { } was && was.Skin != skin)
            {
                driver.name = "Got changed";
                Destroy(driver.gameObject);
                driver = null;
            }
            if (!driver)
            {
                if (!driving) return;
                var body = new GameObject(who).AddComponent<RobberBody>();
                driver = body.transform;
                driver.SetParent(van, false);
                driver.localPosition = SeatsAt[seat];
                body.Build(skin);
                if (!body.Sit(seat == 0 ? "sit_drive" : seat == 1 ? "sit_ride" : "sit_back"))
                {
                    driver.name = "Can't drive";
                    Destroy(body.gameObject);
                    return;
                }
            }
            if (driver.gameObject.activeSelf != driving) driver.gameObject.SetActive(driving);
            if (seat >= 2) FoldOut(van, seat, driving);
        }

        /// <summary>The seats in the back are folded away until somebody's in them, since that's where the loot goes.</summary>
        static void FoldOut(Transform van, int seat, bool down)
        {
            string name = "Jump seat " + seat;
            var chair = van.Find(name);
            if (!chair)
            {
                if (!down || !HouseView.Model("van_jump_seat")) return;
                chair = new GameObject(name).transform;
                chair.SetParent(van, false);
                chair.localPosition = SeatsAt[seat] + Vector3.down * 0.05f; // on the cargo floor
                HouseView.AddModel(HouseView.Model("van_jump_seat"), chair, Vector3.zero, Color.gray);
            }
            if (chair.gameObject.activeSelf != down) chair.gameObject.SetActive(down);
        }

        void StandAt(Vector3 at)
        {
            if (_motor) Destroy(_motor.gameObject);
            _motor = RobberMotor.Create(at);
            _motor.transform.SetParent(transform, true);
            Driving = false;
            Seat = 0;
            if (_van) SetDriver(_van, false);
            _pitch = 0;
        }

        /// <summary>Where you're standing, or sitting.</summary>
        public Vector3 VanAt => _van.position;
        public float VanYaw => _vanYaw;
        public Vector3 Feet => _motor ? _motor.transform.position : Riding ? _rideAt : _van.position;

        /// <summary>Fills in where you and your van are, for the other people on the street.</summary>
        public void Describe(Passersby.Spot spot)
        {
            var at = Feet;
            spot.how = Riding ? Passersby.Riding : Driving ? "van" : "foot";
            (spot.x, spot.y, spot.z, spot.yaw, spot.pitch) = (at.x, at.y, at.z, Driving ? _vanYaw : _yaw, Driving ? 0 : _pitch);
            (spot.vanX, spot.vanZ, spot.vanYaw) = (_van.position.x, _van.position.z, _vanYaw);
            var flags = RobberFlags.None;
            if (_motor && _motor.Crouched) flags |= RobberFlags.Crouched;
            if (_motor && !_motor.Grounded) flags |= RobberFlags.Airborne;
            if (IsDown) flags |= RobberFlags.Down;
            if (AtLock) flags |= RobberFlags.Swinging; // with nothing in their hands, that's picking one
            if (_flashlight.enabled) flags |= RobberFlags.Light;
            if (Aiming && !Flying) flags |= RobberFlags.Filming;
            if (_petting && _petting.IsOut) flags |= RobberFlags.Petting;
            // Out here nobody swings anything, so filming and swinging together is the flash going off, for everyone to see.
            if (Aiming && !Flying && Flashed && PhotoAge < FlashSeenFor) flags |= RobberFlags.Swinging;
            if (_canOut && !AtLock)
            {
                flags |= Toolbelt.Find(Toolbelt.Can).Flag;
                if (Paint?.Painting ?? false) flags |= RobberFlags.Swinging;
            }
            if (_bunk)
            {
                (spot.x, spot.y, spot.z, spot.yaw, spot.pitch) = (_seat.x, _seat.y, _seat.z, Jail.SeatYaw, 0);
                flags |= RobberFlags.Crouched;
            }
            if (IsLoaded) flags |= RobberFlags.Carrying;
            spot.flags = (int)flags;
            spot.arms = InArms;
            spot.radio = Driving ? _onRadio + 1 : IsLeftOn ? _station + 1 : 0;
            spot.drone = _drone;
            if (!_drone) return;
            var up = _drone.transform.position;
            (spot.droneX, spot.droneY, spot.droneZ, spot.droneYaw) = (up.x, up.y, up.z, _drone.transform.eulerAngles.y);
        }

        /// <summary>It can't be done after all, so carry on.</summary>
        public void NeverMind() => Wants = Wish.None;

        /// <summary>Going to knock on this one's front door, in the uniform.</summary>
        public Neighborhood.Lot Knocking;

        void Update()
        {
            MindArmful();
            if (RunLockedUp()) return;
            if (RunHiding()) return;
            if (RunRope()) return;
            if (Wants != Wish.None && !Watching && _motor)
            {
                // A hand on the door while it opens. They can still look around.
                var look = Controls != null ? Controls() : _controls.Read();
                _yaw = Mathf.Repeat(_yaw + look.Turn.x, 360);
                _pitch = Mathf.Clamp(_pitch + look.Turn.y, -85, 85);
                Eyes.transform.rotation = Quaternion.Euler(_pitch, _yaw, 0);
                Prompt = OtherPrompt = ToolPrompt = Looking = LookingDetail = null;
            }
            if (Wants != Wish.None || Watching) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            var input = Controls != null ? Controls() : _controls.Read();
            Prompt = OtherPrompt = ToolPrompt = Looking = LookingDetail = null;
            HoldProgress = 0;
            if (InVan || InUnit) _canOut = false;
            MindTheCops();
            MindTheLight();
            HearThemOut();
            if (_canOut && !_hands) _hands = SprayHands.Build(Eyes.transform);
            if (_hands) _hands.Run(_canOut && !Flying && !Aiming, Paint?.Painting ?? false, Paint?.Progress ?? 0, Paint?.Color ?? "red", dt);
            Outdoors.Hear(this, !InUnit, Dark, dt);
            float going = Mathf.InverseLerp(0.3f, 3, Mathf.Abs(_speed));
            bool running = Driving && Time.time > _started + 0.9f;
            Sounds.Fade(_idle, "van_idle", running ? 1 - going : 0, dt, 0.4f);
            // Riding along, it's whatever the driver has on.
            _onRadio = running ? _station : Riding && _street.Passersby ? _street.Passersby.CrewRadio : -1;
            if (_radio.Play(_onRadio, RadioLevel, dt))
            {
                Sounds.PlayFlat("radio_tune");
                _stationUntil = Time.time + 3;
            }
            if (running) _leftOn = true;
            _outside?.Play(IsLeftOn ? _station : -1, VanRadio.FromOutside, dt);
            Sounds.Fade(_engine, "van_drive", running ? going : 0, dt, 0.4f);
            _engine.pitch = 0.75f + 0.65f * Mathf.Abs(_speed) / TopSpeed;
            Sounds.Fade(_hum, "storage_inside", InUnit, dt);
            if (Phone)
            {
                if (!Phone.Done)
                {
                    if (Phone.InView && _motor) WalkOnPhone(input, dt);
                    return;
                }
                Destroy(Phone.gameObject);
                Phone = null;
            }
            if (Board)
            {
                if (!Board.Done) return;
                Destroy(Board.gameObject);
                Board = null;
            }
            if (Paper)
            {
                if (!Paper.Done) return;
                Destroy(Paper.gameObject);
                Paper = null;
            }
            if (Home != null && Time.time > _nextPaper) (_nextPaper, _paper) = (Time.time + 3, NewspaperScreen.Deliver(_street, _paper));
            if (CrewUp)
            {
                if (!CrewUp.Done) return;
                Destroy(CrewUp.gameObject);
                CrewUp = null;
            }
            else if (Controls == null && Cursor.lockState == CursorLockMode.Locked && Keys.Down(Act.Crew))
            {
                OpenCrew();
                if (CrewUp) return;
            }
            if (Packing)
            {
                if (!Packing.Done) return;
                Destroy(Packing.gameObject);
                Packing = null;
            }
            bool soaked = !InVan && !InUnit && _street.IsSprayed(Feet);
            if (soaked && Wet < Front.WetFor - 1) Sounds.PlayFlat("lens_wet");
            Wet = soaked ? Front.WetFor : Mathf.Max(0, Wet - dt);
            LookAtPhotos(input);
            RunDrone(input, dt);
            if (Riding) Ride(input, dt);
            else if (Driving) Drive(input, dt);
            else if (Flying) Fly(input, dt);
            else Walk(input, dt);
            float rain = InVan || InUnit || Rain.IsCovered ? 0 : Rain.Now;
            if ((Wet > 0 || rain > 0 && Aiming) && !_lens) _lens = Eyes.gameObject.AddComponent<WetLens>();
            if (_lens) _lens.Run(soaked, Wet, Aiming && !Flying, dt, rain);
        }

        /// <summary>Photos of whichever house you're outside, or the whole roll with the camera up or nowhere near one.</summary>
        void LookAtPhotos(RobberInput input)
        {
            if (!Album) return;
            bool open = input.Album && !InUnit;
            var lot = Framed ?? Nearby ?? _street.LotBeside(Eyes.transform.position);
            if (!open || input.Aim || lot == null || lot.IsMine) Album.HoldRoll(open, AlbumOwner, _street.NameOfLot, input.Next);
            else Album.Hold(true, AlbumOwner, _street.NumberOf(lot), lot.Label, input.Next);
        }


        /// <summary>The camera, for as long as it's held up.</summary>
        bool Photograph(RobberInput input, float dt)
        {
            PhotoAge += dt;
            if (_flash) _flash.enabled = Flashed && PhotoAge < 0.07f;
            Aiming = input.Aim && InArms == null && !InUnit && !(Album && Album.Open);
            Eyes.fieldOfView = Mathf.MoveTowards(Eyes.fieldOfView, Aiming ? Casing.ZoomedView : Unzoomed, 260 * dt);
            if (!Aiming)
            {
                Framed = null;
                _nextLook = 0;
                return false;
            }
            if (Time.time > _nextLook || input.Swing)
            {
                _nextLook = Time.time + 0.1f;
                Frame();
            }
            if (input.Swing && Time.time > _nextPhoto) TakePhoto();
            return true;
        }

        void Frame()
        {
            (Framed, InFrame) = (null, new List<Casing.Subject>());
            foreach (var lot in _street.Lots)
            {
                var eye = lot.FromStreet(Eyes.transform.position);
                if (lot.IsMine || Vector3.Distance(eye, new Vector3(HouseLayout.LotSize / 2f, 0, HouseLayout.LotSize / 2f)) > 28) continue;
                var found = lot.Casing.InFrame(eye.ToRules(), LookYaw - lot.Yaw, LookPitch);
                if (found.Count > InFrame.Count) (Framed, InFrame) = (lot, found);
            }
        }

        void TakePhoto()
        {
            _nextPhoto = Time.time + BetweenPhotos;
            PhotoAge = 0;
            PhotoNote = null;
            Sounds.PlayFlat("camera_shutter");
            if (Wet > 0 && !Flying)
            {
                PhotoNote = "The lens is soaked";
                return;
            }
            // Anything else through the window is worth a picture too. It just doesn't buy any time.
            var lot = Framed;
            if (lot == null && Physics.Raycast(Eyes.transform.position, Eyes.transform.forward, out var hit, 30, 1 << Layers.Solid | 1 << Layers.Touchable)) lot = _street.LotBeside(hit.point);
            if (lot != null && lot.IsMine) lot = null;
            var picture = Shoot();
            string file = Album ? Album.Add(AlbumOwner, lot != null ? _street.NumberOf(lot) : PhotoRoll.Street, picture) : null;
            if (Home != null && file != null) KeepShot(file);
            Destroy(picture);
            if (Framed != null) Report(Framed, InFrame);
        }

        /// <summary>Has the server write down what's in front of the camera, so the photo can be hung in a frame. Without it, it's still a photo.</summary>
        async void KeepShot(string file)
        {
            var at = _street.transform.InverseTransformPoint(Eyes.transform.position);
            var (along, left) = Road.From(at.x, at.z);
            try
            {
                string shot = await Home.TakeShot(new OnlineHouse.ShotText { x = along, y = at.y, z = left, yaw = Mathf.Repeat(LookYaw, 360), pitch = LookPitch, flash = Flashed });
                if (System.IO.File.Exists(file)) System.IO.File.WriteAllText(PhotoAlbum.ShotOf(file), shot);
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate || e is System.IO.IOException || e is System.UnauthorizedAccessException)
            {
                Debug.LogWarning("That photo can't be hung: " + e.Message);
            }
        }

        Texture2D Shoot()
        {
            if (!_flash)
            {
                _flash = new GameObject("Flash").AddComponent<Light>();
                _flash.transform.SetParent(Eyes.transform, false);
                (_flash.type, _flash.spotAngle, _flash.range, _flash.intensity) = (LightType.Spot, 70, 18, 45);
            }
            Flashed = Dark && FlashOn;
            _flash.enabled = Flashed;
            var paper = RenderTexture.GetTemporary(PhotoAlbum.Width, PhotoAlbum.Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var old = RenderTexture.active;
            float zoom = Eyes.fieldOfView;
            (Eyes.fieldOfView, Eyes.targetTexture) = (Casing.ZoomedView, paper);
            Eyes.Render();
            RenderTexture.active = paper;
            var picture = new Texture2D(PhotoAlbum.Width, PhotoAlbum.Height, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, PhotoAlbum.Width, PhotoAlbum.Height), 0, 0);
            RenderTexture.active = old;
            (Eyes.fieldOfView, Eyes.targetTexture) = (zoom, null);
            RenderTexture.ReleaseTemporary(paper);
            return picture;
        }

        /// <summary>Finds out what the photo's worth. Online, that's the server's call.</summary>
        async void Report(Neighborhood.Lot lot, List<Casing.Subject> shown)
        {
            int before = lot.Casing.Seconds(lot.Filmed);
            var fresh = shown.FindAll(s => !lot.Filmed.Contains(s.Id));
            if (Home == null) lot.Filmed.UnionWith(shown.ConvertAll(s => s.Id));
            else
            {
                try
                {
                    var things = await Home.Photograph(_street.NumberOf(lot), lot.FromStreet(Eyes.transform.position).ToRules(), Mathf.Repeat(LookYaw - lot.Yaw, 360), LookPitch);
                    if (!this) return;
                    lot.Filmed.Clear();
                    lot.Filmed.UnionWith(things);
                }
                catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
                {
                    if (this) PhotoNote = Online.Explain(e);
                    return;
                }
            }
            fresh.RemoveAll(s => !lot.Filmed.Contains(s.Id));
            int more = lot.Casing.Seconds(lot.Filmed) - before;
            PhotoNote = fresh.Count == 0 ? "Nothing new in that one" : $"Got {Casing.Describe(fresh)}" + (more > 0 ? $", {more} more seconds" : "");
        }

        /// <summary>An emote, which you watch from outside, unless you're in a van. (SelfView)</summary>
        public bool Emote(string what)
        {
            if (_bunk)
            {
                _bunk.Emote(what);
                return true;
            }
            if (InArms != null) return false;
            bool held = _lockedUp;
            return SelfView.Emote(Eyes, () => new EntityState { Position = Feet.ToRules(), Yaw = _yaw, Pitch = _pitch, State = (int)((_motor.Crouched ? RobberFlags.Crouched : 0) | (_motor.Grounded ? 0 : RobberFlags.Airborne)) },
                Skins.AtHome, true, what, () => this && _motor && !InVan && !Flying && !IsDown && !HasScreen && !Phone && Wants == Wish.None && _lockedUp == held && _rideLeft <= 0 && Shade <= 0);
        }

        // On foot

        const float DownFor = 2.5f, BitAgain = 10; // the same as on a job, and then nothing else gets you for a while
        float _downUntil = -1, _bitAt = -99, _fallen; // how far over they are, from 0 to 1

        /// <summary>Flat on their back. (0.8.9)</summary>
        public bool IsDown => Time.time < _downUntil;

        /// <summary>On their feet, with their hands free to do something about it, and not bitten just now.</summary>
        public bool CanBeBitten => _motor && !LockedUp && !InVan && !InUnit && !Flying && !_drone && !_motor.Flies && !Phone && !Board && !CrewUp && !Packing && Wants == Wish.None && !IsDown && Time.time > _bitAt + BitAgain;

        public void KnockDown()
        {
            if (!CanBeBitten) return;
            (_downUntil, _bitAt) = (Time.time + DownFor, Time.time);
            string yelp = Outfits.IsWomans(Skins.Voice) ? "snake_bitten_02" : "snake_bitten_01";
            Sounds.Play(Sounds.IsRecorded(yelp) ? yelp : "can_hit", Eyes.transform.position);
            Sounds.Play("body_fall", Feet);
            Jolt.Shake(0.12f);
            Jolt.Flash(new Color(0.75f, 0.05f, 0.03f, 0.35f));
        }

        /// <summary>You, from behind, at the booth or the phone in your unit.</summary>
        PhoneView SeeCall()
        {
            if (!_motor) return null;
            _canOut = false;
            if (_hands) _hands.Run(false, false, 0, "red", 1);
            var phone = InUnit ? _street.Storage.PhoneBody : _street.Payphone;
            var at = InUnit ? _street.Storage.Phone + Vector3.down * 0.25f : phone.TransformPoint(0, 1.2f, -0.4f);
            return PhoneView.Open(Eyes, _motor, () => new EntityState { Position = Feet.ToRules(), Yaw = _yaw, Pitch = _pitch, State = (int)(_motor.Crouched ? RobberFlags.Crouched : RobberFlags.None) },
                Skins.AtHome, false, phone, at, PhoneCord.Payphone);
        }

        void WalkOnPhone(RobberInput input, float dt)
        {
            input = PhoneView.Only(input);
            _yaw = Mathf.Repeat(_yaw + input.Turn.x, 360);
            _pitch = Mathf.Clamp(_pitch + input.Turn.y, -85, 85);
            (_motor.Flies, _motor.Ghost) = (false, false);
            _motor.Step(input.Move, _yaw, dt);
            MindTheVans(dt);
            Footsteps(dt);
            Eyes.transform.SetPositionAndRotation(_motor.transform.position + Vector3.up * (_motor.Crouched ? 0.95f : Rules.BreakIn.EyeHeight), Quaternion.Euler(_pitch, _yaw, 0));
        }

        void Walk(RobberInput input, float dt)
        {
            bool down = IsDown;
            if (down) (input.Move, input.Aim, input.Climb) = (new MoveInput { Crouch = true }, false, 0);
            else if (_downUntil > 0)
            {
                _downUntil = -1;
                Sounds.PlayFlat("get_up");
            }
            // Over quickly, and back up slowly.
            _fallen = down ? Mathf.Lerp(_fallen, 1, 1 - Mathf.Exp(-12 * dt)) : Mathf.MoveTowards(_fallen, 0, 1.6f * dt);
            if (Aiming) input.Turn *= Casing.ZoomedView / Unzoomed;
            _yaw = Mathf.Repeat(_yaw + input.Turn.x, 360);
            _pitch = Mathf.Clamp(_pitch + input.Turn.y, -85, 85);
            if (input.Light && Aiming)
            {
                // With the camera up, the light key is the flash.
                FlashOn = !FlashOn;
                Sounds.PlayFlat("flashlight");
            }
            else if (input.Light)
            {
                _flashlight.enabled = !_flashlight.enabled;
                Sounds.PlayFlat("flashlight");
            }

            var before = _motor.transform.position;
            _motor.Flies = Flies;
            _motor.Ghost = Ghost;
            _motor.IsHeld = down;
            if (_street.Cans.IsMine) input.Move.Sprint = false; // they're heavy
            StepUpToDog(ref input.Move);
            _motor.Step(input.Move, _yaw, dt, input.Climb);
            if (!InUnit && !_motor.Flies) MindTheVans(dt);
            var here = _motor.transform.position;
            MindTheUnit(here);
            Nearby = _street.LotAt(here);
            // Where there's no door in the way, walking in is all it takes. They wait on the step until the rest of the house is known.
            // Somebody who was flying about in there and has stopped is put out on the doorstep.
            bool ghost = _motor.Flies && Ghost, walkedIn = false;
            if (!ghost && Nearby != null && (here.y < -0.3f || Nearby.House.IsInside(Nearby.FromStreet(here).ToRules())))
            {
                walkedIn = here.y > -0.3f && here.y < 1 && !Nearby.House.IsInside(Nearby.FromStreet(before).ToRules());
                _motor.Teleport(Nearby.House.IsInside(Nearby.FromStreet(before).ToRules()) ? Nearby.Doorstep : before);
            }
            Footsteps(dt);
            HoldArmful();
            KeepPetting(here, dt);
            Eyes.transform.SetPositionAndRotation(_motor.transform.position + Vector3.up * Mathf.Lerp(_motor.Crouched ? 0.95f : Rules.BreakIn.EyeHeight, 0.3f, _fallen), Quaternion.Euler(_pitch, _yaw, 70 * _fallen));

            MindTheCan(input, dt);
            if (Photograph(input, dt) || down) return;
            bool pressed = input.CrackHeld && !_held; // once for each press
            _held = input.CrackHeld;
            if (InUnit && !_motor.Flies && InArms == null)
            {
                LookAround(input);
                return;
            }
            if (!_drone && OfferUnit(here, input)) return;
            if (_drone || here.y > 2.5f) return; // everything's down there
            if (InArms != null)
            {
                WithArmsFull(here, input, walkedIn);
                return;
            }
            if (RunStation(input, here, dt)) return;
            if (PlayBall(input, here, pressed, dt)) return;

            // Somebody who saw you, and is on their way to say so.
            int witness = Home != null && !_street.Cans.IsMine && _street.Life ? _street.Life.WitnessInFrontOf(Eyes.transform) : 0;
            if (witness != 0)
            {
                Prompt = "Shove them";
                if (input.Use) _street.Life.Shove(witness, Eyes.transform.position);
                return;
            }

            // Whoever you're face to face with, unless the crew's full. The key does this before anything else it's for.
            int them = Home != null && !_street.Cans.IsMine && _street.Passersby && (_street.Passersby.Mates?.Length ?? 0) < 3 ? _street.Passersby.InFrontOf(Eyes.transform) : 0;
            if (them != 0)
            {
                OtherPrompt = "Ask them to crew up";
                if (pressed && !_asking) AskToCrewUp(them);
            }

            if (ByCrewVan(here, input)) return;
            if (Nearby != null && !_motor.Flies && (MindTheDog(here, input, dt) || walkedIn) && MayWalkIn)
            {
                string no = Nearby.IsMine ? null : MayGoIn(Nearby);
                if (Nearby.IsMine) Wants = Wish.Home;
                else if (MateAt(Nearby) != null) GoVisiting(Nearby);
                else if (Nearby.IsMyShop && walkedIn) Wants = Wish.Shop; // somebody's had the door off
                else if (no == null) GoIn(Nearby, IsOpenShop(Nearby), reaching: false);
                if (Wants != Wish.None)
                {
                    (_nextWalkIn, _walkedUpTo) = (Time.time + 20, Nearby); // if the server says no, they've been told why
                    return;
                }
                if (walkedIn && no != "")
                {
                    Looking = no;
                    return;
                }
            }
            if (UseCans(input, here, them == 0 && pressed, dt)) return;
            if (Spray(input, dt) || Scrub(input, dt)) return;
            if (_paper && Vector3.Distance(Eyes.transform.position, _paper.position) < 2.6f && Vector3.Angle(Eyes.transform.forward, _paper.position - Eyes.transform.position) < 12)
            {
                Prompt = "Read the paper";
                if (input.Use) Paper = NewspaperScreen.Open(Home);
                return;
            }
            // Before the van, which could be right by the door.
            var touching = AimedOutside();
            if (MendLine(touching, input, dt) || touching && OfferDoor(touching, input, them == 0 && pressed)) return;
            if (OfferPoliceDog(here, input) || OfferDog(here, input)) return;

            var toVan = _van.InverseTransformPoint(here);
            bool byVan = Mathf.Abs(toVan.x) < VanHalfWidth + 1.3f && Mathf.Abs(toVan.z) < VanHalfLength + 1.3f;
            if (byVan)
            {
                if (ByTheBack(here, input, them == 0 && pressed)) return;
                var leader = _street.Passersby ? _street.Passersby.Leader : null;
                if (leader != null)
                {
                    Looking = $"{leader.name} drives";
                    LookingDetail = "Yours waits at home";
                    return;
                }
                Prompt = "Get in the van";
                int loaded = Home == null ? 0 : Home.Purse.InVan + Home.CrewHaul;
                if (loaded > 0 && AtMyStorage) Looking = "Unload from the back";
                if (!input.Use) return;
                if (BackIsOpen) Sounds.PlayFlat("van_back_door");
                VanDoors.Shut();
                Sounds.PlayFlat("van_door");
                Sounds.PlayFlat("van_start", 0.35f);
                _stationUntil = Time.time + 4; // what's on, and how to change it
                _started = Time.time + 0.35f;
                Destroy(_motor.gameObject);
                _motor = null;
                _flashlight.enabled = false;
                Eyes.fieldOfView = Unzoomed;
                Driving = true;
                _settled = false;
                (_cameFrom, _cameTurn, _climbIn) = (Eyes.transform.position, Eyes.transform.rotation, 0); // the view backs out of your head to behind the van
                _headlights.enabled = Dark;
                return;
            }
            var phone = _street.Payphone.position;
            if (Vector3.ProjectOnPlane(here - phone, Vector3.up).magnitude < 1.5f && Vector3.Angle(Eyes.transform.forward, phone + new Vector3(0, 1.4f, -0.4f) - Eyes.transform.position) < 40)
            {
                Prompt = _street.Passersby && _street.Passersby.Rings(Phones.Booth) ? "Answer the phone" : "Use the phone";
                if (!input.Use) return;
                if (Home != null) Phone = PhoneBook.Open(Home, _street, Phones.Booth, see: SeeCall);
                else
                {
                    Sounds.PlayFlat("phone_pickup");
                    Tell("There's no dial tone. You're offline.");
                }
                return;
            }
            if (Home != null && _street.YardAt(here) is { } yard && yard && Vector3.ProjectOnPlane(here - yard.CrewBoard, Vector3.up).magnitude < 2.4f && Vector3.Angle(Eyes.transform.forward, yard.CrewBoard - Eyes.transform.position) < 40)
            {
                Prompt = "Find a crew";
                if (input.Use) Board = BoardScreen.Open(Home, _street.Passersby);
                return;
            }
            if (!_canOut && HasCan && Paint != null && Nearby != null && Paint.IsByWall(Eyes)) ToolPrompt = KeyCaps.Of(Act.NextTool) + "Spray paint";
            if (Nearby == null) return;
            bool hasDoor = Nearby.House.TryGetFrontDoor(out _, out _);
            bool atDoor = Vector3.ProjectOnPlane(here - Nearby.Doorstep, Vector3.up).magnitude < 1.8f;
            if (!hasDoor && (Nearby.IsMine || Nearby.IsMyShop))
            {
                Prompt = Nearby.IsMine ? "Build" : "Build your shop";
                if (input.Use) Wants = Nearby.IsMine ? Wish.Home : Wish.Shop;
            }
            else if (Nearby.House.Business is { } shop && hasDoor && atDoor && !shop.IsOpenAt(Hour))
                (Looking, LookingDetail) = (shop.Name, char.ToUpperInvariant(shop.Hours(Hour)[0]) + shop.Hours(Hour).Substring(1));
        }

        // Up to somebody's door, and in. There's nothing to press but the door: the job starts where you're standing.

        float _nextWalkIn;
        Neighborhood.Lot _walkedUpTo; // the one that's about

        /// <summary>Not into the place that's just turned them away, but anywhere else is fine.</summary>
        bool MayWalkIn => Nearby != _walkedUpTo || Time.time > _nextWalkIn;

        /// <summary>They went to use something, and it's still to be done once the job's started.</summary>
        public bool Reaching { get; private set; }

        public bool LightOn
        {
            get => _flashlight.enabled;
            set => _flashlight.enabled = value;
        }

        /// <summary>Where you're standing and looking, on the street.</summary>
        public Pose Standing => new Pose { At = Feet, Yaw = _yaw, Pitch = _pitch };

        bool IsOpenShop(Neighborhood.Lot lot) => lot.House.Business?.IsOpenAt(Hour) == true;

        void GoIn(Neighborhood.Lot lot, bool walkingIn, bool reaching, bool knocking = false) =>
            (Target, WalkingIn, Reaching, Knocking, Wants) = (lot, walkingIn, reaching, knocking ? lot : null, Wish.Rob);

        void GoVisiting(Neighborhood.Lot lot) => (Target, Wants) = (lot, Wish.Visit);

        /// <summary>The crewmate who lives here, or null. Theirs is a house to go in, and not one to rob.</summary>
        OnlineHouse.MateText MateAt(Neighborhood.Lot lot) => _street.Passersby && !lot.IsMine && lot.House.Business == null ? _street.Passersby.WhoLivesAt(_street.NumberOf(lot)) : null;

        /// <summary>Why they can't go in there, or null. A crew's leader picks the house, and whoever walks in is in on it. (Crews)</summary>
        string MayGoIn(Neighborhood.Lot lot, bool robbing = false)
        {
            var others = _street.Passersby;
            if (others && others.Mates != null && System.Array.Exists(others.Mates, m => m.job == _street.NumberOf(lot) + 1)) return null;
            if (lot.IsMine || lot.IsMyShop || !lot.CanRob) return "";
            if (IsOpenShop(lot) && !robbing) return null; // anybody can go shopping
            if (others && others.Heat == 2) return "Not with a cop behind you";
            if (others && others.Leader is { } leader) return $"{leader.name} picks the house";
            return Parking.IsOutside(_street.NumberOf(lot), new System.Numerics.Vector2(_van.position.x, _van.position.z)) ? null : "Park the van outside first";
        }

        /// <summary>What they're looking at on the outside of the nearest house, if it's in reach.</summary>
        Usable AimedOutside()
        {
            if (Nearby == null || !Nearby.View || !Physics.Raycast(Eyes.transform.position, Eyes.transform.forward, out var hit, RobberPlayer.UseDistance, Layers.UseMask, QueryTriggerInteraction.Collide)) return null;
            var usable = hit.collider.GetComponentInParent<Usable>();
            return usable && usable.Entity > 0 && usable.Entity < Nearby.Job.States.Length && usable.GetComponentInParent<HouseView>() == Nearby.View ? usable : null;
        }

        /// <summary>True if there's something here to open or break into, and it's said so.</summary>
        bool OfferDoor(Usable touching, RobberInput input, bool pressed)
        {
            var info = Nearby.Job.Entities[touching.Entity];
            bool door = info.Kind == EntityKind.Door;
            if (!door && info.Kind is not (EntityKind.Window or EntityKind.Gear or EntityKind.Loot)) return false;
            bool open = IsOpenShop(Nearby), front = door && Nearby.Job.Doors[info.Index].Kind == EdgeKind.FrontDoor;
            // One that's standing open already only has to be walked through. Using it would shut it.
            bool ajar = door && (Nearby.Job.IsOpen(info.Index) || front && Nearby.House.FrontOpen);
            string way = ajar ? "Go in" : "Open";
            if (front && (Nearby.IsMine || Nearby.IsMyShop))
            {
                // Your own door's a door like any other.
                Prompt = way;
                if (input.Use) Wants = Nearby.IsMine ? Wish.Home : Wish.Shop;
                return true;
            }
            if (MateAt(Nearby) is { } mate)
            {
                Looking = $"{mate.name}'s house";
                if (!front) return true;
                Prompt = way;
                if (input.Use) GoVisiting(Nearby);
                return true;
            }
            if (MayGoIn(Nearby, robbing: !front) is { } no)
            {
                if (no == "") return false; // yours, or shut for now
                Looking = no;
                return true;
            }
            if (Nearby.House.Business is { } shop) (Looking, LookingDetail) = (shop.Name, char.ToUpperInvariant(shop.Hours(Hour)[0]) + shop.Hours(Hour).Substring(1));
            else if (Nearby.Insured) (Looking, LookingDetail) = ("They've just moved in", "Nearly everything's insured, so you'd get next to nothing");
            // Going in the front of a shop that's open is only shopping, so robbing it is something else to ask for. (Issue 17)
            Prompt = door ? way : info.Kind == EntityKind.Window ? "Break in" : "Get to work";
            if (OtherPrompt == null && front && open && MayGoIn(Nearby, robbing: true) == null) OtherPrompt = "Rob it";
            else if (OtherPrompt == null && front && Nearby.House.Business == null && Nearby.Neighbor != null && Home?.Purse.HasDisguise == true && Hour >= Rules.BreakIn.CallsFrom && Hour < Rules.BreakIn.CallsUntil) OtherPrompt = "Knock, in uniform";
            else pressed = false;
            if (input.Use) GoIn(Nearby, front && open, reaching: !ajar);
            else if (pressed) GoIn(Nearby, false, reaching: true, knocking: !open);
            return true;
        }

        /// <summary>
        /// A dog loose in the yard doesn't let anybody stroll past it. True once it's noticed them and there's a job to begin over it.
        /// With no job to be had, it stands there and barks. Walking up to it to pet it is fine.
        /// </summary>
        bool MindTheDog(Vector3 here, RobberInput input, float dt)
        {
            if (Nearby.IsMine || Nearby.IsMyShop || MateAt(Nearby) != null || !Nearby.View || here.y > 1 || Nearby.Dog is not { } dog || Nearby.House.IsInside(dog.State.Position)) return false;
            var way = HeadOf(Nearby) - Eyes.transform.position;
            bool friendly = !input.Move.Sprint && Vector3.Angle(Vector3.ProjectOnPlane(Eyes.transform.forward, Vector3.up), Vector3.ProjectOnPlane(way, Vector3.up)) < 35;
            var me = Nearby.FromStreet(here).ToRules();
            if (!dog.Notices(me, _motor.Crouched, friendly, () => !Physics.Raycast(Eyes.transform.position, way, way.magnitude - 0.2f, 1 << Layers.Solid, QueryTriggerInteraction.Ignore), dt)) return false;
            if (MayGoIn(Nearby) == null && MayWalkIn) return true;
            if (!dog.Barks) dog.Bark(me);
            return false;
        }

        PettingHand _petting;
        Neighborhood.Lot _petted;

        /// <summary>The top of the dog's head, about.</summary>
        static Vector3 HeadOf(Neighborhood.Lot lot)
        {
            var dog = lot.Dog.State;
            float small = Dogs.BodyOf(lot.House.Dog?.Coat ?? Dogs.Plain.Coat) == "dog_terrier" ? 0.5f : 1;
            return lot.ToStreet(dog.Position.ToUnity() + Quaternion.Euler(0, dog.Yaw, 0) * Vector3.forward * 0.28f * small + Vector3.up * (lot.Dog.IsAsleep ? 0.35f : 0.75f) * small);
        }

        /// <summary>Any calm dog that's in reach, over the fence too. (0.8.12)</summary>
        bool OfferDog(Vector3 here, RobberInput input)
        {
            var lot = _street.LotBeside(here);
            if (_canOut || lot == null || !lot.View || lot.Dog is not { } dog || !dog.CanPet(lot.FromStreet(here).ToRules())) return false;
            var way = HeadOf(lot) - Eyes.transform.position;
            if (Vector3.Dot(Eyes.transform.forward, way.normalized) < 0.8f || Physics.Raycast(Eyes.transform.position, way, way.magnitude - 0.2f, 1 << Layers.Solid, QueryTriggerInteraction.Ignore)) return false;
            if (_petting && _petting.IsOut) return true;
            _policeDog = 0;
            Prompt = "Pet " + ((lot.IsMine || lot.IsMyShop) && lot.House.Dog != null ? lot.House.Dog.Name : "the dog");
            if (!input.Use || !dog.TryPet(lot.FromStreet(here).ToRules())) return true;
            if (!_petting) _petting = PettingHand.Build(Eyes.transform);
            _petting.Begin();
            _petted = lot;
            Sounds.Play("dog_pet", way + Eyes.transform.position);
            if (!dog.IsAsleep) Sounds.Play("dog_happy", way + Eyes.transform.position); // let it sleep
            return true;
        }

        /// <summary>A step nearer to a police dog, or the hand wouldn't reach it.</summary>
        void StepUpToDog(ref MoveInput move)
        {
            if (_policeDog == 0 || !_petting || !_petting.IsOut || !_street.Life || _street.Life.DogInReach(Feet) != _policeDog || move.Direction != Vector2.zero) return;
            var way = Vector3.ProjectOnPlane(_street.Life.HeadOf(_policeDog) - Feet, Vector3.up);
            if (way.magnitude < ArmsLength) return;
            var ahead = Quaternion.Euler(0, -_yaw, 0) * way.normalized * 0.6f;
            (move.Direction, move.Sprint) = (new Vector2(ahead.x, ahead.z), false);
        }

        const float ArmsLength = 0.55f;

        int _policeDog, _pats; // whose dog it is, and how many it's had lately
        float _lastPat;

        /// <summary>One that's out walking with its officer, who lets you off with one pat and not much more. (Issue 78)</summary>
        bool OfferPoliceDog(Vector3 here, RobberInput input)
        {
            if (Time.time - _lastPat > 12) _pats = 0;
            if (_canOut || !_street.Life || _street.Passersby && _street.Passersby.Heat >= 2) return false;
            int officer = _street.Life.DogInReach(here);
            if (officer == 0) return false;
            var head = _street.Life.HeadOf(officer);
            var way = head - Eyes.transform.position;
            if (Vector3.Dot(Eyes.transform.forward, way.normalized) < 0.8f || Physics.Raycast(Eyes.transform.position, way, way.magnitude - 0.2f, 1 << Layers.Solid, QueryTriggerInteraction.Ignore)) return false;
            if (_petting && _petting.IsOut) return true;
            Prompt = "Pet the police dog";
            if (!input.Use) return true;
            if (!_petting) _petting = PettingHand.Build(Eyes.transform);
            _petting.Begin();
            if (officer != _policeDog) _pats = 0;
            (_petted, _policeDog, _lastPat) = (null, officer, Time.time);
            if (++_pats == 2) Tell("\"That's a working dog.\"");
            Sounds.Play("dog_pet", head);
            Sounds.Play("dog_happy", head);
            return true;
        }

        /// <summary>The hand on its head, and the view turning to it at first.</summary>
        void KeepPetting(Vector3 here, float dt)
        {
            if (!_petting) return;
            bool police = _policeDog != 0 && _street.Life, there = police ? _street.Life.DogInReach(here) == _policeDog : _petted != null && _petted.View && _petted.Dog is { } dog && dog.CanPet(_petted.FromStreet(here).ToRules());
            var head = !there ? Vector3.zero : police ? _street.Life.HeadOf(_policeDog) : _petted.View.DogsHead ?? HeadOf(_petted);
            if (there && police && _petting.IsOut) _street.Life.Hold(_policeDog);
            if (there && _petting.IsNew)
            {
                var to = Quaternion.LookRotation(head - Eyes.transform.position).eulerAngles;
                float ease = 1 - Mathf.Exp(-7 * dt);
                (_yaw, _pitch) = (Mathf.Repeat(Mathf.LerpAngle(_yaw, to.y, ease), 360), Mathf.Clamp(Mathf.LerpAngle(_pitch, to.x, ease), -85, 85));
            }
            _petting.Run(there ? head : (Vector3?)null, dt);
        }

        bool _asking;

        async void AskToCrewUp(int them)
        {
            _asking = true;
            try
            {
                await Home.InviteToCrew(them);
                if (this) Tell("You asked them. They've got a minute to say yes.");
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (this) Tell(Online.Explain(e));
            }
            finally
            {
                _asking = false;
            }
        }

        // Your storage unit

        /// <summary>The lot with your unit is the one your van's at.</summary>
        bool AtMyStorage => _van && _street.YardAt(_van.position) is { } yard && yard && (yard == _street.Storage || !_street.Storage.IsMine);

        /// <summary>Whether you're in there, and bringing the door down behind you once you've gone.</summary>
        void MindTheUnit(Vector3 here)
        {
            var storage = _street.Storage;
            storage.AreIn = InUnit = storage.IsIn(here);
            if (storage.IsUp && !InUnit && Vector3.Distance(here, storage.Outside) > StorageLot.LeavesOpen - 1) storage.Roll(false);
        }

        /// <summary>Your own door, from outside it.</summary>
        bool OfferUnit(Vector3 here, RobberInput input)
        {
            var storage = _street.Storage;
            if (Home == null || InArms != null || !storage.IsMine || InUnit || Mathf.Abs(here.y - storage.Outside.y) > 1.2f || Vector3.ProjectOnPlane(here - storage.Outside, Vector3.up).magnitude > 1.7f ||
                Mathf.Abs(Mathf.DeltaAngle(_yaw, 0)) > 70) return false; // they all face south
            Prompt = storage.IsUp ? "Close your storage unit" : "Open your storage unit";
            if (input.Use) RollUnit();
            return true;
        }

        void RollUnit()
        {
            var storage = _street.Storage;
            if (!storage.IsUp) storage.Stock(Home.Purse);
            storage.Roll(!storage.IsUp);
        }

        /// <summary>Inside: look at what you've got, use the phone, or see to the door.</summary>
        void LookAround(RobberInput input)
        {
            var storage = _street.Storage;
            var here = _motor.transform.position;
            if (Vector3.ProjectOnPlane(here - storage.Phone, Vector3.up).magnitude < 1.4f && Vector3.Angle(Eyes.transform.forward, storage.Phone - Eyes.transform.position) < 35)
            {
                Prompt = "Use the phone";
                if (input.Use) Phone = PhoneBook.Open(Home, _street, Phones.Storage, () => storage.Stock(Home.Purse), SeeCall);
                return;
            }
            if (Vector3.ProjectOnPlane(here - storage.Bench, Vector3.up).magnitude < 1.7f && Vector3.Angle(Eyes.transform.forward, storage.Bench - Eyes.transform.position) < 40)
            {
                Prompt = "Pack for a job";
                if (input.Use) Packing = PackingScreen.Open(Home, () => storage.Stock(Home.Purse));
                return;
            }
            if (Physics.Raycast(Eyes.transform.position, Eyes.transform.forward, out var hit, 5, 1 << Layers.Solid | 1 << Layers.Touchable) &&
                hit.collider.GetComponentInParent<StorageYard.Stored>() is StorageYard.Stored thing && thing)
            {
                (Looking, LookingDetail) = (thing.Label, thing.Detail);
                return;
            }
            if (here.z > storage.Outside.z + 3.2f || Mathf.Abs(Mathf.DeltaAngle(_yaw, 180)) > 60) return;
            Prompt = storage.IsUp ? "Pull the door down" : "Open the door";
            if (input.Use) RollUnit();
        }

        async void Unload()
        {
            _unloading = true;
            try
            {
                int count = Home.Purse.InVan + Home.CrewHaul, had = Home.Purse.Cash;
                bool crews = Home.CrewHaul > 0; // that's sold on the spot, and split
                await Home.MoveMoney("unload", null, 1);
                if (!this) return;
                for (int i = 0; i < Mathf.Min(count, 5); i++) Sounds.PlayFlat("storage_drop", i * 0.35f);
                Tell(crews ? $"Sold. Your cut's ${Home.Purse.Cash - had:n0}." : _street.Storage.IsMine ? $"It's all in your unit, number {_street.Storage.Number}." : "It's all in storage.");
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (this) Tell(Online.Explain(e));
            }
            finally
            {
                _unloading = false;
            }
        }

        void Footsteps(float dt)
        {
            if (_motor.Landed) Sounds.Play("land", _motor.transform.position);
            if (!_motor.Grounded || _motor.Speed < 0.5f) return;
            _strideLeft -= _motor.Speed * dt;
            if (_strideLeft > 0) return;
            _strideLeft = RobberPlayer.Stride(_motor.Speed, _motor.Crouched);
            Sounds.PlayVaried(RobberPlayer.Underfoot(_motor.transform.position), _motor.transform.position, _motor.Crouched ? 0.3f : 1);
        }

        // Riding in the crew van (docs/plan-crews.md, stage 6)

        Vector3 _rideAt, _rideRight = Vector3.right;
        float _askedRide = -10;
        bool _climbing;

        /// <summary>By a door of the crew van: up front, or the back.</summary>
        bool ByCrewVan(Vector3 here, RobberInput input)
        {
            var van = Home != null && _street.Passersby ? _street.Passersby.CrewVan : null;
            if (!van) return false;
            var to = van.InverseTransformPoint(here);
            if (Mathf.Abs(to.x) > VanHalfWidth + 1.3f || Mathf.Abs(to.z) > VanHalfLength + 1.3f || !_street.Passersby.CrewVanStill) return false;
            bool back = to.z < -0.8f;
            Prompt = back ? "Get in the back" : "Ride up front";
            if (input.Use && !_climbing) ClimbIn(back ? 2 : 1);
            return true;
        }

        async void ClimbIn(int seat)
        {
            _climbing = true;
            try
            {
                int got = await Home.Ride(seat);
                if (!this || !_motor || !_street.Passersby || !_street.Passersby.CrewVan) return;
                Sounds.PlayFlat(DoorOf(got));
                Destroy(_motor.gameObject);
                _motor = null;
                _flashlight.enabled = false;
                (Seat, _askedRide) = (got, Time.unscaledTime);
                _stationUntil = Time.time + 4;
                _rideAt = _street.Passersby.CrewVan.position;
                _settled = false;
                (_cameFrom, _cameTurn, _climbIn) = (Eyes.transform.position, Eyes.transform.rotation, 0);
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (this) Tell(Online.Explain(e));
            }
            finally
            {
                _climbing = false;
            }
        }

        async void ClimbOut()
        {
            try
            {
                await Home.Ride(0);
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                // The server hears it from where they are next.
            }
        }

        /// <summary>The same view as whoever's driving.</summary>
        void Ride(RobberInput input, float dt)
        {
            var others = _street.Passersby;
            var van = others ? others.CrewVan : null;
            bool putOut = !van || others.Seat == 0 && Time.unscaledTime - _askedRide > 1.5f; // the crew's over, or the van's gone
            if (van)
            {
                (_rideAt, _rideRight) = (van.position, van.right);
                LookAround(van.eulerAngles.y, input);
                Chase(dt, _rideAt, 0, Quaternion.Euler(_pitch, _yaw, 0));
                Nearby = _street.LotBeside(_rideAt);
            }
            if (Time.time < _stationUntil && _onRadio >= 0) Looking = Stations.Name(_onRadio); // the driver has the dial
            bool still = van && others.CrewVanStill;
            if (still) Prompt = "Get out";
            if (!putOut && !(still && input.Use)) return;
            if (!putOut) ClimbOut();
            Sounds.PlayFlat(DoorOf(Seat));
            StepOut(_rideAt, _rideRight);
        }

        /// <summary>The first two seats are in the cab, and the rest are in the back.</summary>
        static string DoorOf(int seat) => seat >= 2 ? "van_back_door" : "van_door";

        /// <summary>
        /// The server's put your van somewhere: home, because you've joined a crew, or right where the crew's was, because you lead now.
        /// If you were riding in that, you've got the wheel.
        /// </summary>
        public void PutVan(Pose to, bool crews)
        {
            bool drives = Riding && crews;
            if (Driving) StepOut(_van.position, _van.right);
            _speed = 0;
            Move(to.At, to.Yaw);
            _headlights.enabled = false;
            if (!drives) return;
            Seat = 0;
            Driving = true;
            _started = Time.time;
            _settled = false;
            Sounds.PlayFlat("take_the_wheel");
            Tell("You're driving now.");
        }

        // Driving

        void Bump()
        {
            if (Mathf.Abs(_speed) > 2 && Time.time > _nextBump) Sounds.PlayFlat("van_bump");
            if (Mathf.Abs(_speed) > 0.5f) _nextBump = Time.time + 0.6f; // once, however long it's against it
        }

        void Drive(RobberInput input, float dt)
        {
            float pedal = input.Move.Direction.y, wheel = input.Move.Direction.x;
            bool braking = pedal * _speed < 0 && Mathf.Abs(_speed) > 0.5f;
            if (braking && !_braking && Mathf.Abs(_speed) > 4) Sounds.PlayFlat("van_brake");
            _braking = braking;
            if (pedal == 0) _speed = Mathf.MoveTowards(_speed, 0, Roll * dt);
            else if (pedal * _speed < 0) _speed = Mathf.MoveTowards(_speed, 0, Brakes * dt);
            else _speed = Mathf.Clamp(_speed + pedal * Pull * dt, -ReverseSpeed, TopSpeed);

            float yaw = _vanYaw + wheel * _speed / TurningCircle * Mathf.Rad2Deg * Mathf.InverseLerp(TopSpeed * 2.2f, 0, Mathf.Abs(_speed)) * dt;
            var at = _van.position + Quaternion.Euler(0, yaw, 0) * Vector3.forward * _speed * dt;
            _street.Traffic.JustHit = null;
            if (OnRoad(at, yaw))
            {
                Move(at, yaw);
                if (_street.Life.RunOver(_van.position, _vanYaw, _speed)) (_speed, _jolted) = (_speed * 0.7f, Time.time);
            }
            else if (_street.Traffic.JustHit is { } hit && Mathf.Abs(_speed) > 1.5f)
            {
                // Into the side of somebody. You both know about it.
                if (!_street.Life.Rammed(hit, _speed)) Bump();
                (_speed, _jolted) = (-_speed * 0.3f, Time.time);
            }
            else if (Scraping(at) is { } along && OnRoad(along, _vanYaw))
            {
                // Scrape along the kerb.
                Bump();
                _speed = Mathf.MoveTowards(_speed, 0, Brakes * dt);
                Move(along, _vanYaw);
            }
            else
            {
                Bump();
                _speed = 0;
            }
            _headlights.enabled = Dark;
            SetDriver(_van, true);

            LookAround(_vanYaw, input);
            // Only going forward: stopped or backing up, they're looking somewhere else on purpose.
            if (Settings.Centers && _speed > 1 && Time.time > _lookedAt + CenterAfter) Center(_vanYaw, dt);
            float since = Time.time - _jolted, jolt = since < 1 ? Mathf.Exp(-6 * since) * Mathf.Sin(since * 32) : 0;
            Chase(dt, _van.position, _speed, Quaternion.Euler(_pitch + jolt * 2.5f, _yaw, jolt * 1.5f));

            if (input.Light) Retune();
            if (Time.time < _stationUntil) (Looking, LookingDetail) = (Stations.Name(_station), KeyCaps.Of(Act.Light) + "next station");

            Nearby = _street.LotBeside(_van.position);
            if (Mathf.Abs(_speed) > 0.6f) return;
            Prompt = "Get out";
            if (input.Use)
            {
                _speed = 0;
                Sounds.PlayFlat("van_door");
                _headlights.enabled = false;
                StepOut(_van.position, _van.right);
                if (AtMyStorage) CountHaul();
                return;
            }
        }

        /// <summary>Out of a van, onto the sidewalk.</summary>
        void StepOut(Vector3 van, Vector3 right)
        {
            Eyes.fieldOfView = Unzoomed;
            Jolt.Flash(Color.black, 0.3f); // out of the chase view and into your own eyes, through a blink
            var (far, left) = Road.From(van.x, van.z);
            _yaw = Road.Turned(far, left > 0 ? 0 : 180);
            if (left > Neighborhood.RoadHalf && Road.IsMain(far))
            {
                // In front of the storage units. Out of whichever side is nearer the road.
                var side = right * (VanHalfWidth + 0.8f);
                StandAt(van + (side.z > 0 ? -side : side) + Vector3.up * 0.02f);
                return;
            }
            StandAt(Neighborhood.OnStreet(far, 0, Mathf.Sign(left) * (Road.EdgeAt(far) - HouseView.SidewalkWidth / 2 + 0.2f)));
        }

        /// <summary>Somebody driving into you shoves you out of the way. Standing in the road doesn't stop them.</summary>
        void MindTheVans(float dt)
        {
            var shove = _street.Traffic.Shove(_motor.transform.position);
            if (shove != Vector3.zero) _motor.Shove(Vector3.ClampMagnitude(shove, 8 * dt));
        }

        /// <summary>A cop's got the door open. Out you come, onto the ground.</summary>
        public void DragOut()
        {
            if (InVan)
            {
                Sounds.PlayFlat(DoorOf(Seat));
                var (van, right) = Riding ? (_rideAt, _rideRight) : (_van.position, _van.right);
                if (Riding) ClimbOut();
                _speed = 0;
                _headlights.enabled = false;
                StepOut(van, right);
            }
            if (!_motor) return;
            (_downUntil, _bitAt) = (Time.time + DownFor, Time.time);
            Sounds.Play("body_fall", Feet);
            Jolt.Shake(0.12f);
        }

        bool _told;

        /// <summary>What they say at the window. They're never in a hurry. (docs/plan-cops.md)</summary>
        void HearThemOut()
        {
            bool near = _street.Passersby && _street.Passersby.Wanted && InVan && _street.Life.IsPulledOver(Feet, 7);
            if (near && !_told) Tell("\"Step out of the van.\"");
            _told = near;
        }

        /// <summary>The rest of the crew may have put things in your van since you last heard.</summary>
        async void CountHaul()
        {
            if (Home == null || !_street.Passersby || !(_street.Passersby.Mates?.Length > 0)) return;
            try
            {
                await Home.RefreshPurse();
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                // It asks again next time.
            }
        }

        const float ChaseNear = 7, ChaseFarthest = 8.5f, ChaseWider = 6, ChaseBack = 4, ChaseFrom = 2.8f, ClimbInTime = 0.5f, ChasePitch = 14, CenterAfter = 1.5f;
        Vector3 _cameFrom;
        Quaternion _cameTurn;
        float _climbIn = 1, _chaseFar, _lookedAt;

        /// <summary>
        /// Looking around from behind a van, whether you're driving it or not. The view turns when the van does, and otherwise stays where
        /// you put it. It starts out right behind.
        /// </summary>
        void LookAround(float van, RobberInput input)
        {
            if (!_settled) (_yaw, _pitch, _chaseYaw, _chaseFar) = (van, ChasePitch, van, ChaseFar(0));
            _settled = true;
            if (input.Turn != Vector2.zero) _lookedAt = Time.time;
            _yaw = Mathf.Repeat(_yaw + Mathf.DeltaAngle(_chaseYaw, van) + input.Turn.x, 360);
            _pitch = Mathf.Clamp(_pitch + input.Turn.y, -5, 50);
            _chaseYaw = van;
        }

        /// <summary>Eases the view back to right behind the van. At the usual speed it's most of the way there in under a second.</summary>
        void Center(float van, float dt)
        {
            float k = 1 - Mathf.Exp(-3 * Settings.CenterSpeed * dt);
            (_yaw, _pitch) = (Mathf.Repeat(Mathf.LerpAngle(_yaw, van, k), 360), Mathf.Lerp(_pitch, ChasePitch, k));
        }

        /// <summary>Further back, and a little wider, the faster it goes.</summary>
        static float ChaseFar(float speed) => Mathf.Lerp(ChaseNear, ChaseFarthest, Mathf.Abs(speed) / TopSpeed);

        /// <summary>
        /// Behind the van, but never through a house or a wall: it comes in to whatever's in the way, and backs out again slowly once
        /// it's clear. Getting in, it eases there from where your eyes were.
        /// </summary>
        void Chase(float dt, Vector3 van, float speed, Quaternion look)
        {
            var middle = van + Vector3.up * 1.7f;
            var back = -(look * Vector3.forward);
            float want = ChaseFar(speed), far = want;
            // From behind the van's own back end, so it doesn't find the van.
            if (Physics.SphereCast(middle + back * ChaseFrom, 0.3f, back, out var hit, want - ChaseFrom, Layers.SightMask, QueryTriggerInteraction.Ignore))
                far = ChaseFrom + hit.distance;
            _chaseFar = far < _chaseFar ? far : Mathf.MoveTowards(_chaseFar, far, ChaseBack * dt);
            var at = middle + back * _chaseFar;
            float fov = Unzoomed + ChaseWider * Mathf.Clamp01(speed / TopSpeed);
            _climbIn = Mathf.Min(1, _climbIn + dt / ClimbInTime);
            float k = Mathf.SmoothStep(0, 1, _climbIn);
            Eyes.transform.SetPositionAndRotation(Vector3.Lerp(_cameFrom, at, k), Quaternion.Slerp(_cameTurn, look, k));
            Eyes.fieldOfView = Mathf.Lerp(Unzoomed, fov, k);
        }

        bool IsLeftOn => _leftOn && !Driving;

        /// <summary>Turns the van's radio to the next station, which is partway through whatever's on.</summary>
        void Retune()
        {
            _station = Stations.Last = (_station + 1) % Stations.Count;
            _stationUntil = Time.time + 3;
        }

        void Move(Vector3 at, float yaw)
        {
            _vanYaw = Mathf.Repeat(yaw, 360);
            _van.SetPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
        }

        /// <summary>The same way along the road, without getting any nearer the curb. Null where that's some other piece of road.</summary>
        Vector3? Scraping(Vector3 to)
        {
            var (_, left) = Road.From(_van.position.x, _van.position.z, out int from);
            var (along, _) = Road.From(to.x, to.z, out int part);
            return part == from ? Neighborhood.OnStreet(along, to.y, left) : (Vector3?)null;
        }

        bool OnRoad(Vector3 at, float yaw)
        {
            var turn = Quaternion.Euler(0, yaw, 0);
            var was = Quaternion.Euler(0, _vanYaw, 0);
            if (_street.Passersby && _street.Passersby.RunsInto(at, yaw, _van.position, _vanYaw)) return false;
            for (int i = 0; i < 6; i++)
            {
                var spot = new Vector3((i & 1) == 0 ? -VanHalfWidth : VanHalfWidth, 0, (i / 2 - 1) * VanHalfLength);
                var corner = at + turn * spot;
                if (_street.HitsCar(corner)) return false;
                // Something that drove into you doesn't hold you there: you can always back out of it.
                if (_street.HitsMoving(corner) && !_street.HitsMoving(_van.position + was * spot)) return false;
                if (StorageLot.IsPaved(new System.Numerics.Vector2(corner.x, corner.z))) continue;
                if (!_street.IsRoad(corner, KerbOverlap)) return false;
            }
            return true;
        }
    }
}
