using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Snow that's lying there: on the ground, on roofs, on whatever's green, and piled up around the houses. None of it's solid but what
    /// somebody's built out of it. What's falling is Rain's. (Andy's props_winter)
    /// </summary>
    [NoAutoStaticsCleanup] // made again if it's gone
    static class Winter
    {
        const float Top = -0.03f, Level = 0.4f; // anything flatter than this holds snow

        static readonly Color Snow = new Color(0.74f, 0.78f, 0.86f);
        static readonly Dictionary<Mesh, Mesh> Capped = new Dictionary<Mesh, Mesh>();
        static readonly Dictionary<(float, float), Mesh> Frosts = new Dictionary<(float, float), Mesh>();
        static readonly HashSet<string> Holds = new HashSet<string> { "tree", "tree_02", "tree_03", "bush", "hedge", "neighbor_house_01", "neighbor_house_02", "neighbor_house_03" };
        static Material _frost;

        /// <summary>For looking at one or the other, whatever the date is.</summary>
        internal static bool? Fixed;

        public static bool IsHere => Fixed ?? Season.IsSnowy(System.DateTime.UtcNow);

        /// <summary>What color a piece of ground is now. Lawns are buried, and everything that's been shoveled has only a dusting.</summary>
        public static Color Ground(Color color)
        {
            if (!IsHere) return color;
            if (color == HouseView.GrassColor) return Snow;
            return color == HouseView.SidewalkColor || color == HouseView.PathColor ? Color.Lerp(color, Snow, 0.2f) : color;
        }

        /// <summary>Whitens every face of a model that's toward the sky, if it's something that would hold snow.</summary>
        public static void Cap(GameObject model, GameObject copy)
        {
            if (!IsHere || !Holds.Contains(model.name) && !(ParkedCars.Is(model.name) && model.name != ParkedCars.Snek)) return; // nobody lets that one get buried
            foreach (var filter in copy.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (!mesh || !mesh.isReadable || !filter.TryGetComponent(out MeshRenderer shown)) continue;
                bool drives = HouseView.IsVehicle(model.name);
                if (drives && filter.name.Contains("_wheel")) continue;
                if (!Capped.TryGetValue(mesh, out var capped) || !capped)
                    Capped[mesh] = capped = Whiten(mesh, filter.transform, shown.sharedMaterials, drives ? copy.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix : (Matrix4x4?)null, model.name.StartsWith("sports_wedge"));
                if (capped == mesh) continue;
                filter.sharedMesh = capped;
                shown.sharedMaterials = shown.sharedMaterials.Take(mesh.subMeshCount).Append(Look.Material(Snow)).ToArray();
            }
        }

        /// <summary>None goes on glass. toCar is for something with wheels, which have to be found first, because none goes on those either. (Issue 107)</summary>
        static Mesh Whiten(Mesh mesh, Transform placed, Material[] made, Matrix4x4? toCar, bool wedge)
        {
            var points = mesh.vertices;
            var plain = toCar is { } turn ? points.Select(p => turn.MultiplyPoint3x4(p)).Select(p => new System.Numerics.Vector3(p.x, p.y, p.z)).ToArray() : null;
            var white = new List<int>();
            var rest = new List<int>[mesh.subMeshCount];
            for (int part = 0; part < rest.Length; part++)
            {
                rest[part] = new List<int>();
                var order = mesh.GetTriangles(part);
                if (part < made.Length && made[part] && IsGlass(made[part].name))
                {
                    rest[part].AddRange(order);
                    continue;
                }
                var wheels = new HashSet<int>(plain == null ? Enumerable.Empty<int>() : WheelCut.Find(plain, order).SelectMany(w => w.Triangles));
                for (int i = 0; i < order.Length; i += 3)
                {
                    Vector3 a = points[order[i]], b = points[order[i + 1]], c = points[order[i + 2]];
                    var way = placed.TransformDirection(Vector3.Cross(b - a, c - a).normalized);
                    var to = way.y > Level && !wheels.Contains(i) && !(wedge && IsPane(plain, order, i)) ? white : rest[part];
                    for (int j = 0; j < 3; j++) to.Add(order[i + j]);
                }
            }
            if (white.Count == 0) return mesh;
            var capped = Object.Instantiate(mesh);
            capped.name = mesh.name + " with snow";
            capped.subMeshCount = rest.Length + 1;
            for (int part = 0; part < rest.Length; part++) capped.SetTriangles(rest[part], part);
            capped.SetTriangles(white, rest.Length);
            return capped;
        }

        /// <summary>A wedge's windows are painted the same black as its trim, or as all of it on a black one, so they go by where they are.</summary>
        static bool IsPane(System.Numerics.Vector3[] points, int[] order, int first)
        {
            for (int j = 0; j < 3; j++)
                if (points[order[first + j]] is var p && (Mathf.Abs(p.X) > 0.78f || p.Y < 0.7f || p.Z < -1.3f || p.Z > 0.95f)) return false;
            return true;
        }

        static bool IsGlass(string material) => material.StartsWith("palette_glass") || material.StartsWith("windshield") || material.StartsWith("window") || material.StartsWith("painted window");

        /// <summary>Around the edges of a pane, on both sides of it. It goes when the glass does.</summary>
        public static void Frost(Transform glass, float middle, float wide, float tall)
        {
            if (!IsHere) return;
            if (!_frost)
            {
                var picture = Resources.Load<Texture2D>("Prototype/window_frost");
                if (!picture) return;
                _frost = new Material(Look.Material(Color.white, "Glass")) { name = "Frost", mainTexture = picture, color = new Color(1, 1, 1, 0.8f) };
            }
            if (!Frosts.TryGetValue((wide, tall), out var mesh) || !mesh)
            {
                const float off = 0.022f;
                float x = wide / 2, y = tall / 2;
                Vector2[] corners = { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
                Frosts[(wide, tall)] = mesh = new Mesh
                {
                    name = "Frost",
                    vertices = new[] { new Vector3(-x, -y, -off), new Vector3(x, -y, -off), new Vector3(-x, y, -off), new Vector3(x, y, -off), new Vector3(-x, -y, off), new Vector3(x, -y, off), new Vector3(-x, y, off), new Vector3(x, y, off) },
                    uv = corners.Concat(corners).ToArray(),
                    normals = Enumerable.Repeat(Vector3.back, 4).Concat(Enumerable.Repeat(Vector3.forward, 4)).ToArray(),
                    triangles = new[] { 0, 2, 1, 2, 3, 1, 4, 5, 6, 6, 5, 7 },
                };
                mesh.RecalculateBounds();
            }
            var frost = new GameObject("Frost");
            frost.transform.SetParent(glass, false);
            frost.transform.localPosition = Vector3.up * middle;
            frost.AddComponent<MeshFilter>().sharedMesh = mesh;
            var shown = frost.AddComponent<MeshRenderer>();
            (shown.sharedMaterial, shown.shadowCastingMode, shown.enabled) = (_frost, ShadowCastingMode.Off, false); // until somebody's near
            Panes.Add(shown);
        }

        const float FrostShows = 13;
        const int AtATime = 60;
        static readonly List<MeshRenderer> Panes = new List<MeshRenderer>();
        static int _next;

        /// <summary>Every frame, for whoever's looking. Every window on the street with frost on it costs more than all the rest of the snow, so only the near ones have any.</summary>
        public static void LookFrom(Vector3 eyes)
        {
            for (int i = Mathf.Min(AtATime, Panes.Count); i > 0 && Panes.Count > 0; i--)
            {
                _next = (_next + 1) % Panes.Count;
                if (Panes[_next])
                {
                    bool near = (Panes[_next].transform.position - eyes).sqrMagnitude < FrostShows * FrostShows;
                    if (Panes[_next].enabled != near) Panes[_next].enabled = near;
                    continue;
                }
                Panes[_next] = Panes[^1]; // that house is gone
                Panes.RemoveAt(Panes.Count - 1);
            }
        }

        /// <summary>
        /// Drifts, icicles, and whatever's been shoveled or built on a lot. On a house we don't keep, only the icicles, since the yard's
        /// somebody else's to fill.
        /// </summary>
        public static void Dress(Transform house, HouseLayout layout, int lot, bool ours, System.DateTime utc)
        {
            if (!IsHere || layout.Business != null) return;
            var snow = new GameObject("Snow").transform;
            snow.SetParent(house, false);
            void Lay(string model, List<Vector3> spots)
            {
                if (spots.Count > 0 && HouseView.Model(model) is { } found) Slabs.Lay(snow, model, found, spots.Select(s => (s, Snow)));
            }

            bool christmas = Season.IsChristmas(utc);
            int year = utc.Month == 1 ? utc.Year - 1 : utc.Year; // the whole winter's one year
            var spirit = Season.Of(lot, year);
            // The lights are on the same edges.
            if (!layout.RoofLights && !(ours && christmas && spirit.Lights))
            {
                var icicles = new List<Vector3>();
                foreach (var edge in house.GetComponentsInChildren<Transform>().Where(t => t.name == Roofs.Edge && Mathf.Abs(t.localRotation.z) < 0.01f))
                {
                    // They come a meter at a time, and an edge is hardly ever a round number of them. Spread out, the last one ends where the roof does.
                    float wide = edge.localScale.x;
                    int fit = Mathf.FloorToInt(wide + 0.01f);
                    for (int i = 0; i < fit; i++)
                    {
                        if (Season.Any(lot, i, 1) >= 0.6) continue;
                        var at = edge.localPosition + Vector3.right * (fit == 1 ? 0 : (i / (fit - 1f) - 0.5f) * (wide - 1));
                        // Where one roof runs on under the next, its edge is indoors.
                        if (!layout.Rooms.Contains(new Tile(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.z), Mathf.FloorToInt(at.y / HouseLayout.StoryHeight)))) icicles.Add(at);
                    }
                }
                Lay("icicles", icicles);
            }
            if (!ours) return;

            bool hasDoor = layout.TryGetFrontDoor(out var door, out var outward), facesStreet = hasDoor && outward.Z < -0.5f;
            var drifts = new List<Vector3>();
            for (int x = 0; x + 1 < HouseLayout.LotSize; x++)
            {
                var front = layout.Rooms.Where(t => t.Y == 0 && t.X == x).OrderBy(t => t.Z).Select(t => (Tile?)t).FirstOrDefault();
                if (!(front is { } tile) || !layout.Rooms.Contains(new Tile(x + 1, tile.Z)) || layout.Rooms.Contains(new Tile(x + 1, tile.Z - 1))) continue;
                if (facesStreet && Mathf.Abs(x + 1 - door.Center.X) < 2 || Season.Any(lot, x, 2) > 0.6) continue;
                if (layout.Furniture.Any(f => Mathf.Abs(f.Position.X - x - 1) < 1.6f && f.Position.Z < tile.Z && f.Position.Z > tile.Z - 1.2f)) continue;
                drifts.Add(new Vector3(x + 1, Top, tile.Z - 0.5f));
                x += 2;
            }
            Lay("snow_drift", drifts);

            if (facesStreet)
            {
                // Off the path, on the side the mailbox isn't.
                Lay("snow_pile_small", new List<Vector3> { new Vector3(door.Center.X - 1.35f, Top, -2.2f), new Vector3(door.Center.X - 1.3f, Top, door.Center.Z - 1.3f) });
                if (Season.Any(lot, 0, 3) < 0.4) Put(snow, "snow_shovel", new Vector3(door.Center.X - 0.75f, Top + 0.56f, door.Center.Z - 0.24f), Quaternion.Euler(8, 0, 0));
            }

            if (christmas && spirit.Lawn != null || !(Season.BuiltOn(lot, year) is { } piece)) return;
            if (!(Season.RoomFor(piece, Festive.Taken(layout)) is { } spot)) return;
            if (!(Put(snow, piece.Model, new Vector3(spot.x, Top, spot.z), Quaternion.Euler(0, 180, 0)) is { } thing)) return;
            if (piece.Model == "snow_fort_wall") Put(thing, "snowball_pile", new Vector3(0.4f, 0, -0.5f), Quaternion.identity);
            if (piece.Model == "snowman_melted") return; // there's nothing left of it to bump into
            var size = new Vector3(piece.Model == "snow_fort_wall" ? piece.Half * 2 : 0.8f, 1.1f, piece.Model == "snow_fort_wall" ? 0.34f : 0.8f);
            Look.Box("Solid", thing, Vector3.up * size.y / 2, size, Color.gray).GetComponent<Renderer>().enabled = false;
        }

        static Transform Put(Transform parent, string model, Vector3 at, Quaternion turn)
        {
            if (!HouseView.Model(model)) return null;
            var thing = new GameObject(model).transform;
            thing.SetParent(parent, false);
            thing.SetLocalPositionAndRotation(at, turn);
            HouseView.AddModel(HouseView.Model(model), thing, Vector3.zero, Snow);
            return thing;
        }
    }
}
