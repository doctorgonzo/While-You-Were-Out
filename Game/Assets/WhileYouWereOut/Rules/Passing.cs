using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>Somebody on foot on the street, where they'd be if there were nobody else out there.</summary>
    public readonly struct Stroller
    {
        /// <summary>Id is theirs alone. Group is the same for everyone they're out with, and it's their own id if that's nobody.</summary>
        public readonly int Id, Group;
        public readonly Vector3 At;

        /// <summary>From their middle to their side.</summary>
        public readonly float Half;

        /// <summary>They're busy, so it's everybody else who goes around.</summary>
        public readonly bool Stays;

        /// <summary>A dog that's walking next to somebody in its group. That's never too close.</summary>
        public readonly bool Heels;

        public Stroller(int id, int group, Vector3 at, float half, bool stays = false, bool heels = false) =>
            (Id, Group, At, Half, Stays, Heels) = (id, group, at, half, stays, heels);
    }

    /// <summary>
    /// Has people on the street step around each other. Like Sidestep, it's only how they're drawn: where they really are doesn't change, so
    /// every game still agrees about that. Two groups that are about to meet each pick a side, and go back to where they were after it. (Issue 84)
    /// </summary>
    public sealed class Passing
    {
        public const float Farthest = 0.8f; // to the side
        const float Ahead = 1.1f, Beside = 0.6f, SeesTo = 6; // seconds, and meters along the way they're going
        const float Out = 0.9f, Back = 0.5f; // meters a second
        const float Still = 0.3f; // slower than this is standing around

        sealed class Walker
        {
            public Stroller Now;
            public Vector2 At, Going, Off, To;
            public bool Seen, Placed;
            public bool IsStill => Going.Length() < Still;
        }

        readonly Dictionary<int, Walker> _walkers = new Dictionary<int, Walker>();
        readonly List<Walker> _all = new List<Walker>();
        readonly List<int> _gone = new List<int>();

        // Which way the first of two groups goes, for as long as they're near each other. The other goes the opposite way.
        readonly Dictionary<(int, int), Vector2> _ways = new Dictionary<(int, int), Vector2>();
        readonly HashSet<(int, int)> _near = new HashSet<(int, int)>();
        readonly List<List<Walker>> _sets = new List<List<Walker>>(); // whoever's together right now
        readonly Stack<List<Walker>> _spare = new Stack<List<Walker>>();
        readonly List<(int, int)> _past = new List<(int, int)>();

        /// <summary>How far from where they'd be somebody is, on the map.</summary>
        public Vector2 Off(int id) => _walkers.TryGetValue(id, out var walker) ? walker.Off : Vector2.Zero;

        /// <summary>Moves everybody on. isBlocked is whether something's in the way between two spots.</summary>
        public void Step(IReadOnlyList<Stroller> people, Func<Vector2, Vector2, bool> isBlocked, float dt)
        {
            if (dt <= 0) return;
            foreach (var walker in _walkers.Values) walker.Seen = false;
            _all.Clear();
            foreach (var one in people)
            {
                var at = new Vector2(one.At.X, one.At.Z);
                if (!_walkers.TryGetValue(one.Id, out var walker)) _walkers[one.Id] = walker = new Walker { At = at };
                if (walker.Seen) continue;
                // Smoothed, since they're where the clock says, and that's never quite even from one frame to the next.
                var going = Vector2.Distance(walker.At, at) < 1 ? (at - walker.At) / dt : Vector2.Zero;
                walker.Going = Vector2.Lerp(walker.Going, going, 1 - MathF.Exp(-8 * dt));
                (walker.Now, walker.At, walker.To, walker.Seen) = (one, at, Vector2.Zero, true);
                _all.Add(walker);
            }
            _gone.Clear();
            foreach (var (id, walker) in _walkers) if (!walker.Seen) _gone.Add(id);
            foreach (int id in _gone) _walkers.Remove(id);

            Gather();
            _near.Clear();
            for (int i = 0; i < _sets.Count; i++)
            {
                for (int j = i + 1; j < _sets.Count; j++) Meet(_sets[i], _sets[j], isBlocked);
                Mingle(_sets[i], isBlocked);
            }
            _past.Clear();
            foreach (var pair in _ways.Keys) if (!_near.Contains(pair)) _past.Add(pair);
            foreach (var pair in _past) _ways.Remove(pair);

            foreach (var walker in _all)
            {
                var to = walker.To.Length() > Farthest ? Vector2.Normalize(walker.To) * Farthest : walker.To;
                var next = Toward(walker.Off, to, (to.Length() > walker.Off.Length() ? Out : Back) * dt);
                // Not into a fence or a truck. They only squeeze in as far as they can.
                if (next != Vector2.Zero && isBlocked(walker.At, walker.At + next)) next = Toward(walker.Off, Vector2.Zero, Out * dt);
                walker.Off = next;
            }
        }

        /// <summary>A bunch that's strung out along the street, or has somebody running ahead, isn't one thing to walk around.</summary>
        void Gather()
        {
            foreach (var set in _sets)
            {
                set.Clear();
                _spare.Push(set);
            }
            _sets.Clear();
            foreach (var walker in _all) walker.Placed = false;
            foreach (var walker in _all)
            {
                if (walker.Placed) continue;
                var set = _spare.Count > 0 ? _spare.Pop() : new List<Walker>();
                _sets.Add(set);
                set.Add(walker);
                walker.Placed = true;
                for (int i = 0; i < set.Count; i++)
                    foreach (var other in _all)
                    {
                        if (other.Placed || !AreTogether(set[i], other)) continue;
                        set.Add(other);
                        other.Placed = true;
                    }
            }
        }

        static bool AreTogether(Walker m, Walker n)
        {
            if (m.Now.Group != n.Now.Group) return false;
            float far = Vector2.Distance(m.At, n.At);
            return m.Now.Heels || n.Now.Heels ? far < 3 : far < 1.8f && Vector2.Distance(m.Going, n.Going) < 0.6f;
        }

        static int First(List<Walker> set)
        {
            int first = int.MaxValue;
            foreach (var one in set) first = Math.Min(first, one.Now.Id);
            return first;
        }

        readonly List<Walker> _one = new List<Walker>(), _other = new List<Walker>();

        /// <summary>The ones in a group with each other, one by one.</summary>
        void Mingle(List<Walker> group, Func<Vector2, Vector2, bool> isBlocked)
        {
            for (int i = 0; i < group.Count; i++)
                for (int j = i + 1; j < group.Count; j++)
                {
                    if (group[i].Now.Heels || group[j].Now.Heels) continue;
                    _one.Clear();
                    _other.Clear();
                    _one.Add(group[i]);
                    _other.Add(group[j]);
                    Meet(_one, _other, isBlocked);
                }
        }

        void Meet(List<Walker> a, List<Walker> b, Func<Vector2, Vector2, bool> isBlocked)
        {
            // Always the same one first, whatever order they came in.
            int idA = First(a), idB = First(b);
            if (idA > idB) (a, b, idA, idB) = (b, a, idB, idA);
            var (atA, goingA) = Middle(a);
            var (atB, goingB) = Middle(b);
            if (Vector2.Distance(atA, atB) > 20) return;

            // Across the way they're closing in on each other, which is what's to their right as they walk.
            var closing = goingA - goingB;
            var along = closing.Length() >= Still ? closing : goingA + goingB;
            bool had = _ways.TryGetValue((idA, idB), out var way);
            if (along.Length() >= Still)
            {
                along = Vector2.Normalize(along);
                var right = new Vector2(along.Y, -along.X);
                way = had && Vector2.Dot(right, way) < 0 ? -right : right;
            }
            else if (!had)
            {
                // Standing around in the same place.
                var apart = atA - atB;
                way = apart.Length() > 0.05f ? Vector2.Normalize(apart) : Vector2.UnitX;
            }

            var forward = new Vector2(-way.Y, way.X);
            float right_ = float.MinValue, left = float.MinValue;
            Walker first = null;
            foreach (var m in a)
                foreach (var n in b)
                {
                    if (!IsMeeting(m, n, forward)) continue;
                    float over = Vector2.Dot(m.At - n.At, way), room = m.Now.Half + n.Now.Half;
                    (right_, left) = (Math.Max(right_, room - over), Math.Max(left, room + over));
                    first ??= m;
                }
            if (first == null || right_ <= 0 || left <= 0) return;
            _near.Add((idA, idB));
            if (!had)
            {
                // Whichever way's shorter, and to the right if it's all the same. The other way if there's something there.
                if (left < right_ - 0.05f) (way, right_, left) = (-way, left, right_);
                if (IsHemmed(a, b, way, right_, isBlocked) && !IsHemmed(a, b, -way, left, isBlocked)) way = -way;
            }
            _ways[(idA, idB)] = way;

            foreach (var m in a)
                foreach (var n in b)
                {
                    if (!IsMeeting(m, n, forward)) continue;
                    float over = m.Now.Half + n.Now.Half - Vector2.Dot(m.At - n.At, way);
                    if (over <= 0) continue;
                    float share = ShareOf(m, n);
                    Push(m, way, over * share);
                    Push(n, -way, over * (1 - share));
                }
        }

        static bool IsHemmed(List<Walker> a, List<Walker> b, Vector2 way, float need, Func<Vector2, Vector2, bool> isBlocked)
        {
            float share = ShareOf(a[0], b[0]);
            return share > 0 && isBlocked(a[0].At, a[0].At + way * Math.Min(Farthest, need * share)) ||
                share < 1 && isBlocked(b[0].At, b[0].At - way * Math.Min(Farthest, need * (1 - share)));
        }

        /// <summary>How much of it the first one does. Whoever's walking does more than somebody standing there.</summary>
        static float ShareOf(Walker m, Walker n) =>
            m.Now.Stays ? 0 : n.Now.Stays ? 1 : m.IsStill == n.IsStill ? 0.5f : m.IsStill ? 0.35f : 0.65f;

        static bool IsMeeting(Walker m, Walker n, Vector2 forward)
        {
            if (Math.Abs(m.Now.At.Y - n.Now.At.Y) > 1.5f || m.Now.Stays && n.Now.Stays) return false; // on another floor
            float far = Vector2.Dot(m.At - n.At, forward), closes = -Math.Sign(far) * Vector2.Dot(m.Going - n.Going, forward);
            return Math.Abs(far) < Math.Min(SeesTo, Beside + Math.Max(0, closes) * Ahead);
        }

        /// <summary>As far that way as the one who needs the most room says, and not the sum of them all.</summary>
        static void Push(Walker walker, Vector2 way, float far) => walker.To += way * Math.Max(0, far - Math.Max(0, Vector2.Dot(walker.To, way)));

        static (Vector2 at, Vector2 going) Middle(List<Walker> group)
        {
            Vector2 at = Vector2.Zero, going = Vector2.Zero;
            foreach (var one in group) (at, going) = (at + one.At, going + one.Going);
            return (at / group.Count, going / group.Count);
        }

        static Vector2 Toward(Vector2 from, Vector2 to, float most)
        {
            var way = to - from;
            float far = way.Length();
            return far <= most ? to : from + way / far * most;
        }
    }
}
