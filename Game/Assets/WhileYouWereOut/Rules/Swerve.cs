using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// For the police on their way to a call. When they get there is settled the moment they're called, and nothing holds them up. So this only
    /// moves them over: around whatever's in the road, and up over the curb if that's what it takes. (Issue 22)
    /// </summary>
    public static class Swerve
    {
        const float From = 16, Berth = 0.3f, OverCurb = 1.4f;

        /// <summary>How far over to be, to the left of the middle of the road, for somebody who'd be at left. way is 1 along the road and -1 back along it.</summary>
        public static float Around(float along, float left, int way, IReadOnlyList<Oncoming> things, float halfWide = 1, float halfLong = 2.5f)
        {
            float most = Road.Half - halfWide + OverCurb, moved = left, near = 0;
            foreach (var thing in things)
            {
                var there = Road.From(thing.At.X, thing.At.Y);
                float gap = Math.Abs(there.along - along);
                if (gap > From + 6 || Math.Abs(there.left) > Road.Half + 2) continue;
                float turn = (thing.Yaw - Road.YawAt(there.along)) * MathF.PI / 180, sin = Math.Abs(MathF.Sin(turn)), cos = Math.Abs(MathF.Cos(turn));
                float deep = thing.HalfLong * cos + thing.HalfWide * sin + halfLong, wide = thing.HalfWide * cos + thing.HalfLong * sin + halfWide + Berth;
                if (Math.Abs(there.left - left) >= wide) continue;
                float k = Math.Clamp(1 - (gap - deep - 0.5f) / (From - deep), 0, 1);
                k = Math.Min(1, k * 1.25f);
                k = k * k * (3 - 2 * k);
                float a = there.left - wide, b = there.left + wide;
                bool canA = a >= -most, canB = b <= most;
                float to = canA && (!canB || Math.Abs(a - left) <= Math.Abs(b - left)) ? a : canB ? b : left;
                if (k > near) (near, moved) = (k, left + (to - left) * k);
            }
            return moved;
        }
    }
}
