using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Police on their rounds who see somebody painting a wall, and run after them. The rest of their round waits until they're back.
    /// Short of that, they watch whoever looks wrong to them, and come along behind if it goes on. (docs/plan-cops.md)
    /// Whoever runs the street moves this along, and everybody's told where they've got to. (0.8.10)
    /// </summary>
    public sealed class StreetChases
    {
        // They're faster than a burglar in a straight line, and slow around corners. (docs/plan-cops.md)
        const float WalksBack = 2.4f, Catches = 1.2f, SeesFor = 0.3f, GivesUpAfter = 45, LosesAt = 30, LosesSightFor = 6, StandsOver = 3, CatchUp = 0.35f;
        const float ByDay = 24, InBeam = 12, InDark = 5;

        // Following. On foot they stay a few steps back, and a car creeps along the road. Neither gets any nearer than that.
        const float FollowsFor = 40, LeavesAlone = 120, StaysBack = 7, SetsOff = 9, CarStaysBack = 9, CarSetsOff = 13, FollowsWithin = 35, FastestBehind = 5.4f, FastestCar = 8, DrivesBack = 6, Lane = 1;
        const float OnFootSlows = 0.25f, CarSlows = 0.5f; // of their round, while they're looking at somebody

        public sealed class Chase
        {
            public int Officer;
            public long After;
            public PatrolKind Kind;
            public float Y; // how high up, on the stairs and the walkways at the storage lots
            public Vector2 At, Left; // the second's where they broke off their round, and where a car's still standing
            public float Yaw, Heading, Speed;
            public bool Caught, GoingBack;

            /// <summary>Only walking along behind them, or on the way back from it. Nobody's done anything.</summary>
            public bool Following, Calm;

            /// <summary>In the car. At is where it is, then.</summary>
            public bool Riding;
            internal Vector2 Round; // where their round's waiting, which a car can get a long way from
            internal float RoundAlong, Along, Side;
            internal bool Moving;
            internal float For, Unseen, Standing;
            internal Stride Stride;
            internal Vector2 Way;
            internal readonly WayRound Around = new WayRound();
        }

        /// <summary>Whether there's a fence between two spots near each other that they'd have to go around. Filled in by whoever has the houses.</summary>
        public Func<Vector2, Vector2, bool> IsFenced = (_, _) => false;

        /// <summary>Whether whoever they caught is waiting for a car. They stay with them till it's there. Filled in by whoever has the jail.</summary>
        public Func<long, bool> IsKept = _ => false;

        /// <summary>How high up somebody's feet are. Filled in by whoever has the people.</summary>
        public Func<long, float> HeightOf = _ => 0;

        /// <summary>One of them can't get hold of somebody who's a floor above them.</summary>
        public const float ReachesUp = 1.6f;

        readonly List<Chase> _chases = new List<Chase>();
        readonly Dictionary<int, float> _late = new Dictionary<int, float>();
        readonly Dictionary<(int, long), float> _seenFor = new Dictionary<(int, long), float>();
        DateTime _last;

        sealed class Eye
        {
            public float Interest;
            public Vector2 At;
            public bool Sees, Watching, Petting; // the last's their dog, just now
        }

        /// <summary>How somebody's been walking, which nobody has to say.</summary>
        sealed class Pace
        {
            public Vector2 At, Around;
            public DateTime Since;
            public float Speed, Stayed;
        }

        readonly Dictionary<(int officer, long who), Eye> _eyes = new Dictionary<(int, long), Eye>();
        readonly Dictionary<(int officer, long who), float> _petted = new Dictionary<(int, long), float>(); // seconds of their dog, which they're slow to forget
        const float ForgetsPats = 0.25f;
        readonly Dictionary<long, Pace> _paces = new Dictionary<long, Pace>();
        readonly Dictionary<long, DateTime> _leftAlone = new Dictionary<long, DateTime>();

        public IReadOnlyList<Chase> Now => _chases;

        /// <summary>Whoever's looking at somebody, and where that is. One each.</summary>
        public IEnumerable<(int officer, long who, Vector2 at)> Watched => _eyes.Where(e => e.Value.Watching).GroupBy(e => e.Key.officer)
            .Select(g => g.OrderByDescending(e => e.Value.Interest).First()).Select(e => (e.Key.officer, e.Key.who, e.Value.At));

        /// <summary>There's one coming along behind them.</summary>
        public bool IsFollowed(long who) => _chases.Any(c => c.Following && c.After == who);

        public float InterestIn(int officer, long who) => _eyes.TryGetValue((officer, who), out var eye) ? eye.Interest : 0;

        /// <summary>How far behind each officer is, in seconds of their round.</summary>
        public IReadOnlyDictionary<int, float> Late => _late;

        public bool IsQuiet => _chases.Count == 0 && _late.Count == 0 && _eyes.Count == 0;
        /// <summary>A break-in's kept them for this long, and they've that much of their round to make up.</summary>
        public void HoldUp(int officer, float late)
        {
            if (late > LateBy(officer)) _late[officer] = late;
        }

        public float LateBy(int officer) => _late.TryGetValue(officer, out float late) ? late : 0;

        /// <param name="painting">Who's got a can going right now, and where.</param>
        /// <param name="feet">Where somebody is, or null if they're in a van or indoors, where nobody's going to follow.</param>
        /// <param name="isSolid">Whether there's a building on this spot of the map.</param>
        /// <param name="caught">Hears about it the moment somebody's caught.</param>
        /// <param name="walking">Everybody who's out there on foot.</param>
        /// <param name="looks">What there is to see about one of them. Only asked about somebody near an officer.</param>
        /// <param name="quiet">Where somebody was when their game stopped saying anything, and whether that's long enough ago that they're gone.</param>
        public void Run(DateTime now, bool dark, IEnumerable<Officer> officers, IReadOnlyList<(long who, Vector2 at)> painting, Func<long, Vector2?> feet, Func<Vector2, bool> isSolid, Action<long> caught,
            IReadOnlyList<(long who, Vector2 at)> walking = null, Func<long, Looks> looks = null, Func<long, (Vector2 at, bool gone)?> quiet = null)
        {
            float dt = (float)(now - _last).TotalSeconds;
            if (dt < 0.03f) return;
            dt = Math.Min(dt, 0.5f);
            _last = now;
            foreach (int id in _late.Keys.ToList())
                if (_chases.All(c => c.Officer != id) && !_eyes.Any(e => e.Key.officer == id && e.Value.Watching) && (_late[id] -= CatchUp * dt) <= 0) _late.Remove(id);
            var about = officers as IReadOnlyList<Officer> ?? officers.ToList();

            var seen = new HashSet<(int, long)>();
            if (painting.Count > 0)
                foreach (var one in about)
                {
                    var officer = one;
                    var behind = _chases.Find(c => c.Officer == one.Id);
                    if (behind != null)
                    {
                        if (!behind.Following) continue;
                        (officer.X, officer.Z, officer.Yaw, officer.Heading) = (behind.At.X, behind.At.Y, behind.Yaw, behind.Heading);
                    }
                    foreach (var (who, at) in painting)
                    {
                        if (!Sees(officer, at, dark, isSolid, turned: behind != null)) continue;
                        var key = (officer.Id, who);
                        seen.Add(key);
                        _seenFor[key] = (_seenFor.TryGetValue(key, out float already) ? already : 0) + dt;
                        if (_seenFor[key] < SeesFor || _chases.Any(c => c.After == who && !c.GoingBack && !c.Following)) continue;
                        var from = new Vector2(officer.X, officer.Z);
                        var chase = new Chase { Officer = officer.Id, After = who, Kind = officer.Kind, At = from, Left = from, Yaw = officer.Yaw, Heading = officer.Heading };
                        if (behind != null)
                        {
                            // Out of the car where it is now, and it's still a way from where their round was.
                            (chase.Round, chase.RoundAlong, chase.Along, chase.Side) = (behind.Round, behind.RoundAlong, behind.Along, behind.Side);
                            if (officer.Kind == PatrolKind.OnFoot) chase.Left = behind.Round;
                            _chases.Remove(behind);
                        }
                        else Start(chase);
                        _chases.Add(chase);
                        break;
                    }
                }
            foreach (var old in _seenFor.Keys.Where(k => !seen.Contains(k)).ToList()) _seenFor.Remove(old);
            Watch(now, dt, dark, about, isSolid, walking ?? Array.Empty<(long, Vector2)>(), looks);

            foreach (var chase in _chases.ToList())
            {
                _late[chase.Officer] = LateBy(chase.Officer) + dt;
                if (chase.Following)
                {
                    Follow(chase, now, dt, feet(chase.After), isSolid);
                    continue;
                }
                if (chase.Riding)
                {
                    // Back to where they turned off.
                    if (Math.Abs(chase.Along - chase.RoundAlong) < 0.3f || (chase.Standing += dt) > 90) _chases.Remove(chase);
                    else Drive(chase, chase.RoundAlong, DrivesBack, dt);
                    continue;
                }
                if (chase.Caught)
                {
                    chase.Speed = 0;
                    if ((chase.Standing += dt) > StandsOver && !IsKept(chase.After)) (chase.Caught, chase.GoingBack) = (false, true);
                    continue;
                }
                if (chase.GoingBack)
                {
                    bool stuck = (chase.Standing += dt) > 60; // behind something
                    if (stuck || Vector2.Distance(chase.At, chase.Left) < 0.4f)
                    {
                        // The car might be a way from where it turned off.
                        if (chase.Kind == PatrolKind.OnFoot || Vector2.Distance(chase.Left, chase.Round) < 1) _chases.Remove(chase);
                        else (chase.Riding, chase.Calm, chase.At, chase.Standing) = (true, true, chase.Left, 0);
                    }
                    else Step(chase, chase.Left, WalksBack, dt, isSolid);
                    continue;
                }
                chase.For += dt;
                var where = feet(chase.After);
                if (where == null && quiet?.Invoke(chase.After) is { } last)
                {
                    if (last.gone)
                    {
                        (chase.Caught, chase.Speed) = (true, 0); // turning the game off isn't a way out of it
                        caught(chase.After);
                        continue;
                    }
                    where = last.at;
                }
                if (where is not { } them)
                {
                    chase.GoingBack = true;
                    continue;
                }
                float away = Vector2.Distance(chase.At, them);
                // The jail's own know the place, and they've got radios: nobody's lost in there, however far off they are.
                bool cornered = JailRound.IsOne(chase.Officer) && Jail.IsInside(them);
                chase.Unseen = !cornered && Hidden(chase.At, them, isSolid) ? chase.Unseen + dt : 0;
                if (away > LosesAt && !cornered || chase.For > GivesUpAfter || chase.Unseen > LosesSightFor)
                {
                    chase.GoingBack = true;
                    continue;
                }
                if (away < Catches && Math.Abs(chase.Y - HeightOf(chase.After)) < ReachesUp)
                {
                    (chase.Caught, chase.Speed) = (true, 0);
                    caught(chase.After);
                    continue;
                }
                var was = chase.At;
                Step(chase, them, chase.Stride.Toward(chase.Way), dt, isSolid);
                chase.Way = chase.At - was;
                chase.Stride.Went(chase.Way, dt);
            }
        }

        /// <summary>Sends one after somebody, whatever they were doing.</summary>
        public void Send(Officer officer, long who)
        {
            if (_chases.Any(c => c.Officer == officer.Id)) return;
            var at = new Vector2(officer.X, officer.Z);
            var chase = new Chase { Officer = officer.Id, After = who, Kind = officer.Kind, At = at, Left = at, Yaw = officer.Yaw, Heading = officer.Heading };
            Start(chase);
            _chases.Add(chase);
        }

        /// <summary>Whoever's after this one goes back to their round. The ones who are gone just go.</summary>
        public void CallOff(long who, Func<int, bool> gone)
        {
            _chases.RemoveAll(c => gone(c.Officer));
            foreach (var chase in _chases)
                if (chase.After == who && !chase.GoingBack && !chase.Riding) (chase.Following, chase.Caught, chase.GoingBack, chase.Standing) = (false, false, true, 0);
                else if (chase.After == who && chase.Following) (chase.Following, chase.Standing) = (false, 0);
            foreach (var key in _eyes.Keys.Where(k => k.who == who || gone(k.officer)).ToList()) _eyes.Remove(key);
            foreach (int id in _late.Keys.Where(gone).ToList()) _late.Remove(id);
        }

        static void Start(Chase chase)
        {
            chase.Round = chase.At;
            (chase.Along, chase.Side) = Road.From(chase.At.X, chase.At.Y);
            chase.RoundAlong = chase.Along;
        }

        /// <summary>Who's looking at whom, how interested they are by now, and whether that's enough to go after somebody and see.</summary>
        void Watch(DateTime now, float dt, bool dark, IReadOnlyList<Officer> officers, Func<Vector2, bool> isSolid, IReadOnlyList<(long who, Vector2 at)> walking, Func<long, Looks> looks)
        {
            if (looks == null) return;
            foreach (var (who, at) in walking)
            {
                if (!_paces.TryGetValue(who, out var pace)) _paces[who] = pace = new Pace { At = at, Around = at, Since = now };
                float so = (float)(now - pace.Since).TotalSeconds;
                if (so >= 0.5f) (pace.Speed, pace.At, pace.Since) = (Vector2.Distance(pace.At, at) / so, at, now);
                if (Vector2.Distance(pace.Around, at) > Suspicion.LingersWithin) (pace.Around, pace.Stayed) = (at, 0);
                else pace.Stayed += dt;
            }
            if (_paces.Count > walking.Count)
                foreach (long gone in _paces.Keys.Where(k => !walking.Any(w => w.who == k)).ToList()) _paces.Remove(gone);
            foreach (long done in _leftAlone.Where(l => l.Value < now).Select(l => l.Key).ToList()) _leftAlone.Remove(done);

            foreach (var eye in _eyes.Values) (eye.Sees, eye.Petting) = (false, false);
            foreach (var key in _petted.Keys.ToList())
                if ((_petted[key] -= ForgetsPats * dt) <= 0) _petted.Remove(key);
            var known = new Dictionary<long, Looks>();
            foreach (var one in officers)
            {
                var officer = one;
                var off = _chases.Find(c => c.Officer == one.Id);
                if (off != null)
                {
                    if (!off.Following) continue; // busy
                    (officer.X, officer.Z, officer.Yaw) = (off.At.X, off.At.Y, off.Yaw);
                }
                foreach (var (who, at) in walking)
                {
                    float away = Vector2.Distance(at, new Vector2(officer.X, officer.Z));
                    if (away > ByDay * Suspicion.Keener(2)) continue;
                    if (!known.TryGetValue(who, out var seen)) known[who] = seen = looks(who);
                    _eyes.TryGetValue((officer.Id, who), out var eye);
                    float keen = Suspicion.Keener(seen.Record);
                    bool petting = seen.Petting && officer.HasDog && away < Suspicion.DogWithin; // they've got the leash, so they needn't see it
                    if (!petting && !Sees(officer, at, dark, isSolid, keen, eye is { Watching: true })) continue;
                    var pace = _paces[who];
                    float to = Suspicion.Of(seen, pace.Stayed > Suspicion.LingersAfter, pace.Speed > Suspicion.RunsAt && away < Suspicion.RunsNear, eye is { Watching: true });
                    if (petting) _petted[(officer.Id, who)] = (_petted.TryGetValue((officer.Id, who), out float before) ? before : 0) + (1 + ForgetsPats) * dt;
                    if (_petted.TryGetValue((officer.Id, who), out float petted)) to += Suspicion.OverDog(petted);
                    if (petting) to = Math.Max(to, Suspicion.Forgets + 0.05f);
                    if (eye == null)
                    {
                        if (to <= 0) continue;
                        _eyes[(officer.Id, who)] = eye = new Eye();
                    }
                    eye.At = at;
                    (eye.Sees, eye.Petting) = (true, petting);
                    if (to >= eye.Interest) eye.Interest = Math.Min(to, eye.Interest + Suspicion.Rises * keen * dt);
                    else eye.Interest = Math.Max(to, eye.Interest - Suspicion.Fades * dt);
                }
            }
            foreach (var (key, eye) in _eyes.ToList())
            {
                if (!eye.Sees) eye.Interest -= Suspicion.Fades * dt;
                eye.Watching = eye.Petting || eye.Interest >= Suspicion.Watches || eye.Watching && eye.Interest > Suspicion.Forgets;
                if (eye.Interest <= 0) _eyes.Remove(key);
            }
            foreach (var officer in officers)
            {
                if (_chases.Any(c => c.Officer == officer.Id) || !_eyes.Any(e => e.Key.officer == officer.Id && e.Value.Watching)) continue;
                if (officer.Id < 0) continue; // sitting in a parked car, and staying there
                _late[officer.Id] = LateBy(officer.Id) + dt * (_eyes.Any(e => e.Key.officer == officer.Id && e.Value.Petting) ? 1 : officer.Kind == PatrolKind.OnFoot ? OnFootSlows : CarSlows); // nobody walks off with somebody's hand on their dog
                foreach (var (key, eye) in _eyes.Where(e => e.Key.officer == officer.Id && e.Value.Sees && e.Value.Interest >= Suspicion.Follows).OrderByDescending(e => e.Value.Interest).ToList())
                {
                    if (_leftAlone.ContainsKey(key.who) || _chases.Any(c => c.After == key.who && !c.GoingBack)) continue;
                    var chase = new Chase { Officer = officer.Id, After = key.who, Kind = officer.Kind, At = new Vector2(officer.X, officer.Z), Left = new Vector2(officer.X, officer.Z), Yaw = officer.Yaw, Heading = officer.Heading,
                        Following = true, Calm = true, Riding = officer.Kind != PatrolKind.OnFoot };
                    Start(chase);
                    _chases.Add(chase);
                    break;
                }
            }
        }

        /// <summary>A few steps behind, for as long as they're worth it. Running only keeps it going.</summary>
        void Follow(Chase chase, DateTime now, float dt, Vector2? where, Func<Vector2, bool> isSolid)
        {
            float pace = _paces.TryGetValue(chase.After, out var going) ? going.Speed : 0, interest = InterestIn(chase.Officer, chase.After);
            if (pace < Suspicion.RunsAt) chase.For += dt;
            chase.Speed = 0;
            bool bored = chase.For > FollowsFor, lost = where == null;
            if (where is { } them)
            {
                chase.Unseen = Hidden(chase.At, them, isSolid) ? chase.Unseen + dt : 0;
                lost = chase.Unseen > LosesSightFor || Vector2.Distance(chase.At, them) > FollowsWithin || interest < Suspicion.Forgets;
                if (!bored && !lost && chase.Riding)
                {
                    float along = Road.From(them.X, them.Y).along, gap = ShortWay.Far(chase.Along, along);
                    if (gap > 2 * FollowsWithin) lost = true; // on another street
                    chase.Moving = gap > (chase.Moving ? CarStaysBack : CarSetsOff);
                    if (!lost && chase.Moving) Drive(chase, along, Math.Clamp(pace + 1, 2.5f, FastestCar), dt);
                }
                else if (!bored && !lost)
                {
                    float away = Vector2.Distance(chase.At, them);
                    chase.Moving = away > (chase.Moving ? StaysBack : SetsOff);
                    if (chase.Moving) Step(chase, them, Math.Clamp(pace + 0.4f, 1.6f, FastestBehind), dt, isSolid);
                    else if (away > 0.1f) chase.Yaw = MathF.Atan2(them.X - chase.At.X, them.Y - chase.At.Y) * 180 / MathF.PI;
                }
            }
            if (!bored && !lost) return;
            (chase.Following, chase.GoingBack, chase.Standing) = (false, true, 0);
            foreach (var key in _eyes.Keys.Where(k => k.officer == chase.Officer || bored && k.who == chase.After).ToList()) _eyes.Remove(key);
            if (bored) _leftAlone[chase.After] = now.AddSeconds(LeavesAlone);
        }

        /// <summary>Along the road, on the right side of it.</summary>
        static void Drive(Chase chase, float to, float speed, float dt)
        {
            float step = Math.Min(ShortWay.Far(chase.Along, to), speed * dt);
            var (along, way) = ShortWay.On(chase.Along, to, step);
            chase.Along = along;
            float over = -way * Lane - chase.Side;
            chase.Side += Math.Sign(over) * Math.Min(Math.Abs(over), step * 0.4f);
            chase.At = Road.At(chase.Along, chase.Side);
            chase.Speed = speed;
            chase.Yaw = chase.Heading = Road.Turned(chase.Along, way < 0 ? 270 : 90);
        }

        static bool Sees(Officer officer, Vector2 at, bool dark, Func<Vector2, bool> isSolid, float keener = 1, bool turned = false)
        {
            var from = new Vector2(officer.X, officer.Z);
            var way = at - from;
            float far = way.Length(), turn = officer.Yaw * MathF.PI / 180;
            float ahead = far < 0.5f ? 1 : Vector2.Dot(way / far, new Vector2(MathF.Sin(turn), MathF.Cos(turn)));
            if (ahead < (turned ? -0.3f : 0.25f)) return false; // they've turned their head
            float reach = keener * (!dark ? ByDay : officer.Kind != PatrolKind.OnFoot || ahead > 0.86f || turned ? InBeam : InDark);
            return far <= (officer.InTheDark ? reach / 2 : reach) && !Hidden(from, at, isSolid);
        }

        public static bool Hidden(Vector2 from, Vector2 to, Func<Vector2, bool> isSolid)
        {
            int steps = Math.Max(2, (int)(Vector2.Distance(from, to) / 0.4f));
            for (int i = 1; i < steps; i++)
            {
                var at = Vector2.Lerp(from, to, i / (float)steps);
                if (isSolid(at) && !Building.CanSeeOver(at)) return true;
            }
            return false;
        }

        void Step(Chase chase, Vector2 to, float speed, float dt, Func<Vector2, bool> isSolid)
        {
            chase.Speed = speed;
            if (Climb(ref chase.At, ref chase.Y, ref chase.Yaw, ref to, chase.GoingBack || chase.Following ? 0 : HeightOf(chase.After), speed * dt)) return;
            Walk(ref chase.At, ref chase.Yaw, chase.Around.Toward(chase.At, to, dt, isSolid, IsFenced), speed, dt, isSolid, IsFenced);
        }

        /// <summary>Up or down the stairs at a storage lot, if that's the way. If they've to walk to the foot of them first, that's where to is afterwards.</summary>
        public static bool Climb(ref Vector2 at, ref float y, ref float yaw, ref Vector2 to, float toY, float step)
        {
            if (StorageLot.Climb(new Vector3(at.X, y, at.Y), new Vector3(to.X, toY, to.Y), step, ref to) is not { } next)
            {
                y = 0;
                return false;
            }
            var way = new Vector2(next.X, next.Z) - at;
            if (way.LengthSquared() > 1e-6f) yaw = MathF.Atan2(way.X, way.Y) * 180 / MathF.PI;
            (at, y) = (new Vector2(next.X, next.Z), next.Y);
            return true;
        }

        /// <summary>Straight at them, or along whatever's in the way.</summary>
        public static void Walk(ref Vector2 at, ref float yaw, Vector2 to, float speed, float dt, Func<Vector2, bool> isSolid, Func<Vector2, Vector2, bool> isFenced)
        {
            var way = to - at;
            float far = way.Length(), step = Math.Min(far, speed * dt);
            if (far < 0.01f) return;
            way /= far;
            // Indoors there's furniture to squeeze past, so they only look as far as they're going.
            float ahead = Building.Around(at, at) != null ? Math.Min(0.5f, far - step) : 0.5f;
            foreach (float turn in new[] { 0f, 35, -35, 70, -70, 100, -100 })
            {
                float r = turn * MathF.PI / 180;
                var turned = new Vector2(way.X * MathF.Cos(r) - way.Y * MathF.Sin(r), way.X * MathF.Sin(r) + way.Y * MathF.Cos(r));
                if (isSolid(at + turned * (step + ahead)) || isFenced(at, at + turned * (step + 0.15f))) continue;
                at += turned * step;
                yaw = MathF.Atan2(turned.X, turned.Y) * 180 / MathF.PI;
                return;
            }
        }
    }
}
