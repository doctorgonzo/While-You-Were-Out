using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// One shop for everybody in it: whoever's buying something, whoever's robbing it, whoever owns it, and the police. Everybody comes in as
    /// a customer, and nothing in there hurts a customer or is after them. The first thing they do that nobody does in a shop makes them a
    /// burglar. A crewmate who was only visiting when somebody broke in is the same. (docs/plan-seamless.md, step 1)
    /// </summary>
    public sealed partial class BreakIn
    {
        /// <summary>How many are robbing the place, or trying to get away from it.</summary>
        public int Burglars => Robbers.Count(r => !r.Left && !r.Customer);

        /// <summary>Somebody's robbed it, or tried to, since it was last a day like any other.</summary>
        public bool Robbed { get; private set; }

        /// <summary>The server says there's no room for another burglar. A game only knows about its own.</summary>
        public bool ToldFull;

        /// <summary>Four of them are robbing it already.</summary>
        public bool IsFull => ToldFull || Burglars >= MostRobbers;

        /// <summary>Whether they could do any of what a burglar does. Anybody who's robbing it already can.</summary>
        public bool MayRob => !Me.Customer || Me.Barred == null && !IsFull;

        /// <summary>What to tell somebody who can't, or null.</summary>
        public string WhyNotRob => MayRob ? null : Me.Barred ?? "It's crowded enough in there.";

        /// <summary>Whether somebody in a tape or on a screen is only a customer.</summary>
        public bool IsCustomer(int entity)
        {
            foreach (var r in Robbers)
                if (r.Id == entity && !r.Left) return r.Customer;
            return false;
        }

        /// <summary>That's them done shopping. True if they were till now.</summary>
        bool TurnBurglar()
        {
            if (!Me.Customer) return false;
            (Me.Customer, Me.TurnedAt, Me.Suspicion, Robbed) = (false, Time, 0, true);
            return true;
        }

        /// <summary>The first one in came as a customer. Said before anything's happened.</summary>
        public void ComeAsCustomer(string barred = null, bool key = false, bool onFoot = false)
        {
            (Me.Customer, Me.Barred, Me.HasKey, Me.OnFoot) = (true, barred, key, onFoot);
            if (Robbers.Count == 1) Robbed = false;
        }

        /// <summary>The first one in came to rob it.</summary>
        public void ComeToRob() => Robbed = true;

        /// <summary>The server's word on whether they're a customer, when it's not what their game thought.</summary>
        public void HearCustomer(bool customer)
        {
            if (customer) Me.Customer = true;
            else TurnBurglar();
        }

        /// <summary>Their game puts them there, since a customer who walks into a pit is lifted out of it.</summary>
        public Action<Vector3> PutBack;

        void KeepOnTheirFeet(Vector3 at, bool grounded)
        {
            if (at.Y < -1)
            {
                Did?.Invoke("firm"); // so the server lifts them out in the same place
                var safe = Me.Firm ?? House.Start;
                States[Me.Id].Position = safe;
                PutBack?.Invoke(safe);
            }
            else if (grounded && at.Y > -0.3f && !(TryGetHole(Tile.At(at), out _, out _) && !HasFloor(Tile.At(at), true))) Me.Firm = at;
        }

        /// <summary>Does something for everybody who's robbing it, with each of them as Me.</summary>
        void ForEachBurglar(Action what)
        {
            int was = Acting;
            for (int r = 0; r < Robbers.Count; r++)
            {
                if (!IsStill(r)) continue;
                Acting = r;
                what();
            }
            Acting = was;
        }

        // The clerk. The server has one, and everybody's game is told about it, or they'd each have their own.

        /// <summary>They'll take your money. Not in the middle of a robbery, and not from the floor.</summary>
        public bool ClerkServes => HasClerk && !ClerkKnows && !IsOtherDown;

        /// <summary>The server says where they are and what they're up to, so this game doesn't make it up.</summary>
        public bool ClerkIsTold => PoliceTake == null && Time < _clerkToldAt + ToldFor;

        float _clerkToldAt = float.MinValue;
        EntityState _clerkTold;

        /// <summary>What everybody's game needs to know about them, or that nobody's working.</summary>
        public string ClerkText => !HasClerk ? "keeper gone"
            : FormattableString.Invariant($"keeper {(ClerkKnows ? 1 : 0)} {(_clerkCalled ? 1 : 0)} {_dialed:0.#} {(ClerkIsOnPhone ? 1 : 0)} ") + StateText.Write(Other);

        public void HearClerk(string[] words)
        {
            if (words.Length < 2) return;
            _clerkToldAt = Time;
            if (words[1] == "gone")
            {
                if (HasClerk) States[OtherId] = Gone;
                HasClerk = false;
                return;
            }
            var now = StateText.Read(words, 5);
            if (!HasClerk)
            {
                HasClerk = true;
                _homeLegs ??= new DogLegs(this, WaysAround());
                States[OtherId] = now;
            }
            (ClerkKnows, _clerkCalled, _dialed) = (words[1] == "1", words[2] == "1", float.Parse(words[3], CultureInfo.InvariantCulture));
            _pickedUp = words[4] == "1";
            (_leftPost, _behind, _clerkTold) = (true, 0, now);
            if ((now.Position - Other.Position).Length() > 1.5f) States[OtherId] = now;
            States[OtherId].State = now.State;
        }

        /// <summary>Toward where the server had them, no faster than anybody walks.</summary>
        void FollowTold(ref EntityState clerk, float dt)
        {
            var way = _clerkTold.Position - clerk.Position;
            float far = way.Length(), step = (ClerkKnows ? ClerkRuns : InTheDark) * 1.2f * dt;
            clerk.Position = far <= step ? _clerkTold.Position : clerk.Position + way / far * step;
            float turn = ((_clerkTold.Yaw - clerk.Yaw) % 360 + 540) % 360 - 180;
            clerk.Yaw += Math.Clamp(turn, -ClerkTurns * dt, ClerkTurns * dt);
            _darkFor = Powered ? 0 : _darkFor + dt;
            _cantFix &= !Powered;
            TalkAboutThePower(ClerkIsWanted && !ClerkKnows);
        }

        /// <summary>Nobody in there could see somebody standing here.</summary>
        bool IsUnseen(Vector3 at) => Robbers.All(r => r.Left || !HasClearView(States[r.Id], new EntityState { Position = at }));

        float _hoursAt;

        /// <summary>
        /// Somebody can be in there past closing, or before it opens. The clerk goes home once there's nobody looking, and it's the same when
        /// they come in. Only the server says so.
        /// </summary>
        void RunHours()
        {
            if (PoliceTake == null || Proving || Time < _hoursAt || House.Business is not { Shift: not null } shop || StartHour == null) return;
            _hoursAt = Time + 1;
            if (Burglars > 0 || StillGoing) return;
            bool open = shop.IsOpenAt(HourNow);
            if (HasClerk && !open && !ClerkKnows && !IsOtherDown && IsUnseen(Other.Position))
            {
                HasClerk = false;
                States[OtherId] = Gone;
            }
            else if (!HasClerk && open && !OtherIn)
            {
                float work = ShiftTime(HourNow);
                var (at, yaw, behind) = shop.Shift.At(work);
                if (!IsUnseen(at)) return;
                (HasClerk, _shiftAt, _behind, _leftPost, _offPath, ClerkKnows, _clerkCalled, _dialed) = (true, work, behind, false, false, false, false, 0);
                States[OtherId] = new EntityState { Position = at, Yaw = yaw };
                _homeLegs ??= new DogLegs(this, WaysAround());
            }
        }

        // After a robbery, with customers still in there

        const float CalmsAfter = 30;

        /// <summary>The till's been empty since the last one, and they know.</summary>
        bool _knowsRegister;
        float _quietSince = -1;

        /// <summary>How many times it's gone back to being a day like any other.</summary>
        public int TimesCalmed { get; private set; }

        /// <summary>
        /// Whoever robbed it is long gone, and so are the police, but there's still somebody in there buying milk. So it's a day like any
        /// other again. Only the server decides. True when it's just happened.
        /// </summary>
        public bool TryCalm()
        {
            if (!Robbed && AlarmAt < 0 && !PoliceGaveUp || Burglars > 0 || StillGoing || Empty)
            {
                _quietSince = -1;
                return false;
            }
            if (_quietSince < 0) _quietSince = Time;
            if (Time < _quietSince + CalmsAfter) return false;
            Calm();
            return true;
        }

        /// <summary>Everything about the last robbery is over, but for what it left broken and missing.</summary>
        public void Calm()
        {
            TimesCalmed++;
            _quietSince = -1;
            _knowsRegister = HasClerk && RegisterWasRobbed();
            (Robbed, ClerkKnows, _clerkCalled, _dialed, _shovedAt) = (false, false, false, 0, -99);
            (AlarmAt, PoliceAt, _quietAt, _radioed) = (-1, float.MaxValue, -1, false);
            (_calledFor, _askedAt, _sent, _pulledOff, Answering, _policeLate) = (float.MaxValue, -1, false, false, null, 0);
            (_copsAt, PoliceGaveUp, CopsOnTo, CalledAway, CopsSent, CarsTaken) = (-1, false, false, false, Responders, 0);
            (_lookedAll, _moreAt, _calledMore, ChasedBy, LetGoBy, _seenFor) = (false, -1, false, null, null, 0);
            _searched.Clear();
            for (int i = 0; i < MostCops; i++)
            {
                (CopThinks[i], Cops[i]) = (i == Beat ? CopMind.Gone : CopMind.Waiting, default);
                (_copDoor[i], _copRoom[i], _copTrap[i], _copAfter[i]) = (-1, -1, -1, -1);
                (_copHolds[i], _copDetour[i], _copAtVan[i], _copBusyUntil[i], _copTold[i]) = (0, 0, 0, 0, false);
            }
            foreach (var n in _neighbors) (n.Called, n.CallsAt, n.Worry, n.Sure) = (false, -1, 0, 0);
        }
    }
}
