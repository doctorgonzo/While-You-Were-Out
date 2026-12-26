using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// An owner who's walked in on it. The server has both of them in one break-in: the burglar as entity 0, and the owner as
    /// the other one. In the owner's own game it's the other way around, and the house only does what the server says.
    /// </summary>
    public sealed partial class BreakIn
    {
        /// <summary>How close you have to be to grab someone, and to shove them.</summary>
        public const float GrabReach = 1.6f, ShoveReach = 1.8f;

        /// <summary>Seconds a burglar's held for at the very least, and between one shove and the next.</summary>
        public const float HoldLeast = 1.2f, ShoveRest = 6;

        /// <summary>How close a ceiling light or an open window has to be to show someone up, across the floor.</summary>
        public const float LampReach = 3;

        const float BumpReach = 0.75f, LosesGrip = 2.4f, BeamReach = 12, BeamWidth = 0.9f, PorchReach = 4;

        /// <summary>Where somebody is when they aren't here.</summary>
        static readonly EntityState Gone = new EntityState { Position = new Vector3(0, -100, 0), State = (int)RobberFlags.Absent };

        public int OtherId { get; private set; }
        public EntityState Other => States[OtherId];
        RobberFlags OtherFlags => (RobberFlags)States[OtherId].State;
        RobberFlags MyFlags => (RobberFlags)States[Me.Id].State;
        public bool OtherIn => (OtherFlags & RobberFlags.Absent) == 0;
        public bool IsOtherDown => (OtherFlags & RobberFlags.Down) != 0;

        /// <summary>This is the owner's game while a burglar's in, so States[Me.Id] is the owner and nothing here sets anything off.</summary>
        public bool Visiting;

        /// <summary>Somebody's just been through here, and this isn't quite the house that's been saved. It's only to look at.</summary>
        public bool HandsOff;

        /// <summary>This one's in a crewmate's house, so none of the owner's traps are for them.</summary>
        public bool Guest { get; private set; }

        /// <summary>They're a crewmate, come round to see the place. The traps leave them be, and there are boards over the pits.</summary>
        public void WelcomeIn()
        {
            Guest = Disarmed = true;
            for (int i = 0; i < House.Pits.Count; i++) Set(EntityKind.Pit, i, StateOf(EntityKind.Pit, i) | FloorState.Planked);
        }

        /// <summary>The owner has had a good look at the burglar, or walked into them. There's no hiding after that.</summary>
        public bool Spotted { get => Me.Spotted; set => Me.Spotted = value; }

        /// <summary>The owner's got hold of the burglar.</summary>
        public bool Grabbed => _grabbedAt >= 0;

        /// <summary>False in a game that can only hear the other one.</summary>
        public bool OtherSeen = true;

        /// <summary>Things the other one did, for whoever wants to play the sound of it.</summary>
        public readonly HashSet<int> TheirDoing = new HashSet<int>();

        /// <summary>Not able to do anything much.</summary>
        bool IsStuck => IsDown || Grabbed && !Visiting || Me.Seat >= 0;

        Solids _lazySolids;
        internal Solids Solid => _lazySolids ??= new Solids(this);

        float _grabbedAt = -1, _shovedAt = -99, _otherDownUntil, _otherBreath, _loud, _otherLoud;
        bool _otherCrushed;

        // What an owner does, as the server hears about it

        public void OtherArrives(Vector3 at, float yaw)
        {
            States[OtherId] = new EntityState { Position = at, Yaw = yaw };
            (_otherDownUntil, _otherBreath, _otherLoud, _otherCrushed) = (0, 0, 0, false);
        }

        // Crews: helping somebody up off the floor

        public const float HelpTakes = 1, HelpReach = 1.6f;

        /// <summary>Whether they could be helping this one up: a crewmate, down on the floor, and right there.</summary>
        public bool CanHelp(int robber)
        {
            if (Over || IsDown || robber == Acting || robber < 0 || robber >= Robbers.Count || Me.Crew == 0) return false;
            var them = Robbers[robber];
            return !them.Left && them.Outcome == Outcome.InProgress && them.Crew == Me.Crew && them.DownUntil > Time &&
                Vector3.Distance(States[Me.Id].Position, States[them.Id].Position) < HelpReach;
        }

        /// <summary>Which of the others in here are with this burglar, by the number their game knows them by. Only a game online uses this.</summary>
        public readonly HashSet<int> Mates = new HashSet<int>();

        /// <summary>The nearest crewmate on the floor close enough to help, by that number, or 0.</summary>
        public int MateDown()
        {
            int best = 0;
            float nearest = HelpReach - 0.1f; // the server measures it too, a moment later
            if (Over || IsDown) return 0;
            foreach (int mate in Mates)
            {
                if (!Has(EntityKind.Robber, mate)) continue;
                var them = States[Id(EntityKind.Robber, mate)];
                float far = Vector3.Distance(States[Me.Id].Position, them.Position);
                if ((them.State & (int)RobberFlags.Down) == 0 || (them.State & (int)RobberFlags.Absent) != 0 || far >= nearest) continue;
                (best, nearest) = (mate, far);
            }
            return best;
        }

        /// <summary>Tells the server they're helping, or that they've held it long enough. It's the one that gets them up.</summary>
        public void SayHelping(int mate, bool done) => Did?.Invoke((done ? "help " : "helping ") + mate);

        /// <summary>They've started holding the key over a crewmate.</summary>
        public bool StartHelping(int robber)
        {
            if (!CanHelp(robber)) return false;
            (Me.Helping, Me.HelpingSince) = (robber, Time);
            return true;
        }

        /// <summary>They held it long enough, and the crewmate's up.</summary>
        public bool TryHelpUp(int robber)
        {
            if (Me.Helping != robber || !CanHelp(robber) || Time - Me.HelpingSince < HelpTakes - 0.3f) return false;
            Robbers[robber].DownUntil = Time;
            States[Robbers[robber].Id].State &= ~(int)RobberFlags.Down;
            Me.Helping = -1;
            Write("A crewmate helped them up");
            return true;
        }

        /// <summary>How much of the usual time the police take when the owner gets out of a house with a crew in it and calls them. (Crews)</summary>
        public const float RanAndCalled = 0.5f;

        /// <summary>
        /// The owner came home to a crew, didn't take them on, and got out to call the police: they come a lot faster. Only a server
        /// keeping the time does this; games are told. (Crews)
        /// </summary>
        public void OtherRan()
        {
            if (Over || !OtherIn || Crowd < 2 || PoliceTake is not float take) return;
            CallIn(Time + take * RanAndCalled / Noise(Crowd));
            Write("The owner ran out and called the police");
        }

        /// <summary>The owner's in here and got to a phone. It takes this much of the usual time, however many are in on it, and whatever the alarm's up to.</summary>
        public void OtherCalled(float ofUsual, string said = "The owner called 911")
        {
            if (Over || PoliceTake is not float take) return;
            CallIn(Time + take * ofUsual / Noise(Crowd));
            Write(said);
        }

        public void OtherLeaves()
        {
            States[OtherId] = Gone;
            _grabbedAt = -1;
        }

        /// <summary>Where the owner is now. Their own traps go off under them. Returns what killed them, or null.</summary>
        public string MoveOther(Vector3 position, float yaw, float pitch, RobberFlags flags, float dt)
        {
            if (Over || !OtherIn) return null;
            var from = Other.Position;
            flags &= RobberFlags.Crouched | RobberFlags.Airborne | RobberFlags.Light;
            if (Time < _otherDownUntil) flags |= RobberFlags.Down | RobberFlags.Crouched;
            States[OtherId] = new EntityState { Position = position, Yaw = yaw, Pitch = pitch, State = (int)flags };
            _otherLoud = Math.Max(_otherLoud - 25 * dt, Loudness(Flat(position - from).Length() / Math.Max(dt, 0.001f), flags));

            bool grounded = (flags & RobberFlags.Airborne) == 0;
            if (grounded) Stand(position, owner: true);
            CrossWires(from, position, owner: true);
            for (int i = 0; i < House.Gears.Count; i++)
                if (House.Gears[i].Kind == GearKind.Sensor && Armed && StateOf(EntityKind.Gear, i) != FloorState.Cut && SeesMoving(House.Gears[i], from, position, flags, dt)) _sawUntil[i] = Time + LiveSeconds;
            Bump();

            if (_otherCrushed) return "Hit by a piano";
            if (position.Y < -2) return "Fell in the pit";
            for (int i = 0; i < House.ElectricFloors.Count && grounded; i++)
                if (StateOf(EntityKind.ElectricFloor, i) == 1 && IsOn(position, House.ElectricFloors[i], ElectricRim)) return "Electrocuted";
            _otherBreath = Math.Max(0, _otherBreath + (IsGasAt(position) ? dt : -2 * dt));
            return _otherBreath >= BreathSeconds ? "Gassed" : null;
        }

        bool OtherReaches(EntityKind kind, int index) =>
            !Over && OtherIn && !IsOtherDown && Has(kind, index) && (States[Id(kind, index)].Position - Other.Position - Vector3.UnitY * EyeHeight).Length() <= Reach + 0.3f;

        /// <summary>Owners have a key to everything.</summary>
        public bool OtherUsesDoor(int door)
        {
            if (!OtherReaches(EntityKind.Door, door) || Doors[door].Kind == EdgeKind.SlamDoor) return false;
            bool open = StateOf(EntityKind.Door, door) != DoorState.Open;
            Set(EntityKind.Door, door, open ? DoorState.Open : DoorState.Shut);
            Write((Doors[door].Kind == EdgeKind.FrontDoor ? "Front door " : "Door ") + (open ? "opened" : "closed"));
            return true;
        }

        public bool OtherFlips(int gear)
        {
            if (!OtherReaches(EntityKind.Gear, gear) || !House.Gears[gear].ByHand) return false;
            Flip(gear);
            return true;
        }

        /// <summary>The owner sets the panel to home or away. Set to home in time, it doesn't call anyone.</summary>
        public bool OtherSetsPanel(bool home)
        {
            if (Over || !OtherIn || IsOtherDown || !House.HasAlarmPanel || !Powered || (House.AlarmPanel - Other.Position - Vector3.UnitY * EyeHeight).Length() > Reach + 0.3f) return false;
            if (home && !HasCalled) CallOffAlarm();
            Disarmed = home;
            return true;
        }

        /// <summary>The owner gets hold of the burglar, and everything the burglar's carrying ends up on the floor.</summary>
        public bool OtherGrabs()
        {
            if (Over || !OtherIn || IsOtherDown || Grabbed || Undercover || Me.Customer || !Spotted || !AreClose(GrabReach + 0.4f) || Crowd > 1) return false;
            _grabbedAt = Time;
            var (feet, yaw) = (States[Me.Id].Position, States[Me.Id].Yaw);
            if (Held >= 0) Spill(Held, HouseLayout.Facing(yaw) * 0.8f, feet);
            Held = -1;
            int n = 0;
            for (int i = 0; i < House.Loot.Count; i++)
            {
                if (StateOf(EntityKind.Loot, i) != LootState.Pocketed) continue;
                Spill(i, HouseLayout.Facing(yaw + 70 + 55 * n) * (0.45f + 0.12f * (n % 3)), feet);
                n++;
            }
            return true;
        }

        // What a burglar does about it

        public bool CanShove =>
            !Over && !Proving && MayRob && OtherIn && OtherSeen && !IsDown && !IsOtherDown && !HasBothHandsFull && Time >= _shovedAt + ShoveRest &&
            (!Grabbed || Time >= _grabbedAt + HoldLeast) && AreClose(Grabbed ? LosesGrip + 0.4f : ShoveReach);

        /// <summary>From 0 to 1, how close a burglar who's been grabbed is to breaking loose.</summary>
        public float Struggle => Grabbed ? Math.Clamp((Time - _grabbedAt) / Math.Max(HoldLeast, _shovedAt + ShoveRest - _grabbedAt), 0, 1) : 0;

        /// <summary>How many burglars are in there. More than one, and the owner's not taking them on. (Step 3.3)</summary>
        /// <summary>A dog bit somebody, or somebody got shoved over. The police dig harder after that. (Crews)</summary>
        public bool SomebodyGotHurt => _shovedAt > -90 || Robbers.Any(r => r.TimesBitten > 0 || r.ShovedCops > 0);

        public int Crowd => Robbers.Count(r => !r.Left && !r.Customer && r.Outcome == Outcome.InProgress);

        public bool TryShove()
        {
            if (!CanShove) return false;
            TurnBurglar();
            (_shovedAt, _grabbedAt) = (Time, -1);
            _otherDownUntil = Time + DownSeconds;
            Me.CopThreat += ShoveThreat; // fighting back, which the police care about most (Step 3.3)
            States[OtherId].State |= (int)(RobberFlags.Down | RobberFlags.Crouched);
            BlowCover();
            Spotted = true; // it's a hard thing to miss
            if (HasClerk) ClerkCatchesOn("Somebody shoved the clerk");
            if (HasResident) ResidentCatchesOn("Somebody shoved the owner");
            Did?.Invoke("shove");
            return true;
        }

        // Who can see and hear whom

        /// <summary>Crouched in the dark with both hands free. The owner can't see them at all.</summary>
        public bool IsHidden => !Spotted && !(HasClerk && HasLight) && (MyFlags & RobberFlags.Crouched) != 0 && (MyFlags & (RobberFlags.Light | RobberFlags.Dead)) == 0 && !HasBothHandsFull && IsInShadow(States[Me.Id].Position);

        bool HasLight => Powered && !Enumerable.Range(0, House.Gears.Count).Any(i => House.Gears[i].Kind == GearKind.Blackout && StateOf(EntityKind.Gear, i) == 1);

        /// <summary>Away from working lights, the owner's headlamp, and windows with the day coming in.</summary>
        public bool IsInShadow(Vector3 feet)
        {
            var chest = feet + Vector3.UnitY * 0.6f;
            int story = HouseLayout.StoryOf(feet.Y);
            if (HasLight)
                foreach (var light in House.Lights)
                    if (HouseLayout.StoryOf(light.Y) == story && Flat(light - chest).Length() < LampReach && !Solid.Hides(light, chest)) return false;
            for (int i = 0; i < Appliances.Count && HasLight; i++)
                if (KindOf(i).IsLamp && IsRunning(i) && HouseLayout.StoryOf(Appliances[i].Position.Y) == story && Flat(Appliances[i].Position - chest).Length() < LampReach &&
                    !Solid.Hides(Appliances[i].Position + Vector3.UnitY * 1.8f, chest)) return false;
            for (int i = 0; i < House.Gears.Count && HasLight; i++)
            {
                var gear = House.Gears[i];
                if (!gear.IsLight || StateOf(EntityKind.Gear, i) != 1 || gear.Tile.Y != story) continue;
                var way = chest - gear.Lamp;
                if (Flat(way).Length() < gear.Lights && (!gear.OnlyAhead || Vector3.Dot(way, HouseLayout.Facing(gear.Yaw)) > 0) && !Solid.Hides(gear.Lamp, chest)) return false;
            }
            if (OtherIn && OtherSeen && (OtherFlags & RobberFlags.Light) != 0)
            {
                var eye = Other.Position + Vector3.UnitY * OtherEye;
                var way = chest - eye;
                float far = way.Length();
                if (far < 0.5f || far < BeamReach && Vector3.Dot(way / far, Facing(Other)) > BeamWidth && !Solid.Hides(eye, chest)) return false;
            }
            float hour = ((StartHour ?? 2) + Time * 24 / TownClock.DaySeconds) % 24;
            bool day = hour > 6 && hour < 18.5f;
            if (!House.IsInside(feet)) return !day && !(House.TryGetFrontDoor(out var door, out _) && Flat(door.Center - feet).Length() < PorchReach);
            if (!day) return true;
            foreach (var window in Windows)
                if (window.Y == story && Flat(window.Center - feet).Length() < LampReach && House.Rooms.Contains(window.Front) != House.Rooms.Contains(window.Back) &&
                    !(Front.CoveringOn(House, Front.NameOf(window)) is { } hung && Catalog.Find(hung.Id).IsShut) && !Solid.Hides(window.Center + Vector3.UnitY * 1.5f, chest)) return false;
            return true;
        }

        float OtherEye => (OtherFlags & RobberFlags.Crouched) != 0 ? 0.95f : EyeHeight;

        static Vector3 Facing(EntityState who)
        {
            float pitch = who.Pitch * MathF.PI / 180;
            return HouseLayout.Facing(who.Yaw) * MathF.Cos(pitch) - Vector3.UnitY * MathF.Sin(pitch);
        }

        /// <summary>Nothing solid between one person's eyes and some part of the other.</summary>
        bool HasClearView(EntityState from, EntityState to)
        {
            bool Low(EntityState who) => ((RobberFlags)who.State & RobberFlags.Crouched) != 0;
            var eye = from.Position + Vector3.UnitY * (Low(from) ? 0.95f : EyeHeight);
            foreach (float height in new[] { 1.6f, 1.1f, 0.5f })
                if (!Solid.Hides(eye, to.Position + Vector3.UnitY * height * (Low(to) ? 0.6f : 1))) return true;
            return false;
        }

        /// <summary>Whether the owner could see the burglar from where they are, if they looked the right way.</summary>
        public bool OwnerCanSee => OtherIn && !IsHidden && HasClearView(Other, States[Me.Id]);

        public bool BurglarCanSee => OtherIn && HasClearView(States[Me.Id], Other);

        /// <summary>Does the owner's noticing. True if they can see the burglar now.</summary>
        public bool Look()
        {
            if (!OwnerCanSee) return false;
            var way = States[Me.Id].Position + Vector3.UnitY - Other.Position - Vector3.UnitY * OtherEye;
            if (!IsOtherDown && Vector3.Dot(Vector3.Normalize(way), Facing(Other)) > 0.6f) Spotted = true;
            return true;
        }

        /// <summary>How far off footsteps can be heard, in meters.</summary>
        static float Loudness(float speed, RobberFlags flags) =>
            (flags & (RobberFlags.Airborne | RobberFlags.Down)) != 0 || speed < 0.3f ? 0 : (flags & RobberFlags.Crouched) != 0 ? 2.5f : speed > 3.2f ? 14 : 9;

        float Apart
        {
            get
            {
                var off = States[Me.Id].Position - Other.Position;
                return new Vector3(off.X, off.Y * 1.6f, off.Z).Length(); // floors muffle it
            }
        }

        public bool BurglarHears => OtherIn && Apart < Heard(_otherLoud);
        public bool OwnerHears => OtherIn && Apart < Heard(_loud);

        bool AreClose(float reach)
        {
            if (Me.Seat >= 0) return false; // the doors are shut
            var off = States[Me.Id].Position - Other.Position;
            return Flat(off).Length() < reach && Math.Abs(off.Y) < 1.2f && !Solid.Hides(States[Me.Id].Position + Vector3.UnitY, Other.Position + Vector3.UnitY, true, true);
        }

        /// <summary>Walking into somebody in the dark is one way to find them.</summary>
        void Bump()
        {
            if (!Spotted && !Me.Customer && OtherIn && !HasClerk && !HasResident && !IsAsleep(Other) && AreClose(BumpReach)) Spotted = true;
        }

        /// <summary>The part of each step that's about the two of them.</summary>
        void RunOther(float speed, float dt)
        {
            _loud = Math.Max(_loud - 25 * dt, Loudness(speed, MyFlags));
            if (!OtherIn) return;
            if (IsOtherDown && Time >= _otherDownUntil) States[OtherId].State &= ~(int)RobberFlags.Down;
            if (Grabbed && (IsOtherDown || !AreClose(LosesGrip))) _grabbedAt = -1;
            Bump();
        }

        // What a server says about the other one

        public void HearOther(EntityState? state, bool seen)
        {
            States[OtherId] = state ?? Gone;
            OtherSeen = seen;
            if (IsOtherDown) _otherDownUntil = Math.Max(_otherDownUntil, Time + 0.5f); // until the next time they're mentioned
        }

        /// <summary>The burglar's just gone, and the owner has the place to themselves.</summary>
        public void StopVisiting()
        {
            (Visiting, HandsOff) = (false, true);
            _grabbedAt = -1;
        }

        public void HearGrab(bool held)
        {
            if (held != Grabbed) _grabbedAt = held ? Time : -1;
        }

        public void HearDown(float seconds) => _downUntil = Time + seconds;

        /// <summary>Somebody else did something to part of the house, and it's news to this game.</summary>
        public void HearChange(EntityKind kind, int index, EntityState state)
        {
            if (!Has(kind, index)) return;
            int id = Id(kind, index);
            if (States[id].State != state.State) TheirDoing.Add(id);
            States[id] = state;
            if (kind == EntityKind.Appliance) _runsUntil[index] = Time + KindOf(index).RunsFor;
            else if (kind == EntityKind.Plate && (state.State & FloorState.On) != 0) _liveUntil[index] = Time + LiveSeconds;
            else if (kind == EntityKind.Tripwire && state.State == FloorState.On) _snappedUntil[index] = Time + LiveSeconds;
            else if (kind == EntityKind.Snare && state.State == FloorState.On) _snareUntil[index] = Time + DownSeconds;
            else if (kind == EntityKind.Gear && House.Gears[index].Kind == GearKind.Sensor && state.State == 1) _sawUntil[index] = Time + LiveSeconds;
        }

        /// <summary>The server's clock goes by the burglar's game, so an owner's has to keep up with it.</summary>
        public void HearTime(float time)
        {
            if (Math.Abs(time - Time) > 0.4f) Time = time;
        }

        // The owner's own game, asking

        public bool TrySetPanel(bool home)
        {
            if (!Visiting || Over || IsDown) return false;
            Disarmed = home;
            Did?.Invoke("panel " + (home ? 1 : 0));
            return true;
        }

        public bool CanGrab => Visiting && !Undercover && !Over && !IsDown && !Grabbed && OtherIn && OtherSeen && (OtherFlags & RobberFlags.Dead) == 0 && AreClose(GrabReach);

        /// <summary>The server decides whether that worked.</summary>
        public bool TryGrab()
        {
            if (!CanGrab) return false;
            Did?.Invoke("grab");
            return true;
        }
    }
}
