using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Pitched roofs over the flat ceilings, only for looks. Any shape of house is split into rectangles, each with
    /// its own ridge. Where one runs into another, it carries on underneath, so they meet in a valley.
    /// </summary>
    static class Roofs
    {
        const float Rise = 0.5f, Overhang = 0.3f;

        /// <summary>What a marker along an edge toward the street is called. It's as long as it's scaled, and what hangs there hangs from it. (Festive)</summary>
        public const string Edge = "Roof edge";

        /// <summary>rooms are the tiles with nothing but sky above them. Says which of them stay flat.</summary>
        public static List<Tile> Build(Transform house, IEnumerable<Tile> rooms, HashSet<Tile> allRooms)
        {
            if (!HouseView.Model("roof_slope") || !HouseView.Model("roof_corner") || !HouseView.Model("roof_ridge")) return rooms.ToList();
            var flat = new List<Tile>();
            var left = new HashSet<Tile>(rooms);
            while (left.Count > 0)
            {
                var part = new HashSet<Tile>();
                var next = new Stack<Tile>();
                next.Push(left.First());
                left.Remove(next.Peek());
                while (next.Count > 0)
                {
                    var t = next.Pop();
                    part.Add(t);
                    foreach (var n in new[] { new Tile(t.X + 1, t.Z, t.Y), new Tile(t.X - 1, t.Z, t.Y), new Tile(t.X, t.Z + 1, t.Y), new Tile(t.X, t.Z - 1, t.Y) })
                        if (left.Remove(n)) next.Push(n);
                }
                // A roof you could climb out onto from an upstairs window stays flat.
                bool beside = part.Any(t => Enumerable.Range(0, 9).Any(i => allRooms.Contains(new Tile(t.X + i % 3 - 1, t.Z + i / 3 - 1, t.Y + 1))));
                if (beside)
                {
                    flat.AddRange(part);
                    continue;
                }
                var bare = new HashSet<Tile>(part);
                while (bare.Count > 0)
                {
                    var (x0, z0, x1, z1) = Biggest(bare);
                    int y = part.First().Y;
                    bare.RemoveWhere(t => t.X >= x0 && t.X < x1 && t.Z >= z0 && t.Z < z1);
                    Cover(house, part, x0, z0, x1, z1, y);
                }
            }
            return flat;
        }

        static (int x0, int z0, int x1, int z1) Biggest(HashSet<Tile> tiles)
        {
            (int, int, int, int) best = default;
            int most = 0;
            foreach (var t in tiles.OrderBy(t => t.Z).ThenBy(t => t.X))
            {
                int wide = int.MaxValue;
                for (int z = t.Z; tiles.Contains(new Tile(t.X, z, t.Y)); z++)
                {
                    int x = t.X;
                    while (x - t.X < wide && tiles.Contains(new Tile(x, z, t.Y))) x++;
                    wide = x - t.X;
                    int area = wide * (z + 1 - t.Z);
                    if (area <= most) continue;
                    most = area;
                    best = (t.X, t.Z, x, z + 1);
                }
            }
            return best;
        }

        static void Cover(Transform house, HashSet<Tile> part, int x0, int z0, int x1, int z1, int y)
        {
            // The ridge goes the long way. On a square, it goes toward whatever it's joined to.
            bool Joins(Tile a, Tile b) => part.Contains(a) || part.Contains(b);
            bool alongX = x1 - x0 > z1 - z0 || x1 - x0 == z1 - z0 && (Joins(new Tile(x0 - 1, z0, y), new Tile(x1, z0, y)) || !Joins(new Tile(x0, z0 - 1, y), new Tile(x0, z1, y)));
            int span = alongX ? z1 - z0 : x1 - x0, under = (span + 1) / 2;

            // Run each end on under the next roof until this one is out of sight.
            bool Row(int at) => Enumerable.Range(alongX ? z0 : x0, span).All(i => part.Contains(alongX ? new Tile(at, i, y) : new Tile(i, at, y)));
            int from = alongX ? x0 : z0, to = alongX ? x1 : z1, low = 0, high = 0;
            while (low < under && Row(from - low - 1)) low++;
            while (high < under && Row(to + high)) high++;
            from -= low;
            to += high;
            bool lowEnd = low < under, highEnd = high < under;

            float middle = (from + to) / 2f, length = to - from, across = alongX ? (z0 + z1) / 2f : (x0 + x1) / 2f;
            var root = new GameObject("Roof").transform;
            root.SetParent(house, false);
            root.localPosition = new Vector3(alongX ? middle : across, (y + 1) * HouseLayout.StoryHeight, alongX ? across : middle);
            root.localRotation = Quaternion.Euler(0, alongX ? 0 : 90, 0);
            // Turned sideways, the root's right is the house's south.
            bool rightEnd = alongX ? highEnd : lowEnd, leftEnd = alongX ? lowEnd : highEnd;

            // Scaled out from the ridge, so the same slope carries on past the walls.
            var slopes = new GameObject("Slopes").transform;
            slopes.SetParent(root, false);
            slopes.localPosition = Vector3.down * Rise * Overhang;
            float grow = (span + 2 * Overhang) / span;
            slopes.localScale = new Vector3(1, grow, grow);

            void Put(string name, Transform parent, Vector3 at, float yaw, Vector3 scale)
            {
                var model = HouseView.Model(name);
                if (!model) return;
                var piece = new GameObject(name).transform;
                piece.SetParent(parent, false);
                piece.localPosition = at;
                piece.localRotation = Quaternion.Euler(0, yaw, 0);
                piece.localScale = scale;
                HouseView.AddModel(model, piece, Vector3.zero, Color.gray);
            }

            float right = length / 2 + (rightEnd ? Overhang : 0), leftmost = -length / 2 - (leftEnd ? Overhang : 0);
            float start = leftmost + (leftEnd ? 1 : 0), end = right - (rightEnd ? 1 : 0);
            int rows = span / 2;
            for (int row = 0; row < rows; row++)
                foreach (int side in new[] { 1, -1 })
                {
                    float up = row * Rise, z = side * (span / 2f - row - 0.5f), yaw = side > 0 ? 0 : 180;
                    // One long piece, or there'd be hundreds.
                    if (end - start > 0.01f) Put("roof_slope", slopes, new Vector3((start + end) / 2, up, z), yaw, new Vector3(end - start, 1, 1));
                    if (Winter.IsHere) Put(row == 0 ? "snow_roof_eave" : "snow_roof_slope", slopes, new Vector3((leftmost + right) / 2, up, z), yaw, new Vector3(right - leftmost, 1, 1));
                    if (rightEnd) Put("roof_corner", slopes, new Vector3(right - 0.5f, up, z), yaw, new Vector3(side, 1, 1));
                    if (leftEnd) Put("roof_corner", slopes, new Vector3(leftmost + 0.5f, up, z), yaw, new Vector3(-side, 1, 1));
                    foreach (int gable in new[] { 1, -1 })
                    {
                        if (gable > 0 ? !rightEnd : !leftEnd) continue;
                        Put("roof_gable", root, new Vector3(gable * length / 2, up, z), yaw, Vector3.one);
                        for (int below = 0; below < row; below++) Put("roof_gable_fill", root, new Vector3(gable * length / 2, below * Rise, z), 0, Vector3.one);
                    }
                }
            // Along the bottom of it, or up one side and down the other.
            float eave = (y + 1) * HouseLayout.StoryHeight - Rise * Overhang - 0.02f;
            void Mark(Vector3 a, Vector3 b)
            {
                var edge = new GameObject(Edge).transform;
                edge.SetParent(house, false);
                edge.localPosition = (a + b) / 2;
                edge.localRotation = Quaternion.FromToRotation(Vector3.right, (b - a).normalized);
                edge.localScale = new Vector3((b - a).magnitude, 1, 1);
            }
            if (alongX) Mark(new Vector3(middle + leftmost, eave, z0 - Overhang - 0.03f), new Vector3(middle + right, eave, z0 - Overhang - 0.03f));
            else if (lowEnd)
            {
                float z = from - Overhang - 0.03f;
                var peak = new Vector3(across, eave + (span / 2f + Overhang) * Rise, z);
                foreach (int side in new[] { -1, 1 }) Mark(new Vector3(across + side * (span / 2f + Overhang), eave, z), peak);
            }
            if (span % 2 == 0) return;
            Put("roof_ridge", slopes, new Vector3((leftmost + right) / 2, rows * Rise, 0), 0, new Vector3(right - leftmost, 1, 1));
            if (Winter.IsHere) Put("snow_roof_ridge", slopes, new Vector3((leftmost + right) / 2, rows * Rise, 0), 0, new Vector3(right - leftmost, 1, 1));
            foreach (int gable in new[] { 1, -1 })
            {
                if (gable > 0 ? !rightEnd : !leftEnd) continue;
                foreach (int side in new[] { 1, -1 })
                    Put("roof_gable", root, new Vector3(gable * length / 2, rows * Rise, side * 0.25f), side > 0 ? 0 : 180, new Vector3(1, 0.5f, 0.5f));
                for (int below = 0; below < rows; below++) Put("roof_gable_fill", root, new Vector3(gable * length / 2, below * Rise, 0), 0, Vector3.one);
            }
        }
    }
}
