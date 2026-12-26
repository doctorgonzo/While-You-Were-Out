using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The dogs in a break-in: the one that lives here, and one that a cop on the beat might let go. Both are run the same way by the server and by
    /// the burglar's game. Only whoever's keeping the time says when somebody's been bitten. Nothing ever hurts a dog.
    /// </summary>
    public sealed partial class BreakIn
    {
        public const string CaughtByDog = "Caught by a police dog";

        /// <summary>What it's thinking, which isn't always what it looks like it's doing.</summary>
        public enum DogMind { Round, Return, Check, Look, Warn, Chase, Bite, Edge, Steak, Eat, Drugged, Greet, Pet, Bell }

        const float WarnsFor = 0.8f, RunsAt = 7f, HerdsAt = 5.5f, TrotsAt = 3.6f, StrollsAt = 1.6f, BitesFor = 1.3f, BiteRest = 7, EatsFor = 2.5f, Bites = 0.95f;
        const float SteakSmell = 9, SteakWakes = 5, NeverMind = 4, WaitsAtDoor = 7, AwakeFor = 60;

        public int DogId { get; private set; }

        /// <summary>The drugged steak somebody threw, if they did.</summary>
        public int TreatId { get; private set; }

        public const int SteakThere = 1, SteakEaten = 2, ChipsThere = 3, HotDogThere = 4;

        /// <summary>How long what was thrown keeps a dog busy once it's eaten, or 0 for the steak, which puts it to sleep. (Issue 26)</summary>
        float _busyFor;

        /// <summary>What's lying there to be eaten, for drawing it: the steak, chips or a hot dog.</summary>
        public static string TreatOf(int state) => state switch { SteakThere => Toolbelt.Steak, ChipsThere => "food_chips_bag", HotDogThere => "food_hotdog", _ => null };

        public bool HasDog => House.DogHome != null;
        public EntityState Dog => States[DogId];
        public bool IsDogHere => (States[DogId].State & (int)RobberFlags.Absent) == 0;
        public DogMode DogIs => (DogMode)(States[DogId].State & 15);
        public DogMind DogThinks { get; private set; }

        /// <summary>Where it's going, if it's going somewhere.</summary>
        public Vector3 DogGoal { get; private set; }

        /// <summary>It's after whoever's in here.</summary>
        public bool DogIsAngry => DogThinks is DogMind.Warn or DogMind.Chase or DogMind.Bite or DogMind.Edge;

        /// <summary>How many times it's bitten them.</summary>
        public int TimesBitten { get => Me.TimesBitten; private set => Me.TimesBitten = value; }

        /// <summary>This is the game that decides what it notices. Anyone else hears it from a server.</summary>
        bool DogIsOurs => PoliceTake != null;

        /// <summary>So lately that their own game might not have heard.</summary>
        internal bool JustBitten => _everBit && Time < _biteAgain - BiteRest + 0.7f;

        DogRound _round;
        DogLegs _dogLegs;
        bool _dogOut, _everBit;
        float _mindAt, _dogSure, _dogNoise, _dogLooksAt, _biteAgain, _knewAt, _stuckSince = -1, _noNapsUntil = -1, _smellsAt, _likesYouUntil = -1, _bellTill = -1;
        bool _dogSees, _dogHears;

        static readonly EntityState NoTreat = new EntityState { Position = new Vector3(0, -100, 0), State = (int)RobberFlags.Absent };

        /// <summary>A day's round for the dog that lives here, or null if none does. Open is for a shop, when it's shut in the back.</summary>
        public static DogRound RoundOf(HouseLayout house, bool open = false)
        {
            if (house.DogHome == null) return null;
            var job = new BreakIn(house);
            if (house.Business != null && !open) job.OpenInnerDoors();
            return DogRound.Of(house, new DogMap(job, job.Solid, false) { Only = open ? ShutIn(house) : null });
        }

        /// <summary>Where a shop's dog is kept while there are customers: in the back, or out in the yard.</summary>
        static Func<Vector3, bool> ShutIn(HouseLayout house) => house.DogHome?.Id == Dogs.Bed && house.Business is { } shop ? shop.IsBack : p => !house.IsInside(p);

        /// <summary>After hours it has the run of the shop.</summary>
        void OpenInnerDoors()
        {
            for (int i = 0; i < Doors.Count; i++)
                if (House.IsInnerDoor(Doors[i])) Set(EntityKind.Door, i, DoorState.Open);
        }

        /// <summary>Puts it wherever it would be at this hour.</summary>
        void LetDogOut()
        {
            _dogOut = true;
            if (!HasDog) return;
            bool open = House.Business is { } shop && (!Proving || Shopping) && StartHour is float hour && shop.IsOpenAt(hour);
            if (House.Business != null && !open && !Proving) OpenInnerDoors();
            var map = new DogMap(this, Solid, false) { Only = open ? ShutIn(House) : null };
            (_round, _dogLegs) = (DogRound.Of(House, map), new DogLegs(this, map));
            States[DogId] = _round.At(DogTime).state;
            Think(Living ? DogMind.Greet : DogMind.Round);
        }

        /// <summary>Whoever lives here has just walked in, and it's wherever it was when they were outside. Before any doors are opened, or its day would be another one.</summary>
        public void DogComesFrom(EntityState dog)
        {
            if (!_dogOut) LetDogOut();
            if (HasDog) States[DogId] = dog;
        }

        float DogTime => ShiftTime(StartHour ?? 2) + Time;

        void Think(DogMind mind)
        {
            (DogThinks, _mindAt) = (mind, Time);
            _stuckSince = -1;
            if (mind != DogMind.Greet) DogGreets = null;
            _dogLegs?.Forget();
        }

        float Thought => Time - _mindAt;

        /// <summary>Working on something with a crowbar is loud. Anything else in hand is as quiet as whoever's holding it.</summary>
        const float Clank = 12;
        bool IsSwingingCrowbar => (MyFlags & RobberFlags.Swinging) != 0 && Toolbelt.All.All(t => t.Id == Toolbelt.Mask || (MyFlags & t.Flag) == 0);

        /// <summary>From the middle of it to the end of its nose.</summary>
        float Snout => Dogs.BodyOf(House.Dog?.Coat) == "dog_terrier" ? 0.4f : 0.6f;

        void DogHears(float loud) => _dogNoise = Math.Max(_dogNoise, loud);

        /// <summary>Whether it can see or hear whoever's in here. It's only checked a few times a second.</summary>
        void UseSenses(float speed, float dt)
        {
            _dogNoise = Math.Max(_dogNoise - 40 * dt, Loudness(speed, MyFlags));
            if (IsSwingingCrowbar) DogHears(Clank);
            if (Undercover && !LooksBad)
            {
                (_dogSees, _dogHears, _dogNoise) = (false, false, 0); // its owner let them in, so they must be all right
                return;
            }
            if (Time < _dogLooksAt && _dogLooksAt < Time + 1) return;
            _dogLooksAt = Time + 0.1f;
            var dog = States[DogId];
            var me = States[Me.Id].Position;
            bool asleep = DogIs == DogMode.Asleep, low = (MyFlags & RobberFlags.Crouched) != 0 || Fed(Buff.Quiet);
            var way = me - dog.Position;
            float far = new Vector3(way.X, way.Y * 1.6f, way.Z).Length(), flat = Flat(way).Length();
            _dogHears = far < _dogNoise * (asleep ? 0.5f : 0.75f) * (1 - Math.Max(CoverAt(me), CoverAt(dog.Position)));
            _dogSees = false;
            float reach = asleep ? 0.6f : low ? IsInShadow(me) ? 2.8f : 4.5f : 9;
            if (far > reach) return;
            if (!asleep && flat > 0.9f && Vector3.Dot(Flat(way) / flat, HouseLayout.Facing(dog.Yaw)) < (DogIsAngry ? -0.5f : 0.25f)) return;
            _dogSees = !Solid.Hides(dog.Position + Vector3.UnitY * 0.5f, me + Vector3.UnitY * (low ? 0.6f : 1.1f));
        }

        bool SteakIsThere => States[TreatId].State is SteakThere or ChipsThere or HotDogThere;

        void RunDog(float speed, float dt)
        {
            if (!_dogOut) LetDogOut();
            if (!HasDog || _round.Legs.Count == 0 || DogIsTold) return;
            ref var dog = ref States[DogId];
            void Show(ref EntityState it, DogMode mode) => it.State = (int)mode;

            // With nobody in there but customers, it's got nothing to be cross about.
            bool calm = Proving || Me.Customer;
            if (Me.Customer && DogThinks is DogMind.Warn or DogMind.Chase or DogMind.Bite or DogMind.Edge)
            {
                if (PoliceTake != null) GiveUp();
                else
                {
                    // A customer's game: it's after somebody else, and the server says where.
                    var after = DogGoal;
                    bool gotThere = DogThinks == DogMind.Warn || _dogLegs.Go(ref dog, after, RunsAt, dt);
                    if (gotThere && Flat(after - dog.Position).Length() > 0.1f) DogLegs.Face(ref dog, HouseLayout.YawOf(after - dog.Position), dt);
                    Show(ref dog, DogThinks == DogMind.Bite && Thought < BitesFor ? DogMode.Biting : gotThere ? DogMode.Barking : DogMode.Running);
                    if (Time > _knewAt + 3) GiveUp(); // they've stopped saying so
                    return;
                }
            }
            if (!calm) UseSenses(speed, dt);
            var me = States[Me.Id].Position;

            // A steak's a steak, whatever else is going on.
            if (!calm && DogIsOurs && SteakIsThere && Time >= _smellsAt && DogThinks is not (DogMind.Steak or DogMind.Eat or DogMind.Drugged or DogMind.Bite))
            {
                _smellsAt = Time + 0.3f;
                var steak = States[TreatId].Position;
                if ((steak - dog.Position).Length() < (DogIs == DogMode.Asleep ? SteakWakes : SteakSmell) && _dogLegs.Map.Reach(_dogLegs.Map.NodeAt(dog.Position)).ContainsKey(_dogLegs.Map.NodeAt(steak)))
                {
                    DogGoal = steak;
                    Think(DogMind.Steak);
                }
            }

            if (!calm && DogIsOurs && Time >= _likesYouUntil && DogThinks is DogMind.Round or DogMind.Return or DogMind.Check or DogMind.Look or DogMind.Bell)
            {
                _dogSure = _dogSees ? _dogSure + dt * (Flat(me - dog.Position).Length() < 3 ? 3 : 1.3f) : Math.Max(0, _dogSure - dt * 0.5f);
                if (_dogSure > 0.5f && DogMap.IsOnProperty(me))
                {
                    Think(DogMind.Warn);
                    (DogGoal, _knewAt) = (me, Time);
                    Note("The dog started barking");
                    PatrolsHear(12);
                }
                else if (_dogHears && DogThinks != DogMind.Bell && DogMap.IsOnProperty(me) && (DogThinks != DogMind.Check || (me - DogGoal).Length() > 1))
                {
                    DogGoal = me;
                    Think(DogMind.Check);
                }
            }

            switch (DogThinks)
            {
                case DogMind.Round:
                    var (now, _) = _round.At(DogTime);
                    var step = now.Position - dog.Position;
                    if (step.Length() > 0.5f || step.Length() > 0.001f && Solid.StopsWalking(dog.Position, now.Position, -1))
                    {
                        Think(DogMind.Return);
                        break;
                    }
                    dog.Position = now.Position;
                    DogLegs.Face(ref dog, now.Yaw, dt);
                    Show(ref dog, (DogMode)now.State == DogMode.Asleep && Time < _noNapsUntil ? DogMode.Sitting : (DogMode)now.State);
                    break;

                case DogMind.Return:
                    var back = _round.At(DogTime).state.Position;
                    if ((back - dog.Position).Length() < 0.45f && !Solid.StopsWalking(dog.Position, back, -1))
                    {
                        Think(DogMind.Round);
                        break;
                    }
                    // Somebody's shut a door on its way around. It waits there for as long as that takes.
                    bool waits = _dogLegs.Go(ref dog, back, StrollsAt, dt);
                    Show(ref dog, waits ? DogMode.Sitting : DogMode.Walking);
                    break;

                case DogMind.Check:
                    bool there = _dogLegs.Go(ref dog, DogGoal, TrotsAt, dt);
                    Show(ref dog, there ? DogMode.Sniffing : DogMode.Walking);
                    if (there) Think(DogMind.Look);
                    break;

                case DogMind.Look:
                    Show(ref dog, DogMode.Sniffing);
                    if (Thought > NeverMind) Think(DogMind.Return);
                    break;

                case DogMind.Warn:
                    DogLegs.Face(ref dog, HouseLayout.YawOf(me - dog.Position), dt);
                    Show(ref dog, DogMode.Barking);
                    if (Thought > WarnsFor) Think(DogMind.Chase);
                    break;

                case DogMind.Chase:
                    Chase(ref dog, me, dt);
                    break;

                case DogMind.Bite:
                    Show(ref dog, DogMode.Biting);
                    if (Thought < BitesFor) break;
                    DogLegs.Face(ref dog, HouseLayout.YawOf(me - dog.Position), dt);
                    Show(ref dog, DogMode.Barking); // until they're on their feet again
                    if (!IsDown && Thought > BitesFor + 0.3f) Think(DogMind.Chase);
                    break;

                case DogMind.Edge:
                    bool atEdge = _dogLegs.Go(ref dog, DogGoal, RunsAt, dt);
                    if (atEdge) DogLegs.Face(ref dog, HouseLayout.YawOf(me - dog.Position), dt);
                    Show(ref dog, atEdge ? DogMode.Barking : DogMode.Running);
                    if (DogMap.IsOnProperty(me) && _dogSees) Think(DogMind.Chase);
                    else if (Thought > 5) GiveUp();
                    break;

                case DogMind.Steak:
                    // It stops with its nose over it, not with its feet on it.
                    bool atNose = Flat(DogGoal - dog.Position).Length() < Snout && Math.Abs(DogGoal.Y - dog.Position.Y) < 0.3f;
                    bool atSteak = atNose || _dogLegs.Go(ref dog, DogGoal, RunsAt, dt);
                    Show(ref dog, atSteak ? DogMode.Eating : DogMode.Running);
                    if (atNose || atSteak && _dogLegs.Reaches) Think(DogMind.Eat);
                    else if (Thought > 12) GiveUp();
                    break;

                case DogMind.Eat:
                    var meal = Flat(DogGoal - dog.Position);
                    if (meal.Length() > 0.1f) DogLegs.Face(ref dog, HouseLayout.YawOf(meal), dt);
                    Show(ref dog, DogMode.Eating);
                    if (Thought < EatsFor + _busyFor) break;
                    States[TreatId].State = SteakEaten;
                    Think(_busyFor > 0 ? DogMind.Return : DogMind.Drugged); // only the steak's drugged
                    break;

                case DogMind.Drugged:
                    Show(ref dog, DogMode.Drugged);
                    break;

                case DogMind.Greet:
                    var whom = DogGreets ?? me;
                    bool near = Flat(whom - dog.Position).Length() < 1.3f && Math.Abs(whom.Y - dog.Position.Y) < 1;
                    bool stuck = !near && _dogLegs.Go(ref dog, whom, TrotsAt, dt);
                    if (near) DogLegs.Face(ref dog, HouseLayout.YawOf(whom - dog.Position), dt);
                    Show(ref dog, near || stuck ? DogMode.Sitting : DogMode.Walking);
                    if (near && _stuckSince < 0) _stuckSince = Time;
                    if (Thought > 25 || _stuckSince >= 0 && Time > _stuckSince + 6 || stuck && !_dogLegs.Reaches && Thought > 3) Think(DogMind.Return);
                    break;

                case DogMind.Bell:
                    // It can't hear anybody creeping around over that, but it's wide awake, and it can still see them.
                    DogLegs.Face(ref dog, HouseLayout.YawOf(DogGoal - dog.Position), dt);
                    Show(ref dog, Dogs.AtBell(Thought));
                    if (Time < _bellTill) break;
                    _noNapsUntil = Time + AwakeFor;
                    Think(DogMind.Return);
                    break;

                case DogMind.Pet:
                    DogLegs.Face(ref dog, HouseLayout.YawOf(DogGoal - dog.Position), dt); // whoever's petting it, who might not be whoever it hears
                    Show(ref dog, DogMode.Sitting);
                    if (Thought < 3.5f) break;
                    (_dogSure, _likesYouUntil) = (0, Time + LikesYouFor);
                    Think(DogMind.Return);
                    break;
            }
        }

        /// <summary>A phone's ringing in here. Said again every so often for as long as it is. A dog with nothing better to do barks at it.</summary>
        public void PhoneRings()
        {
            if (!_dogOut || Over || LineCut || !HasDog || !IsDogHere || DogIsTold) return;
            Vector3? at = House.Loot.Any(l => Catalog.IsPhone(l.Id)) ? PhoneToUse(States[DogId].Position) : new Vector3(HouseLayout.LotSize / 2f, 0, HouseLayout.LotSize / 2f); // a shop's is behind the counter
            if (at == null) return; // it's been ripped off the wall
            _bellTill = Time + 2;
            if (DogThinks is not (DogMind.Round or DogMind.Return or DogMind.Check or DogMind.Look)) return;
            DogGoal = at.Value;
            Think(DogMind.Bell);
        }

        void GiveUp()
        {
            (_dogSure, _noNapsUntil) = (0, Time + AwakeFor);
            Think(DogMind.Look);
        }

        void Chase(ref EntityState dog, Vector3 me, float dt)
        {
            if (!DogMap.IsOnProperty(me))
            {
                // Its job's done. It sees them off from the edge of the grass.
                const float edge = HouseLayout.Yard - 0.5f, far = HouseLayout.LotSize + edge;
                DogGoal = new Vector3(Math.Clamp(me.X, -edge, far), 0, Math.Clamp(me.Z, -edge, far));
                Think(DogMind.Edge);
                dog.State = (int)DogMode.Running;
                return;
            }
            if (_dogSees || _dogHears || Flat(me - dog.Position).Length() < 2.5f) (DogGoal, _knewAt) = (me, Time);
            bool close = Me.Seat < 0 && Flat(me - dog.Position).Length() < Bites && Math.Abs(me.Y - dog.Position.Y) < 1.1f && !Solid.Hides(dog.Position + Vector3.UnitY * 0.5f, me + Vector3.UnitY * 0.5f, true, true);
            if (close)
            {
                DogLegs.Face(ref dog, HouseLayout.YawOf(me - dog.Position), dt);
                dog.State = (int)DogMode.Barking;
                if (Time >= _biteAgain && PoliceTake != null && !IsDown) DogBites();
                return;
            }
            bool arrived = _dogLegs.Go(ref dog, DogGoal, _everBit ? HerdsAt : RunsAt, dt);
            dog.State = (int)(arrived ? DogMode.Barking : DogMode.Running);
            if (arrived && !_dogLegs.Reaches)
            {
                // There's a shut door in the way, or somebody's up on something.
                DogLegs.Face(ref dog, HouseLayout.YawOf(me - dog.Position), dt);
                if (_stuckSince < 0) _stuckSince = Time;
                else if (Time > _stuckSince + WaitsAtDoor) GiveUp();
            }
            else if (arrived && Time > _knewAt + 1) GiveUp();
            else _stuckSince = -1;
        }

        void DogBites()
        {
            Write("The dog bit somebody");
            TakeBite();
            SpillEverything(States[Me.Id].Position);
        }

        void TakeBite()
        {
            (_downUntil, _biteAgain, _everBit) = (Time + DownFor, Time + BiteRest, true);
            TimesBitten++;
            States[Me.Id].State |= (int)(RobberFlags.Down | RobberFlags.Crouched);
            Think(DogMind.Bite);
        }

        /// <summary>Everything they've got on them ends up on the floor around them.</summary>
        void SpillEverything(Vector3 feet)
        {
            float yaw = States[Me.Id].Yaw;
            if (Held >= 0) Spill(Held, HouseLayout.Facing(yaw) * 0.8f, feet);
            Held = -1;
            int n = 0;
            for (int i = 0; i < House.Loot.Count; i++)
            {
                if (StateOf(EntityKind.Loot, i) != LootState.Pocketed) continue;
                Spill(i, HouseLayout.Facing(yaw + 70 + 55 * n) * (0.45f + 0.12f * (n % 3)), feet);
                n++;
            }
        }

        /// <summary>Throws it, if there's one to throw.</summary>
        public bool CanThrowSteak => CanThrowTreat(Toolbelt.Steak);

        /// <summary>The steak, or chips or a hot dog to keep a dog busy for a bit.</summary>
        public bool CanThrowTreat(string id) => !Over && CanSwing && !IsDogOnTreat && Toolbelt.Count(Tools, id) > 0 && (id == Toolbelt.Steak || Food.Effects.TryGetValue(id, out var e) && e.IsThrown);

        /// <summary>It's eating one, or on its way to it. There's only ever one down at a time, and another would take its place.</summary>
        bool IsDogOnTreat => SteakIsThere && (DogThinks is DogMind.Steak or DogMind.Eat || States[DogId].State == (int)DogMode.Eating || _ateAt >= 0 && !LooseDogSleeps);

        /// <summary>Throws it, and it lands here.</summary>
        public bool TryThrowSteak(Vector3 landing, string treat = Toolbelt.Steak)
        {
            if (!CanThrowTreat(treat) || (landing - States[Me.Id].Position).Length() > ThrowReach + 2 || !UseUp(treat)) return false;
            bool steak = treat == Toolbelt.Steak;
            States[TreatId] = new EntityState { Position = landing, State = steak ? SteakThere : treat == "food_chips_bag" ? ChipsThere : HotDogThere };
            _busyFor = steak ? 0 : Food.Effects[treat].DogBusy;
            Did?.Invoke(FormattableString.Invariant($"steak {landing.X:0.###} {landing.Y:0.###} {landing.Z:0.###}") + (steak ? "" : $" {Food.IndexOf(treat)}"));
            return true;
        }

        /// <summary>Any dog can be petted, whoever's it is, unless it's busy with your leg. (0.8.9)</summary>
        public bool CanPet => !Over && !IsDown && HasDog && IsDogHere && !DogIsAngry && DogThinks != DogMind.Steak && (States[DogId].Position - States[Me.Id].Position).Length() < 2.2f;

        const float LikesYouFor = 1.5f; // before it wonders what you're doing here

        /// <summary>It sits and enjoys it, and doesn't mind who you are until you stop. One that's asleep or eating carries on.</summary>
        public bool TryPet()
        {
            if (!CanPet) return false;
            if (DogIs is not (DogMode.Asleep or DogMode.Drugged) && DogThinks is not (DogMind.Eat or DogMind.Drugged))
            {
                PetBy(States[Me.Id].Position);
                _petHere = Time;
            }
            TimesPetted++;
            if (!Proving) Did?.Invoke("pet");
            return true;
        }

        // Crewmates in the same house (docs/plan-crews.md). One of their games runs the dog, and it's told to the rest.

        const float ToldFor = 1.5f, PetTravels = 0.7f;
        float _toldAt = float.MinValue, _petHere = float.MinValue;

        /// <summary>Somebody else's game is running it, so this one doesn't.</summary>
        public bool DogIsTold => Time < _toldAt + ToldFor;

        /// <summary>How many times it's been petted from here.</summary>
        public int TimesPetted { get; private set; }

        /// <summary>Whoever it's gone to say hello to, if that isn't whoever's playing.</summary>
        public Vector3? DogGreets { get; private set; }

        /// <summary>What it's thinking, where it's headed, and where it is, to tell the others. Null if there isn't one.</summary>
        public string DogText => _dogOut && HasDog && _round.Legs.Count > 0
            ? FormattableString.Invariant($"{(int)DogThinks} {DogGoal.X:0.##} {DogGoal.Y:0.##} {DogGoal.Z:0.##} ") + StateText.Write(States[DogId]) : null;

        /// <summary>The same, if every bit of it makes sense.</summary>
        public static bool TryReadDog(string text, out DogMind mind, out Vector3 goal, out EntityState dog)
        {
            (mind, goal, dog) = (default, default, default);
            var words = text == null || text.Length > 160 ? Array.Empty<string>() : text.Split(' ');
            if (words.Length != 10 || !int.TryParse(words[0], NumberStyles.None, CultureInfo.InvariantCulture, out int thinks) || thinks > (int)DogMind.Bell) return false;
            if (!int.TryParse(words[9], NumberStyles.None, CultureInfo.InvariantCulture, out int state) || state > (int)DogMode.Drugged) return false;
            var n = new float[8];
            for (int i = 0; i < n.Length; i++)
                if (!float.TryParse(words[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]) || !(Math.Abs(n[i]) < (i < 6 ? 200 : 100000))) return false;
            (mind, goal) = ((DogMind)thinks, new Vector3(n[0], n[1], n[2]));
            dog = new EntityState { Position = new Vector3(n[3], n[4], n[5]), Yaw = n[6], Pitch = n[7], State = state };
            return true;
        }

        /// <summary>What it's doing in the game that's running it.</summary>
        public void TellDog(DogMind mind, EntityState dog, Vector3 goal)
        {
            if (!_dogOut) LetDogOut();
            if (!HasDog || _dogLegs == null || Time < _petHere + PetTravels && mind != DogMind.Pet) return; // they haven't heard it's being petted yet
            _toldAt = Time;
            if (DogThinks != mind) Think(mind);
            (DogGoal, States[DogId]) = (goal, dog);
        }

        /// <summary>Somebody else has come in. It goes to see who it is, unless it has something better to do. Said again as they move.</summary>
        public void GreetToo(Vector3 them, bool justIn)
        {
            if (!_dogOut || !HasDog) return;
            if (justIn && DogThinks is DogMind.Round or DogMind.Return) Think(DogMind.Greet);
            else if (DogGreets == null) return;
            DogGreets = them;
        }

        /// <summary>Somebody's petting it, here or in another game.</summary>
        public void PetBy(Vector3 them)
        {
            if (!_dogOut || !HasDog || DogIs is DogMode.Asleep or DogMode.Drugged || DogThinks is DogMind.Eat or DogMind.Drugged) return;
            DogGoal = them;
            Think(DogMind.Pet);
        }

        // What a server says about it

        public void HearDog(DogMind mind, EntityState dog, Vector3 goal)
        {
            if (!_dogOut) LetDogOut();
            if (!HasDog || _dogLegs == null) return;
            if (DogThinks != mind) Think(mind);
            DogGoal = goal;
            if (mind == DogMind.Bell) _bellTill = Time + 2;
            (_knewAt, _everBit) = (Time, _everBit || mind == DogMind.Bite);
            // What's here has had longer to run than what was sent. It's only moved if it's gone somewhere else altogether.
            if ((dog.Position - States[DogId].Position).Length() > (DogThinks is DogMind.Chase or DogMind.Edge ? 2.5f : 1.2f)) States[DogId] = dog;
        }

        public void HearBite()
        {
            Held = -1;
            TakeBite();
        }

        // The police dog

        /// <summary>The cop whose dog's been let go, or null.</summary>
        public Officer? LetGoBy { get; private set; }

        /// <summary>The dog they let go, in this house's terms.</summary>
        public EntityState LooseDog;

        DogLegs _looseLegs;
        float _looseAt, _ateAt = -1;
        bool _radioed;

        /// <summary>It ate the steak, so now it's only the cop to worry about.</summary>
        public bool LooseDogSleeps => LetGoBy != null && (DogMode)LooseDog.State == DogMode.Drugged;

        void LetGo(Officer officer)
        {
            (LetGoBy, _looseAt) = (officer, Time);
            _looseLegs = new DogLegs(this, new DogMap(this, Solid, true));
            var at = FromStreet(officer.X, -0.03f, officer.Z);
            LooseDog = new EntityState { Position = at, Yaw = HouseLayout.YawOf(States[Me.Id].Position - at), State = (int)DogMode.Barking };
        }

        void CopSetsDogOn(Officer officer)
        {
            LetGo(officer);
            Write("A cop going by let a police dog go");
            RadioItIn();
        }

        void RunLooseDog(float dt)
        {
            if (LetGoBy == null || LooseDogSleeps || Me.Customer) return;
            if (_dogHas is { } held && IsKept(held)) return; // it stays by them, too
            var me = States[Me.Id].Position;
            if (_ateAt >= 0 && _busyFor > 0 && Time > _ateAt + EatsFor + _busyFor)
            {
                // Chips or a hot dog: it's done, and it's after them again.
                (_ateAt, States[TreatId].State) = (-1, SteakEaten);
            }
            else if (_ateAt >= 0)
            {
                LooseDog.State = (int)(Time > _ateAt + EatsFor && _busyFor <= 0 ? DogMode.Drugged : DogMode.Eating);
                if (LooseDogSleeps) States[TreatId].State = SteakEaten;
                return;
            }
            if (Time < _looseAt + WarnsFor) return;
            if (SteakIsThere && (States[TreatId].Position - LooseDog.Position).Length() < SteakSmell)
            {
                LooseDog.State = (int)DogMode.Running;
                if (_looseLegs.Go(ref LooseDog, States[TreatId].Position, 5.2f, dt) && _looseLegs.Reaches) _ateAt = Time;
                if (_looseLegs.Reaches) return;
            }
            bool arrived = _looseLegs.Go(ref LooseDog, me, 5.2f, dt);
            bool close = Me.Seat < 0 && Flat(me - LooseDog.Position).Length() < Bites && Math.Abs(me.Y - LooseDog.Position.Y) < 1.1f && !Solid.Hides(LooseDog.Position + Vector3.UnitY * 0.5f, me + Vector3.UnitY * 0.5f, true, true);
            if (arrived) DogLegs.Face(ref LooseDog, HouseLayout.YawOf(me - LooseDog.Position), dt);
            LooseDog.State = (int)(close ? DogMode.Biting : arrived ? DogMode.Barking : DogMode.Running);
            if (!close || PoliceTake == null) return;
            CaughtBy = LetGoBy;
            (Outcome, CauseOfDeath) = (Outcome.Busted, CaughtByDog);
            _dogHas = Me.Account;
            Write("The police dog caught somebody");
        }

        /// <summary>The server says a cop let their dog go, and this is where it's got to.</summary>
        public void HearLooseDog(int officer, EntityState dog)
        {
            if (LetGoBy == null)
            {
                int who = _officers.FindIndex(o => o.Id == officer);
                if (who < 0) return;
                LetGo(_officers[who]);
                LooseDog = dog;
            }
            else if (dog.State == (int)DogMode.Drugged || (dog.Position - LooseDog.Position).Length() > 2.5f) LooseDog = dog;
        }
    }
}
