using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Finds the wheels on a car that's all one piece, so they can be taken off it and rolled. Forward is +Z, and the ground's at 0.
    /// </summary>
    public static class WheelCut
    {
        public sealed class Wheel
        {
            public Vector3 Middle;
            public float Radius;
            /// <summary>The hubcap: how far out to the side it is, and how big. 0 if there isn't one.</summary>
            public float FaceAt, FaceRadius;
            /// <summary>Where each of its triangles starts in the list.</summary>
            public readonly List<int> Triangles = new List<int>();
        }

        sealed class Piece
        {
            public Vector3 Low = new Vector3(float.MaxValue), High = new Vector3(float.MinValue);
            public readonly List<int> Triangles = new List<int>();
            public Vector3 Size => High - Low;
            public Vector3 Middle => (High + Low) / 2;
        }

        public static List<Wheel> Find(IReadOnlyList<Vector3> points, IReadOnlyList<int> triangles)
        {
            // Corners in the same place are the same piece, however many sides meet there.
            var places = new Dictionary<(int, int, int), int>();
            var place = new int[points.Count];
            var part = new List<int>();
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                var key = ((int)MathF.Round(p.X * 5000), (int)MathF.Round(p.Y * 5000), (int)MathF.Round(p.Z * 5000));
                if (!places.TryGetValue(key, out place[i]))
                {
                    places[key] = place[i] = part.Count;
                    part.Add(part.Count);
                }
            }
            int Root(int i)
            {
                while (part[i] != i) i = part[i] = part[part[i]];
                return i;
            }
            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                int first = Root(place[triangles[i]]);
                part[Root(place[triangles[i + 1]])] = first;
                part[Root(place[triangles[i + 2]])] = first;
            }
            var pieces = new Dictionary<int, Piece>();
            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                int root = Root(place[triangles[i]]);
                if (!pieces.TryGetValue(root, out var piece)) pieces[root] = piece = new Piece();
                piece.Triangles.Add(i);
                for (int k = 0; k < 3; k++)
                {
                    piece.Low = Vector3.Min(piece.Low, points[triangles[i + k]]);
                    piece.High = Vector3.Max(piece.High, points[triangles[i + k]]);
                }
            }

            var wheels = new List<Wheel>();
            foreach (var tire in pieces.Values.Where(IsTire))
            {
                var wheel = new Wheel { Middle = tire.Middle, Radius = tire.Size.Y / 2 };
                wheel.Triangles.AddRange(tire.Triangles);
                foreach (var cap in pieces.Values)
                {
                    var off = cap.Middle - tire.Middle;
                    if (cap == tire || Math.Abs(off.Y) > 0.03f || Math.Abs(off.Z) > 0.03f || cap.Size.Y > tire.Size.Y || cap.Size.Z > tire.Size.Z) continue;
                    if (cap.Low.X < tire.Low.X - 0.06f || cap.High.X > tire.High.X + 0.06f) continue;
                    wheel.Triangles.AddRange(cap.Triangles);
                    if (cap.Size.Y / 2 <= wheel.FaceRadius) continue;
                    wheel.FaceRadius = cap.Size.Y / 2;
                    wheel.FaceAt = tire.Middle.X > 0 ? cap.High.X : cap.Low.X;
                }
                wheels.Add(wheel);
            }
            return wheels;
        }

        /// <summary>Round from the side, about as wide as a tire, and on the ground.</summary>
        static bool IsTire(Piece piece)
        {
            var size = piece.Size;
            return Math.Abs(piece.Low.Y) < 0.05f && size.X > 0.15f && size.X < 0.4f && size.Y > 0.5f && size.Y < 1.1f && Math.Abs(size.Y - size.Z) < 0.05f
                && Math.Abs(piece.Middle.X) > 0.5f;
        }
    }
}
