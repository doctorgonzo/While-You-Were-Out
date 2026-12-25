using System;
using System.Collections.Generic;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The shortest way from one place on the road to another, by any road there is. The main one's a long line that crosses itself once in every
    /// square, and side roads turn off it and come back to it. (docs/plan-cops.md, docs/plan-map.md)
    /// </summary>
    public static class ShortWay
    {
        /// <summary>One side of a junction, or of where the main road crosses itself.</summary>
        struct Stop
        {
            public float Along, Across;
            public int Road, Other; // the other side of it
        }

        /// <summary>All of them, in the order they come along each road, one road after another. -1 is the main one.</summary>
        static readonly Stop[] Stops = MakeStops();
        static readonly Dictionary<int, (int first, int end)> OnRoad = MakeRoads();

        static int RoadOf(float along) => Road.SideAt(along)?.Index ?? -1;

        static Stop[] MakeStops()
        {
            var pairs = new List<(float a, float b, float across)>();
            foreach (var junction in Road.Junctions) pairs.Add((junction.A, junction.B, junction.Across));
            for (int square = 0; square < Road.MostSquares; square++) pairs.Add((Road.CrossingIn(square), Road.CrossingOut(square), 0));
            var all = new List<(Stop stop, int pair)>();
            for (int i = 0; i < pairs.Count; i++)
                foreach (float along in new[] { pairs[i].a, pairs[i].b })
                    all.Add((new Stop { Along = along, Across = pairs[i].across, Road = RoadOf(along) }, i));
            all.Sort((x, y) => x.stop.Road != y.stop.Road ? x.stop.Road.CompareTo(y.stop.Road) : x.stop.Along != y.stop.Along ? x.stop.Along.CompareTo(y.stop.Along) : x.pair.CompareTo(y.pair));
            var stops = new Stop[all.Count];
            for (int i = 0; i < stops.Length; i++)
            {
                stops[i] = all[i].stop;
                stops[i].Other = all.FindIndex(o => o.pair == all[i].pair && o.stop.Along != all[i].stop.Along);
            }
            return stops;
        }

        static Dictionary<int, (int, int)> MakeRoads()
        {
            var roads = new Dictionary<int, (int, int)>();
            for (int i = 0; i < Stops.Length; i++) roads[Stops[i].Road] = (roads.TryGetValue(Stops[i].Road, out var had) ? had.Item1 : i, i + 1);
            return roads;
        }

        /// <summary>Stretches of the road to drive, one after the other. Where one ends, the next starts just across the junction.</summary>
        public static List<(float from, float to)> Between(float from, float to)
        {
            int start = RoadOf(from), goal = RoadOf(to), last = -1; // the stop it's reached from, or -1 for straight there
            float best = start == goal ? Math.Abs(to - from) : float.MaxValue;
            var far = new float[Stops.Length];
            Array.Fill(far, float.MaxValue);
            var via = new int[Stops.Length];
            var next = new List<(float far, int stop)>(); // a heap: the nearest is always first
            void Reach(int stop, float off, int by)
            {
                if (off >= far[stop] || off >= best) return;
                (far[stop], via[stop]) = (off, by);
                next.Add((off, stop));
                for (int i = next.Count - 1, up; i > 0 && next[i].far < next[up = (i - 1) / 2].far; i = up) (next[i], next[up]) = (next[up], next[i]);
            }
            if (OnRoad.TryGetValue(start, out var road))
            {
                int after = road.first;
                while (after < road.end && Stops[after].Along < from) after++;
                if (after < road.end) Reach(after, Stops[after].Along - from, -1);
                if (after > road.first) Reach(after - 1, from - Stops[after - 1].Along, -1);
            }
            while (next.Count > 0)
            {
                var (off, stop) = next[0];
                next[0] = next[^1];
                next.RemoveAt(next.Count - 1);
                for (int i = 0; ;)
                {
                    int down = 2 * i + 1;
                    if (down >= next.Count) break;
                    if (down + 1 < next.Count && next[down + 1].far < next[down].far) down++;
                    if (next[i].far <= next[down].far) break;
                    (next[i], next[down]) = (next[down], next[i]);
                    i = down;
                }
                if (off >= best) break;
                if (off > far[stop]) continue;
                var at = Stops[stop];
                if (at.Road == goal && off + Math.Abs(to - at.Along) < best) (best, last) = (off + Math.Abs(to - at.Along), stop);
                var (first, end) = OnRoad[at.Road];
                // How far apart they are comes first. Adding one along and taking off the other rounds, and two at the same spot could come out
                // nearer than no distance at all, which goes around in circles forever.
                if (stop > first) Reach(stop - 1, off + (at.Along - Stops[stop - 1].Along), stop);
                if (stop + 1 < end) Reach(stop + 1, off + (Stops[stop + 1].Along - at.Along), stop);
                Reach(at.Other, off + at.Across, stop);
            }
            var stops = new List<int>();
            for (int stop = last; stop >= 0; stop = via[stop]) stops.Insert(0, stop);
            var way = new List<(float from, float to)>();
            float here = from;
            void Go(float there)
            {
                if (there == here) return;
                if (way.Count > 0 && way[^1].to == here && Math.Sign(way[^1].to - way[^1].from) == Math.Sign(there - here)) way[^1] = (way[^1].from, there);
                else way.Add((here, there));
            }
            for (int i = 0; i < stops.Count; i++)
            {
                float along = Stops[stops[i]].Along;
                if (i == 0 || Stops[stops[i - 1]].Other != stops[i]) Go(along); // or it's over the junction
                here = along;
            }
            Go(to);
            if (way.Count == 0 || way[0].from != from) way.Insert(0, (from, from));
            if (way[^1].to != to) way.Add((to, to));
            return way;
        }

        /// <summary>How far that is to drive.</summary>
        public static float Far(float from, float to) => Far(Between(from, to));

        static float Far(List<(float from, float to)> way)
        {
            float far = 0;
            for (int i = 0; i < way.Count; i++) far += Math.Abs(way[i].to - way[i].from) + (i > 0 ? Gap(way[i - 1].to, way[i].from) : 0);
            return far;
        }

        static float Gap(float from, float to)
        {
            float far = System.Numerics.Vector2.Distance(Road.At(from, 0), Road.At(to, 0));
            return far < 0.05f ? 0 : far;
        }

        /// <summary>Where you'd be this many meters on, and which way along the road you'd be going: 1 or -1.</summary>
        public static (float along, int way) On(float from, float to, float meters)
        {
            (float along, int way) at = (from, to < from ? -1 : 1);
            var all = Between(from, to);
            for (int i = 0; i < all.Count; i++)
            {
                var (a, b) = all[i];
                if (i > 0 && Gap(all[i - 1].to, a) is > 0 and var gap)
                {
                    // Partway over a junction, it's the far side of it they're heading for.
                    meters -= gap;
                    if (meters <= 0) return (a, b == a ? at.way : b < a ? -1 : 1);
                }
                float far = Math.Abs(b - a);
                if (far < 0.001f)
                {
                    at.along = b;
                    continue;
                }
                int way = b < a ? -1 : 1;
                if (meters <= far) return (a + way * meters, way);
                meters -= far;
                at = (b, way);
            }
            return at;
        }
    }
}
