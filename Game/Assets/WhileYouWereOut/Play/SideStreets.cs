using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>The roads that turn off the main one. They curve, so they're sheets laid just over the grass, the way the paths are. (docs/plan-map.md)</summary>
    public sealed partial class Neighborhood
    {
        const float SidewalkUp = 0.011f, TarmacUp = 0.013f, PaintUp = 0.022f;

        static Vector2 Flat2(System.Numerics.Vector2 p) => new Vector2(p.X, p.Y);

        /// <summary>On the tarmac of the main road, where a side road hasn't started yet.</summary>
        static bool OnMain(System.Numerics.Vector2 at, float over = 0) => Road.From(at.X, at.Y) is var (along, left) && Road.IsMain(along) && Mathf.Abs(left) < RoadHalf + over;

        /// <summary>On the tarmac of any road but this one, or of this one where it crosses itself.</summary>
        bool OnAnother(Road.Side side, System.Numerics.Vector2 at, float over = 0) => (side == Road.West ? OnOtherPass(at, over) : OnMain(at, over)) || Road.SidesFor(_perSide).Any(other => other != side && other.IsOn(at, over));

        /// <summary>Where side roads join the main one's straight bits: how far along, on which side, and how far to either side of that it's open.</summary>
        IEnumerable<(float along, int left, float half)> Mouths()
        {
            foreach (var side in Road.SidesFor(_perSide))
                foreach (var junction in Road.Junctions)
                {
                    if (junction.Across > 0 || Road.SideAt(junction.B) != side) continue;
                    float turn = Mathf.Abs(Mathf.DeltaAngle(Road.YawAt(junction.A), Road.YawAt(junction.B)));
                    if (turn < 45 || turn > 135) continue; // it goes straight on at a bend
                    var inside = Road.At(junction.B + (junction.B == side.Starts ? 10 : -10), 0) - Road.At(junction.A, 0);
                    var left = Road.At(junction.A, 1) - Road.At(junction.A, 0);
                    yield return (junction.A, System.Numerics.Vector2.Dot(inside, left) > 0 ? 1 : -1, side.Half);
                }
        }

        /// <summary>Whether a road goes straight on where the main one bends, so there's nothing around the outside of it.</summary>
        bool IsOpenBend(System.Numerics.Vector2 middle) => Road.SidesFor(_perSide).Any(side =>
            Road.Junctions.Any(j => j.Across > 0 && Road.SideAt(j.B) == side && System.Numerics.Vector2.Distance(Road.At(j.A, 0), middle) < Road.Bend + 0.1f));

        /// <summary>Whether there's a side road here, or nearly. The main road west of town counts, since it's made the same way.</summary>
        bool IsBySideRoad(float x, float z, float gap) => Road.West.Covers(new System.Numerics.Vector2(x, z), gap) || Road.SidesFor(_perSide).Any(side => side.Covers(new System.Numerics.Vector2(x, z), gap));

        void BuildSideRoads()
        {
            BuildSideRoad(Road.West);
            foreach (var side in Road.SidesFor(_perSide)) BuildSideRoad(side);
        }

        void BuildSideRoad(Road.Side side)
        {
            // In lengths, for the lamps, the same as the main road.
            const float length = 10;
            bool west = side == Road.West; // which has no start or end to stop at, only more road
            float from = side.Starts - (west ? Past : 0), whole = side.Ends - from;
            void Strip(string name, float right, float left, Color color, float above, System.Func<float, bool> isThere)
            {
                int steps = Mathf.CeilToInt(whole / 0.8f), most = Mathf.CeilToInt(length / 0.8f);
                float each = whole / steps;
                var (a, b) = (new List<Vector2>(), new List<Vector2>());
                void End()
                {
                    if (a.Count > 1) Sheet(name, a.ToArray(), b.ToArray(), color, above);
                    a.Clear();
                    b.Clear();
                }
                for (int i = 0; i <= steps; i++)
                {
                    float along = from + i * each;
                    if (!isThere(along))
                    {
                        End();
                        continue;
                    }
                    a.Add(Flat2(Road.At(along, right)));
                    b.Add(Flat2(Road.At(along, left)));
                    if (a.Count <= most) continue;
                    var (lastA, lastB) = (a[^1], b[^1]);
                    End();
                    a.Add(lastA);
                    b.Add(lastB);
                }
                End();
            }
            Strip("Street", -side.Half, side.Half, HouseView.StreetColor, TarmacUp, along =>
                // All the way under the edge of the main road, and right across the outside of a bend.
                west || !(OnMain(Road.At(along, 0), -1.8f) && OnMain(Road.At(along, -side.Half), -0.1f) && OnMain(Road.At(along, side.Half), -0.1f)));
            bool walked = side.Edge > side.Half;
            var end = Road.At(side.Ends, 0);
            bool Turns(System.Numerics.Vector2 at, float gap) => side.IsDeadEnd && System.Numerics.Vector2.Distance(at, end) < Road.Turnaround + gap;
            if (walked)
                foreach (int way in new[] { -1, 1 })
                {
                    float inner = way * side.Half, outer = way * side.Edge;
                    bool IsThere(float along) => !OnAnother(side, Road.At(along, inner), -0.05f) && !Turns(Road.At(along, outer), -0.5f);
                    Strip("Sidewalk", Mathf.Min(inner, outer), Mathf.Max(inner, outer), HouseView.SidewalkColor, SidewalkUp, IsThere);
                    int curbs = Mathf.CeilToInt(whole / 2);
                    float each = whole / curbs, at = way * (side.Half + 0.1f);
                    for (int i = 0; i < curbs; i++)
                    {
                        float along = from + (i + 0.5f) * each;
                        if (!IsThere(along - each / 2) || !IsThere(along + each / 2) || Turns(Road.At(along, at), 0.3f)) continue;
                        // Around a bend, one side of the road is longer than the other.
                        float reach = System.Numerics.Vector2.Distance(Road.At(along - each / 2, at), Road.At(along + each / 2, at));
                        PutBy("curb", along, at, way > 0 ? 180 : 0, stretch: reach + 0.02f);
                    }
                }
            if (walked)
                for (float along = west ? from + 2 : side.Starts + 18; along < side.Ends - (west ? 3 : 14); along += Plot / 2)
                    if (!Road.Junctions.Any(j => Mathf.Abs(j.A - along) < 9 || Mathf.Abs(j.B - along) < 9)) Pave("Line", along - 1.2f, along + 1.2f, -0.07f, 0.07f, LineColor, PaintUp, collides: false);

            if (side.IsDeadEnd) TurnAround(side);
            if (west) return; // BuildOutskirts has its signs

            // Stop before you're out in the road, and what it's called.
            var post = new Vector3(0.1f, 2.4f, 0.1f);
            foreach (int way in side.IsDeadEnd ? new[] { -1 } : new[] { -1, 1 })
            {
                float mouth = way < 0 ? side.Starts : side.Ends, back = 0;
                float stops = 0, off = side.Half + 0.6f, over = way * (side.Half + (walked ? 1 : 0.6f));
                // Where one curves off another there's still road beside it a good way in, and neither sign can stand on that.
                for (; back < 45; back += 0.25f)
                {
                    stops = mouth - way * (back + 4.5f);
                    if (!OnAnother(side, Road.At(mouth - way * back, 0)) && !OnAnother(side, Road.At(stops, -way * off), 0.15f) && !OnAnother(side, Road.At(stops + way * 1.5f, over), 0.15f)) break;
                }
                PutBy("stop_sign", stops, -way * off, way > 0 ? 270 : 90, post);
                if (walked)
                    for (float across = -3.2f; across < 3.5f; across += 0.8f)
                        if (PutBy("crosswalk_stripe", stops + way * 1.6f, across, 90) is { } stripe) stripe.transform.localPosition += Vector3.up * TarmacUp;
                var sign = OnStreet(stops + way * 1.5f, Top, over);
                bool eastWest = Mathf.Abs(Mathf.Sin(Road.YawAt(mouth) * Mathf.Deg2Rad)) > 0.7f;
                string main = Road.NameAt(Road.Junctions.First(j => j.B == mouth).A);
                if (Put("street_sign", sign, 0, new Vector3(0.1f, 2.6f, 0.1f)) is { } names) StreetSign.Write(names.transform, eastWest ? side.Name : main, eastWest ? main : side.Name);
            }
        }

        /// <summary>The round bit at a dead end.</summary>
        void TurnAround(Road.Side side)
        {
            var middle = Flat2(Road.At(side.Ends, 0));
            float yaw = Road.YawAt(side.Ends);
            const int pieces = 32;
            const float curb = Road.Turnaround, outside = curb + HouseView.SidewalkWidth;
            // How much of it is the way in, in degrees either side of that.
            float open = Mathf.Asin((RoadHalf + 0.1f) / curb) * Mathf.Rad2Deg;
            Vector2[] Ring(float radius, float from, float to, int n) => Enumerable.Range(0, n + 1).Select(i =>
            {
                float turn = (yaw + 180 + Mathf.Lerp(from, to, i / (float)n)) * Mathf.Deg2Rad;
                return middle + new Vector2(Mathf.Sin(turn), Mathf.Cos(turn)) * radius;
            }).ToArray();
            for (int quarter = 0; quarter < 4; quarter++)
                Sheet("Street", Ring(0, quarter * 90, quarter * 90 + 90, 8), Ring(curb, quarter * 90, quarter * 90 + 90, 8), HouseView.StreetColor, TarmacUp);
            float around = 360 - 2 * open;
            for (int i = 0; i < 4; i++)
            {
                float from = open + around * i / 4, to = open + around * (i + 1) / 4;
                Sheet("Sidewalk", Ring(curb, from, to, 8), Ring(outside, from, to, 8), HouseView.SidewalkColor, SidewalkUp);
            }
            var marks = Ring(curb + 0.1f, open, 360 - open, pieces);
            for (int i = 0; i < pieces; i++)
            {
                var (a, b) = (marks[i], marks[i + 1]);
                // The road can still be turning as it comes in.
                if (new[] { a, b }.Any(m => Road.From(m.x, m.y) is var (on, left) && Road.SideAt(on) == side && on < side.Ends && Mathf.Abs(left) < side.Half)) continue;
                // It faces the same way as on the left of a road that goes around clockwise.
                float along = Mathf.Atan2(b.x - a.x, b.y - a.y) * Mathf.Rad2Deg;
                Put("curb", new Vector3((a.x + b.x) / 2, Top, (a.y + b.y) / 2), along + 90, stretch: (b - a).magnitude + 0.02f);
            }
        }
    }
}
