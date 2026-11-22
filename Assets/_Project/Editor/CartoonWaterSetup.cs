using FireDemo.Extinguish;
using FireDemo.Hose;
using FireDemo.Water;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Разова міграція на мультяшну воду й піну (2026-11-22): перебудувати вигляд води (матеріали, частинки,
    /// [Game]/Foam), виставити нові числа в наявних конфігах (білдери їх не перезаписують) і зробити
    /// з порошкового вогнегасника пінний. Ідемпотентно — можна запускати повторно.
    /// </summary>
    public static class CartoonWaterSetup
    {
        const string Root = "Assets/_Project";

        [MenuItem("FireDemo/Setup/Apply Cartoon Water And Foam")]
        public static void Apply()
        {
            WaterVfxBuilder.RebuildInScene();
            SprayConfigBuilder.LoadOrCreate();
            TuneConfigs();
            ConvertPowderExtinguisher();
            AddWaterSliders();
            AssetDatabase.SaveAssets();
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.IsValid()) EditorSceneManager.SaveScene(scene);
            Debug.Log("[Setup] Cartoon water and foam applied");
        }

        // Більше води: товстіші й ширші калюжі, більші краплі; струмені шланга й гідранта щедріші.
        static void TuneConfigs()
        {
            Edit<WaterVfxConfig>(Root + "/Settings/WaterVfxConfig.asset", c =>
            {
                // Заміряно: калюжа з частинок 0.08 л при ядрі 0.5 м має ~1.5–2 л/м² у тілі.
                c.SurfaceRestThickness = 1.6f;
                c.SurfaceBulge = 0.9f;
                // Великі мультяшні краплі в польоті.
                // Великі краплі в польоті: 0.08 л — ~0.25 м.
                c.DropletSize = 0.2f;
                c.DropletMaxSize = 0.5f;
                // Поверхня ширша за хмару частинок — калюжа на вигляд більша.
                c.SurfaceSpacing = 0.1f;
                c.SurfaceRadius = 0.5f;
                c.SurfaceRate = 30f;
                c.SpotMinSize = 0.18f;
                c.SpotMaxSize = 0.7f;
            });
            // Фізика — частинка 0.08 л (гіпервеликі 1 л робили воду на підлозі «не фізичною» — відхилено).
            Edit<FluidConfig>(Root + "/Settings/FluidConfig.asset", c =>
            {
                c.ParticleVolume = 0.08f;
                c.InteractionRadius = 0.4f;
                c.CollisionRadius = 0.05f;
                c.RestDensity = 1.6f;
                c.Stiffness = 12f;
                c.NearStiffness = 30f;
                c.ViscosityLinear = 0.3f;
                c.ViscosityQuadratic = 0.2f;
                c.Friction = 2.5f;
                // Простіше й дешевше: крок 20 Гц (як і в PuddleConfig), ліміт частинок — повзунок «вода на карті».
                c.MaxSubstep = 0.05f;
                c.MaxSubsteps = 2;
                c.MaxParticles = 3750; // 300 л — верх повзунка
            });
            Edit<FluidConfig>(Root + "/Settings/FoamFluidConfig.asset", c =>
            {
                c.MaxSubstep = 0.05f;
                c.MaxSubsteps = 2;
                c.ParticleVolume = 0.12f;
                c.MaxParticles = 2500; // 300 л
                c.InteractionRadius = 0.42f;
                c.CollisionRadius = 0.05f;
                c.Stiffness = 6f;
                c.NearStiffness = 20f;
            });
            Edit<PuddleConfig>(Root + "/Settings/PuddleConfig.asset", c =>
            {
                c.SimulationStep = 0.05f;
                c.WaterReach = 0.3f;
                c.FireReach = 0.45f;
                c.PlayerPushRadius = 0.5f;
            });
            Edit<PuddleConfig>(Root + "/Settings/FoamPuddleConfig.asset", c =>
            {
                c.SimulationStep = 0.05f;
                c.WaterReach = 0.35f;
                c.FireReach = 0.5f;
                c.PlayerPushRadius = 0.5f;
            });
            // Води вдвічі більше з кожного джерела.
            Edit<FireDemo.Extinguish.BucketConfig>(Root + "/Settings/BucketConfig.asset", c => c.WaterVolume = 4f);
            Edit<HoseConfig>(Root + "/Settings/HoseConfig.asset", c =>
            {
                c.WaterPerSecond = 4f;
                c.StreamSpeed = 17f;
                c.GeyserWaterPerSecond = 6f;
                c.GeyserSplashRadius = 2.5f;
                c.GeyserLaunchSpeed = 12f;
                c.OutletWaterPerSecond = 4f;
                c.OutletStreamSpeed = 17f;
            });
            Edit<WaterVfxConfig>(Root + "/Settings/FoamVfxConfig.asset", c =>
            {
                c.SurfaceSpacing = 0.1f;
                c.SurfaceRadius = 0.5f;
                c.SurfaceRate = 30f;
                c.DropletSize = 0.2f;
                c.DropletMaxSize = 0.5f;
            });
            Edit<SprayConfig>(Root + "/Settings/SprayerConfig.asset", c =>
            {
                c.StreamSpeed = 5f;
                c.WaterPerSecond = 0.15f;
            });
            Edit<SprayConfig>(Root + "/Settings/WaterExtinguisherConfig.asset", c =>
            {
                c.StreamSpeed = 12f;
                c.WaterPerSecond = 1.6f;
            });
            Edit<SprayConfig>(Root + "/Settings/PowderExtinguisherConfig.asset", c =>
            {
                c.WaterPerSecond = 0f;
                c.FoamPerSecond = 2.4f;
                c.StreamSpeed = 10f;
                c.StreamSpread = 0.6f;
                c.ConductsElectricity = false;
            });
        }

        // Префаб лишається з назвою PowderExtinguisher (точки спавну, сцена), змінюються ім'я в грі й частинки.
        static void ConvertPowderExtinguisher()
        {
            const string path = Root + "/Prefabs/Props/PowderExtinguisher.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
            {
                Debug.LogWarning($"[Setup] {path} not found");
                return;
            }
            WaterVfxBuilder.EditPrefab(path, root =>
            {
                // Ім'я в підказках — у PickupItem і CarryableBody.
                foreach (var carry in root.GetComponents<MonoBehaviour>())
                {
                    var so = new SerializedObject(carry);
                    var name = so.FindProperty("_displayName");
                    if (name == null || name.propertyType != SerializedPropertyType.String) continue;
                    if (name.stringValue == "powder extinguisher") SetString(carry, "_displayName", "foam extinguisher");
                }

                var tool = root.GetComponent<SprayTool>();
                if (tool == null) return;
                var toolSo = new SerializedObject(tool);
                var old = toolSo.FindProperty("_particles").objectReferenceValue as ParticleSystem;
                if (old != null && old.name == SprayVfxBuilder.Foam.name) return;
                var position = old != null ? old.transform.localPosition : new Vector3(0f, 0.2f, 0.15f);
                if (old != null) Object.DestroyImmediate(old.gameObject, true);
                var particles = (ParticleSystem)PrefabUtility.InstantiatePrefab(SprayVfxBuilder.Foam, root.transform);
                particles.transform.localPosition = position;
                particles.transform.localRotation = Quaternion.identity;
                toolSo.FindProperty("_particles").objectReferenceValue = particles;
                toolSo.ApplyModifiedPropertiesWithoutUndo();
            });
        }

        // Повзунок «Вода на карті» на сторінках налаштувань у сцені — копія рядка гучності одразу під ним
        // (повна перебудова меню не потрібна). Повторний запуск лише оновлює посилання.
        static void AddWaterSliders()
        {
            foreach (var panel in Object.FindObjectsByType<FireDemo.UI.SettingsPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var page = panel.transform;
                var row = page.Find("Water");
                if (row == null)
                {
                    var volume = page.Find("Volume");
                    if (volume == null) continue;
                    row = Object.Instantiate(volume.gameObject, page).transform;
                    row.name = "Water";
                    row.SetSiblingIndex(volume.GetSiblingIndex() + 1);
                    foreach (var text in row.GetComponentsInChildren<UnityEngine.UI.Text>(true))
                    {
                        if (text.text == "Гучність") text.text = "Вода на карті (хост)";
                    }
                }
                var slider = row.GetComponentInChildren<UnityEngine.UI.Slider>(true);
                UnityEngine.UI.Text value = null;
                foreach (var text in row.GetComponentsInChildren<UnityEngine.UI.Text>(true))
                {
                    if (text.text != "Вода на карті (хост)") value = text;
                }
                var so = new SerializedObject(panel);
                so.FindProperty("_water").objectReferenceValue = slider;
                so.FindProperty("_waterValue").objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(panel);
                Debug.Log($"[Setup] Water slider on {panel.name}");
            }
        }

        static void SetString(Object target, string field, string value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Edit<T>(string path, System.Action<T> edit) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                Debug.LogWarning($"[Setup] {path} not found");
                return;
            }
            edit(asset);
            EditorUtility.SetDirty(asset);
        }
    }
}
