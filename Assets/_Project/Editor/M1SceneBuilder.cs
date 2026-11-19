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
    /// Збирає сцену M1: конфіги, матеріали, префаб гравця, NetworkManager, точки спавну,
    /// сіру підлогу, меню підключення. Ідемпотентний: перезбирає свої об'єкти, не чіпаючи
    /// камеру і світло. Запуск: меню FireDemo/Setup/Build M1 Scene (або через MCP).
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

        [MenuItem("FireDemo/Setup/Build M1 Scene")]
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
            var floorMaterial = LoadOrCreateMaterial(Root + "/Materials/Floor.mat", new Color(0.55f, 0.55f, 0.55f));
            var propMaterial = LoadOrCreateMaterial(Root + "/Materials/Prop.mat", new Color(0.75f, 0.6f, 0.45f));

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
            // Камера меню: огляд майданчика, поки гравця ще немає.
            camera.transform.SetPositionAndRotation(new Vector3(0f, 7f, -11f), Quaternion.Euler(28f, 0f, 0f));
            camera.nearClipPlane = 0.05f;

            BuildLevel(floorMaterial, propMaterial);
            var spawnPoints = BuildSpawnPoints();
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

        static void BuildLevel(Material floorMaterial, Material propMaterial)
        {
            var level = new GameObject("Level").transform;

            // Масштаб: 1 unit = 1 m. Верх підлоги — на y = 0.
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(level, false);
            floor.transform.localPosition = new Vector3(0f, -0.1f, 0f);
            floor.transform.localScale = new Vector3(30f, 0.2f, 30f);
            floor.GetComponent<MeshRenderer>().sharedMaterial = floorMaterial;
            floor.isStatic = true;

            // Ящик 1×1×1 m — орієнтир масштабу і для стрибка.
            var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crate.name = "Crate";
            crate.transform.SetParent(level, false);
            crate.transform.localPosition = new Vector3(4f, 0.5f, 4f);
            crate.GetComponent<MeshRenderer>().sharedMaterial = propMaterial;
            crate.isStatic = true;

            // Низька балка: прохід 1.3 m — стоячи не пройти, присівши — можна.
            var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
            beam.name = "LowBeam";
            beam.transform.SetParent(level, false);
            beam.transform.localPosition = new Vector3(-5f, 1.45f, 0f);
            beam.transform.localScale = new Vector3(1f, 0.3f, 3f);
            beam.GetComponent<MeshRenderer>().sharedMaterial = propMaterial;
            beam.isStatic = true;

            foreach (float z in new[] { -1.5f, 1.5f })
            {
                foreach (float x in new[] { -5.45f, -4.55f })
                {
                    var post = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    post.name = "BeamPost";
                    post.transform.SetParent(level, false);
                    post.transform.localPosition = new Vector3(x, 0.65f, z);
                    post.transform.localScale = new Vector3(0.1f, 1.3f, 0.1f);
                    post.GetComponent<MeshRenderer>().sharedMaterial = propMaterial;
                    post.isStatic = true;
                }
            }
        }

        static Transform[] BuildSpawnPoints()
        {
            var parent = new GameObject("SpawnPoints").transform;
            var points = new Transform[4];
            for (int i = 0; i < points.Length; i++)
            {
                // Коло радіусом 3 m, обличчям до центру.
                float angle = i * 90f;
                var dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                var point = new GameObject($"SpawnPoint{i}").transform;
                point.SetParent(parent, false);
                point.position = dir * 3f + Vector3.up * 0.05f;
                point.rotation = Quaternion.LookRotation(-dir, Vector3.up);
                points[i] = point;
            }
            return points;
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
