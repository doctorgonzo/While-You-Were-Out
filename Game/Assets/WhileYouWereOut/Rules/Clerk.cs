using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What somebody behind the counter does all day: so long here, so long there, and around again. It goes by the town clock, so it
    /// can be watched through the window and learned, and it's the same for everyone.
    /// </summary>
    public sealed class Shift
    {
        internal const float Walk = 1.4f;

        /// <summary>Where they go, as one path. It starts at the register, which is also where the phone is.</summary>
        public readonly Vector3[] Path;

        readonly List<(int from, int to, float yaw, float start, float length)> _legs = new List<(int, int, float, float, float)>();
        readonly float _around;

        public Shift(Vector3[] path, params (int at, float yaw, float seconds)[] jobs)
        {
            Path = path;
            for (int i = 0; i < jobs.Length; i++)
            {
                var (at, yaw, seconds) = jobs[i];
                _legs.Add((at, at, yaw, _around, seconds));
                _around += seconds;
                for (int next = jobs[(i + 1) % jobs.Length].at; at != next;)
                {
                    int to = at + Math.Sign(next - at);
                    var way = path[to] - path[at];
                    _legs.Add((at, to, HouseLayout.YawOf(way), _around, way.Length() / Walk));
                    _around += way.Length() / Walk;
                    at = to;
                }
            }
        }

        /// <summary>Where they are at this time, and the last place on the path between there and the register.</summary>
        public (Vector3 at, float yaw, int behind) At(float time)
        {
            time = (time % _around + _around) % _around;
            var leg = _legs.Last(l => l.start <= time);
            float along = leg.from == leg.to ? 0 : Math.Clamp((time - leg.start) / leg.length, 0, 1);
            return (Vector3.Lerp(Path[leg.from], Path[leg.to], along), leg.yaw, Math.Min(leg.from, leg.to));
        }

        /// <summary>How far along the path they are from the register at this time, in meters.</summary>
        public float Along(float time)
        {
            var (at, _, behind) = At(time);
            float far = (at - Path[behind]).Length();
            for (int i = 0; i < behind; i++) far += (Path[i + 1] - Path[i]).Length();
            return far;
        }

        /// <summary>The place that far along it, and which way it goes from there, away from the register.</summary>
        public (Vector3 at, float yaw) Place(float along)
        {
            for (int i = 0; i + 1 < Path.Length; i++)
            {
                var way = Path[i + 1] - Path[i];
                if (along <= way.Length() || i + 2 == Path.Length) return (Path[i] + way * Math.Clamp(along / way.Length(), 0, 1), HouseLayout.YawOf(way));
                along -= way.Length();
            }
            return (Path[0], 0);
        }

        /// <summary>Seconds from when the phone starts to ring until they've picked it up, if it starts at this time.</summary>
        public float Answers(float time) => Phones.Notices + Along(time) / Walk;
    }

    /// <summary>
    /// A clerk seen from the street, who leaves off work to answer the phone and goes back to it after. They keep to the path, so they
    /// never walk through a shelf. (0.8.11)
    /// </summary>
    public sealed class ClerkOnCall
    {
        bool _away;
        float _along, _notice;

        /// <summary>They've got it to their ear.</summary>
        public bool Talking { get; private set; }

        /// <summary>Where they are now, or null if it's shut. The phone's ringing in there or they're on it, for as long as it's wanted.</summary>
        public EntityState? Run(Business shop, float hour, bool ringing, bool onIt, float dt)
        {
            Talking = false;
            if (BreakIn.ClerkAt(shop, hour) is not { } usual)
            {
                _away = false;
                return null;
            }
            bool wanted = ringing || onIt;
            if (!_away && !wanted) return usual;
            float work = shop.Shift.Along(BreakIn.ShiftTime(hour));
            if (!_away) (_away, _along, _notice) = (true, onIt ? 0 : work, onIt ? 0 : Phones.Notices); // already on it when we got here
            if (wanted && (_notice -= dt) > 0) return new EntityState { Position = shop.Shift.Place(_along).at, Yaw = usual.Yaw };
            float to = wanted ? 0 : work, step = Shift.Walk * (wanted ? 1 : 1.3f) * dt, off = to - _along;
            if (Math.Abs(off) <= step)
            {
                _along = to;
                if (wanted)
                {
                    Talking = onIt;
                    return new EntityState { Position = shop.Shift.Path[0], Yaw = shop.Faces };
                }
                _away = false;
                return usual;
            }
            _along += Math.Sign(off) * step;
            var (at, yaw) = shop.Shift.Place(_along);
            return new EntityState { Position = at, Yaw = off > 0 ? yaw : yaw + 180 };
        }
    }

    /// <summary>
    /// A shop with somebody in it. The alarm's off and anyone can walk in, as long as nobody sees them do anything they shouldn't. The
    /// clerk is the other person in here, where an owner would be. Nothing about them is left to chance, so that a server and a game
    /// come out the same.
    /// </summary>
    public sealed partial class BreakIn
    {
        const float ClerkRuns = 3.4f, ClerkTurns = 260, Dialing = 3, Patience = 1.5f, LooksFor = 3.5f, Startled = 2, InTheDark = 1.8f;

        /// <summary>Somebody's at work in here.</summary>
        public bool HasClerk { get; private set; }

        /// <summary>The clerk knows what's going on.</summary>
        public bool ClerkKnows { get; private set; }

        /// <summary>In an open shop, and nothing's happened in there that anybody would call a robbery.</summary>
        public bool NeverRobbed => HasClerk && !ClerkKnows && !IsOtherDown && _crimeAt < 0 && AlarmAt < 0 && !HasCalled && !CopsAbout && !Me.CopsKnow && Me.Took.Count == 0;

        /// <summary>Somebody in a shop like anybody else, who could just walk out.</summary>
        public bool IsOnlyShopping => Me.Customer || NeverRobbed && !IsCrime;

        /// <summary>On the phone to the police, who haven't picked up yet.</summary>
        public bool ClerkIsDialing => ClerkKnows && !_clerkCalled && _dialed > 0;

        bool _clerkCalled;
        float _shiftAt, _dialed, _looksUntil, _looksToward;
        int _behind;
        bool _leftPost, _offPath, _cantFix;
        float _darkFor;

        /// <summary>The last thing the clerk had to say about the power, or null once it's old news. They keep it to themselves on the phone, and during a robbery.</summary>
        public string ClerkSays { get; private set; }

        /// <summary>Seconds in the dark before they ask who did that, and before they say they're off to fix it, which is after they've finished asking.</summary>
        const float Asks = 0.5f, SaysTheyllFixIt = 3.2f;

        void TalkAboutThePower(bool phone)
        {
            if (ClerkKnows || phone) ClerkSays = null;
            else if (Powered) ClerkSays = ClerkSays == null ? null : "clerk_lights_back";
            else if (_darkFor > SaysTheyllFixIt && !_cantFix) ClerkSays = "clerk_breaker";
            else if (_darkFor > Asks && ClerkSays != "clerk_breaker") ClerkSays = "clerk_dark";
        }
        readonly List<(int door, int was)> _clerkOpened = new List<(int, int)>();

        /// <summary>The clerk's phone is ringing, or they're on it, and it's down to the server whether it is.</summary>
        public bool ClerkIsWanted => HasClerk && Time < _ringsTill;

        /// <summary>They've got it to their ear.</summary>
        public bool ClerkIsOnPhone => ClerkIsWanted && _pickedUp && !ClerkKnows && !IsOtherDown;

        /// <summary>
        /// The shop's phone is ringing, or somebody's on it. True once the clerk's at it, false while they're on their way, and null if
        /// they've got something else on their mind. Asked again every so often for as long as it goes on.
        /// </summary>
        public bool? ClerkPhone()
        {
            if (!HasClerk || ClerkKnows || IsOtherDown || Over) return null;
            _ringsTill = Time + 2;
            return _pickedUp;
        }

        /// <summary>For the burglar's game, which only knows what it's told.</summary>
        public void HearClerkPhone(bool wanted) => _ringsTill = wanted ? float.MaxValue : -1;

        /// <summary>They were on the phone already when somebody walked in.</summary>
        public void ClerkWasOnPhone()
        {
            if (!HasClerk) return;
            (_behind, _leftPost, _pickedUp, _ringsTill) = (0, true, true, Time + 5);
            States[OtherId] = new EntityState { Position = House.Business.Shift.Path[0], Yaw = House.Business.Faces };
        }

        public static float ShiftTime(float hour) => hour / 24 * TownClock.DaySeconds;

        /// <summary>Puts somebody behind the counter, if this is a shop and it's open when the break-in starts.</summary>
        public void StartShift()
        {
            if (House.Business is not { } shop || Proving && !Shopping || StartHour is not float hour || !shop.IsOpenAt(hour) || shop.Shift == null) return;
            HasClerk = true;
            _shiftAt = ShiftTime(hour);
            var (at, yaw, behind) = shop.Shift.At(_shiftAt);
            _behind = behind;
            States[OtherId] = new EntityState { Position = at, Yaw = yaw };
            _homeLegs = new DogLegs(this, WaysAround());
        }

        /// <summary>Where they'd be if nothing was the matter, for anyone looking in from the street. Null if it's shut.</summary>
        public static EntityState? ClerkAt(Business shop, float hour)
        {
            if (!shop.IsOpenAt(hour) || shop.Shift == null) return null;
            var (at, yaw, _) = shop.Shift.At(ShiftTime(hour));
            return new EntityState { Position = at, Yaw = yaw };
        }

        /// <summary>The clerk could pick them out of a lineup. Crouching in a corner only works once the lights are out.</summary>
        public bool ClerkSees
        {
            get
            {
                if (!HasClerk || IsOtherDown || IsHidden) return false;
                var way = Flat(States[Me.Id].Position - Other.Position);
                return (way.Length() < 0.5f || Vector3.Dot(Vector3.Normalize(way), HouseLayout.Facing(Other.Yaw)) > 0.45f) && HasClearView(Other, States[Me.Id]);
            }
        }

        /// <summary>Something nobody does in a shop. If it wasn't seen it might still be heard, this many meters off.</summary>
        void Crime(float heard)
        {
            if (Guest) return;
            TurnBurglar();
            _crimeAt = Time;
            PatrolsHear(heard);
            DogHears(heard);
            ResidentHears(heard, States[Me.Id].Position);
            NeighborsHear(heard, States[Me.Id].Position);
            if (!HasClerk || ClerkKnows || Over || IsOtherDown || ClerkIsTold) return;
            if (heard >= Uproar || ClerkSees) ClerkCatchesOn("The clerk saw somebody");
            else if (Apart < Heard(heard))
            {
                _looksUntil = Time + LooksFor;
                _looksToward = HouseLayout.YawOf(States[Me.Id].Position - Other.Position);
            }
        }

        /// <summary>Loud enough that there's no mistaking it, wherever they are.</summary>
        const float Uproar = 50;

        /// <summary>Theirs is whether it was whoever's acting right now that they caught at it.</summary>
        void ClerkCatchesOn(string how, bool theirs = true)
        {
            if (ClerkKnows) return;
            if (theirs) TurnBurglar();
            ClerkKnows = true;
            if (!Me.Customer) (Spotted, _clerkOn) = (true, Acting);
            Write(how);
        }

        int _clerkOn; // who they caught, as a place in Robbers

        /// <summary>What the clerk makes of whoever's acting. Everybody in there gets looked at, by their own clock.</summary>
        void ClerkNotices(float dt)
        {
            if (!HasClerk || ClerkKnows || IsOtherDown || ClerkIsTold || Over || !MayRob) return;
            if (!ClerkSees) return;
            var me = States[Me.Id].Position;
            bool odd = House.Business.IsForStaff(me) || (MyFlags & (RobberFlags.Saw | RobberFlags.Picks)) != 0 && House.IsInside(me);
            Me.Suspicion = odd ? Me.Suspicion + dt : Math.Max(0, Me.Suspicion - dt);
            if (LooksLikeTrouble || Me.Suspicion > Patience) ClerkCatchesOn("The clerk saw somebody");
        }

        /// <summary>Money's missing from the register, or the register is.</summary>
        bool RegisterWasRobbed()
        {
            for (int i = 0; i < House.Loot.Count; i++)
                if (House.Loot[i].Id == "till_cash" && StateOf(EntityKind.Loot, i) != LootState.InSafe || House.Loot[i].Id == "cash_register" && StateOf(EntityKind.Loot, i) != LootState.Loose) return true;
            return false;
        }

        bool LooksLikeTrouble => HasBothHandsFull || (MyFlags & RobberFlags.Swinging) != 0;

        /// <summary>It's only the owner in there, so it's a day like any other. (Issue 72)</summary>
        void ClerkCarriesOn(float dt)
        {
            if (!HasClerk) return;
            ref var clerk = ref States[OtherId];
            _shiftAt += dt;
            float yaw;
            (clerk.Position, yaw, _behind) = House.Business.Shift.At(_shiftAt);
            float turn = ((yaw - clerk.Yaw) % 360 + 540) % 360 - 180;
            clerk.Yaw += Math.Clamp(turn, -ClerkTurns * dt, ClerkTurns * dt);
        }

        void RunClerk(float dt)
        {
            if (!HasClerk) return;
            var shop = House.Business;
            ref var clerk = ref States[OtherId];
            if (IsOtherDown)
            {
                (_dialed, ClerkSays) = (0, null); // they dropped the phone
                return;
            }
            if (ClerkIsTold)
            {
                FollowTold(ref clerk, dt);
                return;
            }

            float yaw = clerk.Yaw;
            bool phone = ClerkIsWanted && !ClerkKnows;
            _pickedUp &= phone;
            if (_leftPost && !phone && HasLight && !ClerkKnows && clerk.Position == shop.Shift.Path[0]) (_leftPost, _shiftAt) = (false, 0); // back to work, and a shift starts at the register
            _darkFor = Powered ? 0 : _darkFor + dt;
            _cantFix &= !Powered;
            TalkAboutThePower(phone);
            bool fixes = _darkFor > Startled && !_cantFix && !ClerkKnows && !phone;
            ShutBehindClerk(clerk.Position);
            if (fixes || _offPath)
            {
                (_leftPost, _dialed) = (true, 0);
                if (fixes) SeeToThePower(ref clerk, dt);
                else if (ClerkWalks(ref clerk, shop.Shift.Path[_behind], ClerkKnows ? ClerkRuns : InTheDark, dt)) _offPath = false;
                yaw = clerk.Yaw;
            }
            else if (ClerkKnows || !HasLight || _leftPost || phone)
            {
                // Back to the register. In the dark they get a flashlight out, and on the phone they keep an eye on whoever it is.
                _leftPost = true;
                var post = shop.Shift.Path[_behind];
                var way = post - clerk.Position;
                float step = (ClerkKnows || !HasLight ? ClerkRuns : Shift.Walk) * dt; // nobody runs to a phone
                if (way.Length() > step)
                {
                    clerk.Position += Vector3.Normalize(way) * step;
                    yaw = HouseLayout.YawOf(way);
                    _dialed = 0;
                }
                else
                {
                    clerk.Position = post;
                    if (_behind > 0) _behind--;
                    else if (phone)
                    {
                        // They look straight ahead while they're on it, unless they hear something.
                        _pickedUp = true;
                        yaw = Time < _looksUntil ? _looksToward : shop.Faces;
                    }
                    else if (!ClerkKnows) yaw = shop.Faces + 75 * MathF.Sin(Time * 0.9f);
                    else
                    {
                        // Whoever they caught, for as long as they're there, and then whoever else is robbing the place.
                        int on = IsStill(_clerkOn) ? _clerkOn : Enumerable.Range(0, Robbers.Count).Where(IsStill).DefaultIfEmpty(Acting).First();
                        yaw = HouseLayout.YawOf(States[Robbers[on].Id].Position - clerk.Position);
                        if (!_clerkCalled && (_dialed += dt) >= Dialing) ClerkCalls();
                    }
                }
            }
            else if (Time < _looksUntil) yaw = _looksToward;
            else
            {
                _shiftAt += dt;
                (clerk.Position, yaw, _behind) = shop.Shift.At(_shiftAt);
            }
            float turn = ((yaw - clerk.Yaw) % 360 + 540) % 360 - 180;
            clerk.Yaw += Math.Clamp(turn, -ClerkTurns * dt, ClerkTurns * dt);
            clerk.State = HasLight ? 0 : (int)RobberFlags.Light;
            if (!ClerkKnows && _behind == 0 && Flat(clerk.Position - shop.Shift.Path[0]).Length() < 0.3f && HasLight && !_knowsRegister && RegisterWasRobbed()) ClerkCatchesOn("The clerk found the register empty", theirs: false);
        }

        /// <summary>Off to the breaker box to turn the power back on, wherever it is, and whoever's back there. (Issue 42)</summary>
        void SeeToThePower(ref EntityState clerk, float dt)
        {
            _offPath = true;
            var box = States[Id(EntityKind.Gear, _breaker)].Position;
            bool there = ClerkWalks(ref clerk, House.Gears[_breaker].Tile.Center, InTheDark, dt);
            if (Flat(box - clerk.Position).Length() < 1.2f && Math.Abs(box.Y - clerk.Position.Y) < 2.2f && !Solid.Hides(clerk.Position + Vector3.UnitY, new Vector3(box.X, clerk.Position.Y + 1, box.Z), true, true))
            {
                clerk.Yaw = HouseLayout.YawOf(box - clerk.Position);
                // A burglar's game hears it from the server, or the two could each have it the other way around.
                if (PoliceTake == null && !Shopping) return;
                Flip(_breaker);
                ResidentDid.Add(Id(EntityKind.Gear, _breaker));
            }
            else if (there) _cantFix = true; // it's somewhere they can't get to
        }

        /// <summary>Off the path they work along, so they have to find the way, and open what's shut. True once they're as near as they can get.</summary>
        bool ClerkWalks(ref EntityState clerk, Vector3 goal, float speed, float dt)
        {
            if (Time < _doorTill) return false;
            if (_homeDoor >= 0)
            {
                _clerkOpened.Add((_homeDoor, StateOf(EntityKind.Door, _homeDoor)));
                Set(EntityKind.Door, _homeDoor, DoorState.Open);
                ResidentDid.Add(Id(EntityKind.Door, _homeDoor));
                _homeDoor = -1;
                _homeLegs.Forget();
            }
            return Walk(ref clerk, goal, speed, dt, 0.05f);
        }

        /// <summary>They leave the doors how they found them, once nobody's in the way.</summary>
        void ShutBehindClerk(Vector3 clerk)
        {
            for (int i = _clerkOpened.Count - 1; i >= 0; i--)
            {
                var (door, was) = _clerkOpened[i];
                var at = Doors[door].Center;
                if (Flat(at - clerk).Length() < 1.3f || Robbers.Any(r => !r.Left && Flat(at - States[r.Id].Position).Length() < 1.2f)) continue;
                _clerkOpened.RemoveAt(i);
                if (StateOf(EntityKind.Door, door) != DoorState.Open) continue;
                Set(EntityKind.Door, door, was);
                ResidentDid.Add(Id(EntityKind.Door, door));
            }
        }

        /// <summary>No panel to count down, and no power to cut. Somebody's telling them all about it.</summary>
        void ClerkCalls()
        {
            _clerkCalled = true;
            Write("The clerk called the police");
            if (PoliceTake is not float take || AlarmAt >= 0) return;
            AlarmAt = Time;
            CallIn(Time + take + _policeLate);
        }
    }
}
