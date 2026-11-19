using System;
using System.Collections.Generic;
using FireDemo.Core;
using FireDemo.Net;
using FireDemo.Player;
using FireDemo.UI;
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
        static readonly string[] BuiltRoots = { "[Network]", "Level", "SpawnPoints", "UI", "EventSystem" };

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
            var lanConfig = LoadOrCreateAsset<LanConfig>(Root + "/Settings/LanConfig.asset");
            var playerMaterial = LoadOrCreateMaterial(Root + "/Materials/Player.mat", Color.white);
            var visorMaterial = LoadOrCreateMaterial(Root + "/Materials/PlayerVisor.mat", new Color(0.1f, 0.1f, 0.12f));

            var playerPrefab = BuildPlayerPrefab(movementConfig, actions, playerMaterial, visorMaterial);
            var prefabsList = RegisterNetworkPrefab(playerPrefab);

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

            GreyboxLevelBuilder.BuildLevel();
            var spawnPoints = GreyboxLevelBuilder.BuildSpawnPoints();
            var bootstrap = BuildNetwork(playerPrefab, prefabsList, lanConfig, camera, spawnPoints);
            BuildUi(bootstrap);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[Setup] M1 scene built");
        }

        // ---------- Префаб гравця ----------

        static GameObject BuildPlayerPrefab(PlayerMovementConfig config, InputActionAsset actions,
            Material bodyMaterial, Material visorMaterial)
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

                // Рух owner-authoritative; синхронізуємо позицію і yaw, без масштабу.
                var nt = root.AddComponent<NetworkTransform>();
                nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
                nt.SyncRotAngleX = false;
                nt.SyncRotAngleZ = false;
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

                var input = root.AddComponent<PlayerInputReader>();
                SetRef(input, "_actions", actions);

                var controller = root.AddComponent<PlayerController>();
                SetRef(controller, "_config", config);
                SetRef(controller, "_input", input);
                SetRef(controller, "_head", head);
                SetRef(controller, "_body", body.transform);

                var playerCamera = root.AddComponent<PlayerCamera>();
                SetRef(playerCamera, "_controller", controller);
                SetRef(playerCamera, "_input", input);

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

        static NetworkBootstrap BuildNetwork(GameObject playerPrefab, NetworkPrefabsList prefabsList,
            LanConfig lanConfig, Camera camera, Transform[] spawnPoints)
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

            var bootstrap = go.AddComponent<NetworkBootstrap>();
            SetRef(bootstrap, "_config", lanConfig);
            SetRef(bootstrap, "_context", context);
            return bootstrap;
        }

        static void BuildUi(NetworkBootstrap bootstrap)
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
