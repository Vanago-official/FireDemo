using FireDemo.Axe;
using FireDemo.Core;
using FireDemo.Fire;
using FireDemo.Intro;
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
    /// частинки вибуху, пилу й диму біля точки влучання, натовп (<see cref="IntroCrowd"/>) і кратер
    /// (<see cref="IntroCrater"/>; самі об'єкти кладе <see cref="IntroLevelBuilder"/>), кіношні смуги,
    /// спалах і підказку пропуску в UI.
    /// Повторний виклик перебудовує все своє.
    /// </summary>
    public static class ScenarioBuilder
    {
        const string Root = "Assets/_Project";
        const string ConfigPath = Root + "/Settings/ScenarioConfig.asset";
        const string OverlayName = "Cutscene";
        const string ShahedName = "Shahed";
        const string MissileName = "BallisticMissile";

        public static void Attach(GameObject game, Transform level, GameContext context, FireSystem fire, StreetConfig street)
        {
            var config = AssetDatabase.LoadAssetAtPath<ScenarioConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<ScenarioConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }
            // Ассет зі старими значеннями (шахед, 10 с) — скинути до нових типових.
            if (config.Version < ScenarioConfig.CurrentVersion)
            {
                var fresh = ScriptableObject.CreateInstance<ScenarioConfig>();
                EditorUtility.CopySerialized(fresh, config);
                Object.DestroyImmediate(fresh);
                config.Version = ScenarioConfig.CurrentVersion;
                EditorUtility.SetDirty(config);
                AssetDatabase.SaveAssets();
                Debug.Log("[Setup] ScenarioConfig reset to new defaults (missile intro)");
            }

            foreach (var c in game.GetComponents<ExplosionFlash>()) Object.DestroyImmediate(c);
            foreach (var c in game.GetComponents<BlastAftermath>()) Object.DestroyImmediate(c);
            foreach (var c in game.GetComponents<FacadeBreach>()) Object.DestroyImmediate(c);
            foreach (var c in game.GetComponents<BlastWindowBreaker>()) Object.DestroyImmediate(c);
            foreach (var c in game.GetComponents<CutsceneCamera>()) Object.DestroyImmediate(c);
            foreach (var c in game.GetComponents<ScenarioStage>()) Object.DestroyImmediate(c);
            foreach (var c in game.GetComponents<ScenarioPropHandoff>()) Object.DestroyImmediate(c);
            foreach (var c in game.GetComponents<ScenarioDirector>()) Object.DestroyImmediate(c);

            var explosion = level.Find(IntroLevelBuilder.ImpactPath);
            if (explosion == null)
            {
                Debug.LogError($"[Setup] {IntroLevelBuilder.ImpactPath} not found — rebuild level");
                return;
            }

            var director = game.AddComponent<ScenarioDirector>();
            Set(director, so =>
            {
                so.FindProperty("_config").objectReferenceValue = config;
                so.FindProperty("_context").objectReferenceValue = context;
                so.FindProperty("_explosionPoint").objectReferenceValue = explosion;
            });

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
                so.FindProperty("_fireVisuals").objectReferenceValue = game.GetComponentInChildren<FireEmitters>(true);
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

            // У вступі влучає шахед; балістичні ракети — під час спуску з котом (MissionBuilder).
            var oldMissile = level.Find(MissileName);
            if (oldMissile != null) Object.DestroyImmediate(oldMissile.gameObject);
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

            BuildBlastAnimation(explosion, director);
            BuildAftermath(game, director, context);
            BuildFacadeBreach(game, level, director);
            BuildWindowBreaker(game, level, director, config, explosion);
            BuildEmergencyVehicles(level, director);
            AttachCrowdAndCrater(level, director, context);

            var camera = game.AddComponent<CutsceneCamera>();
            // Свої точки камери вступу (IntroLevelBuilder); якщо їх немає — старі з рівня.
            var cutscene = level.Find(IntroLevelBuilder.CutscenePath);
            var searchRoot = cutscene != null ? cutscene : level;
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
                    shot.FindPropertyRelative("From").objectReferenceValue = FindDeep(searchRoot, $"Shot{i}_From");
                    shot.FindPropertyRelative("To").objectReferenceValue = FindDeep(searchRoot, $"Shot{i}_To");
                    shot.FindPropertyRelative("LookAt").objectReferenceValue = FindDeep(searchRoot, $"Shot{i}_LookAt");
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

            // Густа хмара пилу й диму: накриває вулицю перед будинком і розвіюється за ~6–8 с.
            var cloud = System(blast.transform, "DustCloud", smokeMat, loop: false);
            cloud.transform.localPosition = new Vector3(0f, -1.2f, 4f);
            Configure(cloud, lifetime: (5.5f, 8f), speed: (1.5f, 5f), size: (5f, 9f), max: 70,
                color: (new Color(0.32f, 0.29f, 0.26f, 0.95f), new Color(0.5f, 0.46f, 0.4f, 0.9f)), gravity: -0.03f);
            Burst(cloud, 55);
            var cloudShape = cloud.shape;
            cloudShape.shapeType = ParticleSystemShapeType.Hemisphere;
            cloudShape.radius = 4f;
            cloudShape.rotation = new Vector3(-90f, 0f, 0f);
            Grow(cloud, 0.8f, 2.2f);
            var cloudDrag = cloud.limitVelocityOverLifetime;
            cloudDrag.enabled = true;
            cloudDrag.drag = 0.8f;

            // Кільце пилу по землі від ударної хвилі.
            var ring = System(blast.transform, "DustRing", smokeMat, loop: false);
            ring.transform.localPosition = new Vector3(0f, -1.55f, 2f);
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Configure(ring, lifetime: (1.2f, 2.2f), speed: (16f, 24f), size: (1.5f, 3f), max: 90,
                color: (new Color(0.55f, 0.5f, 0.44f, 0.8f), new Color(0.65f, 0.6f, 0.52f, 0.7f)), gravity: 0f);
            Burst(ring, 80);
            var ringShape = ring.shape;
            ringShape.shapeType = ParticleSystemShapeType.Circle;
            ringShape.radius = 1.5f;
            ringShape.radiusThickness = 0f;
            Grow(ring, 0.6f, 2.5f);
            var ringDrag = ring.limitVelocityOverLifetime;
            ringDrag.enabled = true;
            ringDrag.drag = 1.5f;

            // Стовп диму з пролому, поки йде раунд.
            var smoke = System(point, "WindowSmoke", smokeMat, loop: true);
            smoke.transform.localPosition = new Vector3(0f, 2.5f, 0.5f);
            Configure(smoke, lifetime: (5f, 7f), speed: (1.2f, 2f), size: (2f, 3.5f), max: 60,
                color: (new Color(0.15f, 0.15f, 0.15f, 0.7f), new Color(0.3f, 0.3f, 0.3f, 0.6f)), gravity: -0.12f);
            var emission = smoke.emission;
            emission.rateOverTime = 7f;
            Cone(smoke, 15f, 0.5f);
            Grow(smoke, 1f, 3.5f);
            return (blast, smoke);
        }

        internal static ParticleSystem System(Transform parent, string name, Material material, bool loop)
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

        internal static void Configure(ParticleSystem ps, (float, float) lifetime, (float, float) speed, (float, float) size, int max,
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

        internal static void Grow(ParticleSystem ps, float from, float to)
        {
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, from, 1f, to));
        }

        // ---------- Шахед, ракета і світло вибуху ----------

        /// <summary>
        /// Low-poly шахед з примітивів (forward — ніс): фюзеляж, трикутне крило з двох частин на бік,
        /// кілі на кінцях крил, штовхальний гвинт ззаду. Без колайдерів. Гудіння — AudioSource; кліп ставить AudioBuilder.
        /// </summary>
        static void BuildShahed(Transform level, ScenarioDirector director)
        {
            var old = level.Find(ShahedName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var body = LitMaterial("Shahed_Hull", new Color(0.3f, 0.31f, 0.3f));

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

            var dive = root.gameObject.AddComponent<AudioSource>();
            dive.playOnAwake = false;
            dive.loop = false;
            dive.spatialBlend = 0.3f;
            dive.rolloffMode = AudioRolloffMode.Linear;
            dive.minDistance = 40f;
            dive.maxDistance = 500f;
            dive.dopplerLevel = 0f;
            dive.priority = 24;

            var drone = root.gameObject.AddComponent<ShahedDrone>();
            Set(drone, so =>
            {
                so.FindProperty("_director").objectReferenceValue = director;
                so.FindProperty("_propeller").objectReferenceValue = propeller;
                so.FindProperty("_buzz").objectReferenceValue = buzz;
                so.FindProperty("_dive").objectReferenceValue = dive;
            });
        }

        /// <summary>
        /// Low-poly балістична ракета (forward — ніс, корпус ~9 м): конічна головна частина, стабілізатори-хрестом,
        /// сопло з полум'ям; вогняний слід і білий інверсійний хвіст (частинки у світових координатах, за відстанню).
        /// Лише вигляд, без колайдерів і звуку. Використовує місія для ударів під час спуску.
        /// </summary>
        internal static Transform BuildMissileModel(Transform parent, string name)
        {
            var body = LitMaterial("Missile_Body", new Color(0.42f, 0.45f, 0.38f));
            var nose = LitMaterial("Missile_Nose", new Color(0.16f, 0.17f, 0.18f));
            var band = LitMaterial("Missile_Band", new Color(0.75f, 0.12f, 0.1f));
            var glow = UnlitMaterial("Missile_Glow", new Color(1f, 0.75f, 0.3f), cullFront: false);

            var root = new GameObject(name).transform;
            root.SetParent(parent, false);

            Transform Part(string partName, PrimitiveType type, Vector3 position, Vector3 scale, Vector3 euler, Material material)
            {
                var go = GameObject.CreatePrimitive(type);
                go.name = partName;
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(root, false);
                go.transform.localPosition = position;
                go.transform.localEulerAngles = euler;
                go.transform.localScale = scale;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                return go.transform;
            }

            // Корпус (вісь циліндра — y, тож поворот 90° по x кладе його вздовж z).
            Part("Body", PrimitiveType.Cylinder, new Vector3(0f, 0f, -0.5f), new Vector3(0.9f, 3.6f, 0.9f), new Vector3(90f, 0f, 0f), body);
            Part("Band", PrimitiveType.Cylinder, new Vector3(0f, 0f, 1.6f), new Vector3(0.93f, 0.18f, 0.93f), new Vector3(90f, 0f, 0f), band);
            Part("NoseBase", PrimitiveType.Sphere, new Vector3(0f, 0f, 3.1f), new Vector3(0.9f, 0.9f, 1.6f), Vector3.zero, nose);
            Part("NoseMid", PrimitiveType.Sphere, new Vector3(0f, 0f, 3.9f), new Vector3(0.6f, 0.6f, 1.5f), Vector3.zero, nose);
            Part("NoseTip", PrimitiveType.Sphere, new Vector3(0f, 0f, 4.5f), new Vector3(0.28f, 0.28f, 0.9f), Vector3.zero, nose);
            for (int i = 0; i < 4; i++)
                Part($"Fin{i}", PrimitiveType.Cube, Quaternion.Euler(0f, 0f, 45f + 90f * i) * new Vector3(0f, 0.8f, 0f) + new Vector3(0f, 0f, -3.4f),
                    new Vector3(0.06f, 0.9f, 1.4f), new Vector3(0f, 0f, 45f + 90f * i), body);
            Part("Nozzle", PrimitiveType.Cylinder, new Vector3(0f, 0f, -4.2f), new Vector3(0.6f, 0.15f, 0.6f), new Vector3(90f, 0f, 0f), nose);
            Part("Exhaust", PrimitiveType.Sphere, new Vector3(0f, 0f, -4.8f), new Vector3(0.55f, 0.55f, 1.6f), Vector3.zero, glow);

            // Сліди: вогонь із сопла (коротко) і білий інверсійний хвіст.
            var flameMat = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/FireFlame.mat");
            var smokeMat = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/FireSmoke.mat");
            var flame = System(root, "FlameTrail", flameMat, loop: true);
            flame.transform.localPosition = new Vector3(0f, 0f, -4.8f);
            Configure(flame, lifetime: (0.12f, 0.25f), speed: (0f, 1f), size: (1.2f, 2.2f), max: 80,
                color: (new Color(1f, 0.9f, 0.5f), new Color(1f, 0.45f, 0.1f)), gravity: 0f);
            var flameEmission = flame.emission;
            flameEmission.rateOverTime = 0f;
            flameEmission.rateOverDistance = 0.25f;
            var flameShape = flame.shape;
            flameShape.enabled = false;
            var smoke = System(root, "SmokeTrail", smokeMat, loop: true);
            smoke.transform.localPosition = new Vector3(0f, 0f, -5.5f);
            Configure(smoke, lifetime: (1.5f, 2.5f), speed: (0f, 0.5f), size: (2f, 3.5f), max: 200,
                color: (new Color(0.92f, 0.92f, 0.9f, 0.85f), new Color(0.8f, 0.8f, 0.78f, 0.7f)), gravity: -0.02f);
            var smokeEmission = smoke.emission;
            smokeEmission.rateOverTime = 0f;
            smokeEmission.rateOverDistance = 0.3f;
            var smokeShape = smoke.shape;
            smokeShape.enabled = false;
            Grow(smoke, 0.6f, 2.5f);
            return root;
        }

        static AudioClip FindClip(string file)
        {
            foreach (var guid in AssetDatabase.FindAssets(file + " t:AudioClip", new[] { Root + "/Audio" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (global::System.IO.Path.GetFileNameWithoutExtension(path) == file) return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            }
            return null;
        }

        // Матеріал URP/Lit (для моделі ракети).
        static Material LitMaterial(string name, Color color)
        {
            string path = $"{Root}/VFX/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.3f);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Натовп і кратер (об'єкти кладе <see cref="IntroLevelBuilder"/>): посилання на режисера й контекст.</summary>
        static void AttachCrowdAndCrater(Transform level, ScenarioDirector director, GameContext context)
        {
            foreach (var crowd in level.GetComponentsInChildren<IntroCrowd>(true))
                Set(crowd, so =>
                {
                    so.FindProperty("_director").objectReferenceValue = director;
                    so.FindProperty("_context").objectReferenceValue = context;
                });
            foreach (var crater in level.GetComponentsInChildren<IntroCrater>(true))
                Set(crater, so => so.FindProperty("_director").objectReferenceValue = director);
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
            // Майже «в голові»: вибух має бити на повну, де б не стояв гравець.
            boom.spatialBlend = 0.1f;
            boom.rolloffMode = AudioRolloffMode.Linear;
            boom.minDistance = 30f;
            boom.maxDistance = 500f;
            boom.dopplerLevel = 0f;
            boom.priority = 16;
            return (light, boom);
        }

        // ---------- Анімація вибуху, оглушення, шматок фасаду ----------

        /// <summary>Мультяшні клуби з контуром і кільце ударної хвилі (<see cref="BlastAnimator"/>) — біля точки вибуху.</summary>
        static void BuildBlastAnimation(Transform point, ScenarioDirector director)
        {
            var old = point.Find("BlastAnimation");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject("BlastAnimation");
            go.transform.SetParent(point, false);
            var animator = go.AddComponent<BlastAnimator>();
            var puff = UnlitMaterial("BlastPuff", Color.white, cullFront: false);
            var outline = UnlitMaterial("BlastOutline", Color.black, cullFront: true);
            var ring = UnlitMaterial("BlastRing", new Color(1f, 0.95f, 0.8f), cullFront: false);
            Set(animator, so =>
            {
                so.FindProperty("_director").objectReferenceValue = director;
                so.FindProperty("_smokeMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/FireSmoke.mat");
                so.FindProperty("_puffMaterial").objectReferenceValue = puff;
                so.FindProperty("_outlineMaterial").objectReferenceValue = outline;
                so.FindProperty("_ringMaterial").objectReferenceValue = ring;
            });
        }

        // Непрозорий unlit-матеріал URP (колір задає код через MaterialPropertyBlock). cullFront — для контуру (задні грані).
        static Material UnlitMaterial(string name, Color color, bool cullFront)
        {
            string path = $"{Root}/VFX/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Cull", cullFront ? (float)CullMode.Front : (float)CullMode.Back);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Оглушення гравця (<see cref="BlastAftermath"/>) і 2D-джерело писку у вухах (оминає фільтр слухача).</summary>
        static void BuildAftermath(GameObject game, ScenarioDirector director, GameContext context)
        {
            var old = game.transform.Find("EarRing");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var ringGo = new GameObject("EarRing");
            ringGo.transform.SetParent(game.transform, false);
            var ring = ringGo.AddComponent<AudioSource>();
            ring.playOnAwake = false;
            ring.loop = false;
            ring.spatialBlend = 0f;
            ring.bypassListenerEffects = true;
            ring.priority = 20;

            var aftermath = game.AddComponent<BlastAftermath>();
            Set(aftermath, so =>
            {
                so.FindProperty("_director").objectReferenceValue = director;
                so.FindProperty("_context").objectReferenceValue = context;
                so.FindProperty("_earRing").objectReferenceValue = ring;
            });
        }

        /// <summary>
        /// Пролом фасаду поверхів 1–2 (<see cref="FacadeBreach"/>): шматки з рівня; пил і рами вікон, що були в зоні
        /// пролому, зникають разом зі стіною.
        /// </summary>
        static void BuildFacadeBreach(GameObject game, Transform level, ScenarioDirector director)
        {
            var chunkList = new System.Collections.Generic.List<Rigidbody>();
            var hide = new System.Collections.Generic.List<Renderer>();
            foreach (var path in StreetLevelBuilder.BlastBreachPaths())
            {
                var group = level.Find(path);
                if (group == null)
                {
                    Debug.LogWarning($"[Setup] Blast breach not found: {path}");
                    continue;
                }
                chunkList.AddRange(group.GetComponentsInChildren<Rigidbody>(true));
                foreach (Transform piece in group)
                {
                    if (piece.name.StartsWith(StreetLevelBuilder.BreachDustPrefix) && piece.TryGetComponent<Renderer>(out var dust)) hide.Add(dust);
                }
                // Вікна поверху, що стоять у зоні пролому: рами зникають (скло б'є хвиля).
                var floorGroup = group.parent;
                var zone = BreachBounds(group);
                foreach (Transform child in floorGroup)
                {
                    if (!child.name.StartsWith("Window_Front_")) continue;
                    if (!zone.Contains(child.position)) continue;
                    hide.AddRange(child.GetComponentsInChildren<Renderer>(true));
                }
            }
            // «Цілий фасад» над проломом зникає разом зі стіною.
            var cover = level.Find(StreetLevelBuilder.BreachCoverPath);
            if (cover != null) hide.AddRange(cover.GetComponentsInChildren<Renderer>(true));
            else Debug.LogWarning($"[Setup] Breach cover not found: {StreetLevelBuilder.BreachCoverPath}");
            var chunks = chunkList.ToArray();
            // Димні хвости за шматками (без колайдерів, у світових координатах).
            var smokeMat = AssetDatabase.LoadAssetAtPath<Material>(Root + "/VFX/FireSmoke.mat");
            var trails = new ParticleSystem[chunks.Length];
            for (int i = 0; i < chunks.Length; i++)
            {
                var old = chunks[i].transform.Find("DustTrail");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                var trail = System(chunks[i].transform, "DustTrail", smokeMat, loop: true);
                trail.transform.localScale = new Vector3(1f / Mathf.Max(0.01f, chunks[i].transform.lossyScale.x),
                    1f / Mathf.Max(0.01f, chunks[i].transform.lossyScale.y), 1f / Mathf.Max(0.01f, chunks[i].transform.lossyScale.z));
                Configure(trail, lifetime: (1.5f, 2.5f), speed: (0f, 0.4f), size: (0.5f, 1f), max: 40,
                    color: (new Color(0.2f, 0.18f, 0.17f, 0.75f), new Color(0.45f, 0.42f, 0.38f, 0.6f)), gravity: -0.03f);
                var emission = trail.emission;
                emission.rateOverDistance = 1.5f;
                var shape = trail.shape;
                shape.enabled = false;
                Grow(trail, 0.6f, 2.5f);
                trails[i] = trail;
            }

            var breach = game.AddComponent<FacadeBreach>();
            Set(breach, so =>
            {
                so.FindProperty("_director").objectReferenceValue = director;
                SetArray(so.FindProperty("_chunks"), chunks);
                SetArray(so.FindProperty("_hideOnBlast"), hide.ToArray());
                SetArray(so.FindProperty("_trails"), trails);
            });
        }

        /// <summary>Межі групи шматків пролому (трохи розширені).</summary>
        static Bounds BreachBounds(Transform group)
        {
            var bounds = new Bounds(group.position, Vector3.zero);
            bool any = false;
            foreach (var r in group.GetComponentsInChildren<Renderer>(true))
            {
                if (!any) bounds = r.bounds;
                else bounds.Encapsulate(r.bounds);
                any = true;
            }
            bounds.Expand(new Vector3(2f, 0.4f, 0.4f));
            return bounds;
        }

        /// <summary>
        /// Вікна (Breakable «window») фасаду поверхів 1–<see cref="ScenarioConfig.WindowBreakMaxFloor"/> у смузі <see cref="ScenarioConfig.WindowBreakRadius"/> від влучання —
        /// більшість із них вибиває хвиля (<see cref="BlastWindowBreaker"/>); кожне N-те вціліє.
        /// </summary>
        static void BuildWindowBreaker(GameObject game, Transform level, ScenarioDirector director, ScenarioConfig config, Transform explosion)
        {
            var candidates = new System.Collections.Generic.List<Breakable>();
            var street = StreetLevelBuilder.LoadOrCreateConfig();
            float top = config.WindowBreakMaxFloor * street.FloorHeight;
            foreach (var breakable in level.GetComponentsInChildren<Breakable>(true))
            {
                if (new SerializedObject(breakable).FindProperty("_displayName").stringValue != "window") continue;
                var c = breakable.Center;
                // Фасад на вулицю (x ≈ 11), поверхи 1–WindowBreakMaxFloor.
                if (c.y > top || Mathf.Abs(c.x - explosion.position.x) > 1.5f) continue;
                if (Mathf.Abs(c.z - explosion.position.z) > config.WindowBreakRadius) continue;
                candidates.Add(breakable);
            }
            candidates.Sort((a, b) => Mathf.Abs(a.Center.z - explosion.position.z).CompareTo(Mathf.Abs(b.Center.z - explosion.position.z)));
            var windows = new System.Collections.Generic.List<Object>();
            for (int i = 0; i < candidates.Count; i++)
            {
                // Найближчі б'ються всі; далі — кожне N-те вціліє.
                bool survives = config.WindowSurviveEvery > 0 && i >= 4 && i % config.WindowSurviveEvery == 0;
                if (!survives) windows.Add(candidates[i]);
            }
            var breaker = game.AddComponent<BlastWindowBreaker>();
            Set(breaker, so =>
            {
                so.FindProperty("_director").objectReferenceValue = director;
                SetArray(so.FindProperty("_windows"), windows.ToArray());
            });
            Debug.Log($"[Setup] Blast breaks {windows.Count} of {candidates.Count} facade windows");
        }

        // Висота поверхні мешів машини над точкою (вертикальний промінь крізь трикутники); float.MinValue — якщо нічого.
        // Саме трикутники, не вершини: у low-poly моделі вершин над потрібною точкою може не бути зовсім.
        static float SurfaceHeight(Renderer[] renderers, Vector3 point)
        {
            float top = float.MinValue;
            foreach (var r in renderers)
            {
                if (!r.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) continue;
                var m = r.transform.localToWorldMatrix;
                var vertices = filter.sharedMesh.vertices;
                var triangles = filter.sharedMesh.triangles;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = m.MultiplyPoint3x4(vertices[triangles[i]]);
                    var b = m.MultiplyPoint3x4(vertices[triangles[i + 1]]);
                    var c = m.MultiplyPoint3x4(vertices[triangles[i + 2]]);
                    // Барицентричні координати проєкції на XZ.
                    float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(d) < 1e-6f) continue;
                    float l1 = ((b.z - c.z) * (point.x - c.x) + (c.x - b.x) * (point.z - c.z)) / d;
                    float l2 = ((c.z - a.z) * (point.x - c.x) + (a.x - c.x) * (point.z - c.z)) / d;
                    float l3 = 1f - l1 - l2;
                    if (l1 < 0f || l2 < 0f || l3 < 0f) continue;
                    float y = l1 * a.y + l2 * b.y + l3 * c.y;
                    if (y > top) top = y;
                }
            }
            return top;
        }

        // Штатна балка мигалок моделі Kenney — найвища точка даху кабіни (0.6–2.2 м від переду, далі — фургон/драбина).
        // Повертає центр верху балки; fallback — якщо мешу над кабіною не знайшлося.
        static Vector3 LightBarTop(Renderer[] renderers, Vector3 front, Vector3 forward, Vector3 right, Vector3 fallback)
        {
            float best = float.MinValue, from = 0f, to = 0f;
            for (float back = 0.6f; back <= 2.2f + 0.001f; back += 0.1f)
            {
                float y = SurfaceHeight(renderers, front - forward * back + right * 0.3f);
                if (y > best + 0.01f) { best = y; from = to = back; }
                else if (Mathf.Abs(y - best) <= 0.01f) to = back;
            }
            if (best == float.MinValue) return fallback;
            var top = front - forward * ((from + to) * 0.5f);
            top.y = best;
            return top;
        }

        /// <summary>
        /// Мигалки й сирени машин вступу (<see cref="EmergencyVehicle"/>): дві лампи на даху з точковими світлами без тіней
        /// і зациклене 3D-джерело сирени з доплером (кліп ставить AudioBuilder).
        /// </summary>
        static void BuildEmergencyVehicles(Transform level, ScenarioDirector director)
        {
            var lampMat = UnlitMaterial("BeaconLamp", Color.white, cullFront: false);
            for (int v = 0; v < StreetLevelBuilder.VehiclePaths.Length; v++)
            {
                var vehicle = level.Find(StreetLevelBuilder.VehiclePaths[v]);
                if (vehicle == null) continue;
                foreach (var c in vehicle.GetComponents<EmergencyVehicle>()) Object.DestroyImmediate(c);
                foreach (var c in vehicle.GetComponents<AudioSource>()) Object.DestroyImmediate(c);
                var old = vehicle.Find("Beacons");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                var visual = vehicle.Find("Visual");
                if (visual == null) continue;
                var renderers = visual.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) continue;
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);

                // Лампи — на штатній балці мигалок на даху кабіни, по боках. Висота — з трикутників меша
                // (габаритна коробка вища за кабіну: драбина, фургон).
                var beacons = new GameObject("Beacons").transform;
                beacons.SetParent(vehicle, false);
                var forward = vehicle.forward;
                var right = vehicle.right;
                float frontReach = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(forward.x), Mathf.Abs(forward.y), Mathf.Abs(forward.z)));
                var front = bounds.center + forward * frontReach;
                var fallback = bounds.center + forward * (frontReach - 1.1f);
                fallback.y = bounds.max.y;
                var cabin = LightBarTop(renderers, front, forward, right, fallback);
                // Половина висоти лампи (0.16) мінус 0.02 — сидить на балці, трохи втоплена.
                cabin.y += 0.06f;
                bool fireTruck = vehicle.name.Contains("Fire");
                var colors = fireTruck
                    ? new[] { new Color(0.15f, 0.35f, 1f), new Color(1f, 0.1f, 0.08f) }
                    : new[] { new Color(0.15f, 0.35f, 1f), new Color(0.15f, 0.35f, 1f) };
                var lamps = new Object[2];
                var lights = new Object[2];
                for (int side = 0; side < 2; side++)
                {
                    float sign = side == 0 ? -1f : 1f;
                    var lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    lamp.name = side == 0 ? "LampLeft" : "LampRight";
                    Object.DestroyImmediate(lamp.GetComponent<Collider>());
                    lamp.transform.SetParent(beacons, false);
                    lamp.transform.SetPositionAndRotation(cabin + right * (sign * 0.35f), vehicle.rotation);
                    lamp.transform.localScale = new Vector3(0.45f, 0.16f, 0.25f);
                    var renderer = lamp.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = lampMat;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    lamps[side] = renderer;

                    var lightGo = new GameObject(side == 0 ? "LightLeft" : "LightRight");
                    lightGo.transform.SetParent(beacons, false);
                    lightGo.transform.position = cabin + right * (sign * 0.6f) + Vector3.up * 0.3f;
                    var light = lightGo.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.shadows = LightShadows.None;
                    light.color = colors[side];
                    light.range = 12f;
                    light.intensity = 0f;
                    light.enabled = false;
                    lights[side] = light;
                }

                var siren = vehicle.gameObject.AddComponent<AudioSource>();
                siren.playOnAwake = false;
                siren.loop = true;
                siren.spatialBlend = 1f;
                siren.rolloffMode = AudioRolloffMode.Linear;
                siren.minDistance = 15f;
                siren.maxDistance = 260f;
                siren.dopplerLevel = 1f;
                siren.priority = 30;

                var emergency = vehicle.gameObject.AddComponent<EmergencyVehicle>();
                Set(emergency, so =>
                {
                    so.FindProperty("_director").objectReferenceValue = director;
                    so.FindProperty("_body").objectReferenceValue = renderers[0];
                    SetArray(so.FindProperty("_lamps"), lamps);
                    SetArray(so.FindProperty("_lights"), lights);
                    var colorList = so.FindProperty("_colors");
                    colorList.arraySize = 2;
                    for (int i = 0; i < 2; i++) colorList.GetArrayElementAtIndex(i).colorValue = colors[i];
                    so.FindProperty("_offset").floatValue = v * 0.23f;
                    so.FindProperty("_siren").objectReferenceValue = siren;
                });
            }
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
