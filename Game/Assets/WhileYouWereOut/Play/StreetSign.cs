using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Writes a street's name on both blades of a street sign, in blocky letters like the ones on the stop sign.
    /// They're real shapes and not a font, so they're lit like the rest of the sign and hidden behind whatever's in front.
    /// </summary>
    public static class StreetSign
    {
        const float LowBlade = 2.33f, HighBlade = 2.52f, Widest = 0.84f, Tallest = 0.1f, Out = 0.016f; // from the model
        const int Rows = 5, Space = 2;

        static readonly Dictionary<char, string[]> Letters = new Dictionary<char, string[]>
        {
            ['A'] = new[] { "0110", "1001", "1111", "1001", "1001" }, ['B'] = new[] { "1110", "1001", "1110", "1001", "1110" },
            ['C'] = new[] { "0111", "1000", "1000", "1000", "0111" }, ['D'] = new[] { "1110", "1001", "1001", "1001", "1110" },
            ['E'] = new[] { "1111", "1000", "1110", "1000", "1111" }, ['F'] = new[] { "1111", "1000", "1110", "1000", "1000" },
            ['G'] = new[] { "0111", "1000", "1011", "1001", "0111" }, ['H'] = new[] { "1001", "1001", "1111", "1001", "1001" },
            ['I'] = new[] { "1", "1", "1", "1", "1" }, ['J'] = new[] { "0001", "0001", "0001", "1001", "0110" },
            ['K'] = new[] { "1001", "1010", "1100", "1010", "1001" }, ['L'] = new[] { "1000", "1000", "1000", "1000", "1111" },
            ['M'] = new[] { "10001", "11011", "10101", "10001", "10001" }, ['N'] = new[] { "10001", "11001", "10101", "10011", "10001" },
            ['O'] = new[] { "0110", "1001", "1001", "1001", "0110" }, ['P'] = new[] { "1110", "1001", "1110", "1000", "1000" },
            ['Q'] = new[] { "0110", "1001", "1001", "1010", "0101" }, ['R'] = new[] { "1110", "1001", "1110", "1010", "1001" },
            ['S'] = new[] { "0111", "1000", "0110", "0001", "1110" }, ['T'] = new[] { "11111", "00100", "00100", "00100", "00100" },
            ['U'] = new[] { "1001", "1001", "1001", "1001", "0110" }, ['V'] = new[] { "10001", "10001", "10001", "01010", "00100" },
            ['W'] = new[] { "10001", "10001", "10101", "11011", "10001" }, ['X'] = new[] { "10001", "01010", "00100", "01010", "10001" },
            ['Y'] = new[] { "10001", "01010", "00100", "00100", "00100" }, ['Z'] = new[] { "1111", "0001", "0110", "1000", "1111" },
        };

        public static void Write(Transform sign, string name)
        {
            name = name.ToUpperInvariant();
            int Wide(char c) => Letters.TryGetValue(c, out var shape) ? shape[0].Length : Space;
            int cells = name.Sum(Wide) + name.Length - 1;
            float wide = Mathf.Min(Widest / cells, 0.02f), tall = Tallest / Rows;

            var corners = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var (facing, height) in new[] { (Vector3.back, LowBlade), (Vector3.forward, LowBlade), (Vector3.left, HighBlade), (Vector3.right, HighBlade) })
            {
                var right = Vector3.Cross(Vector3.up, -facing);
                Vector3 At(float x, float y) => facing * Out + right * ((x - cells / 2f) * wide) + Vector3.up * (height + (Rows / 2f - y) * tall);
                int from = 0;
                foreach (char c in name)
                {
                    if (Letters.TryGetValue(c, out var shape))
                        for (int y = 0; y < Rows; y++)
                            for (int x = 0; x < shape[y].Length; x++)
                            {
                                if (shape[y][x] != '1') continue;
                                int n = corners.Count;
                                corners.AddRange(new[] { At(from + x, y + 1), At(from + x, y), At(from + x + 1, y), At(from + x + 1, y + 1) });
                                triangles.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
                            }
                    from += Wide(c) + 1;
                }
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(corners);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            var letters = new GameObject("Name", typeof(MeshFilter), typeof(MeshRenderer));
            letters.transform.SetParent(sign, false);
            letters.GetComponent<MeshFilter>().sharedMesh = mesh;
            letters.GetComponent<Renderer>().sharedMaterial = Look.Material(new Color(0.93f, 0.92f, 0.88f));
        }
    }
}
