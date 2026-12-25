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
        struct Stop
        {
            public float Along, Far, Across;
            public int Road, Junction, Via; // the junction it's at one side of, or -1
            public bool Done;
        }

        /// <summary>Stretches of the road to drive, one after the other. Where one ends, the next starts just across the junction.</summary>
        public static List<(float from, float to)> Between(float from, float to)
        {
            var stops = new List<Stop>();
            void Add(float along, int junction, float across) =>
                stops.Add(new Stop { Along = along, Road = WhileYouWereOut.Rules.Road.SideAt(along)?.Index ?? -1, Junction = junction, Across = across, Far = float.MaxValue, Via = -1 });
            Add(from, -1, 0);
            Add(to, -1, 0);
            int first = WhileYouWereOut.Rules.Road.MostSquares, last = 0;
            void Reach(float along)
            {
                int square = WhileYouWereOut.Rules.Road.StreetAt(along) / WhileYouWereOut.Rules.Road.Sides;
                (first, last) = (Math.Min(first, square), Math.Max(last, square));
            }
            foreach (float end in new[] { from, to })
                if (WhileYouWereOut.Rules.Road.IsMain(end)) Reach(end);
            var junctions = WhileYouWereOut.Rules.Road.Junctions;
            for (int i = 0; i < junctions.Count; i++)
            {
                Add(junctions[i].A, i, junctions[i].Across);
                Add(junctions[i].B, i, junctions[i].Across);
                if (stops[0].Road >= 0 && stops[^1].Road == stops[0].Road || stops[1].Road >= 0 && stops[^1].Road == stops[1].Road) Reach(junctions[i].A);
            }
            for (int square = Math.Max(0, first - 1); square <= last + 1 && square < WhileYouWereOut.Rules.Road.MostSquares; square++)
            {
                Add(WhileYouWereOut.Rules.Road.CrossingIn(square), junctions.Count + square, 0);
                Add(WhileYouWereOut.Rules.Road.CrossingOut(square), junctions.Count + square, 0);
            }
            var all = stops.ToArray();
            all[0].Far = 0;
            while (!all[1].Done)
            {
                int next = -1;
                for (int i = 0; i < all.Length; i++)
                    if (!all[i].Done && (next < 0 || all[i].Far < all[next].Far)) next = i;
                all[next].Done = true;
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i].Done) continue;
                    bool same = all[i].Road == all[next].Road, across = all[i].Junction >= 0 && all[i].Junction == all[next].Junction;
                    if (!same && !across) continue;
                    float far = same ? Math.Abs(all[i].Along - all[next].Along) : float.MaxValue;
                    if (across) far = Math.Min(far, all[i].Across);
                    if (all[next].Far + far < all[i].Far) (all[i].Far, all[i].Via) = (all[next].Far + far, next);
                }
            }
            var way = new List<(float from, float to)>();
            for (int i = 1; all[i].Via >= 0; i = all[i].Via)
            {
                var (a, b) = (all[all[i].Via], all[i]);
                if (a.Junction >= 0 && a.Junction == b.Junction) continue; // over it
                if (way.Count > 0 && way[0].from == b.Along && Math.Sign(way[0].to - way[0].from) == Math.Sign(b.Along - a.Along)) way[0] = (a.Along, way[0].to);
                else way.Insert(0, (a.Along, b.Along));
            }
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
