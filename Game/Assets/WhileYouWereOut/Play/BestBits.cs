using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Finds the parts of a tape that are worth watching, and cuts them together.</summary>
    public static class BestBits
    {
        public struct Moment
        {
            public float Time;
            public int Tape, Worth;
        }

        /// <summary>What's on the monitor at one point in a video: which camera's tape, and how far along it is.</summary>
        public struct Shot
        {
            public float At, Time;
            public int Tape;
        }

        const float Apart = 3, Before = 1.8f, After = 1.7f, Step = 1 / 30f;
        const float SlowFrom = -0.15f, SlowTo = 0.55f, Slow = 0.3f;
        const int WorthSlowing = 9, AFace = 5;

        /// <summary>Goes through every tape for traps going off, things breaking, and people ending up on the floor. If it's all quiet, it's whenever they're seen.</summary>
        public static List<Moment> Find(BreakIn plan, EntityState[] before, List<Tape> tapes)
        {
            var found = new List<Moment>();
            for (int t = 0; t < tapes.Count; t++)
            {
                var states = (EntityState[])before.Clone();
                var frames = tapes[t].Frames;
                for (int f = 0; f < frames.Count; f++)
                {
                    if (f > 0 && frames[f].SawRobber && !frames[f - 1].SawRobber) found.Add(new Moment { Time = frames[f].Time, Tape = t, Worth = 1 });
                    foreach (var seen in frames[f].Seen)
                    {
                        int worth = HouseSounds.Worth(HouseSounds.OnTape(plan, plan.Entities[seen.Entity], states[seen.Entity], seen.State));
                        // It's better with somebody in the picture.
                        if (worth > 0 && frames[f].Time > 0) found.Add(new Moment { Time = frames[f].Time, Tape = t, Worth = worth + (frames[f].SawRobber ? 2 : 0) });
                        states[seen.Entity] = seen.State;
                    }
                }
            }
            if (found.Any(m => m.Worth > 3)) found.RemoveAll(m => m.Worth <= 3);
            return Thin(found);
        }

        /// <summary>The same thing from two cameras, or one trap after another, is one moment.</summary>
        static List<Moment> Thin(IEnumerable<Moment> found)
        {
            var kept = new List<Moment>();
            foreach (var m in found.OrderByDescending(m => m.Worth).ThenBy(m => m.Time))
                if (kept.All(k => Mathf.Abs(k.Time - m.Time) > Apart)) kept.Add(m);
            return kept.OrderBy(m => m.Time).ToList();
        }

        /// <summary>The closest they came to looking straight into a camera, if they ever did.</summary>
        static Moment? Face(BreakIn plan, List<Tape> tapes)
        {
            Moment? best = null;
            float closest = 4.5f;
            for (int t = 0; t < tapes.Count; t++)
            {
                foreach (var frame in tapes[t].Frames)
                {
                    var eye = tapes[t].PoseAt(plan.House, frame.Time).Position.ToUnity(); // a bodycam's moves (Issue 34)
                    if (!frame.SawRobber || !frame.Signal) continue;
                    foreach (var seen in frame.Seen)
                    {
                        const int cant = (int)(RobberFlags.Dead | RobberFlags.Down | RobberFlags.Absent);
                        if (plan.Entities[seen.Entity].Kind != EntityKind.Robber || (seen.State.State & cant) != 0) continue;
                        if (seen.Entity != 0 && (seen.State.State & (int)RobberFlags.Shopping) != 0) continue; // they were only buying milk
                        var to = eye - (seen.State.Position.ToUnity() + Vector3.up * 1.6f);
                        var facing = Quaternion.Euler(0, seen.State.Yaw, 0) * Vector3.forward;
                        if (to.magnitude >= closest || Vector3.Dot(new Vector3(to.x, 0, to.z).normalized, facing) < 0.9f) continue;
                        closest = to.magnitude;
                        best = new Moment { Time = frame.Time, Tape = t, Worth = AFace };
                    }
                }
            }
            return best;
        }

        /// <summary>What goes in a reel: everything good, and a look at who did it.</summary>
        public static List<Moment> ForReel(BreakIn plan, EntityState[] before, List<Tape> tapes, int most)
        {
            var found = Find(plan, before, tapes);
            if (Face(plan, tapes) is { } face) found = Thin(found.Append(face));
            return found.OrderByDescending(m => m.Worth).Take(most).OrderBy(m => m.Time).ToList();
        }

        /// <summary>One after another, with a bit before and after each. The best of them slow down.</summary>
        public static List<Shot> Cut(List<Moment> moments, List<Tape> tapes)
        {
            var take = new List<Shot>();
            float at = 0, upTo = 0;
            foreach (var m in moments)
            {
                float length = tapes[m.Tape].Length, time = Mathf.Max(upTo, m.Time - Before);
                for (; time < m.Time + After; at += Step)
                {
                    take.Add(new Shot { At = at, Time = Mathf.Min(time, length), Tape = m.Tape }); // it holds on the last picture
                    bool slow = m.Worth >= WorthSlowing && time > m.Time + SlowFrom && time < m.Time + SlowTo;
                    time += Step * (slow ? Slow : 1);
                }
                upTo = time;
            }
            return take;
        }
    }
}
