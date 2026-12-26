using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>Something going on in the street. One that's scary gets run from, and the rest gets stared at.</summary>
    public struct Commotion
    {
        /// <summary>The same for as long as it's the same one, so nobody's surprised by it twice.</summary>
        public long Id;
        public Vector2 At;
        public bool Scary;
    }

    /// <summary>
    /// What the neighbors on the sidewalk do about it all: they stop and stare, they run, and they get knocked down, get up again, and have
    /// something to say about it. Nobody's ever worse off than that. Each has a timetable that every game knows, so it's how far behind it they
    /// are, or ahead. The server runs it. (Issue 22)
    /// </summary>
    public sealed partial class Bystanders
    {
        /// <summary>
        /// Indoors is for somebody who'd be out if there weren't a burglar in their house, or if they hadn't run home. What's after that is what they do about a
        /// burglar, and then they make their way back to where they left the sidewalk. (Witnesses)
        /// </summary>
        public enum Does { Walk, Stare, Flee, Down, Rise, Fume, Soaked, Indoors, ToPhone, Calls, ToHide, Confronts, Returns }

        const float SeesWithin = 16, ScaredWithin = 10, Runs = 4.4f, StaysDown = 3.5f, Rises = 1.6f, Fumes = 3.2f, Thrown = 1.4f, WalksBack = 0.9f, ShakesOff = 1.6f;

        public sealed class Person
        {
            public int Id { get; internal set; }

            /// <summary>Seconds behind their timetable, or ahead of it if it's less than nothing.</summary>
            public float Late { get; internal set; }
            public Does Doing { get; internal set; }
            public Vector2 At { get; internal set; }
            public float Yaw { get; internal set; }
            public float Speed { get; internal set; }

            /// <summary>Goes up each time they've got something to shout.</summary>
            public int Yells { get; internal set; }
            public bool Here { get; internal set; }

            internal Vector2 Off, Look;
            internal float For, Lasts, Seen;
            internal int Runs;
            internal long What;
            internal readonly HashSet<long> Knows = new HashSet<long>();

            // The crime they've seen, how sure they are, and what they're doing about it. (Witnesses)
            internal long Case;
            internal Vector2 CaseAt, Goal;
            internal int CaseLot, Waits;
            internal bool CaseTold, CaseInside, SeesIt, ByRoute, GoesOn, Hurries;
            internal float Sure, SawIt, Held, Shouted, Again;
            internal (long what, long player) Face; // the last one they got a good look at
            internal bool IsSure => Sure >= SureAfter;
            internal readonly WayRound Around = new WayRound();
        }

        readonly Dictionary<int, Person> _people = new Dictionary<int, Person>();
        float _time;

        public IEnumerable<Person> People => _people.Values;
        public Person Find(int id) => _people.TryGetValue(id, out var person) ? person : null;
        public float LateBy(int id) => Find(id)?.Late ?? 0;

        /// <summary>They're back on time. It's only for somebody who's indoors, where nobody sees the difference.</summary>
        public void Forgive(int id)
        {
            if (Find(id) is { Here: false } who) who.Late = 0;
        }

        public void Run(float dt, Func<Func<int, float>, IEnumerable<Townsperson>> folk, IReadOnlyList<Commotion> things, Func<Vector2, bool> isNear, Surroundings around = null)
        {
            dt = Math.Min(dt, 0.6f);
            _time += dt;
            foreach (var person in _people.Values) person.Here = false;
            float gone = dt; // everybody starts from where they were back then, like the cars do
            foreach (var one in folk(id => LateBy(id) + gone))
            {
                var on = new Vector2(one.X, one.Z);
                bool had = _people.TryGetValue(one.Id, out var who), near = had && who.Doing > Does.Indoors || isNear(on);
                if (!had)
                {
                    if (!near) continue;
                    _people[one.Id] = who = new Person { Id = one.Id, Yaw = one.Yaw };
                }
                (who.Here, who.Seen) = (near, _time);
                if (!near)
                {
                    Settle(who, knows: false);
                    (who.Doing, who.Off) = (Does.Walk, Vector2.Zero);
                }
                Go(who, one, on, things, around, dt);
            }
            _outside.Clear();
            foreach (var one in folk(LateBy))
            {
                _outside.Add(one.Id);
                if (_people.TryGetValue(one.Id, out var who)) who.At = new Vector2(one.X, one.Z) + who.Off;
            }
            SeeWhoGotHome(_outside);
            // Whoever lives here gets remembered for longer, since their car's as late as they were.
            foreach (int left in _people.Where(p => _time - p.Value.Seen > (p.Key < 0 ? 600 : 60)).Select(p => p.Key).ToList())
            {
                LetGo(_people[left]);
                _people.Remove(left);
            }
        }

        readonly HashSet<int> _outside = new HashSet<int>();

        void Go(Person who, in Townsperson one, Vector2 on, IReadOnlyList<Commotion> things, Surroundings around, float dt)
        {
            who.At = on + who.Off;
            who.For += dt;
            if (IsUp(who.Doing))
            {
                Notice(who, things);
                if (around != null && who.Doing != Does.Flee) Watch(who, around, dt);
                if (around != null && who.IsSure && _time >= who.Again && who.Doing is Does.Walk or Does.Stare) ActOn(who, one, around);
                if (around != null && Carry(who, one, on, around, dt)) return;
            }
            if (who.Doing != Does.Walk && who.For > who.Lasts)
            {
                who.For = 0;
                bool soaked = who.Doing == Does.Soaked; // who's had their say already
                (who.Doing, who.Lasts) = who.Doing == Does.Down ? (Does.Rise, Rises) : who.Doing == Does.Rise || soaked ? (Does.Fume, Fumes) : (who.Off.Length() > FarOff ? Does.Returns : Does.Walk, 0);
                who.Hurries = false;
                if (who.Doing == Does.Fume && !soaked) who.Yells++;
            }
            (who.Yaw, who.Speed) = (one.Yaw, one.Speed);
            if (who.Doing == Does.Walk)
            {
                float off = who.Off.Length();
                who.Off = off <= WalksBack * dt ? Vector2.Zero : who.Off * (1 - WalksBack * dt / off);
                return;
            }
            if (who.Doing == Does.Flee)
            {
                bool forward = who.Runs == one.Way;
                who.Late += forward ? dt * (1 - Runs / one.Pace) : dt * (1 + Runs / one.Pace);
                who.Speed = one.Speed > 0 ? Runs : 0;
                if (!forward && one.Speed > 0) who.Yaw = (one.Yaw + 180) % 360;
                return;
            }
            who.Late += dt;
            who.Speed = 0;
            if (Vector2.Distance(who.Look, who.At) > 0.1f) who.Yaw = Route.YawOf(who.Look - who.At);
        }

        static void Notice(Person who, IReadOnlyList<Commotion> things)
        {
            foreach (var thing in things)
            {
                if (thing.Id == who.What && who.Doing == Does.Stare) who.Look = thing.At; // it moves
                float far = Vector2.Distance(thing.At, who.At);
                if (far > (thing.Scary ? ScaredWithin : SeesWithin) || who.Doing == Does.Flee || !thing.Scary && who.Doing != Does.Walk) continue;
                if (!who.Knows.Add(thing.Id)) continue;
                var luck = new Luck(who.Id ^ thing.Id * 31, 23);
                if (!thing.Scary && luck.Next() < 0.2) continue; // seen it before
                if (thing.Scary) Scare(who, thing.At, thing.Id);
                else StopAndLook(who, thing.At, thing.Id, luck.Next(6, 13));
            }
        }

        /// <summary>Somebody standing there's emptied a trash can over them. False if they've got something worse going on, or aren't here. (Issue 59)</summary>
        public bool Soak(int id, Vector2 from)
        {
            if (!(Find(id) is { Here: true } who) || !IsUp(who.Doing)) return false;
            (who.Doing, who.For, who.Lasts, who.Look, who.Speed) = (Does.Soaked, 0, ShakesOff, from, 0);
            return true;
        }

        /// <summary>A van's hit them, going this way. They go down, and that's all that ever happens to them. False if they're down already, or not here.</summary>
        public bool Knock(int id, Vector2 from, Vector2 going)
        {
            if (!(Find(id) is { Here: true } who) || !IsUp(who.Doing)) return false;
            (who.Doing, who.For, who.Lasts, who.Look, who.Speed) = (Does.Down, 0, StaysDown, from, 0);
            if (going.Length() is > 0.1f and var fast) who.Off += going / fast * Math.Min(Thrown, fast * 0.2f);
            return true;
        }
    }
}
