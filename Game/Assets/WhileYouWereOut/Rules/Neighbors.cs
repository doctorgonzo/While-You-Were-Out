using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Whoever's home next door on either side, and straight across the street. A racket gets them out of bed or over to the window, and once
    /// they're sure, they call 911. Nobody in the house hears them do it: a light coming on over there, with somebody standing in it, is all the
    /// warning there is. (docs/plan-cops.md)
    /// </summary>
    public sealed partial class BreakIn
    {
        /// <summary>How far they can see: over the road to the front door, and no further. In the dark, next to nothing.</summary>
        public const float SeesOver = 26, SeesNextDoor = 18, SeesInTheDark = 8;

        /// <summary>How much of a noise's reach is left by the time it's through their walls.</summary>
        const float ThroughWalls = 0.6f;

        /// <summary>Seconds it takes one to be sure of what they're seeing, to get up, to get through to 911, and how long they stay at the window.</summary>
        public const float SureAfter = 3, GetsUp = 4, Dials = 8, LooksOut = 25;

        /// <summary>How much longer the police take over a neighbor's call than over an alarm.</summary>
        public const float NeighborSlower = 1.25f;

        // Waking up to something counts for less than hearing it, and so does anything by day, when people make noise. It wears off.
        const float Enough = 1.6f, WakingUp = 0.5f, ByDay = 0.5f, WearsOff = 1 / 60f, OneNoise = 1.5f;

        const float GlanceEvery = 20;
        const double Glances = 0.25; // of those, they're at the window anyway

        sealed class Neighbor
        {
            public int Lot;
            public bool Asleep, Across, Called;
            public Vector3 Eye, Out, Middle; // as this house measures it
            public Func<long, bool> Remembers = _ => false; // whether they've seen this one's face before, at something like this
            public float LooksUntil = -1, GetsUpAt = -1, CallsAt = -1, HeardAt = -9, Worry, Sure;
        }

        readonly List<Neighbor> _neighbors = new List<Neighbor>();

        /// <summary>The lots next door on either side, and the one straight over the road.</summary>
        public static IEnumerable<int> LotsBy(int lot)
        {
            yield return lot ^ 1;
            foreach (int next in new[] { lot - 2, lot + 2 })
                if (next >= 0 && next / 2 / Road.PerBlock == lot / 2 / Road.PerBlock) yield return next;
        }

        /// <summary>The front window they'd look out of, as their own house measures it: where they stand, a step in from the glass. The front door, if there's none.</summary>
        public static Vector3 LookoutOf(HouseLayout house)
        {
            if (!house.TryGetFrontDoor(out var door, out var outward)) return new Vector3(HouseLayout.LotSize / 2f, 0, 4);
            var windows = house.Edges.Where(e => e.Kind == EdgeKind.Window && e.Y == 0 && e.AlongX && !house.IsInside(e.Center - Vector3.UnitZ * 0.5f) && house.IsInside(e.Center + Vector3.UnitZ * 0.5f)
                && Front.CoveringOn(house, Front.NameOf(e)) == null).ToList();
            var at = windows.Count == 0 ? door.Center - outward * 0.6f : windows.OrderBy(e => (e.Center - door.Center).Length()).First().Center + Vector3.UnitZ * 0.6f;
            return new Vector3(at.X, 0, at.Z);
        }

        /// <summary>Somebody's home at one of the houses around this one.</summary>
        public void LivesNear(int here, int lot, HouseLayout house, bool asleep, Func<long, bool> remembers = null)
        {
            Vector3 Here(Vector3 at)
            {
                var map = Road.OutOfLot(lot, at.X, at.Z);
                var p = Road.InLot(here, map.X, map.Y);
                return new Vector3(p.X, at.Y, p.Y);
            }
            var stands = LookoutOf(house) + Vector3.UnitY * EyeHeight;
            var eye = Here(stands);
            _neighbors.Add(new Neighbor { Remembers = remembers ?? (_ => false), Lot = lot, Asleep = asleep, Across = (lot ^ 1) == here, Eye = eye, Out = Here(stands - Vector3.UnitZ) - eye, Middle = Here(new Vector3(HouseLayout.LotSize / 2f, 0, HouseLayout.LotSize / 2f)) });
        }

        /// <summary>The houses with somebody at the window right now.</summary>
        public IEnumerable<int> LookingOut => _neighbors.Where(n => !n.Asleep && (Time < n.LooksUntil || n.CallsAt >= 0 && !n.Called)).Select(n => n.Lot);

        /// <summary>One of them's on the phone to 911.</summary>
        bool NeighborCalling => _neighbors.Any(n => n.CallsAt >= 0 && !n.Called);

        bool IsNight => Patrols.IsDark((StartHour ?? 2) + Time * 24 / TownClock.DaySeconds);

        void NeighborsHear(float loud, Vector3 at)
        {
            if (PoliceTake == null || Proving) return;
            float reach = loud * ThroughWalls * (1 - 0.5f * Rain);
            foreach (var n in _neighbors)
            {
                if (n.CallsAt >= 0 || Math.Min(Flat(n.Middle - at).Length(), Flat(n.Eye - at).Length()) > reach || Time < n.HeardAt + OneNoise) continue;
                n.HeardAt = Time;
                if (n.Asleep)
                {
                    if (n.GetsUpAt < 0) (n.GetsUpAt, n.Worry) = (Time + GetsUp, WakingUp);
                    continue;
                }
                n.Worry += IsNight ? 1 : ByDay;
                n.LooksUntil = Time + LooksOut;
                if (n.Worry >= Enough) n.CallsAt = Time + Dials;
            }
        }

        /// <summary>Anything a neighbor would call about: what a cop would come running for, or a ski mask at the front door. Indoors, they can't see.</summary>
        bool WouldReport
        {
            get
            {
                var feet = States[Me.Id].Position;
                if (House.IsInside(feet)) return false;
                return IsCrime || Toolbelt.Count(Tools, Toolbelt.SkiMask) > 0 && !Undercover && House.TryGetFrontDoor(out var door, out _) && Flat(door.Center - feet).Length() < 3;
            }
        }

        // Their faces (Memories)

        /// <summary>Nothing's over it. A ski mask on their belt is one that's on their head.</summary>
        bool ShowsFace => Toolbelt.Count(Tools, Toolbelt.SkiMask) == 0;

        readonly HashSet<(int lot, long player)> _faces = new HashSet<(int, long)>();

        /// <summary>
        /// Whoever's got a good look at a burglar's face since the last time this was asked: the lot they live on, or -1 for whoever lives in this one,
        /// and which player it was. It's only for the server, since nobody's own game knows who anybody is.
        /// </summary>
        public List<(int lot, long player)> TakeFaces()
        {
            var seen = _faces.ToList();
            _faces.Clear();
            return seen;
        }

        /// <summary>Somebody's seen whoever's acting right now.</summary>
        void SeesFace(int lot)
        {
            if (ShowsFace && Me.Account > 0 && !Proving) _faces.Add((lot, Me.Account));
        }

        // From the sidewalk (Witnesses)

        const float JustNow = 1.5f; // a window doesn't take long to break, and everybody's looked round by then

        /// <summary>
        /// Each burglar who's still on this lot, and what there is to see of them from the street. Indoors there's nothing, but for whoever's in a shop with them.
        /// </summary>
        public IEnumerable<(Vector3 at, bool inside, bool crime, bool armed, bool lit, long who)> InPlainSight()
        {
            if (PoliceTake == null || Proving || Over) yield break;
            for (int r = 0; r < Robbers.Count; r++)
            {
                if (!IsStill(r)) continue;
                int was = Acting;
                Acting = r;
                var feet = States[Me.Id].Position;
                bool inside = House.IsInside(feet), crime = IsCrime || !Undercover && !inside && Time - Me.CrimeAt < JustNow, armed = (MyFlags & RobberFlags.Swinging) != 0, lit = (MyFlags & RobberFlags.Light) != 0;
                long who = ShowsFace && !Undercover ? Me.Account : 0;
                Acting = was;
                if (!inside || HasClerk && crime) yield return (feet, inside, crime, armed, lit, who);
            }
        }

        /// <summary>Somebody's told the police already, or they're here.</summary>
        public bool PoliceKnow => PoliceHere || PoliceAt < float.MaxValue || NeighborCalling || PoliceGaveUp;

        /// <summary>Whoever saw it from the street got to a phone. It's the same call a neighbor makes, and they take as long over it. False if it's too late to matter.</summary>
        public bool PhonedIn()
        {
            if (PoliceTake is not float take || Proving || Over || PoliceKnow) return false;
            Write("A neighbor called 911");
            CallIn(Time + take * NeighborSlower / Noise(Crowd) + _policeLate);
            return true;
        }

        /// <summary>Somebody on the sidewalk's shouting about it, for whoever's next door, and any cop going by.</summary>
        public void Shouted(Vector3 at)
        {
            if (Over || Proving) return;
            PatrolsHear(Shouting);
            NeighborsHear(Shouting, at);
        }

        const float Shouting = 24;

        bool NeighborSees(Neighbor n)
        {
            var feet = States[Me.Id].Position;
            // Somebody they know doesn't have to be doing anything but standing in that yard.
            if (!WouldReport && (Undercover || !ShowsFace || House.IsInside(feet) || !n.Remembers(Me.Account))) return false;
            var way = Flat(feet - n.Eye);
            float far = way.Length();
            if (far > 0.5f && Vector3.Dot(way / far, n.Out) < 0.25f) return false;
            bool low = (MyFlags & RobberFlags.Crouched) != 0;
            float reach = IsNight && (MyFlags & RobberFlags.Light) == 0 && IsInShadow(feet) ? SeesInTheDark : n.Across ? SeesOver : SeesNextDoor;
            if (far > reach * (low ? 0.7f : 1) * (1 - 0.35f * Rain)) return false;
            foreach (float height in new[] { 1.6f, 1.1f })
            {
                var part = feet + Vector3.UnitY * height * (low ? 0.6f : 1);
                if (!VanHides(n.Eye, part) && !Solid.Hides(n.Eye, part)) return true;
            }
            return false;
        }

        void RunNeighbors(float dt)
        {
            if (PoliceTake is not float take || Proving || _neighbors.Count == 0) return;
            foreach (var n in _neighbors)
            {
                if (n.Called) continue;
                if (n.CallsAt >= 0)
                {
                    if (Time < n.CallsAt) continue;
                    n.Called = true;
                    n.LooksUntil = Time + LooksOut;
                    if (PoliceHere) continue; // they can see that for themselves
                    Write("A neighbor called 911");
                    CallIn(Time + take * NeighborSlower / Noise(Crowd) + _policeLate);
                    continue;
                }
                if (n.Asleep)
                {
                    if (n.GetsUpAt >= 0 && Time >= n.GetsUpAt) (n.Asleep, n.LooksUntil) = (false, Time + LooksOut);
                    continue;
                }
                n.Worry = Math.Max(0, n.Worry - WearsOff * dt);
                if (Time >= n.LooksUntil)
                {
                    long turn = (long)(((StartedAt?.Ticks ?? 0) / (double)TimeSpan.TicksPerSecond + Time) / GlanceEvery);
                    if (new Luck(turn * 4099 + n.Lot, 21).Next() < Glances) n.LooksUntil = Time + 6;
                    else
                    {
                        n.Sure = 0;
                        continue;
                    }
                }
                bool sees = false;
                int was = Acting;
                for (int r = 0; r < Robbers.Count && !sees; r++)
                {
                    if (!IsStill(r)) continue;
                    Acting = r;
                    sees = NeighborSees(n);
                    if (sees && n.Sure + dt >= SureAfter && WouldReport && Flat(States[Me.Id].Position - n.Eye).Length() < Memories.KnowsFace) SeesFace(n.Lot);
                }
                Acting = was;
                n.Sure = Math.Max(0, n.Sure + (sees ? dt : -dt / 2));
                if (sees) n.LooksUntil = Math.Max(n.LooksUntil, Time + 3); // they're not going anywhere
                if (n.Sure >= SureAfter) n.CallsAt = Time + Dials;
            }
        }
    }
}
