using FireDemo.Avatar;
using FireDemo.Core;
using FireDemo.Electric;
using FireDemo.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Екранні ефекти стану гравця й дуги струму: конфіг, матеріал дуг, <see cref="ShockArcs"/> на префабі
    /// гравця, <see cref="ScreenEffectsDriver"/> з блискавками на канві UI. Потребує Volume ефектів
    /// (<see cref="GraphicsSetup"/>) — створює його сам. Ідемпотентно.
    /// </summary>
    public static class ScreenEffectsBuilder
    {
        const string Root = "Assets/_Project";
        const string ConfigPath = Root + "/Settings/ScreenEffectsConfig.asset";
        const string PlayerPrefabPath = Root + "/Prefabs/Player.prefab";
        const string ObjectName = "ScreenEffects";

        [MenuItem("FireDemo/Graphics/Setup Screen Effects")]
        public static void Build()
        {
            var config = AssetDatabase.LoadAssetAtPath<ScreenEffectsConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<ScreenEffectsConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            // HDR-колір дуг — світиться через bloom.
            var arcMaterial = FireVfxBuilder.ParticleMaterial("ShockArc", null, new Color(1.6f, 2.4f, 4f, 1f), additive: true);
            SetupPlayer(arcMaterial);

            GraphicsSetup.SetupPostProcessing();
            if (!SetupScene(config)) return;
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkAllScenesDirty();
            Debug.Log("[Gfx] Screen effects configured");
        }

        static void SetupPlayer(Material arcMaterial)
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                var arcs = root.GetComponent<ShockArcs>();
                if (arcs == null) arcs = root.AddComponent<ShockArcs>();
                var so = new SerializedObject(arcs);
                so.FindProperty("_material").objectReferenceValue = arcMaterial;
                var avatar = root.GetComponent<PlayerAvatar>();
                if (avatar != null)
                {
                    var aso = new SerializedObject(avatar);
                    var hands = so.FindProperty("_firstPersonAnchors");
                    hands.arraySize = 2;
                    hands.GetArrayElementAtIndex(0).objectReferenceValue = aso.FindProperty("_handLeft").objectReferenceValue;
                    hands.GetArrayElementAtIndex(1).objectReferenceValue = aso.FindProperty("_handRight").objectReferenceValue;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static bool SetupScene(ScreenEffectsConfig config)
        {
            var canvas = GameObject.Find("UI");
            var context = Object.FindAnyObjectByType<GameContext>();
            var volumeGo = GameObject.Find(GraphicsSetup.EffectsVolumeName);
            if (canvas == null || context == null || volumeGo == null)
            {
                Debug.LogError("[Gfx] Screen effects: UI canvas, GameContext or effects Volume not found in the scene");
                return false;
            }

            var existing = canvas.transform.Find(ObjectName);
            var go = existing != null ? existing.gameObject : new GameObject(ObjectName, typeof(RectTransform));
            go.transform.SetParent(canvas.transform, false);
            // Під HUD і меню: блискавки не закривають підказки.
            go.transform.SetAsFirstSibling();
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;

            var lightning = go.GetComponent<LightningGraphic>();
            if (lightning == null) lightning = go.AddComponent<LightningGraphic>();
            lightning.raycastTarget = false;

            // Полум'я — окремий дочірній об'єкт (один Graphic на GameObject).
            var flamesTransform = go.transform.Find("Flames");
            var flamesGo = flamesTransform != null ? flamesTransform.gameObject : new GameObject("Flames", typeof(RectTransform));
            flamesGo.transform.SetParent(go.transform, false);
            var flamesRect = (RectTransform)flamesGo.transform;
            flamesRect.anchorMin = Vector2.zero;
            flamesRect.anchorMax = Vector2.one;
            flamesRect.offsetMin = flamesRect.offsetMax = Vector2.zero;
            var flames = flamesGo.GetComponent<FlameOverlayGraphic>();
            if (flames == null) flames = flamesGo.AddComponent<FlameOverlayGraphic>();
            flames.raycastTarget = false;
            var driver = go.GetComponent<ScreenEffectsDriver>();
            if (driver == null) driver = go.AddComponent<ScreenEffectsDriver>();
            var so = new SerializedObject(driver);
            so.FindProperty("_context").objectReferenceValue = context;
            so.FindProperty("_config").objectReferenceValue = config;
            so.FindProperty("_volume").objectReferenceValue = volumeGo.GetComponent<Volume>();
            so.FindProperty("_lightning").objectReferenceValue = lightning;
            so.FindProperty("_flames").objectReferenceValue = flames;
            so.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }
    }
}
