using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using WhileYouWereOut.Play;

namespace WhileYouWereOut.Editor
{
    /// <summary>
    /// Every model in Assets/Models shares one set of materials, matched by the name the modeler gave
    /// them: palette, palette_glass, screen, canvas, character and van_skin. Dropping in new models, or replacing the whole
    /// folder, needs no setup: they're hooked up and added to the game's model list as they arrive.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ModelImport : AssetPostprocessor
    {
        public const string Folder = "Assets/Models/";
        const string Materials = "Assets/WhileYouWereOut/Materials/"; // not in Folder, which gets replaced
        // Blender numbers a name it's seen before, and it's the same material either way.
        static string PathOf(string material) => Materials + (material == Numbered ? "character" : material) + ".mat";
        const string Numbered = "character.001";
        static readonly string[] Shared = { "palette", "palette_glass", "screen", "canvas", "character", "van_skin" };
        // On one model each, so the rest don't get a slot they'd never use.
        static readonly Dictionary<string, string> Extra = new Dictionary<string, string> { ["phone_book"] = "phone_book_cover", ["sports_wedge_snek"] = "car_wrap", ["krampus"] = Numbered };
        const string PhoneFolder = Folder + "props_phone/";
        const string PlainVan = Folder + "props_outside/van_skins/van_skin_dave_and_son.png";
        public const string SkinFolder = Folder + "characters/skins/";

        void OnPreprocessTexture()
        {
            if (assetPath.StartsWith(Folder + "graffiti/"))
            {
                // Seen from across the street as much as from up close, and see-through between the letters.
                var paint = (TextureImporter)assetImporter;
                bool order = assetPath.StartsWith(Folder + "graffiti/reveal/"); // numbers, and not a picture
                (paint.mipmapEnabled, paint.wrapMode, paint.maxTextureSize, paint.anisoLevel) = (true, TextureWrapMode.Clamp, order ? 1024 : 2048, 4);
                (paint.sRGBTexture, paint.alphaIsTransparency) = (!order, !order);
                return;
            }
            if (assetPath.StartsWith(Folder + "art/posters/") || assetPath.StartsWith(Folder + "art/flags/"))
            {
                // Words on them, so they keep the size they came in.
                var print = (TextureImporter)assetImporter;
                (print.npotScale, print.wrapMode, print.anisoLevel) = (TextureImporterNPOTScale.None, TextureWrapMode.Clamp, 4);
                return;
            }
            if (assetPath.StartsWith(Folder + "art/court/"))
            {
                // Thin lines, mostly seen from low down and a long way off.
                var lines = (TextureImporter)assetImporter;
                (lines.npotScale, lines.wrapMode, lines.anisoLevel, lines.mipmapEnabled, lines.alphaIsTransparency) = (TextureImporterNPOTScale.None, TextureWrapMode.Clamp, 8, true, true);
                return;
            }
            bool paper = assetPath.StartsWith(Folder + "art/wallpaper/") || assetPath.StartsWith(Folder + "art/floors/");
            if (assetPath != Folder + "palette.png" && !assetPath.StartsWith(SkinFolder) && !paper) return;
            // Flat color swatches: blending or compressing them makes neighbors bleed into each other.
            var importer = (TextureImporter)assetImporter;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            if (paper) importer.wrapMode = TextureWrapMode.Repeat; // a tile a meter
        }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var importer = (ModelImporter)assetImporter;
            UseSharedMaterials(importer, assetPath);
            // The game makes a few big pieces out of these, which it can only do if it can read them.
            if (Merges.Any(f => assetPath.StartsWith(Folder + f))) importer.isReadable = true;
        }

        static readonly string[] Merges = { "building/", "props_outside/", "props_police/", "props_christmas/", "props_winter/", "props_flags/", "props_cars/", "building_city_hall/", "building_jail/", "building_civic/", "props_city_hall/", "props_hall/", "props_jail/", "props_storage/storage_row" };

        // Goes up whenever the above changes, so that models already here are brought in again.
        public override uint GetVersion() => 3;

        /// <summary>
        /// Blender's exporter lays glass flat when it's part of a door that's part of something else. The glass is meant to sit right on its
        /// door, so that's where it goes.
        /// </summary>
        /// <summary>The bricks over an opening are laid from the top of it up. Everywhere else they go from the ground up, so these sit too high.</summary>
        static void LineUpBricks(GameObject model)
        {
            const float course = 0.25f, opening = 2.1f, off = opening % course, half = 0.351f;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                var points = mesh.vertices;
                for (int i = 0; i < points.Length; i++)
                {
                    var p = points[i];
                    if (Mathf.Abs(p.x) > half || p.y < opening + 0.01f || p.y > 2.99f) continue;
                    float up = p.y % course; // the mortar's at the top of each course, or here, that much past it
                    if (up > off - 0.03f && up < off + 0.005f) points[i].y -= off;
                }
                mesh.vertices = points;
                mesh.RecalculateBounds();
            }
        }

        void OnPostprocessModel(GameObject model)
        {
            if (!assetPath.StartsWith(Folder)) return;
            if (assetPath.StartsWith(Folder + "props_business/sign_")) RaiseLetters(model);
            if (assetPath.EndsWith("/wall_brick_window.fbx") || assetPath.EndsWith("/wall_brick_doorway.fbx")) LineUpBricks(model);
            foreach (var part in model.GetComponentsInChildren<Transform>())
            {
                if (part == model.transform || part.parent == model.transform || !part.name.EndsWith("_glass")) continue;
                if (Quaternion.Angle(part.localRotation, Quaternion.Euler(90, 0, 0)) > 1) continue;
                part.localPosition = Vector3.zero;
                part.localRotation = Quaternion.identity;
            }
        }

        /// <summary>
        /// The letters on a shop's sign stop level with the board they're on, and the two flicker. This brings the letters a little way out.
        /// It does nothing to a sign whose letters already stick out.
        /// </summary>
        static void RaiseLetters(GameObject model)
        {
            const float outBy = 0.02f, level = 0.002f;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                var toModel = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var points = mesh.vertices.Select(v => toModel.MultiplyPoint3x4(v)).ToArray();
                var triangles = mesh.triangles;
                float Across(int t) => Mathf.Max((points[triangles[t]] - points[triangles[t + 1]]).magnitude, (points[triangles[t + 1]] - points[triangles[t + 2]]).magnitude, (points[triangles[t + 2]] - points[triangles[t]]).magnitude);
                var boards = new List<float>();
                for (int t = 0; t < triangles.Length; t += 3)
                {
                    float z = points[triangles[t]].z;
                    if (z > 0.05f && Across(t) > 2 && Mathf.Abs(points[triangles[t + 1]].z - z) < level && Mathf.Abs(points[triangles[t + 2]].z - z) < level) boards.Add(z);
                }
                var letters = new HashSet<int>();
                for (int t = 0; t < triangles.Length; t += 3)
                    if (Across(t) < 0.6f)
                        for (int i = t; i < t + 3; i++)
                            if (boards.Any(z => Mathf.Abs(points[triangles[i]].z - z) < level)) letters.Add(triangles[i]);
                var vertices = mesh.vertices;
                var back = toModel.inverse;
                foreach (int i in letters) vertices[i] = back.MultiplyPoint3x4(points[i] + Vector3.forward * outBy);
                mesh.vertices = vertices;
                mesh.RecalculateBounds();
            }
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (_working || !imported.Concat(deleted).Concat(moved).Concat(movedFrom).Any(p => p.StartsWith(Folder))) return;
            // Once the import is over, and once however many files came in.
            EditorApplication.delayCall -= Refresh;
            EditorApplication.delayCall += Refresh;
        }

        static bool _working;

        static void Refresh()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode) PrototypeSetup.SetUp();
        }

        static IEnumerable<string> MaterialsFor(string model) => Extra.TryGetValue(Path.GetFileNameWithoutExtension(model), out var extra) ? Shared.Append(extra) : Shared;

        static void UseSharedMaterials(ModelImporter importer, string model)
        {
            foreach (var name in MaterialsFor(model))
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(PathOf(name));
                if (material) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), material);
            }
        }

        /// <summary>Makes the shared materials if needed, and moves any model that isn't using them onto them.</summary>
        public static List<GameObject> SetUp()
        {
            _working = true;
            try { return HookUp(); }
            finally { _working = false; }
        }

        static List<GameObject> HookUp()
        {
            Directory.CreateDirectory(Materials);
            var palette = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "palette.png");
            if (palette && palette.mipmapCount > 1) AssetDatabase.ImportAsset(Folder + "palette.png");
            Make("palette", m => m.SetFloat("_Smoothness", 0.1f));
            Make("palette_glass", m =>
            {
                m.color = new Color(1, 1, 1, 0.3f);
                MakeTransparent(m);
            });
            Make("screen", m =>
            {
                m.color = new Color(0.05f, 0.07f, 0.07f);
                m.SetFloat("_Smoothness", 0.75f);
            });
            Make("canvas", m =>
            {
                m.color = new Color(0.86f, 0.82f, 0.72f);
                m.SetFloat("_Smoothness", 0.05f);
            });

            Make("character", m => m.SetFloat("_Smoothness", 0.1f));
            Make("van_skin", m => m.SetFloat("_Smoothness", 0.3f));
            Make("phone_book_cover", m => m.SetFloat("_Smoothness", 0.05f));
            Make("car_wrap", m => m.SetFloat("_Smoothness", 0.3f));

            foreach (var name in new[] { "palette", "palette_glass", "character", "van_skin", "phone_book_cover", "car_wrap" })
            {
                // People are on a palette of their own, so that they can change clothes.
                var picture = name == "character" ? AssetDatabase.LoadAssetAtPath<Texture2D>(SkinFolder + Skins.Burglar + ".png")
                    : name == "van_skin" ? AssetDatabase.LoadAssetAtPath<Texture2D>(PlainVan)
                    : name == "car_wrap" ? AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "props_cars/wrap_snek.png")
                    : name == "phone_book_cover" ? AssetDatabase.LoadAssetAtPath<Texture2D>(PhoneFolder + "phone_book_cover.png") : palette;
                var material = AssetDatabase.LoadAssetAtPath<Material>(PathOf(name));
                if (material.mainTexture == picture) continue;
                material.mainTexture = picture;
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
            }

            var models = new List<GameObject>();
            foreach (var path in AssetDatabase.FindAssets("t:Model", new[] { Folder.TrimEnd('/') })
                         .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p))
            {
                if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)) continue;
                if (importer.GetExternalObjectMap().Values.Count(m => m) < MaterialsFor(path).Count())
                {
                    UseSharedMaterials(importer, path);
                    importer.SaveAndReimport();
                }
                models.Add(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            }
            return models;
        }

        static void Make(string name, System.Action<Material> set)
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(PathOf(name))) return;
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            set(material);
            AssetDatabase.CreateAsset(material, PathOf(name));
        }

        public static void MakeTransparent(Material m)
        {
            m.SetFloat("_Surface", 1);
            m.SetFloat("_Blend", 0);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.SetFloat("_Smoothness", 0.8f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
    }
}
