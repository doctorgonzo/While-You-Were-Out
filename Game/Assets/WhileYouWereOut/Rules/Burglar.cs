using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace WhileYouWereOut.Rules
{
    /// <summary>What one of ours comes for.</summary>
    public enum Wants { TheBest, TheNearest, TheTv, TheWorst, ThePresents }

    /// <summary>One of our own burglars: what he's like, and what he wears. Players never see the name.</summary>
    public sealed class Crook
    {
        public readonly int Id; // never changes, since it's how the cards and the tapes know him
        public readonly string Name, Outfit;

        public Wants Wants { get; private set; }

        /// <summary>How fast he goes on the way in, and how long he stands looking at a thing before he grabs it.</summary>
        public float Speed { get; private set; } = 2.6f;
        public float Dithers { get; private set; } = 1;

        /// <summary>What going through a window or opening an outside door is worth avoiding, in quarters of a meter of walking.</summary>
        public float WindowPrice { get; private set; } = 2000;
        public float DoorPrice { get; private set; } = 1;

        /// <summary>An alarm makes him settle for one thing.</summary>
        public bool ScaresEasily { get; private set; }

        /// <summary>Goes quietly, starts with the power, and walks around every trap that shows.</summary>
        public bool IsCareful { get; private set; }

        /// <summary>Uses everything, and puts things back in the wrong rooms.</summary>
        public bool MessesAbout { get; private set; }

        /// <summary>Has a look in the fridge, and sits down to watch TV before he takes anything.</summary>
        public bool Lingers { get; private set; }

        /// <summary>Only comes when the Christmas decorations are up.</summary>
        public bool IsSeasonal { get; private set; }

        /// <summary>
        /// Not a person. He sees in the dark, sniffs the place out, walks around the traps that show, takes three things, and has a laugh
        /// at the camera. He only comes for people who've been robbing. (docs/plan-santa.md)
        /// </summary>
        public bool IsMonster { get; private set; }

        /// <summary>How many things he'll take, at the most.</summary>
        public int Takes => IsMonster ? 3 : 2;

        public string Tools { get; private set; } = "";

        Crook(int id, string name, int outfit) : this(id, name, Outfits.Job[outfit]) { }
        Crook(int id, string name, string outfit) => (Id, Name, Outfit) = (id, name, outfit);

        public bool IsAround(DateTime utc) => !IsSeasonal || Season.IsChristmas(utc);

        /// <summary>Has a house on the street, whether or not there's anything stolen in it.</summary>
        public bool HasHome(DateTime utc) => IsAround(utc) && !IsMonster;

        public static Crook Krampus => All.First(c => c.IsMonster);

        /// <summary>How likely he is to be the one who comes, going by how many different places somebody's robbed since December began.</summary>
        public static double KrampusShare(int robbed) => Math.Min(0.5, robbed * 0.1);

        const double SeasonalShare = 0.25;

        /// <summary>
        /// Whose turn it is to rob somebody. The first tape anybody gets has to have something on it, so it isn't whoever cuts the power
        /// or walks off with the TV.
        /// </summary>
        public static Crook Next(DateTime utc, bool isFirst, Random luck)
        {
            var could = All.Where(c => c.IsAround(utc) && !c.IsMonster && (!isFirst || !c.IsCareful && c.Wants != Wants.TheTv)).ToLookup(c => c.IsSeasonal);
            var from = could[luck.NextDouble() < SeasonalShare && could[true].Any()].ToList();
            return from[luck.Next(from.Count)];
        }

#pragma warning disable UAL0010, UAL0013 // the list never changes, so there's nothing to clean up
        public static readonly Crook[] All =
        {
            new Crook(1, "the amateur", 0) { Dithers = 2.5f, ScaresEasily = true },
            new Crook(2, "the smasher", Outfits.Job.Length - 1) { Wants = Wants.TheNearest, Speed = 5.8f, Dithers = 0.2f, WindowPrice = 1, DoorPrice = 400 },
            new Crook(3, "the pro", 1) { Speed = 2.2f, Dithers = 0.6f, WindowPrice = 120, IsCareful = true, Tools = Toolbelt.Write(new Dictionary<string, int> { [Toolbelt.Picks] = 2 }) },
            new Crook(4, "the TV guy", 2) { Wants = Wants.TheTv, Speed = 3.4f, Dithers = 1.2f },
            new Crook(5, "the houseguest", 3) { Wants = Wants.TheWorst, Dithers = 1.5f, MessesAbout = true },
            new Crook(6, "the mall Santa", Outfits.BadSanta) { Wants = Wants.ThePresents, Speed = 1.9f, Dithers = 1.6f, Lingers = true, IsSeasonal = true },
            new Crook(7, "Krampus", Outfits.Krampus) { Speed = 5.2f, Dithers = 0.8f, WindowPrice = 1, DoorPrice = 400, IsMonster = true, IsSeasonal = true },
        };
#pragma warning restore UAL0010, UAL0013
    }

    /// <summary>
    /// Plays a whole break-in for one of our own. He sends a Referee the same lines a player's game would, so he can't do
    /// anything a player couldn't, and it comes out as the same kind of tape. He knows his way around, but to most of them a floor's a floor.
    /// </summary>
    public sealed class Burglar
    {
        const float Step = 0.25f, Dt = 0.05f, Loaded = 2.3f, Away = 5.8f, ArmsLength = 1.4f, ClimbTime = 1, Longest = 240;
        const int From = -24, To = 80; // quarters of a meter, either way

        readonly Crook _who;
        readonly Referee _referee;
        readonly Random _luck;
        readonly Solids _solids;
        readonly StringBuilder _reports = new StringBuilder();
        readonly HashSet<Tile> _knows; // nobody falls for the same trap twice
        readonly HashSet<Tile> _learned = new HashSet<Tile>();
        Vector3 _at;
        float _yaw, _fall;

        BreakIn Job => _referee.Job;

        /// <summary>Everything he did, as a player's game would have said it.</summary>
        public string Reports => _reports.ToString();

        /// <summary>The traps he found out about the hard way, for next time.</summary>
        public IEnumerable<Tile> Learned => _learned;

        Burglar(Crook who, Referee referee, int seed, IEnumerable<Tile> knows)
        {
            (_who, _referee, _luck) = (who, referee, new Random(seed));
            // If it's been taken out since, there's nothing to walk around.
            var traps = TrapsIn(referee.Job.House).SelectMany(t => t).ToHashSet();
            _knows = knows.Where(traps.Contains).ToHashSet();
            _solids = new Solids(referee.Job);
            _at = referee.Job.States[referee.Job.Me.Id].Position;
        }

        /// <summary>Sends him in. When it comes back the break-in's over, one way or another.</summary>
        public static Burglar Rob(Crook who, Referee referee, int seed, IEnumerable<Tile> knows = null)
        {
            var burglar = new Burglar(who, referee, seed, knows ?? Enumerable.Empty<Tile>());
            burglar.Rob();
            if (burglar.Job.Outcome == Outcome.Died) burglar.Learn(Tile.At(burglar._at));
            return burglar;
        }

        static IEnumerable<IEnumerable<Tile>> TrapsIn(HouseLayout house) => new[] { house.Pits, house.Trapdoors, house.ElectricFloors, house.Hangings.Select(h => h.Tile) };

        /// <summary>He remembers all of it, however many tiles it covers, and not only the one that got him.</summary>
        void Learn(Tile at)
        {
            foreach (var kind in TrapsIn(Job.House))
            {
                var all = kind.ToHashSet();
                var next = new Stack<Tile>(all.Where(t => t.Equals(at)));
                while (next.Count > 0)
                {
                    var t = next.Pop();
                    if (!all.Remove(t)) continue;
                    _knows.Add(t);
                    _learned.Add(t);
                    foreach (var beside in all.Where(o => o.Y == t.Y && Math.Abs(o.X - t.X) + Math.Abs(o.Z - t.Z) == 1)) next.Push(beside);
                }
            }
        }

        void Rob()
        {
            Wait(1 + (float)_luck.NextDouble());
            if (_who.IsCareful) CutPower();
            if (_who.MessesAbout) MessAbout();
            if (_who.Lingers) Linger();
            if (_who.IsMonster) SniffAround();
            int took = 0;
            for (int changes = 0; changes < 3 && took == 0 && !Job.Over; changes++) // if he can't get to it, he'll settle for something else
            {
                var map = Explore(true);
                var plan = Pick(map);
                if (plan.Count == 0 && changes == 0 && !_who.MessesAbout) LookAround(map);
                foreach (int loot in plan)
                {
                    if (Job.Held >= 0 && (HasHadEnough || !DropOff())) break;
                    if (Job.Over || Job.Chasing || _who.ScaresEasily && Job.AlarmAt >= 0 && took > 0) break;
                    if (!Grab(loot)) break;
                    took++;
                    if (_who.IsMonster && Job.Held < 0) Wait(2.2f, null, StuffsBasket);
                }
            }
            if (_who.IsMonster && took > 0) LaughAtCamera();
            // Shut in with no way out, he waits for whoever comes first.
            while (!Job.Over && Job.Time < Longest)
            {
                if (GoTo(Job.House.Start, Away))
                {
                    if (Job.Held >= 0) Do("load");
                    Wait(Math.Max(0.4f, Job.VanTakes));
                    Do("drive");
                }
                else Wait(2);
            }
            if (!Job.Over) _referee.Abandon();
        }

        /// <summary>Out to the curb with what's in his hands, before he comes back for more.</summary>
        bool DropOff()
        {
            if (!GoTo(Job.House.Start, Away)) return false;
            if (Job.Held >= 0) Do("load"); // unless something got him on the way
            Wait(0.4f);
            return !Job.Over && Job.Held < 0;
        }

        bool Grab(int loot)
        {
            var at = Job.House.Loot[loot].Position;
            // Something big has to go out of a door, so he picks it up from a side there's a door on.
            var within = Job.House.Loot[loot].Size == LootSize.Small ? null : Explore(false, null, Job.House.Start);
            if (!GoTo(at, _who.Speed, within)) return false;
            Wait(Math.Max(_who.Dithers, Job.House.Loot[loot].HoldSeconds + 0.2f), at, _who.IsMonster ? Sniffs : RobberFlags.None);
            for (int i = 0; i < 20 && !Job.CanTake(loot) && !Job.Over; i++) Wait(0.2f, at);
            return Job.CanTake(loot) && _referee.CanTouch(EntityKind.Loot, loot) && Do($"take {loot}");
        }

        /// <summary>Goes for the breaker box, or for whatever looks like one.</summary>
        void CutPower()
        {
            var house = Job.House;
            var boxes = Enumerable.Range(0, house.Gears.Count).Where(i => house.Gears[i].Kind == GearKind.Breaker || house.Gears[i].Kind == GearKind.Decoy).ToList();
            if (boxes.Count == 0) return;
            var map = Explore(true);
            var nearest = boxes.Select(i => (i, way: map.WayTo(house.Gears[i].Mount))).Where(b => b.way != null).OrderBy(b => map.CostOf(b.way)).Select(b => b.i).DefaultIfEmpty(-1).First();
            if (nearest < 0 || !GoTo(house.Gears[nearest].Mount, _who.Speed)) return;
            Wait(0.8f, house.Gears[nearest].Mount);
            if (_referee.CanTouch(EntityKind.Gear, nearest) && Job.IsInReach(EntityKind.Gear, nearest) && !Job.IsDown) Do($"flip {nearest}");
            Wait(0.6f);
        }

        // Making himself at home

        bool HearsSirens => !Job.QuietPolice && Job.Time >= Job.PoliceAt - Police.SirensFor;
        bool HasHadEnough => Job.Over || Job.Time > 110 || HearsSirens || Job.Chasing;

        /// <summary>One thing after another, whichever's closest, with a couple of them carried off to the wrong room.</summary>
        void MessAbout()
        {
            var left = Enumerable.Range(0, Job.Appliances.Count).Where(i => Job.Appliances[i].Id != "cash_register").ToList();
            bool moved = false;
            for (int done = 0; done < 8 && left.Count > 0 && !HasHadEnough; done++)
            {
                var map = Explore(true, left.Select(i => Job.Appliances[i].Position).ToList());
                var (next, way) = left.Select(i => (i, way: map.WayTo(Job.Appliances[i].Position))).Where(a => a.way != null).OrderBy(a => map.CostOf(a.way)).FirstOrDefault();
                if (way == null) break;
                left.Remove(next);
                if (GoTo(Job.Appliances[next].Position, _who.Speed)) Use(next);
                if (done == 1 || done == 4) moved |= MoveSomething();
            }
            if (!moved) moved = MoveSomething();
            if (!moved && left.Count == Job.Appliances.Count) LookAround(Explore(true));
        }

        /// <summary>
        /// What Krampus is up to while he's standing still. A tape only has room for what a player can do, and he never carries a light,
        /// so with him these mean something else. (RobberBody)
        /// </summary>
        public const RobberFlags Sniffs = RobberFlags.Crouched, StuffsBasket = RobberFlags.Light, Laughs = RobberFlags.Crouched | RobberFlags.Light;

        void SniffAround()
        {
            if (Explore(true).WayInside(Job.House) is { } way && Follow(way, _who.Speed)) Wait(2.5f, null, Sniffs);
        }

        /// <summary>He goes and stands where it can see all of him, close up, and looks right into it.</summary>
        void LaughAtCamera()
        {
            if (HasHadEnough || !Job.Powered) return;
            var cameras = Job.House.Cameras.Where((c, i) => Job.StateOf(EntityKind.Camera, i) == 0).ToList();
            var map = Explore(false);
            var (_, spot, camera) = (from c in cameras
                                     from f in map.Found.Values
                                     where Job.House.IsInside(f.at) && HouseLayout.StoryOf(f.at.Y) == HouseLayout.StoryOf(c.Position.Y)
                                     let off = f.at + Vector3.UnitY * 1.2f - c.Position
                                     where off.Length() > 2 && off.Length() < 4.5f && Vector3.Dot(Vector3.Normalize(off), Vector3.Normalize(c.LookAt - c.Position)) > 0.9f && !_solids.Hides(c.Position, f.at + Vector3.UnitY * 1.2f)
                                     select (f.far, f.at, c)).OrderBy(s => s.far).ThenBy(s => s.at.X).ThenBy(s => s.at.Z).FirstOrDefault();
            if (camera == null || !GoTo(spot, _who.Speed) || HasHadEnough) return;
            Wait(2.2f, camera.Position, Laughs);
        }

        /// <summary>
        /// The same house with coal where each thing was, and his card on the wall. They're only for looks, so the house doesn't have to be
        /// proved again. Null if he got nothing.
        /// </summary>
        public static string LeaveCoal(string text, IEnumerable<LootDef> stolen)
        {
            if (text == null) return null;
            var house = HouseFile.Read(text);
            var coal = stolen.Where(l => !l.InVault).Select(l => l.OnWall ? OnFloor(l.Position + HouseLayout.Facing(l.Yaw) * 0.35f) : l.Position)
                .Where(p => house.Floors.Contains(Tile.At(p))).Take(HouseLayout.MostCoal).ToList();
            if (coal.Count == 0) return null;
            house.Coal.Clear();
            house.Coal.AddRange(coal);
            house.Card = CardSpot(house, coal[0]);
            return HouseFile.Write(house);
        }

        static Vector3 OnFloor(Vector3 p) => new Vector3(p.X, HouseLayout.StoryOf(p.Y) * HouseLayout.StoryHeight, p.Z);

        /// <summary>The nearest bit of wall with nothing on it or in front of it, on the same floor.</summary>
        static (Vector3 at, float yaw)? CardSpot(HouseLayout house, Vector3 near)
        {
            int story = HouseLayout.StoryOf(near.Y);
            var things = house.Furniture.Cast<Placed>().Concat(house.Loot.Where(l => !l.InVault && l.Inside == null)).Where(t => HouseLayout.StoryOf(t.Position.Y) == story && Catalog.Find(t.Id)?.Flat != true)
                .Select(t => (at: t.Position, reach: Math.Max(t.Box.X, t.Box.Z) / 2)).Concat(house.Gears.Select(g => (at: g.Mount, reach: 0.3f))).Concat(house.Cameras.Select(c => (at: c.Mount, reach: 0.2f)));
            if (house.HasAlarmPanel) things = things.Append((at: house.AlarmPanel, reach: 0.2f));
            var taken = things.Where(t => HouseLayout.StoryOf(t.at.Y) == story).ToList();
            var spots = from e in house.Edges
                        where e.IsWall && e.Y == story
                        from way in new[] { e.Normal, -e.Normal }
                        where house.Floors.Contains(Tile.At(e.Center + way * 0.5f))
                        let at = e.Center + way * 0.12f + Vector3.UnitY * 1.5f // it's thin, and any closer it's behind the wallpaper
                        where taken.All(t => new Vector2(t.at.X - at.X, t.at.Z - at.Z).Length() > t.reach + 0.25f)
                        orderby (at - near).Length(), at.X, at.Z
                        select (at, HouseLayout.YawOf(way));
            return spots.Select(s => ((Vector3, float)?)s).FirstOrDefault();
        }

        /// <summary>A snack, and then whatever's on.</summary>
        void Linger()
        {
            foreach (var isIt in new Func<Appliance, bool>[] { a => a.Id.Contains("fridge"), a => a.IsTv })
            {
                if (HasHadEnough) return;
                var those = Enumerable.Range(0, Job.Appliances.Count).Where(i => isIt(Job.KindOf(i))).ToList();
                if (those.Count == 0) continue;
                var map = Explore(true, those.Select(i => Job.Appliances[i].Position).ToList());
                var (which, way) = those.Select(i => (i, way: map.WayTo(Job.Appliances[i].Position))).Where(a => a.way != null).OrderBy(a => map.CostOf(a.way)).FirstOrDefault();
                if (way != null && GoTo(Job.Appliances[which].Position, _who.Speed)) Use(which);
            }
        }

        void Use(int appliance)
        {
            var thing = Job.Appliances[appliance];
            var kind = Job.KindOf(appliance);
            bool CanTouch() => Job.CanUse(appliance) && _referee.CanTouch(EntityKind.Appliance, appliance);
            Wait(1, thing.Position);
            bool here = !(thing is LootDef loot) || Job.States[Job.Id(EntityKind.Loot, Job.House.Loot.IndexOf(loot))] is var state && state.State == LootState.Loose && state.Position == loot.Position;
            if (here && kind.Runs && (!kind.Electric || Job.Powered) && (kind.IsLamp || !Job.IsRunning(appliance)) && CanTouch()) Do($"use {appliance}");
            if (kind.IsTv && Job.IsRunning(appliance)) Wait(7, thing.Position, RobberFlags.Crouched); // sees what's on
            if (!here || kind.Hides == null || kind.Id == "toilet") return;
            Wait(BreakIn.SearchTime + 0.3f, thing.Position);
            if (CanTouch() && !Job.IsOpened(thing)) Do($"open {appliance}"); // and he won't be shutting it
            Wait(1, thing.Position);
        }

        /// <summary>Picks something up, takes it to another room and leaves it there.</summary>
        bool MoveSomething()
        {
            if (HasHadEnough) return false;
            var house = Job.House;
            var map = Explore(true);
            var movable = Enumerable.Range(0, house.Loot.Count).Where(i => house.Loot[i] is { InVault: false, Inside: null, OnWall: false, StaysPut: false, IsSafe: false } l && l.Size != LootSize.Small && l.Id != Catalog.Phone &&
                Job.StateOf(EntityKind.Loot, i) == LootState.Loose && Job.States[Job.Id(EntityKind.Loot, i)].Position == l.Position && map.WayTo(l.Position) != null).ToList();
            if (movable.Count == 0) return false;
            int loot = movable[_luck.Next(movable.Count)];
            if (!Grab(loot)) return false;
            var item = house.Loot[loot];
            // Somewhere it fits, and a good way from where it was.
            var spots = Explore(false).Found.Values.Select(f => f.at).Where(p => house.IsInside(p) && MathF.Abs(p.Y - HouseLayout.StoryOf(p.Y) * HouseLayout.StoryHeight) < 0.05f && (p - item.Position).Length() > 4)
                .OrderBy(p => p.X).ThenBy(p => p.Z).ThenBy(p => p.Y).ToList();
            for (int tries = 0; tries < 40 && spots.Count > 0 && !HasHadEnough; tries++)
            {
                var landing = spots[_luck.Next(spots.Count)];
                landing.Y = HouseLayout.StoryOf(landing.Y) * HouseLayout.StoryHeight;
                float yaw = 90 * _luck.Next(4);
                if (HouseRules.WhyNotFit(house, item.Box, landing, yaw) != null) continue;
                if (GoTo(landing, _who.Speed)) PutDown(landing, yaw);
                break;
            }
            if (Job.Held >= 0 && !Job.Over) PutDown(_at, _yaw);
            return true;
        }

        void PutDown(Vector3 landing, float yaw)
        {
            while (Job.IsDown && !Job.Over) Wait(0.2f);
            if (Job.Over || Job.Held < 0) return;
            Wait(0.4f, landing);
            Do(FormattableString.Invariant($"drop {landing.X:0.###} {landing.Y:0.###} {landing.Z:0.###} {yaw:0.#}"));
            Wait(0.6f, landing);
        }

        /// <summary>
        /// The same house with everything left how he left it: what he moved, and what he turned on. Nothing's moved that would
        /// mean proving the house again. Null if there's no difference.
        /// </summary>
        public static string LeaveMess(string text, BreakIn job)
        {
            if (text == null) return null;
            bool proved = HouseFile.Read(text).Proved, changed = false;
            for (int i = 0; i < job.Appliances.Count; i++)
            {
                var now = HouseFile.Read(text);
                int state = job.StateOf(EntityKind.Appliance, i) & ~Appliance.Open;
                if (state == Appliance.StateOf(job.Appliances[i]) || !Appliance.Leave(now, Appliance.NameOf(job.Appliances[i]), state)) continue;
                (text, changed) = (HouseFile.Write(now), true);
            }
            for (int i = 0; i < job.House.Loot.Count; i++)
            {
                var item = job.House.Loot[i];
                var state = job.States[job.Id(EntityKind.Loot, i)];
                if (state.State != LootState.Loose || item.InVault || state.Position == item.Position) continue;
                HouseLayout was = HouseFile.Read(text), now = HouseFile.Read(text);
                var moved = now.Loot.Find(l => l.Id == item.Id && l.Inside == null && (l.Position - item.Position).Length() < 0.01f);
                if (moved == null) continue;
                (moved.Position, moved.Yaw) = (state.Position, state.Yaw);
                if (HouseRules.Refusal(now) != null || proved && !Rearranged.StillProved(was, now)) continue;
                now.Proved = proved;
                (text, changed) = (HouseFile.Write(now), true);
            }
            return changed ? text : null;
        }

        /// <summary>One or two things, or three for Krampus, in the order he'll take them. Never the vault, a safe, or anything that might have something hidden in it.</summary>
        List<int> Pick(Map map)
        {
            var house = Job.House;
            var wanted = new List<(int loot, float far)>();
            Map byDoor = null;
            for (int i = 0; i < house.Loot.Count; i++)
            {
                var l = house.Loot[i];
                // Nobody breaks in for the phone.
                if (l.InVault || l.Inside != null || l.Room > 0 || l.StaysPut || l.Value <= 0 || Catalog.IsPhone(l.Id) || map.WayTo(l.Position) is not { } way) continue;
                // It won't go out of a window, so there has to be a door.
                if (l.Size != LootSize.Small && (byDoor ??= Explore(false, null, house.Start)).WayTo(l.Position) == null) continue;
                if (_who.Wants == Wants.TheTv && Appliance.Of(l.Id)?.IsTv != true || _who.Wants == Wants.TheWorst && l.Size != LootSize.Small) continue;
                wanted.Add((i, map.CostOf(way)));
            }
            if (wanted.Count == 0) return new List<int>();
            bool IsPresent(int loot) => _who.Wants == Wants.ThePresents && house.Loot[loot].Id.StartsWith("present_");
            if (_who.IsMonster)
            {
                // The three best, whatever size they are. What fits in his basket comes first, and the rest are a trip each.
                return wanted.OrderByDescending(w => house.Loot[w.loot].Value).ThenBy(w => w.loot).Take(_who.Takes).OrderBy(w => house.Loot[w.loot].Size == LootSize.Small ? 0 : 1).Select(w => w.loot).ToList();
            }
            var first = _who.Wants == Wants.TheNearest ? wanted.OrderBy(w => w.far).First() : wanted.OrderByDescending(w => IsPresent(w.loot)).ThenBy(w => house.Loot[w.loot].Value * (_who.Wants == Wants.TheWorst ? 1 : -1)).First();
            var plan = new List<int> { first.loot };
            if (_who.Wants == Wants.TheTv || _who.Wants == Wants.TheWorst) return plan; // that's all he came for
            // A second one has to fit in a pocket, and he picks it up before his hands are full.
            if (_luck.NextDouble() < 0.6)
            {
                var small = wanted.Where(w => w.loot != first.loot && house.Loot[w.loot].Size == LootSize.Small);
                var second = _who.Wants == Wants.TheNearest ? small.Where(w => w.far < first.far + 16).OrderBy(w => w.far) : small.OrderByDescending(w => IsPresent(w.loot)).ThenByDescending(w => house.Loot[w.loot].Value);
                foreach (var (loot, _) in second.Take(1)) plan.Insert(0, loot);
            }
            return plan;
        }

        /// <summary>Nothing he can get at. He has a look anyway.</summary>
        void LookAround(Map map)
        {
            if (map.WayInside(Job.House) is not { } way || !Follow(way, _who.Speed)) return;
            Wait(1.5f, _at + new Vector3(1, 0, 1));
            var rooms = Explore(true).Found.Values.Select(f => f.at).Where(Job.House.IsInside).OrderBy(p => p.X).ThenBy(p => p.Z).ThenBy(p => p.Y).ToList();
            for (int i = 0; i < 2 && rooms.Count > 0 && !HasHadEnough; i++)
                if (GoTo(rooms[_luck.Next(rooms.Count)], _who.Speed)) Wait(1.5f, _at + new Vector3(_luck.Next(-1, 2), 0, _luck.Next(-1, 2)));
        }

        // What he does with his hands and feet

        int _did;
        const int MostHeDoes = 40_000; // over half an hour of steps

        bool Do(string line)
        {
            if (Job.Over) return false;
            // Nobody stays that long. If he's stuck on something, that's the end of it, or the server would wait for him forever.
            if (++_did > MostHeDoes)
            {
                _referee.Abandon();
                return false;
            }
            int refused = _referee.Refusals;
            _reports.Append(line).Append('\n');
            _referee.Hear(line, 1);
            _at = Job.States[Job.Me.Id].Position;
            return _referee.Refusals == refused;
        }

        bool Move(Vector3 to, Vector3 facing, RobberFlags flags = RobberFlags.None)
        {
            if (MathF.Abs(facing.X) + MathF.Abs(facing.Z) > 0.01f)
            {
                float turn = (HouseLayout.YawOf(facing) - _yaw + 540) % 360 - 180;
                _yaw = (_yaw + Math.Clamp(turn, -400 * Dt, 400 * Dt) + 360) % 360;
            }
            if (_who.IsCareful && Job.House.IsInside(to)) flags |= RobberFlags.Crouched;
            return Do(FormattableString.Invariant($"move {Dt} {to.X:0.###} {to.Y:0.###} {to.Z:0.###} {_yaw:0.#} 8 {(int)(_who.IsMonster ? flags : flags | RobberFlags.Light)}"));
        }

        void Wait(float seconds, Vector3? lookAt = null, RobberFlags flags = RobberFlags.None)
        {
            for (float t = 0; t < seconds && !Job.Over; t += Dt)
                if (!Fall()) Move(_at, lookAt is { } p ? p - _at : Vector3.Zero, flags);
        }

        /// <summary>True if there was nothing under him.</summary>
        bool Fall()
        {
            float support = _solids.Support(_at);
            if (_at.Y - support < (_fall > 0 ? 0.02f : 0.4f))
            {
                _fall = 0;
                return false;
            }
            if (_at.Y - support > 1.5f && _fall == 0) Learn(Tile.At(_at));
            _fall += 25 * Dt;
            Move(new Vector3(_at.X, Math.Max(support, _at.Y - _fall * Dt), _at.Z), Vector3.Zero, RobberFlags.Airborne);
            return true;
        }

        /// <summary>Goes somewhere, and thinks again if something shuts in front of him or he ends up where he didn't mean to be.</summary>
        bool GoTo(Vector3 goal, float speed, Map within = null)
        {
            for (int tries = 0; tries < 4 && !Job.Over; tries++)
            {
                while (!Job.Over && Fall()) { }
                if (Job.Over || Explore(Job.Held < 0, new[] { goal }, null, within).WayTo(goal, within) is not { } way) return false;
                if (Follow(way, speed)) return true;
                Wait(0.5f);
            }
            return false;
        }

        bool Follow(List<Node> way, float speed)
        {
            foreach (var next in way)
            {
                if (next.Window >= 0 && !Climb(next)) return false;
                for (int steps = 0; !Job.Over; steps++)
                {
                    if (steps > 400) return false;
                    if (Fall())
                    {
                        while (!Job.Over && Fall()) { }
                        return false; // he isn't where he thought he was
                    }
                    var off = new Vector3(next.At.X - _at.X, 0, next.At.Z - _at.Z);
                    float left = off.Length();
                    if (left < 0.02f) break;
                    if (Job.IsDown)
                    {
                        Move(_at, Vector3.Zero);
                        continue;
                    }
                    float pace = Job.HasBothHandsFull ? Loaded : speed;
                    var to = _at + off * Math.Min(1, pace * Dt / left);
                    if (_solids.StopsWalking(_at, to, -1) || _solids.StopsWalking(_at, new Vector3(next.At.X, _at.Y, next.At.Z), -1))
                    {
                        if (!OpenDoor(next.At) && !PickLock(next.At)) return false;
                        Wait(0.2f);
                        continue;
                    }
                    float ground = _solids.Support(to);
                    if (ground > _at.Y - 0.4f) to.Y = ground;
                    if (!Move(to, off)) return false;
                }
                if (Job.Over) return false;
            }
            return true;
        }

        bool OpenDoor(Vector3 toward) => DoorTo(toward, false) is var door && door >= 0 && Do($"door {door}");

        bool PickLock(Vector3 toward)
        {
            int door = DoorTo(toward, true);
            if (door < 0 || Toolbelt.Count(Job.Tools, Toolbelt.Picks) == 0) return false;
            Wait(BreakIn.PickTime + 0.3f, toward);
            return Job.CanPick(door) && _referee.CanTouch(EntityKind.Door, door) && Do($"pick {door}");
        }

        /// <summary>The shut door between here and there, or -1.</summary>
        int DoorTo(Vector3 toward, bool locked)
        {
            var between = (_at + toward) / 2 + Vector3.UnitY;
            return Enumerable.Range(0, Job.Doors.Count).Where(i => !Job.IsOpen(i) && Job.Doors[i].Kind != EdgeKind.SlamDoor && Job.IsLocked(i) == locked && Job.Doors[i].Y == HouseLayout.StoryOf(_at.Y) && (Job.Doors[i].Center + Vector3.UnitY - between).Length() < 1.2f)
                .OrderBy(i => (Job.Doors[i].Center + Vector3.UnitY - between).Length()).DefaultIfEmpty(-1).First();
        }

        bool Climb(Node next)
        {
            var from = _at;
            var way = new Vector3(next.At.X - from.X, 0, next.At.Z - from.Z);
            Wait(0.3f, next.At);
            if (Job.StateOf(EntityKind.Window, next.Window) == 0)
            {
                Wait(0.4f, next.At, RobberFlags.Swinging);
                while (Job.IsDown && !Job.Over) Wait(0.2f, next.At); // the dog got him first
                if (!Do($"window {next.Window}")) return false;
                Wait(0.3f, next.At);
            }
            for (int i = 0; i < 20 && !Job.CanClimb(next.Window); i++) Wait(0.2f, next.At);
            if (!Job.CanClimb(next.Window) || !Do($"climb {next.Window}")) return false;
            for (float t = Dt; t < ClimbTime + Dt / 2 && !Job.Over; t += Dt)
            {
                float part = Math.Min(1, t / ClimbTime), up = Math.Min(1, Math.Min(part, 1 - part) / 0.15f);
                var to = new Vector3(from.X, next.At.Y + (from.Y - next.At.Y) * (1 - part) + 0.95f * up, from.Z) + way * part;
                to.Y = Math.Max(to.Y, _solids.Support(new Vector3(to.X, _at.Y, to.Z))); // not through the sill
                if (!Move(to, way, RobberFlags.Airborne)) return false;
            }
            while (!Job.Over && Fall()) { }
            Wait(0.3f, next.At + way);
            return !Job.Over;
        }

        // Finding his way

        readonly struct Node
        {
            public readonly Vector3 At;
            public readonly int Window; // he goes through this one to get here, or -1
            public Node(Vector3 at, int window) => (At, Window) = (at, window);
        }

        sealed class Map
        {
            public readonly Dictionary<(int x, int z, int y), (float far, Vector3 at, (int x, int z, int y) before, int window)> Found = new Dictionary<(int, int, int), (float, Vector3, (int, int, int), int)>();
            public (int x, int z, int y) First;
            public Solids Solids;

            /// <summary>Close enough to touch it, or null if there's no way.</summary>
            public List<Node> WayTo(Vector3 goal, Map within = null) => Back(Found.Where(f => (within == null || within.Found.ContainsKey(f.Key)) && Touches(f.Value.at, goal)));

            public bool Touches(Vector3 at, Vector3 goal)
            {
                int story = HouseLayout.StoryOf(goal.Y);
                return new Vector2(at.X - goal.X, at.Z - goal.Z).Length() < ArmsLength && HouseLayout.StoryOf(at.Y) == story && MathF.Abs(at.Y - story * HouseLayout.StoryHeight) < 0.3f &&
                    !Solids.StopsWalking(at, new Vector3(goal.X, at.Y, goal.Z), -1);
            }

            public List<Node> WayInside(HouseLayout house) => Back(Found.Where(f => house.IsInside(f.Value.at)));

            public float CostOf(List<Node> way) => Found[KeyOf(way[way.Count - 1].At)].far;

            List<Node> Back(IEnumerable<KeyValuePair<(int x, int z, int y), (float far, Vector3 at, (int x, int z, int y) before, int window)>> ends)
            {
                var nearest = ends.OrderBy(f => f.Value.far).ThenBy(f => f.Key).Take(1).ToList();
                if (nearest.Count == 0) return null;
                var way = new List<Node>();
                for (var key = nearest[0].Key; ; key = Found[key].before)
                {
                    way.Add(new Node(Found[key].at, Found[key].window));
                    if (key == First) break;
                }
                way.Reverse();
                return way;
            }
        }

        static (int x, int z, int y) KeyOf(Vector3 p) => ((int)MathF.Floor(p.X / Step), (int)MathF.Floor(p.Z / Step), (int)MathF.Round(p.Y));

        /// <summary>
        /// Everywhere he could get to from here, as far as he can tell, and what it'd cost him. It stops at the first of the goals,
        /// and within is the only place it counts as getting to one.
        /// </summary>
        Map Explore(bool windows, IReadOnlyList<Vector3> goals = null, Vector3? start = null, Map within = null)
        {
            var house = Job.House;
            var plan = new BreakIn(house);
            for (int i = 0; i < plan.Doors.Count; i++)
            {
                var state = Job.States[Job.Id(EntityKind.Door, i)];
                if (state.State == DoorState.Shut && plan.Doors[i].Kind != EdgeKind.SlamDoor || state.State == DoorState.Locked && Toolbelt.Count(Job.Tools, Toolbelt.Picks) > 0) state.State = DoorState.Open;
                plan.Correct(EntityKind.Door, i, state);
            }
            // Not a trapdoor, since nobody can see those. The rest think a floor's a floor, and won't find out until they're on it.
            var avoids = new HashSet<Tile>(_knows);
            if (_who.IsCareful || _who.IsMonster) avoids.UnionWith(house.Pits.Concat(house.Plates).Concat(house.Tripwires.Select(t => t.Tile)).Concat(house.Snares).Concat(house.ElectricFloors));
            for (int i = 0; i < house.Pits.Count; i++) Cover(EntityKind.Pit, i);
            for (int i = 0; i < house.Trapdoors.Count; i++) Cover(EntityKind.Trapdoor, i);
            void Cover(EntityKind kind, int i)
            {
                var state = plan.States[plan.Id(kind, i)];
                state.State |= FloorState.Planked;
                plan.Correct(kind, i, state);
            }
            for (int i = 0; i < house.Loot.Count; i++) plan.Correct(EntityKind.Loot, i, Job.States[Job.Id(EntityKind.Loot, i)]);

            var solids = new Solids(plan);
            var shutOutside = new HashSet<(int, int, int, bool)>(plan.Doors.Where((d, i) => d.Kind == EdgeKind.FrontDoor && !Job.IsOpen(i)).Select(d => (d.X, d.Z, d.Y, d.AlongX)));
            var panes = new Dictionary<(int, int, int, bool), int>();
            if (windows)
                for (int i = 0; i < plan.Windows.Count; i++) panes[(plan.Windows[i].X, plan.Windows[i].Z, plan.Windows[i].Y, plan.Windows[i].AlongX)] = i;
            var inTheWay = house.Furniture.Cast<Placed>().Concat(house.Loot.Where((l, i) => l.Inside == null && !l.InVault && Job.StateOf(EntityKind.Loot, i) == LootState.Loose))
                .Where(f => Catalog.Find(f.Id) is { } kind && !kind.Flat && !kind.OnWall && !kind.OnWindow)
                .Select(f => (at: f.Position, half: HouseRules.Footprint(f.Box, f.Yaw) / 2)).ToList();
            // Which of it's anywhere near each tile, or every spot would have to look at all of it.
            var near = new Dictionary<(int, int), List<(Vector3 at, Vector3 half)>>();
            foreach (var (at, half) in inTheWay)
                for (int x = (int)MathF.Floor(at.X - half.X - 0.2f); x <= (int)MathF.Floor(at.X + half.X + 0.2f); x++)
                    for (int z = (int)MathF.Floor(at.Z - half.Z - 0.2f); z <= (int)MathF.Floor(at.Z + half.Z + 0.2f); z++)
                    {
                        if (!near.TryGetValue((x, z), out var here)) near[(x, z)] = here = new List<(Vector3, Vector3)>();
                        here.Add((at, half));
                    }
            var beside = new[] { new Vector3(0.3f, 0, 0), new Vector3(-0.3f, 0, 0), new Vector3(0, 0, 0.3f), new Vector3(0, 0, -0.3f) };

            var supports = new Dictionary<(int, int, int), float>();
            float SupportAt(Vector3 p)
            {
                var key = ((int)MathF.Floor(p.X / Step), (int)MathF.Floor(p.Z / Step), (int)MathF.Round(p.Y * 100));
                return supports.TryGetValue(key, out float known) ? known : supports[key] = solids.Support(p);
            }
            var prices = new Dictionary<(int, int, int), float>();
            float PriceOf(Vector3 p)
            {
                var key = KeyOf(p);
                if (prices.TryGetValue(key, out float known)) return known;
                float price = avoids.Contains(Tile.At(p)) ? -1 : 1;
                if (price > 0 && near.TryGetValue(((int)MathF.Floor(p.X), (int)MathF.Floor(p.Z)), out var those)) foreach (var (at, half) in those)
                    if (at.Y > p.Y - 0.5f && at.Y < p.Y + 1.5f && MathF.Abs(p.X - at.X) < half.X + 0.15f && MathF.Abs(p.Z - at.Z) < half.Z + 0.15f) price = -1;
                // Not along the walls, if there's room.
                if (price > 0)
                    foreach (var side in beside)
                        if (solids.StopsWalking(p, p + side, -1)) price = 3;
                return prices[key] = price;
            }
            // The line on the grid between two spots in a row, if there is one.
            (int, int, int, bool)? LineBetween(Vector3 a, Vector3 b)
            {
                int ax = (int)MathF.Floor(a.X), az = (int)MathF.Floor(a.Z), bx = (int)MathF.Floor(b.X), bz = (int)MathF.Floor(b.Z), y = HouseLayout.StoryOf(a.Y);
                return ax != bx ? (Math.Max(ax, bx), az, y, false) : az != bz ? (ax, Math.Max(az, bz), y, true) : ((int, int, int, bool)?)null;
            }

            var from = start ?? _at;
            var first = KeyOf(from);
            var map = new Map { First = first, Solids = solids };
            map.Found[first] = (0, new Vector3((first.x + 0.5f) * Step, from.Y, (first.z + 0.5f) * Step), first, -1);
            var done = new HashSet<(int, int, int)>();
            var open = new SortedSet<(float far, int x, int z, int y)> { (0, first.x, first.z, first.y) };
            while (open.Count > 0)
            {
                var nearest = open.Min;
                open.Remove(nearest);
                var here = (nearest.x, nearest.z, nearest.y);
                if (!done.Add(here)) continue;
                var p = map.Found[here].at;
                if (goals != null && (within == null || within.Found.ContainsKey(here)) && goals.Any(g => map.Touches(p, g))) break;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        Try(p + new Vector3(dx, 0, dz) * Step, dx != 0 && dz != 0, -1);
                        if (dx != 0 && dz != 0 || panes.Count == 0) continue;
                        var across = p + new Vector3(dx, 0, dz) * Step * 4;
                        if (LineBetween(p, across) is not { } line || !panes.TryGetValue(line, out int window)) continue;
                        // Half the way on each side of the sill.
                        if (MathF.Abs(MathF.Abs(dx != 0 ? p.X - line.Item1 : p.Z - line.Item2) - 0.5f) < 0.2f) Try(across, false, window);
                    }

                void Try(Vector3 to, bool corner, int window)
                {
                    int x = (int)MathF.Floor(to.X / Step), z = (int)MathF.Floor(to.Z / Step);
                    if (x < From || z < From || x > To || z > To || solids.StopsWalking(p, to, window)) return;
                    bool Clips(Vector3 by) => solids.StopsWalking(p, by, -1) || solids.StopsWalking(by, to, -1) || avoids.Contains(Tile.At(by));
                    if (corner && (Clips(new Vector3(to.X, p.Y, p.Z)) || Clips(new Vector3(p.X, p.Y, to.Z)))) return;
                    to.Y = SupportAt(to);
                    bool up = p.Y - HouseLayout.StoryOf(p.Y) * HouseLayout.StoryHeight > 0.4f; // on a counter, say, which he can hop down from
                    if (MathF.Abs(to.Y - p.Y) > 0.4f && !((up || here == first) && to.Y < p.Y && to.Y > p.Y - 1.2f)) return;
                    var key = KeyOf(to);
                    if (done.Contains(key)) return;
                    float price = PriceOf(to);
                    if (price < 0) return;
                    float total = nearest.far + price * (corner ? 1.414f : 1) + (window >= 0 ? 4 + _who.WindowPrice : 0);
                    if (window < 0 && LineBetween(p, to) is { } crossed && shutOutside.Contains(crossed)) total += _who.DoorPrice;
                    if (map.Found.TryGetValue(key, out var was) && was.far <= total) return;
                    map.Found[key] = (total, to, here, window);
                    open.Add((total, key.x, key.z, key.y));
                }
            }
            return map;
        }
    }
}
