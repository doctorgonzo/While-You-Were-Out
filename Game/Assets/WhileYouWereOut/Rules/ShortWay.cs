using System;
using System.Collections.Generic;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The shortest way from one place on the road to another. The road's one long line, except that it crosses itself once in every square,
    /// and anybody driving can turn off there. (docs/plan-cops.md)
    /// </summary>
    public static class ShortWay
    {
        /// <summary>Stretches of the road to drive, one after the other. Where one ends and the next starts is the same spot on the map.</summary>
        public static List<(float from, float to)> Between(float from, float to)
        {
            int a = Road.StreetAt(Math.Min(from, to)) / Road.Sides, b = Road.StreetAt(Math.Max(from, to)) / Road.Sides;
            var stops = new List<(float along, int square)> { (from, -1), (to, -2) };
            for (int square = Math.Max(0, a - 1); square <= b + 1 && square < Road.MostSquares; square++)
            {
                stops.Add((Road.CrossingIn(square), square));
                stops.Add((Road.CrossingOut(square), square));
            }
            stops.Sort((x, y) => x.along.CompareTo(y.along));
            int count = stops.Count;
            var far = new float[count];
            var via = new int[count];
            var done = new bool[count];
            for (int i = 0; i < count; i++) (far[i], via[i]) = (stops[i].square == -1 ? 0 : float.MaxValue, -1);
            int end = stops.FindIndex(s => s.square == -2);
            while (!done[end])
            {
                int next = -1;
                for (int i = 0; i < count; i++)
                    if (!done[i] && (next < 0 || far[i] < far[next])) next = i;
                done[next] = true;
                for (int i = 0; i < count; i++)
                {
                    bool beside = Math.Abs(i - next) == 1, crossing = stops[i].square >= 0 && stops[i].square == stops[next].square;
                    if (done[i] || !beside && !crossing) continue;
                    float so = far[next] + (crossing ? 0 : Math.Abs(stops[i].along - stops[next].along));
                    if (so < far[i]) (far[i], via[i]) = (so, next);
                }
            }
            var way = new List<(float, float)>();
            for (int i = end; via[i] >= 0; i = via[i])
                if (stops[i].square < 0 || stops[i].square != stops[via[i]].square) way.Insert(0, (stops[via[i]].along, stops[i].along));
            return way;
        }

        /// <summary>How far that is to drive.</summary>
        public static float Far(float from, float to)
        {
            float far = 0;
            foreach (var (a, b) in Between(from, to)) far += Math.Abs(b - a);
            return far;
        }

        /// <summary>Where you'd be this many meters on, and which way along the road you'd be going: 1 or -1.</summary>
        public static (float along, int way) On(float from, float to, float meters)
        {
            (float, int) at = (from, to < from ? -1 : 1);
            foreach (var (a, b) in Between(from, to))
            {
                float far = Math.Abs(b - a);
                if (far < 0.001f) continue;
                int way = b < a ? -1 : 1;
                if (meters <= far) return (a + way * meters, way);
                meters -= far;
                at = (b, way);
            }
            return at;
        }
    }
}
