using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>When an animal in the road minds a car: soon enough to get out from in front of it, and only if it's coming their way. (Issue 105)</summary>
    public static class Fright
    {
        const float Notices = 1.7f, Berth = 0.8f, Scary = 1.5f; // seconds before it gets there, meters to the side of it, and meters a second

        /// <summary>The way out from in front of whichever car gets here first, or null if none's coming.</summary>
        public static Vector2? WayOut(IReadOnlyList<Oncoming> cars, Vector2 at)
        {
            Vector2? way = null;
            float soonest = Notices;
            foreach (var car in cars)
            {
                float speed = car.Going.Length();
                if (speed < Scary) continue;
                Vector2 ahead = car.Going / speed, right = new Vector2(ahead.Y, -ahead.X), to = at - car.At;
                float along = Vector2.Dot(to, ahead), across = Vector2.Dot(to, right);
                if (along < -car.HalfLong || Math.Abs(across) > car.HalfWide + Berth) continue;
                float when = Math.Max(0, along - car.HalfLong) / speed;
                if (when >= soonest) continue;
                soonest = when;
                // Mostly off to the nearer side, and a little along with it.
                way = Vector2.Normalize(right * (across < 0 ? -1 : 1) + ahead * 0.35f);
            }
            return way;
        }
    }
}
