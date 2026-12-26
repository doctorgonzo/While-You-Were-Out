using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    public struct RobberInput
    {
        public MoveInput Move;
        public Vector2 Turn; // degrees this frame: x is yaw, y is pitch
        public bool Use, UseHeld, CrackHeld, Swing, SwingHeld, Drop, Light;
        public bool Eat, NextSnack; // from the snack pocket (Issue 26)
        public bool Aim, Album, Drone; // holding up the camera, looking at photos, and sending the drone up or home
        public float Climb; // up or down, in the air
        public int Slot; // the tool asked for by number, from 1, or 0
        public int Next; // one tool along, or one back
    }

    public interface IRobberControls
    {
        RobberInput Read();
    }

    public sealed class KeyboardAndMouse : IRobberControls
    {
        public RobberInput Read()
        {
            var input = new RobberInput();
            if (Cursor.lockState != CursorLockMode.Locked) return input;
            var look = Keys.Look;
            input.Move.Direction = Keys.Move;
            input.Move.Sprint = Keys.Held(Act.Run);
            input.Move.Crouch = Keys.Held(Act.Crouch);
            input.Move.Jump = Keys.Down(Act.Jump);
            input.Turn = new Vector2(look.x, -look.y);
            input.Use = Keys.Down(Act.Use);
            input.UseHeld = Keys.Held(Act.Use);
            input.CrackHeld = Keys.Held(Act.Other);
            input.Swing = Keys.Down(Act.Swing);
            input.SwingHeld = Keys.Held(Act.Swing);
            input.Aim = Keys.Held(Act.Camera);
            input.Album = Keys.Held(Act.Photos);
            input.Drone = Keys.Down(Act.Drone);
            input.Climb = (Keys.Held(Act.Jump) ? 1 : 0) - (Keys.Held(Act.Crouch) ? 1 : 0);
            // The number keys go straight to a tool, and those stay as they are.
            var keys = Keyboard.current;
            for (int i = 0; keys != null && i < 10 && i <= Toolbelt.All.Length; i++) // after 0 come Shift and Alt
                if (keys[Key.Digit1 + i].wasPressedThisFrame) input.Slot = i + 1;
            input.Next = Keys.Down(Act.NextTool) ? 1 : Keys.Down(Act.LastTool) ? -1 : 0;
            input.Drop = Keys.Down(Act.Lift);
            input.Light = Keys.Down(Act.Light);
            input.Eat = Keys.Down(Act.Eat);
            input.NextSnack = Keys.Down(Act.NextSnack);
            if (TalkWheel.IsUp) input.Swing = input.SwingHeld = input.Aim = false; // nobody means to smash anything with the wheel up
            if (SelfView.IsEmoting) return new RobberInput { Move = input.Move }; // they can keep walking, but not look around
            return input;
        }
    }

    /// <summary>The first-person burglar. Asks the rules for everything it does, and reports where it is.</summary>
    public sealed class RobberPlayer : Part
    {
        internal const float UseDistance = 2.5f;
        const float SwingTime = 0.4f, ClimbTime = 0.8f, DropDistance = 1.9f;

        public IRobberControls Controls = new KeyboardAndMouse();

        BreakIn _breakIn;
        RobberMotor _motor => You.Motor;
        Headlamp _light => You.Light;
        Hands _hands;

        /// <summary>What comes with the uniform.</summary>
        public const string Clipboard = "clipboard";
        bool _checking; // it's up to be read
        float _sawed, _reach; // how long at this wall, and how far the hand has come up with the tool
        int _sawing = -1;
        AudioSource _saw, _picks, _torchLoop;
        readonly HashSet<int> _steel = new HashSet<int>(); // walls that turned out to be
        int _picking = -1;
        bool _cuttingLine;
        float _lineCut;
        EntityKind _cuts = EntityKind.PhoneLine; // or the alarm's wire
        float _picked;
        (Usable what, string prompt, int safe) _holding; // what E or the crowbar's being held on
        float _swingLeft, _holdTime, _crackTime, _climb = -1;
        Vector3 _climbFrom, _climbTo;
        int _climbing;
        AudioSource _wheel, _indoors;
        string _indoorsIs = "house_inside";
        bool _down, _strung; // and whether they're down by way of up
        float _nextCough;

        public BreakIn Job => _breakIn;
        /// <summary>Where the house they're in stands. They're somewhere in the world, and the break-in only knows spots in the house.</summary>
        public HouseFrame Frame { get; private set; }

        /// <summary>Where they're standing, in the house.</summary>
        public System.Numerics.Vector3 Spot => Frame.InHouse(transform.position);

        public RobberMotor Motor => _motor;

        /// <summary>Knows what there is to do around the house, when it's your own.</summary>
        public Homebody Home;
        bool _otherHeld;

        /// <summary>Your spray paint, or null offline, and the lot you're on a job at. (0.8.10)</summary>
        public SprayCan Paint;
        public Neighborhood.Lot PaintOn;
        bool Painting => Paint != null && Paint.Painting && Tool == Toolbelt.Can;

        bool _drew;

        /// <summary>Nobody walks around a shop with a crowbar in their hand. It's out once they go for it. (docs/plan-seamless.md, step 1)</summary>
        public bool EmptyHanded => _breakIn.Me.Customer && !_drew;

        /// <summary>There's a phone to your ear, so all you can do is walk around, and you're seen from outside. (0.8.11)</summary>
        public bool OnPhone
        {
            get => _onPhone;
            set
            {
                _onPhone = value;
                if (!_breakIn.Proving) _hands.Up = !value;
            }
        }
        bool _onPhone;

        /// <summary>Crickets only sing at night.</summary>
        public bool Dark = true;

        /// <summary>Which tool is in hand.</summary>
        public string Tool { get; private set; } = Toolbelt.Crowbar;

        /// <summary>Everything on the belt, in order. The crowbar is always first.</summary>
        public List<string> Belt
        {
            get
            {
                _onBelt.Clear();
                _onBelt.Add(Toolbelt.Crowbar);
                foreach (var tool in Toolbelt.All)
                    if (tool.Flag != RobberFlags.None && Toolbelt.Count(_breakIn.Tools, tool.Id) > 0) _onBelt.Add(tool.Id);
                return _onBelt;
            }
        }
        readonly List<string> _onBelt = new List<string>(), _inPocket = new List<string>(); // the same ones every time

        /// <summary>What's in the snack pocket, one of each kind, in the list's order. (Issue 26)</summary>
        public List<string> Pocket
        {
            get
            {
                _inPocket.Clear();
                foreach (var snack in Toolbelt.Snacks)
                    if (Toolbelt.Count(_breakIn.Tools, snack.Id) > 0) _inPocket.Add(snack.Id);
                return _inPocket;
            }
        }

        /// <summary>The one the eat key goes to, or null for an empty pocket.</summary>
        public string Snack { get; private set; }

        Light _nightEyes;

        void Snacking(RobberInput input)
        {
            var pocket = Pocket;
            if (pocket.Count == 0)
            {
                Snack = null;
                return;
            }
            if (Snack == null || !pocket.Contains(Snack)) Snack = pocket[0];
            if (input.NextSnack && pocket.Count > 1)
            {
                Snack = pocket[(pocket.IndexOf(Snack) + 1) % pocket.Count];
                Sounds.PlayFlat("tool_switch");
            }
            if (!input.Eat) return;
            if (Food.Effects[Snack].IsThrown)
            {
                if (_breakIn.CanThrowTreat(Snack)) ThrowSteak(Snack);
                else Sounds.PlayFlat("ui_denied");
            }
            else if (_breakIn.TryEat(Snack)) Sounds.PlayFlat("grab");
            else Sounds.PlayFlat("ui_denied");
        }

        /// <summary>After an apple: a soft light all round, that nobody else can see, for getting about in the dark without the headlamp.</summary>
        void SeeInTheDark()
        {
            bool on = _breakIn.Fed(Buff.NightEyes);
            if (!on && !_nightEyes) return;
            if (!_nightEyes)
            {
                _nightEyes = new GameObject("Night eyes").AddComponent<Light>();
                _nightEyes.transform.SetParent(OnHead, false);
                (_nightEyes.type, _nightEyes.range, _nightEyes.color, _nightEyes.shadows) = (LightType.Point, 9, new Color(0.75f, 0.9f, 0.8f), LightShadows.None);
            }
            // It comes up over a second, and fades for the last few.
            float left = _breakIn.FedFor(Buff.NightEyes);
            _nightEyes.intensity = Mathf.MoveTowards(_nightEyes.intensity, on ? 0.9f * Mathf.Clamp01(left / 4) : 0, Time.deltaTime);
            _nightEyes.enabled = _nightEyes.intensity > 0.01f;
        }

        /// <summary>Looking at photos of the place, and which way they're being turned.</summary>
        public bool WantsAlbum { get; private set; }
        public int AlbumTurn { get; private set; }

        /// <summary>Walking off their property ends the job, unless it's not that sort of visit. (Issue 34, step 4)</summary>
        public bool CanWalkOff;

        /// <summary>Why walking off didn't end it.</summary>
        public string Warning { get; private set; }

        /// <summary>What they'd be leaving with, when they're on their way off the property. (0.9)</summary>
        public string Leaving { get; private set; }

        /// <summary>The loot they've had a proper look at, for what they missed. (0.9)</summary>
        public readonly HashSet<int> Seen = new HashSet<int>();

        const float NearTheEdge = 2.5f, SecondThoughts = 1.5f;
        float _edge, _outFor, _leavingUntil, _nextLook;

        /// <summary>They're off the property, and the server's about to say what they got. Nobody stands still for that.</summary>
        void KeepWalking(float dt)
        {
            Prompt = OtherPrompt = ToolPrompt = LiftPrompt = Note = Leaving = Warning = null;
            var input = Controls.Read();
            You.Turn(input.Turn);
            _motor.IsHeld = false;
            _motor.Step(input.Move, Yaw, dt);
            You.Footsteps(dt, _breakIn.HasBothHandsFull);
            You.See(dt);
            _light.Run(dt);
            AnimateHands(dt);
        }

        /// <summary>Says so before they walk off the property, and with nothing on them, gives them a moment to turn round. True once they've gone.</summary>
        bool WalkingOff()
        {
            Warning = Leaving = null;
            if (!CanWalkOff) return false;
            float edge = _breakIn.ToTheEdge(Spot);
            if (edge < NearTheEdge && edge < _edge - 0.001f) _leavingUntil = Time.time + 0.7f;
            _edge = edge;
            if (edge >= 0) _outFor = 0;
            else if (!_breakIn.Chasing && ((_outFor += Time.deltaTime) >= SecondThoughts || _breakIn.Stolen.Any()) && _breakIn.TryWalkOff()) return true;
            if (edge >= 0 && Time.time >= _leavingUntil) return false;
            if (_breakIn.Chasing) Warning = "Lose the police first";
            else Leaving = (_breakIn.KnownValue > 0 ? $"Leaving with ${_breakIn.KnownValue:n0}" : "Leaving with nothing") + (_breakIn.LockedSafes.Any(i => _breakIn.House.Loot[i].IsSafe) ? " and whatever's in the safe" : "");
            return false;
        }

        /// <summary>Takes note of what's in front of them, near enough and lit enough to see what it is, with nothing in the way.</summary>
        void TakeStock()
        {
            if (Home || _breakIn.Living || _breakIn.Proving || _breakIn.Visiting || _breakIn.Me.Customer || Time.time < _nextLook) return;
            _nextLook = Time.time + 0.25f;
            if (!_light.On && !_breakIn.Powered) return;
            Vector3 from = Eyes.transform.position;
            for (int i = 0; i < _breakIn.House.Loot.Count; i++)
            {
                if (Seen.Contains(i) || !_breakIn.IsOutInTheOpen(i)) continue;
                int id = _breakIn.Id(EntityKind.Loot, i);
                var way = Frame.InWorld(_breakIn.States[id].Position) + Vector3.up * (_breakIn.House.Loot[i].Box.Y / 2) - from;
                if (way.magnitude > 8 || Vector3.Angle(Eyes.transform.forward, way) > 30) continue;
                if (Physics.Raycast(from, way, out var hit, way.magnitude - 0.1f, Layers.SightMask, QueryTriggerInteraction.Ignore) && !(hit.collider.GetComponentInParent<Usable>() is { } thing && thing.Entity == id)) continue;
                Seen.Add(i);
            }
        }

        /// <summary>Wants to buy something at the counter of the shop they're in.</summary>
        public bool WantsCounter;

        /// <summary>On a job, whether the phones here can be used, whether they're ringing, and whether you've just picked one up. (0.8.11)</summary>
        public bool HasPhones, PhoneRings, WantsPhone;

        /// <summary>What pressing G would do right now, or null. It's only for moving your own things.</summary>
        public string LiftPrompt { get; private set; }

        /// <summary>Something to know about what you're looking at, with nothing to press.</summary>
        public string Note { get; private set; }

        /// <summary>Walking in, they're left where they are, and going the way they were. Otherwise they start where the house says.</summary>
        public static RobberPlayer Create(You you, BreakIn breakIn, HouseFrame frame, string skin = Skins.Burglar, bool walksIn = false)
        {
            var player = you.Become<RobberPlayer>();
            (player._breakIn, player.Frame) = (breakIn, frame);
            if (walksIn && you.Motor.IsStanding) you.Motor.LetGo();
            else
            {
                you.Stand(frame.InWorld(breakIn.House.Start));
                (you.Yaw, you.Light.On) = (frame.WorldYaw(0), false);
            }
            player.BuildView();
            player._self = player.Bring(MirrorSelf.Of(player, breakIn));
            player.Wear(skin);
            return player;
        }

        /// <summary>All you ever see of it is your sleeves, unless there's a mirror.</summary>
        public void Wear(string skin)
        {
            _hands.Wear(skin);
            _self.Skin = skin;
        }
        MirrorSelf _self;

        /// <summary>An emote, which you watch from outside. (SelfView)</summary>
        public bool Emote(string what)
        {
            var job = _breakIn;
            return !job.Proving && SelfView.Emote(Eyes, () => Frame.World(job.States[job.Me.Id]), _self.Skin, job.Living, what,
                () => this && isActiveAndEnabled && Eyes.enabled && !job.Over && job.Me.Seat < 0 && !job.IsDown && !OnPhone && _climb < 0 && (!job.Grabbed || job.Visiting));
        }

        void BuildView()
        {
            Eyes.farClipPlane = 70;
            Eyes.backgroundColor = new Color(0.02f, 0.03f, 0.06f);
            _wheel = Sounds.Loop("vault_wheel", OnHead, Vector3.forward);
            _saw = Sounds.Loop("saw_cutting", OnHead, Vector3.forward);
            _torchLoop = Sounds.Loop("torch_cutting", OnHead, Vector3.forward);
            _picks = Sounds.Loop("lock_picking", OnHead, Vector3.forward);
            if (_breakIn.House.Business is { } shop) _indoorsIs = shop.Inside(_breakIn.HasClerk || _breakIn.StartHour is float hour && shop.IsOpenAt(hour));
            _indoors = Sounds.FlatLoop(_indoorsIs, OnBody);

            _hands = Hands.ForJob(OnHead, OnBody);
            _hands.Up = !_breakIn.Proving; // the owner goes in with no tools
            AnimateHands(0);
        }

        void Update()
        {
            if (_breakIn == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            bool inside = _breakIn.House.IsInside(Spot);
            Outdoors.Hear(this, !inside, Dark, dt);
            // Once the alarm's going, a burglar can't help it.
            You.Breathe(_breakIn.AlarmAt >= 0 && !_breakIn.Living && !_breakIn.Over && _breakIn.MaskLeft <= 0, _breakIn.MaskLeft > 0 && !_breakIn.Over, dt);
            Sounds.Fade(_indoors, _indoorsIs, inside && !_sat, dt);
            if (RunVan(dt)) return;
            if (_breakIn.Over)
            {
                WantsAlbum = false;
                // A short tail, not a cut. Nothing starts them again: the break-in's over.
                Sounds.Fade(_wheel, "vault_wheel", false, dt, 0.15f);
                Sounds.Fade(_saw, "saw_cutting", false, dt, 0.15f);
                Sounds.Fade(_picks, "lock_picking", false, dt, 0.15f);
                if (_breakIn.WalkedOff && _climb < 0) KeepWalking(dt);
                if (_breakIn.Outcome == Outcome.Busted) GiveUpTools(dt);
                return;
            }
            var input = Controls.Read();
            if (OnPhone) input = PhoneView.Only(input);
            WantsAlbum = input.Album;
            AlbumTurn = input.Album ? input.Next : 0;
            if (input.Album) (input.Next, input.Swing, input.SwingHeld) = (0, false, false); // both hands are on the photos
            You.Turn(input.Turn);
            if (_petting > PetTime - 0.7f) You.TurnTo(PettedHead, Time.deltaTime); // look at it, at least to begin with
            if (WalkingOff()) return;
            TakeStock();
            if (input.Light)
            {
                _light.Toggle();
            }
            if (_breakIn.IsDown)
            {
                input.Move = new MoveInput { Crouch = true };
                if (!_down && _breakIn.IsStrungUp)
                {
                    Sounds.Play("snare_struggle", transform.position + Vector3.up * SnareView.Height);
                    Jolt.Shake(0.12f);
                }
                else if (!_down)
                {
                    bool shoved = _breakIn.OtherIn && Vector3.Distance(transform.position, Frame.InWorld(_breakIn.Other.Position)) < 2.2f;
                    Sounds.Play(shoved ? "shove" : "can_hit", Eyes.transform.position);
                    Sounds.Play("body_fall", transform.position);
                    Jolt.Shake(0.12f);
                    Jolt.Flash(new Color(0.75f, 0.05f, 0.03f, 0.35f));
                }
            }
            if (_strung && !_breakIn.IsStrungUp)
            {
                Sounds.Play("body_fall", transform.position);
                Jolt.Shake(0.12f);
            }
            if (_breakIn.IsDown && !_down) WasHelped = false;
            else if (_down && !_breakIn.IsDown && !_breakIn.Over) Sounds.PlayFlat(WasHelped ? "help_up" : "get_up");
            _down = _breakIn.IsDown;
            _strung = _breakIn.IsStrungUp;
            bool caught = _breakIn.Grabbed && !_breakIn.Visiting;
            if (caught) input.Move = new MoveInput { Crouch = input.Move.Crouch };
            if (_cuttingLine) input.Move = new MoveInput { Crouch = true }; // on your knees
            if (_breakIn.InGas && _breakIn.MaskLeft <= 0 && Time.time > _nextCough)
            {
                _nextCough = Time.time + Mathf.Lerp(0.9f, 2.4f, _breakIn.Breath);
                Sounds.Play("cough", Eyes.transform.position);
            }

            // In uniform, the camera key holds up the clipboard instead. Both hands are on it, so nothing else gets done, and nobody runs with one.
            bool checking = _checking = _breakIn.Undercover && input.Aim && _breakIn.Held < 0 && _climb < 0 && !_down;
            if (checking) input.Move.Sprint = false;
            if (_climb >= 0) Climb(dt);
            else
            {
                _motor.IsBurdened = _breakIn.HasBothHandsFull;
                (_motor.Boost, _motor.LoadedBoost) = (_breakIn.RunBoost, _breakIn.CarryBoost);
                _motor.IsHeld = caught || _down;
                _motor.Step(input.Move, Yaw, dt);
                You.Footsteps(dt, _breakIn.HasBothHandsFull);
            }

            You.See(dt, _down, _strung, _climb >= 0);

            var flags = RobberFlags.None;
            if (_motor.Crouched || _climb >= 0) flags |= RobberFlags.Crouched;
            if (!_motor.Grounded || _climb >= 0) flags |= RobberFlags.Airborne;
            if (_light.On) flags |= RobberFlags.Light;
            _light.Run(dt);
            if (_swingLeft > 0 || _sawing >= 0 || _picking >= 0 || _cuttingLine || Painting) flags |= RobberFlags.Swinging;
            if (!EmptyHanded) flags |= Toolbelt.Find(Tool)?.Flag ?? RobberFlags.None;
            if (checking) flags |= RobberFlags.Checking;
            _breakIn.MoveRobber(Spot, Frame.HouseYaw(Yaw), Pitch, flags, dt);

            if (_climb < 0 && !_breakIn.Over && !_breakIn.IsDown && !caught && !checking && !OnPhone && !SelfView.IsEmoting)
            {
                Act(input, dt);
                if (EmptyHanded) ToolPrompt = null;
            }
            else
            {
                Prompt = OtherPrompt = ToolPrompt = LiftPrompt = Note = null;
                if (Home) Home.Arranging.Clear();
                StopSawing();
                StopPicking();
                _cuttingLine = false;
                _holdTime = _crackTime = _swingLeft = HoldProgress = 0;
                if (_wheel.isPlaying) _wheel.Stop();
                if (caught && _climb < 0 && !_breakIn.Over)
                {
                    HoldProgress = _breakIn.Struggle;
                    if (_breakIn.CanShove) Prompt = "Shove them off";
                    if (_breakIn.CanShove && input.Use) Shove();
                }
            }
            AnimateHands(dt);
        }

        // In the van (docs/plan-seamless.md, step 4)

        /// <summary>The one outside the house, or null where nobody drives away.</summary>
        public VanOnJob Van;
        bool _sat, _drove;
        float _startedUp;

        /// <summary>Sitting in it, with the job still on. True if there's nothing else they can do.</summary>
        bool RunVan(float dt)
        {
            int seat = Van == null || _breakIn.Over && !_breakIn.DroveOff ? -1 : _breakIn.Me.Seat;
            if (seat >= 0 != _sat)
            {
                if (_sat) StandUp();
                else SitDown(seat);
            }
            if (!_sat) return false;
            var input = Controls.Read();
            if (_drove) Van.Drive(input, Dark, dt);
            else if (!_breakIn.Over) _breakIn.TrySit(dt);
            if (_drove && input.Light) Van.Retune();
            bool running = _drove && Time.time > _startedUp;
            if (You.Cab.Hear(running, _drove ? Van.Mine.Speed : 0, running || !_drove ? Van.Radio : -1, dt)) Sounds.PlayFlat("radio_tune");
            if (Van.Drawn is { } van && van)
            {
                You.transform.position = van.position;
                if (_drove) You.Cab.Drive(Van.Mine, input, dt);
                else You.Cab.Ride(van, input, dt);
            }
            Prompt = !_breakIn.Over && Mathf.Abs(_drove ? Van.Mine.Speed : _breakIn.VanOf(_breakIn.Me).Speed) < 0.6f ? "Get out" : null;
            if (Prompt != null && input.Use) _breakIn.TryGetOut();
            return true;
        }

        void SitDown(int seat)
        {
            (_sat, _drove) = (true, seat == 0);
            Prompt = OtherPrompt = ToolPrompt = LiftPrompt = Note = Warning = Leaving = null;
            StopSawing();
            StopPicking();
            _cuttingLine = WantsAlbum = false;
            _holdTime = _crackTime = _swingLeft = HoldProgress = 0;
            Sounds.PlayFlat(seat > 1 ? "van_back_door" : "van_door");
            You.Motor.Sit();
            _light.On = false;
            OnHead.gameObject.SetActive(false); // both hands, and whatever's in them
            You.Cab.GetIn();
            if (!_drove) return;
            Sounds.PlayFlat("van_start", 0.35f);
            _startedUp = Time.time + 1.25f;
            Van.TakeWheel();
        }

        /// <summary>Beside it again, whether they got out or somebody got them out.</summary>
        void StandUp()
        {
            if (_drove) Van.LeaveWheel();
            (_sat, _drove) = (false, false);
            Prompt = null;
            Sounds.PlayFlat("van_door");
            Eyes.fieldOfView = Settings.FieldOfView;
            Jolt.Flash(Color.black, 0.3f); // out of the chase view and into your own eyes, through a blink
            You.Stand(Frame.InWorld(_breakIn.Over ? _breakIn.StepOut : _breakIn.States[_breakIn.Me.Id].Position) + Vector3.up * 0.02f);
            Face(Frame.WorldYaw(0));
            OnHead.gameObject.SetActive(true);
            You.See(0);
        }

        /// <summary>Whoever's out on the sidewalk, or coming over from it, while you're robbing somewhere. (Witnesses)</summary>
        public StreetLife StreetLife { get; set; }
        int _witness;

        void Shove()
        {
            if (!_breakIn.TryShove()) return;
            Sounds.Play("shove", Frame.InWorld(_breakIn.Other.Position) + Vector3.up);
            _shoved = ShoveTime;
        }

        /// <summary>Whether the other one is right in front of you.</summary>
        bool IsFacingOther => _breakIn.OtherIn && _breakIn.OtherSeen &&
            Vector3.Dot(Eyes.transform.forward, (Frame.InWorld(_breakIn.Other.Position) + Vector3.up * ((_breakIn.Other.State & (int)RobberFlags.Crouched) != 0 ? 0.7f : 1.2f) - Eyes.transform.position).normalized) > 0.75f;

        int _helping; // the crewmate the key's being held over
        float _helpedUntil;
        float _nextNail;
        const float NailEvery = 0.5f;
        bool _hammering;

        /// <summary>A crewmate pulled you up, the last time you were on the floor.</summary>
        public static bool WasHelped;

        /// <summary>You've just pulled a crewmate up, and heard it.</summary>
        public bool JustHelped => Time.time < _helpedUntil;

        Usable LookingAt(out RaycastHit hit)
        {
            if (!Physics.Raycast(Eyes.transform.position, Eyes.transform.forward, out hit, UseDistance, Layers.UseMask, QueryTriggerInteraction.Collide))
                return null;
            return hit.collider.GetComponentInParent<Usable>();
        }

        const float Slack = 0.12f; // how far off something can be aimed at, in meters
        static readonly Collider[] Around = new Collider[64];

        /// <summary>
        /// What you're looking at, or if that's nothing, whatever's nearest to where you're looking. Never through a wall, or through
        /// glass that's still in one piece. hit is what's really straight ahead.
        /// </summary>
        Usable Aimed(out RaycastHit hit)
        {
            var exact = LookingAt(out hit);
            if (Home && _breakIn.Held >= 0) return exact; // it's being put down exactly there
            if (!exact) return Nearly();
            if (!IsEmptyFrame(hit.collider, exact)) return exact;
            // Something to take on the other side of a broken window comes before climbing through it, or fixing it.
            Transform eyes = Eyes.transform;
            float gone = hit.distance + 0.12f;
            var beyond = Physics.Raycast(eyes.position + eyes.forward * gone, eyes.forward, out var past, UseDistance - gone, Layers.UseMask, QueryTriggerInteraction.Collide)
                ? past.collider.GetComponentInParent<Usable>() : null;
            if (!beyond) beyond = Nearly();
            return beyond && IsThing(beyond) ? beyond : exact;
        }

        /// <summary>Somewhere to look at that's only a gap: a broken window, or at home, whatever's gone and needs fixing.</summary>
        bool IsEmptyFrame(Collider seen, Usable usable) => seen.isTrigger && usable.Entity > 0 &&
            _breakIn.Entities[usable.Entity].Kind is EntityKind.Window or EntityKind.Door or EntityKind.Wall or EntityKind.Trapdoor or EntityKind.Hanging;

        /// <summary>Something to take or open, within reach.</summary>
        bool IsThing(Usable usable)
        {
            if (usable.Entity == Usable.Tools) return true;
            if (usable.Entity <= 0) return false;
            var info = _breakIn.Entities[usable.Entity];
            return info.Kind is EntityKind.Loot or EntityKind.Appliance && _breakIn.IsInReach(info.Kind, info.Index);
        }

        Usable Nearly()
        {
            Vector3 from = Eyes.transform.position, ahead = Eyes.transform.forward;
            int count = Physics.OverlapCapsuleNonAlloc(from, from + ahead * UseDistance, Slack, Around, 1 << Layers.Touchable, QueryTriggerInteraction.Collide);
            Usable best = null;
            float least = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var usable = Around[i].GetComponentInParent<Usable>();
                if (!usable || IsEmptyFrame(Around[i], usable)) continue;
                if (usable.Entity > 0 && _breakIn.Entities[usable.Entity] is var info && !_breakIn.IsInReach(info.Kind, info.Index)) continue;
                var point = Around[i].bounds.center;
                for (int n = 0; n < 3; n++) point = Around[i].ClosestPoint(from + ahead * Mathf.Clamp(Vector3.Dot(point - from, ahead), 0, UseDistance));
                float far = Vector3.Dot(point - from, ahead), off = Vector3.Distance(point, from + ahead * far);
                if (far <= 0.05f || off > Slack || off / far >= least) continue;
                if (Physics.Linecast(from, point, out var way, Layers.UseMask, QueryTriggerInteraction.Ignore) && way.collider.GetComponentInParent<Usable>() != usable) continue;
                (best, least) = (usable, off / far);
            }
            return best;
        }

        /// <summary>In a crewmate's house, their lamps, TVs, and radios work like your own. What you'd find in a cupboard is their business.</summary>
        void OfferTo(int appliance, bool other, ref System.Action use)
        {
            var kind = _breakIn.KindOf(appliance);
            if (!kind.Stays || kind.Electric && !_breakIn.Powered) return;
            int state = _breakIn.StateOf(EntityKind.Appliance, appliance), channel = Appliance.ChannelOf(state);
            bool on = (state & Appliance.On) != 0;
            if (!on || kind.TurnOff != null)
            {
                Prompt = on ? kind.TurnOff : kind.TurnOn;
                use = () => _breakIn.TryUse(appliance);
            }
            if (!on || kind.ChannelCount < 2) return;
            int next = (channel + 1) % (kind.IsTv ? TvScreen.ChannelCount : kind.ChannelCount);
            OtherPrompt = kind.IsRadio ? "Change to " + Stations.Name(next) : "Change the channel";
            if (other && _breakIn.TryChangeChannel(appliance, next)) Sounds.Play("switch_flip", Frame.InWorld(_breakIn.Appliances[appliance].Position));
        }

        /// <summary>It's no mistake to be made by accident, in a shop.</summary>
        string Verb => _breakIn.Me.Customer ? "Steal" : "Take";

        void Act(RobberInput input, float dt)
        {
            var target = Aimed(out var seen);
            var tv = target ? target.GetComponentInChildren<TvScreen>() : null;
            bool watching = tv && tv.On;
            // Next and last flip the photos while you're watching them, and don't change tools.
            WatchingPhotos = watching && tv.IsOnPhotos && tv.Photo;
            PhotoTurn = WatchingPhotos ? input.Next : 0;
            if (PhotoTurn != 0) input.Next = 0;
            if (Tool == Toolbelt.Can && Paint != null && input.CrackHeld || Painting) _paintTurn = input.Next; // the wheel's going through the pieces
            else
            {
                _paintTurn = 0;
                SwitchTools(input);
            }
            Snacking(input);
            if (EmptyHanded)
            {
                if (input.Swing && _breakIn.CanSwing) Draw();
                input.Swing = input.SwingHeld = false; // getting it out is one press, and using it's another
            }
            else if (!_breakIn.Proving && !_drew) Draw();
            SeeInTheDark();
            WatchingFor = watching && !input.Use && !input.CrackHeld ? WatchingFor + dt : 0;
            bool other = input.CrackHeld && !_otherHeld; // once for each press
            _otherHeld = input.CrackHeld;
            Prompt = OtherPrompt = ToolPrompt = LiftPrompt = Note = null;
            _witness = StreetLife && _breakIn.Held < 0 ? StreetLife.WitnessInFrontOf(Eyes.transform) : 0;
            if (_witness != 0 && input.Use)
            {
                StreetLife.Shove(_witness, Eyes.transform.position);
                (_shoved, input.Use) = (ShoveTime, false);
            }
            float hold = 0;
            int safe = -1, search = -1;
            bool turning = false;
            System.Action use = null;

            if (target && target.Entity == Usable.Van && _breakIn.NearVan && !_breakIn.Proving && !_breakIn.Me.Customer)
            {
                if (_breakIn.Held >= 0)
                {
                    Prompt = $"Load the {_breakIn.House.Loot[_breakIn.Held].Name}";
                    use = () => { if (_breakIn.TryLoadVan()) Sounds.Play("thud", transform.position); };
                }
                else if (_breakIn.Me.DrivesAway)
                {
                    int seat = Van == null ? -1 : _breakIn.SeatFrom(target.transform.InverseTransformPoint(transform.position).z < -0.8f);
                    if (seat >= 0)
                    {
                        Prompt = seat > 1 ? "Get in the back" : seat == 1 ? "Ride up front" : _breakIn.KnownValue > 0 ? $"Get in with ${_breakIn.KnownValue:n0}" : "Get in the van";
                        if (seat == 0 && _breakIn.LockedSafes.Any(i => _breakIn.House.Loot[i].IsSafe)) Prompt += " and whatever's in the safe";
                        hold = _breakIn.GetsInAfter;
                        use = () => _breakIn.TryGetIn(seat);
                    }
                }
                else
                {
                    Prompt = _breakIn.KnownValue > 0 ? $"Drive off with ${_breakIn.KnownValue:n0}" : "Drive off with nothing";
                    if (_breakIn.LockedSafes.Any(i => _breakIn.House.Loot[i].IsSafe)) Prompt += " and whatever's in the safe";
                    hold = _breakIn.VanTakes;
                    use = () => _breakIn.TryDriveOff();
                }
                if (_breakIn.CanEmptyPockets)
                {
                    OtherPrompt = "Empty your pockets";
                    if (other && _breakIn.TryEmptyPockets()) Sounds.Play("thud", transform.position);
                }
            }
            else if (target && target.Entity == Usable.Tools && _breakIn.PileOf(target.Pile) is ToolPile pile && _breakIn.CanReachPile(pile))
            {
                var fits = _breakIn.FitsFrom(pile);
                if (pile.Only != 0) Prompt = "A new player's tools. Only they can take them";
                else if (fits.Count == 0) Prompt = "Your belt's full";
                else
                {
                    Prompt = "Take " + Toolbelt.Describe(fits);
                    use = () => { if (_breakIn.TryTakeTools(pile.Id)) Sounds.Play("take", transform.position); };
                }
            }
            else if (target && target.Entity > 0)
            {
                var info = _breakIn.Entities[target.Entity];
                if (info.Kind == EntityKind.Loot && _breakIn.CanCrack(info.Index))
                {
                    safe = info.Index;
                    OtherPrompt = "Hold to crack it open";
                }
                switch (info.Kind)
                {
                    case EntityKind.Loot or EntityKind.Appliance when !_breakIn.Proving && _breakIn.BoxAt(target.Entity) is Placed box && _breakIn.IsOpened(box) && _breakIn.Contents(box).Any():
                        int inside = _breakIn.Contents(box).First();
                        if (!_breakIn.CanTake(inside)) break;
                        Prompt = $"{Verb} {(_breakIn.House.Loot[inside].Yours ? "back YOUR" : "the")} {_breakIn.House.Loot[inside].Name} from the {Arranging.NameOf(box)}  ${_breakIn.House.Loot[inside].Value:n0}";
                        use = () => { if (_breakIn.TryTake(inside)) Sounds.Play("take", transform.position); };
                        break;
                    case EntityKind.Appliance when _breakIn.Living:
                        break;
                    case EntityKind.Appliance when _breakIn.Proving:
                        int hidden = _breakIn.Contents(_breakIn.Appliances[info.Index]).Where(i => !_breakIn.HasChecked(i)).DefaultIfEmpty(-1).First();
                        if (hidden < 0) break;
                        Prompt = $"Touch the {_breakIn.House.Loot[hidden].Name} in the {_breakIn.KindOf(info.Index).Hides}";
                        use = () => { if (_breakIn.TryCheck(hidden)) Sounds.Play("take", transform.position); };
                        break;
                    case EntityKind.Appliance when _breakIn.CanUse(info.Index):
                        var kind = _breakIn.KindOf(info.Index);
                        bool running = (_breakIn.StateOf(EntityKind.Appliance, info.Index) & Appliance.On) != 0;
                        if (!kind.Runs || kind.Electric && !_breakIn.Powered || running && kind.TurnOff == null) break;
                        Prompt = running ? kind.TurnOff : kind.TurnOn;
                        use = () => _breakIn.TryUse(info.Index);
                        break;
                    case EntityKind.Gear when !_breakIn.Guest && _breakIn.House.Gears[info.Index].ByHand && _breakIn.IsInReach(EntityKind.Gear, info.Index):
                        bool breaker = _breakIn.House.Gears[info.Index].LooksLikeBreaker;
                        // It goes by its own lever, so a decoy says just what the real one would.
                        bool thrown = _breakIn.StateOf(EntityKind.Gear, info.Index) == 1;
                        Prompt = !breaker ? "Flip the switch" : !thrown ? "Cut the power" : "Turn the power back on";
                        use = () => { if (_breakIn.TryFlip(info.Index)) Sounds.Play(!breaker ? "switch_flip" : thrown ? "power_on" : "power_off", target.transform.position); };
                        break;
                    case EntityKind.Door when _breakIn.Doors[info.Index].Kind == EdgeKind.SlamDoor:
                        break;
                    case EntityKind.Door when _breakIn.StateOf(EntityKind.Door, info.Index) == DoorState.Smashed:
                        break; // there's nothing left to open
                    case EntityKind.Door when _breakIn.IsLocked(info.Index):
                        // At a shop that's shut, it's only locked. (0.9)
                        ToolPrompt = _breakIn.Living ? "Locked"
                            : Toolbelt.Count(_breakIn.Tools, Toolbelt.Picks) > 0 ? Tool == Toolbelt.Picks ? "Locked" : "Locked. Switch to your picks"
                            : Toolbelt.Count(_breakIn.Tools, Toolbelt.Sledge) > 0 ? Tool == Toolbelt.Sledge ? "Locked" : "Locked. Switch to your sledgehammer"
                            : "Locked. Needs picks or a sledgehammer";
                        break;
                    case EntityKind.Door:
                        Prompt = _breakIn.StateOf(EntityKind.Door, info.Index) == 1 ? "Close" : "Open";
                        use = () =>
                        {
                            bool wasOpen = _breakIn.StateOf(EntityKind.Door, info.Index) == 1;
                            if (_breakIn.TryUseDoor(info.Index)) Sounds.Play(wasOpen ? "door_close" : "door_open", target.transform.position);
                        };
                        break;
                    case EntityKind.Loot when _breakIn.Living:
                        break;
                    case EntityKind.Loot when _breakIn.Proving:
                        if (_breakIn.HasChecked(info.Index)) break;
                        Prompt = $"Touch the {_breakIn.House.Loot[info.Index].Name}";
                        use = () => { if (_breakIn.TryCheck(info.Index)) Sounds.Play("take", transform.position); };
                        break;
                    case EntityKind.Loot when _breakIn.House.Loot[info.Index].StaysPut:
                        if (_breakIn.IsCracked(info.Index)) Prompt = "Empty";
                        break;
                    case EntityKind.Loot when !_breakIn.MayRob:
                        Note = _breakIn.WhyNotRob;
                        break;
                    case EntityKind.Loot when _breakIn.CanTake(info.Index):
                        var loot = _breakIn.House.Loot[info.Index];
                        Prompt = loot.InVault && _breakIn.House.VaultEmpty ? "Hold to open the vault"
                            : $"{(loot.HoldSeconds > 0 ? "Hold to " + Verb.ToLowerInvariant() : Verb)} {(loot.Yours ? "back YOUR" : "the")} {loot.Name}" + (loot.InVault && loot.Value == 0 ? "" : $"  ${loot.Value:n0}");
                        hold = loot.HoldSeconds;
                        turning = loot.InVault;
                        use = () =>
                        {
                            if (!_breakIn.TryTake(info.Index)) return;
                            if (_breakIn.IsFoundOut(info.Index))
                            {
                                Sounds.Play("cardboard_box_lift", target.transform.position); // light and hollow (Issue 38)
                                return;
                            }
                            if (loot.InVault) Sounds.Play("vault_open", target.transform.position);
                            Sounds.PlayFlat("take", loot.InVault ? HouseView.CashTime - 0.1f : 0);
                        };
                        break;
                    case EntityKind.Loot when _breakIn.IsFoundOut(info.Index):
                        Prompt = "It's cardboard";
                        break;
                    case EntityKind.Loot:
                        Prompt = "Hands full";
                        break;
                    case EntityKind.Window when _breakIn.CanClimb(info.Index) && !_breakIn.Visiting && !_breakIn.Guest:
                        Prompt = "Climb through";
                        use = () => { if (_breakIn.TryClimb(info.Index)) StartClimb(info.Index); };
                        break;
                    case EntityKind.Window when !_breakIn.Living && !_breakIn.Proving && !_breakIn.Visiting && !_breakIn.Guest && _breakIn.CanSwing &&
                        _breakIn.StateOf(EntityKind.Window, info.Index) == 0 && _breakIn.IsInReach(EntityKind.Window, info.Index):
                        bool breaks = Tool == Toolbelt.Crowbar || Tool == Toolbelt.Brick;
                        ToolPrompt = breaks ? Keys.Name(WhileYouWereOut.Play.Act.Swing) + " to smash it" : "Switch to your crowbar to smash it";
                        if (breaks && Time.time < _reachingUntil)
                        {
                            // They said to break in, out on the street. (0.9)
                            _reachingUntil = 0;
                            input.Swing = true;
                        }
                        break;
                }
            }

            int appliance = target ? _breakIn.ApplianceAt(target.Entity) : -1;
            if (appliance >= 0 && !_breakIn.Proving && _breakIn.CanUse(appliance))
            {
                var kind = _breakIn.KindOf(appliance);
                var thing = _breakIn.Appliances[appliance];
                if (kind.Hides != null && !_breakIn.MayRob) { }
                else if (kind.Hides != null && !_breakIn.IsOpened(thing)) (search, OtherPrompt) = (appliance, "Hold to look in the " + kind.Hides);
                else if (kind.Hides != null)
                {
                    OtherPrompt = (_breakIn.Contents(thing).Any() ? "" : "Nothing in there. ") + "Shut the " + kind.Hides;
                    if (other) _breakIn.TryOpen(appliance);
                }
                else if (kind.IsTv && _breakIn.Powered)
                {
                    OtherPrompt = (_breakIn.StateOf(EntityKind.Appliance, appliance) & Appliance.On) != 0 ? kind.TurnOff : kind.TurnOn;
                    if (other) _breakIn.TryUse(appliance);
                }
            }

            if (_breakIn.Guest && appliance >= 0 && _breakIn.CanUse(appliance)) OfferTo(appliance, other, ref use);

            if (HasPhones && !Home && target && target.Entity > 0 && OtherPrompt == null && _breakIn.Entities[target.Entity] is { Kind: EntityKind.Loot } phone &&
                Catalog.IsPhone(_breakIn.House.Loot[phone.Index].Id) && _breakIn.StateOf(EntityKind.Loot, phone.Index) == LootState.Loose)
            {
                OtherPrompt = PhoneRings ? "Answer it" : "Use the phone";
                if (other) WantsPhone = true;
            }

            _hammering = false;
            if (Home && _breakIn.Held >= 0)
            {
                // Doors still open with your hands full. You've got elbows.
                bool door = use != null, safeHere = target && _breakIn.BoxAt(target.Entity) != null;
                if (input.Next != 0) Home.Arranging.Turn(input.Next * 15);
                if (other) Home.Arranging.Turn(45);
                if (door) Home.Arranging.Hide();
                else
                {
                    if (safeHere) (Prompt, use) = Home.Arranging.OfferStow(_breakIn.BoxAt(target.Entity), target.transform);
                    bool stowing = Prompt != null;
                    if (stowing) Home.Arranging.Hide();
                    else (Prompt, use) = Home.Arranging.Aim(Eyes, transform.position.y);
                    if (use != null && input.Drop) input.Use = true;
                    if (!stowing && _breakIn.Held >= 0 && !_breakIn.House.Loot[_breakIn.Held].OnWall) OtherPrompt = "Turn it";
                }
            }
            else if (Home && target)
            {
                System.Action lift;
                (LiftPrompt, lift) = Home.Arranging.OfferLift(target);
                if (input.Drop) lift?.Invoke();
                var offer = Home.Offer(target);
                if (offer.Use != null) (Prompt, hold, use) = (offer.Prompt, offer.Hold, offer.Use);
                else Note = offer.Prompt;
                _hammering = offer.Hold > 0 && input.UseHeld;
                if (_hammering && Time.time >= _nextNail) // the only thing at home that's held is hammering
                {
                    _nextNail = Time.time + NailEvery;
                    Sounds.PlayVaried("hammer_nail", target.transform.position);
                }
                OtherPrompt = offer.OtherPrompt;
                if (other && offer.OtherPrompt != null) offer.Other();
            }
            if (Home && !_breakIn.Visiting && _breakIn.Held < 0 && use == null && Paint?.ToScrub(Eyes) is { } scrawl)
            {
                (Prompt, hold, use) = ("Scrub it off", Graffiti.CleanTakes, () => Paint.Scrub(scrawl));
                if (input.UseHeld && Time.time >= _nextNail)
                {
                    _nextNail = Time.time + NailEvery;
                    Sounds.PlayVaried("grass_rustle", Eyes.transform.position + Eyes.transform.forward, 0.6f);
                }
            }
            if (Home && Home.Said != null) Note = Home.Said; // how fixing something went
            if (Home && Home.Failed) (Prompt, hold, use) = (null, 0, null); // a note only shows without a prompt

            if (_breakIn.CanGrab && IsFacingOther) (Prompt, hold, use) = ("Grab them", 0, () =>
            {
                _breakIn.TryGrab();
            });
            else if (!_breakIn.Visiting && _breakIn.CanShove && IsFacingOther) (Prompt, hold, use) = ("Shove them", 0, Shove);

            // A cop close enough to put on the floor. It buys a couple of seconds, and costs a lot more. (docs/plan-cops.md)
            int cop = _breakIn.CopInReach;
            if (cop >= 0 && Vector3.Dot(Eyes.transform.forward, (Frame.InWorld(_breakIn.Cops[cop].Position) + Vector3.up * 1.2f - Eyes.transform.position).normalized) > (_breakIn.CopHasHold ? 0.2f : 0.75f))
                (Prompt, hold, use) = (_breakIn.CopHasHold ? "Shove them off" : "Shove them", 0, () =>
                {
                    if (!_breakIn.TryShoveCop()) return;
                    Sounds.Play("shove", Frame.InWorld(_breakIn.Cops[cop].Position) + Vector3.up);
                    _shoved = ShoveTime;
                });

            // A crewmate on the floor, when you're looking their way. (Crews)
            int mate = _breakIn.MateDown();
            if (mate != 0 && (Time.time < _helpedUntil || Vector3.Angle(Eyes.transform.forward, Frame.InWorld(_breakIn.States[_breakIn.Id(EntityKind.Robber, mate)].Position) + Vector3.up * 0.4f - Eyes.transform.position) > 45)) mate = 0;
            if (mate != 0)
            {
                (Prompt, hold, use) = ("Hold to help them up", BreakIn.HelpTakes + 0.2f, () =>
                {
                    _breakIn.SayHelping(mate, true);
                    Sounds.PlayFlat("help_up");
                    _helpedUntil = Time.time + 1.5f; // until word gets back that they're up
                });
                if (!input.UseHeld) _helping = 0;
                else if (_helping != mate)
                {
                    (_helping, _holdTime) = (mate, 0);
                    _breakIn.SayHelping(mate, false);
                }
            }
            else _helping = 0;

            if (IsFacingDog(3.2f))
            {
                string name = _breakIn.House.Dog.Name;
                if (_breakIn.CanPet && _breakIn.Held < 0)
                {
                    if (use == null && IsFacingDog(2.4f)) (Prompt, hold, use) = ("Pet " + name, 0, () =>
                    {
                        if (!_breakIn.TryPet()) return;
                        (_petting, _cat) = (PetTime, null);
                        Sounds.Play("dog_pet", Frame.InWorld(_breakIn.Dog.Position));
                        if (_breakIn.DogThinks == BreakIn.DogMind.Pet) Sounds.Play("dog_happy", Frame.InWorld(_breakIn.Dog.Position)); // let it sleep
                    });
                }
                else if (!_breakIn.Living) ToolPrompt = name; // it's on the collar
            }
            else if (use == null && Prompt == null && _breakIn.Held < 0 && !_breakIn.Over && !_breakIn.IsDown && HousePet.CatBefore(Eyes.transform, CatReach) is { } cat)
                (Prompt, hold, use) = ("Pet " + cat.Called, 0, () =>
                {
                    (_petting, _cat) = (PetTime, cat);
                    cat.Pet(PetTime);
                    Sounds.Play("dog_pet", cat.Head);
                });

            var floor = FloorLookedAt(seen);
            if (use == null && floor is Tile gap && _breakIn.TryGetHole(gap, out var hole, out int which) && _breakIn.CanLift(hole, which))
            {
                Prompt = "Pick up the plank";
                use = () => { if (_breakIn.TryLift(hole, which)) Sounds.Play("plank_up", transform.position); };
            }

            // Whoever's behind the counter of a shop that's open will sell you what it sells. (Issues 27 and 28)
            if ((_breakIn.Shopping && !_breakIn.Guest || _breakIn.Me.Customer && _breakIn.House.Business != null) && use == null && Prompt == null && _breakIn.ClerkServes && Toolbelt.SoldAt(_breakIn.House.Business).Any())
            {
                var across = _breakIn.Other.Position - _breakIn.States[_breakIn.Me.Id].Position;
                if (new Vector2(across.X, across.Z).magnitude < 3)
                {
                    Prompt = "Buy";
                    use = () => WantsCounter = true;
                }
            }

            bool cracking = safe >= 0 && input.CrackHeld && !input.UseHeld;
            turning = turning && input.UseHeld || cracking;
            if (turning && !_wheel.isPlaying) _wheel.Play();
            else if (!turning && _wheel.isPlaying) _wheel.Stop();

            if (Time.time < _reachingUntil && target && use != null)
            {
                // They pressed it out on the street. A door that turns out to be open is left alone.
                _reachingUntil = 0;
                input.Use |= hold <= 0 && !(target.Entity > 0 && _breakIn.Entities[target.Entity] is { Kind: EntityKind.Door } way && _breakIn.IsOpen(way.Index));
            }

            // Going from one thing to the next with it still held down starts over.
            if (_witness != 0) (Prompt, hold, use) = ("Shove them", 0, null); // which has the key already, above
            if (_holding != (target, Prompt, safe))
            {
                _holding = (target, Prompt, safe);
                _crackTime = 0;
                if (mate == 0) _holdTime = 0;
            }

            if (hold > 0 && input.UseHeld && use != null)
            {
                _holdTime += dt;
                HoldProgress = Mathf.Clamp01(_holdTime / hold);
                if (_holdTime >= hold)
                {
                    _holdTime = 0;
                    use();
                }
            }
            else
            {
                _holdTime = 0;
                HoldProgress = 0;
                if (hold <= 0 && input.Use && use != null)
                {
                    _touched = TouchTime;
                    use();
                }
            }

            bool searching = search >= 0 && input.CrackHeld && !input.UseHeld;
            if (!searching || search != _searching) (_searching, _searched) = (searching ? search : -1, 0);
            if (searching)
            {
                _searched += dt;
                HoldProgress = Mathf.Clamp01(_searched / BreakIn.SearchTime);
                if (_searched >= BreakIn.SearchTime) _breakIn.TryOpen(search);
            }

            if (cracking && EmptyHanded) Draw();
            if (cracking) Hold(Toolbelt.Crowbar);
            _crackTime = cracking ? _crackTime + dt : 0;
            if (cracking)
            {
                HoldProgress = Mathf.Clamp01(_crackTime / BreakIn.CrackTime);
                if (_crackTime >= BreakIn.CrackTime && _breakIn.TryCrack(safe)) Sounds.Play("vault_open", target.transform.position);
            }

            if (input.Drop && _breakIn.Held >= 0 && !Home) Drop();

            if (Tool == Toolbelt.Can && Paint != null && PaintOn != null && !_breakIn.Living && _breakIn.CanSwing) Spray(input, dt);
            if (Tool == Toolbelt.Saw || Tool == Toolbelt.Torch) Saw(input, seen, dt);
            else StopSawing();
            if (Tool == Toolbelt.Picks) PickLock(input, target, dt);
            else StopPicking();
            if (Tool == Toolbelt.Cutters) CutLine(input, target, dt);
            else _cuttingLine = false;
            if (Tool == Toolbelt.Sledge) Smash(input, target, dt);
            else StopSmashing();
            if (Tool == Toolbelt.Cutters || Tool == Toolbelt.Plank || Tool == Toolbelt.Doorstop || Tool == Toolbelt.Mask) UseOnce(input, floor);

            if ((Tool == Toolbelt.Crowbar || Tool == Toolbelt.Brick || Tool == Toolbelt.Steak) && input.Swing && _swingLeft <= 0 && _breakIn.CanSwing)
            {
                _swingLeft = SwingTime;
                Sounds.Play(Tool != Toolbelt.Crowbar ? "brick_throw" : "swing", transform.position);
            }
            else if (_swingLeft > 0)
            {
                bool before = _swingLeft > SwingTime * 0.6f;
                _swingLeft -= dt;
                if (before && _swingLeft <= SwingTime * 0.6f)
                {
                    if (Tool == Toolbelt.Brick) Throw();
                    else if (Tool == Toolbelt.Steak) ThrowSteak();
                    else Hit();
                }
            }
        }

        int _paintTurn;

        void Spray(RobberInput input, float dt)
        {
            if (OtherPrompt != null || input.UseHeld) input.CrackHeld = false; // that key's already for something else here
            input.SwingHeld &= !input.UseHeld;
            input.Next = _paintTurn;
            Paint.Run(input, Eyes, PaintOn, dt);
            OtherPrompt ??= Paint.OtherPrompt;
            ToolPrompt = Paint.Prompt ?? ToolPrompt;
            if (Paint.Progress > 0) HoldProgress = Paint.Progress;
            _hands.Color(Paint.Color);
        }

        int _searching = -1;

        /// <summary>One photo along on the photos channel, or one back, this frame.</summary>
        public int PhotoTurn { get; private set; }

        /// <summary>Looking at a TV with your photos up on it.</summary>
        public bool WatchingPhotos { get; private set; }

        /// <summary>Seconds you've been looking at a TV without touching it.</summary>
        public float WatchingFor { get; private set; }

        float _searched;

        void SwitchTools(RobberInput input)
        {
            if (_swingLeft > 0) return;
            if (EmptyHanded)
            {
                if (!_breakIn.CanSwing || input.Slot <= 0 && input.Next == 0) return;
                Draw();
                if (input.Next != 0) return;
            }
            var belt = Belt;
            int now = belt.IndexOf(Tool);
            if (now < 0) Hold(Toolbelt.Crowbar); // that was the last one
            else if (input.Slot > 0 && input.Slot <= belt.Count) Hold(belt[input.Slot - 1]);
            else if (input.Next != 0) Hold(belt[(now + input.Next + belt.Count) % belt.Count]);
        }

        void Draw()
        {
            _drew = true;
            _hands.Up = !_onPhone;
            Sounds.Play("tool_switch", transform.position);
        }

        void Hold(string tool)
        {
            if (Tool == tool) return;
            Tool = tool;
            _reach = 1;
            Sounds.Play("tool_switch", transform.position);
        }

        /// <summary>Keep at it for long enough and there's a hole.</summary>
        void Saw(RobberInput input, RaycastHit seen, float dt)
        {
            int wall = seen.collider && _breakIn.CanSwing ? _breakIn.WallAt(Frame.InHouse(seen.point)) : -1;
            if (wall < 0 || !_breakIn.IsInReach(EntityKind.Wall, wall) || _breakIn.StateOf(EntityKind.Wall, wall) == 1)
            {
                StopSawing();
                return;
            }
            bool torch = Tool == Toolbelt.Torch, steel = _breakIn.Walls[wall].Kind == EdgeKind.SteelWall;
            string no = _breakIn.WhyNotSaw(wall) ?? (torch && !steel ? "The torch is for steel" : !torch && _steel.Contains(wall) ? "There's steel in it" : null);
            ToolPrompt = no ?? (torch ? "Hold to cut through" : "Hold to saw through");
            if (no != null || !input.SwingHeld || input.UseHeld || input.CrackHeld)
            {
                StopSawing();
                return;
            }
            if (_sawing != wall) (_sawing, _sawed) = (wall, 0);
            var loop = torch ? _torchLoop : _saw;
            (torch ? _saw : _torchLoop).Stop();
            if (!loop.isPlaying) loop.Play();
            _sawed += dt;
            HoldProgress = Mathf.Clamp01(_sawed / _breakIn.CutTakes(wall));
            if (_sawed > 1 && steel && !torch)
            {
                _steel.Add(wall);
                Sounds.Play("clank", seen.point);
                StopSawing();
                return;
            }
            if (_sawed < _breakIn.CutTakes(wall)) return;
            if (_breakIn.TrySaw(wall)) Sounds.Play(torch ? "torch_through" : "saw_through", seen.point);
            StopSawing();
        }

        void StopSawing()
        {
            (_sawing, _sawed) = (-1, 0);
            if (_saw.isPlaying) _saw.Stop();
            if (_torchLoop && _torchLoop.isPlaying) _torchLoop.Stop();
        }

        /// <summary>It's quiet, but it's slow.</summary>
        void PickLock(RobberInput input, Usable target, float dt)
        {
            int door = target && target.Entity > 0 && _breakIn.Entities[target.Entity].Kind == EntityKind.Door ? _breakIn.Entities[target.Entity].Index : -1;
            bool can = door >= 0 && _breakIn.CanPick(door);
            if (can) ToolPrompt = "Hold to pick the lock";
            if (!can || !input.SwingHeld || input.UseHeld)
            {
                StopPicking();
                return;
            }
            if (_picking != door) (_picking, _picked) = (door, 0);
            if (!_picks.isPlaying) _picks.Play();
            _picked += dt;
            HoldProgress = Mathf.Clamp01(_picked / _breakIn.PickTakes);
            if (_picked < _breakIn.PickTakes) return;
            if (_breakIn.TryPick(door)) Sounds.Play("lock_open", target.transform.position);
            StopPicking();
        }

        /// <summary>The phone box outside, or the alarm's. You get down to it, and stay down until it's done or you let go. (0.8.11)</summary>
        void CutLine(RobberInput input, Usable target, float dt)
        {
            bool At(EntityKind box) => target && _breakIn.Has(box, 0) && target.Entity == _breakIn.Id(box, 0);
            if (!_cuttingLine) _cuts = At(EntityKind.AlarmWire) ? EntityKind.AlarmWire : EntityKind.PhoneLine;
            bool can = _breakIn.CanCut(_cuts, 0) && (_cuttingLine || At(_cuts));
            if (can) ToolPrompt = _cuts == EntityKind.PhoneLine ? "Hold to cut the phone line" : "Hold to cut the alarm wire";
            if (!can || !input.SwingHeld || input.UseHeld)
            {
                _cuttingLine = false;
                return;
            }
            if (!_cuttingLine) (_cuttingLine, _lineCut) = (true, 0);
            _lineCut += dt;
            float takes = BreakIn.CuttingTakes(_cuts);
            HoldProgress = Mathf.Clamp01(_lineCut / takes);
            if (_lineCut < takes) return;
            if (_breakIn.TryCut(_cuts, 0)) Sounds.Play("wire_cut", transform.position);
            _cuttingLine = false;
        }

        /// <summary>A few good swings and the door's off its hinges.</summary>
        void Smash(RobberInput input, Usable target, float dt)
        {
            int door = target && target.Entity > 0 && _breakIn.Entities[target.Entity].Kind == EntityKind.Door ? _breakIn.Entities[target.Entity].Index : -1;
            bool can = door >= 0 && _breakIn.CanSmash(door);
            if (can) ToolPrompt = "Hold to smash it in";
            if (!can || !input.SwingHeld || input.UseHeld)
            {
                StopSmashing();
                return;
            }
            if (_smashing != door) (_smashing, _smashed) = (door, 0);
            float before = _smashed;
            _smashed += dt;
            if ((int)(before / SmashBlow) != (int)(_smashed / SmashBlow)) Sounds.Play("sledge_hit", target.transform.position); // every blow
            HoldProgress = Mathf.Clamp01(_smashed / _breakIn.SmashTakes);
            if (_smashed < _breakIn.SmashTakes) return;
            if (_breakIn.TrySmash(door)) Sounds.Play(HouseSounds.Smash(_breakIn, door), target.transform.position);
            StopSmashing();
        }

        const float SmashBlow = 0.6f;
        int _smashing = -1;
        float _smashed;

        void StopSmashing() => (_smashing, _smashed) = (-1, 0);

        void StopPicking()
        {
            (_picking, _picked) = (-1, 0);
            if (_picks.isPlaying) _picks.Stop();
        }

        /// <summary>The tile under the crosshair, or null if it's too far off or something's in the way.</summary>
        Tile? FloorLookedAt(RaycastHit seen)
        {
            var eye = Eyes.transform.position;
            var ahead = Eyes.transform.forward;
            float height = HouseLayout.StoryOf(transform.position.y) * HouseLayout.StoryHeight;
            if (ahead.y > -0.05f) return null;
            float far = (height - eye.y) / ahead.y;
            if (far > BreakIn.Reach + 0.4f || seen.collider && seen.distance < far - 0.3f) return null;
            return Tile.At(Frame.InHouse(eye + ahead * far + Vector3.up * 0.01f));
        }

        /// <summary>Tools that do their one thing on a click.</summary>
        void UseOnce(RobberInput input, Tile? floor)
        {
            if (!_breakIn.CanSwing) return;
            var house = _breakIn.House;
            if (Tool == Toolbelt.Mask)
            {
                if (!_breakIn.CanWear) return;
                ToolPrompt = Keys.Name(WhileYouWereOut.Play.Act.Swing) + " to put it on";
                if (input.Swing && _breakIn.TryWear()) Sounds.Play("mask_on", transform.position);
            }
            else if (Tool == Toolbelt.Doorstop)
            {
                var ahead = Eyes.transform.forward;
                int door = Enumerable.Range(0, _breakIn.Doors.Count).Where(_breakIn.CanWedge)
                    .OrderByDescending(i => Vector3.Dot(ahead, (Frame.InWorld(_breakIn.Doors[i].Center) + Vector3.up - Eyes.transform.position).normalized)).DefaultIfEmpty(-1).First();
                if (door < 0 || Vector3.Dot(ahead, (Frame.InWorld(_breakIn.Doors[door].Center) + Vector3.up - Eyes.transform.position).normalized) < 0.7f) return;
                ToolPrompt = Keys.Name(WhileYouWereOut.Play.Act.Swing) + " to wedge it open";
                if (input.Swing && _breakIn.TryWedge(door)) Sounds.Play("doorstop_in", transform.position);
            }
            else if (!(floor is Tile tile)) return;
            else if (Tool == Toolbelt.Plank)
            {
                if (!_breakIn.TryGetHole(tile, out var kind, out int hole) || !_breakIn.CanPlank(kind, hole)) return;
                ToolPrompt = Keys.Name(WhileYouWereOut.Play.Act.Swing) + " to lay the plank";
                if (input.Swing && _breakIn.TryPlank(kind, hole)) Sounds.Play("plank_down", transform.position);
            }
            else
            {
                var (kind, index, name) = house.Tripwires.FindIndex(t => t.Tile.Equals(tile)) is int wire && wire >= 0 ? (EntityKind.Tripwire, wire, "tripwire")
                    : house.Plates.IndexOf(tile) is int plate && plate >= 0 ? (EntityKind.Plate, plate, "plate")
                    : house.ElectricFloors.IndexOf(tile) is int electric && electric >= 0 ? (EntityKind.ElectricFloor, electric, "floor")
                    : house.Snares.IndexOf(tile) is int snare && snare >= 0 ? (EntityKind.Snare, snare, "snare")
                    : (EntityKind.Trapdoor, house.Trapdoors.IndexOf(tile), "trapdoor");
                if (index < 0 || !_breakIn.CanCut(kind, index)) return;
                ToolPrompt = $"{Keys.Name(WhileYouWereOut.Play.Act.Swing)} to cut the {name}" + (name == "tripwire" || name == "snare" ? "" : "'s wires");
                if (input.Swing && _breakIn.TryCut(kind, index)) Sounds.Play(kind == EntityKind.Snare ? "snare_pry_open" : "wire_cut", transform.position);
            }
        }

        /// <summary>The brick goes where you're looking, and breaks what it hits.</summary>
        void Throw()
        {
            var from = Eyes.transform.position;
            var ahead = Eyes.transform.forward;
            bool hits = Physics.Raycast(from, ahead, out var hit, BreakIn.ThrowReach - 1, Layers.UseMask, QueryTriggerInteraction.Ignore);
            var (kind, index) = (EntityKind.Robber, 0);
            if (hits)
            {
                var target = hit.collider.GetComponentInParent<Usable>();
                var info = target && target.Entity > 0 ? _breakIn.Entities[target.Entity] : default;
                if (info.Kind == EntityKind.Window && _breakIn.StateOf(info.Kind, info.Index) == 0 || info.Kind == EntityKind.Camera && _breakIn.House.Cameras[info.Index].Smashable || info.Kind == EntityKind.Gear && _breakIn.House.Gears[info.Index].Kind == GearKind.Sensor) (kind, index) = (info.Kind, info.Index);
                else if (hit.normal.y > 0.5f && _breakIn.House.Plates.IndexOf(Tile.At(Frame.InHouse(hit.point))) is int plate && plate >= 0 && Mathf.Abs(hit.point.y - _breakIn.House.Plates[plate].Center.Y) < 0.2f) (kind, index) = (EntityKind.Plate, plate);
            }
            if (!_breakIn.TryThrow(kind, index) && !_breakIn.TryThrow(EntityKind.Robber, 0)) return;
            var end = hits ? hit.point + hit.normal * 0.06f : from + ahead * (BreakIn.ThrowReach - 1);
            ThrownBrick.Throw(_hands.Tool(Toolbelt.Brick).position, end);
            Sounds.Play(kind == EntityKind.Window ? "smash_glass" : kind == EntityKind.Camera || kind == EntityKind.Gear ? "smash_camera" : "brick_hit", end);
            _reach = 1;
        }

        /// <summary>It lands where you're looking, or on the floor under that.</summary>
        void ThrowSteak(string treat = Toolbelt.Steak)
        {
            const float most = 8;
            var from = Eyes.transform.position;
            var end = Physics.Raycast(from, Eyes.transform.forward, out var hit, most, Layers.UseMask, QueryTriggerInteraction.Ignore) ? hit.point + hit.normal * 0.25f - Eyes.transform.forward * 0.1f : from + Eyes.transform.forward * most;
            if (!Physics.Raycast(end + Vector3.up * 0.1f, Vector3.down, out var ground, 6, 1 << Layers.Solid | 1 << Layers.Touchable, QueryTriggerInteraction.Ignore) || !_breakIn.TryThrowSteak(Frame.InHouse(ground.point), treat))
            {
                Sounds.PlayFlat("ui_denied");
                return;
            }
            ThrownBrick.Throw(treat == Toolbelt.Steak ? _hands.Tool(Toolbelt.Steak).position : Eyes.transform.position + Eyes.transform.forward * 0.4f - Vector3.up * 0.3f, ground.point, treat);
            Sounds.Play("steak_land", ground.point);
            _reach = 1;
        }

        /// <summary>The dog, if it's near and you're looking at it.</summary>
        bool IsFacingDog(float reach)
        {
            if (!_breakIn.HasDog || !_breakIn.IsDogHere) return false;
            var way = Frame.InWorld(_breakIn.Dog.Position) + Vector3.up * 0.4f - Eyes.transform.position;
            return way.magnitude < reach && Vector3.Dot(Eyes.transform.forward, way.normalized) > 0.8f && !Physics.Raycast(Eyes.transform.position, way, way.magnitude - 0.2f, 1 << Layers.Solid, QueryTriggerInteraction.Ignore);
        }

        void Hit()
        {
            var target = LookingAt(out var hit);
            if (target && target.Entity > 0)
            {
                var info = _breakIn.Entities[target.Entity];
                if (info.Kind == EntityKind.Window && _breakIn.TrySmashWindow(info.Index) ||
                    info.Kind == EntityKind.Camera && _breakIn.TrySmashCamera(info.Index))
                {
                    Sounds.Play(info.Kind == EntityKind.Window ? "smash_glass" : "smash_camera", hit.point);
                    Jolt.Shake(0.04f);
                    return;
                }
            }
            if (!hit.collider) return;
            Sounds.PlayVaried("clank", hit.point);
            Jolt.Shake(0.025f); // it hit something, and your arms know it
        }

        /// <summary>Drops what's in hand where the robber is looking, or as near as it will go.</summary>
        void Drop()
        {
            var forward = Quaternion.Euler(0, Yaw, 0) * Vector3.forward;
            float distance = DropDistance;
            if (Physics.Raycast(Eyes.transform.position, Eyes.transform.forward, out var seen, 6, Layers.SightMask))
                distance = Mathf.Min(distance, Vector3.ProjectOnPlane(seen.point - transform.position, Vector3.up).magnitude);
            var chest = transform.position + Vector3.up;
            if (Physics.SphereCast(chest, 0.2f, forward, out var wall, distance, Layers.SightMask))
                distance = Mathf.Min(distance, wall.distance);
            distance = Mathf.Max(distance, 0.1f);
            var landing = transform.position + forward * distance;
            if (Physics.Raycast(landing + Vector3.up * 1.2f, Vector3.down, out var ground, 6, Layers.SightMask)) landing = ground.point;
            var (at, turned) = _breakIn.RoomToPutDown(Frame.InHouse(landing), Frame.HouseYaw(Yaw), p =>
                Physics.Raycast(Frame.InWorld(new System.Numerics.Vector3(p.X, transform.position.y + 1.2f, p.Z)), Vector3.down, out var under, 6, Layers.SightMask) ? Frame.InHouse(under.point) : p);
            if (_breakIn.TryDrop(at, turned)) Sounds.Play("thud", Frame.InWorld(at));
        }

        /// <summary>Both of these are in the world, the same as out on the street.</summary>
        public void Face(float yaw, float pitch = 0) => (Yaw, Pitch) = (Mathf.Repeat(yaw, 360), pitch);

        /// <summary>Carries on from the street with the same step: where they stood, what they were looking at, and a hand out to whatever they'd gone to use.</summary>
        public void CarryOn(Vector3 at, float yaw, float pitch, bool light, bool reaching, (System.Numerics.Vector3 asked, Footsteps steps)? walked = null)
        {
            if (!You.IsAt(at)) PutBack(at); // they're there already, and maybe still walking
            Face(yaw, pitch);
            _breakIn.States[_breakIn.Me.Id].Position = walked?.asked ?? Frame.InHouse(at);
            _breakIn.States[_breakIn.Me.Id].Yaw = Frame.HouseYaw(Yaw);
            _light.On = light; // it was on already
            walked?.steps.Retrace(_breakIn, Frame.InHouse(at), Frame.HouseYaw(Yaw), Pitch, (light ? RobberFlags.Light : 0) | (_motor.Crouched ? RobberFlags.Crouched : 0));
            _reachingUntil = reaching ? Time.time + 1 : 0;
        }

        float _reachingUntil;

        /// <summary>Stands them somewhere else, whatever they were doing.</summary>
        public void PutBack(Vector3 at)
        {
            if (_sat) return; // it's the van that goes anywhere
            _climb = -1;
            _holdTime = _crackTime = 0;
            _motor.Teleport(at + Vector3.up * 0.02f);
        }

        void StartClimb(int window)
        {
            _climbFrom = transform.position;
            _climbing = window;
            _climbTo = Frame.InWorld(_breakIn.PastWindow(window, at => Prototype.HasRoom(Frame.InWorld(at))));
            _climb = 0;
            Sounds.Play("window_climb", transform.position);
        }

        void Climb(float dt)
        {
            _climb += dt / ClimbTime;
            float t = Mathf.SmoothStep(0, 1, Mathf.Clamp01(_climb)); // slow to start, slow to finish, like a body
            var at = Frame.InWorld(_breakIn.ClimbingThrough(_climbing, Frame.InHouse(_climbFrom), Frame.InHouse(_climbTo), t));
            if (t > 0.5f) at.y = Mathf.Max(at.y, transform.position.y - 7 * dt); // off the far side of a bed, it's a drop and not a blink
            _motor.Teleport(at);
            if (_climb < 1) return;
            _climb = -1;
            Sounds.Play("land", transform.position);
            You.Dip(0.05f);
        }

        /// <summary>How far between footsteps: longer running, shorter creeping.</summary>
        internal static float Stride(float speed, bool crouched) => crouched ? 0.9f : speed > 3.3f ? 1.7f : 1.2f;

        /// <summary>Somebody's lawn, or pushing through what nobody mows. (0.8.9)</summary>
        static string GrassStep(Collider lawn, Vector3 at)
        {
            var street = lawn.GetComponentInParent<Neighborhood>();
            string step = street && street.Meadow && street.CoverAt(street.transform.InverseTransformPoint(at)) >= Cover.Long ? "grass_step_long" : "grass_step_short";
            if (Winter.IsHere && step == "grass_step_short") return "step_snow";
            return Sounds.IsRecorded(step) ? step : "step_grass";
        }

        internal static string Underfoot(Vector3 at)
        {
            if (!Physics.Raycast(at + Vector3.up * 0.4f, Vector3.down, out var ground, 0.8f, 1 << Layers.Solid)) return "step_wood";
            string name = ground.collider.name;
            return name == "Ramp" ? "step_stairs" : name == CityHallHouse.Marble ? "step_marble" : name.StartsWith("Lawn") ? GrassStep(ground.collider, at) : name == "Path" || name == "Street" || name == "Sidewalk" ? Rain.IsWetUnderfoot ? "step_wet" : "step_path" : "step_wood";
        }

        const float PetTime = 2.4f;
        const float CatReach = 2.2f;
        float _petting; // seconds left
        HousePet _cat; // that's getting it, if it isn't the dog
        Vector3 PettedHead => _cat ? _cat.Head : DogsHead;
        float _touched, _shoved, _stepping; // the first two are seconds left
        const float TouchTime = 0.35f, ShoveTime = 0.4f;

        /// <summary>Where the hands go for whatever they're doing. They get there quickly, but they don't jump.</summary>
        void PoseHands(float dt)
        {
            Vector3 right = Hands.RightRests, left = Hands.LeftRests, rightTurn = new Vector3(-10, 0, 0), leftTurn = new Vector3(-10, 0, 0);
            float quick = 14;
            _touched = Mathf.Max(0, _touched - dt);
            _shoved = Mathf.Max(0, _shoved - dt);
            bool there = _cat ? !_breakIn.Over && !_breakIn.IsDown && (_cat.Head - Eyes.transform.position).magnitude < CatReach + 0.3f : _breakIn.CanPet;
            _petting = there && _breakIn.Held < 0 ? Mathf.Max(0, _petting - dt) : 0;
            if (_petting > 0)
            {
                // Flat on its head, and back along its neck.
                float stroke = Mathf.Sin((PetTime - _petting) * 7);
                var to = _hands.transform.InverseTransformPoint(PettedHead);
                left = Vector3.ClampMagnitude(to, 0.85f) + new Vector3(0.09f, 0.24f, 0) + new Vector3(0, 0.05f, -0.02f) * stroke;
                leftTurn = new Vector3(18 + stroke * 8, 8, 0);
                quick = 14;
            }
            else if (_shoved > 0)
            {
                // Both of them, hard.
                float push = Mathf.Sin(Mathf.Clamp01(1 - _shoved / ShoveTime) * Mathf.PI);
                (right, left) = (new Vector3(0.15f, -0.2f + push * 0.06f, 0.4f + push * 0.32f), new Vector3(-0.15f, -0.2f + push * 0.06f, 0.4f + push * 0.32f));
                rightTurn = leftTurn = new Vector3(-35, 0, 0);
                quick = 30;
            }
            else if (_breakIn.Visiting && _breakIn.Grabbed)
            {
                // Hanging on to somebody who'd sooner you didn't.
                var pull = new Vector3(Mathf.Sin(Time.time * 11) * 0.012f, Mathf.Sin(Time.time * 17) * 0.01f, 0);
                (right, left) = (new Vector3(0.17f, -0.17f, 0.56f) + pull, new Vector3(-0.17f, -0.17f, 0.56f) + pull);
                (rightTurn, leftTurn) = (new Vector3(-25, -18, 0), new Vector3(-25, 18, 0));
            }
            else if (_checking)
            {
                // Held up to read, the left hand steadying the far edge.
                (right, left) = (new Vector3(0.13f, -0.19f, 0.36f), new Vector3(-0.1f, -0.21f, 0.38f));
                (rightTurn, leftTurn) = (new Vector3(-30, 0, 0), new Vector3(-30, 0, 0));
            }
            else if (_hammering)
            {
                // The other hand's holding the board still. Each blow lands as it's heard.
                float up = 1 - Blow;
                (right, rightTurn) = (new Vector3(0.17f, -0.2f + up * 0.1f, 0.5f - up * 0.1f), new Vector3(-10 - up * 24, -6, 0));
                (left, leftTurn) = (new Vector3(-0.2f, -0.1f, 0.56f), new Vector3(-55, 12, 0));
                quick = 30;
            }
            else if (_sawing >= 0)
            {
                // The other hand's flat on the wall, to lean on.
                right = new Vector3(0.18f, -0.2f, 0.44f + Mathf.Sin(_sawed * 14) * 0.09f);
                (left, leftTurn) = (new Vector3(-0.2f, -0.08f, 0.56f), new Vector3(-55, 12, 0));
            }
            else if (Painting) (right, rightTurn) = (Hands.Sweep(Paint.Progress), new Vector3(-4, 0, 0));
            else if (_picking >= 0)
            {
                // One to turn it, and one to feel about inside.
                right = new Vector3(0.08f, -0.17f + Mathf.Sin(_picked * 5) * 0.006f, 0.44f + Mathf.Sin(_picked * 9) * 0.014f);
                rightTurn = new Vector3(-10 + Mathf.Sin(_picked * 7) * 4, -20, Mathf.Sin(_picked * 4) * 8);
                (left, leftTurn) = (new Vector3(-0.1f, -0.19f, 0.47f), new Vector3(-14, 28, Mathf.Sin(_picked * 1.7f) * 6));
            }
            else if (_crackTime > 0)
            {
                // Leaning on the crowbar.
                float lean = Mathf.Sin(_crackTime * 6);
                (right, rightTurn) = (new Vector3(0.12f, -0.2f - lean * 0.035f, 0.5f), new Vector3(-10 + lean * 14, -8, 0));
                (left, leftTurn) = (new Vector3(-0.03f, -0.16f - lean * 0.045f, 0.52f), new Vector3(-10 + lean * 14, 14, 0));
            }
            else if (_wheel.isPlaying)
            {
                // Hand over hand.
                var around = new Vector3(Mathf.Cos(_holdTime * 5), Mathf.Sin(_holdTime * 5), 0) * 0.1f;
                (right, left) = (new Vector3(0.04f, -0.12f, 0.52f) + around, new Vector3(-0.04f, -0.12f, 0.52f) - around);
            }
            else
            {
                if (_touched > 0 || _searching >= 0)
                {
                    float part = _searching >= 0 ? 0.8f + Mathf.Sin(_searched * 8) * 0.2f : Mathf.Sin(_touched / TouchTime * Mathf.PI);
                    left = Vector3.Lerp(left, new Vector3(-0.06f, -0.13f, 0.6f), part);
                    leftTurn = new Vector3(-10, 14 * part, 0);
                    quick = 24;
                }
                // They swing a little with each step.
                float pace = _motor.Grounded ? Mathf.Clamp01(_motor.Speed / 3) : 0;
                _stepping += _motor.Speed * dt * Mathf.PI / 1.5f;
                var sway = new Vector3(Mathf.Sin(_stepping) * 0.008f, -Mathf.Abs(Mathf.Cos(_stepping)) * 0.011f, 0) * pace;
                (right, left) = (right + sway, left + sway);
            }
            _hands.Reach(right, rightTurn, left, leftTurn, quick, dt);
        }

        /// <summary>The top of it, about.</summary>
        Vector3 DogsHead
        {
            get
            {
                var dog = _breakIn.Dog;
                float small = Dogs.BodyOf(_breakIn.House.Dog?.Coat) == "dog_terrier" ? 0.5f : 1;
                bool lying = _breakIn.DogIs is DogMode.Asleep or DogMode.Drugged;
                return Frame.InWorld(dog.Position) + Quaternion.Euler(0, Frame.WorldYaw(dog.Yaw), 0) * Vector3.forward * 0.28f * small + Vector3.up * (lying ? 0.35f : 0.75f) * small;
            }
        }

        /// <summary>How near the hammer is to the nail: 1 as it lands.</summary>
        float Blow => Mathf.Pow(Mathf.Cos(Mathf.PI * (_nextNail - Time.time) / NailEvery), 2);

        /// <summary>In cuffs. Whatever they were going to use is gone, and their hands go down, unless there's something in them that was being stolen.</summary>
        void GiveUpTools(float dt)
        {
            _hands.Hold(null);
            if (_breakIn.Held >= 0) return;
            var down = Vector3.down * 0.6f;
            _hands.transform.localPosition = Vector3.MoveTowards(_hands.transform.localPosition, down, 3.5f * dt);
            if (_hands.transform.localPosition == down) _hands.Up = false;
        }

        void AnimateHands(float dt)
        {
            bool hammering = _hammering && ModelSet.Current.Find(Hands.Hammer);
            _hands.Hold(_checking ? Clipboard : hammering ? Hands.Hammer : Tool);
            // It strikes with the side facing -X, so that's turned to face ahead.
            if (hammering) _hands.Tool(Hands.Hammer).localRotation = Quaternion.Euler(Blow * 62 - 6, 0, 0) * Quaternion.Euler(0, 86, 0);
            bool big = _breakIn.HasBothHandsFull && !(Home && Home.Arranging.Lowered);
            float swing = _swingLeft > 0 ? Mathf.Sin((1 - _swingLeft / SwingTime) * Mathf.PI) : 0;
            var down = new Vector3(0, big ? -0.95f : 0, 0);
            if ((_breakIn.Proving || EmptyHanded) && dt > 0)
            {
                // At home they're only out for the dog.
                _hands.Up = _petting > 0;
                if (_petting <= 0) _hands.transform.localPosition = down + Vector3.down * 0.5f;
                else if (_petting < 0.25f) down += Vector3.down * 0.5f;
            }
            _hands.transform.localPosition = Vector3.MoveTowards(_hands.transform.localPosition, down, 3.5f * dt);
            // Leaned away from the fist, or it stands up in the middle of the view. Most of a swing is in the wrist.
            _hands.Tool(Toolbelt.Crowbar).localRotation = Quaternion.Euler(38 + swing * 55, -12, 0);
            _reach = Mathf.MoveTowards(_reach, 0, 5 * dt);
            PoseHands(dt);
            _hands.Swing(swing, _reach);
            _hands.Fill(big); // the carrying hands have it
            // Closed on the tool, open on the wall while sawing, and around whatever the left hand's got.
            _hands.Close(_shoved > 0 ? 0.2f : 0.9f,
                _petting > 0 ? 0.08f : _breakIn.Visiting && _breakIn.Grabbed ? 0.9f : _breakIn.Held >= 0 && !big ? 0.75f : _sawing >= 0 || _shoved > 0 ? 0 : 0.25f);
            if (_breakIn.Held < 0) return;
            _hands.Grip(Frame.InWorld(_breakIn.States[_breakIn.Id(EntityKind.Loot, _breakIn.Held)].Position), _breakIn.House.Loot[_breakIn.Held].Box.Y, transform.rotation);
        }
    }

    /// <summary>A brick on its way somewhere. Afterwards it lies there.</summary>
    sealed class ThrownBrick : MonoBehaviour
    {
        const float Speed = 34;
        Vector3 _end, _from;
        float _fall = -1;
        bool _stays;

        public static void Throw(Vector3 from, Vector3 to, string tool = Toolbelt.Brick)
        {
            var brick = new GameObject("Thrown brick").AddComponent<ThrownBrick>();
            RobberBody.AddTool(tool, brick.transform);
            brick._stays = tool == Toolbelt.Brick;
            brick.transform.position = brick._from = from;
            brick._end = to;
            Destroy(brick.gameObject, 60);
        }

        void Update()
        {
            if (_fall < 0)
            {
                transform.position = Vector3.MoveTowards(transform.position, _end, Speed * Time.deltaTime);
                transform.Rotate(900 * Time.deltaTime, 300 * Time.deltaTime, 0);
                if (transform.position == _end) _fall = 0;
                // A tunnel through any smoke it went through, a stretch at a time.
                if (_fall == 0 || (transform.position - _from).sqrMagnitude > 6.25f)
                {
                    Fog.Push(_from, transform.position, 0.3f, 1.8f, 3.5f);
                    _from = transform.position;
                }
                if (_fall == 0 && !_stays) Destroy(gameObject); // the house has one lying there now
                return;
            }
            _fall += 14 * Time.deltaTime;
            float step = _fall * Time.deltaTime;
            bool lands = Physics.Raycast(transform.position, Vector3.down, out var ground, step + 0.04f, 1 << Layers.Solid | 1 << Layers.Touchable, QueryTriggerInteraction.Ignore);
            transform.position = lands ? ground.point + Vector3.up * 0.035f : transform.position + Vector3.down * step;
            if (!lands && transform.position.y > -6) return;
            transform.rotation = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            enabled = false;
        }
    }
}
