using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The owner's half of a break-in they've walked in on. Their game reports what they do, the same way the burglar's does.
    /// Each of the two only gets told about the other what they could see or hear for themselves.
    /// </summary>
    public sealed partial class Referee
    {
        const float SavedTime = 1.5f, PlateNews = 1, JumpHeight = 1.3f, JumpTime = 1.2f;

        readonly SortedSet<int> _ownersDoing = new SortedSet<int>(); // what the burglar hasn't heard about yet
        EntityState?[] _toldOwner;
        (float, float?) _toldOwnerAlarm;
        (bool held, bool spotted, bool disarmed, string owner) _toldBurglar;
        float _ownerTime, _ownerStride, _ownerAir, _ownerGround, _plateNews;
        bool _toldPhone;
        bool _justIn; // their game says nothing until it has the house up, and then it says everything since
        bool _dropped, _ownerHeld, _ownerDown, _toldMade, _ownerMade;
        int _toldBites, _toldCrowd = 1;
        BreakIn.DogMind _toldMind;
        bool _toldLooseSleeps;
        static readonly (float, float, float) UsualSpots = (0, BreakIn.SecondCar, BreakIn.SecondCar + BreakIn.WagonBehind);
        (float, float, float) _toldSpots = UsualSpots;
        bool _toldCopsGone, _toldBeat, _toldAnswer;
        int _toldSaid;

        /// <summary>
        /// The owner comes in by the front door, or they were in there all along and it's the burglar who came in. Returns
        /// everything their game needs to know.
        /// </summary>
        public string WalkIn(Vector3? at = null, float yaw = 0)
        {
            Use();
            Job.House.TryGetFrontDoor(out var door, out var outward);
            if (at is { } here && Job.House.IsInside(here) && Math.Abs(_solids.Support(here + Vector3.UnitY * 0.1f) - here.Y) < 0.3f) Job.OtherArrives(here, yaw);
            else Job.OtherArrives(door.Center + outward * 1.2f, MathF.Atan2(-outward.X, -outward.Z) * 180 / MathF.PI);
            _ownerMade = !Job.Undercover;
            _toldOwner = new EntityState?[Job.States.Length];
            _toldOwnerAlarm = (-1, null);
            (_ownerTime, _ownerStride, _ownerAir, _ownerGround, _ownerHeld, _ownerDown) = (SavedTime, Slack, 0, Job.Other.Position.Y, false, false);
            _justIn = true;
            return "back " + StateText.Write(Job.Other) + "\n" + TellOwner(null);
        }

        /// <summary>
        /// The owner's still in there, but the burglar they were dealing with through this referee has gone, so another one's
        /// referee takes them on: it starts by telling their game everything. (Issue 34, step 4)
        /// </summary>
        public void TakeOwner()
        {
            Use();
            _ownerMade = !Job.Undercover;
            _toldOwner = new EntityState?[Job.States.Length];
            _toldOwnerAlarm = (-1, null);
            (_ownerTime, _ownerStride, _ownerAir, _ownerGround) = (SavedTime, Slack, 0, Job.Other.Position.Y);
        }

        public void WalkOut()
        {
            Use();
            if (Job.OtherIn) Job.OtherLeaves();
        }

        /// <summary>Goes through what the owner did. Died is what killed them, if anything did.</summary>
        public string HearOwner(string report, float elapsed, out string died)
        {
            Use();
            died = null;
            _ownerTime = Math.Min(_ownerTime + elapsed, _justIn ? Math.Max(elapsed, 0) + SavedTime : SavedTime);
            _justIn = false;
            bool ok = true;
            foreach (var line in report.Split('\n'))
            {
                if (line.Length == 0 || Job.Over || !Job.OtherIn) continue;
                var before = (EntityState[])Job.States.Clone();
                try
                {
                    ok = HearOwner(line.Split(' '), ref died);
                }
                catch (Exception e) when (e is FormatException || e is OverflowException || e is IndexOutOfRangeException)
                {
                    ok = false;
                }
                for (int id = 1; id < before.Length; id++)
                    if (id != Job.OtherId && !Same(before[id], Job.States[id])) _ownersDoing.Add(id);
                if (died != null)
                {
                    Job.OtherLeaves();
                    break;
                }
                if (ok) continue;
                Array.Clear(_toldOwner, 0, _toldOwner.Length); // their game has it wrong, so it gets told everything again
                break;
            }
            // Someone standing still on a plate is still standing on it.
            if (Job.OtherIn && Job.Time > _plateNews)
            {
                _plateNews = Job.Time + PlateNews;
                for (int i = 0; i < Job.House.Plates.Count; i++)
                    if (Job.House.Plates[i].Contains(Job.Other.Position) && (Job.StateOf(EntityKind.Plate, i) & FloorState.On) != 0) _ownersDoing.Add(Job.Id(EntityKind.Plate, i));
            }
            return (ok ? "" : "back " + StateText.Write(Job.Other) + "\n") + TellOwner(died);
        }

        bool HearOwner(string[] words, ref string died)
        {
            float Number(int i)
            {
                float n = float.Parse(words[i], CultureInfo.InvariantCulture);
                return Math.Abs(n) < 10000 ? n : throw new FormatException(); // also throws for NaN
            }
            switch (words[0])
            {
                case "move":
                    float dt = Number(1);
                    _ownerTime -= dt;
                    return dt > 0 && dt <= 0.3f && _ownerTime >= 0 && MoveOwner(dt, new Vector3(Number(2), Number(3), Number(4)), Number(5), Number(6), (RobberFlags)int.Parse(words[7]), ref died);
                case "door": return Job.OtherUsesDoor(int.Parse(words[1]));
                case "flip": return Job.OtherFlips(int.Parse(words[1]));
                case "panel": return Job.OtherSetsPanel(words[1] == "1");
                case "use": return Job.OtherUses(int.Parse(words[1]));
                case "open": return Job.OtherOpens(int.Parse(words[1]));
                case "grab":
                    Job.Look();
                    if (Job.OtherGrabs()) _dropped = true;
                    return true; // a miss is only a miss
                default: return false;
            }
        }

        bool MoveOwner(float dt, Vector3 to, float yaw, float pitch, RobberFlags flags, ref string died)
        {
            var from = Job.Other.Position;
            _ownerStride = Math.Min(_ownerStride, Slack) + dt * (Job.IsOtherDown ? 0.5f : Fastest);
            float far = new Vector2(to.X - from.X, to.Z - from.Z).Length();
            // They're only believed as far up as a jump or a flight of stairs could take them, the same as the burglar. (See Referee.Move)
            float stairs = _solids.TopOfStairs(from, to), lid = _solids.Headroom(from, to);
            if (stairs >= lid) lid = float.MaxValue;
            float reach = Math.Max(from.Y, Math.Min(to.Y, Math.Min(Math.Max(stairs, _ownerGround + JumpHeight), lid)));
            if (far > _ownerStride || _solids.StopsWalking(from, new Vector3(to.X, Math.Min(to.Y, reach), to.Z), -1)) return false;
            float support = Math.Min(_solids.Support(new Vector3(to.X, reach, to.Z)), lid), y = Math.Max(Math.Min(to.Y, reach), support - 0.05f);
            if (HouseLayout.StoryOf(y) > HouseLayout.StoryOf(from.Y) && _solids.StopsWalking(new Vector3(from.X, y, from.Z), new Vector3(to.X, y, to.Z), -1)) return false;
            _ownerStride -= far;
            if (y - support <= Solids.StepUp) (_ownerAir, _ownerGround) = (0, y);
            else if ((_ownerAir += dt) > JumpTime) y = Math.Max(support, y - 2);
            y = Math.Min(y, Math.Max(support, _ownerGround + JumpHeight));
            died = Job.MoveOther(new Vector3(to.X, y, to.Z), yaw, pitch, flags, dt);
            return Math.Abs(y - to.Y) < 0.5f;
        }

        static bool Same(EntityState a, EntityState b) => a.State == b.State && a.Position == b.Position && a.Yaw == b.Yaw && a.Pitch == b.Pitch;

        /// <summary>What's changed in their house, and whoever's in it, as far as they can tell.</summary>
        string TellOwner(string died)
        {
            var reply = new StringBuilder();
            reply.Append(FormattableString.Invariant($"time {Job.Time:0.###}\n"));
            if (Job.Crowd != _toldCrowd) reply.Append("crowd ").Append(_toldCrowd = Job.Crowd).Append('\n'); // more than one of them, and the owner can't take them on (Step 3.3)
            bool sees = died == null && Job.Look();
            foreach (var (kind, index, id) in Job.Everything())
            {
                if (id == 0 || id == Job.OtherId) continue;
                var now = Job.States[id];
                // Something missing is something missing. Where it went is for them to find out.
                if (kind == EntityKind.Loot && (now.State == LootState.Pocketed || now.State == LootState.InVan || now.State == LootState.Held && !sees))
                    now = new EntityState { Position = _toldOwner[id]?.Position ?? Job.House.Loot[index].Position, State = LootState.Pocketed };
                if (_toldOwner[id] is { } told && Same(told, now)) continue;
                _toldOwner[id] = now;
                reply.Append("is ").Append((int)kind).Append(' ').Append(index).Append(' ').Append(StateText.Write(now)).Append('\n');
            }
            var alarm = (Job.AlarmAt, Job.PoliceAt < float.MaxValue && Job.Time >= Job.PoliceAt - Job.CarDrives ? Job.PoliceAt : (float?)null);
            if (alarm != _toldOwnerAlarm)
            {
                _toldOwnerAlarm = alarm;
                reply.Append(FormattableString.Invariant($"alarm {alarm.Item1} {alarm.Item2 ?? -1}{(Job.QuietPolice && alarm.Item2 != null ? " quiet" : "")}\n"));
            }
            if (died != null) reply.Append("died ").Append(died).Append('\n');
            bool dead = Job.Over && Job.Outcome == Outcome.Died;
            if (dead || sees && !Job.Over) reply.Append("them 1 ").Append(StateText.Write(Job.States[Job.Me.Id])).Append('\n');
            else if (Job.OwnerHears && !Job.Over) reply.Append("them 0 ").Append(StateText.Write(new EntityState { Position = Job.States[Job.Me.Id].Position })).Append('\n');
            else reply.Append("nobody\n");
            if (Job.Grabbed != _ownerHeld) reply.Append("hold ").Append((_ownerHeld = Job.Grabbed) ? 1 : 0).Append('\n');
            if (Job.IsOtherDown != _ownerDown && (_ownerDown = Job.IsOtherDown)) reply.Append(FormattableString.Invariant($"down {Job.DownSeconds:0.##}\n"));
            if (Job.WasMade && !_ownerMade)
            {
                _ownerMade = true;
                reply.Append("made\n");
            }
            if (Job.Over) reply.Append("over ").Append(Job.Outcome).Append('\n');
            return reply.ToString();
        }

        /// <summary>The same for the burglar. The house can also change because of something the owner did.</summary>
        void TellBurglar(StringBuilder reply)
        {
            foreach (int id in Job.ResidentDid) _ownersDoing.Add(id);
            Job.ResidentDid.Clear();
            _dropped |= Job.ResidentGrabbed;
            Job.ResidentGrabbed = false;
            if (_dropped) reply.Append(FormattableString.Invariant($"held {Job.Held}\n"));
            _dropped = false;
            if (Job.WasMade && !_toldMade)
            {
                _toldMade = true;
                reply.Append("made\n");
            }
            if (Job.TimesBitten != _toldBites)
            {
                _toldBites = Job.TimesBitten;
                reply.Append("bit\n");
                for (int i = 0; i < Job.House.Loot.Count; i++)
                    if (!IsSecret(EntityKind.Loot, i)) reply.Append("is ").Append((int)EntityKind.Loot).Append(' ').Append(i).Append(' ').Append(StateText.Write(Job.States[Job.Id(EntityKind.Loot, i)])).Append('\n');
            }
            if (Job.HasDog && !Job.Proving && (Job.DogThinks != BreakIn.DogMind.Round || _toldMind != BreakIn.DogMind.Round))
            {
                _toldMind = Job.DogThinks;
                var goal = Job.DogGoal;
                reply.Append(FormattableString.Invariant($"dog {(int)Job.DogThinks} {goal.X:0.##} {goal.Y:0.##} {goal.Z:0.##} ")).Append(StateText.Write(Job.Dog)).Append('\n');
            }
            // Where the officers are, every time, for as long as they're here. It's a short line each.
            if (Job.PoliceHere && !_toldCopsGone)
            {
                for (int i = 0; i < Job.CopsSent; i++)
                {
                    var goal = Job.CopGoal[i];
                    reply.Append(FormattableString.Invariant($"cop {i} {(int)Job.CopThinks[i]} {goal.X:0.##} {goal.Y:0.##} {goal.Z:0.##} ")).Append(StateText.Write(Job.Cops[i])).Append('\n');
                }
                _toldCopsGone = Job.PoliceGaveUp;
            }
            if (Job.TimesSaid != _toldSaid)
            {
                _toldSaid = Job.TimesSaid;
                if (Job.Time < Job.Said.at + 2) reply.Append("csay ").Append(Job.Said.cop).Append(' ').Append((int)Job.Said.line).Append('\n');
            }
            if (Job.Answering is { } answer && !_toldAnswer && Job.Time >= answer.Leaves)
            {
                _toldAnswer = true;
                reply.Append(FormattableString.Invariant($"answer {answer.Id} {answer.Leaves:0.##} {(answer.OtherWay ? 1 : 0)}\n"));
            }
            // Where they stop, once it's anywhere but the usual.
            var spots = (Job.SpotOf(0), Job.SpotOf(1), Job.SpotOf(2));
            if (spots != _toldSpots)
            {
                _toldSpots = spots;
                reply.Append(FormattableString.Invariant($"spots {spots.Item1:0.##} {spots.Item2:0.##} {spots.Item3:0.##}\n"));
            }
            // And one who was only going by, till they've gone back to their round.
            if (Job.ChasedBy is { } after && (Job.BeatOut || _toldBeat))
            {
                _toldBeat = Job.BeatOut;
                var goal = Job.CopGoal[BreakIn.Beat];
                reply.Append(FormattableString.Invariant($"beat {after.Id} {(int)Job.CopThinks[BreakIn.Beat]} {goal.X:0.##} {goal.Y:0.##} {goal.Z:0.##} ")).Append(StateText.Write(Job.Cops[BreakIn.Beat])).Append('\n');
            }
            if (Job.LetGoBy is { } cop && !_toldLooseSleeps)
            {
                _toldLooseSleeps = Job.LooseDogSleeps;
                reply.Append("loose ").Append(cop.Id).Append(' ').Append(StateText.Write(Job.LooseDog)).Append('\n');
            }
            foreach (int id in _ownersDoing)
            {
                var info = Job.Entities[id];
                if (!IsSecret(info.Kind, info.Index)) reply.Append("their ").Append((int)info.Kind).Append(' ').Append(info.Index).Append(' ').Append(StateText.Write(Job.States[id])).Append('\n');
            }
            _ownersDoing.Clear();
            string owner = !Job.OtherIn || Job.HasClerk ? "gone" : Job.BurglarCanSee ? "seen " + StateText.Write(Job.Other) : Job.BurglarHears ? "heard " + StateText.Write(new EntityState { Position = Job.Other.Position }) : "quiet";
            if (owner != _toldBurglar.owner && (owner != "gone" || _toldBurglar.owner != null)) reply.Append("owner ").Append(owner).Append('\n');
            else owner = _toldBurglar.owner;
            bool phone = Job.ResidentIsOnPhone && Job.BurglarCanSee;
            if (phone != _toldPhone) reply.Append((_toldPhone = phone) ? "onphone 1\n" : "onphone 0\n");
            if (Job.Grabbed != _toldBurglar.held) reply.Append("grabbed ").Append(Job.Grabbed ? 1 : 0).Append('\n');
            if (Job.Spotted && !_toldBurglar.spotted) reply.Append("spotted\n");
            if (Job.Disarmed != _toldBurglar.disarmed) reply.Append("panel ").Append(Job.Disarmed ? 1 : 0).Append('\n');
            _toldBurglar = (Job.Grabbed, Job.Spotted, Job.Disarmed, owner);
        }
    }
}
