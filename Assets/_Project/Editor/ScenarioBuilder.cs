using FireDemo.Axe;
using FireDemo.Core;
using FireDemo.Fire;
using FireDemo.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Підключає вступ раунду до сцени: <see cref="ScenarioDirector"/> на [Game], локальні
    /// <see cref="ScenarioStage"/> (машини, огородження, вибух) і <see cref="CutsceneCamera"/>,
    /// частинки вибуху й диму біля точки вибуху, кіношні смуги й підказку пропуску в UI.
    /// Повторний виклик перебудовує все своє.
    /// </summary>
    public static class ScenarioBuilder
    {
        const string Root = "Assets/_Project";
        const string ConfigPath = Root + "/Settings/ScenarioConfig.asset";
        const string OverlayName = "Cutscene";

        public static void Attach(GameObject game, Transform level, GameContext context, FireSystem fire, StreetConfig street)
        {
            var config = AssetDatabase.LoadAssetAtPath<ScenarioConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<ScenarioConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            foreach (var c in game.GetComponents<CutsceneCamera>()) Object.DestroyImmediate(c);
            foreach (var c in game.GetComponents<ScenarioStage>()) Object.DestroyImmediate(c);
            foreach (var c in game.GetComponents<ScenarioPropHandoff>()) Object.DestroyImmediate(c);
            foreach (var c in game.GetComponents<ScenarioDirector>()) Object.DestroyImmediate(c);

            var explosion = level.Find(StreetLevelBuilder.ExplosionPointPath);
            var window = level.Find(StreetLevelBuilder.BlastWindowPathFor(street));

            var director = game.AddComponent<ScenarioDirector>();
            Set(director, so =>
            {
                so.FindProperty("_config").objectReferenceValue = config;
                so.FindProperty("_context").objectReferenceValue = context;
                so.FindProperty("_fire").objectReferenceValue = fire;
                so.FindProperty("_explosionPoint").objectReferenceValue = explosion;
                so.FindProperty("_blastWindow").objectReferenceValue = window != null ? window.GetComponent<Breakable>() : null;
            });
            if (window == null) Debug.LogWarning("[Setup] Blast window not found");

            var (blast, smoke) = BuildExplosionVfx(explosion);
            var stage = game.AddComponent<ScenarioStage>();
            var vehicles = new Object[StreetLevelBuilder.VehiclePaths.Length];
            for (int i = 0; i < vehicles.Length; i++) vehicles[i] = level.Find(StreetLevelBuilder.VehiclePaths[i]);
            var barriersGroup = level.Find(StreetLevelBuilder.BarriersName);
            var barriers = new Object[barriersGroup.childCount];
            for (int i = 0; i < barriers.Length; i++) barriers[i] = barriersGroup.GetChild(i);
            Set(stage, so =>
            {
                so.FindProperty("_director").objectReferenceValue = director;
                SetArray(so.FindProperty("_vehicles"), vehicles);
                SetArray(so.FindProperty("_barriers"), barriers);
                so.FindProperty("_blast").objectReferenceValue = blast;
                so.FindProperty("_smoke").objectReferenceValue = smoke;
            });

            // Після катсцени огородження й конуси стають фізичними (префаби WorldPropBuilder).
            var handoff = game.AddComponent<ScenarioPropHandoff>();
            Set(handoff, so =>
            {
                so.FindProperty("_director").objectReferenceValue = director;
                var entries = so.FindProperty("_entries");
                entries.arraySize = 0;
                foreach (Transform barrier in barriersGroup)
                {
                    string key = barrier.name == "Cone" ? "cone" : "Sawhorse";
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/_Project/Prefabs/Props/World/{key}.prefab");
                    if (prefab == null) continue;
                    var entry = entries.GetArrayElementAtIndex(entries.arraySize++);
                    entry.FindPropertyRelative("Prefab").objectReferenceValue = prefab.GetComponent<Unity.Netcode.NetworkObject>();
                    entry.FindPropertyRelative("Point").objectReferenceValue = barrier;
                }
            });

            var (top, bottom, hint) = BuildOverlay();
            var camera = game.AddComponent<CutsceneCamera>();
            var cutscene = level.Find(StreetLevelBuilder.CutsceneName);
            Set(camera, so =>
            {
                so.FindProperty("_director").objectReferenceValue = director;
                so.FindProperty("_context").objectReferenceValue = context;
                so.FindProperty("_barTop").objectReferenceValue = top;
                so.FindProperty("_barBottom").objectReferenceValue = bottom;
                so.FindProperty("_skipHint").objectReferenceValue = hint;
                var shots = so.FindProperty("_shots");
                shots.arraySize = config.ShotDurations.Length;
                for (int i = 0; i < shots.arraySize; i++)
                {
                    var shot = shots.GetArrayElementAtIndex(i);
                    shot.FindPropertyRelative("From").objectReferenceValue = FindDeep(level, $"Shot{i}_From");
                    shot.FindPropertyRelative("To").objectReferenceValue = FindDeep(level, $"Shot{i}_To");
                    shot.FindPropertyRelative("LookAt").objectReferenceValue = FindDeep(level, $"Shot{i}_LookAt");
                }
            });
            if (cutscene == null) Debug.LogWarning("[Setup] Cutscene points not found");
        }

        // Точки LookAt можуть бути дітьми рухомих об'єктів (машина), тож шукаємо по всьому рівню.
        static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t;
            }
            return null;
        }

        // ---------- Частинки ----------

        /// <summary>
        /// Біля точки вибуху: Blast (вогняна куля + уламки + клуб диму, одноразово) і Smoke (стовп диму з вікна, зациклений).
        /// Матеріали — наявні FireFlame/FireSmoke.
        /// </summary>
        static (ParticleSystem blast, ParticleSystem smoke) BuildExplosionVfx(Transform point)
        {
            foreach (var name in new[] { "Blast", "WindowSmoke" })
            {
                var old = point.Find(name);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            var flameMat = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/FireFlame.mat");
            var smokeMat = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/FireSmoke.mat");
            var debrisMat = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/Greybox_Dark.mat");

            // Вогняна куля: швидкий спалах назовні (forward точки — від стіни).
            var blast = System(point, "Blast", flameMat, loop: false);
            Configure(blast, lifetime: (0.5f, 1.1f), speed: (4f, 9f), size: (1.2f, 2.6f), max: 60,
                color: (new Color(1f, 0.85f, 0.4f), new Color(1f, 0.35f, 0.05f)), gravity: -0.2f);
            Burst(blast, 50);
            Cone(blast, 45f, 0.6f);
            Grow(blast, 0.6f, 2f);

            // Уламки: темні кубики летять по дузі й падають.
            var debris = System(blast.transform, "Debris", debrisMat, loop: false);
            Configure(debris, lifetime: (2f, 3f), speed: (6f, 12f), size: (0.1f, 0.3f), max: 40,
                color: (Color.white, Color.white), gravity: 1f);
            Burst(debris, 35);
            Cone(debris, 50f, 0.5f);
            var debrisRenderer = debris.GetComponent<ParticleSystemRenderer>();
            debrisRenderer.renderMode = ParticleSystemRenderMode.Mesh;
            debrisRenderer.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var rotation = debris.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-6f, 6f);

            // Клуб диму після спалаху.
            var puff = System(blast.transform, "Puff", smokeMat, loop: false);
            Configure(puff, lifetime: (3f, 5f), speed: (1.5f, 3.5f), size: (2f, 4f), max: 30,
                color: (new Color(0.2f, 0.2f, 0.2f, 0.8f), new Color(0.35f, 0.33f, 0.3f, 0.7f)), gravity: -0.05f);
            Burst(puff, 24);
            Cone(puff, 35f, 0.8f);
            Grow(puff, 1f, 2.5f);

            // Стовп диму з вікна, поки йде раунд.
            var smoke = System(point, "WindowSmoke", smokeMat, loop: true);
            Configure(smoke, lifetime: (5f, 7f), speed: (1.2f, 2f), size: (1.5f, 2.5f), max: 50,
                color: (new Color(0.15f, 0.15f, 0.15f, 0.7f), new Color(0.3f, 0.3f, 0.3f, 0.6f)), gravity: -0.12f);
            var emission = smoke.emission;
            emission.rateOverTime = 7f;
            Cone(smoke, 15f, 0.5f);
            Grow(smoke, 1f, 3.5f);
            return (blast, smoke);
        }

        static ParticleSystem System(Transform parent, string name, Material material, bool loop)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = loop;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }

        static void Configure(ParticleSystem ps, (float, float) lifetime, (float, float) speed, (float, float) size, int max,
            (Color, Color) color, float gravity)
        {
            var main = ps.main;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.Item1, lifetime.Item2);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.Item1, speed.Item2);
            main.startSize = new ParticleSystem.MinMaxCurve(size.Item1, size.Item2);
            main.startColor = new ParticleSystem.MinMaxGradient(color.Item1, color.Item2);
            main.gravityModifier = gravity;
            main.maxParticles = max;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0f, 1f) });
            col.color = gradient;
        }

        static void Burst(ParticleSystem ps, int count)
        {
            var emission = ps.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
        }

        // Конус уздовж forward точки (назовні від стіни).
        static void Cone(ParticleSystem ps, float angle, float radius)
        {
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = angle;
            shape.radius = radius;
        }

        static void Grow(ParticleSystem ps, float from, float to)
        {
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, from, 1f, to));
        }

        // ---------- UI ----------

        /// <summary>Чорні смуги згори/знизу (висота 0 — сховані) і підказка пропуску — у Canvas "UI".</summary>
        static (RectTransform top, RectTransform bottom, Text hint) BuildOverlay()
        {
            var canvas = GameObject.Find("UI");
            if (canvas == null)
            {
                Debug.LogWarning("[Setup] UI canvas not found — cutscene overlay skipped");
                return (null, null, null);
            }
            var old = canvas.transform.Find(OverlayName);
            if (old != null) Object.DestroyImmediate(old.gameObject);

            var root = new GameObject(OverlayName, typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(canvas.transform, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            // Над HUD, під меню: одразу після HUD.
            var hud = canvas.transform.Find("HUD");
            if (hud != null) root.SetSiblingIndex(hud.GetSiblingIndex() + 1);

            RectTransform Bar(string name, float y)
            {
                var bar = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
                bar.SetParent(root, false);
                bar.anchorMin = new Vector2(0f, y);
                bar.anchorMax = new Vector2(1f, y);
                bar.pivot = new Vector2(0.5f, y);
                bar.sizeDelta = Vector2.zero;
                var image = bar.GetComponent<Image>();
                image.color = Color.black;
                image.raycastTarget = false;
                return bar;
            }

            var top = Bar("BarTop", 1f);
            var bottom = Bar("BarBottom", 0f);

            var hintGo = new GameObject("SkipHint", typeof(RectTransform), typeof(Text), typeof(Outline));
            var hintRect = hintGo.GetComponent<RectTransform>();
            hintRect.SetParent(root, false);
            hintRect.anchorMin = hintRect.anchorMax = hintRect.pivot = new Vector2(1f, 0f);
            hintRect.anchoredPosition = new Vector2(-30f, 30f);
            hintRect.sizeDelta = new Vector2(600f, 50f);
            var hint = hintGo.GetComponent<Text>();
            hint.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            hint.fontSize = 26;
            hint.alignment = TextAnchor.LowerRight;
            hint.color = new Color(1f, 1f, 1f, 0.8f);
            hint.text = "Пробіл — пропустити";
            hint.raycastTarget = false;
            hintGo.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            hintGo.SetActive(false);
            return (top, bottom, hint);
        }

        // ---------- Утиліти ----------

        static void SetArray(SerializedProperty property, Object[] values)
        {
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        static void Set(Object target, System.Action<SerializedObject> apply)
        {
            var so = new SerializedObject(target);
            apply(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
