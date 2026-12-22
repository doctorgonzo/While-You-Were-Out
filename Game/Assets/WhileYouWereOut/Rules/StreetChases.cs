using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Police on their rounds who see somebody painting a wall, and run after them. The rest of their round waits until they're back.
    /// Whoever runs the street moves this along, and everybody's told where they've got to. (0.8.10)
    /// </summary>
    public sealed class StreetChases
    {
        // They're faster than a burglar in a straight line, and slow around corners. (docs/plan-cops.md)
        const float WalksBack = 2.4f, Catches = 1.2f, SeesFor = 0.3f, GivesUpAfter = 45, LosesAt = 30, LosesSightFor = 6, StandsOver = 3, CatchUp = 0.35f;
        const float ByDay = 24, InBeam = 12, InDark = 5;

        public sealed class Chase
        {
            public int Officer;
            public long After;
            public PatrolKind Kind;
            public Vector2 At, Left; // the second's where they broke off their round, and where a car's still standing
            public float Yaw, Heading, Speed;
            public bool Caught, GoingBack;
            internal float For, Unseen, Standing;
            internal Stride Stride;
            internal Vector2 Way;
        }

        readonly List<Chase> _chases = new List<Chase>();
        readonly Dictionary<int, float> _late = new Dictionary<int, float>();
        readonly Dictionary<(int, long), float> _seenFor = new Dictionary<(int, long), float>();
        DateTime _last;

        public IReadOnlyList<Chase> Now => _chases;

        /// <summary>How far behind each officer is, in seconds of their round.</summary>
        public IReadOnlyDictionary<int, float> Late => _late;

        public bool IsQuiet => _chases.Count == 0 && _late.Count == 0;
        public float LateBy(int officer) => _late.TryGetValue(officer, out float late) ? late : 0;

        /// <param name="painting">Who's got a can going right now, and where.</param>
        /// <param name="feet">Where somebody is, or null if they're in a van or indoors, where nobody's going to follow.</param>
        /// <param name="isSolid">Whether there's a building on this spot of the map.</param>
        /// <param name="caught">Hears about it the moment somebody's caught.</param>
        public void Run(DateTime now, bool dark, IEnumerable<Officer> officers, IReadOnlyList<(long who, Vector2 at)> painting, Func<long, Vector2?> feet, Func<Vector2, bool> isSolid, Action<long> caught)
        {
            float dt = (float)(now - _last).TotalSeconds;
            if (dt < 0.03f) return;
            dt = Math.Min(dt, 0.5f);
            _last = now;
            foreach (int id in _late.Keys.ToList())
                if (_chases.All(c => c.Officer != id) && (_late[id] -= CatchUp * dt) <= 0) _late.Remove(id);

            var seen = new HashSet<(int, long)>();
            if (painting.Count > 0)
                foreach (var officer in officers)
                {
                    if (_chases.Any(c => c.Officer == officer.Id)) continue;
                    foreach (var (who, at) in painting)
                    {
                        if (!Sees(officer, at, dark, isSolid)) continue;
                        var key = (officer.Id, who);
                        seen.Add(key);
                        _seenFor[key] = (_seenFor.TryGetValue(key, out float already) ? already : 0) + dt;
                        if (_seenFor[key] < SeesFor || _chases.Any(c => c.After == who && !c.GoingBack)) continue;
                        var from = new Vector2(officer.X, officer.Z);
                        _chases.Add(new Chase { Officer = officer.Id, After = who, Kind = officer.Kind, At = from, Left = from, Yaw = officer.Yaw, Heading = officer.Heading });
                        break;
                    }
                }
            foreach (var old in _seenFor.Keys.Where(k => !seen.Contains(k)).ToList()) _seenFor.Remove(old);

            foreach (var chase in _chases.ToList())
            {
                _late[chase.Officer] = LateBy(chase.Officer) + dt;
                if (chase.Caught)
                {
                    chase.Speed = 0;
                    if ((chase.Standing += dt) > StandsOver) (chase.Caught, chase.GoingBack) = (false, true);
                    continue;
                }
                if (chase.GoingBack)
                {
                    if (Vector2.Distance(chase.At, chase.Left) < 0.4f) _chases.Remove(chase);
                    else if ((chase.Standing += dt) > 60) _chases.Remove(chase); // stuck behind something
                    else Step(chase, chase.Left, WalksBack, dt, isSolid);
                    continue;
                }
                chase.For += dt;
                if (feet(chase.After) is not { } them)
                {
                    chase.GoingBack = true;
                    continue;
                }
                float away = Vector2.Distance(chase.At, them);
                chase.Unseen = Hidden(chase.At, them, isSolid) ? chase.Unseen + dt : 0;
                if (away > LosesAt || chase.For > GivesUpAfter || chase.Unseen > LosesSightFor)
                {
                    chase.GoingBack = true;
                    continue;
                }
                if (away < Catches)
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

        static bool Sees(Officer officer, Vector2 at, bool dark, Func<Vector2, bool> isSolid)
        {
            var from = new Vector2(officer.X, officer.Z);
            var way = at - from;
            float far = way.Length(), turn = officer.Yaw * MathF.PI / 180;
            float ahead = far < 0.5f ? 1 : Vector2.Dot(way / far, new Vector2(MathF.Sin(turn), MathF.Cos(turn)));
            if (ahead < 0.25f) return false;
            float reach = !dark ? ByDay : officer.Kind != PatrolKind.OnFoot || ahead > 0.86f ? InBeam : InDark;
            return far <= reach && !Hidden(from, at, isSolid);
        }

        static bool Hidden(Vector2 from, Vector2 to, Func<Vector2, bool> isSolid)
        {
            int steps = Math.Max(2, (int)(Vector2.Distance(from, to) / 0.4f));
            for (int i = 1; i < steps; i++)
                if (isSolid(Vector2.Lerp(from, to, i / (float)steps))) return true;
            return false;
        }

        /// <summary>Straight at them, or along whatever's in the way.</summary>
        static void Step(Chase chase, Vector2 to, float speed, float dt, Func<Vector2, bool> isSolid)
        {
            var way = to - chase.At;
            float far = way.Length(), step = Math.Min(far, speed * dt);
            chase.Speed = speed;
            if (far < 0.01f) return;
            way /= far;
            foreach (float turn in new[] { 0f, 35, -35, 70, -70, 100, -100 })
            {
                float r = turn * MathF.PI / 180;
                var turned = new Vector2(way.X * MathF.Cos(r) - way.Y * MathF.Sin(r), way.X * MathF.Sin(r) + way.Y * MathF.Cos(r));
                if (isSolid(chase.At + turned * (step + 0.5f))) continue;
                chase.At += turned * step;
                chase.Yaw = MathF.Atan2(turned.X, turned.Y) * 180 / MathF.PI;
                return;
            }
        }
    }
}
