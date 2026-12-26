using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Runs a break-in for the server. The burglar's game says where they went and what they did, one line
    /// each. This works out whether that was possible, what it led to, and what the cameras saw. If
    /// something wasn't possible it didn't happen, and the game is told how things really stand.
    /// </summary>
    public sealed partial class Referee
    {
        const float Fastest = 6.3f, FastestLoaded = 2.6f, Slack = 0.6f, ClimbTime = 1.2f;
        const float JumpSpeed = 6.33f, Gravity = 25, HoverTime = 0.4f, ClimbsBy = 1.1f;

        readonly Solids _solids;
        readonly TapeDeck _deck;
        readonly float[] _reachedAt, _byWallAt, _byDoorAt, _bySmashAt, _byApplianceAt;
        float _stride = Slack, _airTime, _airFrom, _hover, _climbEnds, _climbFrom;
        int _climbing = -1;

        public BreakIn Job { get; }
        public List<Tape> Tapes => _deck.Tapes;

        /// <summary>How many times something impossible was reported.</summary>
        public int Refusals { get; private set; }

        /// <summary>They've cased the place, so they know exactly how long they've got. Anyone else only finds out from the sirens.</summary>
        public bool KnowsTime;
        (float, float?) _told = (-1, null);

        public Referee(HouseLayout house, bool proving, float startHour, string tools = "", float? policeTake = null, bool knowsTime = false, bool disarmed = false)
        {
            if (!proving) house.FillSafes(Catalog.EmptySlot);
            Job = new BreakIn(house, proving) { StartHour = startHour, PoliceTake = policeTake, Disarmed = disarmed };
            Job.StartShift();
            KnowsTime = knowsTime;
            if (!proving) Job.ComeToRob();
            Toolbelt.Read(proving ? "" : tools, Job.Tools);
            Job.LiveSeconds -= 0.3f; // so nobody dies here on a floor that had just gone off in their own game
            Job.DownSeconds -= 0.3f;
            Job.Early = 0.07f; // its steps are longer than the game's, so it would be late to a death by that much
            _solids = new Solids(Job);
            _deck = new TapeDeck(Job, _solids);
            _reachedAt = Enumerable.Repeat(-1f, house.Loot.Count).ToArray();
            _byWallAt = Enumerable.Repeat(-1f, Job.Walls.Count).ToArray();
            _byDoorAt = Enumerable.Repeat(-1f, Job.Doors.Count).ToArray();
            _bySmashAt = Enumerable.Repeat(-1f, Job.Doors.Count).ToArray();
            _byApplianceAt = Enumerable.Repeat(-1f, Job.Appliances.Count).ToArray();
            _airFrom = house.Start.Y;
            _toldBurglar.disarmed = disarmed;
        }

        /// <summary>Somewhere outside the house, on its lot, where a job can start: whoever it is walked up to the place.</summary>
        public static bool CanStartAt(BreakIn job, Vector3 at) => Math.Abs(at.X) < 1000 && Math.Abs(at.Z) < 1000 && !job.OffTheLot(at) && !job.House.IsInside(at);

        /// <summary>Starts them where they were standing on the street, and not at the curb. Before anything's been reported.</summary>
        public void StartAt(Vector3 at, float yaw)
        {
            (Job.States[Job.Me.Id].Position, Job.States[Job.Me.Id].Yaw) = (at, yaw);
            _airFrom = at.Y;
        }

        // Step 3.2: more than one burglar in the one house. Each has a referee of their own, and they all share the house.
        readonly int _robber;
        readonly float _joinedAt;
        EntityState[] _seen;
        readonly Dictionary<int, EntityState> _toldRivals = new Dictionary<int, EntityState>();
        readonly Dictionary<int, string> _toldWearing = new Dictionary<int, string>();
        readonly Dictionary<int, int> _toldCans = new Dictionary<int, int>();
        readonly HashSet<int> _toldPhones = new HashSet<int>();

        /// <summary>Somebody else comes into a house where a break-in's already going on, or a shop with people in it.</summary>
        public Referee(Referee lot, string tools, Vector3 at, float yaw, bool customer = false)
        {
            (Job, _solids, _deck, KnowsTime) = (lot.Job, lot._solids, lot._deck, lot.KnowsTime && !customer);
            lot._seen ??= (EntityState[])Job.States.Clone(); // or whoever was in there alone never hears what's done before their next report
            _robber = Job.Join(at, yaw, customer);
            Use();
            Toolbelt.Read(tools, Job.Tools);
            _joinedAt = Job.Time;
            _reachedAt = Enumerable.Repeat(-1f, Job.House.Loot.Count).ToArray();
            _byWallAt = Enumerable.Repeat(-1f, Job.Walls.Count).ToArray();
            _byDoorAt = Enumerable.Repeat(-1f, Job.Doors.Count).ToArray();
            _bySmashAt = Enumerable.Repeat(-1f, Job.Doors.Count).ToArray();
            _byApplianceAt = Enumerable.Repeat(-1f, Job.Appliances.Count).ToArray();
            _airFrom = at.Y;
            _toldBurglar.disarmed = Job.Disarmed;
            _seen = (EntityState[])Job.States.Clone();
        }

        /// <summary>
        /// They're only there to buy something, or to look after the place. Barred is why they couldn't rob it, if they couldn't, and onFoot
        /// is for somebody with no van outside.
        /// </summary>
        public void ComeAsCustomer(string barred = null, bool key = false, bool onFoot = false)
        {
            Use();
            Job.ComeAsCustomer(barred, key, onFoot);
            (_toldCustomer, _wasCustomer) = (true, true);
        }

        bool _toldCustomer, _wasCustomer, _toldFull, _toldTools = true;
        int _toldCalm;
        float _forgetsAt;

        /// <summary>Something's been put on their belt that their game doesn't know about.</summary>
        public void ToolsChanged() => _toldTools = false;

        /// <summary>What goes with sharing a shop: whether they're still a customer, whether there's room to rob it, and what the clerk's up to.</summary>
        void TellShop(StringBuilder reply, bool refused)
        {
            if (Job.TimesCalmed != _toldCalm)
            {
                _toldCalm = Job.TimesCalmed;
                _toldSpots = UsualSpots;
                (_toldCopsGone, _toldAnswer, _toldBeat, _toldLooseSleeps, _told) = (false, false, false, false, (-1, null));
                reply.Append("calm\n");
            }
            bool customer = Job.Me.Customer;
            if (_wasCustomer && (customer != _toldCustomer || refused)) reply.Append((_toldCustomer = customer) ? "customer 1\n" : "customer 0\n");
            if (customer && Job.IsFull != _toldFull) reply.Append((_toldFull = Job.IsFull) ? "full 1\n" : "full 0\n");
            if (!_toldTools)
            {
                _toldTools = true;
                reply.Append("tools ").Append(Toolbelt.Write(Job.Tools)).Append('\n');
            }
            if (Job.House.Business != null && (_wasCustomer || Job.Robbers.Count > 1)) reply.Append(Job.ClerkText).Append('\n');
            // With nobody robbing it, there's nothing worth keeping on tape but the last little while.
            if (Job.Robbed || Job.Time < _forgetsAt) return;
            _forgetsAt = Job.Time + 10;
            _deck.Forget(Job.Time - KeepsTape);
        }

        /// <summary>Seconds of tape from before somebody turned out to be a burglar.</summary>
        public const float KeepsTape = 10;

        /// <summary>Their place in the house's Robbers.</summary>
        public int Robber => _robber;

        /// <summary>Makes everything the house says mean this referee's burglar.</summary>
        public void Use() => Job.Acting = _robber;

        /// <summary>How long they've been in there, by their own game's clock.</summary>
        public float Elapsed => Job.Robbers.Count == 1 ? Job.Time : Job.Robbers[_robber].Time - _joinedAt;

        /// <summary>They've gone, one way or another. Nobody else needs to see them any more.</summary>
        public void Leave() => Job.Leave(_robber);

        /// <summary>How everything in the house stands right now, for a game that's just come in, in the form Leftovers reads.</summary>
        public string AsItIs()
        {
            var told = new StringBuilder();
            foreach (var (kind, index, id) in Job.Everything())
                if (Shows(kind, index)) told.Append((int)kind).Append(' ').Append(index).Append(' ').Append(StateText.Write(Job.States[id])).Append('\n');
            return told + PilesNow();
        }

        /// <summary>The tools on the floor, for a game that's just come in. A game from before there were any skips the line.</summary>
        public string PilesNow() => (_toldPiles = ToolPile.Write(Job.Piles, Job.Robbers[_robber].Account)) == "" ? "" : "piles " + _toldPiles + "\n";

        string _toldPiles = "";
        bool _toldClerk;
        float _byLineAt = -1, _byWireAt = -1; // since when they've been at the phone box, or the alarm's, with something to cut it with

        bool Shows(EntityKind kind, int index) => kind != EntityKind.Robber && kind != EntityKind.Other && kind != EntityKind.Dog && !IsSecret(kind, index);

        /// <summary>What everybody else did since this burglar's game last heard, and where they all are now.</summary>
        void TellRivals(StringBuilder reply, bool changes)
        {
            if (_seen == null) _seen = (EntityState[])Job.States.Clone();
            for (int id = 0; changes && id < Job.States.Length; id++)
            {
                var info = Job.Entities[id];
                if (!Same(_seen[id], Job.States[id]) && Shows(info.Kind, info.Index))
                    reply.Append("their ").Append((int)info.Kind).Append(' ').Append(info.Index).Append(' ').Append(StateText.Write(Job.States[id])).Append('\n');
            }
            for (int slot = 1; slot < BreakIn.MostPeople; slot++)
            {
                if (!(LastIn(slot) is int r)) continue;
                if (_toldWho.TryGetValue(slot, out int who) && who != r)
                {
                    // Somebody else has it now.
                    _toldWearing.Remove(slot);
                    _toldCans.Remove(slot);
                    if (_toldPhones.Remove(slot)) reply.Append("phone ").Append(slot).Append(" 0\n");
                    if (_toldMates.Remove(slot)) reply.Append("foe ").Append(slot).Append('\n');
                }
                _toldWho[slot] = r;
                var now = Job.States[Job.Robbers[r].Id];
                // What they're wearing first, so their body's built right. Only once, and again if it changes.
                string wears = Job.Robbers[r].Outfit ?? "";
                if (wears.Length > 0 && wears.IndexOf(' ') < 0 && (!_toldWearing.TryGetValue(slot, out var told) || told != wears))
                {
                    _toldWearing[slot] = wears;
                    reply.Append("wears ").Append(slot).Append(' ').Append(wears).Append('\n');
                }
                // What color of paint they've got out. (0.8.11)
                int can = Job.Robbers[r].Can;
                if (can != 0 && Toolbelt.InHand((RobberFlags)now.State)?.Id == Toolbelt.Can && (!_toldCans.TryGetValue(slot, out int toldCan) || toldCan != can))
                {
                    _toldCans[slot] = can;
                    reply.Append("can ").Append(slot).Append(' ').Append(can).Append('\n');
                }
                bool phone = Job.Robbers[r].OnPhone;
                if (phone != _toldPhones.Contains(slot))
                {
                    if (phone) _toldPhones.Add(slot);
                    else _toldPhones.Remove(slot);
                    reply.Append("phone ").Append(slot).Append(phone ? " 1\n" : " 0\n");
                }
                // Crewmates are told apart from rivals, once. (Crews)
                int crew = Job.Robbers[r].Crew;
                if (crew != 0 && crew == Job.Robbers[_robber].Crew && _toldMates.Add(slot)) reply.Append("mate ").Append(slot).Append('\n');
                if (_toldRivals.TryGetValue(slot, out var was) && Same(was, now)) continue;
                _toldRivals[slot] = now;
                reply.Append("rival ").Append(slot).Append(' ').Append(StateText.Write(now)).Append('\n');
            }
        }

        /// <summary>Somebody else in there, by the number TellRivals gave them, as a place in Robbers.</summary>
        int? RivalAt(int slot)
        {
            return LastIn(slot) is int r && !Job.Robbers[r].Left ? r : (int?)null;
        }

        /// <summary>
        /// Whoever's had that number last. Everybody's own game has them as 0, so the others are 1 and up, in the order of the house's
        /// robber slots. Those get used again once somebody's left.
        /// </summary>
        int? LastIn(int slot)
        {
            int mine = Job.Entities[Job.Robbers[_robber].Id].Index, theirs = slot > mine ? slot : slot - 1;
            return Job.LastIn(theirs) is int r && r >= 0 ? r : (int?)null;
        }

        readonly Dictionary<int, int> _toldWho = new Dictionary<int, int>();

        /// <summary>A crewmate got them up before their time. Their game hears it once. (Crews)</summary>
        void TellUp(StringBuilder reply)
        {
            float until = Job.Robbers[_robber].DownUntil;
            if (until < _downWas && !Job.IsDown) reply.Append("up\n");
            _downWas = until;
        }

        float _downWas;
        readonly HashSet<int> _toldMates = new HashSet<int>();

        /// <summary>The house as the burglar's game should get it: everything but what's in the safes.</summary>
        public string HouseForBurglar()
        {
            if (Job.Proving) return HouseFile.Write(Job.House);
            return string.Join("\n", HouseFile.Write(Job.House).Split('\n').Where(l => !l.StartsWith("stored ")));
        }

        /// <summary>
        /// Goes through what's been reported, and returns what the game needs to be told. secondsLeft is how
        /// much time can really have passed since the last report.
        /// </summary>
        public string Hear(string report, float secondsLeft)
        {
            Use();
            var reply = new StringBuilder();
            bool others = Job.Robbers.Count > 1;
            if (others)
            {
                TellUp(reply);
                TellRivals(reply, true);
                _seen = (EntityState[])Job.States.Clone();
            }
            bool refused = false;
            foreach (var line in report.Split('\n'))
            {
                if (line.Length == 0 || Job.Over) continue;
                bool ok;
                try
                {
                    ok = Hear(line.Split(' '), ref secondsLeft, reply);
                }
                catch (Exception e) when (e is FormatException || e is OverflowException || e is IndexOutOfRangeException)
                {
                    ok = false;
                }
                _deck.Watch();
                if (ok)
                {
                    Job.Me.Touched |= BreakIn.Touches(line);
                    continue;
                }
                // Whatever came after this was based on something that didn't happen.
                refused = true;
                Refusals++;
                _toldPiles = null;
                foreach (var (kind, index, id) in Job.Everything())
                    if (id > 0 && id != Job.OtherId && !IsSecret(kind, index) && kind != EntityKind.Wall) reply.Append("is ").Append((int)kind).Append(' ').Append(index).Append(' ').Append(StateText.Write(Job.States[id])).Append('\n');
                if (Job.Proving) reply.Append("checked ").Append(string.Join(" ", Enumerable.Range(0, Job.House.Loot.Count).Where(Job.HasChecked))).Append('\n');
                reply.Append("sawn ").Append(string.Join(" ", Enumerable.Range(0, Job.Walls.Count).Where(i => Job.StateOf(EntityKind.Wall, i) == 1))).Append('\n');
                reply.Append("tools ").Append(Toolbelt.Write(Job.Tools)).Append('\n');
                reply.Append(FormattableString.Invariant($"held {Job.Held}\n"));
                reply.Append("back ").Append(StateText.Write(Job.States[Job.Me.Id])).Append('\n');
                _toldVan = null;
                _toldSeat = -2;
                break;
            }
            TellShop(reply, refused);
            TellVan(reply);
            TellOpened(reply);
            TellBurglar(reply);
            string piles = ToolPile.Write(Job.Piles, Job.Robbers[_robber].Account);
            if (piles != _toldPiles) reply.Append("piles ").Append(_toldPiles = piles).Append('\n');
            bool quiet = Job.QuietPolice; // nobody's told about those till they're nearly there, however well they know the place
            var alarm = (Job.AlarmAt, Job.PoliceAt < float.MaxValue && (KnowsTime && !quiet || Job.Time >= Job.PoliceAt - Job.CarDrives) ? Job.PoliceAt : (float?)null);
            if (alarm != _told)
            {
                _told = alarm;
                reply.Append(FormattableString.Invariant($"alarm {alarm.Item1} {alarm.Item2 ?? -1}{(quiet && alarm.Item2 != null ? " quiet" : "")}\n"));
            }
            // The clerk's phone. Their game walks the clerk over to it by itself. (0.8.11)
            if (Job.ClerkIsWanted != _toldClerk) reply.Append((_toldClerk = Job.ClerkIsWanted) ? "clerk 1\n" : "clerk 0\n");
            if (Job.Robbers.Count > 1)
            {
                // What this burglar did, their game knows. Just where everybody else is now.
                TellRivals(reply, false);
                _seen = (EntityState[])Job.States.Clone();
            }
            if (Job.Over)
            {
                if (Job.Rivals.Any(r => !Job.LeftWithMe(r))) return reply.Append("over ").Append(Job.Outcome).Append(' ').Append(Job.CauseOfDeath).Append('\n').ToString(); // the tapes keep running for whoever's still in there
                _deck.Finish();
                foreach (int safe in Job.LockedSafes) Reveal(Job.House.Loot[safe], reply);
                reply.Append("over ").Append(Job.Outcome).Append(' ').Append(Job.CauseOfDeath).Append('\n');
            }
            return reply.ToString();
        }

        /// <summary>The crew's leader ended the job. Returns what their game needs to be told. (Crews)</summary>
        public string CallItOff()
        {
            Use();
            var reply = new StringBuilder("called\n");
            foreach (int loot in Job.CallItOff()) reply.Append("is ").Append((int)EntityKind.Loot).Append(' ').Append(loot).Append(' ').Append(StateText.Write(Job.States[Job.Id(EntityKind.Loot, loot)])).Append('\n');
            reply.Append("held -1\n");
            if (!Job.Rivals.Any()) _deck.Finish();
            foreach (int safe in Job.LockedSafes) Reveal(Job.House.Loot[safe], reply);
            return reply.Append("over ").Append(Job.Outcome).Append(" \n").ToString();
        }

        /// <summary>The burglar left without driving off, or their game went quiet. Nothing they had goes with them.</summary>
        public void Abandon()
        {
            Use();
            Job.Abandon();
            if (!Job.Rivals.Any()) _deck.Finish();
        }

        bool Hear(string[] words, ref float secondsLeft, StringBuilder reply)
        {
            float Number(int i)
            {
                float n = float.Parse(words[i], CultureInfo.InvariantCulture);
                return Math.Abs(n) < 10000 ? n : throw new FormatException(); // also throws for NaN
            }
            if (words[0] == "move")
            {
                float dt = Number(1);
                secondsLeft -= dt;
                return Job.Me.Seat < 0 && dt > 0 && dt <= 0.3f && secondsLeft >= 0 &&
                    Move(dt, new Vector3(Number(2), Number(3), Number(4)), Number(5), Number(6), (RobberFlags)int.Parse(words[7]));
            }
            if (words[0] == "roll" || words[0] == "sit")
            {
                float dt = Number(1);
                secondsLeft -= dt;
                if (!(dt > 0 && dt <= 0.3f && secondsLeft >= 0)) return false;
                return words[0] == "sit" ? Job.TrySit(dt) : Job.TryRoll(new Vector3(Number(2), 0, Number(3)), Number(4), dt);
            }
            if (Job.Me.Seat >= 0 && words[0] != "getout") return false; // nothing else is done from in there
            int Whole(int i) => int.Parse(words[i]);
            int index = words.Length == 2 ? int.Parse(words[1]) : 0;
            switch (words[0])
            {
                // A crewmate on the floor, by the number this game knows them by. (Crews)
                case "helping": return RivalAt(index) is int down && Job.StartHelping(down);
                case "help": return RivalAt(index) is int up && Job.TryHelpUp(up);
                case "door": return CanTouch(EntityKind.Door, index) && Job.TryUseDoor(index);
                case "window": return CanTouch(EntityKind.Window, index) && Job.TrySmashWindow(index);
                case "camera": return CanTouch(EntityKind.Camera, index) && Job.TrySmashCamera(index);
                case "check": return CanTouch(EntityKind.Loot, index) && Job.TryCheck(index);
                case "take": return CanTouch(EntityKind.Loot, index) && WaitedFor(index, Job.House.Loot[index].HoldSeconds) && Take(index, reply);
                case "throw":
                    var kind = (EntityKind)Whole(1);
                    return (kind == EntityKind.Robber || CanTouch(kind, Whole(2), true)) && Job.TryThrow(kind, Whole(2));
                case "saw":
                    if (!CanTouch(EntityKind.Wall, index) || _byWallAt[index] < 0 || Job.Time - _byWallAt[index] < Job.CutTakes(index) * 0.9f) return false;
                    return Job.TrySaw(index);
                case "pick": return CanTouch(EntityKind.Door, index) && _byDoorAt[index] >= 0 && Job.Time - _byDoorAt[index] >= Job.PickTakes * 0.9f && Job.TryPick(index);
                case "smash": return CanTouch(EntityKind.Door, index) && _bySmashAt[index] >= 0 && Job.Time - _bySmashAt[index] >= Job.SmashTakes * 0.9f && Job.TrySmash(index);
                case "wedge": return CanTouch(EntityKind.Door, index) && Job.TryWedge(index);
                case "steak":
                    var plate = new Vector3(Number(1), Number(2), Number(3));
                    string treat = words.Length > 4 ? SnackAt(Whole(4)) : Toolbelt.Steak; // chips or a hot dog, after a fourth number
                    return treat != null && Math.Abs(plate.Y - _solids.Support(plate + Vector3.UnitY * 0.3f)) < 0.5f && !_solids.Hides(Job.States[Job.Me.Id].Position + Vector3.UnitY * 1.2f, plate + Vector3.UnitY * 0.3f, true, true) && Job.TryThrowSteak(plate, treat);
                case "eat": return SnackAt(index) is { } snack && Job.TryEat(snack);
                case "pet": return Job.TryPet();
                case "wear": return Job.TryWear();
                case "flip": return CanTouch(EntityKind.Gear, index) && Job.TryFlip(index);
                case "cut": return CanTouch((EntityKind)Whole(1), Whole(2)) && HasKnelt((EntityKind)Whole(1)) && Job.TryCut((EntityKind)Whole(1), Whole(2));
                case "plank": return CanTouch((EntityKind)Whole(1), Whole(2)) && Job.TryPlank((EntityKind)Whole(1), Whole(2));
                case "firm": return true; // a customer over a hole, who's lifted out of it by how they moved
                case "lift": return CanTouch((EntityKind)Whole(1), Whole(2)) && Job.TryLift((EntityKind)Whole(1), Whole(2));
                case "climb":
                    if (!CanTouch(EntityKind.Window, index) || !Job.TryClimb(index)) return false;
                    _climbing = index;
                    _climbEnds = Job.Time + ClimbTime;
                    _climbFrom = Job.States[Job.Me.Id].Position.Y;
                    return true;
                case "crack":
                    if (!CanTouch(EntityKind.Loot, index) || !WaitedFor(index, BreakIn.CrackTime) || !Job.TryCrack(index)) return false;
                    Reveal(Job.House.Loot[index], reply);
                    return true;
                case "use": return CanTouch(EntityKind.Appliance, index) && Job.TryUse(index);
                case "open":
                    if (!CanTouch(EntityKind.Appliance, index)) return false;
                    bool opening = !Job.IsOpened(Job.Appliances[index]);
                    if (opening && !Job.Proving && (_byApplianceAt[index] < 0 || Job.Time - _byApplianceAt[index] < BreakIn.SearchTime * 0.9f) || !Job.TryOpen(index)) return false;
                    if (opening) Reveal(Job.Appliances[index], reply);
                    return true;
                case "drop":
                    var landing = new Vector3(Number(1), Number(2), Number(3));
                    var here = Job.States[Job.Me.Id].Position;
                    return landing.Y < here.Y + 1.6f && landing.Y > here.Y - 7 && !_solids.IsFloorBetween(here, landing) &&
                        !_solids.Hides(here + Vector3.UnitY, new Vector3(landing.X, here.Y + 1, landing.Z), true, true) && Job.TryDrop(landing, Number(4));
                case "tools":
                    return Job.PileOf(index) is ToolPile pile && !_solids.Hides(Job.States[Job.Me.Id].Position + Vector3.UnitY * BreakIn.EyeHeight, pile.Position + Vector3.UnitY * 0.15f, true, true) && Job.TryTakeTools(index);
                case "shove": return Job.TryShove();
                case "shovecop": return Job.TryShoveCop();
                case "load": return Job.TryLoadVan();
                case "pockets": return Job.TryEmptyPockets();
                case "drive": return Job.TryDriveOff();
                case "getin": return (index == 0 || FindSeat(index) == index) && Job.TryGetIn(index);
                case "getout": return GetOut();
                case "walk": return Job.TryWalkOff(); // off their property on foot (Step 4)
                default: return false;
            }
        }

        /// <summary>How much was in the vault is a secret until somebody has it out.</summary>
        bool Take(int index, StringBuilder reply)
        {
            if (!Job.TryTake(index)) return false;
            if (Job.House.Loot[index].InVault) reply.Append(FormattableString.Invariant($"worth {index} {Job.House.Loot[index].Value}\n"));
            return true;
        }

        /// <summary>A snack by its place in the list, as the game sends it, or null.</summary>
        static string SnackAt(int i) => i >= 0 && i < Toolbelt.Snacks.Length ? Toolbelt.Snacks[i].Id : null;

        bool Move(float dt, Vector3 to, float yaw, float pitch, RobberFlags flags)
        {
            var from = Job.States[Job.Me.Id].Position;
            if (_climbing >= 0 && Job.Time > _climbEnds) _climbing = -1;

            // Running speed, with a little saved up for bumps in the connection.
            _stride = Math.Min(_stride, Slack) + dt * (Job.IsDown && !Job.JustBitten || Job.Grabbed ? 0.5f : Job.HasBothHandsFull ? FastestLoaded * Job.CarryBoost : Fastest * Job.RunBoost);
            float far = new Vector2(to.X - from.X, to.Z - from.Z).Length();

            // Nobody comes up through a ceiling. However high their game says they are, they're only believed as far as something could have
            // taken them from where they were: through a window, which swings them about a meter up from where they stood or from the floor
            // it's on, whichever is higher, to the top of a jump, or up a flight of stairs. Anything else is a step up. And under a floor,
            // that's never to within a step of it.
            bool air = (flags & RobberFlags.Airborne) != 0;
            float airTime = air && _climbing < 0 ? _airTime + dt : _airTime;
            float highest = _airFrom + JumpSpeed * airTime - Gravity / 2 * airTime * airTime + 0.4f, stairs = _solids.TopOfStairs(from, to), lid = _solids.Headroom(from, to);
            if (stairs >= lid) lid = float.MaxValue; // the floor a flight comes up to is the one it's for
            float swing = _climbing >= 0 ? Math.Max(_climbFrom, _solids.FloorOf(_climbing)) : Solids.Nothing;
            float takes = Math.Max(stairs, _climbing >= 0 ? swing + ClimbsBy : air ? highest : Solids.Nothing);
            float reach = Math.Max(from.Y, Math.Min(to.Y, Math.Min(takes, lid)));
            // Walls are looked at where they really are, too, or saying they're a story up would be a way through the ones down here.
            if (far > _stride || _solids.StopsWalking(from, new Vector3(to.X, Math.Min(to.Y, reach), to.Z), _climbing)) return false;

            // Nobody hangs in the air. Someone who says they're up there for longer than a jump lasts is
            // really on whatever is below them.
            float support = Math.Min(_solids.Support(new Vector3(to.X, reach, to.Z)), lid);
            // Their game has them standing on something up there that they couldn't have got onto. Back they go, or it'd have them upstairs
            // while everybody else has them down here.
            if (to.Y > reach && to.Y - support > Solids.StepUp && Math.Abs(to.Y - _solids.Support(to)) <= Solids.StepUp) return false;
            // Coming up a story, the walls up there count as well as the ones passed on the way. The last step onto a landing from beside
            // the stairs would otherwise go through anything that's only built upstairs.
            float ends = Math.Max(Math.Min(to.Y, reach), support);
            if (HouseLayout.StoryOf(ends) > HouseLayout.StoryOf(from.Y) && _solids.StopsWalking(new Vector3(from.X, ends, from.Z), new Vector3(to.X, ends, to.Z), _climbing)) return false;
            _stride -= far;
            bool indoors = _solids.IsOverHouse(to);
            float y = Math.Max(to.Y, support - 0.05f);
            if (_climbing >= 0)
            {
                y = Math.Min(y, Math.Max(reach, support));
                // A jump straight afterwards starts from where the climb did or from what's under them, not from the top of the swing.
                _airFrom = Math.Min(y, Math.Max(support, swing));
                _airTime = _hover = 0;
            }
            else if (air)
            {
                _airTime = airTime;
                highest = Math.Min(highest, lid);
                if (!indoors && support < 0) highest = Math.Max(highest, -0.03f);
                if (y > highest)
                {
                    y = Math.Max(support, highest);
                    air = y > support + 0.1f;
                }
            }
            else if (y - support <= Solids.StepUp || !indoors && y < 1.4f) // bushes and bins can be stood on
            {
                // Inside, standing is on the floor. A game that says it's a hand's width above it would never set off a plate or a tripwire.
                if (indoors && y - support <= Solids.StepUp) y = support;
                _airFrom = y;
                _airTime = _hover = 0;
            }
            else
            {
                y = Math.Min(y, Math.Max(from.Y, support)); // with nothing under them, they're no higher than they were
                if ((_hover += dt) > HoverTime) y = Math.Max(support, y - 2);
            }

            var theirs = RobberFlags.Crouched | RobberFlags.Light | RobberFlags.Swinging;
            foreach (var tool in Toolbelt.All)
                if (Toolbelt.Count(Job.Tools, tool.Id) > 0) theirs |= tool.Flag;
            if (Job.Company != null) theirs |= RobberFlags.Checking; // the clipboard comes with the uniform
            Job.MoveRobber(new Vector3(to.X, y, to.Z), yaw, pitch, flags & theirs | (air || _climbing >= 0 ? RobberFlags.Airborne : 0), dt);
            for (int i = 0; i < _reachedAt.Length; i++)
            {
                var loot = Job.House.Loot[i];
                if (loot.HoldSeconds <= 0 && !loot.IsSafe) continue;
                if (!Job.IsInReach(EntityKind.Loot, i)) _reachedAt[i] = -1;
                else if (_reachedAt[i] < 0) _reachedAt[i] = Job.Time;
            }
            for (int i = 0; i < _bySmashAt.Length && Toolbelt.Count(Job.Tools, Toolbelt.Sledge) > 0; i++)
            {
                if (!Job.IsInReach(EntityKind.Door, i)) _bySmashAt[i] = -1;
                else if (_bySmashAt[i] < 0) _bySmashAt[i] = Job.Time;
            }
            for (int i = 0; i < _byWallAt.Length && (Toolbelt.Count(Job.Tools, Toolbelt.Saw) > 0 || Toolbelt.Count(Job.Tools, Toolbelt.Torch) > 0); i++)
            {
                if (!Job.IsInReach(EntityKind.Wall, i)) _byWallAt[i] = -1;
                else if (_byWallAt[i] < 0) _byWallAt[i] = Job.Time;
            }
            for (int i = 0; i < _byDoorAt.Length && Toolbelt.Count(Job.Tools, Toolbelt.Picks) > 0; i++)
            {
                if (!Job.IsInReach(EntityKind.Door, i)) _byDoorAt[i] = -1;
                else if (_byDoorAt[i] < 0) _byDoorAt[i] = Job.Time;
            }
            if (!Job.CanCut(EntityKind.PhoneLine, 0)) _byLineAt = -1;
            else if (_byLineAt < 0) _byLineAt = Job.Time;
            if (!Job.CanCut(EntityKind.AlarmWire, 0)) _byWireAt = -1;
            else if (_byWireAt < 0) _byWireAt = Job.Time;
            for (int i = 0; i < _byApplianceAt.Length; i++)
            {
                if (!Job.IsInReach(EntityKind.Appliance, i)) _byApplianceAt[i] = -1;
                else if (_byApplianceAt[i] < 0) _byApplianceAt[i] = Job.Time;
            }
            return Job.Over || Math.Abs(y - to.Y) < 0.5f;
        }

        /// <summary>The boxes outside take a while to cut, and nothing else does.</summary>
        bool HasKnelt(EntityKind kind)
        {
            float takes = BreakIn.CuttingTakes(kind), since = kind == EntityKind.AlarmWire ? _byWireAt : _byLineAt;
            return takes <= 0 || since >= 0 && Job.Time - since >= takes * 0.9f;
        }

        /// <summary>Some things take a while, so they need to have been within reach for that long.</summary>
        bool WaitedFor(int loot, float seconds) => seconds <= 0 || _reachedAt[loot] >= 0 && Job.Time - _reachedAt[loot] >= seconds * 0.9f;

        /// <summary>True if there isn't a wall or a floor in the way of it.</summary>
        internal bool CanTouch(EntityKind kind, int index, bool thrown = false)
        {
            if (!Job.Has(kind, index)) return false;
            if (kind == EntityKind.Loot && Job.House.Loot[index].Inside is { } inside && Job.StateOf(kind, index) == LootState.InSafe)
                (kind, index) = inside is LootDef safe ? (kind, Job.House.Loot.IndexOf(safe)) : (EntityKind.Appliance, Job.ApplianceOf(inside));
            var at = Job.States[Job.Id(kind, index)];
            var points = new List<Vector3> { at.Position };
            if (kind == EntityKind.Loot || kind == EntityKind.Appliance)
            {
                var box = kind == EntityKind.Loot ? Job.House.Loot[index].Box : Job.Appliances[index].Box;
                var ahead = HouseLayout.Facing(at.Yaw);
                var side = new Vector3(ahead.Z, 0, -ahead.X) * box.X * 0.45f;
                foreach (float up in new[] { 0.1f, 0.9f })
                    foreach (float across in new[] { -1f, 0, 1 })
                        points.Add(at.Position + Vector3.UnitY * box.Y * up + side * across + ahead * (kind == EntityKind.Appliance ? box.Z / 2 : Job.House.Loot[index].OnWall ? 0.1f : 0));
            }
            else if (kind == EntityKind.Window || kind == EntityKind.Wall || IsOnFloor(kind))
            {
                var edge = kind == EntityKind.Window ? Job.Windows[index] : kind == EntityKind.Wall ? Job.Walls[index] : default;
                foreach (float along in new[] { -0.3f, 0.3f })
                    points.Add(at.Position + (IsOnFloor(kind) || edge.AlongX ? Vector3.UnitX : Vector3.UnitZ) * along);
            }
            // Nobody gets a hand on what's inside through a window that's still in one piece.
            bool glass = thrown || kind == EntityKind.Loot || kind == EntityKind.Appliance;
            foreach (float eye in new[] { BreakIn.EyeHeight, 0.95f })
                foreach (var point in points)
                {
                    var from = Job.States[Job.Me.Id].Position + Vector3.UnitY * eye;
                    var way = point - from;
                    float far = way.Length();
                    if (far < 0.4f || !_solids.Hides(from, point - way / far * 0.3f, true, glass)) return true;
                }
            return false;
        }

        static bool IsOnFloor(EntityKind kind) => kind == EntityKind.Plate || kind == EntityKind.Tripwire || kind == EntityKind.Trapdoor || kind == EntityKind.ElectricFloor || kind == EntityKind.Pit || kind == EntityKind.Snare;

        /// <summary>Even whether a safe is empty is a secret until it's open.</summary>
        bool IsSecret(EntityKind kind, int index) =>
            !Job.Proving && kind == EntityKind.Loot && Job.House.Loot[index].Inside is { } box && !Job.IsOpened(box);

        /// <summary>What's in anything that's open already: from the last burglar, or by somebody else in here. It can't be cracked twice to find out. (Issue 75)</summary>
        void TellOpened(StringBuilder reply)
        {
            if (Job.Proving) return;
            foreach (var box in Job.House.Loot.Select(l => l.Inside).Where(b => b != null).Distinct().ToList())
                if (!_toldInside.Contains(box) && Job.IsOpened(box)) Reveal(box, reply);
        }

        readonly HashSet<Placed> _toldInside = new HashSet<Placed>();

        void Reveal(Placed box, StringBuilder reply)
        {
            _toldInside.Add(box);
            for (int i = 0; i < Job.House.Loot.Count; i++)
                if (Job.House.Loot[i].Inside == box)
                    reply.Append(FormattableString.Invariant($"reveal {i} {Job.House.Loot[i].Id}{(Job.House.Loot[i].Yours ? " yours" : "")}\n"));
        }
    }
}
