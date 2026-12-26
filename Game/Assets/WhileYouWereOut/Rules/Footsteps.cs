using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Where somebody's shuffled to since they asked to go in somewhere. The server has them starting where they asked from, and doesn't
    /// believe in anybody being suddenly somewhere else, so once they're in, the job hears how they got there. (docs/plan-one-body.md, step 3d)
    /// </summary>
    public sealed class Footsteps
    {
        const float Apart = 0.25f; // meters
        const float Creep = 1.8f, Walks = 3.2f, Runs = 5.5f; // meters a second, all of them under the fastest anybody's believed to go
        const float LongestStep = 0.25f; // seconds, which is under the most the server takes in one go

        readonly List<(Vector3 at, float pace, bool crouched)> _at = new List<(Vector3, float, bool)>();

        public void Clear() => _at.Clear();

        /// <summary>
        /// They're here now, and how they got here, since a dog or somebody asleep hears about that. Going back over their own steps, or
        /// around in circles, comes to nothing.
        /// </summary>
        public void Add(Vector3 at, float speed, bool crouched)
        {
            int back = _at.FindIndex(p => Flat(p.at, at) < Apart);
            if (back >= 0) _at.RemoveRange(back + 1, _at.Count - back - 1);
            else _at.Add((at, Pace(speed, crouched), crouched));
        }

        static float Pace(float speed, bool crouched) => crouched ? Creep : speed > Walks + 0.5f ? Runs : Walks;

        /// <summary>Walks them from where the job has them to where they are now.</summary>
        public void Retrace(BreakIn job, Vector3 now, float yaw, float pitch, RobberFlags flags)
        {
            var last = (at: now, pace: Pace(0, (flags & RobberFlags.Crouched) != 0), crouched: (flags & RobberFlags.Crouched) != 0);
            foreach (var step in _at.Append(last)) Walk(job, step.at, yaw, pitch, flags & ~RobberFlags.Crouched | (step.crouched ? RobberFlags.Crouched : 0), step.pace);
        }

        static void Walk(BreakIn job, Vector3 to, float yaw, float pitch, RobberFlags flags, float pace)
        {
            var from = job.States[job.Me.Id].Position;
            float takes = Flat(from, to) / pace;
            if (takes < 0.005f) return;
            int steps = (int)Math.Ceiling(takes / LongestStep);
            for (int i = 1; i <= steps; i++) job.MoveRobber(Vector3.Lerp(from, to, i / (float)steps), yaw, pitch, flags, takes / steps);
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
    }
}
