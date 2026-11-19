using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace FireDemo.EditorTools
{
    // One-off batch setup: URP pipeline asset, Input System handler, folder layout.
    public static class ConfigureProject
    {
        const string Root = "Assets/_Project";
        static readonly string[] Folders =
        {
            "Scripts/Player", "Scripts/Hose", "Scripts/Fire", "Scripts/Water", "Scripts/Core",
            "Prefabs", "Scenes", "Materials", "VFX", "Audio", "Settings",
            "Tests/EditMode", "Tests/PlayMode",
        };

        public static void Run()
        {
            foreach (var f in Folders) Directory.CreateDirectory(Path.Combine(Root, f));
            AssetDatabase.Refresh();

            // URP: pipeline asset + forward renderer, assigned to Graphics and all quality levels.
            const string rpPath = Root + "/Settings/URP_Pipeline.asset";
            var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(rpPath);
            if (rp == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, Root + "/Settings/URP_Renderer.asset");
                rp = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(rp, rpPath);
            }
            GraphicsSettings.defaultRenderPipeline = rp;
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = rp;
            }

            // Input System only (0 = old, 1 = new, 2 = both).
            var ps = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0];
            var so = new SerializedObject(ps);
            var handler = so.FindProperty("activeInputHandler");
            if (handler != null) { handler.intValue = 1; so.ApplyModifiedProperties(); }

            // Empty main scene with camera + light.
            const string scenePath = Root + "/Scenes/Main.unity";
            if (!File.Exists(scenePath))
            {
                var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                    UnityEditor.SceneManagement.NewSceneSetup.DefaultGameObjects);
                UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, scenePath);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(scenePath, true) };

            AssetDatabase.SaveAssets();
            Debug.Log("[ConfigureProject] done");
            EditorApplication.Exit(0);
        }
    }
}
