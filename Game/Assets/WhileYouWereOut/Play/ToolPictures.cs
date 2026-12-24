using System.Collections.Generic;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Photos of the tools, taken of the same models that burglars hold, so they always match.</summary>
    [NoAutoStaticsCleanup] // cleared in Reset
    public static class ToolPictures
    {
        const int Size = 192, Layer = 31; // a layer nothing else is on

        static readonly Dictionary<string, Texture2D> Pictures = new Dictionary<string, Texture2D>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Pictures.Clear();

        /// <summary>Takes them all. Not from OnGUI.</summary>
        public static void Take() => Take(Toolbelt.Every.Select(t => t.Id).Prepend(Toolbelt.Crowbar).Append(Shop.Drone).Append(Shop.Disguise).Append(Outfits.PearlVan).Append(Rack));

        /// <summary>What the tool rack for the van is shown as.</summary>
        public const string Rack = Piece + "pegboard";

        /// <summary>People, in what they can wear. Not from OnGUI.</summary>
        public static void TakeOutfits(string homeHair, string jobHair) => Take(Outfits.Home.Select(s => Outfits.Join(s, homeHair)).Concat(Outfits.Job.Select(s => ForJob(s, jobHair))));

        /// <summary>What they rob in, for a picture. A ski mask would cover whatever's on their head, so with something to show it's off.</summary>
        public static string ForJob(string skin, string hair) => Outfits.Join(skin, hair) + (hair != "" ? Outfits.Bare : "");

        /// <summary>People, by exactly what they've got on. Not from OnGUI.</summary>
        public static void TakePeople(IEnumerable<string> outfits) => Take(outfits.Where(o => !string.IsNullOrEmpty(o)).Distinct());

        /// <summary>The same, but only from the shoulders up, for picking hats. Not from OnGUI.</summary>
        public static void TakeHeads(IEnumerable<string> outfits) => Take(outfits.Select(o => Head + o).Distinct());

        public const string Head = "head:";

        /// <summary>Every van there is to pick. Not from OnGUI.</summary>
        public static void TakeVans() => Take(Outfits.Vans);

        /// <summary>Pieces of a house, by their models. Each one's id is "model:" and the model's name. Not from OnGUI.</summary>
        public static void TakeModels(IEnumerable<string> models) => Take(models.Where(m => HouseView.Model(m)).Select(m => Piece + m));

        /// <summary>The picture of a piece of a house, if it's been taken.</summary>
        public static Texture2D OfModel(string model) => model != null && Pictures.TryGetValue(Piece + model, out var picture) && picture ? picture : null;

        const string Piece = "model:";

        static void Take(IEnumerable<string> ids)
        {
            ids = ids.Where(id => !Pictures.TryGetValue(id, out var taken) || !taken).ToList();
            if (!ids.Any()) return;
            // For a moment, the only lights there are belong to the photographer.
            var others = Object.FindObjectsByType<Light>().Where(l => l.enabled).ToList();
            var (mode, ambient, fog) = (RenderSettings.ambientMode, RenderSettings.ambientLight, RenderSettings.fog);
            foreach (var light in others) light.enabled = false;
            (RenderSettings.ambientMode, RenderSettings.ambientLight, RenderSettings.fog) = (AmbientMode.Flat, new Color(0.55f, 0.55f, 0.6f), false);

            var studio = new GameObject("Studio").transform;
            studio.position = new Vector3(0, -500, 0);
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.SetParent(studio, false);
            lamp.type = LightType.Directional;
            lamp.intensity = 2;
            lamp.transform.rotation = Quaternion.Euler(40, 30, 0);
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.transform.SetParent(studio, false);
            camera.transform.localPosition = Vector3.back * 5;
            camera.enabled = false;
            (camera.orthographic, camera.clearFlags, camera.cullingMask, camera.allowHDR) = (true, CameraClearFlags.SolidColor, 1 << Layer, false);
            (camera.nearClipPlane, camera.farClipPlane) = (0.1f, 10);
            var target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            camera.targetTexture = target;
            try
            {
                foreach (string id in ids)
                {
                    // A drawn picture stands in for a tool that has no model yet.
                    var drawn = Resources.Load<Texture2D>("Tools/" + id);
                    Pictures[id] = drawn ? drawn : Take(id, studio, camera);
                }
            }
            finally
            {
                camera.targetTexture = null;
                target.Release();
                Object.Destroy(target);
                Object.DestroyImmediate(studio.gameObject);
                foreach (var light in others) light.enabled = true;
                (RenderSettings.ambientMode, RenderSettings.ambientLight, RenderSettings.fog) = (mode, ambient, fog);
            }
        }

        static Texture2D Take(string id, Transform studio, Camera camera)
        {
            var stand = new GameObject(id).transform;
            stand.SetParent(studio, false);
            bool head = id.StartsWith(Head);
            string who = head ? id.Substring(Head.Length) : id;
            bool person = who.StartsWith("male_") || who.StartsWith("female_");
            bool piece = id.StartsWith(Piece);
            if (piece) HouseView.AddModel(HouseView.Model(id.Substring(Piece.Length)), stand, Vector3.zero, Color.white);
            else if (person)
            {
                var body = new GameObject("Model").AddComponent<RobberBody>();
                body.transform.SetParent(stand, false);
                body.EmptyHanded = true;
                body.Build(who);
                body.Show(new EntityState(), 1);
                body.gameObject.SetActive(true);
                body.SendMessage("LateUpdate");
                body.transform.localPosition = Vector3.zero;
            }
            else if (Outfits.CanDrive(id))
            {
                foreach (string part in new[] { "van", "van_cab" })
                    if (HouseView.Model(part)) HouseView.AddModel(HouseView.Model(part), stand, Vector3.zero, Color.white);
                Skins.Paint(stand, id);
            }
            else RobberBody.AddTool(id, stand);
            foreach (var part in stand.GetComponentsInChildren<Transform>()) part.gameObject.layer = Layer;
            // Which side to show, then how far to lean it. Long things lean the most, to fill the frame.
            var (side, lean) = id switch
            {
                Toolbelt.Crowbar => (Quaternion.Euler(0, 100, 0), -45),
                Toolbelt.Saw => (Quaternion.Euler(0, 180, 0), 35),
                Toolbelt.Brick => (Quaternion.Euler(-25, 145, 0), 0),
                Toolbelt.Plank => (Quaternion.Euler(0, 150, 0), -45),
                Toolbelt.Cutters => (Quaternion.Euler(0, 180, 0), -35),
                Toolbelt.Doorstop => (Quaternion.Euler(-15, 125, 0), -20),
                Toolbelt.Steak => (Quaternion.Euler(-65, 0, 0) * Quaternion.Euler(0, 200, 0), -20),
                Toolbelt.Mask or Toolbelt.SkiMask => (Quaternion.Euler(0, 160, 0), 0),
                Toolbelt.Can => (Quaternion.Euler(0, 200, 0), -12),
                Shop.Drone => (Quaternion.Euler(-28, 150, 0), 0),
                _ when Outfits.CanDrive(id) => (Quaternion.Euler(-14, 0, 0) * Quaternion.Euler(0, 122, 0), 0),
                _ when id.StartsWith(Piece + Catalog.PosterStart) || id.StartsWith(Piece + "flag_flat") || id == Piece + Catalog.Snek => (Quaternion.Euler(0, 180, 0), 0),
                _ when id.StartsWith(Piece + "flag_yard") => (Quaternion.identity, 0),
                _ when piece => (Quaternion.Euler(Flatness(stand) < 0.2f ? -62 : -24, 0, 0) * Quaternion.Euler(0, 145, 0), 0),
                _ => (Quaternion.Euler(0, person ? 232 : 165, 0), person ? 0 : -15),
            };
            stand.localRotation = Quaternion.AngleAxis(lean, Vector3.forward) * side;

            if (id == Toolbelt.Crowbar) stand.localScale = new Vector3(1, 1, 1.7f); // too thin to make out at this size

            Vector2 low = Vector2.one * 99, high = -low;
            foreach (var part in stand.GetComponentsInChildren<Renderer>())
                for (int i = 0; i < 8; i++)
                {
                    var corner = part.localBounds.center + Vector3.Scale(part.localBounds.extents, new Vector3(i % 2 * 2 - 1, i / 2 % 2 * 2 - 1, i / 4 * 2 - 1));
                    Vector2 at = studio.InverseTransformPoint(part.transform.TransformPoint(corner));
                    (low, high) = (Vector2.Min(low, at), Vector2.Max(high, at));
                }
            if (id.StartsWith(Piece + "flag_yard")) low.y = high.y - 1.3f; // the flag, and not four meters of pole
            // People are all shown at the same size, feet on the same line.
            if (person) (low, high) = head ? (new Vector2(0, 1.36f), new Vector2(0, 2.04f)) : (new Vector2(0, -0.02f), new Vector2(0, 2.06f));
            var middle = (low + high) / 2;
            stand.localPosition = new Vector3(-middle.x, -middle.y, 0);
            camera.orthographicSize = Mathf.Max(high.x - low.x, high.y - low.y) / 2 * 1.04f;

            // One on black and one on white. What changes between them is what you can see through.
            var black = Shoot(camera, Color.black);
            var white = Shoot(camera, Color.white);
            var dark = black.GetPixels();
            var light = white.GetPixels();
            for (int i = 0; i < dark.Length; i++)
            {
                float solid = Mathf.Clamp01(1 - (light[i].g - dark[i].g));
                dark[i] = solid < 0.01f ? Color.clear : new Color(dark[i].r / solid, dark[i].g / solid, dark[i].b / solid, solid);
            }
            black.SetPixels(dark);
            black.Apply(true, true);
            Object.Destroy(white);
            Object.DestroyImmediate(stand.gameObject);
            return black;
        }

        /// <summary>How tall something is next to how wide, so flat things can be shown from higher up.</summary>
        static float Flatness(Transform stand)
        {
            var renderers = stand.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return 1;
            var box = renderers[0].bounds;
            foreach (var part in renderers) box.Encapsulate(part.bounds);
            return box.size.y / Mathf.Max(0.01f, Mathf.Max(box.size.x, box.size.z));
        }

        static Texture2D Shoot(Camera camera, Color behind)
        {
            camera.backgroundColor = behind;
            camera.Render();
            var old = RenderTexture.active;
            RenderTexture.active = camera.targetTexture;
            var picture = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            picture.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            RenderTexture.active = old;
            return picture;
        }

        /// <summary>Draws one, or the tool's name if there's no picture of it.</summary>
        public static void Draw(Rect area, string id, float alpha = 1)
        {
            if (!Pictures.TryGetValue(id, out var picture) || !picture)
            {
                Gui.Text(area, Toolbelt.Find(id)?.Name ?? "Crowbar", 11, Gui.Ink, TextAnchor.MiddleCenter);
                return;
            }
            var old = GUI.color;
            GUI.color = new Color(1, 1, 1, alpha);
            GUI.DrawTexture(area, picture, ScaleMode.ScaleToFit);
            GUI.color = old;
        }
    }
}
