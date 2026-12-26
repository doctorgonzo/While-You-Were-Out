using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>Things they say to each other while they look. It's how a burglar knows what they know. (docs/plan-cops.md)</summary>
    public enum CopLine { Door, Window, Gone, Wall, On, Van, Trap, Heard, Dog, Clear, Shoved }

    /// <summary>
    /// How the police search: what they read off the house, where they look for somebody hiding, what they do about traps, how they
    /// split up over a crew, and what happens when one gets shoved. Moving about and the chase are in Responders. (docs/plan-cops.md, step 3)
    /// </summary>
    public sealed partial class BreakIn
    {
        // What they say

        public static string Words(CopLine line) => line switch
        {
            CopLine.Door => "That door's open.",
            CopLine.Window => "Window's broken.",
            CopLine.Gone => "Something's missing here.",
            CopLine.Wall => "They came through the wall.",
            CopLine.On => "Somebody left that on.",
            CopLine.Van => "This'll be their van.",
            CopLine.Trap => "Trap. Give me a second.",
            CopLine.Heard => "You hear that?",
            CopLine.Dog => "Dog's found something.",
            CopLine.Clear => "Clear.",
            CopLine.Shoved => "You've just made this a lot worse.",
            _ => "",
        };

        /// <summary>How far off somebody can make out what they're saying.</summary>
        public const float CopsHeardFrom = 12;

        const float BetweenLines = 4;

        /// <summary>The last thing one of them said, when, and how many things that makes.</summary>
        public (int cop, CopLine line, float at) Said { get; private set; } = (0, default, -99);
        public int TimesSaid { get; private set; }

        void Say(int cop, CopLine line)
        {
            if (PoliceTake == null || Time < Said.at + BetweenLines && line != CopLine.Shoved) return;
            HearSaid(cop, line);
        }

        /// <summary>The server says what one of them said.</summary>
        public void HearSaid(int cop, CopLine line) => (Said, TimesSaid) = ((cop, line, Time), TimesSaid + 1);

        // What they notice

        const float NoticesFrom = 9, WorthGoing = 6; // meters: how near a clue has to be, and how much nearer one makes a room look

        EntityState[] _asBuilt; // how everything was when nobody had touched it
        readonly HashSet<int> _noticed = new HashSet<int>();
        readonly Dictionary<int, int> _clues = new Dictionary<int, int>(); // how many point at each room

        /// <summary>How many things they've seen that point at the room this is in.</summary>
        public int CluesAt(Vector3 at) => _rooms != null && _clues.TryGetValue(_rooms.FindIndex(r => r.Contains(Tile.At(at))), out int found) ? found : 0;

        CopLine? ClueOf(EntityKind kind, int index, EntityState was, EntityState now) => kind switch
        {
            EntityKind.Door when IsOpen(index) && was.State is DoorState.Shut or DoorState.Locked && IsOpen(index) => CopLine.Door,
            EntityKind.Window when now.State == 1 && was.State == 0 => CopLine.Window,
            EntityKind.Wall when now.State == 1 && was.State == 0 => CopLine.Wall,
            // Nobody misses a watch. A gap where the TV was is something else.
            EntityKind.Loot when was.State == LootState.Loose && House.Loot[index].Size != LootSize.Small && (now.State != LootState.Loose || (now.Position - was.Position).Length() > 0.5f) => CopLine.Gone,
            EntityKind.Appliance when now.State != was.State && IsRunning(index) => CopLine.On,
            _ => null,
        };

        /// <summary>Anything out of place that one of them can see makes the rooms next to it worth a look sooner.</summary>
        void NoticeClues(int cop)
        {
            if (PoliceTake == null || Time < _copNotesAt[cop] || CopThinks[cop] is CopMind.Chase or CopMind.Down) return;
            _copNotesAt[cop] = Time + 0.5f;
            var eye = Cops[cop].Position + Vector3.UnitY * EyeHeight;
            foreach (var (kind, index, id) in Everything())
            {
                if (_noticed.Contains(id) || !(ClueOf(kind, index, _asBuilt[id], States[id]) is { } line)) continue;
                var at = _asBuilt[id].Position;
                var way = Flat(at - eye);
                if (way.Length() > NoticesFrom || Math.Abs(at.Y - eye.Y) > 2.2f || Vector3.Dot(way, HouseLayout.Facing(Cops[cop].Yaw)) < 0) continue;
                // From just this side of it, since a wall doesn't hide its own hole.
                var near = at - (way.Length() < 0.6f ? Vector3.Zero : way / way.Length() * 0.4f);
                near.Y = Math.Max(near.Y, HouseLayout.StoryOf(at.Y) * HouseLayout.StoryHeight + 1);
                if (Solid.Hides(eye, near)) continue;
                _noticed.Add(id);
                foreach (int room in RoomsBy(at))
                    _clues[room] = (_clues.TryGetValue(room, out int had) ? had : 0) + 1;
                Say(cop, line);
            }
        }

        IEnumerable<int> RoomsBy(Vector3 at)
        {
            int story = HouseLayout.StoryOf(at.Y);
            return new[] { Vector3.Zero, Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ }.Select(off => at + off * 0.6f)
                .Select(p => new Tile((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z), story)).Select(t => _rooms.FindIndex(r => r.Contains(t))).Where(r => r >= 0).Distinct();
        }

        // Where they'd hide

        const float SpotLook = 0.8f;

        /// <summary>Which places they pick. The server's is different every time, or everybody would learn the corner they never check.</summary>
        public Random CopLuck { get; set; } = new Random(34);

        /// <summary>
        /// A couple of the places in a room somebody might be hiding: corners, beside the furniture, and anywhere that can't be seen from the
        /// middle. Which ones is luck, so hiding's a gamble and not a sure thing either way.
        /// </summary>
        List<Vector3> HidingSpots(int cop, int room)
        {
            var tiles = _rooms[room];
            int most = tiles.Count > 12 ? 2 : tiles.Count >= 6 ? 1 : 0;
            if (most == 0) return new List<Vector3>();
            var map = _copLegs[cop].Map;
            var here = Cops[cop].Position;
            var eye = here + Vector3.UnitY * EyeHeight;
            var all = new HashSet<Tile>(tiles);
            bool Suits(Tile t)
            {
                if (!map.CanStand(t) || Flat(t.Center - here).Length() < SeenHidden) return false;
                bool x = !all.Contains(new Tile(t.X + 1, t.Z, t.Y)) || !all.Contains(new Tile(t.X - 1, t.Z, t.Y)), z = !all.Contains(new Tile(t.X, t.Z + 1, t.Y)) || !all.Contains(new Tile(t.X, t.Z - 1, t.Y));
                return x && z || Solid.Hides(eye, t.Center + Vector3.UnitY * 0.6f);
            }
            return tiles.Where(Suits).OrderBy(_ => CopLuck.Next()).Take(most).Select(map.PointOf).ToList();
        }

        // Traps

        const float MakesSafe = 1.5f, MakesSafeRunning = 0.5f; // seconds

        Dictionary<Tile, List<(EntityKind kind, int index)>> _trapsOn;
        readonly Dictionary<int, int> _madeSafe = new Dictionary<int, int>(); // what the police saw to, and how it was before

        /// <summary>The police took care of this one, and it goes back how it was when they leave.</summary>
        public bool IsMadeSafe(int entity) => _madeSafe.ContainsKey(entity);

        bool IsLive(EntityKind kind, int index) => kind switch
        {
            EntityKind.Tripwire => Armed && StateOf(kind, index) == 0,
            EntityKind.Snare => !Disarmed && StateOf(kind, index) == 0,
            _ => Armed && (StateOf(kind, index) & (FloorState.Cut | FloorState.Planked)) == 0,
        };

        /// <summary>A trap on this tile that'd go off under them, or -1. They never walk into one: they stop and see to it. (docs/plan-cops.md)</summary>
        int TrapOn(Tile tile)
        {
            if (_trapsOn == null)
            {
                _trapsOn = new Dictionary<Tile, List<(EntityKind, int)>>();
                void Add(Tile t, EntityKind kind, int index)
                {
                    if (!_trapsOn.TryGetValue(t, out var here)) _trapsOn[t] = here = new List<(EntityKind, int)>();
                    here.Add((kind, index));
                }
                for (int i = 0; i < House.Plates.Count; i++) Add(House.Plates[i], EntityKind.Plate, i);
                for (int i = 0; i < House.Tripwires.Count; i++) Add(House.Tripwires[i].Tile, EntityKind.Tripwire, i);
                for (int i = 0; i < House.Snares.Count; i++) Add(House.Snares[i], EntityKind.Snare, i);
                for (int i = 0; i < House.ElectricFloors.Count; i++) Add(House.ElectricFloors[i], EntityKind.ElectricFloor, i);
            }
            if (_trapsOn.TryGetValue(tile, out var traps))
                foreach (var (kind, index) in traps)
                    if (IsLive(kind, index)) return Id(kind, index);
            return -1;
        }

        /// <summary>Set off or cut so that nothing it's wired to hears about it: nobody dies of what a cop did.</summary>
        void MakeSafe(int id)
        {
            var (kind, index) = (Entities[id].Kind, Entities[id].Index);
            if (PoliceTake == null || !IsLive(kind, index)) return; // the server says so, if they did
            int was = States[id].State;
            _madeSafe[id] = was & ~FloorState.On;
            Set(kind, index, kind is EntityKind.Tripwire or EntityKind.Snare ? FloorState.Spent : was | FloorState.Cut);
            ResidentDid.Add(id);
            Write("The police made a " + (kind switch { EntityKind.Tripwire => "tripwire", EntityKind.Snare => "snare", EntityKind.Plate => "pressure plate", _ => "electric floor" }) + " safe");
        }

        /// <summary>They've gone, and whatever they saw to is ready again. What the burglar set off isn't.</summary>
        void Rearm()
        {
            if (_madeSafe.Count == 0 || PoliceTake == null) return;
            foreach (var (id, was) in _madeSafe.Select(m => (m.Key, m.Value)).ToList())
            {
                States[id].State = was;
                ResidentDid.Add(id);
            }
            _madeSafe.Clear();
            Write("The traps the police made safe are ready again");
        }

        // How many come, and who each of them is after

        /// <summary>How many were sent. Two for one burglar, and one more for each after that.</summary>
        public int CopsSent { get; private set; } = Responders;

        const float MoreTake = 20; // seconds for another car, once one of them's been shoved
        float _moreAt = -1;
        bool _calledMore;

        /// <summary>Somebody laid hands on one of them. Another car comes, once.</summary>
        void CallMore()
        {
            if (_calledMore || PoliceTake == null) return;
            _calledMore = true;
            if (PoliceHere) _moreAt = Time + MoreTake;
        }

        void MoreArrive()
        {
            if (_moreAt < 0 || Time < _moreAt || PoliceGaveUp) return;
            _moreAt = -1;
            PickSpots(now: true);
            int had = CopsSent;
            for (int i = had; i < Math.Min(MostCalled, had + 2); i++) PullUp(i);
            if (CopsSent > had) Write("More police got here");
        }

        /// <summary>Still in there, and robbing it. Customers are nobody's business.</summary>
        bool IsStill(int robber) => robber >= 0 && robber < Robbers.Count && !Robbers[robber].Left && !Robbers[robber].Customer && Robbers[robber].Outcome == Outcome.InProgress;

        /// <summary>Whether it's the acting burglar this one's after.</summary>
        bool IsAfterMe(int cop) => Robbers.Count == 1 || _copAfter[cop] == Acting;

        /// <summary>Who one of them has their mind on: whoever they're chasing, or else whoever the others aren't.</summary>
        int TargetOf(int cop)
        {
            if (Robbers.Count == 1) return 0;
            if (IsStill(_copAfter[cop])) return _copAfter[cop];
            if (CopThinks[cop] is CopMind.Chase or CopMind.Lost) CopThink(cop, CopMind.Search); // whoever it was is out of it
            _copAfter[cop] = -1;
            return Enumerable.Range(0, Robbers.Count).Where(IsStill)
                .OrderBy(r => Enumerable.Range(0, MostCops).Count(c => c != cop && IsHere(c) && _copAfter[c] == r)).ThenByDescending(r => Robbers[r].CopThreat).DefaultIfEmpty(Acting).First();
        }

        /// <summary>
        /// They've got eyes on the acting burglar. Everybody comes for one on their own. A crew gets two each, so there's somebody for the
        /// rest of them to worry about. One who's guarding the van only leaves it for somebody they can see.
        /// </summary>
        void ComeForMe()
        {
            int most = Crowd > 1 ? 2 : MostCops, on = Enumerable.Range(0, MostCops).Count(c => IsHere(c) && CopThinks[c] == CopMind.Chase && IsAfterMe(c));
            foreach (int cop in Enumerable.Range(0, MostCops).OrderBy(c => Me.CopSees[c] ? 0 : 1))
            {
                if (!IsHere(cop) || CopThinks[cop] is CopMind.Waiting or CopMind.Leave or CopMind.Gone or CopMind.Down || Time < _copDetour[cop]) continue;
                if (CopThinks[cop] == CopMind.Chase)
                {
                    // Somebody else has to be closer, louder, or carrying more before they'll drop whoever they're on.
                    if (IsAfterMe(cop) || !Me.CopSees[cop] || !IsStill(_copAfter[cop]) || Me.CopThreat < Robbers[_copAfter[cop]].CopThreat + Sticky) continue;
                }
                else if (!Me.CopSees[cop] && (on >= most || CopThinks[cop] == CopMind.Van && cop == VanGuard)) continue;
                _copAfter[cop] = Acting;
                CopThink(cop, CopMind.Chase);
                on++;
            }
        }

        /// <summary>The one who stays with the van, when there are enough of them to spare one.</summary>
        const int VanGuard = 2;

        // Shoving one

        public const int CopDownFor = 2; // seconds
        const float CopShoveLeeway = 1.2f; // meters, since a game has them where they were a moment ago

        /// <summary>One the burglar could shove right now, or -1.</summary>
        public int CopInReach
        {
            get
            {
                if (Over || Proving || !MayRob || IsDown || Grabbed || HasBothHandsFull || !CopsAbout || Me.Time < Me.ShovedCopAt + ShoveRest) return -1;
                var me = States[Me.Id].Position;
                int best = -1;
                float nearest = ShoveReach + (PoliceTake != null ? CopShoveLeeway : 0);
                for (int i = 0; i < MostCops; i++)
                {
                    if (!IsCopOut(i) || CopThinks[i] == CopMind.Down || Math.Abs(Cops[i].Position.Y - me.Y) > 1.1f) continue;
                    float far = Flat(Cops[i].Position - me).Length();
                    if (far < nearest && !Solid.Hides(Cops[i].Position + Vector3.UnitY, me + Vector3.UnitY, true, true)) (best, nearest) = (i, far);
                }
                return best;
            }
        }

        /// <summary>One of them has a hand on the burglar, and it's a moment from being over.</summary>
        public bool CopHasHold => CopsAbout && Enumerable.Range(0, MostCops).Any(c => IsCopOut(c) && (CopMode)Cops[c].State == CopMode.Cuffing && Flat(Cops[c].Position - States[Me.Id].Position).Length() < ShoveReach);

        /// <summary>Puts one of them on the floor for a couple of seconds. It's a lot worse than whatever they came for.</summary>
        public bool TryShoveCop()
        {
            int cop = CopInReach;
            if (cop < 0) return false;
            TurnBurglar();
            Me.ShovedCopAt = Me.Time;
            Me.ShovedCops++;
            Me.CopThreat += ShoveThreat;
            (CopsOnTo, Me.CopsKnow, Me.LastKnown, Me.KnownAt, _lastSeen) = (true, true, States[Me.Id].Position, Time, Time);
            _copAfter[cop] = Acting;
            CopThink(cop, CopMind.Down);
            Cops[cop].State = (int)CopMode.Down;
            Write("Somebody shoved a cop over");
            Say(cop, CopLine.Shoved);
            CallMore();
            Did?.Invoke("shovecop");
            return true;
        }
    }
}
