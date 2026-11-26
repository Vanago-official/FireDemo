using FireDemo.Core;
using FireDemo.Fire;
using FireDemo.Visuals;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using SettingsService = FireDemo.Core.SettingsService;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Ставить на <c>[Network]</c> <see cref="GraphicsApplier"/> (налаштування графіки й пресети) і створює
    /// <see cref="GraphicsConfig"/>, якщо його ще немає. Викликає <see cref="MainMenuBuilder"/>.
    /// </summary>
    public static class GraphicsOptionsSetup
    {
        const string ConfigPath = "Assets/_Project/Settings/GraphicsConfig.asset";

        public static void Wire(GameObject network, SettingsService settings, GameContext context)
        {
            var applier = network.GetComponent<GraphicsApplier>();
            if (applier == null) applier = network.AddComponent<GraphicsApplier>();
            var so = new SerializedObject(applier);
            so.FindProperty("_settings").objectReferenceValue = settings;
            so.FindProperty("_context").objectReferenceValue = context;
            so.FindProperty("_config").objectReferenceValue = LoadOrCreateConfig();
            so.FindProperty("_sun").objectReferenceValue =
                RenderSettings.sun != null ? RenderSettings.sun : GameObject.Find("Directional Light")?.GetComponent<Light>();
            var look = GameObject.Find(GraphicsSetup.LookVolumeName);
            so.FindProperty("_look").objectReferenceValue = look != null ? look.GetComponent<Volume>() : null;
            so.FindProperty("_renderer").objectReferenceValue = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(GraphicsSetup.RendererPath);
            so.FindProperty("_fireEmitters").objectReferenceValue = Object.FindFirstObjectByType<FireEmitters>(FindObjectsInactive.Include);
            so.ApplyModifiedPropertiesWithoutUndo();
            foreach (var field in new[] { "_config", "_sun", "_look", "_renderer", "_fireEmitters" })
                if (so.FindProperty(field).objectReferenceValue == null)
                    Debug.LogWarning($"[Gfx] GraphicsApplier.{field} not found");
        }

        static GraphicsConfig LoadOrCreateConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<GraphicsConfig>(ConfigPath);
            if (config != null) return config;
            config = ScriptableObject.CreateInstance<GraphicsConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
            AssetDatabase.SaveAssets();
            return config;
        }
    }
}
