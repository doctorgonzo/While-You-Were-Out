using System;
using System.Globalization;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What a driver's game tells the server about the van, a step at a time. The server only goes by the average speed over a step, so a short one
    /// after a long one can look like it sped up too quickly. Then it says it took a little longer, and makes that up on the next. (DriveAway)
    /// </summary>
    public sealed class VanSteps
    {
        public const float Longest = 0.3f; // the server won't hear of a longer one

        JobVan _told;

        /// <summary>From here, as far as the server knows.</summary>
        public void Start(JobVan from) => _told = from;

        /// <summary>The line for how it's moved since the last one. Since is the time that's gone by, and what's left over from it after.</summary>
        public string Step(JobVan now, ref float since)
        {
            _told ??= now;
            float dt = Math.Clamp(since, 0.001f, Longest);
            while (dt < Longest && !BreakIn.CanRoll(_told, now.At, now.Yaw, dt)) dt = Math.Min(Longest, dt + 0.005f);
            since -= dt;
            _told = new JobVan(now.At, now.Yaw, new Vector2(now.At.X - _told.At.X, now.At.Z - _told.At.Z).Length() / dt);
            return string.Format(CultureInfo.InvariantCulture, "roll {0:0.######} {1:0.####} {2:0.####} {3:0.##}\n", dt, now.At.X, now.At.Z, now.Yaw);
        }
    }
}
