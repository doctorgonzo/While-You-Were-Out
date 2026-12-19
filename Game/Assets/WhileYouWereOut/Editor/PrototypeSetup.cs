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
        [MenuItem("While You Were Out/Play Prototype", priority = 0)]
        public static void Play() => Play("");

        [MenuItem("While You Were Out/Watch a Test Robbery", priority = 1)]
        public static void Watch() => Play("full");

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
            MakeMaterial("Glass", m =>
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
            });

            const string modelsPath = Root + "Resources/Prototype/Models.asset";
            var models = AssetDatabase.LoadAssetAtPath<ModelSet>(modelsPath);
            if (!models)
            {
                models = ScriptableObject.CreateInstance<ModelSet>();
                AssetDatabase.CreateAsset(models, modelsPath);
            }
            models.floor = Find("floor_plain");
            models.wall = Find("wall_plain");
            models.post = Find("post_corner");
            models.doorway = Find("doorway_plain");
            models.window = Find("wall_window");
            models.windowBroken = Find("wall_window_broken");
            models.roof = Find("roof_flat");
            EditorUtility.SetDirty(models);
            AssetDatabase.SaveAssetIfDirty(models);

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)) return;
            // Made alongside whatever is open, so nobody's scene gets closed.
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var game = new GameObject("Prototype");
            game.AddComponent<Prototype>();
            SceneManager.MoveGameObjectToScene(game, scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorSceneManager.CloseScene(scene, true);
        }

        static GameObject Find(string name)
        {
            foreach (var guid in AssetDatabase.FindAssets(name + " t:Model"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(path) == name)
                    return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
            return null;
        }

        static void MakeMaterial(string name, System.Action<Material> set)
        {
            string path = Root + "Resources/Prototype/" + name + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path)) return;
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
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
