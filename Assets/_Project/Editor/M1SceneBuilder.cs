using System;
using System.Collections.Generic;
using FireDemo.Axe;
using FireDemo.Core;
using FireDemo.Electric;
using FireDemo.Fire;
using FireDemo.Health;
using FireDemo.Hose;
using FireDemo.Interaction;
using FireDemo.Net;
using FireDemo.Player;
using FireDemo.Tools;
using FireDemo.UI;
using FireDemo.Water;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Збирає сцену Main: конфіги, матеріали, префаб гравця, NetworkManager, точки спавну,
    /// сіру локацію (<see cref="GreyboxLevelBuilder"/>), меню підключення, лічильник FPS.
    /// Ідемпотентний: перезбирає свої об'єкти, камеру і світло лише налаштовує.
    /// Запуск: меню FireDemo/Setup/Build Main Scene (або через MCP).
    /// </summary>
    public static class M1SceneBuilder
    {
        const string Root = "Assets/_Project";
        const string ScenePath = Root + "/Scenes/Main.unity";
        const string PlayerPrefabPath = Root + "/Prefabs/Player.prefab";
        const string InputPath = Root + "/Settings/Input/FireDemoControls.inputactions";
        const string NetworkPrefabsPath = "Assets/DefaultNetworkPrefabs.asset";

        // Кореневі об'єкти, які створює цей білдер і перезбирає при повторному запуску.
        static readonly string[] BuiltRoots = { "[Network]", "[Game]", "Level", "SpawnPoints", "UI", "EventSystem" };

        [MenuItem("FireDemo/Setup/Build Main Scene")]
        public static void Build()
        {
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputPath);
            if (actions == null)
            {
                Debug.LogError($"[Setup] Input actions not found at {InputPath}");
                return;
            }

            var movementConfig = LoadOrCreateAsset<PlayerMovementConfig>(Root + "/Settings/PlayerMovementConfig.asset");
            var healthConfig = LoadOrCreateAsset<HealthConfig>(Root + "/Settings/HealthConfig.asset");
            var electricConfig = LoadOrCreateAsset<ElectricConfig>(Root + "/Settings/ElectricConfig.asset");
            var puddleConfig = LoadOrCreateAsset<PuddleConfig>(Root + "/Settings/PuddleConfig.asset");
            var hoseConfig = LoadOrCreateAsset<HoseConfig>(Root + "/Settings/HoseConfig.asset");
            var axeConfig = LoadOrCreateAsset<AxeConfig>(Root + "/Settings/AxeConfig.asset");
            var debrisConfig = LoadOrCreateAsset<DebrisConfig>(Root + "/Settings/DebrisConfig.asset");
            ElectricVfxBuilder.BuildAll();
            var lanConfig = LoadOrCreateAsset<LanConfig>(Root + "/Settings/LanConfig.asset");
            var interactionConfig = LoadOrCreateAsset<InteractionConfig>(Root + "/Settings/InteractionConfig.asset");
            var gameLoopConfig = LoadOrCreateAsset<GameLoopConfig>(Root + "/Settings/GameLoopConfig.asset");
            var playerMaterial = LoadOrCreateMaterial(Root + "/Materials/Player.mat", Color.white);
            var visorMaterial = LoadOrCreateMaterial(Root + "/Materials/PlayerVisor.mat", new Color(0.1f, 0.1f, 0.12f));

            var playerPrefab = BuildPlayerPrefab(movementConfig, interactionConfig, healthConfig, hoseConfig, actions, playerMaterial, visorMaterial);
            var prefabsList = RegisterNetworkPrefab(playerPrefab);
            var propPrefabs = PropPrefabBuilder.BuildAll(interactionConfig, electricConfig, hoseConfig, axeConfig);
            foreach (var prefab in propPrefabs.Values) RegisterNetworkPrefab(prefab);

            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (scene.isDirty)
                {
                    Debug.LogError("[Setup] Active scene has unsaved changes. Save it and run again.");
                    return;
                }
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            foreach (var go in scene.GetRootGameObjects())
            {
                if (Array.IndexOf(BuiltRoots, go.name) >= 0) Object.DestroyImmediate(go);
            }

            var camera = FindSceneCamera(scene);
            if (camera == null)
            {
                Debug.LogError("[Setup] Main Camera not found in scene");
                return;
            }
            // Камера меню: огляд двору й будинку, поки гравця ще немає.
            camera.transform.SetPositionAndRotation(new Vector3(-2f, 9f, -20f), Quaternion.Euler(25f, 15f, 0f));
            camera.nearClipPlane = 0.05f;
            ConfigureSun(scene);

            var level = GreyboxLevelBuilder.BuildLevel();
            var spawnPoints = GreyboxLevelBuilder.BuildSpawnPoints();
            var gameState = BuildGame(gameLoopConfig, propPrefabs, level.Find(GreyboxLevelBuilder.PropPointsName));
            var (bootstrap, context) = BuildNetwork(playerPrefab, prefabsList, lanConfig, camera, spawnPoints, gameState);
            var fire = BuildFire(gameState.gameObject, level.Find(GreyboxLevelBuilder.FireNodesName), context);
            var healthSystem = gameState.gameObject.AddComponent<HealthSystem>();
            SetRef(healthSystem, "_config", healthConfig);
            SetRef(healthSystem, "_fire", fire);
            SetRefs(healthSystem, "_ambulancePoints", level.Find(GreyboxLevelBuilder.AmbulancePointPath));
            var healthWater = level.Find(GreyboxLevelBuilder.WaterSourcesName);
            SetRefs(healthSystem, "_waterBodies", healthWater != null ? healthWater.GetComponentsInChildren<WaterSource>() : new WaterSource[0]);
            BuildWaterAndElectric(gameState.gameObject, level, fire, puddleConfig, electricConfig);
            var debris = gameState.gameObject.AddComponent<DebrisSystem>();
            SetRef(debris, "_config", debrisConfig);
            SetRef(debris, "_fragmentPrefab", propPrefabs[PropPrefabBuilder.WoodFragmentKey].GetComponent<NetworkObject>());
            BuildUi(bootstrap, context, fire);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[Setup] Main scene built");
        }

        // ---------- Префаб гравця ----------

        static GameObject BuildPlayerPrefab(PlayerMovementConfig config, InteractionConfig interactionConfig,
            HealthConfig healthConfig, HoseConfig hoseConfig, InputActionAsset actions, Material bodyMaterial, Material visorMaterial)
        {
            var root = new GameObject("Player");
            try
            {
                float height = config.StandingHeight;

                var cc = root.AddComponent<CharacterController>();
                cc.radius = 0.35f;
                cc.height = height;
                cc.center = new Vector3(0f, height * 0.5f, 0f);
                cc.stepOffset = 0.3f;
                cc.skinWidth = 0.03f;
                cc.minMoveDistance = 0f;

                root.AddComponent<NetworkObject>();

                // Рух owner-authoritative; синхронізуємо позицію і повний поворот (у нокдауні тіло
                // перевертається), без масштабу.
                var nt = root.AddComponent<NetworkTransform>();
                nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
                nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
                nt.Interpolate = true;

                var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.name = "Body";
                Object.DestroyImmediate(body.GetComponent<Collider>());
                body.transform.SetParent(root.transform, false);
                body.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
                body.transform.localScale = new Vector3(cc.radius * 2f, height * 0.5f, cc.radius * 2f);
                var bodyRenderer = body.GetComponent<MeshRenderer>();
                bodyRenderer.sharedMaterial = bodyMaterial;

                var head = new GameObject("Head").transform;
                head.SetParent(root.transform, false);
                head.localPosition = new Vector3(0f, height - config.EyeOffsetFromTop, 0f);

                // Козирок показує, куди дивиться гравець.
                var visor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                visor.name = "Visor";
                Object.DestroyImmediate(visor.GetComponent<Collider>());
                visor.transform.SetParent(head, false);
                visor.transform.localPosition = new Vector3(0f, 0f, 0.3f);
                visor.transform.localScale = new Vector3(0.5f, 0.15f, 0.15f);
                var visorRenderer = visor.GetComponent<MeshRenderer>();
                visorRenderer.sharedMaterial = visorMaterial;

                // Фізичний стан (нокдаун): кінематичне тіло + вимкнена капсула, вмикає PlayerPhysicsBody.
                var rigidbody = root.AddComponent<Rigidbody>();
                rigidbody.isKinematic = true;
                rigidbody.mass = 70f;
                rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
                rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var ragdollCollider = root.AddComponent<CapsuleCollider>();
                ragdollCollider.radius = cc.radius;
                ragdollCollider.height = height;
                ragdollCollider.center = cc.center;
                ragdollCollider.enabled = false;
                var physicsBody = root.AddComponent<PlayerPhysicsBody>();
                SetRef(physicsBody, "_ragdollCollider", ragdollCollider);

                var input = root.AddComponent<PlayerInputReader>();
                SetRef(input, "_actions", actions);

                var controller = root.AddComponent<PlayerController>();
                SetRef(controller, "_config", config);
                SetRef(controller, "_input", input);
                SetRef(controller, "_head", head);
                SetRef(controller, "_body", body.transform);
                SetRef(controller, "_physicsBody", physicsBody);

                var playerCamera = root.AddComponent<PlayerCamera>();
                SetRef(playerCamera, "_controller", controller);
                SetRef(playerCamera, "_input", input);

                var toolHolder = root.AddComponent<ToolHolder>();
                SetRef(toolHolder, "_input", input);
                SetRef(toolHolder, "_eyes", head);
                SetRef(toolHolder, "_physicsBody", physicsBody);

                var interactor = root.AddComponent<PlayerInteractor>();
                SetRef(interactor, "_config", interactionConfig);
                SetRef(interactor, "_input", input);
                SetRef(interactor, "_toolHolder", toolHolder);
                SetRef(interactor, "_eyes", head);
                SetRef(interactor, "_physicsBody", physicsBody);

                var health = root.AddComponent<PlayerHealth>();
                var carrier = root.AddComponent<PlayerCarrier>();
                SetRef(health, "_config", healthConfig);
                SetRef(health, "_physicsBody", physicsBody);
                SetRef(health, "_controller", controller);
                SetRef(health, "_interactor", interactor);
                SetRef(health, "_carrier", carrier);
                var burningVfx = root.AddComponent<PlayerBurningVfx>();
                SetRef(burningVfx, "_health", health);
                SetRef(burningVfx, "_flamePrefab", AssetDatabase.LoadAssetAtPath<ParticleSystem>("Assets/_Project/VFX/FireFlame.prefab"));
                SetRef(carrier, "_config", healthConfig);
                SetRef(carrier, "_input", input);
                SetRef(carrier, "_interactor", interactor);
                SetRef(carrier, "_health", health);

                var hoseUser = root.AddComponent<HoseUser>();
                SetRef(hoseUser, "_config", hoseConfig);
                SetRef(hoseUser, "_input", input);
                SetRef(hoseUser, "_interactor", interactor);
                SetRef(hoseUser, "_health", health);

                // Схопити рукав / дріт / шнур у будь-якій точці (ЛКМ).
                var ropeGrabber = root.AddComponent<FireDemo.Rope.RopeGrabber>();
                SetRef(ropeGrabber, "_config", PropPrefabBuilder.LoadOrCreateRopeConfig());
                SetRef(ropeGrabber, "_interaction", interactionConfig);
                SetRef(ropeGrabber, "_input", input);
                SetRef(ropeGrabber, "_interactor", interactor);
                SetRef(ropeGrabber, "_physicsBody", physicsBody);
                SetRef(ropeGrabber, "_eyes", head);

                var appearance = root.AddComponent<PlayerAppearance>();
                SetRefs(appearance, "_coloredRenderers", bodyRenderer);
                SetRefs(appearance, "_hiddenForOwner", bodyRenderer, visorRenderer);

                return PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static NetworkPrefabsList RegisterNetworkPrefab(GameObject prefab)
        {
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(NetworkPrefabsPath);
            if (list == null)
            {
                list = ScriptableObject.CreateInstance<NetworkPrefabsList>();
                AssetDatabase.CreateAsset(list, NetworkPrefabsPath);
            }
            if (!list.Contains(prefab))
            {
                list.Add(new NetworkPrefab { Prefab = prefab });
                EditorUtility.SetDirty(list);
            }
            return list;
        }

        // ---------- Сцена ----------

        /// <summary>
        /// Мережевий об'єкт гри в сцені: ігровий цикл + спавнер предметів у точках PropPoints.
        /// Точка "Rock_2" → префаб "Rock".
        /// </summary>
        static GameStateController BuildGame(GameLoopConfig config, Dictionary<string, GameObject> prefabs, Transform propPoints)
        {
            var go = new GameObject("[Game]");
            go.AddComponent<NetworkObject>();
            var gameState = go.AddComponent<GameStateController>();
            SetRef(gameState, "_config", config);

            var spawner = go.AddComponent<PropSpawner>();
            var so = new SerializedObject(spawner);
            var entries = so.FindProperty("_entries");
            entries.arraySize = 0;
            if (propPoints != null)
            {
                foreach (Transform point in propPoints)
                {
                    string key = point.name.Split('_')[0];
                    if (!prefabs.TryGetValue(key, out var prefab))
                    {
                        Debug.LogWarning($"[Setup] No prefab for prop point {point.name}");
                        continue;
                    }
                    int i = entries.arraySize++;
                    var entry = entries.GetArrayElementAtIndex(i);
                    entry.FindPropertyRelative("Prefab").objectReferenceValue = prefab.GetComponent<NetworkObject>();
                    entry.FindPropertyRelative("Point").objectReferenceValue = point;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return gameState;
        }

        // Жорсткі тіні дешевші за м'які на Intel HD 5500.
        static void ConfigureSun(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var go in scene.GetRootGameObjects())
            {
                var light = go.GetComponent<Light>();
                if (light == null || light.type != LightType.Directional) continue;
                light.shadows = LightShadows.Hard;
                EditorUtility.SetDirty(light);
            }
        }

        static (NetworkBootstrap, GameContext) BuildNetwork(GameObject playerPrefab, NetworkPrefabsList prefabsList,
            LanConfig lanConfig, Camera camera, Transform[] spawnPoints, GameStateController gameState)
        {
            var go = new GameObject("[Network]");
            var networkManager = go.AddComponent<NetworkManager>();
            var transport = go.AddComponent<UnityTransport>();

            networkManager.NetworkConfig ??= new Unity.Netcode.NetworkConfig();
            networkManager.NetworkConfig.NetworkTransport = transport;
            networkManager.NetworkConfig.PlayerPrefab = playerPrefab;
            networkManager.NetworkConfig.ConnectionApproval = true;
            networkManager.NetworkConfig.Prefabs.NetworkPrefabsLists = new List<NetworkPrefabsList> { prefabsList };
            EditorUtility.SetDirty(networkManager);

            var context = go.AddComponent<GameContext>();
            SetRef(context, "_mainCamera", camera);
            SetRefs(context, "_spawnPoints", spawnPoints);
            SetRef(context, "_gameState", gameState);

            var bootstrap = go.AddComponent<NetworkBootstrap>();
            SetRef(bootstrap, "_config", lanConfig);
            SetRef(bootstrap, "_context", context);
            return (bootstrap, context);
        }

        /// <summary>
        /// Система вогню на мережевому об'єкті гри + локальний візуал. Вузли — з групи FireNodes рівня.
        /// </summary>
        static FireSystem BuildFire(GameObject game, Transform fireNodes, GameContext context)
        {
            var config = LoadOrCreateAsset<FireConfig>(Root + "/Settings/FireConfig.asset");
            var (flame, scorch) = FireVfxBuilder.BuildAll();

            var fire = game.AddComponent<FireSystem>();
            SetRef(fire, "_config", config);
            var nodes = fireNodes != null ? fireNodes.GetComponentsInChildren<FireNode>() : new FireNode[0];
            SetRefs(fire, "_nodes", nodes);

            var vfx = game.AddComponent<FireVfx>();
            SetRef(vfx, "_fire", fire);
            SetRef(vfx, "_context", context);
            SetRef(vfx, "_flamePrefab", flame);
            SetRef(vfx, "_scorchPrefab", scorch);
            return fire;
        }

        /// <summary>Калюжі (сервер + локальний вигляд) і система струму на мережевому об'єкті гри.</summary>
        static void BuildWaterAndElectric(GameObject game, Transform level, FireSystem fire,
            PuddleConfig puddleConfig, ElectricConfig electricConfig)
        {
            var puddles = game.AddComponent<PuddleSystem>();
            SetRef(puddles, "_config", puddleConfig);
            SetRef(puddles, "_fire", fire);

            // Підсковзнутися, біжучи по калюжі.
            var slip = game.AddComponent<PuddleSlip>();
            SetRef(slip, "_puddles", puddles);
            SetRef(slip, "_config", puddleConfig);

            var puddleVfx = game.AddComponent<PuddleVfx>();
            SetRef(puddleVfx, "_puddles", puddles);
            SetRef(puddleVfx, "_discPrefab", ElectricVfxBuilder.PuddleDisc);
            SetRef(puddleVfx, "_sparksPrefab", ElectricVfxBuilder.Sparks);

            var electric = level.Find(GreyboxLevelBuilder.ElectricGroupName);
            var system = game.AddComponent<ElectricSystem>();
            SetRef(system, "_config", electricConfig);
            SetRef(system, "_puddles", puddles);
            SetRef(system, "_fire", fire);
            SetRefs(system, "_computers", electric.GetComponentsInChildren<PowerComputer>());
            SetRefs(system, "_sockets", electric.GetComponentsInChildren<PowerSocket>());
            var waterSources = level.Find(GreyboxLevelBuilder.WaterSourcesName);
            SetRefs(system, "_waterBodies", waterSources != null ? waterSources.GetComponentsInChildren<WaterSource>() : new WaterSource[0]);
            SetRef(system, "_wirePanel", level.Find(GreyboxLevelBuilder.PolePanelPath).GetComponent<ElectricPanel>());
            SetRef(system, "_wireAnchor", level.Find(GreyboxLevelBuilder.WireAnchorPath));
            SetRef(system, "_shockSparksPrefab", ElectricVfxBuilder.Sparks);
        }

        static void BuildUi(NetworkBootstrap bootstrap, GameContext context, FireSystem fire)
        {
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var canvasGo = new GameObject("UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var resources = new DefaultControls.Resources();

            // HUD першим — меню малюються поверх нього.
            BuildHud(canvasGo.transform, context, fire, font);

            var connectPanel = CreatePanel(canvasGo.transform, "ConnectPanel", new Vector2(460f, 360f));
            CreateLabel(connectPanel, "Title", "FireDemo", 44, font);
            var addressInput = DefaultControls.CreateInputField(resources).GetComponent<InputField>();
            addressInput.name = "AddressInput";
            ((Text)addressInput.placeholder).text = "Host IP (e.g. 192.168.1.10)";
            AddToLayout(addressInput.gameObject, connectPanel, font);
            var hostButton = CreateButton(connectPanel, "HostButton", "Host", font, resources);
            var joinButton = CreateButton(connectPanel, "JoinButton", "Join", font, resources);
            var status = CreateLabel(connectPanel, "Status", "Offline", 22, font);

            var pausePanel = CreatePanel(canvasGo.transform, "PausePanel", new Vector2(360f, 260f));
            CreateLabel(pausePanel, "Title", "Paused", 40, font);
            var resumeButton = CreateButton(pausePanel, "ResumeButton", "Resume", font, resources);
            var leaveButton = CreateButton(pausePanel, "LeaveButton", "Leave", font, resources);
            pausePanel.gameObject.SetActive(false);

            var fpsLabel = CreateLabel(canvasGo.transform, "FpsCounter", "FPS --", 22, font);
            fpsLabel.alignment = TextAnchor.UpperLeft;
            var fpsRect = fpsLabel.rectTransform;
            fpsRect.anchorMin = fpsRect.anchorMax = fpsRect.pivot = new Vector2(0f, 1f);
            fpsRect.anchoredPosition = new Vector2(12f, -8f);
            fpsRect.sizeDelta = new Vector2(400f, 32f);
            var fpsCounter = fpsLabel.gameObject.AddComponent<FpsCounter>();
            SetRef(fpsCounter, "_label", fpsLabel);

            var menu = canvasGo.AddComponent<ConnectionMenu>();
            SetRef(menu, "_bootstrap", bootstrap);
            SetRef(menu, "_connectPanel", connectPanel.gameObject);
            SetRef(menu, "_addressInput", addressInput);
            SetRef(menu, "_hostButton", hostButton);
            SetRef(menu, "_joinButton", joinButton);
            SetRef(menu, "_statusText", status);
            SetRef(menu, "_pausePanel", pausePanel.gameObject);
            SetRef(menu, "_resumeButton", resumeButton);
            SetRef(menu, "_leaveButton", leaveButton);
        }

        static void BuildHud(Transform canvas, GameContext context, FireSystem fire, Font font)
        {
            var root = new GameObject("HUD", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(canvas, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;

            var crosshair = new GameObject("Crosshair", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            crosshair.SetParent(root, false);
            crosshair.sizeDelta = new Vector2(6f, 6f);
            crosshair.GetComponent<Image>().raycastTarget = false;

            var targetPrompt = HudText(root, "TargetPrompt", 26, font, new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(900f, 80f), TextAnchor.UpperCenter);
            var heldPrompt = HudText(root, "HeldPrompt", 22, font, new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(900f, 70f), TextAnchor.LowerCenter);
            var timer = HudText(root, "Timer", 40, font, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(300f, 50f), TextAnchor.MiddleCenter);
            var status = HudText(root, "Status", 24, font, new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(900f, 40f), TextAnchor.MiddleCenter);

            // Смужка заряду кидка під прицілом.
            var chargeRoot = new GameObject("ThrowCharge", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            chargeRoot.SetParent(root, false);
            chargeRoot.anchoredPosition = new Vector2(0f, -40f);
            chargeRoot.sizeDelta = new Vector2(160f, 8f);
            var chargeBg = chargeRoot.GetComponent<Image>();
            chargeBg.color = new Color(0f, 0f, 0f, 0.5f);
            chargeBg.raycastTarget = false;
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            fill.SetParent(chargeRoot, false);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.pivot = new Vector2(0f, 0.5f);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            var fillImage = fill.GetComponent<Image>();
            fillImage.color = new Color(1f, 0.55f, 0.15f);
            fillImage.raycastTarget = false;

            // Смужка напору шланга — під смужкою кидка.
            var gaugeRoot = new GameObject("ToolGauge", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            gaugeRoot.SetParent(root, false);
            gaugeRoot.anchoredPosition = new Vector2(0f, -54f);
            gaugeRoot.sizeDelta = new Vector2(200f, 10f);
            var gaugeBg = gaugeRoot.GetComponent<Image>();
            gaugeBg.color = new Color(0f, 0f, 0f, 0.5f);
            gaugeBg.raycastTarget = false;
            var gaugeFill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            gaugeFill.SetParent(gaugeRoot, false);
            gaugeFill.anchorMin = Vector2.zero;
            gaugeFill.anchorMax = Vector2.one;
            gaugeFill.pivot = new Vector2(0f, 0.5f);
            gaugeFill.offsetMin = gaugeFill.offsetMax = Vector2.zero;
            var gaugeImage = gaugeFill.GetComponent<Image>();
            gaugeImage.color = new Color(0.3f, 0.65f, 1f);
            gaugeImage.raycastTarget = false;
            gaugeRoot.gameObject.SetActive(false);

            // Здоров'я і захист костюма — зліва внизу; повідомлення гравцю — під прицілом.
            var vitals = new GameObject("Vitals", typeof(RectTransform)).GetComponent<RectTransform>();
            vitals.SetParent(root, false);
            vitals.anchorMin = vitals.anchorMax = vitals.pivot = Vector2.zero;
            vitals.anchoredPosition = new Vector2(30f, 30f);
            vitals.sizeDelta = new Vector2(320f, 60f);
            var healthFill = HudBar(vitals, "Health", new Vector2(0f, 34f), new Color(0.85f, 0.2f, 0.2f));
            var protectionFill = HudBar(vitals, "SuitProtection", new Vector2(0f, 0f), new Color(0.25f, 0.7f, 1f));
            var playerMessage = HudText(root, "PlayerMessage", 28, font, new Vector2(0.5f, 0.5f), new Vector2(0f, -150f),
                new Vector2(1200f, 50f), TextAnchor.MiddleCenter);

            // Інвентар — 3 слоти справа внизу.
            var inventory = new GameObject("Inventory", typeof(RectTransform)).GetComponent<RectTransform>();
            inventory.SetParent(root, false);
            inventory.anchorMin = inventory.anchorMax = inventory.pivot = new Vector2(1f, 0f);
            inventory.anchoredPosition = new Vector2(-30f, 30f);
            inventory.sizeDelta = new Vector2(3 * 150f + 2 * 8f, 56f);
            var slotBackgrounds = new Image[3];
            var slotLabels = new Text[3];
            for (int i = 0; i < 3; i++)
            {
                var slot = new GameObject($"Slot{i + 1}", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
                slot.SetParent(inventory, false);
                slot.anchorMin = slot.anchorMax = slot.pivot = Vector2.zero;
                slot.anchoredPosition = new Vector2(i * 158f, 0f);
                slot.sizeDelta = new Vector2(150f, 56f);
                slotBackgrounds[i] = slot.GetComponent<Image>();
                slotBackgrounds[i].color = new Color(0f, 0f, 0f, 0.55f);
                slotBackgrounds[i].raycastTarget = false;
                slotLabels[i] = HudText(slot, "Label", 20, font, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(140f, 50f), TextAnchor.MiddleCenter);
            }

            var resultsPanel = CreatePanel(root, "ResultsPanel", new Vector2(520f, 240f));
            var resultsText = CreateLabel(resultsPanel, "ResultsText", "", 34, font);
            resultsText.GetComponent<LayoutElement>().preferredHeight = 200f;
            resultsPanel.gameObject.SetActive(false);

            var hud = canvas.gameObject.AddComponent<Hud>();
            SetRef(hud, "_context", context);
            SetRef(hud, "_root", root.gameObject);
            SetRef(hud, "_crosshair", crosshair.gameObject);
            SetRef(hud, "_targetPrompt", targetPrompt);
            SetRef(hud, "_heldPrompt", heldPrompt);
            SetRef(hud, "_timer", timer);
            SetRef(hud, "_status", status);
            SetRef(hud, "_chargeFill", fill);
            SetRef(hud, "_chargeRoot", chargeRoot.gameObject);
            SetRef(hud, "_gaugeFill", gaugeFill);
            SetRef(hud, "_gaugeRoot", gaugeRoot.gameObject);
            SetRef(hud, "_resultsPanel", resultsPanel.gameObject);
            SetRef(hud, "_resultsText", resultsText);
            SetRef(hud, "_fire", fire);
            SetRef(hud, "_vitalsRoot", vitals.gameObject);
            SetRef(hud, "_healthFill", healthFill);
            SetRef(hud, "_protectionFill", protectionFill);
            SetRef(hud, "_playerMessage", playerMessage);
            SetRef(hud, "_inventoryRoot", inventory.gameObject);
            SetRefs(hud, "_slotBackgrounds", slotBackgrounds);
            SetRefs(hud, "_slotLabels", slotLabels);
        }

        /// <summary>Смужка (фон + заливка, pivot зліва): повертає заливку, масштаб по X = значення.</summary>
        static RectTransform HudBar(RectTransform parent, string name, Vector2 position, Color color)
        {
            var bg = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            bg.SetParent(parent, false);
            bg.anchorMin = bg.anchorMax = bg.pivot = Vector2.zero;
            bg.anchoredPosition = position;
            bg.sizeDelta = new Vector2(320f, 22f);
            var bgImage = bg.GetComponent<Image>();
            bgImage.color = new Color(0f, 0f, 0f, 0.55f);
            bgImage.raycastTarget = false;

            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            fill.SetParent(bg, false);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.pivot = new Vector2(0f, 0.5f);
            fill.offsetMin = new Vector2(3f, 3f);
            fill.offsetMax = new Vector2(-3f, -3f);
            var fillImage = fill.GetComponent<Image>();
            fillImage.color = color;
            fillImage.raycastTarget = false;
            return fill;
        }

        static Text HudText(Transform parent, string name, int size, Font font, Vector2 anchor, Vector2 position,
            Vector2 box, TextAnchor alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = box;
            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = Color.white;
            text.raycastTarget = false;
            go.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
            return text;
        }

        static RectTransform CreatePanel(Transform parent, string name, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            go.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);

            var layout = go.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 20, 20);
            layout.spacing = 12f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return rect;
        }

        static Text CreateLabel(Transform parent, string name, string text, int size, Font font)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var label = go.GetComponent<Text>();
            label.text = text;
            label.fontSize = size;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            AddToLayout(go, parent, font, size + 16f);
            return label;
        }

        static Button CreateButton(Transform parent, string name, string text, Font font, DefaultControls.Resources resources)
        {
            var go = DefaultControls.CreateButton(resources);
            go.name = name;
            var label = go.GetComponentInChildren<Text>(true);
            label.text = text;
            label.fontSize = 26;
            AddToLayout(go, parent, font);
            return go.GetComponent<Button>();
        }

        static void AddToLayout(GameObject go, Transform parent, Font font, float height = 50f)
        {
            go.transform.SetParent(parent, false);
            go.AddComponent<LayoutElement>().preferredHeight = height;
            foreach (var t in go.GetComponentsInChildren<Text>(true))
            {
                t.font = font;
                if (t.fontSize < 20) t.fontSize = 22;
            }
        }

        // ---------- Утиліти ----------

        static Camera FindSceneCamera(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var go in scene.GetRootGameObjects())
            {
                var cam = go.GetComponentInChildren<Camera>(true);
                if (cam != null && go.CompareTag("MainCamera")) return cam;
            }
            return null;
        }

        static T LoadOrCreateAsset<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        static Material LoadOrCreateMaterial(string path, Color color)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            material = new Material(shader) { color = color };
            material.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field) ?? throw new ArgumentException($"{target.GetType().Name}.{field} not found");
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetRefs(Object target, string field, params Object[] values)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field) ?? throw new ArgumentException($"{target.GetType().Name}.{field} not found");
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
