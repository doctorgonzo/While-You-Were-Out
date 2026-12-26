using System.IO.Compression;
using System.Numerics;
using System.Text;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Trucks and police cars come in one piece, and the game cuts their wheels off so they can roll. This is the real art.</summary>
public sealed class WheelCutTests
{
    [TestCase("bucket_truck", 6), TestCase("sewer_truck", 6), TestCase("garbage_truck", 6)]
    [TestCase("telecom_van", 4), TestCase("cable_van", 4), TestCase("gas_truck", 4), TestCase("water_truck", 4), TestCase("oil_truck", 4)]
    [TestCase("police_car", 4), TestCase("police_wagon", 4), TestCase("unmarked_car", 4), TestCase("car_parked", 4)]
    public void EveryWheelComesOff(string model, int count)
    {
        var (points, triangles) = Biggest(model);
        var wheels = WheelCut.Find(points, triangles);
        Assert.That(wheels, Has.Count.EqualTo(count));
        foreach (var wheel in wheels)
        {
            Assert.That(wheels.Count(w => Vector3.Distance(w.Middle, wheel.Middle with { X = -wheel.Middle.X }) < 0.02f), Is.EqualTo(1), "one across from it");
            Assert.That(wheel.Radius, Is.InRange(0.28f, 0.5f));
            Assert.That(wheel.FaceRadius, Is.InRange(0.15f, wheel.Radius), "a hubcap");
            Assert.That(MathF.Sign(wheel.FaceAt), Is.EqualTo(MathF.Sign(wheel.Middle.X)), "on the outside");
            // Nothing that isn't the wheel goes around with it.
            foreach (int start in wheel.Triangles)
                for (int k = 0; k < 3; k++)
                {
                    var off = points[triangles[start + k]] - wheel.Middle;
                    Assert.That(new Vector2(off.Y, off.Z).Length(), Is.LessThan(wheel.Radius * 1.08f));
                    Assert.That(Math.Abs(off.X), Is.LessThan(0.26f));
                }
        }
        var each = wheels.SelectMany(w => w.Triangles).ToList();
        Assert.That(each, Is.Unique);
        var all = each.ToHashSet();
        var left = Enumerable.Range(0, triangles.Count).Where(i => !all.Contains(i / 3 * 3)).Select(i => points[triangles[i]]).ToList();
        Assert.That(left.Max(p => p.Y) - left.Min(p => p.Y), Is.GreaterThan(1), "the body's still there");
        Assert.That(left.Max(p => p.Z) - left.Min(p => p.Z), Is.GreaterThan(4));
        Assert.That(left.Min(p => p.Y), Is.GreaterThan(0.02f), "and nothing's left standing where the wheels were");
    }

    [Test]
    public void ABoxHasNoWheels()
    {
        Vector3[] box = [new(-1, 0, -1), new(1, 0, -1), new(1, 1, 1), new(-1, 1, 1)];
        Assert.That(WheelCut.Find(box, [0, 1, 2, 0, 2, 3]), Is.Empty);
    }

    /// <summary>The biggest thing in a model file, which is the body.</summary>
    internal static (Vector3[] points, List<int> triangles) Biggest(string model)
    {
        var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "Game", "Assets", "Models"))) folder = folder.Parent;
        Assert.That(folder, Is.Not.Null);
        string file = Directory.GetFiles(Path.Combine(folder!.FullName, "Game", "Assets", "Models"), model + ".fbx", SearchOption.AllDirectories).Single();
        byte[] all = File.ReadAllBytes(file);
        bool wide = BitConverter.ToInt32(all, 23) >= 7500;
        var shapes = new List<(double[] points, int[] corners)>();
        double[] last = [];
        Walk(27);
        var (flat, corners) = shapes.MaxBy(s => s.points.Length);
        var points = flat.Chunk(3).Select(p => new Vector3((float)p[0], (float)p[1], (float)p[2])).ToArray();
        var triangles = new List<int>();
        var side = new List<int>();
        foreach (int corner in corners)
        {
            side.Add(corner < 0 ? ~corner : corner); // the last one on each side is flipped
            if (corner >= 0) continue;
            for (int i = 1; i + 1 < side.Count; i++) triangles.AddRange([side[0], side[i], side[i + 1]]);
            side.Clear();
        }
        return (points, triangles);

        void Walk(long at)
        {
            while (at < all.Length)
            {
                int size = wide ? 8 : 4;
                long Number(int i) => wide ? BitConverter.ToInt64(all, (int)at + i * size) : BitConverter.ToUInt32(all, (int)at + i * size);
                long end = Number(0), length = Number(2);
                if (end == 0) return;
                int name = (int)at + size * 3, inside = name + 1 + all[name];
                string called = Encoding.ASCII.GetString(all, name + 1, all[name]);
                if (called == "Vertices") last = Read(inside, 8, BitConverter.ToDouble);
                else if (called == "PolygonVertexIndex") shapes.Add((last, Read(inside, 4, BitConverter.ToInt32)));
                else if (called is "Objects" or "Geometry") Walk(inside + length);
                at = end;
            }
        }

        T[] Read<T>(int at, int size, Func<byte[], int, T> one)
        {
            int count = BitConverter.ToInt32(all, at + 1), packed = BitConverter.ToInt32(all, at + 5), length = BitConverter.ToInt32(all, at + 9);
            byte[] bytes = all[(at + 13)..(at + 13 + length)];
            if (packed == 1)
            {
                using var unpacked = new MemoryStream();
                using (var zip = new ZLibStream(new MemoryStream(bytes), CompressionMode.Decompress)) zip.CopyTo(unpacked);
                bytes = unpacked.ToArray();
            }
            return [.. Enumerable.Range(0, count).Select(i => one(bytes, i * size))];
        }
    }
}
