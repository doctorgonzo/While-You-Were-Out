using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using WhileYouWereOut.Play;

namespace WhileYouWereOut.Editor
{
    /// <summary>Creates the prototype's materials, model list and scene, and builds it.</summary>
    public static class PrototypeSetup
    {
        const string Root = "Assets/WhileYouWereOut/";
        public const string ScenePath = Root + "Prototype.unity";
        const string BuildPath = "Builds/Prototype/While You Were Out.exe";

        /// <summary>Plays the prototype whatever scene is open, and leaves that scene as it was.</summary>
        [MenuItem("While You Were Out/Play", priority = 0)]
        public static void Play() => Play("");

        [MenuItem("While You Were Out/Watch a Test Robbery", priority = 1)]
        public static void Watch() => Play("full");

        /// <summary>Straight into a big room with a smoke machine, to see what smoke looks like.</summary>
        [MenuItem("While You Were Out/Smoke Test", priority = 2)]
        public static void Smoke()
        {
            SessionState.SetBool(WhileYouWereOut.Play.SmokeTest.Key, true);
            Play("");
        }

        public static void Play(string autopilot, string shots = "")
        {
            SetUp();
            SessionState.SetString(Autopilot.RouteKey, autopilot);
            SessionState.SetString(Autopilot.ShotsKey, shots);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        static void GiveBackThePlayButton() => EditorApplication.playModeStateChanged += change =>
        {
            if (change != PlayModeStateChange.EnteredEditMode) return;
            EditorSceneManager.playModeStartScene = null;
            SessionState.EraseString(Autopilot.RouteKey);
            SessionState.EraseString(Autopilot.ShotsKey);
            SessionState.EraseBool(WhileYouWereOut.Play.SmokeTest.Key);
        };

        [MenuItem("While You Were Out/Set Up Prototype")]
        public static void SetUp()
        {
            MakeMaterial("Solid", m => m.SetFloat("_Smoothness", 0.1f));
            MakeMaterial("Glow", m =>
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.white);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeIndirectEmission;
            });
            MakeMaterial("Glass", ModelImport.MakeTransparent);
            MakeMaterial("Picture", m => m.SetColor("_BaseColor", Color.white), "Universal Render Pipeline/Unlit");

            const string modelsPath = Root + "Resources/Prototype/Models.asset";
            var models = AssetDatabase.LoadAssetAtPath<ModelSet>(modelsPath);
            if (!models)
            {
                models = ScriptableObject.CreateInstance<ModelSet>();
                AssetDatabase.CreateAsset(models, modelsPath);
            }
            models.All = ModelImport.SetUp();
            models.Art = AssetDatabase.FindAssets("t:Texture2D", new[] { ModelImport.Folder.TrimEnd('/') }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.Contains("/art/") || p.Contains("/props_phone/")).OrderBy(p => p).Select(AssetDatabase.LoadAssetAtPath<Texture2D>).ToList();
            models.Skins = AssetDatabase.FindAssets("t:Texture2D", new[] { ModelImport.SkinFolder.TrimEnd('/'), ModelImport.Folder + "props_outside/van_skins" }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !p.Contains("template")).OrderBy(p => p).Select(AssetDatabase.LoadAssetAtPath<Texture2D>).ToList();
            models.Graffiti = AssetDatabase.FindAssets("t:Texture2D", new[] { ModelImport.Folder + "graffiti" }).Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(p => p).Select(AssetDatabase.LoadAssetAtPath<Texture2D>).ToList();
            static IEnumerable<AnimationClip> Clips(string model) => AssetDatabase.LoadAllAssetsAtPath(ModelImport.Folder + "characters/" + model + ".fbx")
                .OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).OrderBy(c => c.name);
            models.BurglarClips = Clips("burglar").Concat(Clips("police_anims")).Concat(Clips("clipboard_anims")).ToList();
            models.KidClips = Clips("kid_boy").ToList();
            models.KrampusClips = Clips("krampus").ToList();
            models.DogClips = new[] { "dog_lab", "dog_terrier", "k9_shepherd" }.SelectMany(Clips).ToList();
            models.CritterClips = new[]
            {
                "cat", "rabbit", "squirrel", "chipmunk", "raccoon", "opossum", "skunk", "groundhog", "rat", "parrot", "parakeet", "songbird", "crow", "pigeon", "chicken", "toad", "turtle", "snake",
            }.SelectMany(Clips).ToList();
            // Its material has to be one that's saved, with this on, or a built game leaves out the shader for drawing hundreds at once.
            MakeMaterial("Grass", m => m.enableInstancing = true, "Prototype/Grass");
            var grass = AssetDatabase.LoadAssetAtPath<Material>(Root + "Resources/Prototype/Grass.mat");
            var palette = AssetDatabase.LoadAssetAtPath<Texture2D>(ModelImport.Folder + "palette.png");
            if (grass && grass.mainTexture != palette)
            {
                grass.mainTexture = palette;
                EditorUtility.SetDirty(grass);
                AssetDatabase.SaveAssetIfDirty(grass);
            }
            EditorUtility.SetDirty(models);
            AssetDatabase.SaveAssetIfDirty(models);

            ListSounds();

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)) return;
            // Made alongside whatever is open, so nobody's scene gets closed.
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var game = new GameObject("Prototype");
            game.AddComponent<Prototype>();
            SceneManager.MoveGameObjectToScene(game, scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorSceneManager.CloseScene(scene, true);
        }

        /// <summary>Lists the recorded sounds, if this copy of the project has them.</summary>
        static void ListSounds()
        {
            const string folder = "Assets/Sounds", path = Root + "Resources/Prototype/Sounds.asset";
            if (!AssetDatabase.IsValidFolder(folder)) return;
            var sounds = AssetDatabase.LoadAssetAtPath<SoundSet>(path);
            if (!sounds)
            {
                sounds = ScriptableObject.CreateInstance<SoundSet>();
                AssetDatabase.CreateAsset(sounds, path);
            }
            sounds.All = AssetDatabase.FindAssets("t:AudioClip", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(p => p).Select(AssetDatabase.LoadAssetAtPath<AudioClip>).ToList();
            EditorUtility.SetDirty(sounds);
            AssetDatabase.SaveAssetIfDirty(sounds);
        }

        static void MakeMaterial(string name, System.Action<Material> set, string shader = "Universal Render Pipeline/Lit")
        {
            string path = Root + "Resources/Prototype/" + name + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path)) return;
            var material = new Material(Shader.Find(shader));
            set(material);
            AssetDatabase.CreateAsset(material, path);
        }

        [MenuItem("While You Were Out/Build Prototype")]
        public static void Build()
        {
            SetUp();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = BuildPath,
                target = BuildTarget.StandaloneWindows64,
            });
            Debug.Log($"Prototype build: {report.summary.result}, {report.summary.totalErrors} errors");
        }
    }
}
