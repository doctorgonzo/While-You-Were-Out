using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhileYouWereOut.Editor
{
    /// <summary>
    /// Every model in Assets/Models shares one set of materials, matched by the name the modeler gave
    /// them: palette, palette_glass, screen and canvas. Dropping in new models, or replacing the whole
    /// folder, needs no setup: they're hooked up and added to the game's model list as they arrive.
    /// </summary>
    [NoAutoStaticsCleanup]
    public sealed class ModelImport : AssetPostprocessor
    {
        public const string Folder = "Assets/Models/";
        const string Materials = "Assets/WhileYouWereOut/Materials/"; // not in Folder, which gets replaced
        static string PathOf(string material) => Materials + material + ".mat";
        static readonly string[] Shared = { "palette", "palette_glass", "screen", "canvas" };

        void OnPreprocessTexture()
        {
            if (assetPath != Folder + "palette.png") return;
            // Flat color swatches: blending or compressing them makes neighbors bleed into each other.
            var importer = (TextureImporter)assetImporter;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
        }

        void OnPreprocessModel()
        {
            if (assetPath.StartsWith(Folder)) UseSharedMaterials((ModelImporter)assetImporter);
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

        static void UseSharedMaterials(ModelImporter importer)
        {
            foreach (var name in Shared)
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

            foreach (var name in new[] { "palette", "palette_glass" })
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(PathOf(name));
                if (material.mainTexture == palette) continue;
                material.mainTexture = palette;
                EditorUtility.SetDirty(material);
                AssetDatabase.SaveAssetIfDirty(material);
            }

            var models = new List<GameObject>();
            foreach (var path in AssetDatabase.FindAssets("t:Model", new[] { Folder.TrimEnd('/') })
                         .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p))
            {
                if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)) continue;
                if (importer.GetExternalObjectMap().Values.Count(m => m) < Shared.Length)
                {
                    UseSharedMaterials(importer);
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
