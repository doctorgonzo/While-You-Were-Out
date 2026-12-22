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
        const float Walk = 1.4f;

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
    }

    /// <summary>
    /// A shop with somebody in it. The alarm's off and anyone can walk in, as long as nobody sees them do anything they shouldn't. The
    /// clerk is the other person in here, where an owner would be. Nothing about them is left to chance, so that a server and a game
    /// come out the same.
    /// </summary>
    public sealed partial class BreakIn
    {
        const float ClerkRuns = 3.4f, ClerkTurns = 260, Dialing = 3, Patience = 1.5f, LooksFor = 3.5f;

        /// <summary>Somebody's at work in here.</summary>
        public bool HasClerk { get; private set; }

        /// <summary>The clerk knows what's going on.</summary>
        public bool ClerkKnows { get; private set; }

        /// <summary>On the phone to the police, who haven't picked up yet.</summary>
        public bool ClerkIsDialing => ClerkKnows && !_clerkCalled && _dialed > 0;

        bool _clerkCalled;
        float _shiftAt, _dialed, _suspicion, _looksUntil, _looksToward;
        int _behind;
        bool _leftPost;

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
            _crimeAt = Time;
            PatrolsHear(heard);
            DogHears(heard);
            ResidentHears(heard, States[Me.Id].Position);
            NeighborsHear(heard, States[Me.Id].Position);
            if (!HasClerk || ClerkKnows || Over || IsOtherDown) return;
            if (heard >= Uproar || ClerkSees) ClerkCatchesOn("The clerk saw somebody");
            else if (Apart < Heard(heard))
            {
                _looksUntil = Time + LooksFor;
                _looksToward = HouseLayout.YawOf(States[Me.Id].Position - Other.Position);
            }
        }

        /// <summary>Loud enough that there's no mistaking it, wherever they are.</summary>
        const float Uproar = 50;

        void ClerkCatchesOn(string how)
        {
            if (ClerkKnows) return;
            (ClerkKnows, Spotted) = (true, true);
            Write(how);
        }

        /// <summary>Money's missing from the register, or the register is.</summary>
        bool RegisterWasRobbed()
        {
            for (int i = 0; i < House.Loot.Count; i++)
                if (House.Loot[i].Id == "till_cash" && StateOf(EntityKind.Loot, i) != LootState.InSafe || House.Loot[i].Id == "cash_register" && StateOf(EntityKind.Loot, i) != LootState.Loose) return true;
            return false;
        }

        bool LooksLikeTrouble => HasBothHandsFull || (MyFlags & RobberFlags.Swinging) != 0;

        void RunClerk(float dt)
        {
            if (!HasClerk) return;
            var shop = House.Business;
            ref var clerk = ref States[OtherId];
            if (IsOtherDown)
            {
                _dialed = 0; // they dropped the phone
                return;
            }
            if (!ClerkKnows && ClerkSees)
            {
                bool odd = shop.IsForStaff(States[Me.Id].Position) || (MyFlags & (RobberFlags.Saw | RobberFlags.Picks)) != 0 && House.IsInside(States[Me.Id].Position);
                _suspicion = odd ? _suspicion + dt : Math.Max(0, _suspicion - dt);
                if (LooksLikeTrouble || _suspicion > Patience) ClerkCatchesOn("The clerk saw somebody");
            }

            float yaw = clerk.Yaw;
            if (_leftPost && HasLight && !ClerkKnows && clerk.Position == shop.Shift.Path[0]) (_leftPost, _shiftAt) = (false, 0); // back to work, and a shift starts at the register
            if (ClerkKnows || !HasLight || _leftPost)
            {
                // Back to the register. In the dark they get a flashlight out, and on the phone they keep an eye on whoever it is.
                _leftPost = true;
                var post = shop.Shift.Path[_behind];
                var way = post - clerk.Position;
                float step = ClerkRuns * dt;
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
                    else if (!ClerkKnows) yaw = shop.Faces + 75 * MathF.Sin(Time * 0.9f);
                    else
                    {
                        yaw = HouseLayout.YawOf(States[Me.Id].Position - clerk.Position);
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
            if (!ClerkKnows && _behind == 0 && Flat(clerk.Position - shop.Shift.Path[0]).Length() < 0.3f && HasLight && RegisterWasRobbed()) ClerkCatchesOn("The clerk found the register empty");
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
