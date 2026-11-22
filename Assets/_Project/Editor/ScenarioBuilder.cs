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
    /// <see cref="ScenarioStage"/> (машини, огородження, вибух), <see cref="CutsceneCamera"/>,
    /// шахед (<see cref="ShahedDrone"/>), світло вибуху (<see cref="ExplosionFlash"/>),
    /// частинки вибуху й диму біля точки вибуху, кіношні смуги, спалах і підказку пропуску в UI.
    /// Повторний виклик перебудовує все своє.
    /// </summary>
    public static class ScenarioBuilder
    {
        const string Root = "Assets/_Project";
        const string ConfigPath = Root + "/Settings/ScenarioConfig.asset";
        const string OverlayName = "Cutscene";
        const string ShahedName = "Shahed";

        public static void Attach(GameObject game, Transform level, GameContext context, FireSystem fire, StreetConfig street)
        {
            var config = AssetDatabase.LoadAssetAtPath<ScenarioConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<ScenarioConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            foreach (var c in game.GetComponents<ExplosionFlash>()) Object.DestroyImmediate(c);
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

            var (top, bottom, hint, screenFlash) = BuildOverlay();

            BuildShahed(level, director);
            var (blastLight, boom) = BuildBlastLightAndSound(explosion);
            var flash = game.AddComponent<ExplosionFlash>();
            Set(flash, so =>
            {
                so.FindProperty("_director").objectReferenceValue = director;
                so.FindProperty("_light").objectReferenceValue = blastLight;
                so.FindProperty("_screen").objectReferenceValue = screenFlash;
                so.FindProperty("_boom").objectReferenceValue = boom;
            });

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
        /// Біля точки вибуху: Blast (одноразово: ядро-спалах, вогняна куля, ударна хвиля, клуби вогню, іскри, скло,
        /// уламки, жарини, гриб диму) і Smoke (стовп диму з вікна, зациклений). Матеріали — наявні з VFX/.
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

            var sparksMat = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/Sparks.mat");
            var emberMat = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/FireEmber.mat");
            var glassMat = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/Spray.mat");

            // Вогняна куля: великий спалах назовні (forward точки — від стіни).
            var blast = System(point, "Blast", flameMat, loop: false);
            Configure(blast, lifetime: (0.7f, 1.6f), speed: (5f, 14f), size: (2.5f, 5f), max: 120,
                color: (new Color(1f, 0.85f, 0.4f), new Color(1f, 0.35f, 0.05f)), gravity: -0.25f);
            Burst(blast, 90);
            Cone(blast, 55f, 0.8f);
            Grow(blast, 0.6f, 2.4f);

            // Ядро: сліпучий білий спалах у першу мить.
            var core = System(blast.transform, "Core", flameMat, loop: false);
            Configure(core, lifetime: (0.18f, 0.3f), speed: (0f, 0.5f), size: (9f, 12f), max: 4,
                color: (new Color(1f, 1f, 0.9f), new Color(1f, 0.95f, 0.7f)), gravity: 0f);
            Burst(core, 3);
            Cone(core, 0f, 0.1f);
            Grow(core, 0.5f, 1.5f);

            // Ударна хвиля: напівпрозора куля, що швидко роздувається.
            var wave = System(blast.transform, "Shockwave", glassMat, loop: false);
            Configure(wave, lifetime: (0.4f, 0.45f), speed: (0f, 0f), size: (2f, 2f), max: 2,
                color: (new Color(1f, 0.9f, 0.75f, 0.45f), new Color(1f, 0.9f, 0.75f, 0.45f)), gravity: 0f);
            Burst(wave, 1);
            Cone(wave, 0f, 0.1f);
            Grow(wave, 0.5f, 8f);

            // Вогонь, що клубочиться: кілька хвиль із запізненням, піднімається вгору.
            var rolling = System(blast.transform, "Rolling", flameMat, loop: false);
            Configure(rolling, lifetime: (1.2f, 2.2f), speed: (2f, 6f), size: (3f, 6f), max: 90,
                color: (new Color(1f, 0.55f, 0.1f), new Color(0.9f, 0.2f, 0.03f)), gravity: -0.4f);
            var rollingEmission = rolling.emission;
            rollingEmission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.12f, (short)25),
                new ParticleSystem.Burst(0.3f, (short)25),
                new ParticleSystem.Burst(0.5f, (short)20),
            });
            Cone(rolling, 40f, 1.2f);
            Grow(rolling, 0.7f, 2f);

            // Іскри: розтягнуті смужки, летять далеко й падають.
            var sparks = System(blast.transform, "Sparks", sparksMat, loop: false);
            Configure(sparks, lifetime: (0.8f, 1.8f), speed: (15f, 32f), size: (0.08f, 0.18f), max: 200,
                color: (new Color(1f, 0.95f, 0.6f), new Color(1f, 0.55f, 0.1f)), gravity: 1.2f);
            Burst(sparks, 160);
            Cone(sparks, 70f, 0.5f);
            var sparksRenderer = sparks.GetComponent<ParticleSystemRenderer>();
            sparksRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            sparksRenderer.velocityScale = 0.06f;
            sparksRenderer.lengthScale = 2f;

            // Скло вікна: блакитні скалки.
            var glass = System(blast.transform, "Glass", glassMat, loop: false);
            Configure(glass, lifetime: (1.5f, 2.5f), speed: (8f, 16f), size: (0.08f, 0.2f), max: 80,
                color: (new Color(0.75f, 0.92f, 1f, 0.9f), new Color(0.9f, 1f, 1f, 0.9f)), gravity: 1f);
            Burst(glass, 70);
            Cone(glass, 45f, 0.6f);

            // Уламки: темні кубики летять по дузі й падають.
            var debris = System(blast.transform, "Debris", debrisMat, loop: false);
            Configure(debris, lifetime: (2f, 3.5f), speed: (6f, 14f), size: (0.1f, 0.35f), max: 60,
                color: (Color.white, Color.white), gravity: 1f);
            Burst(debris, 50);
            Cone(debris, 55f, 0.6f);
            var debrisRenderer = debris.GetComponent<ParticleSystemRenderer>();
            debrisRenderer.renderMode = ParticleSystemRenderMode.Mesh;
            debrisRenderer.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var rotation = debris.rotationOverLifetime;
            rotation.enabled = true;
            rotation.z = new ParticleSystem.MinMaxCurve(-6f, 6f);

            // Жарини: повільно осідають на вулицю.
            var embers = System(blast.transform, "Embers", emberMat, loop: false);
            Configure(embers, lifetime: (4f, 7f), speed: (3f, 8f), size: (0.06f, 0.14f), max: 120,
                color: (new Color(1f, 0.7f, 0.2f), new Color(1f, 0.3f, 0.05f)), gravity: 0.12f);
            Burst(embers, 100);
            Cone(embers, 65f, 1f);
            var noise = embers.noise;
            noise.enabled = true;
            noise.strength = 1.2f;
            noise.frequency = 0.4f;

            // Гриб диму після спалаху: великий, піднімається.
            var puff = System(blast.transform, "Puff", smokeMat, loop: false);
            Configure(puff, lifetime: (6f, 9f), speed: (2f, 5f), size: (4f, 8f), max: 60,
                color: (new Color(0.18f, 0.16f, 0.15f, 0.85f), new Color(0.35f, 0.3f, 0.27f, 0.75f)), gravity: -0.15f);
            Burst(puff, 45);
            Cone(puff, 40f, 1f);
            Grow(puff, 1f, 3f);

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

        // ---------- Шахед і світло вибуху ----------

        /// <summary>
        /// Low-poly шахед з примітивів (forward — ніс): фюзеляж, трикутне крило з двох частин на бік,
        /// кілі на кінцях крил, штовхальний гвинт ззаду. Без колайдерів. Гудіння — AudioSource; кліп ставить AudioBuilder.
        /// </summary>
        static void BuildShahed(Transform level, ScenarioDirector director)
        {
            var old = level.Find(ShahedName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var body = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/Greybox_Dark.mat");

            var root = new GameObject(ShahedName).transform;
            root.SetParent(level, false);
            root.position = new Vector3(0f, -50f, 0f);

            Transform Part(string name, PrimitiveType type, Vector3 position, Vector3 scale, Vector3 euler, Transform parent = null)
            {
                var go = GameObject.CreatePrimitive(type);
                go.name = name;
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(parent != null ? parent : root, false);
                go.transform.localPosition = position;
                go.transform.localEulerAngles = euler;
                go.transform.localScale = scale;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = body;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                return go.transform;
            }

            Part("Fuselage", PrimitiveType.Cylinder, new Vector3(0f, 0f, -0.1f), new Vector3(0.34f, 1.45f, 0.34f), new Vector3(90f, 0f, 0f));
            Part("Nose", PrimitiveType.Sphere, new Vector3(0f, 0f, 1.35f), new Vector3(0.34f, 0.34f, 0.6f), Vector3.zero);
            foreach (float side in new[] { -1f, 1f })
            {
                string s = side < 0f ? "L" : "R";
                Part($"WingInner{s}", PrimitiveType.Cube, new Vector3(side * 0.6f, 0f, -0.55f), new Vector3(0.95f, 0.05f, 1.9f), new Vector3(0f, side * 18f, 0f));
                Part($"WingOuter{s}", PrimitiveType.Cube, new Vector3(side * 1.2f, 0f, -1.05f), new Vector3(0.7f, 0.05f, 0.95f), new Vector3(0f, side * 30f, 0f));
                Part($"Fin{s}", PrimitiveType.Cube, new Vector3(side * 1.5f, 0.2f, -1.3f), new Vector3(0.05f, 0.55f, 0.7f), new Vector3(-15f, 0f, 0f));
            }
            var hub = Part("PropellerHub", PrimitiveType.Sphere, new Vector3(0f, 0f, -1.6f), new Vector3(0.14f, 0.14f, 0.14f), Vector3.zero);
            var propeller = new GameObject("Propeller").transform;
            propeller.SetParent(root, false);
            propeller.localPosition = new Vector3(0f, 0f, -1.62f);
            Part("Blade", PrimitiveType.Cube, Vector3.zero, new Vector3(0.07f, 0.9f, 0.03f), new Vector3(0f, 0f, 0f), propeller);
            hub.SetParent(propeller, true);

            var buzz = root.gameObject.AddComponent<AudioSource>();
            buzz.playOnAwake = false;
            buzz.loop = true;
            buzz.spatialBlend = 0.5f;
            buzz.rolloffMode = AudioRolloffMode.Linear;
            buzz.minDistance = 20f;
            buzz.maxDistance = 400f;
            buzz.dopplerLevel = 0f;
            buzz.priority = 32;

            var drone = root.gameObject.AddComponent<ShahedDrone>();
            Set(drone, so =>
            {
                so.FindProperty("_director").objectReferenceValue = director;
                so.FindProperty("_propeller").objectReferenceValue = propeller;
                so.FindProperty("_buzz").objectReferenceValue = buzz;
            });
        }

        /// <summary>Точкове світло вибуху (вимкнене до вибуху) і AudioSource під звук вибуху (кліп ставить AudioBuilder) — біля точки вибуху.</summary>
        static (Light light, AudioSource boom) BuildBlastLightAndSound(Transform point)
        {
            foreach (var name in new[] { "BlastLight", "BlastSound" })
            {
                var old = point.Find(name);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            var lightGo = new GameObject("BlastLight");
            lightGo.transform.SetParent(point, false);
            lightGo.transform.localPosition = new Vector3(0f, 1f, 3f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.shadows = LightShadows.None;
            light.intensity = 0f;
            light.range = 90f;
            light.color = new Color(1f, 0.6f, 0.2f);
            light.enabled = false;

            var soundGo = new GameObject("BlastSound");
            soundGo.transform.SetParent(point, false);
            var boom = soundGo.AddComponent<AudioSource>();
            boom.playOnAwake = false;
            boom.loop = false;
            boom.spatialBlend = 0.25f;
            boom.rolloffMode = AudioRolloffMode.Linear;
            boom.minDistance = 30f;
            boom.maxDistance = 500f;
            boom.dopplerLevel = 0f;
            boom.priority = 16;
            return (light, boom);
        }

        // ---------- UI ----------

        /// <summary>Чорні смуги згори/знизу (висота 0 — сховані) і підказка пропуску — у Canvas "UI".</summary>
        static (RectTransform top, RectTransform bottom, Text hint, Image flash) BuildOverlay()
        {
            var canvas = GameObject.Find("UI");
            if (canvas == null)
            {
                Debug.LogWarning("[Setup] UI canvas not found — cutscene overlay skipped");
                return (null, null, null, null);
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

            // Спалах вибуху на весь екран — під смугами.
            var flashRect = new GameObject("BlastFlash", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            flashRect.SetParent(root, false);
            flashRect.anchorMin = Vector2.zero;
            flashRect.anchorMax = Vector2.one;
            flashRect.offsetMin = flashRect.offsetMax = Vector2.zero;
            var flash = flashRect.GetComponent<Image>();
            flash.color = Color.clear;
            flash.raycastTarget = false;
            flash.enabled = false;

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
            return (top, bottom, hint, flash);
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
