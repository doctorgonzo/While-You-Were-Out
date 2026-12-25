using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>Setting things down where they don't run into each other, float, or sink.</summary>
    public static class Placing
    {
        /// <summary>Where the middle of each of these goes, side by side with a gap between them, around 0.</summary>
        public static float[] InARow(IReadOnlyList<float> widths, float gap)
        {
            float all = gap * Math.Max(0, widths.Count - 1);
            foreach (float wide in widths) all += wide;
            var middles = new float[widths.Count];
            float at = -all / 2;
            for (int i = 0; i < middles.Length; i++)
            {
                middles[i] = at + widths[i] / 2;
                at += widths[i] + gap;
            }
            return middles;
        }

        /// <summary>
        /// Something long, set across the way out, moved over along itself until it's clear of something else. half is half its length,
        /// and half how deep it is. room is how far the other thing sticks out from its own middle, with whatever gap there should be.
        /// </summary>
        public static Vector2 ClearOf(Vector2 at, Vector2 outward, Vector2 half, Vector2 other, float room)
        {
            var along = new Vector2(outward.Y, -outward.X);
            float over = Vector2.Dot(other - at, along), off = Vector2.Dot(other - at, outward);
            if (Math.Abs(off) >= half.Y + room || Math.Abs(over) >= half.X + room) return at;
            return at + along * (over - (over < 0 ? -1 : 1) * (half.X + room));
        }

        /// <summary>
        /// How something that's been left lying down comes to rest, from the corners it's made of: how far it tips around its long side (z), in
        /// degrees, and how high its lowest corner is then. It ends up whichever way it lies lowest.
        /// </summary>
        public static (float tip, float low) AtRest(IReadOnlyList<Vector3> corners, float most = 35)
        {
            if (corners.Count == 0) return (0, 0);
            var middle = Vector3.Zero;
            foreach (var corner in corners) middle += corner / corners.Count;
            var best = (tip: 0f, low: 0f, high: float.MaxValue);
            for (float tip = -most; tip <= most; tip += 0.5f)
            {
                float turn = tip * (float)Math.PI / 180, sin = (float)Math.Sin(turn), cos = (float)Math.Cos(turn);
                float low = float.MaxValue;
                foreach (var c in corners) low = Math.Min(low, c.X * sin + c.Y * cos);
                float high = middle.X * sin + middle.Y * cos - low;
                if (high < best.high) best = (tip, low, high);
            }
            return (best.tip, best.low);
        }
    }
}
