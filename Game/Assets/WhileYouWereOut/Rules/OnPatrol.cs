using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Police who happen to be passing during a break-in. They know nothing about it until they see it, and then they shout,
    /// radio it in, and come after whoever it was. Being out on the street isn't a crime. Being in somebody's house is, and so is carrying a TV over the lawn.
    /// </summary>
    public sealed partial class BreakIn
    {
        public const string CaughtInTheAct = "Caught in the act"; // before they gave chase, and still on old tapes

        const float SeesFor = 0.3f, ListensFor = 6; // seconds it takes to be sure, and that a noise is worth
        const float FarthestSeen = 24, SeenInBeam = 12, SeenInDark = 4, Indoors = 12, AtWork = 1.7f;
        const float SeenInside = 10; // through a window, however bright it is in there (Issue 23)

        Patrols _patrols;
        int _lot;
        readonly Dictionary<int, float> _late = new Dictionary<int, float>();
        readonly Dictionary<int, (float until, float toward)> _listens = new Dictionary<int, (float, float)>();
        readonly List<Officer> _officers = new List<Officer>();
        float _seenFor;

        /// <summary>The police on the street right now. There are none unless it's been said which lot this is.</summary>
        public IReadOnlyList<Officer> Officers => _officers;

        /// <summary>The one who saw it, once it's over.</summary>
        public Officer? CaughtBy { get; private set; }

        /// <summary>Puts this house on a street with police on it. The time comes from StartedAt.</summary>
        public void PutOnBeat(int lot, Patrols patrols) => (_lot, _patrols) = (lot, patrols);

        /// <summary>Out on the road, as the street really runs here, bends and all. Without a street, the straight bit out front. (Step 4)</summary>
        Func<Vector3, bool> OnTheRoad => _patrols == null ? null : p => Road.IsOnRoad(_lot, p.X, p.Z);

        /// <summary>A spot on the map, as it's measured in this house.</summary>
        Vector3 FromStreet(float x, float y, float z)
        {
            var at = Road.InLot(_lot, x, z);
            return new Vector3(at.X, y, at.Y);
        }

        float YawFromStreet(float yaw) => yaw - Road.Lot(_lot).yaw;
        float YawToStreet(float yaw) => yaw + Road.Lot(_lot).yaw;

        float LateBy(int officer) => _late.TryGetValue(officer, out float late) ? late : 0;

        /// <summary>How long each officer was held up here, for the street to carry on from once it's over. (Issue 13)</summary>
        public IReadOnlyDictionary<int, float> Lateness => _late;

        void RunPatrols(float dt)
        {
            if (_patrols == null || StartedAt is not { } started || Proving) return;
            _officers.Clear();
            foreach (var one in _patrols.At(started.AddSeconds(Time), LateBy))
            {
                var officer = one;
                if (Answering is { } a && a.Id == officer.Id && Time >= a.Leaves && !IsAfterThem(officer.Id)) continue; // they're the ones on their way
                if (IsAfterThem(officer.Id))
                {
                    // Off their round until they've lost them and walked back to it.
                    _late[officer.Id] = LateBy(officer.Id) + dt;
                    officer.Speed = 0;
                }
                else if (_listens.TryGetValue(officer.Id, out var heard) && Time < heard.until)
                {
                    _late[officer.Id] = LateBy(officer.Id) + dt; // the rest of the round waits
                    (officer.Yaw, officer.Speed, officer.Listening, officer.Doing) = (heard.toward, 0, true, "flashlight_aim");
                }
                else if (LetGoBy?.Id == officer.Id)
                {
                    // They stand there and let the dog do the running.
                    _late[officer.Id] = LateBy(officer.Id) + dt;
                    float toward = HouseLayout.YawOf(States[Me.Id].Position - FromStreet(officer.X, 0, officer.Z));
                    (officer.Yaw, officer.Speed, officer.Listening, officer.Doing) = (YawToStreet(toward), 0, true, "flashlight_aim");
                }
                _officers.Add(officer);
            }
            // Whoever's in there that they'd see, and not only whoever's moving.
            int by = -1, mover = Acting, spotted = -1;
            for (int r = 0; r < Robbers.Count && by < 0; r++)
            {
                if (!IsStill(r)) continue;
                Acting = r;
                if (IsCrime) by = _officers.FindIndex(o => !IsAfterThem(o.Id) && (LetGoBy?.Id != o.Id || LooseDogSleeps) && Sees(o));
                if (by >= 0) spotted = r;
            }
            Acting = mover;
            _seenFor = by < 0 ? 0 : _seenFor + dt;
            // Only whoever's keeping the time can say so. Anyone else hears it from them.
            if (by < 0 || _seenFor < SeesFor || PoliceTake == null) return;
            Acting = spotted;
            if (_officers[by].HasDog && LetGoBy == null) CopSetsDogOn(_officers[by]);
            else if (!BeatOut) // or there's one after them already
            {
                ComeAfter(_officers[by]);
                _copOn = _copAfter[Beat] = Acting; // it's this one they saw
                Write("A cop going by saw them and came after them");
                RadioItIn();
            }
            Acting = mover;
        }

        /// <summary>One who's out there comes after whoever's acting, with nothing to have seen. False if somebody's after them already.</summary>
        public bool SendAfter(Officer officer)
        {
            if (Over || Proving || PoliceTake == null || BeatOut) return false;
            ComeAfter(officer);
            _copOn = _copAfter[Beat] = Acting;
            Write("A cop out front came after them");
            RadioItIn();
            return true;
        }

        bool IsAfterThem(int officer) => BeatOut && ChasedBy?.Id == officer;

        /// <summary>A cop who's here already calls the rest of them, if nobody has.</summary>
        void RadioItIn()
        {
            if (PoliceTake is float take) CallIn(Time + take + _policeLate);
        }

        /// <summary>The server says that one of them saw it. It'll have been the nearest.</summary>
        void CatchOn()
        {
            if (Outcome == Outcome.Busted && CauseOfDeath == CaughtByDog) CaughtBy ??= LetGoBy;
            if (Outcome != Outcome.Busted || CauseOfDeath != CaughtInTheAct || CaughtBy != null || _officers.Count == 0) return;
            CaughtBy = _officers.OrderBy(o => Flat(FromStreet(o.X, 0, o.Z) - States[Me.Id].Position).Length()).First();
        }

        /// <summary>Anybody on the sidewalk would know what they were looking at.</summary>
        public bool IsCrime
        {
            get
            {
                var feet = States[Me.Id].Position;
                if (HasBothHandsFull || (MyFlags & RobberFlags.Swinging) != 0) return true;
                if ((MyFlags & RobberFlags.Airborne) != 0 && (MyFlags & RobberFlags.Crouched) != 0) return true; // halfway in a window
                if (Undercover && House.IsInside(feet)) return false; // somebody let them in
                // Out in the open with one of these, wherever they are. The crowbar's always out on a job, so that's only while it's swinging.
                if (!Undercover && !House.IsInside(feet) && Toolbelt.IsBurglars(Toolbelt.InHand(MyFlags)?.Id)) return true;
                if (House.IsInside(feet)) return !HasClerk || ClerkKnows || House.Business.IsForStaff(feet); // an open shop's just somebody shopping
                // Whatever's really in hand, since the torch and sledgehammer share flags with the saw. (Issue 34 gaps)
                string tool = Toolbelt.InHand(MyFlags)?.Id;
                if (tool is Toolbelt.Picks or Toolbelt.Sledge && Doors.Any(d => Flat(d.Center - feet).Length() < AtWork)) return true;
                if (tool == Toolbelt.Cutters && IsAtBox(feet)) return true;
                return tool is Toolbelt.Saw or Toolbelt.Torch && Walls.Any(w => Flat(w.Center - feet).Length() < AtWork);
            }
        }

        bool Sees(Officer officer)
        {
            var eye = FromStreet(officer.X, officer.Kind == PatrolKind.OnFoot ? EyeHeight : 1.25f, officer.Z);
            var feet = States[Me.Id].Position;
            var way = Flat(feet - eye);
            float far = way.Length(), ahead = far < 0.5f ? 1 : Vector3.Dot(way / far, HouseLayout.Facing(YawFromStreet(officer.Yaw)));
            if (ahead < 0.25f) return false;
            bool low = (MyFlags & RobberFlags.Crouched) != 0, dark = Patrols.IsDark((StartHour ?? 2) + Time * 24 / TownClock.DaySeconds);
            float reach = FarthestSeen;
            if ((MyFlags & RobberFlags.Light) == 0 && IsInShadow(feet))
                reach = (!dark ? Indoors : officer.Kind == PatrolKind.OnFoot && ahead > 0.86f ? SeenInBeam : SeenInDark) * (low ? 0.5f : 1);
            if (House.IsInside(feet)) reach = Math.Min(reach, SeenInside);
            reach *= Strength(Buff.Unseen, 1) * (Glittered ? GlitterSeen : 1); // after a slice of pizza, or a fake safe's glitter bomb
            if (far > reach * (1 - 0.35f * Rain)) return false;
            // Over the fence, the house next door is in the way.
            const float next = 2 * HouseLayout.Yard;
            float edge = eye.X < -next ? -next : eye.X > HouseLayout.LotSize + next ? HouseLayout.LotSize + next : float.NaN;
            if (!float.IsNaN(edge) && eye.Z + (feet.Z - eye.Z) * (edge - eye.X) / (feet.X - eye.X) > 0) return false;
            foreach (float height in new[] { 1.6f, 1.1f, 0.5f })
            {
                var part = feet + Vector3.UnitY * height * (low ? 0.6f : 1);
                if (!VanHides(eye, part) && !Solid.Hides(eye, part) && !Solid.IsCurtained(eye, part)) return true;
            }
            return false;
        }

        /// <summary>The burglar's own van is as good as a wall, from the other side of the road.</summary>
        bool VanHides(Vector3 from, Vector3 to)
        {
            for (int i = 1; i < 40; i++)
            {
                var p = Vector3.Lerp(from, to, i / 40f) - House.Van;
                if (Math.Abs(p.X) < 2.2f && Math.Abs(p.Z) < 0.95f && p.Y < 2.1f) return true;
            }
            return false;
        }

        /// <summary>A noise somebody on the street might turn around for.</summary>
        void PatrolsHear(float loud)
        {
            foreach (var officer in _officers)
            {
                var way = States[Me.Id].Position - FromStreet(officer.X, 0, officer.Z);
                if (Flat(way).Length() > Math.Min(loud * 1.5f, 32) * (1 - 0.5f * Rain)) continue;
                _listens[officer.Id] = (Time + ListensFor, YawToStreet(HouseLayout.YawOf(way)));
            }
        }
    }
}
