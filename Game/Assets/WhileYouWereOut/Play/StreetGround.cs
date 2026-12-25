using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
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

        void Slab(string name, Rect at, Color color, float above = 0)
        {
            if (color != Grass) _bare.Add(at); // nothing grows there
            Play.Look.Box(name, transform, new Vector3(at.center.x, Top + above - 0.2f, at.center.y), new Vector3(at.width, 0.4f, at.height), color);
        }

        /// <summary>The ground between two lines, with a point on one for each on the other.</summary>
        void Sheet(string name, Vector2[] a, Vector2[] b, Color color, float above = 0)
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
            sheet.transform.localPosition = Vector3.up * (Top + above);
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

            foreach (var (at, x, z, _) in Road.Bends(_perSide))
            {
                var center = new Vector2(at.X, at.Y);
                const float outside = crossing + edge;
                InsideCorner(center, x, z);
                Sheet("Street", Quarter(center, x, z, 2), Quarter(center, x, z, 10), HouseView.StreetColor);
                Sheet("Sidewalk", Quarter(center, x, z, 10), Quarter(center, x, z, outside), HouseView.SidewalkColor);
                Sheet("Lawn", Quarter(center, x, z, outside), Quarter(center, x, z, outside, square: true), Grass);
                if (!IsOpenBend(at)) PutCorner("curb_corner_wide", center, x, z, 1.01f);
                taken.Add(Between(new Vector3(center.x, 0, center.y), new Vector3(center.x + x * outside, 0, center.y + z * outside)));
            }

            // Where it crosses itself, once in every square.
            for (int square = 0; square < Road.SquaresFor(_perSide); square++)
            {
                var c = Road.Crossing(square);
                var middle = new Vector2(c.X, c.Y);
                taken.Add(new Rect(middle.x - crossing, middle.y - crossing, 2 * crossing, 2 * crossing));
                Slab("Street", new Rect(middle.x - RoadHalf, middle.y - crossing, 2 * RoadHalf, 2 * crossing), HouseView.StreetColor);
                foreach (int side in new[] { -1, 1 })
                {
                    Slab("Street", Rect.MinMaxRect(middle.x + (side < 0 ? -crossing : RoadHalf), middle.y - RoadHalf, middle.x + (side < 0 ? -RoadHalf : crossing), middle.y + RoadHalf), HouseView.StreetColor);
                    foreach (int up in new[] { -1, 1 })
                    {
                        var center = middle + new Vector2(side, up) * crossing;
                        InsideCorner(center, -side, -up);
                        Sheet("Street", Quarter(center, -side, -up, 2), Quarter(center, -side, -up, 2, square: true), HouseView.StreetColor);
                    }
                }
                for (float across = -3.2f; across < 3.5f; across += 0.8f)
                    foreach (var along in new[] { Road.CrossingIn(square), Road.CrossingOut(square) })
                        foreach (int side in new[] { -1, 1 }) PutBy("crosswalk_stripe", along + side * 7.6f, across, 90);
            }

            var paved = new Rect(court - StorageYard.HalfWidth, edge, 2 * StorageYard.HalfWidth, StorageYard.FrontAt - edge);
            Slab("Street", paved, HouseView.StreetColor);
            taken.Add(paved);
            // In front of the police station, and under it. The floor's its own.
            var station = Rect.MinMaxRect(PoliceStation.Middle - PoliceStation.HalfWidth - 0.4f, edge, PoliceStation.Middle + PoliceStation.HalfWidth + 0.4f, PoliceStation.Front);
            Slab("Street", station, HouseView.SidewalkColor);
            taken.Add(station);
            for (int lot = 0; lot < _perSide * 2; lot++)
            {
                float along = Road.PlotStart(lot / 2), side = lot % 2 == 0 ? 1 : -1;
                taken.Add(Between(OnStreet(along, 0, side * edge), OnStreet(along + Plot, 0, side * Road.Back)));
            }

            var grass = new List<Rect> { Rect.MinMaxRect(Road.TownWest - Past, Road.SouthEnd - Past, Road.EastEnd(_perSide) + Past, north + Past) };
            foreach (var hole in taken) grass = Without(grass, hole);
            foreach (var piece in grass)
            {
                int wide = Mathf.CeilToInt(piece.width / 24), deep = Mathf.CeilToInt(piece.height / 24);
                var size = new Vector2(piece.width / wide, piece.height / deep);
                for (int i = 0; i < wide; i++)
                    for (int j = 0; j < deep; j++) Slab("Lawn", new Rect(piece.min + Vector2.Scale(size, new Vector2(i, j)), size), Grass);
            }

            BuildSideRoads();
            Furnish();
            for (int square = 0; square < Road.SquaresFor(_perSide); square++) BuildSquare(square);

            // You can't go past these.
            foreach (var (from, to, _) in Outline(Road.Areas(_perSide)))
            {
                var center = new Vector3((from.x + to.x) / 2, 18, (from.y + to.y) / 2);
                var size = new Vector3(Mathf.Max(0.2f, Mathf.Abs(to.x - from.x)), 40, Mathf.Max(0.2f, Mathf.Abs(to.y - from.y)));
                Play.Look.Box("Edge of the block", transform, center, size, Color.black, Layers.Glass).GetComponent<Renderer>().enabled = false;
            }

            PlantTrees();
            Join();
        }

        // What there's a lot of, and never changes. The flat ones have no shadow to speak of.
        static readonly HashSet<string> Flat = new HashSet<string> { "Street", "Sidewalk", "Line", "Lawn", "Path", "crosswalk_stripe", "manhole" },
            Standing = new HashSet<string> { "curb", "curb_corner_tight", "curb_corner_wide", "curb_driveway", "curb_dropped", "curb_dropped_left", "curb_dropped_right", "Tree", "power_pole", "guard_rail" };

        /// <summary>Makes one piece of everything in each square of the map that's the same material. Drawn one at a time, the curbs and trees alone are hundreds.</summary>
        void Join()
        {
            const float square = 24;
            var kinds = new Dictionary<(int, int, Material, ShadowCastingMode), List<CombineInstance>>();
            foreach (Transform child in transform)
            {
                bool flat = Flat.Contains(child.name);
                if (!flat && !Standing.Contains(child.name)) continue;
                foreach (var part in child.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!part.enabled || !part.TryGetComponent(out MeshFilter filter) || filter.sharedMesh is not { isReadable: true } mesh) continue;
                    var place = transform.worldToLocalMatrix * part.transform.localToWorldMatrix;
                    var at = transform.InverseTransformPoint(part.bounds.center);
                    var materials = part.sharedMaterials;
                    for (int i = 0; i < mesh.subMeshCount && i < materials.Length; i++)
                    {
                        var kind = (Mathf.FloorToInt(at.x / square), Mathf.FloorToInt(at.z / square), materials[i], flat ? ShadowCastingMode.Off : part.shadowCastingMode);
                        if (!kinds.TryGetValue(kind, out var pieces)) kinds[kind] = pieces = new List<CombineInstance>();
                        pieces.Add(new CombineInstance { mesh = mesh, subMeshIndex = i, transform = place });
                    }
                    part.enabled = false; // still there to be walked on
                }
            }
            foreach (var ((_, _, material, casting), pieces) in kinds)
            {
                var whole = new GameObject("Joined");
                whole.transform.SetParent(transform, false);
                var mesh = new Mesh { name = "Joined", indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(pieces.ToArray(), true, true);
                mesh.UploadMeshData(true);
                _meshes.Add(mesh);
                whole.AddComponent<MeshFilter>().sharedMesh = mesh;
                var shown = whole.AddComponent<MeshRenderer>();
                (shown.sharedMaterial, shown.shadowCastingMode) = (material, casting);
            }
        }

        /// <summary>The edges of where anybody can go, and which way is out from each.</summary>
        static List<(Vector2 from, Vector2 to, Vector2 outward)> Outline(List<(float x0, float z0, float x1, float z1)> areas)
        {
            var lines = new List<(Vector2, Vector2, Vector2)>();
            var (first, top) = (areas[0], areas[^1]);
            lines.Add((new Vector2(first.x0, first.z0), new Vector2(first.x1, first.z0), Vector2.down));
            lines.Add((new Vector2(top.x0, top.z1), new Vector2(top.x1, top.z1), Vector2.up));
            for (int i = 0; i < areas.Count; i++)
            {
                var a = areas[i];
                lines.Add((new Vector2(a.x0, a.z0), new Vector2(a.x0, a.z1), Vector2.left));
                lines.Add((new Vector2(a.x1, a.z0), new Vector2(a.x1, a.z1), Vector2.right));
                if (i + 1 == areas.Count) continue;
                // Where the next one starts further east, there's a step.
                var b = areas[i + 1];
                if (b.x0 > a.x0) lines.Add((new Vector2(a.x0, a.z1), new Vector2(b.x0, a.z1), Vector2.up));
                if (b.x1 > a.x1) lines.Add((new Vector2(a.x1, a.z1), new Vector2(b.x1, a.z1), Vector2.down));
            }
            return lines;
        }

        static readonly Color LineColor = new Color(0.75f, 0.62f, 0.2f);

        /// <summary>Woods all the way around and in the corners, the same ones every time.</summary>
        void PlantTrees()
        {
            var trees = (Winter.IsHere ? new[] { "tree", "tree_02", "tree_03", "pine_snow", "pine_snow" } : new[] { "tree", "tree_02", "tree_03" }).Select(HouseView.Model).Where(t => t).ToList();
            if (trees.Count == 0) return;
            var random = new System.Random(1992);
            float Any(float from, float to) => Mathf.Lerp(from, to, (float)random.NextDouble());
            void Tree(float x, float z, bool solid = false)
            {
                if (IsBySideRoad(x, z, 1.2f) || PoliceStation.Contains(x, z) || x > PoliceStation.Middle && x < PoliceStation.SideDoor.X + 3 && z > Road.Edge && z < PoliceStation.Back) // and the way round to the side door
                {
                    // There used to be some here. The rest still stand where they always have.
                    Any(0, 360);
                    Any(1.1f, 1.9f);
                    random.Next(trees.Count);
                    return;
                }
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
            // All the way around the outside, further back where the road goes through.
            foreach (var (from, to, outward) in Outline(Road.Areas(_perSide)))
            {
                var way = (to - from).normalized;
                float length = (to - from).magnitude;
                for (float at = -8; at <= length + 8; at += 4.5f)
                {
                    var spot = from + way * (at + Any(-1.5f, 1.5f));
                    bool road = Mathf.Abs(Road.From(spot.x, spot.y).left) < Road.Edge + 2 && Road.IsInside(spot.x - outward.x, spot.y - outward.y, _perSide);
                    var tree = spot + outward * ((road ? 18 : 0) + Any(2.5f, 9));
                    Tree(tree.x, tree.y);
                }
            }
            // The corners outside the bends, and across the road from the storage lot.
            const float in_ = 14, out_ = Road.Back;
            foreach (var (at, x, z, _) in Road.Bends(_perSide))
            {
                float a = at.X + x * (in_ - 2), b = at.X + x * (out_ + 3), c = at.Y + z * (in_ - 2), d = at.Y + z * (out_ + 3);
                Some(7, Mathf.Min(a, b), Mathf.Min(c, d), Mathf.Max(a, b), Mathf.Max(c, d));
            }
            Some(9, Road.WestEnd + 2, 9, Road.CrossingX - 8, Road.Back);
            for (int square = 0; square < Road.SquaresFor(_perSide); square++)
            {
                var (west, south, east, northSide) = Road.Middle(square);
                var cross = Road.Crossing(square);
                // In every square but the first, where the storage lot would be: a stand of trees.
                if (square > 0) Some(6, cross.X + 9, cross.Y + 9, cross.X - Road.CrossingX - 3, cross.Y + Road.Back);
                // Along the road in from the last square, between it and the new one's yards.
                if (square > 0) Some(10, cross.X - Road.SquareEast + Road.Edge + 3, south, cross.X - Road.Back - 2, cross.Y - Road.Bend - 4);
                // The middle.
                foreach (var (x0, z0, x1, z1, many) in square % 2 == 0 ? new[]
                {
                    (west + 2, northSide - 14, east - 2, northSide - 3, 8), (west + 2, south + 3, east - 10, south + 17, 12),
                    (east - 22, northSide - 30, east - 2, northSide - 12, 4),
                } : new[]
                {
                    (west + 2, northSide - 14, east - 2, northSide - 3, 6), (west + 2, south + 3, east - 2, south + 14, 8),
                    (west + 3, south + 16, west + 20, northSide - 16, 14), (east - 20, south + 16, east - 3, northSide - 16, 14),
                }) Some(many, x0, z0, x1, z1);
            }
        }

        /// <summary>
        /// What the houses go around: some grass and a path across it. Every other square has a hoop at either end of a court, and the
        /// rest have a picnic spot in a clearing.
        /// </summary>
        void BuildSquare(int square)
        {
            var (squareWest, squareSouth, squareEast, squareNorth) = Road.Middle(square);
            var (northWay, southWay) = Road.WaysIn(square);
            const float wide = 1.8f, above = 0.01f;
            float middle = (squareNorth + squareSouth) / 2, west = northWay - 2, east = southWay;
            void Path(float x0, float z0, float x1, float z1) => Slab("Path", Rect.MinMaxRect(x0, z0, x1, z1), HouseView.PathColor, above);
            if (square > 0)
            {
                Path(west - wide / 2, middle - wide / 2, west + wide / 2, squareNorth + Road.Back - Road.Edge);
                Path(east - wide / 2, squareSouth - Plot, east + wide / 2, middle + wide / 2);
                Path(west + wide / 2, middle - wide / 2, east - wide / 2, middle + wide / 2);
            }

            float courtX = (squareWest + squareEast) / 2;
            var feeder = new Vector3(courtX - 11, Top, middle - 4);
            Put(Pets.Feeder, feeder, 180, new Vector3(0.12f, 1.6f, 0.12f));
            _feeders.Add(feeder);
            if (square % 2 == 1)
            {
                foreach (var (model, x, z, yaw, size) in new[]
                {
                    ("grill", courtX - 1.5f, middle + 4.5f, 200f, new Vector3(0.6f, 1, 0.6f)), ("lawn_chair", courtX + 0.6f, middle + 3.6f, 250, new Vector3(0.6f, 0.45f, 0.55f)),
                    ("lawn_chair", courtX - 3.2f, middle + 3.1f, 120, new Vector3(0.6f, 0.45f, 0.55f)), ("lawn_chair", courtX - 0.8f, middle + 6.6f, 20, new Vector3(0.6f, 0.45f, 0.55f)),
                }) Put(model, new Vector3(x, Top, z), yaw, size);
                return;
            }

            const float courtLong = Court.Long, courtDeep = Court.Deep; // the ball's bounces are worked out from the same numbers
            float courtZ = Court.Middle(square).Y;
            // Up from the alley, which is where the paths used to be.
            Path(courtX - wide / 2, -75.6f, courtX + wide / 2, courtZ - courtDeep / 2);
            Slab("Street", new Rect(courtX - courtLong / 2, courtZ - courtDeep / 2, courtLong, courtDeep), HouseView.StreetColor, above);
            foreach (int side in new[] { -1, 1 })
            {
                if (Put("basketball_hoop", new Vector3(courtX + side * (courtLong / 2 - Court.PoleIn), Top, courtZ), side < 0 ? 90 : 270) is { } hoop)
                    Play.Look.Box("Solid", hoop.transform, new Vector3(0, 1.5f, -Court.PoleBehind), new Vector3(0.25f, 3, 0.25f), Color.gray).GetComponent<Renderer>().enabled = false;
            }
            PaintCourt(new Vector3(courtX, Top + above + 0.015f, courtZ));
            foreach (var (model, x, z, yaw, size) in new[]
            {
                ("grill", courtX - 7, middle - 3.2f, 160f, new Vector3(0.6f, 1, 0.6f)), ("lawn_chair", courtX - 5.2f, middle - 3.8f, 230, new Vector3(0.6f, 0.45f, 0.55f)),
                ("lawn_chair", courtX - 8.6f, middle - 4.3f, 110, new Vector3(0.6f, 0.45f, 0.55f)), ("lawn_chair", courtX - 6.9f, middle - 5.4f, 10, new Vector3(0.6f, 0.45f, 0.55f)),
            }) Put(model, new Vector3(x, Top, z), yaw, size);
            Put("kids_bike", new Vector3(courtX + 5, Top, courtZ - courtDeep / 2 - 1.2f), 70);
        }

        /// <summary>The lines on the pavement. The picture's as big as all of it. (Issue 110)</summary>
        void PaintCourt(Vector3 middle)
        {
            var lines = ModelSet.Current.Drawing("court_lines");
            if (!lines) return;
            var paint = GameObject.CreatePrimitive(PrimitiveType.Quad);
            paint.name = "Court lines";
            Destroy(paint.GetComponent<Collider>());
            paint.transform.SetParent(transform, false);
            paint.transform.SetLocalPositionAndRotation(middle, Quaternion.Euler(90, 0, 0));
            paint.transform.localScale = new Vector3(Court.Long, Court.Deep, 1);
            var renderer = paint.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sharedMaterial = Play.Look.Picture(lines, Play.Look.Material(Color.white, "Glass"));
            renderer.sharedMaterial.SetFloat("_Smoothness", 0.1f);
        }

        /// <summary>A street sign with the names of two streets that cross or meet there, one running each way.</summary>
        void StreetSignAt(Vector3 at, int one, int other)
        {
            var sign = Put("street_sign", at, 0, new Vector3(0.1f, 2.6f, 0.1f));
            if (!sign) return;
            var (eastWest, northSouth) = Road.RunsEastWest(one) ? (one, other) : (other, one);
            StreetSign.Write(sign.transform, Road.NameOf(eastWest), Road.NameOf(northSouth));
        }

        /// <summary>Across the road from each hydrant, and which side of the road that is.</summary>
        IEnumerable<(float along, int left)> Drains()
        {
            for (int house = 1; house < _perSide; house += Road.PerBlock) yield return (Road.PlotStart(house + 1) + 2, house / Road.PerBlock % 2 == 0 ? 1 : -1);
        }

        /// <summary>Nothing grows under this.</summary>
        void KeepBare(Vector3 middle, float halfWide, float halfDeep) => _bare.Add(new Rect(middle.x - halfWide, middle.z - halfDeep, 2 * halfWide, 2 * halfDeep));

        /// <summary>What's on the street that isn't anybody's: curbs, power lines, hydrants and a couple of parked cars.</summary>
        void Furnish()
        {
            // One piece stretched to about this, or there'd be hundreds. It's dropped where vans drive in to the storage lot.
            foreach (var (start, end) in Road.Straights(_perSide, 0))
                foreach (int side in new[] { -1, 1 })
                {
                    void Curbs(float from, float to)
                    {
                        // Where another road turns off, there isn't any.
                        foreach (var (mouth, _, half) in Mouths().Where(m => m.left == side && m.along - m.half > from && m.along + m.half < to).OrderBy(m => m.along).ToList())
                        {
                            Curbs(from, mouth - half);
                            from = mouth + half;
                        }
                        // A storm drain is a piece of curb with a slot in it, so it goes in the place of one. (Issue 52)
                        foreach (float drain in Drains().Where(d => d.left == side && d.along - 0.5f > from && d.along + 0.5f < to).Select(d => d.along).OrderBy(a => a).ToList())
                        {
                            Curbs(from, drain - 0.5f);
                            PutBy("storm_drain", drain, side * (RoadHalf + 0.1f), side > 0 ? 180 : 0);
                            from = drain + 0.5f;
                        }
                        int pieces = Mathf.CeilToInt((to - from) / 4);
                        float each = (to - from) / pieces;
                        for (int i = 0; i < pieces; i++) PutBy("curb", from + (i + 0.5f) * each, side * (RoadHalf + 0.1f), side > 0 ? 180 : 0, stretch: each);
                    }
                    if (side > 0 && start < StorageAt.x && end > StorageAt.x)
                    {
                        // Down to the road at one end of the way in, and back up at the other. (Issue 108)
                        const float half = StorageYard.HalfWidth, left = RoadHalf + 0.1f, piece = 4;
                        Curbs(start, StorageAt.x - half - 1);
                        PutBy("curb_dropped_left", StorageAt.x - half - 0.5f, left, 180);
                        int across = Mathf.CeilToInt(2 * half / piece);
                        for (int i = 0; i < across; i++) PutBy("curb_dropped", StorageAt.x - half + (i + 0.5f) * 2 * half / across, left, 180, stretch: 2 * half / across);
                        PutBy("curb_dropped_right", StorageAt.x + half + 0.5f, left, 180);
                        Curbs(StorageAt.x + half + 1, end);
                    }
                    else Curbs(start, end);
                }

            // On the outside of the square, one at every gap between houses.
            const float edge = RoadHalf + HouseView.SidewalkWidth - 0.25f, sag = 0.7f;
            var ends = new[] { -0.95f, -0.45f, 0.45f, 0.95f };
            // Each square has its own, and nothing's strung from one to the next.
            for (int square = 0; square < Road.SquaresFor(_perSide); square++)
            {
                int last = Mathf.Min(_perSide, (square + 1) * Road.PerSquare);
                var poles = Enumerable.Range(square * Road.PerSquare, last - square * Road.PerSquare)
                    .SelectMany(h => h + 1 == last || (h + 1) % Road.PerBlock == 0 ? new[] { Road.PlotStart(h), Road.PlotStart(h) + Plot } : new[] { Road.PlotStart(h) }).ToList();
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
            }

            for (int house = 0; house < _perSide; house += 2) PutBy("manhole", Road.PlotStart(house) + Plot * 0.75f, 1.9f, 0);
            PutBy("neighborhood_watch_sign", 1, -RoadHalf - 0.6f, 90, new Vector3(0.1f, 2.3f, 0.1f)); // watching the storage lot

            // By the storage lot, for anyone whose own phone's been stolen.
            Payphone = new GameObject("Phone booth").transform;
            Payphone.SetParent(transform, false);
            Payphone.SetLocalPositionAndRotation(OnStreet(PayphoneAt, Top, -Road.Edge - 0.7f), Quaternion.identity);
            KeepBare(Payphone.localPosition, 0.65f, 0.65f); // (Issue 45)
            KeepBare(StorageAt + StorageYard.Pallet, 0.75f, 0.65f); // (Issue 89)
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
                if (HouseView.Model("phone_book_chained") is { } book && book) HouseView.AddModel(book, Payphone, new Vector3(0, 0.99f, -0.46f), Color.black);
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
            // Past each end: a guard rail across the road, and somebody else's houses beyond it, so the town doesn't just stop. (docs/plan-unused-models.md)
            foreach (var (along, away) in new[] { (End, 1f), (Road.WestEnd, -1f) })
            {
                PutBy("guard_rail", along + away * 1.5f, 0, away > 0 ? 90 : 270, new Vector3(2, 0.8f, 0.3f), RoadHalf);
                int n = away > 0 ? 0 : 1;
                foreach (float left in new[] { RoadHalf + 14, -RoadHalf - 14 })
                    PutBy($"neighbor_house_0{1 + n++ % 3}", along + away * 22, left, left > 0 ? 180 : 0);
            }
            for (int square = 0; square < Road.SquaresFor(_perSide); square++)
            {
                PutBy("stop_sign", Road.CrossingOut(square) - 9.4f, -RoadHalf - 0.6f, 270, post);
                PutBy("stop_sign", Road.CrossingOut(square) + 9.4f, RoadHalf + 0.6f, 90, post);
                // The street that goes into the square, and the one that comes out of it.
                foreach (var at in new[] { OnStreet(Road.CrossingIn(square) - 6, Top, RoadHalf + 1), OnStreet(Road.CrossingIn(square) + 6, Top, -RoadHalf - 1) })
                    StreetSignAt(at, square * Road.Sides, square * Road.Sides + 3);
            }
            // Every corner, on the inside, naming the streets either side of it.
            foreach (var (at, x, z, street) in Road.Bends(_perSide))
                StreetSignAt(new Vector3(at.X, Top, at.Y) + new Vector3(x, 0, z).normalized * 1.25f, street, street + 1);

            // Between two lots, so they're never where the van has to stop.
            foreach (var car in ParkedCars.On(_perSide))
                if (PutBy(car.Model, car.Along, car.Left, car.Yaw, new Vector3(car.HalfWide * 2, car.High, car.HalfLong * 2)) is { } root) _cars.Add((car, root));
        }
    }
}
