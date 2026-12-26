using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Which side of a door somebody's on, going by where their feet are. They have to be well past it before it counts, one way or the
    /// other, so standing on the step doesn't put them in and out of the house. (docs/plan-one-body.md, step 3c)
    /// </summary>
    public static class Threshold
    {
        /// <summary>How far past counts. It has to be less than the nearest anybody can get to the middle of a wall.</summary>
        public const float Past = 0.3f;

        static readonly Vector3[] Around = { new Vector3(Past, 0, 0), new Vector3(-Past, 0, 0), new Vector3(0, 0, Past), new Vector3(0, 0, -Past) };

        /// <summary>Whether they're in there now, given whether they were the last time.</summary>
        public static bool IsIn(HouseLayout house, Vector3 feet, bool was)
        {
            if (house.IsInside(feet) == was) return was;
            foreach (var step in Around)
                if (house.IsInside(feet + step) == was) return was; // still in the doorway
            return !was;
        }
    }
}
