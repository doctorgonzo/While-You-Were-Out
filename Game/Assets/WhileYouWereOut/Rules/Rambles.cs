using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// A way to walk that isn't straight through town: in from one end, down a side street or two, and out again. It only goes by which roads
    /// there are and where they meet, so new ones get walked down as soon as they're on the map. Spots are on the map. (docs/plan-map.md)
    /// </summary>
    public sealed class Ramble
    {
        const float InFromEdge = 0.75f, Step = 3, Corner = Road.Edge - InFromEdge, Longest = 2700; // meters, and the last one's seconds

        public Route Route { get; private set; }

        // Which way along the road they're going, up to each of these times. Somebody who runs needs to know.
        readonly List<(float until, int way)> _ways = new List<(float, int)>();

        public int WayAt(float time)
        {
            foreach (var (until, way) in _ways) if (time < until) return way;
            return _ways.Count > 0 ? _ways[^1].way : 1;
        }

        /// <summary>The ends of town that people on foot come and go by.</summary>
        static float[] Ends(int perSide) => new[] { Road.FootWest, Road.NorthEnd(perSide) + Road.OutOfSight };

        /// <summary>How many of them there should be next to everybody who goes straight through. It's more the more side streets there are.</summary>
        public static float Share(int perSide) => Math.Clamp((Road.SidesFor(perSide).Sum(s => s.Length) + Math.Max(0, Road.FootWest - Road.WestEnd)) / 2000, 0.8f, 2.5f);

        /// <summary>One of them, or null if there's nowhere to go but straight through.</summary>
        public static Ramble Pick(long seed, int perSide, float pace)
        {
            var luck = new Luck(seed, 53);
            var sides = Road.SidesFor(perSide).ToList();
            if (sides.Count == 0) return null;
            var ends = Ends(perSide);
            for (int tries = 0; tries < 4; tries++)
            {
                var by = new List<float> { ends[luck.Next(2)] };
                for (int more = 1 + luck.Next(2); more > 0; more--)
                {
                    // All the way down one, or to the end of it and back if it doesn't go anywhere.
                    var side = sides[luck.Next(sides.Count)];
                    bool turned = !side.IsDeadEnd && luck.Next() < 0.5;
                    by.Add(turned ? side.Ends : side.Starts);
                    by.Add(turned ? side.Starts : side.IsDeadEnd ? side.Ends - 1 : side.Ends);
                }
                by.Add(ends[luck.Next(2)]);
                var way = new List<(float from, float to)>();
                float far = 0;
                for (int i = 1; i < by.Count; i++)
                    foreach (var part in ShortWay.Between(by[i - 1], by[i]))
                        if (Math.Abs(part.to - part.from) > 0.5f)
                        {
                            way.Add(part);
                            far += Math.Abs(part.to - part.from);
                        }
                if (way.Count > 0 && far / pace < Longest) return new Ramble(way, luck.Next() < 0.5 ? 1 : -1, luck.Next(-0.25f, 0.25f), pace);
            }
            return null;
        }

        /// <summary>The longest that any of them takes, in seconds, for somebody at this pace.</summary>
        public static float Lasts => Longest * 1.2f;

        static float Beside(float along, int side, float over) => side * (Road.EdgeAt(along) - InFromEdge + (Road.EdgeAt(along) > Road.Half ? over : 0));

        static Vector2 Heading(float along, bool on)
        {
            float turn = (Road.YawAt(along) + (on ? 0 : 180)) * MathF.PI / 180;
            return new Vector2(MathF.Sin(turn), MathF.Cos(turn));
        }

        /// <summary>Where somebody going straight on from one spot crosses the line they'd come in to the other one by, if that's just ahead.</summary>
        static Vector2? Meet(Vector2 from, Vector2 going, Vector2 to, Vector2 then)
        {
            float cross = going.X * then.Y - going.Y * then.X;
            if (Math.Abs(cross) < 0.2f) return null;
            var off = to - from;
            float ahead = (off.X * then.Y - off.Y * then.X) / cross, before = (off.Y * going.X - off.X * going.Y) / cross;
            return ahead > 0.3f && ahead < 14 && before > 0.3f && before < 14 ? from + going * ahead : (Vector2?)null;
        }

        Ramble(List<(float from, float to)> way, int side, float over, float pace)
        {
            float lastYaw = float.NaN;
            Vector2? skipped = null, was = null;
            void To(Vector2 at, float yaw, bool must)
            {
                if (Route == null) Route = new Route(at);
                else if (!must && Math.Abs(yaw - lastYaw) < 0.01f) skipped = at; // still straight on
                else
                {
                    if (skipped is { } there) Route.Go(there, pace);
                    skipped = null;
                    Route.Go(at, pace);
                }
                (lastYaw, was) = (yaw, at);
            }
            float cutWas = 0;
            // On the west side it's out of the elevator at City Hall, and back into it.
            if (way[0].from == Road.FootWest)
            {
                foreach (var spot in CityHall.WayOut)
                    if (Route == null) Route = new Route(spot).Stay(CityHall.Rides, 180);
                    else Route.Go(spot, pace);
                _ways.Add((Route.Lasts, 1));
            }
            for (int i = 0; i < way.Count; i++)
            {
                var (from, to) = way[i];
                int on = to > from ? 1 : -1;
                bool back = i > 0 && Math.Abs(way[i - 1].to - from) < 0.01f; // the same road, on or back the way they came
                // Short of the corner, and not from the middle of the junction.
                float length = Math.Abs(to - from), cut = Math.Min(Corner, length * 0.4f);
                float starts = i == 0 || back ? from : from + on * cut, ends = i == way.Count - 1 || Math.Abs(way[i + 1].from - to) < 0.01f ? to : to - on * cut;
                // Whichever side of the next street is nearer, so they don't cross for nothing.
                if (i > 0 && was is { } here) side = Vector2.Distance(here, Road.At(starts, Beside(starts, 1, over))) < Vector2.Distance(here, Road.At(starts, Beside(starts, -1, over))) ? 1 : -1;
                // Around by where the two sidewalks meet, if they do.
                if (i > 0 && !back && was is { } left && Meet(left, Heading(way[i - 1].to - Math.Sign(way[i - 1].to - way[i - 1].from) * cutWas, way[i - 1].to > way[i - 1].from), Road.At(starts, Beside(starts, side, over)), Heading(starts, on > 0)) is { } corner)
                    To(corner, float.NaN, true);
                cutWas = Math.Abs(to - ends);
                for (float gone = 0, all = Math.Abs(ends - starts); ; gone = Math.Min(all, gone + Step))
                {
                    float along = starts + on * gone;
                    To(Road.At(along, Beside(along, side, over)), Road.YawAt(along), gone == 0 || gone >= all);
                    if (gone >= all) break;
                }
                _ways.Add((Route.Lasts, on));
            }
            if (way[^1].to != Road.FootWest) return;
            foreach (var spot in CityHall.WayIn) Route.Go(spot, pace);
            Route.Stay(CityHall.Rides, 180);
        }
    }
}
