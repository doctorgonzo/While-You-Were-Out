using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>What the street itself is made of, and everything on it that isn't anybody's.</summary>
    public sealed partial class Neighborhood
    {
        const float Top = -0.03f, Past = 45; // how much there is to see beyond where you can go
        static readonly Color Grass = new Color(0.16f, 0.24f, 0.13f);

        /// <summary>A spot that's so far along the street, and so far to the left of the middle.</summary>
        public static Vector3 OnStreet(float along, float y, float left)
        {
            var at = Road.At(along, left);
            return new Vector3(at.X, y, at.Y);
        }

        /// <summary>Something that faces this way where the street runs east, turned to go with the street.</summary>
        static Quaternion Facing(float along, float yaw) => Quaternion.Euler(0, Road.Turned(along, yaw), 0);

        GameObject Put(string name, Vector3 at, float yaw, Vector3 size = default, float stretch = 1)
        {
            var model = HouseView.Model(name);
            if (!model) return null;
            var root = new GameObject(name).transform;
            root.SetParent(transform, false);
            root.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            root.localScale = new Vector3(stretch, 1, 1);
            HouseView.AddModel(model, root, Vector3.zero, Color.gray);
            if (size != default) Play.Look.Box("Solid", root, Vector3.up * size.y / 2, size, Color.gray).GetComponent<Renderer>().enabled = false;
            return root.gameObject;
        }

        GameObject PutBy(string name, float along, float left, float yaw, Vector3 size = default, float stretch = 1) =>
            Put(name, OnStreet(along, Top, left), Road.Turned(along, yaw), size, stretch);

        /// <summary>A flat piece of a straight part of the street.</summary>
        void Pave(string name, float from, float to, float right, float left, Color color, float above = 0, bool collides = true)
        {
            float middle = (from + to) / 2;
            var box = Play.Look.Box(name, transform, OnStreet(middle, Top + above - 0.2f, (right + left) / 2), new Vector3(to - from, 0.4f, left - right), color, collides: collides);
            box.transform.localRotation = Facing(middle, 90) * Quaternion.Euler(0, -90, 0);
        }

        void Slab(string name, Rect at, Color color, float above = 0) =>
            Play.Look.Box(name, transform, new Vector3(at.center.x, Top + above - 0.2f, at.center.y), new Vector3(at.width, 0.4f, at.height), color);

        /// <summary>The ground between two lines, with a point on one for each on the other.</summary>
        void Sheet(string name, Vector2[] a, Vector2[] b, Color color)
        {
            var points = a.Concat(b).Select(p => new Vector3(p.x, 0, p.y)).ToArray();
            var triangles = new List<int>();
            void Add(int i, int j, int k)
            {
                float up = Vector3.Cross(points[j] - points[i], points[k] - points[i]).y;
                if (Mathf.Abs(up) < 1e-6f) return;
                triangles.AddRange(up > 0 ? new[] { i, j, k } : new[] { i, k, j });
            }
            for (int i = 0; i + 1 < a.Length; i++)
            {
                Add(i, i + 1, a.Length + i);
                Add(i + 1, a.Length + i + 1, a.Length + i);
            }
            var mesh = new Mesh { name = name, vertices = points, normals = points.Select(_ => Vector3.up).ToArray(), uv = points.Select(p => new Vector2(p.x, p.z)).ToArray(), triangles = triangles.ToArray() };
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            _meshes.Add(mesh);
            var sheet = new GameObject(name) { layer = Layers.Solid };
            sheet.transform.SetParent(transform, false);
            sheet.transform.localPosition = Vector3.up * Top;
            sheet.AddComponent<MeshFilter>().sharedMesh = mesh;
            sheet.AddComponent<MeshRenderer>().sharedMaterial = Play.Look.Material(color);
            sheet.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        readonly List<Mesh> _meshes = new List<Mesh>();

        void OnDestroy()
        {
            foreach (var mesh in _meshes) Destroy(mesh);
        }

        const int Steps = 16; // to a corner. Even, so that one of them's right in it

        /// <summary>A quarter of a circle, or of a square the same size.</summary>
        static Vector2[] Quarter(Vector2 center, int x, int z, float radius, bool square = false) => Enumerable.Range(0, Steps + 1).Select(i =>
        {
            float turn = i * Mathf.PI / 2 / Steps, cos = Mathf.Cos(turn), sin = Mathf.Sin(turn), far = square ? radius / Mathf.Max(cos, sin) : radius;
            return center + new Vector2(cos * x, sin * z) * far;
        }).ToArray();

        /// <summary>Curbs come in quarter circles as well. They're a little off where the straight ones go, so they're made to fit.</summary>
        void PutCorner(string name, Vector2 center, int x, int z, float scale)
        {
            var curb = Put(name, new Vector3(center.x, Top, center.y), x < 0 ? z < 0 ? 0 : 90 : z > 0 ? 180 : 270);
            if (curb) curb.transform.localScale = new Vector3(scale, 1, scale);
        }

        /// <summary>The sidewalk going around a corner that's on the inside.</summary>
        void InsideCorner(Vector2 center, int x, int z)
        {
            Sheet("Lawn", Quarter(center, x, z, 0), Quarter(center, x, z, 0.5f), Grass);
            Sheet("Sidewalk", Quarter(center, x, z, 0.5f), Quarter(center, x, z, 2), HouseView.SidewalkColor);
            PutCorner("curb_corner_tight", center, x, z, 0.95f);
        }

        /// <summary>What's left of these when this is taken out of them.</summary>
        static List<Rect> Without(List<Rect> all, Rect hole)
        {
            var left = new List<Rect>();
            void Keep(float x0, float z0, float x1, float z1)
            {
                if (x1 - x0 > 0.001f && z1 - z0 > 0.001f) left.Add(Rect.MinMaxRect(x0, z0, x1, z1));
            }
            foreach (var r in all)
            {
                if (!r.Overlaps(hole))
                {
                    left.Add(r);
                    continue;
                }
                float z0 = Mathf.Max(r.yMin, hole.yMin), z1 = Mathf.Min(r.yMax, hole.yMax);
                Keep(r.xMin, r.yMin, r.xMax, z0);
                Keep(r.xMin, z1, r.xMax, r.yMax);
                Keep(r.xMin, z0, hole.xMin, z1);
                Keep(hole.xMax, z0, r.xMax, z1);
            }
            return left;
        }

        static Rect Between(Vector3 a, Vector3 b) => Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.z, b.z), Mathf.Max(a.x, b.x), Mathf.Max(a.z, b.z));

        void BuildGround()
        {
            const float edge = Road.Edge, crossing = Road.Bend;
            float north = OnStreet(End, 0, 0).z, court = StorageAt.x;
            var taken = new List<Rect>(); // by something that isn't grass

            // In lengths, because only so many lamps can light one piece.
            foreach (var (from, to) in Road.Straights(_perSide, Past))
            {
                taken.Add(Between(OnStreet(from, 0, -edge), OnStreet(to, 0, edge)));
                int pieces = Mathf.CeilToInt((to - from) / (Plot / 2));
                float each = (to - from) / pieces;
                for (float x = from; x < to - 0.1f; x += each)
                {
                    Pave("Street", x, x + each, -RoadHalf, RoadHalf, HouseView.StreetColor);
                    Pave("Sidewalk", x, x + each, RoadHalf, edge, HouseView.SidewalkColor);
                    Pave("Sidewalk", x, x + each, -edge, -RoadHalf, HouseView.SidewalkColor);
                    Pave("Line", x + each / 2 - 1.2f, x + each / 2 + 1.2f, -0.07f, 0.07f, LineColor, 0.01f, collides: false);
                }
            }

            foreach (var (at, x, z) in Road.Bends)
            {
                var center = new Vector2(at.X, at.Y);
                const float outside = crossing + edge;
                InsideCorner(center, x, z);
                Sheet("Street", Quarter(center, x, z, 2), Quarter(center, x, z, 10), HouseView.StreetColor);
                Sheet("Sidewalk", Quarter(center, x, z, 10), Quarter(center, x, z, outside), HouseView.SidewalkColor);
                Sheet("Lawn", Quarter(center, x, z, outside), Quarter(center, x, z, outside, square: true), Grass);
                PutCorner("curb_corner_wide", center, x, z, 1.01f);
                taken.Add(Between(new Vector3(center.x, 0, center.y), new Vector3(center.x + x * outside, 0, center.y + z * outside)));
            }

            // Where it crosses itself.
            var middle = new Vector2(Road.CrossingX, 0);
            taken.Add(new Rect(middle.x - crossing, -crossing, 2 * crossing, 2 * crossing));
            Slab("Street", new Rect(middle.x - RoadHalf, -crossing, 2 * RoadHalf, 2 * crossing), HouseView.StreetColor);
            foreach (int side in new[] { -1, 1 })
            {
                Slab("Street", Rect.MinMaxRect(middle.x + (side < 0 ? -crossing : RoadHalf), -RoadHalf, middle.x + (side < 0 ? -RoadHalf : crossing), RoadHalf), HouseView.StreetColor);
                foreach (int up in new[] { -1, 1 })
                {
                    var center = middle + new Vector2(side, up) * crossing;
                    InsideCorner(center, -side, -up);
                    Sheet("Street", Quarter(center, -side, -up, 2), Quarter(center, -side, -up, 2, square: true), HouseView.StreetColor);
                }
            }
            for (float across = -3.2f; across < 3.5f; across += 0.8f)
                foreach (var along in new[] { Road.CrossingIn, Road.CrossingOut })
                    foreach (int side in new[] { -1, 1 }) PutBy("crosswalk_stripe", along + side * 7.6f, across, 90);

            var paved = new Rect(court - StorageYard.HalfWidth, edge, 2 * StorageYard.HalfWidth, StorageYard.FrontAt - edge);
            Slab("Street", paved, HouseView.StreetColor);
            taken.Add(paved);
            for (int lot = 0; lot < _perSide * 2; lot++)
            {
                float along = Road.PlotStart(lot / 2), side = lot % 2 == 0 ? 1 : -1;
                taken.Add(Between(OnStreet(along, 0, side * edge), OnStreet(along + Plot, 0, side * Road.Back)));
            }

            var grass = new List<Rect> { Rect.MinMaxRect(Road.WestEnd - Past, Road.SouthEnd - Past, Road.EastEnd + Past, north + Past) };
            foreach (var hole in taken) grass = Without(grass, hole);
            foreach (var piece in grass)
            {
                int wide = Mathf.CeilToInt(piece.width / 24), deep = Mathf.CeilToInt(piece.height / 24);
                var size = new Vector2(piece.width / wide, piece.height / deep);
                for (int i = 0; i < wide; i++)
                    for (int j = 0; j < deep; j++) Slab("Lawn", new Rect(piece.min + Vector2.Scale(size, new Vector2(i, j)), size), Grass);
            }

            Furnish();
            BuildSquare();

            // You can't go past these.
            float midX = (Road.WestEnd + Road.EastEnd) / 2, midZ = (Road.SouthEnd + north) / 2, acrossX = Road.EastEnd - Road.WestEnd, acrossZ = north - Road.SouthEnd;
            foreach (var (center, size) in new[]
            {
                (new Vector3(Road.EastEnd, 18, midZ), new Vector3(0.2f, 40, acrossZ)), (new Vector3(Road.WestEnd, 18, midZ), new Vector3(0.2f, 40, acrossZ)),
                (new Vector3(midX, 18, north), new Vector3(acrossX, 40, 0.2f)), (new Vector3(midX, 18, Road.SouthEnd), new Vector3(acrossX, 40, 0.2f)),
            })
                Play.Look.Box("Edge of the block", transform, center, size, Color.black, Layers.Glass).GetComponent<Renderer>().enabled = false;

            PlantTrees(north);
        }

        static readonly Color LineColor = new Color(0.75f, 0.62f, 0.2f);

        /// <summary>Woods all the way around and in the corners, the same ones every time.</summary>
        void PlantTrees(float north)
        {
            var trees = new[] { "tree", "tree_02", "tree_03" }.Select(HouseView.Model).Where(t => t).ToList();
            if (trees.Count == 0) return;
            var random = new System.Random(1992);
            float Any(float from, float to) => Mathf.Lerp(from, to, (float)random.NextDouble());
            void Tree(float x, float z, bool solid = false)
            {
                var root = new GameObject("Tree").transform;
                root.SetParent(transform, false);
                root.SetLocalPositionAndRotation(new Vector3(x, Top, z), Quaternion.Euler(0, Any(0, 360), 0));
                root.localScale = Vector3.one * Any(1.1f, 1.9f);
                HouseView.AddModel(trees[random.Next(trees.Count)], root, Vector3.zero, Grass);
                if (solid) Play.Look.Box("Trunk", root, Vector3.up, new Vector3(0.3f, 2, 0.3f), Color.gray).GetComponent<Renderer>().enabled = false;
            }
            void Some(int many, float x0, float z0, float x1, float z1)
            {
                for (int i = 0; i < many; i++) Tree(Any(x0, x1), Any(z0, z1), solid: true);
            }
            // Further back where the road goes through.
            float Gap(float off) => Mathf.Abs(off) < Road.Edge + 2 ? 18 : 0;
            for (float x = Road.WestEnd - 8; x <= Road.EastEnd + 8; x += 4.5f)
            {
                Tree(x + Any(-1.5f, 1.5f), Road.SouthEnd - Any(2.5f, 9));
                Tree(x + Any(-1, 1), north + Gap(x - Road.CrossingX) + Any(2.5f, 9));
            }
            for (float z = Road.SouthEnd; z <= north; z += 4.5f)
            {
                Tree(Road.EastEnd + Any(2.5f, 9), z + Any(-1.5f, 1.5f));
                Tree(Road.WestEnd - Gap(z) - Any(2.5f, 9), z + Any(-1, 1));
            }
            // The corners outside the bends, and across the road from the storage lot.
            const float in_ = 14, out_ = Road.Back;
            foreach (var (at, x, z) in Road.Bends)
            {
                float a = at.X + x * (in_ - 2), b = at.X + x * (out_ + 3), c = at.Y + z * (in_ - 2), d = at.Y + z * (out_ + 3);
                Some(7, Mathf.Min(a, b), Mathf.Min(c, d), Mathf.Max(a, b), Mathf.Max(c, d));
            }
            Some(9, Road.WestEnd + 2, 9, Road.CrossingX - 8, Road.Back);
            // The square.
            foreach (var (x0, z0, x1, z1, many) in new[]
            {
                (Road.SquareWest + 2, Road.SquareNorth - 14, Road.SquareEast - 2, Road.SquareNorth - 3, 8), (Road.SquareWest + 2, Road.SquareSouth + 3, Road.SquareEast - 10, Road.SquareSouth + 17, 12),
                (Road.SquareEast - 22, Road.SquareNorth - 30, Road.SquareEast - 2, Road.SquareNorth - 12, 4),
            }) Some(many, x0, z0, x1, z1);
        }

        /// <summary>What the houses go around: some grass, a path across it, and a hoop at either end of the court.</summary>
        void BuildSquare()
        {
            const float wide = 1.8f, middle = (Road.SquareNorth + Road.SquareSouth) / 2, west = Road.NorthWayIn - 2, east = Road.SouthWayIn;
            const float above = 0.01f;
            void Path(float x0, float z0, float x1, float z1) => Slab("Path", Rect.MinMaxRect(x0, z0, x1, z1), HouseView.PathColor, above);
            Path(west - wide / 2, middle - wide / 2, west + wide / 2, -Road.Edge);
            Path(east - wide / 2, Road.SquareSouth - Plot, east + wide / 2, middle + wide / 2);
            Path(west + wide / 2, middle - wide / 2, east - wide / 2, middle + wide / 2);

            const float courtLong = 20, courtDeep = 11, courtX = (Road.SquareWest + Road.SquareEast) / 2, courtZ = middle + 9;
            Path(courtX - wide / 2, middle + wide / 2, courtX + wide / 2, courtZ - courtDeep / 2);
            Slab("Street", new Rect(courtX - courtLong / 2, courtZ - courtDeep / 2, courtLong, courtDeep), HouseView.StreetColor, above);
            foreach (int side in new[] { -1, 1 })
                Put("basketball_hoop", new Vector3(courtX + side * (courtLong / 2 - 0.4f), Top, courtZ), side < 0 ? 90 : 270, new Vector3(0.25f, 3, 0.25f));
            foreach (var (model, x, z, yaw, size) in new[]
            {
                ("grill", courtX - 7, middle - 3.2f, 160f, new Vector3(0.6f, 1, 0.6f)), ("lawn_chair", courtX - 5.2f, middle - 3.8f, 230, new Vector3(0.6f, 0.45f, 0.55f)),
                ("lawn_chair", courtX - 8.6f, middle - 4.3f, 110, new Vector3(0.6f, 0.45f, 0.55f)), ("lawn_chair", courtX - 6.9f, middle - 5.4f, 10, new Vector3(0.6f, 0.45f, 0.55f)),
                ("trash_can", courtX + 3, middle - 1.6f, 0, new Vector3(0.55f, 0.9f, 0.55f)), ("kids_bike", courtX + 5, courtZ - courtDeep / 2 - 1.2f, 70, default),
            }) Put(model, new Vector3(x, Top, z), yaw, size);
        }

        /// <summary>What's on the street that isn't anybody's: curbs, power lines, hydrants and a couple of parked cars.</summary>
        void Furnish()
        {
            // One piece stretched to about this, or there'd be hundreds. None where vans drive in to the storage lot.
            foreach (var (start, end) in Road.Straights(_perSide, 0))
                foreach (int side in new[] { -1, 1 })
                {
                    void Curbs(float from, float to)
                    {
                        int pieces = Mathf.CeilToInt((to - from) / 4);
                        float each = (to - from) / pieces;
                        for (int i = 0; i < pieces; i++) PutBy("curb", from + (i + 0.5f) * each, side * (RoadHalf + 0.1f), side > 0 ? 180 : 0, stretch: each);
                    }
                    if (side > 0 && start < StorageAt.x && end > StorageAt.x)
                    {
                        Curbs(start, StorageAt.x - StorageYard.HalfWidth);
                        Curbs(StorageAt.x + StorageYard.HalfWidth, end);
                    }
                    else Curbs(start, end);
                }

            // On the outside of the square, one at every gap between houses.
            const float edge = RoadHalf + HouseView.SidewalkWidth - 0.25f, sag = 0.7f;
            var poles = Enumerable.Range(0, _perSide).SelectMany(h => h + 1 == _perSide || (h + 1) % Road.PerBlock == 0 ? new[] { Road.PlotStart(h), Road.PlotStart(h) + Plot } : new[] { Road.PlotStart(h) }).ToList();
            if (_perSide > 4 * Road.PerBlock) poles.Remove(Road.PlotStart(4 * Road.PerBlock - 1) + Plot);
            var ends = new[] { -0.95f, -0.45f, 0.45f, 0.95f };
            for (int p = 0; p < poles.Count; p++)
            {
                if (!PutBy("power_pole", poles[p], edge, 90, new Vector3(0.3f, 8, 0.3f)) || p + 1 == poles.Count) continue;
                foreach (float across in ends)
                {
                    var cable = new GameObject("Cable").AddComponent<LineRenderer>();
                    cable.transform.SetParent(transform, false);
                    cable.useWorldSpace = false;
                    cable.sharedMaterial = Play.Look.Material(new Color(0.03f, 0.03f, 0.03f));
                    cable.widthMultiplier = 0.03f;
                    cable.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    cable.positionCount = 11;
                    Vector3 from = OnStreet(poles[p], Top + 7.6f, edge + across), to = OnStreet(poles[p + 1], Top + 7.6f, edge + across);
                    for (int i = 0; i <= 10; i++)
                    {
                        float t = i / 10f;
                        cable.SetPosition(i, Vector3.Lerp(from, to, t) + Vector3.down * (sag * 4 * t * (1 - t)));
                    }
                }
            }

            for (int house = 0; house < _perSide; house += 2) PutBy("manhole", Road.PlotStart(house) + Plot * 0.75f, 1.9f, 0);
            PutBy("neighborhood_watch_sign", 1, -RoadHalf - 0.6f, 90, new Vector3(0.1f, 2.3f, 0.1f)); // watching the storage lot

            // By the storage lot, for anyone whose own phone's been stolen.
            Payphone = new GameObject("Phone booth").transform;
            Payphone.SetParent(transform, false);
            Payphone.SetLocalPositionAndRotation(OnStreet(PayphoneAt, Top, -Road.Edge - 0.7f), Quaternion.identity);
            bool booth = HouseView.Model("phone_booth");
            void Side(string name, Vector3 at, Vector3 size) =>
                Play.Look.Box(name, Payphone, at, size, new Color(0.1f, 0.2f, 0.45f), Layers.Glass).GetComponent<Renderer>().enabled = !booth;
            Side("Back", new Vector3(0, 1.25f, -0.55f), new Vector3(1.16f, 2.5f, 0.06f));
            foreach (int side in new[] { -1, 1 }) Side("Side", new Vector3(side * 0.55f, 1.25f, 0), new Vector3(0.06f, 2.5f, 1.16f));
            Side("Roof", new Vector3(0, 2.4f, 0), new Vector3(1.16f, 0.2f, 1.16f));
            if (booth)
            {
                var built = HouseView.AddModel(HouseView.Model("phone_booth"), Payphone, Vector3.zero, Color.gray);
                // The door's propped open, for good.
                if (built.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "phone_booth_door") is { } door)
                    door.RotateAround(door.position, Vector3.up, 100);
            }
            else HouseView.AddModel(HouseView.Model("payphone"), Payphone, new Vector3(0, 1.45f, -0.5f), Color.gray);
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.SetParent(Payphone, false);
            lamp.transform.localPosition = new Vector3(0, 2.1f, 0);
            (lamp.type, lamp.range, lamp.intensity, lamp.color, lamp.shadows) = (LightType.Point, 4, 0.5f, new Color(1, 0.95f, 0.8f), LightShadows.None);

            // In the gap between two yards, away from the cars.
            for (int house = 1; house < _perSide; house += Road.PerBlock)
            {
                int side = house / Road.PerBlock % 2 == 0 ? -1 : 1;
                PutBy("fire_hydrant", Road.PlotStart(house + 1) - 2, side * (RoadHalf + 0.5f), side > 0 ? 180 : 0, new Vector3(0.35f, 0.75f, 0.35f));
            }

            // One at each end, on the right, facing whoever's about to drive off the edge of the world, and two where it crosses itself.
            var post = new Vector3(0.1f, 2.4f, 0.1f);
            PutBy("stop_sign", End - 2.5f, -RoadHalf - 0.6f, 270, post);
            PutBy("stop_sign", Road.WestEnd + 2.5f, RoadHalf + 0.6f, 90, post);
            PutBy("stop_sign", Road.CrossingOut - 9.4f, -RoadHalf - 0.6f, 270, post);
            PutBy("stop_sign", Road.CrossingOut + 9.4f, RoadHalf + 0.6f, 90, post);

            foreach (var at in new[] { OnStreet(Road.CrossingIn - 6, Top, RoadHalf + 1), OnStreet(Road.CrossingIn + 6, Top, -RoadHalf - 1) })
            {
                var sign = Put("street_sign", at, 0, new Vector3(0.1f, 2.6f, 0.1f));
                if (sign) StreetSign.Write(sign.transform, StreetName);
            }

            // Between two lots, so they're never where the van has to stop.
            foreach (var (house, side) in new[] { (1, 1), (_perSide - 1, -1) })
                if (PutBy("car_parked", Road.PlotStart(house), side * (RoadHalf - 1.05f), side > 0 ? 270 : 90, new Vector3(1.8f, 1.35f, 4.4f))) _cars.Add((Road.PlotStart(house), side * (RoadHalf - 1.05f)));
        }
    }
}
