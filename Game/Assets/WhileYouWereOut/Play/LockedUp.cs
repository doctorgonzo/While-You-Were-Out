using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    // Being arrested: the ride in the back of the police car, or of the wagon if the server has no rides, the cell, and being let go. The server says when you're in and when you're out.
    // (docs/plan-station.md)
    public sealed partial class StreetPlayer
    {
        const float RideTakes = 6, RideFrom = 52, DarkFor = 0.5f, PayTakes = 1, WaitsFor = 4;

        static readonly string[] DeskSays =
        {
            // In the same order as DeskLines.
            "\"Make yourself comfortable.\"", "\"Mattress is older than you are.\"", "\"Quiet night, until you.\"", "\"You get one phone call. It's broken.\"", "\"Back again?\"",
        };

        static readonly string[] DeskLines = { "desk_comfortable", "desk_mattress", "desk_quiet_night", "desk_phone_call", "desk_back_again" };

        /// <summary>What the server says about it, or null if you're free.</summary>
        OnlineHouse.CellText Told => _street.Passersby ? _street.Passersby.Cell : null;

        bool _lockedUp, _paying, _paid, _picking, _slipped;
        int _tries;
        float _picked;
        float _waiting, _rideLeft, _payHeld, _nextRadio;
        Transform _wagon;
        AudioSource _ride;
        Light _beacon;
        SelfView _bunk; // for as long as they're sitting on it
        Vector3 _seat;

        /// <summary>In the wagon or in a cell.</summary>
        public bool LockedUp => _lockedUp;

        /// <summary>The cell you're in and what it takes to get out, once you're there.</summary>
        public OnlineHouse.CellText InCell => _lockedUp && _rideLeft <= 0 && !InCopCar && !IsWalked ? Told : null;

        /// <summary>In the back of a police car, on the way to the jail. The server says when that's over, and nothing you press does. (docs/plan-seamless.md, step 4)</summary>
        public bool InCopCar { get; private set; }

        /// <summary>A cop's walking you to your cell, or out of it. You can look around, and that's all.</summary>
        public bool IsWalked { get; private set; }

        /// <summary>How dark the picture is: going into the wagon, coming out of it, and until the server's said where you're going.</summary>
        public float Shade => _waiting > 0 ? _stayed ? 0 : 1 : _rideLeft > 0 ? Mathf.Clamp01(Mathf.Max(1 - (RideTakes - _rideLeft) / DarkFor, 1 - _rideLeft / DarkFor)) : 0;

        /// <summary>They've been let go.</summary>
        public System.Action Freed = () => { };

        /// <summary>
        /// You've just been arrested on a job, and the server's about to say which cell. Better a dark screen than a look at your own front
        /// door, unless you're still right where they put the cuffs on. Then you stay there, and can look around until the car's got you.
        /// </summary>
        public void AwaitCell(bool stayed = false) => (_waiting, _stayed) = (WaitsFor, stayed);
        bool _stayed;

        /// <summary>In cuffs, right where they were put on, until the server says which car.</summary>
        public bool InCuffs => _waiting > 0 && _stayed;

        /// <summary>True if there's nothing else you can do this frame.</summary>
        bool RunLockedUp()
        {
            var cell = Told;
            int car = _street.Passersby ? _street.Passersby.InCopCar : 0;
            if (InCopCar && car == 0) GetOut(cell);
            if (_street.Station) _street.Station.Lifts = _lockedUp && cell != null && (_digging || _crawling && _far < 2) ? cell.cell : -1;
            if (_street.Station) _street.Station.Holds = _lockedUp && cell is { open: false } ? cell.cell : -1;
            if (cell is { open: true })
            {
                if (_lockedUp) SlipOut(cell);
                return false; // out and about, until they've lost you or got you
            }
            if (_slipped)
            {
                _slipped = false;
                if (cell == null)
                {
                    Tell("You got away.");
                    Freed();
                    return false;
                }
            }
            if (!_lockedUp)
            {
                if (cell == null)
                {
                    _waiting = Mathf.Max(0, _waiting - Time.deltaTime);
                    if (_waiting > 0 && _stayed && _motor)
                    {
                        Prompt = OtherPrompt = ToolPrompt = Looking = LookingDetail = null;
                        You.Turn((Controls != null ? Controls() : _controls.Read()).Turn);
                        You.See(Mathf.Min(Time.deltaTime, 0.1f));
                    }
                    else if (_waiting <= 0 && _stayed) LeftBehind();
                    return _waiting > 0;
                }
                if (IsDown && _waiting <= 0) return false; // let them hit the ground first
                if (_street.Passersby.Sent is { } sent)
                {
                    WaitForCar(sent, Time.deltaTime);
                    return true;
                }
                _waitsForCar = false;
                TakeIn(cell);
            }
            else if (cell == null)
            {
                LetGo();
                return true;
            }
            else if (car != 0 && !InCopCar) GetIn();
            bool walked = !InCopCar && _street.Passersby.Escorts.FindMine(out _, out _, out _);
            if (walked && !IsWalked) SetOff();
            else if (!walked && IsWalked)
            {
                IsWalked = false;
                Arrive(false);
            }
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            var input = Controls != null ? Controls() : _controls.Read();
            Prompt = OtherPrompt = ToolPrompt = Looking = LookingDetail = null;
            HoldProgress = 0;
            Outdoors.Hear(this, false, Dark, dt);
            You.Breathe(false, false, dt);
            You.Cab.Hear(false, 0, _onRadio = -1, dt);
            Sounds.Fade(_hum, "storage_inside", false, dt);
            if (!_bunk)
            {
                You.Turn(input.Turn);
            }
            if (InCopCar) RideInBack(dt);
            else if (IsWalked) WalkAlong(dt);
            else if (_rideLeft > 0) RideWagon(input, dt);
            else Serve(cell, input, dt);
            return true;
        }

        void TakeIn(OnlineHouse.CellText cell)
        {
            // Somebody who quit and came back has had theirs, and nobody's driven across the lobby.
            bool rides = !_street.Passersby.CellAtFirst && !_street.Passersby.HadRide && JailRide.Needed(new System.Numerics.Vector2(Feet.x, Feet.z)), cuffed = _waiting > 0;
            _cameDark = Shade > 0 || _street.Passersby.CellAtFirst;
            (_tries, _picked, _picking) = (cell.tries, 0, false);
            PutDown();
            _lockedUp = true;
            _downUntil = -1;
            if (_street.Passersby.InCopCar != 0)
            {
                if (!cuffed) Sounds.PlayFlat("handcuffs", 1.4f); // or they went on in the house, and that's been heard
                GetIn();
                return;
            }
            if (_street.Passersby.Escorts.FindMine(out _, out _, out _))
            {
                if (!cuffed) Sounds.PlayFlat("handcuffs", 1.4f);
                if (_cameDark) Jolt.Flash(Color.black, 0.5f);
                SetOff();
                return;
            }
            StandInCell(cell);
            if (rides) GetInWagon();
            else Arrive();
        }

        /// <summary>Whatever they had out or open.</summary>
        void PutDown()
        {
            NewToCell();
            NewToSneaking();
            if (Phone) Destroy(Phone.gameObject);
            if (Packing) Destroy(Packing.gameObject);
            if (CrewUp) Destroy(CrewUp.gameObject);
            if (Board) Destroy(Board.gameObject);
            if (Paper) Destroy(Paper.gameObject);
            if (_drone) Destroy(_drone.gameObject);
            if (Album) Album.HoldRoll(false, AlbumOwner, _street.NameOfLot, 0);
            (Phone, Packing, CrewUp, Board, Paper, _drone, _droneBody, _homing) = (null, null, null, null, null, null, null, null);
            (Flying, Aiming, InUnit, _canOut, _waiting, _payHeld, _paid) = (false, false, false, false, 0, 0, false);
            (Nearby, Framed, Target, Wants) = (null, null, null, Wish.None);
            if (_hands) _hands.Spray(false, false, 0, "red", 1);
            if (_hands) _hands.Pet(null, 1);
            _yours.Stop();
            _flashlight.On = false;
            Eyes.fieldOfView = Unzoomed;
        }

        bool _waitsForCar;

        /// <summary>No police car was near enough to put them in, so one's been sent for. They stand there in cuffs till it's pulled up.</summary>
        void WaitForCar(OnlineHouse.InCarText car, float dt)
        {
            if (!_waitsForCar)
            {
                bool cuffed = _waiting > 0;
                _waitsForCar = true;
                PutDown();
                if (!cuffed) Sounds.PlayFlat("handcuffs", 1.4f);
                var place = new Vector3(car.x, car.y, car.z);
                if (!_motor || Vector3.Distance(Feet, place) > 4) StandAt(place);
                else StandUp();
            }
            (_waiting, _stayed) = (WaitsFor, true);
            Prompt = OtherPrompt = ToolPrompt = Looking = LookingDetail = null;
            You.Turn((Controls != null ? Controls() : _controls.Read()).Turn);
            You.See(Mathf.Min(dt, 0.1f));
        }

        void StandInCell(OnlineHouse.CellText cell)
        {
            StandUp();
            var at = Jail.InCell(cell.cell, cell.spot);
            StandAt(new Vector3(at.X, 0.03f, at.Y));
            (_yaw, _pitch) = (Jail.LooksOut(cell.cell), 0); // at the bars
        }

        // The ride in the back of a police car

        const float LooksUp = -50, LooksDown = 60, Twists = 150; // degrees, with your hands behind you
        const float PutIn = 1.1f, FromNear = 25; // seconds, and meters. From any further off it's a blink instead
        float _gettingIn = 1;
        Vector3 _wasAt;
        Quaternion _wasTurned;

        void GetIn()
        {
            StandUp();
            _rideAt = Feet;
            You.Motor.Sit();
            (Driving, Seat, InCopCar) = (false, 0, true);
            if (_van) SetDriver(_van, false);
            _street.Life.RidingIn = _street.Passersby.InCopCar;
            var car = _street.Life.JailCar(_street.Life.RidingIn);
            (_wasAt, _wasTurned) = (Eyes.transform.position, Eyes.transform.rotation);
            _gettingIn = car && Shade <= 0 && !_cameDark && Vector3.Distance(car.position, _wasAt) < FromNear && CanSee(car) ? 0 : 1;
            (_yaw, _pitch) = (car ? car.eulerAngles.y : 0, 0);
            _inBack = float.NaN;
            _ride = Sounds.FlatLoop("wagon_inside", OnBody);
            if (_gettingIn >= 1) Jolt.Flash(Color.black, 0.5f);
            Sounds.PlayFlat("van_door");
        }

        /// <summary>Whether the view can go straight there without going through a wall.</summary>
        bool CanSee(Transform car)
        {
            if (IndoorsAt(Feet) != null) return false;
            return !Physics.Linecast(_wasAt, car.position + Vector3.up * 1.7f, out var hit, 1 << Layers.Solid, QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(car);
        }

        Neighborhood.Lot IndoorsAt(Vector3 at) => _street.LotAt(at) is { } lot && lot.House.IsInside(lot.FromStreet(at).ToRules()) ? lot : null;

        /// <summary>Nobody ever said which cell. The house is shut up again by now, so they're not left in there.</summary>
        void LeftBehind()
        {
            _stayed = false;
            if (!_motor || IndoorsAt(Feet) is not { } lot) return;
            StandAt(lot.Doorstep);
            Jolt.Flash(Color.black, 0.5f);
        }

        bool _cameDark; // they've been somewhere else, behind a dark screen
        float _inBack; // which way the car was facing

        /// <summary>You turn with the car, and can look anywhere but right behind you.</summary>
        void RideInBack(float dt)
        {
            if (_street.Life.JailCar(_street.Life.RidingIn) is not { } car) return;
            float ahead = car.eulerAngles.y;
            if (!float.IsNaN(_inBack)) _yaw += Mathf.DeltaAngle(_inBack, ahead);
            _inBack = ahead;
            _yaw = Mathf.Repeat(ahead + Mathf.Clamp(Mathf.DeltaAngle(ahead, _yaw), -Twists, Twists), 360);
            _pitch = Mathf.Clamp(_pitch, LooksUp, LooksDown);
            Sounds.Fade(_ride, "wagon_inside", true, dt);
        }

        /// <summary>After the car's moved this frame, or everything out of the window would shake.</summary>
        void LateUpdate()
        {
            if (!InCopCar || _street.Life.JailCar(_street.Life.RidingIn) is not { } car) return;
            _rideAt = car.position;
            _gettingIn = Mathf.Min(1, _gettingIn + Time.deltaTime / PutIn);
            float k = Mathf.SmoothStep(0, 1, _gettingIn);
            Eyes.transform.SetPositionAndRotation(Vector3.Lerp(_wasAt, car.TransformPoint(CopCar.Eyes.ToUnity()) + Jolt.Offset, k), Quaternion.Slerp(_wasTurned, Quaternion.Euler(_pitch, _yaw, 0), k));
        }

        /// <summary>You're there, or the server's lost the car. Either way you're in the cell now, or let go if there isn't one.</summary>
        void GetOut(OnlineHouse.CellText cell)
        {
            (InCopCar, _street.Life.RidingIn) = (false, 0);
            if (_ride) Destroy(_ride.gameObject);
            _ride = null;
            if (cell == null)
            {
                StandAt(new Vector3(Jail.WayOut.X, 0.03f, Jail.WayOut.Y));
                return;
            }
            Sounds.PlayFlat("van_door");
            if (_street.Passersby.Escorts.FindMine(out _, out _, out _))
            {
                SetOff();
                return;
            }
            StandInCell(cell);
            Arrive();
        }

        // Being walked in, and out

        const float StepsOut = 0.8f; // seconds the view takes to get from wherever it was
        const float TurnsAround = 2.5f; // seconds, which is before they set off from a cell
        Vector3 _walkedFrom;
        Quaternion _wasLooking;
        float _setOff, _strideLeft, _headed;
        float _turned, _turnBy, _tiltBy;

        void SetOff()
        {
            (_walkedFrom, _wasLooking) = (Eyes.transform.position, Eyes.transform.rotation);
            StandUp();
            (_crawling, _digging, _picking, _tying, _payHeld) = (false, false, false, false, 0);
            _street.Passersby.Escorts.FindMine(out var at, out float yaw, out bool cuffed);
            StandAt(at);
            // Out of a car, you're facing the way you're going. In a cell, you're looking wherever you were, and turn around while the cop's coming.
            if (cuffed) (_yaw, _pitch) = (yaw, 0);
            (_turned, _turnBy, _tiltBy) = (0, Mathf.DeltaAngle(_yaw, yaw), -_pitch);
            (IsWalked, _setOff, _strideLeft, _headed) = (true, _cameDark ? 1 : 0, 1, yaw);
            _cameDark = false;
        }

        /// <summary>You go where they go. You turn when they do, and can look anywhere.</summary>
        void WalkAlong(float dt)
        {
            if (!_street.Passersby.Escorts.FindMine(out var at, out float yaw, out _)) return;
            float moved = Vector3.Distance(at, Feet);
            _motor.Teleport(at);
            _yaw = Mathf.Repeat(_yaw + Mathf.DeltaAngle(_headed, yaw), 360);
            _headed = yaw;
            // On top of wherever they look meanwhile, so nobody's view is taken away from them.
            float turned = Mathf.SmoothStep(0, 1, _turned);
            _turned = Mathf.Min(1, _turned + dt / TurnsAround);
            turned = Mathf.SmoothStep(0, 1, _turned) - turned;
            (_yaw, _pitch) = (Mathf.Repeat(_yaw + _turnBy * turned, 360), Mathf.Clamp(_pitch + _tiltBy * turned, -89, 89));
            You.See(dt);
            if (_setOff < 1)
            {
                _setOff = Mathf.Min(1, _setOff + dt / StepsOut);
                float k = Mathf.SmoothStep(0, 1, _setOff);
                var eyes = Eyes.transform;
                eyes.SetPositionAndRotation(Vector3.Lerp(_walkedFrom, eyes.position, k), Quaternion.Slerp(_wasLooking, eyes.rotation, k));
            }
            _strideLeft -= moved;
            if (_strideLeft > 0) return;
            _strideLeft = RobberPlayer.Stride(JailWalk.Speed, false);
            Sounds.PlayVaried(RobberPlayer.Underfoot(at), at, 1);
        }

        void GetInWagon()
        {
            (_rideLeft, _yaw, _pitch, _nextRadio) = (RideTakes, float.NaN, 6, Time.time + 1.6f); // you're looking out of the back, wherever that's pointing
            Sounds.PlayFlat("van_back_door");
            _wagon = new GameObject("In the wagon").transform;
            _ride = Sounds.FlatLoop("wagon_inside", _wagon);
            const float back = -1.5f, middle = -0.2f, under = 0.58f; // its floor's a little above that, and you see out over the back of the van
            HouseView.AddModel(HouseView.Model("police_wagon_inside"), _wagon, new Vector3(0, under, middle), Color.white).transform.localRotation *= Quaternion.Euler(0, 180, 0);
            var lamp = new GameObject("Roof light").AddComponent<Light>();
            lamp.transform.SetParent(_wagon, false);
            lamp.transform.localPosition = new Vector3(0, under + 1.6f, middle + 0.1f); // just under the one in the model
            (lamp.type, lamp.range, lamp.intensity, lamp.color, lamp.shadows) = (LightType.Point, 3, 1.4f, new Color(1, 0.86f, 0.62f), LightShadows.None);
            // Its own lights, on the road behind.
            _beacon = new GameObject("Beacon").AddComponent<Light>();
            _beacon.transform.SetParent(_wagon, false);
            _beacon.transform.localPosition = new Vector3(0, 2.6f, back - 0.8f);
            // It only points back: one that shone all around would come straight through the walls.
            _beacon.transform.localRotation = Quaternion.Euler(30, 180, 0);
            (_beacon.type, _beacon.spotAngle, _beacon.innerSpotAngle, _beacon.range, _beacon.intensity, _beacon.shadows) = (LightType.Spot, 130, 60, 16, 90, LightShadows.None);
            RideWagon(default, 0);
        }

        void RideWagon(RobberInput input, float dt)
        {
            const float lane = 1.9f, seatBack = -0.35f, eyes = 1.72f;
            _rideLeft -= dt;
            Prompt = "Skip";
            if (_rideLeft <= 0 || input.Use && RideTakes - _rideLeft > DarkFor)
            {
                Arrive();
                return;
            }
            Sounds.Fade(_ride, "wagon_inside", true, dt);
            float t = 1 - _rideLeft / RideTakes, gone = 1 - (1 - t) * (1 - t * 0.35f); // it slows down at the end
            float along = Mathf.Lerp(Jail.VanAlong + RideFrom, Jail.VanAlong, gone), heads = Road.YawAt(along) + 180, back = heads - 180;
            var bump = new Vector3(0, Mathf.PerlinNoise(Time.time * 5, 3) * 0.03f, 0);
            _wagon.SetPositionAndRotation(Neighborhood.OnStreet(along, 0, lane) + bump, Quaternion.Euler(0, heads, 0));
            _yaw = float.IsNaN(_yaw) ? back : back + Mathf.Clamp(Mathf.DeltaAngle(back, _yaw), -60, 60);
            _pitch = Mathf.Clamp(_pitch, -25, 35);
            Eyes.transform.SetPositionAndRotation(_wagon.TransformPoint(new Vector3(0.25f, eyes, seatBack)), Quaternion.Euler(_pitch, _yaw, Mathf.PerlinNoise(9, Time.time * 1.3f) * 2 - 1));
            _beacon.color = Mathf.Repeat(Time.time * 2.2f, 1) < 0.5f ? new Color(1, 0.12f, 0.1f) : new Color(0.15f, 0.25f, 1);
            if (Time.time < _nextRadio) return;
            _nextRadio = float.MaxValue;
            Sounds.PlayVaried("police_radio", Eyes.transform.position, 0.8f);
        }

        /// <summary>Into the cell. Whoever was walked there has seen the whole way, and can go on looking where they are.</summary>
        void Arrive(bool blinks = true)
        {
            if (_wagon) Destroy(_wagon.gameObject);
            (_wagon, _beacon, _rideLeft) = (null, null, 0);
            if (blinks)
            {
                (_yaw, _pitch) = (Told != null ? Jail.LooksOut(Told.cell) : 180, 0);
                Jolt.Flash(Color.black, 0.5f);
                Sounds.PlayFlat("cell_gate_close");
            }
            int line = Random.Range(0, Told?.first == true ? DeskSays.Length - 1 : DeskSays.Length); // the last one's only for regulars
            Tell(DeskSays[line]);
            Sounds.PlayFlat(DeskLines[line], 1.3f); // once the gate's done ringing
            You.See(0);
        }

        /// <summary>Walking up and down in there, and the way out.</summary>
        void Serve(OnlineHouse.CellText cell, RobberInput input, float dt)
        {
            (_motor.Flies, _motor.Ghost, _motor.IsHeld) = (false, false, false);
            if (_crawling)
            {
                Crawl(cell, input, dt);
                return;
            }
            if (_bunk) input.Move = default;
            _motor.Step(input.Move, _yaw, dt);
            var here = _motor.transform.position;
            // However somebody gets out of there, it isn't out.
            if (here.y < -1 || here.y > 2.5f || !Jail.IsInCell(cell.cell, new System.Numerics.Vector2(here.x, here.z)))
            {
                var at = Jail.InCell(cell.cell, cell.spot);
                _motor.Teleport(new Vector3(at.X, 0.03f, at.Y));
            }
            You.Footsteps(dt);
            You.See(dt);
            bool solitary = cell.cell == Jail.Solitary;
            ListenForThem(cell);
            if (cell.tries < _tries) Tell(solitary ? $"\"Solitary. That's it for you.\" The fine's ${cell.fine:n0} now." : cell.tries > 0 ? $"\"Hands off that.\" The fine's ${cell.fine:n0} now." : $"\"I'm watching you.\" The fine's ${cell.fine:n0} now.");
            if (cell.tries < _tries)
            {
                (_picked, _picking) = (0, false);
                if (_street.Station) _street.Station.Say(_dug > 0 ? "jail_guard_poster" : cell.tries > 0 ? "hall_hands_off" : "hall_watching", here);
                _dug = 0;
            }
            else if (solitary && _dug > 0.05f && cell.dug <= 0)
            {
                // They looked in, and it's all been filled up again.
                Tell("\"What's that dirt?\" They filled it in.");
                if (_street.Station) _street.Station.Say("jail_guard_hey", here);
                (_dug, _digging) = (0, false);
            }
            _tries = cell.tries;
            if (_paying || _paid)
            {
                _picking = _tying = false;
                return;
            }
            _tying = false;
            if (Dig(cell, input, dt))
            {
                _picking = false;
                return;
            }
            if (Rest(cell, input, dt)) return;
            // At the lock, that's what the one key's for, and paying's on the other.
            string pay = $"Hold to pay ${cell.fine:n0} and leave";
            bool atLock = cell.tries > 0 && !solitary && IsBy(_motor.transform.position, Jail.CellGate(cell.cell), Jail.PickReach - 0.1f, 1.1f, Jail.CellLock(cell.cell));
            bool was = _picking;
            _picking = atLock && input.UseHeld && !input.CrackHeld;
            if (_picking && !was) Sounds.PlayFlat("lock_picking");
            (Prompt, OtherPrompt) = atLock ? ("Hold to pick the lock", pay) : (pay, null);
            _payHeld = (atLock ? input.CrackHeld : input.UseHeld) ? _payHeld + dt : 0;
            // The server's the one counting, and this keeps it smooth in between.
            _picked = _picking ? Mathf.Clamp(_picked + dt / Jail.PickTakes, cell.picked, cell.picked + 0.06f) : cell.picked;
            HoldProgress = Mathf.Clamp01(_payHeld > 0 ? _payHeld / PayTakes : atLock ? _picked : 0);
            if (_payHeld >= PayTakes) PayUp();
        }

        /// <summary>Sitting down on the bunk to wait, which looks about as exciting as it is. True if that's what the keys are for.</summary>
        bool Rest(OnlineHouse.CellText cell, RobberInput input, float dt)
        {
            const float reach = 1.4f, off = 0.35f; // the last one's how far the camera stays from the walls
            var seat = Jail.Seat(cell.cell, cell.spot);
            if (!_bunk && !IsBy(_motor.transform.position, seat, reach, 0.5f)) return false;
            _picking = false;
            var here = _motor.transform.position;
            Prompt = _bunk ? "Stand up" : "Sit down";
            bool ties = TieSheets(cell, input, here, out bool tapped);
            if (input.Use && _bunk) StandUp();
            else if (tapped && !ties && !_bunk && !SelfView.IsUp)
            {
                _seat = new Vector3(seat.X, 0.03f, seat.Y);
                var (walls, middle) = (Jail.RoomOf(cell.cell), Jail.Building.Middle);
                var room = Rect.MinMaxRect(middle.X + walls.X0 + off, middle.Y + walls.Z0 + off, middle.X + walls.X1 - off, middle.Y + walls.Z1 - off);
                _bunk = SelfView.Sit(Eyes, () => new EntityState { Position = _seat.ToRules(), Yaw = Jail.SeatYaw }, Outfits.Inmate(Skins.AtHome), room);
                _flashlight.On = false;
            }
            if (_bunk) Prompt = "Stand up";
            OtherPrompt = $"Hold to pay ${cell.fine:n0} and leave";
            _payHeld = input.CrackHeld ? _payHeld + dt : 0;
            if (!ties || _payHeld > 0) HoldProgress = Mathf.Clamp01(_payHeld / PayTakes);
            if (_payHeld >= PayTakes) PayUp();
            return true;
        }

        void StandUp()
        {
            if (_bunk) _bunk.Close();
            _bunk = null;
        }

        /// <summary>The lock's open, and you're on your own from here.</summary>
        void SlipOut(OnlineHouse.CellText cell)
        {
            string by = cell.by;
            StandUp();
            (_crawling, _digging, _tying) = (false, false, false);
            (_lockedUp, _picking, _slipped, _payHeld) = (false, false, true, 0);
            Tell(cell.vent ? cell.cell == Jail.Solitary ? "You're out. Run." : "You're out. The laundry, a uniform, or the wall." : string.IsNullOrEmpty(by) ? "It's open. Go." : $"{by} got it open. Go.");
            if (!string.IsNullOrEmpty(by) && _street.Station) _street.Station.Ring();
        }

        async void PayUp()
        {
            (_paying, _payHeld) = (true, 0);
            try
            {
                await Home.PayStation();
                _paid = true; // and the next thing the server says is that you're out
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (this) Tell(Online.Explain(e));
            }
            finally
            {
                _paying = false;
            }
        }

        void LetGo()
        {
            StandUp();
            (_crawling, _digging) = (false, false);
            if (_wagon) Destroy(_wagon.gameObject);
            (_wagon, _beacon, _rideLeft, _lockedUp) = (null, null, 0, false);
            if (IsWalked)
            {
                IsWalked = false; // to the front door already
                Freed();
                return;
            }
            _motor.Teleport(new Vector3(Jail.WayOut.X, 0.03f, Jail.WayOut.Y));
            (_yaw, _pitch) = (180, 0);
            You.See(0);
            Jolt.Flash(Color.black, 0.5f);
            Sounds.PlayFlat("lock_open");
            Freed();
        }
    }
}
