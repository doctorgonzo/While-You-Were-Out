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

        internal static readonly Dictionary<char, string[]> Letters = new Dictionary<char, string[]>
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
            ['0'] = new[] { "0110", "1001", "1001", "1001", "0110" }, ['1'] = new[] { "01", "11", "01", "01", "01" },
            ['2'] = new[] { "1110", "0001", "0110", "1000", "1111" }, ['3'] = new[] { "1110", "0001", "0110", "0001", "1110" },
            ['4'] = new[] { "1001", "1001", "1111", "0001", "0001" }, ['5'] = new[] { "1111", "1000", "1110", "0001", "1110" },
            ['6'] = new[] { "0110", "1000", "1110", "1001", "0110" }, ['7'] = new[] { "1111", "0001", "0010", "0100", "0100" },
            ['8'] = new[] { "0110", "1001", "0110", "1001", "0110" }, ['9'] = new[] { "0110", "1001", "0111", "0001", "0110" },
            ['$'] = new[] { "01111", "10100", "01110", "00101", "11110" }, [','] = new[] { "0", "0", "0", "1", "1" }, ['.'] = new[] { "0", "0", "0", "0", "1" },
            [':'] = new[] { "0", "1", "0", "1", "0" }, ['!'] = new[] { "1", "1", "1", "0", "1" }, ['-'] = new[] { "000", "000", "111", "000", "000" },
            ['"'] = new[] { "101", "101", "000", "000", "000" }, ['\''] = new[] { "1", "1", "0", "0", "0" },
        };

        /// <summary>
        /// The names of the two streets that meet there, each on the blade that runs the same way it does: the low one east and west,
        /// the high one north and south, when the sign isn't turned.
        /// </summary>
        public static void Write(Transform sign, string eastWest, string northSouth)
        {
            var white = new Color(0.93f, 0.92f, 0.88f);
            Write(sign, eastWest, Out, Widest, Tallest, white, (Vector3.back, LowBlade), (Vector3.forward, LowBlade));
            Write(sign, northSouth, Out, Widest, Tallest, white, (Vector3.left, HighBlade), (Vector3.right, HighBlade));
        }

        /// <summary>For the best house on the street. The board and stakes are only here until there's a model with the words on it.</summary>
        public static void PutUpYardOfTheMonth(Transform at)
        {
            if (HouseView.Model("yard_of_the_month") is GameObject model && model)
            {
                HouseView.AddModel(model, at, Vector3.zero, Color.gray);
                return;
            }
            foreach (float x in new[] { -0.25f, 0.25f }) Look.Box("Stake", at, new Vector3(x, 0.35f, 0), new Vector3(0.04f, 0.7f, 0.03f), new Color(0.5f, 0.36f, 0.22f), collides: false);
            Look.Box("Border", at, new Vector3(0, 0.66f, 0), new Vector3(0.74f, 0.5f, 0.04f), new Color(0.12f, 0.36f, 0.18f), collides: false);
            Look.Box("Board", at, new Vector3(0, 0.66f, 0), new Vector3(0.68f, 0.44f, 0.05f), new Color(0.95f, 0.94f, 0.88f), collides: false);
            var green = new Color(0.1f, 0.32f, 0.15f);
            foreach (var (words, height, tall) in new[] { ("Yard", 0.79f, 0.11f), ("of the", 0.665f, 0.07f), ("Month", 0.54f, 0.11f) })
                Write(at, words, 0.028f, 0.58f, tall, green, (Vector3.back, height), (Vector3.forward, height));
        }

        internal static void Write(Transform sign, string name, float outward, float widest, float tallest, Color color, params (Vector3 facing, float height)[] faces)
        {
            name = name.ToUpperInvariant();
            int Wide(char c) => Letters.TryGetValue(c, out var shape) ? shape[0].Length : Space;
            int cells = name.Sum(Wide) + name.Length - 1;
            float tall = tallest / Rows, wide = Mathf.Min(widest / cells, tall);

            var corners = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var (facing, height) in faces)
            {
                var right = Vector3.Cross(Vector3.up, -facing);
                Vector3 At(float x, float y) => facing * outward + right * ((x - cells / 2f) * wide) + Vector3.up * (height + (Rows / 2f - y) * tall);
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
            letters.GetComponent<Renderer>().sharedMaterial = Look.Material(color);
        }
    }
}
