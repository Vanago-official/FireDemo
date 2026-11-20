using System.Collections.Generic;
using FireDemo.Axe;
using FireDemo.Electric;
using FireDemo.Extinguish;
using FireDemo.Fire;
using FireDemo.Hose;
using FireDemo.Interaction;
using FireDemo.Water;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Сіра тестова локація з примітивів (1 unit = 1 m): двір з парканом, одноповерховий
    /// будинок (коридор + 3 кімнати) з дверима, вікнами, шафками й вимикачами, заглушка
    /// пожежної машини, тестовий куток контролера, точки спавну предметів (PropPoints).
    /// Викликається з <see cref="M1SceneBuilder"/>; сама сцену не зберігає.
    /// </summary>
    public sealed class GreyboxLevelBuilder
    {
        const string Root = "Assets/_Project";
        const string ConfigPath = Root + "/Settings/GreyboxConfig.asset";
        const string OpenableConfigPath = Root + "/Settings/OpenableConfig.asset";

        /// <summary>Назва групи з точками спавну предметів. Ім'я точки: "&lt;Prefab&gt;_&lt;n&gt;".</summary>
        public const string PropPointsName = "PropPoints";

        /// <summary>Назва групи з вузлами вогню (<see cref="FireNode"/>).</summary>
        public const string FireNodesName = "FireNodes";

        /// <summary>Шлях (від кореня Level) до точки біля швидкої, куди несуть збитого товариша.</summary>
        public const string AmbulancePointPath = "Yard/AmbulancePoint";

        // Електрика (шляхи від кореня Level).
        public const string HousePanelPath = "Electric/HousePanel";
        public const string PolePanelPath = "Electric/PolePanel";
        public const string WireAnchorPath = "Electric/WireAnchor";
        public const string ElectricGroupName = "Electric";
        public const string WaterSourcesName = "WaterSources";
        public const string HoseConnectorsName = "HoseConnectors";

        // Будинок: x -6..6, z 2..11 (вхід з півдня, з боку спавну).
        const float HouseMinX = -6f, HouseMaxX = 6f, HouseMinZ = 2f, HouseMaxZ = 11f;
        const float CorridorHalfWidth = 1f;

        Material _ground, _floor, _wall, _accent, _roof, _leaf, _window;
        GreyboxConfig _config;
        OpenableConfig _openableConfig;
        ElectricConfig _electricConfig;
        Transform _root;

        public static GreyboxConfig LoadOrCreateConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<GreyboxConfig>(ConfigPath);
            if (config != null) return config;
            config = ScriptableObject.CreateInstance<GreyboxConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
            return config;
        }

        /// <summary>Будує корінь "Level" у активній сцені.</summary>
        public static Transform BuildLevel() => new GreyboxLevelBuilder().Build();

        /// <summary>
        /// Чотири точки спавну у дворі біля «машини», обличчям до будинку (+z).
        /// </summary>
        public static Transform[] BuildSpawnPoints()
        {
            var parent = new GameObject("SpawnPoints").transform;
            var positions = new[]
            {
                new Vector3(-5.5f, 0.05f, -10f),
                new Vector3(-4f, 0.05f, -10f),
                new Vector3(-5.5f, 0.05f, -7f),
                new Vector3(-4f, 0.05f, -7f),
            };
            var points = new Transform[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                var point = new GameObject($"SpawnPoint{i}").transform;
                point.SetParent(parent, false);
                point.SetPositionAndRotation(positions[i], Quaternion.identity);
                points[i] = point;
            }
            return points;
        }

        // Екземпляр лише тримає матеріали і конфіг під час одного білду.
        GreyboxLevelBuilder() { }

        Transform Build()
        {
            _config = LoadOrCreateConfig();
            _ground = LoadOrCreateMaterial("Greybox_Ground", new Color(0.40f, 0.41f, 0.40f));
            _floor = LoadOrCreateMaterial("Greybox_Floor", new Color(0.58f, 0.57f, 0.55f));
            _wall = LoadOrCreateMaterial("Greybox_Wall", new Color(0.78f, 0.78f, 0.78f));
            _accent = LoadOrCreateMaterial("Greybox_Accent", new Color(0.50f, 0.53f, 0.58f));
            _roof = LoadOrCreateMaterial("Greybox_Roof", new Color(0.32f, 0.32f, 0.34f));
            _leaf = LoadOrCreateMaterial("Greybox_Door", new Color(0.55f, 0.45f, 0.38f));
            _window = LoadOrCreateMaterial("Greybox_Window", new Color(0.62f, 0.72f, 0.82f));
            _openableConfig = AssetDatabase.LoadAssetAtPath<OpenableConfig>(OpenableConfigPath);
            if (_openableConfig == null)
            {
                _openableConfig = ScriptableObject.CreateInstance<OpenableConfig>();
                AssetDatabase.CreateAsset(_openableConfig, OpenableConfigPath);
            }

            _electricConfig = AssetDatabase.LoadAssetAtPath<ElectricConfig>(Root + "/Settings/ElectricConfig.asset");
            if (_electricConfig == null)
            {
                _electricConfig = ScriptableObject.CreateInstance<ElectricConfig>();
                AssetDatabase.CreateAsset(_electricConfig, Root + "/Settings/ElectricConfig.asset");
            }

            _root = new GameObject("Level").transform;
            BuildYard();
            BuildHouse();
            BuildFireNodes();
            BuildElectric();
            BuildWaterSources();
            BuildHoseConnectors();
            BuildBoards();
            BuildTestCorner();
            BuildPropPoints();
            return _root;
        }

        // ---------- Двір ----------

        void BuildYard()
        {
            var yard = Group("Yard");
            float half = _config.YardSize * 0.5f;

            // Земля трохи ширша за паркан. Верх — y = 0.
            Box(yard, "Ground", new Vector3(0f, -0.1f, 0f), new Vector3(_config.YardSize + 4f, 0.2f, _config.YardSize + 4f), _ground);

            float h = _config.FenceHeight, t = _config.FenceThickness;
            float gateStart = half - _config.GateWidth * 0.5f;
            Wall(yard, "FenceSouth", new Vector2(-half, -half), new Vector2(half, -half), h, t, _accent, true,
                new WallOpening(gateStart, _config.GateWidth, 0f, h));
            Wall(yard, "FenceNorth", new Vector2(-half, half), new Vector2(half, half), h, t, _accent, true);
            Wall(yard, "FenceWest", new Vector2(-half, -half), new Vector2(-half, half), h, t, _accent, true);
            Wall(yard, "FenceEast", new Vector2(half, -half), new Vector2(half, half), h, t, _accent, true);

            // Заглушка пожежної машини: 3 × 2.5 × 7 m.
            Box(yard, "FireTruckPlaceholder", new Vector3(-8f, 1.25f, -8f), new Vector3(3f, 2.5f, 7f), _accent);

            // Швидка (заглушка) у південно-східному куті двору; точка — біля бічних дверей, обличчям у двір.
            var ambulanceMaterial = LoadOrCreateMaterial("Greybox_Ambulance", new Color(0.92f, 0.92f, 0.9f));
            Box(yard, "AmbulancePlaceholder", new Vector3(9f, 1.2f, -9f), new Vector3(2.4f, 2.4f, 5.5f), ambulanceMaterial);
            var ambulancePoint = new GameObject("AmbulancePoint").transform;
            ambulancePoint.SetParent(yard, false);
            ambulancePoint.SetPositionAndRotation(new Vector3(7f, 0.05f, -9f), Quaternion.Euler(0f, -90f, 0f));
        }

        // ---------- Будинок ----------

        void BuildHouse()
        {
            var house = Group("House");
            float h = _config.WallHeight, t = _config.WallThickness;
            float width = HouseMaxX - HouseMinX, depth = HouseMaxZ - HouseMinZ;
            var center = new Vector3((HouseMinX + HouseMaxX) * 0.5f, 0f, (HouseMinZ + HouseMaxZ) * 0.5f);

            // Підлога на 1 см вище землі — без z-fighting.
            Box(house, "Floor", center + new Vector3(0f, -0.01f, 0f), new Vector3(width, 0.04f, depth), _floor);
            Box(house, "Roof", center + new Vector3(0f, h + _config.RoofThickness * 0.5f, 0f),
                new Vector3(width + t, _config.RoofThickness, depth + t), _roof);

            // Зовнішні стіни. Позиції прорізів — від початку стіни (мінімальна x або z).
            // Кут стулки: для вікон знак задає бік (назовні); двері відчиняються від гравця.
            WallWithLeaves(house, "WallFront", new Vector2(HouseMinX, HouseMinZ), new Vector2(HouseMaxX, HouseMinZ), true,
                (Window(2.5f), 80f), (Door(width * 0.5f), -95f), (Window(width - 2.5f), 80f));
            WallWithLeaves(house, "WallBack", new Vector2(HouseMinX, HouseMaxZ), new Vector2(HouseMaxX, HouseMaxZ), true,
                (Window(2.5f), -80f), (Door(width * 0.5f), 95f), (Window(width - 2.5f), -80f));
            WallWithLeaves(house, "WallWest", new Vector2(HouseMinX, HouseMinZ), new Vector2(HouseMinX, HouseMaxZ), true,
                (Window(2f), -80f), (Window(7f), -80f));
            WallWithLeaves(house, "WallEast", new Vector2(HouseMaxX, HouseMinZ), new Vector2(HouseMaxX, HouseMaxZ), true,
                (Window(3f), 80f), (Window(6f), 80f));

            // Коридор x -1..1 від переднього до заднього входу; ліворуч 2 кімнати, праворуч 1 велика.
            float midZ = center.z;
            WallWithLeaves(house, "CorridorWest", new Vector2(-CorridorHalfWidth, HouseMinZ), new Vector2(-CorridorHalfWidth, HouseMaxZ), false,
                (Door(2f), -95f), (Door(7f), -95f));
            WallWithLeaves(house, "CorridorEast", new Vector2(CorridorHalfWidth, HouseMinZ), new Vector2(CorridorHalfWidth, HouseMaxZ), false,
                (Door(depth * 0.5f), 95f));
            Wall(house, "WestDivider", new Vector2(HouseMinX, midZ), new Vector2(-CorridorHalfWidth, midZ), h, t, _wall, false);

            // Шафки (дверцята відчиняються) — по одній у західній південній і східній кімнатах.
            Cabinet(house, "CabinetWest", new Vector3(HouseMinX + t * 0.5f + 0.27f, 0f, 5.5f), 90f);
            Cabinet(house, "CabinetEast", new Vector3(HouseMaxX - t * 0.5f - 0.27f, 0f, 10f), -90f);

            // Світло в кімнатах + вимикачі біля дверей з боку кімнати.
            float wallFace = CorridorHalfWidth + t * 0.5f + 0.01f;
            Room(house, "RoomSouthWest", new Vector3(-3.5f, 2.5f, (HouseMinZ + midZ) * 0.5f),
                new Vector3(-wallFace, 1.2f, 4.8f), Vector3.left);
            Room(house, "RoomNorthWest", new Vector3(-3.5f, 2.5f, (midZ + HouseMaxZ) * 0.5f),
                new Vector3(-wallFace, 1.2f, 9.8f), Vector3.left);
            Room(house, "RoomEast", new Vector3(3.5f, 2.5f, midZ),
                new Vector3(wallFace, 1.2f, midZ + 0.8f), Vector3.right);
        }

        /// <summary>Стіна з прорізами, у кожному з яких — стулка, що відчиняється.</summary>
        void WallWithLeaves(Transform parent, string name, Vector2 from, Vector2 to, bool extendEnds,
            params (WallOpening opening, float openAngle)[] openings)
        {
            var list = new WallOpening[openings.Length];
            for (int i = 0; i < openings.Length; i++) list[i] = openings[i].opening;
            Wall(parent, name, from, to, _config.WallHeight, _config.WallThickness, _wall, extendEnds, list);

            for (int i = 0; i < openings.Length; i++)
            {
                var o = openings[i].opening;
                bool isDoor = o.Bottom <= 0.001f;
                var leaf = Leaf(parent, $"{(isDoor ? "Door" : "Window")}_{name}_{i}", from, to, o, openings[i].openAngle,
                    isDoor ? "door" : "window", isDoor ? _leaf : _window, pushAway: isDoor);
                // Сокирою: скло вікна — 1 удар (лише скалки), двері — 3 (5 дощок-уламків).
                var mesh = leaf.GetComponentInChildren<MeshRenderer>();
                if (isDoor) AddBreakable(leaf, "door", 3, mesh, mesh.GetComponent<Collider>(), SprayVfxBuilder.WoodChips, fragments: 5);
                else AddBreakable(leaf, "window", 1, mesh, mesh.GetComponent<Collider>(), SprayVfxBuilder.GlassShards);
            }
        }

        /// <summary>
        /// Стулка в прорізі: мережевий об'єкт <see cref="Openable"/>, шарнір на початку прорізу.
        /// </summary>
        GameObject Leaf(Transform parent, string name, Vector2 from, Vector2 to, WallOpening o, float openAngle,
            string displayName, Material material, bool pushAway)
        {
            var dir2 = (to - from).normalized;
            var dir = new Vector3(dir2.x, 0f, dir2.y);
            var rotation = Quaternion.Euler(0f, -Mathf.Atan2(dir.z, dir.x) * Mathf.Rad2Deg, 0f);
            var hingePosition = new Vector3(from.x, 0f, from.y) + dir * o.Start + Vector3.up * o.Bottom;

            float gap = 0.02f;
            var size = new Vector3(o.Width - gap * 2f, (o.Top - o.Bottom) - gap * 2f, 0.05f);
            return CreateOpenable(parent, name, hingePosition, rotation, new Vector3(gap, gap, 0f), size,
                openAngle, displayName, material, pushAway);
        }

        /// <summary>
        /// Створює мережевий об'єкт: корінь (NetworkObject + Openable) → Hinge → Leaf (куб).
        /// Стулка простягається від шарніра вздовж локальної осі X.
        /// </summary>
        GameObject CreateOpenable(Transform parent, string name, Vector3 hingePosition, Quaternion rotation,
            Vector3 leafOffset, Vector3 leafSize, float openAngle, string displayName, Material material,
            bool pushAway = false)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(hingePosition, rotation);
            root.AddComponent<NetworkObject>();

            var hinge = new GameObject("Hinge").transform;
            hinge.SetParent(root.transform, false);

            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaf.name = "Leaf";
            leaf.transform.SetParent(hinge, false);
            leaf.transform.localPosition = leafOffset + new Vector3(leafSize.x * 0.5f, leafSize.y * 0.5f, 0f);
            leaf.transform.localScale = leafSize;
            leaf.GetComponent<MeshRenderer>().sharedMaterial = material;

            var openable = root.AddComponent<Openable>();
            // Шарнір — кінематичне тіло: стулка штовхає предмети, удари тіл розгойдують її (OpenableContact),
            // а для вогню вона лишається перешкодою (FireSystem пропускає лише некінематичні тіла).
            var hingeBody = hinge.gameObject.AddComponent<Rigidbody>();
            hingeBody.isKinematic = true;
            hingeBody.interpolation = RigidbodyInterpolation.Interpolate;
            var contact = hinge.gameObject.AddComponent<OpenableContact>();
            var contactSo = new SerializedObject(contact);
            contactSo.FindProperty("_openable").objectReferenceValue = openable;
            contactSo.ApplyModifiedPropertiesWithoutUndo();

            var so = new SerializedObject(openable);
            so.FindProperty("_config").objectReferenceValue = _openableConfig;
            so.FindProperty("_hinge").objectReferenceValue = hinge;
            so.FindProperty("_hingeBody").objectReferenceValue = hingeBody;
            so.FindProperty("_openAngle").floatValue = openAngle;
            so.FindProperty("_displayName").stringValue = displayName;
            so.FindProperty("_pushAway").boolValue = pushAway;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Стулка желейна: від удару й ляскання об упор труситься.
            var jellyConfig = AssetDatabase.LoadAssetAtPath<FireDemo.Jelly.JellyConfig>(Root + "/Settings/JellyConfig.asset");
            if (jellyConfig != null)
            {
                var jelly = new SerializedObject(root.AddComponent<FireDemo.Jelly.JellyBody>());
                jelly.FindProperty("_config").objectReferenceValue = jellyConfig;
                jelly.ApplyModifiedPropertiesWithoutUndo();
            }
            return root;
        }

        /// <summary>
        /// Шафка 0.8 × 1.8 × 0.5 m з полицею; дверцята — <see cref="Openable"/>.
        /// position — центр основи, yaw — куди дивиться фасад.
        /// </summary>
        void Cabinet(Transform parent, string name, Vector3 position, float yaw)
        {
            const float w = 0.8f, h = 1.8f, d = 0.5f, t = 0.03f;
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            var body = new GameObject(name).transform;
            body.SetParent(parent, false);
            body.SetPositionAndRotation(position, rotation);

            void Panel(string n, Vector3 local, Vector3 size) =>
                Box(body, n, body.TransformPoint(local), size, _accent, rotation);

            Panel("Back", new Vector3(0f, h * 0.5f, -d * 0.5f + t * 0.5f), new Vector3(w, h, t));
            Panel("Left", new Vector3(-w * 0.5f + t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d));
            Panel("Right", new Vector3(w * 0.5f - t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d));
            Panel("Top", new Vector3(0f, h - t * 0.5f, 0f), new Vector3(w, t, d));
            Panel("Bottom", new Vector3(0f, t * 0.5f, 0f), new Vector3(w, t, d));
            Panel("Shelf", new Vector3(0f, h * 0.5f, 0f), new Vector3(w - t * 2f, t, d - t));

            // Шарнір — лівий передній край; дверцята відчиняються назовні (−кут).
            var hingePosition = body.TransformPoint(new Vector3(-w * 0.5f, 0f, d * 0.5f + t * 0.5f));
            var door = CreateOpenable(body, "CabinetDoor", hingePosition, rotation, Vector3.zero,
                new Vector3(w, h, t), -100f, "cabinet", _leaf);
            // Дверцята шафки — 2 удари сокирою.
            var doorMesh = door.GetComponentInChildren<MeshRenderer>();
            AddBreakable(door, "cabinet door", 2, doorMesh, doorMesh.GetComponent<Collider>(), SprayVfxBuilder.WoodChips, fragments: 3);
        }

        /// <summary>Точкове світло кімнати + вимикач на стіні.</summary>
        void Room(Transform parent, string name, Vector3 lightPosition, Vector3 switchPosition, Vector3 switchNormal)
        {
            var lightGo = new GameObject($"{name}_Light");
            lightGo.transform.SetParent(parent, false);
            lightGo.transform.position = lightPosition;
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 7f;
            light.intensity = 3f;
            light.color = new Color(1f, 0.92f, 0.8f);
            light.shadows = LightShadows.None;

            var root = new GameObject($"{name}_Switch");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(switchPosition, Quaternion.LookRotation(switchNormal, Vector3.up));
            root.AddComponent<NetworkObject>();

            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "Plate";
            plate.transform.SetParent(root.transform, false);
            plate.transform.localScale = new Vector3(0.12f, 0.18f, 0.02f);
            plate.GetComponent<MeshRenderer>().sharedMaterial = _wall;

            var rocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rocker.name = "Rocker";
            Object.DestroyImmediate(rocker.GetComponent<Collider>());
            rocker.transform.SetParent(root.transform, false);
            rocker.transform.localPosition = new Vector3(0f, 0f, 0.015f);
            rocker.transform.localScale = new Vector3(0.05f, 0.08f, 0.02f);
            rocker.GetComponent<MeshRenderer>().sharedMaterial = _leaf;

            var lightSwitch = root.AddComponent<LightSwitch>();
            var so = new SerializedObject(lightSwitch);
            so.FindProperty("_initialState").boolValue = true;
            so.FindProperty("_rocker").objectReferenceValue = rocker.transform;
            var lights = so.FindProperty("_lights");
            lights.arraySize = 1;
            lights.GetArrayElementAtIndex(0).objectReferenceValue = light;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------- Вузли вогню ----------

        /// <summary>
        /// Сітка вузлів на підлозі кожної кімнати й коридору + по вузлу в шафках
        /// (більше палива). Стіни між вузлами блокують поширення вже в runtime.
        /// </summary>
        void BuildFireNodes()
        {
            var group = Group(FireNodesName);
            float midZ = (HouseMinZ + HouseMaxZ) * 0.5f;
            int index = 0;

            void Node(Vector3 position, float fuelScale = 1f)
            {
                var go = new GameObject($"FireNode_{index++}");
                go.transform.SetParent(group, false);
                go.transform.position = position;
                var node = go.AddComponent<FireNode>();
                if (!Mathf.Approximately(fuelScale, 1f))
                {
                    var so = new SerializedObject(node);
                    so.FindProperty("_fuelScale").floatValue = fuelScale;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            void Grid(float minX, float maxX, float minZ, float maxZ)
            {
                float inset = _config.FireNodeInset, step = _config.FireNodeSpacing;
                minX += inset; maxX -= inset; minZ += inset; maxZ -= inset;
                int nx = Mathf.Max(1, Mathf.FloorToInt((maxX - minX) / step) + 1);
                int nz = Mathf.Max(1, Mathf.FloorToInt((maxZ - minZ) / step) + 1);
                // Сітку центруємо в прямокутнику.
                float x0 = (minX + maxX) * 0.5f - (nx - 1) * step * 0.5f;
                float z0 = (minZ + maxZ) * 0.5f - (nz - 1) * step * 0.5f;
                for (int ix = 0; ix < nx; ix++)
                for (int iz = 0; iz < nz; iz++)
                    Node(new Vector3(x0 + ix * step, 0.15f, z0 + iz * step));
            }

            Grid(HouseMinX, -CorridorHalfWidth, HouseMinZ, midZ);           // південно-західна
            Grid(HouseMinX, -CorridorHalfWidth, midZ, HouseMaxZ);           // північно-західна
            Grid(CorridorHalfWidth, HouseMaxX, HouseMinZ, HouseMaxZ);       // східна
            Grid(-CorridorHalfWidth, CorridorHalfWidth, HouseMinZ, HouseMaxZ); // коридор

            // Нижнє відділення шафок (див. BuildHouse).
            float t = _config.WallThickness;
            Node(new Vector3(HouseMinX + t * 0.5f + 0.27f, 0.3f, 5.5f), 1.5f);
            Node(new Vector3(HouseMaxX - t * 0.5f - 0.27f, 0.3f, 10f), 1.5f);
        }

        // ---------- Електрика ----------

        /// <summary>
        /// Щиток у коридорі живить дві розетки й комп'ютер; опора з окремим щитком у дворі — дріт.
        /// Усе — in-scene мережеві об'єкти.
        /// </summary>
        void BuildElectric()
        {
            var group = Group(ElectricGroupName);
            var dark = LoadOrCreateMaterial("Greybox_Dark", new Color(0.12f, 0.12f, 0.14f));
            var indicator = LoadOrCreateMaterial("Greybox_Indicator", new Color(0.2f, 1f, 0.3f));
            float wallFace = CorridorHalfWidth + _config.WallThickness * 0.5f + 0.01f;

            var housePanel = Panel(group, "HousePanel", new Vector3(-wallFace, 1.4f, 5.8f), Vector3.right, dark, indicator);

            // Розетки: західна стіна південно-західної кімнати і східна стіна східної кімнати.
            float outerFace = _config.WallThickness * 0.5f + 0.01f;
            Socket(group, "SocketWest", new Vector3(HouseMinX + outerFace, 0.45f, 3.2f), Vector3.right, housePanel, dark);
            Socket(group, "SocketEast", new Vector3(HouseMaxX - outerFace, 0.45f, 4.0f), Vector3.left, housePanel, dark);

            // Стіл з комп'ютером у північно-західній кімнаті, біля задньої стіни.
            float backFace = HouseMaxZ - _config.WallThickness * 0.5f;
            Box(group, "Desk", new Vector3(-4.5f, 0.375f, backFace - 0.4f), new Vector3(1.4f, 0.75f, 0.7f), _leaf);
            Computer(group, new Vector3(-4.5f, 0.75f, backFace - 0.35f), housePanel, dark);

            // Опора у дворі на захід від будинку: свій щиток біля землі, дріт звисає згори.
            var pole = new Vector3(-11f, 0f, 5f);
            Box(group, "Pole", pole + new Vector3(0f, 3f, 0f), new Vector3(0.25f, 6f, 0.25f), _accent);
            Panel(group, "PolePanel", pole + new Vector3(0f, 1.3f, -0.14f), Vector3.back, dark, indicator);
            var anchor = new GameObject("WireAnchor").transform;
            anchor.SetParent(group, false);
            anchor.position = pole + new Vector3(0f, 5.6f, 0f);
        }

        ElectricPanel Panel(Transform parent, string name, Vector3 position, Vector3 normal, Material body, Material indicator)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(normal, Vector3.up));
            root.AddComponent<NetworkObject>();

            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "Box";
            box.transform.SetParent(root.transform, false);
            box.transform.localScale = new Vector3(0.4f, 0.5f, 0.1f);
            box.GetComponent<MeshRenderer>().sharedMaterial = body;

            var lever = new GameObject("Lever").transform;
            lever.SetParent(root.transform, false);
            lever.localPosition = new Vector3(-0.05f, 0f, 0.06f);
            var handle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            handle.name = "Handle";
            Object.DestroyImmediate(handle.GetComponent<Collider>());
            handle.transform.SetParent(lever, false);
            handle.transform.localPosition = new Vector3(0f, 0.07f, 0.02f);
            handle.transform.localScale = new Vector3(0.05f, 0.15f, 0.04f);
            handle.GetComponent<MeshRenderer>().sharedMaterial = _leaf;

            var lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lamp.name = "Indicator";
            Object.DestroyImmediate(lamp.GetComponent<Collider>());
            lamp.transform.SetParent(root.transform, false);
            lamp.transform.localPosition = new Vector3(0.12f, 0.17f, 0.055f);
            lamp.transform.localScale = new Vector3(0.06f, 0.06f, 0.02f);
            lamp.GetComponent<MeshRenderer>().sharedMaterial = indicator;

            var panel = root.AddComponent<ElectricPanel>();
            var so = new SerializedObject(panel);
            so.FindProperty("_initialState").boolValue = true;
            so.FindProperty("_lever").objectReferenceValue = lever;
            so.FindProperty("_indicator").objectReferenceValue = lamp.GetComponent<MeshRenderer>();
            so.ApplyModifiedPropertiesWithoutUndo();
            return panel;
        }

        // Темна плашка з двома отворами — помітна на білій стіні.
        void Socket(Transform parent, string name, Vector3 position, Vector3 normal, ElectricPanel panel, Material body)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(normal, Vector3.up));
            root.AddComponent<NetworkObject>();

            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "Plate";
            plate.transform.SetParent(root.transform, false);
            plate.transform.localPosition = new Vector3(0f, 0f, 0.015f);
            plate.transform.localScale = new Vector3(0.15f, 0.12f, 0.03f);
            plate.GetComponent<MeshRenderer>().sharedMaterial = body;
            foreach (float x in new[] { -0.025f, 0.025f })
            {
                var hole = GameObject.CreatePrimitive(PrimitiveType.Cube);
                hole.name = "Hole";
                Object.DestroyImmediate(hole.GetComponent<Collider>());
                hole.transform.SetParent(root.transform, false);
                hole.transform.localPosition = new Vector3(x, 0f, 0.031f);
                hole.transform.localScale = new Vector3(0.015f, 0.015f, 0.002f);
                hole.GetComponent<MeshRenderer>().sharedMaterial = _wall;
            }

            var plug = new GameObject("PlugPoint").transform;
            plug.SetParent(root.transform, false);
            plug.localPosition = new Vector3(0f, 0f, 0.035f);
            var cordGo = new GameObject("Cord");
            cordGo.transform.SetParent(root.transform, false);
            var cord = ElectricVfxBuilder.AddCable(cordGo, 0.03f);

            var socket = root.AddComponent<PowerSocket>();
            var so = new SerializedObject(socket);
            so.FindProperty("_config").objectReferenceValue = _electricConfig;
            so.FindProperty("_panel").objectReferenceValue = panel;
            so.FindProperty("_plugPoint").objectReferenceValue = plug;
            so.FindProperty("_cord").objectReferenceValue = cord;
            so.FindProperty("_rope").objectReferenceValue = PropPrefabBuilder.LoadOrCreateRopeConfig();
            so.FindProperty("_handle").objectReferenceValue = PropPrefabBuilder.AddRopeHandle(root, "cord");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        void Computer(Transform parent, Vector3 position, ElectricPanel panel, Material body)
        {
            var root = new GameObject("Computer");
            root.transform.SetParent(parent, false);
            // Обличчям у кімнату (−z).
            root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(Vector3.back, Vector3.up));
            root.AddComponent<NetworkObject>();

            var monitor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            monitor.name = "Monitor";
            monitor.transform.SetParent(root.transform, false);
            monitor.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            monitor.transform.localScale = new Vector3(0.5f, 0.36f, 0.08f);
            monitor.GetComponent<MeshRenderer>().sharedMaterial = body;

            var screen = GameObject.CreatePrimitive(PrimitiveType.Cube);
            screen.name = "Screen";
            Object.DestroyImmediate(screen.GetComponent<Collider>());
            screen.transform.SetParent(root.transform, false);
            screen.transform.localPosition = new Vector3(0f, 0.25f, 0.045f);
            screen.transform.localScale = new Vector3(0.44f, 0.3f, 0.01f);
            screen.GetComponent<MeshRenderer>().sharedMaterial = _wall;

            var stand = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stand.name = "Stand";
            Object.DestroyImmediate(stand.GetComponent<Collider>());
            stand.transform.SetParent(root.transform, false);
            stand.transform.localPosition = new Vector3(0f, 0.035f, 0f);
            stand.transform.localScale = new Vector3(0.2f, 0.07f, 0.15f);
            stand.GetComponent<MeshRenderer>().sharedMaterial = body;

            var computer = root.AddComponent<PowerComputer>();
            var so = new SerializedObject(computer);
            so.FindProperty("_initialState").boolValue = true;
            so.FindProperty("_panel").objectReferenceValue = panel;
            so.FindProperty("_screen").objectReferenceValue = screen.GetComponent<MeshRenderer>();
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------- Точки спавну предметів ----------

        void BuildPropPoints()
        {
            var group = Group(PropPointsName);
            void Point(string prefab, int index, Vector3 position, float yaw = 0f)
            {
                var p = new GameObject($"{prefab}_{index}").transform;
                p.SetParent(group, false);
                p.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            }

            // Біля спавну гравців.
            Point("Rock", 0, new Vector3(-2f, 0.3f, -9f));
            Point("Rock", 1, new Vector3(-1f, 0.3f, -9.5f));
            Point("Rock", 2, new Vector3(0f, 0.3f, -9f));
            Point("TestTool", 0, new Vector3(-3f, 0.3f, -11.5f), 90f);
            Point("TestTool", 1, new Vector3(-2f, 0.3f, -11.5f), 90f);
            // Ящики у дворі і в кімнаті.
            Point("Crate", 0, new Vector3(3f, 0.45f, -6f));
            Point("Crate", 1, new Vector3(4.5f, 0.45f, -6f), 20f);
            Point("Crate", 2, new Vector3(-3.5f, 0.45f, 3.5f), -10f);
            // Фен — у східній кімнаті біля розетки; кінець дроту — під опорою у дворі.
            Point("HairDryer", 0, new Vector3(5.2f, 0.3f, 4.6f));
            Point("LiveWire", 0, new Vector3(-10.5f, 0.2f, 3.8f));
            // Спреї біля спавну; ще один водяний вогнегасник — у коридорі будинку.
            Point("Sprayer", 0, new Vector3(-1f, 0.3f, -11.5f));
            Point("WaterExtinguisher", 0, new Vector3(0f, 0.4f, -11.5f));
            Point("PowderExtinguisher", 0, new Vector3(1f, 0.4f, -11.5f));
            Point("WaterExtinguisher", 1, new Vector3(0f, 0.4f, 3f));
            // Відра: біля спавну і біля колодязя.
            Point("Bucket", 0, new Vector3(2f, 0.3f, -11.5f));
            Point("Bucket", 1, new Vector3(8.6f, 0.3f, 4.2f));
            // Шланги: біля гідранта і біля машини.
            Point("Hose", 0, new Vector3(5.9f, 0.3f, -0.9f), 180f);
            Point("Hose", 1, new Vector3(-5.6f, 0.3f, -5.2f), 90f);
            // Сокири: біля спавну і біля машини.
            Point("Axe", 0, new Vector3(3.2f, 0.3f, -11.5f), 90f);
            Point("Axe", 1, new Vector3(-6f, 0.3f, -11.2f), 90f);
            // Камінь на полиці західної шафки.
            Point("Rock", 3, new Vector3(HouseMinX + _config.WallThickness * 0.5f + 0.27f, 1.05f, 5.5f));
            // Ящик у кутку з перешкодами (був статичним) — тепер звичайний динамічний.
            Point("Crate", 3, new Vector3(7f, 0.45f, -4f));
        }

        // ---------- Дошки ----------

        /// <summary>
        /// Забиті дошками прорізи (ламаються сокирою, <see cref="Breakable"/> по 2 удари): задні двері
        /// ззовні і північне вікно західної стіни ззовні. Цілі дошки не пускають гравців і вогонь.
        /// </summary>
        void BuildBoards()
        {
            var group = Group("Boards");
            var wood = LoadOrCreateMaterial("Greybox_Boards", new Color(0.5f, 0.36f, 0.22f));
            float outside = _config.WallThickness * 0.5f + 0.03f;

            // Задні двері: x = 0 на стіні z = HouseMaxZ; дошки вздовж X.
            var backDoor = new Vector3(0f, 0f, HouseMaxZ + outside);
            foreach (float y in new[] { 0.45f, 1.0f, 1.6f })
                Board(group, "BackDoorBoard", backDoor + Vector3.up * y, Quaternion.identity, _config.DoorWidth + 0.4f, wood);

            // Вікно західної стіни з центром z = HouseMinZ + 7; дошки вздовж Z.
            var window = new Vector3(HouseMinX - outside, 0f, HouseMinZ + 7f);
            float sill = _config.WindowSill;
            foreach (float y in new[] { sill + 0.2f, sill + 0.6f, sill + 1.0f })
                Board(group, "WestWindowBoard", window + Vector3.up * y, Quaternion.Euler(0f, 90f, 0f), _config.WindowWidth + 0.4f, wood);
        }

        int _boardIndex;

        void Board(Transform parent, string name, Vector3 center, Quaternion rotation, float length, Material material)
        {
            int index = _boardIndex++;
            var root = new GameObject($"{name}_{index}");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(center, rotation);
            root.AddComponent<NetworkObject>();

            var plank = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plank.name = "Plank";
            plank.transform.SetParent(root.transform, false);
            plank.transform.localScale = new Vector3(length, 0.2f, 0.04f);
            // Трохи навскоси — щоб виглядало «прибитим нашвидкуруч» (детерміновано, без шуму в сцені).
            plank.transform.localRotation = Quaternion.Euler(0f, 0f, (index * 37 % 13 - 6) * 0.8f);
            var renderer = plank.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            AddBreakable(root, "boards", 2, renderer, plank.GetComponent<Collider>(), SprayVfxBuilder.WoodChips, fragments: 2);
        }

        static void AddBreakable(GameObject root, string displayName, int hits, Renderer renderer, Collider collider,
            ParticleSystem debris, int fragments = 0)
        {
            var breakable = root.AddComponent<Breakable>();
            var so = new SerializedObject(breakable);
            so.FindProperty("_displayName").stringValue = displayName;
            so.FindProperty("_hitsToBreak").intValue = hits;
            so.FindProperty("_debris").objectReferenceValue = debris;
            so.FindProperty("_fragmentCount").intValue = fragments;
            var renderers = so.FindProperty("_renderers");
            renderers.arraySize = 1;
            renderers.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
            var colliders = so.FindProperty("_colliders");
            colliders.arraySize = 1;
            colliders.GetArrayElementAtIndex(0).objectReferenceValue = collider;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------- Шланг ----------

        /// <summary>
        /// Точки підключення шланга (<see cref="HoseConnector"/>, in-scene NetworkObject): гідрант у дворі
        /// перед будинком і патрубок на східному боці пожежної машини. Корінь — на землі (центр кола рукава).
        /// </summary>
        void BuildHoseConnectors()
        {
            var group = Group(HoseConnectorsName);
            var red = LoadOrCreateMaterial("Greybox_Hydrant", new Color(0.8f, 0.12f, 0.1f));
            var metal = LoadOrCreateMaterial("Greybox_Dark", new Color(0.12f, 0.12f, 0.14f));

            // Гідрант: червоний стовпчик, патрубок у бік двору (−z), ручка вентиля зверху.
            var hoseConfig = AssetDatabase.LoadAssetAtPath<HoseConfig>(Root + "/Settings/HoseConfig.asset");
            var hydrant = Connector(group, "Hydrant", "hydrant", new Vector3(5f, 0f, 0f), hoseConfig, canBurst: true);
            Cylinder(hydrant, "Body", new Vector3(0f, 0.45f, 0f), new Vector3(0.35f, 0.45f, 0.35f), red, collider: true);
            Cylinder(hydrant, "Cap", new Vector3(0f, 0.93f, 0f), new Vector3(0.42f, 0.04f, 0.42f), red, collider: false);
            SetConnectorParts(hydrant, new Vector3(0f, 0.55f, -0.24f), new Vector3(0.18f, 0.18f, 0.16f),
                new Vector3(0f, 1.0f, 0f), metal, metal, Vector3.back);
            // Гейзер після розриву — з верху гідранта вгору.
            var geyser = (ParticleSystem)PrefabUtility.InstantiatePrefab(SprayVfxBuilder.HydrantGeyser, hydrant);
            geyser.transform.localPosition = new Vector3(0f, 1f, 0f);
            geyser.transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            var hydrantSo = new SerializedObject(hydrant.GetComponent<HoseConnector>());
            hydrantSo.FindProperty("_geyser").objectReferenceValue = geyser;
            hydrantSo.ApplyModifiedPropertiesWithoutUndo();

            // Машина: патрубок на східному боці (x = −6.5), вентиль поруч.
            var truck = Connector(group, "TruckOutlet", "fire truck", new Vector3(-6.4f, 0f, -6f), hoseConfig, canBurst: false);
            BoxAt(truck, "Panel", new Vector3(0f, 0.8f, 0f), new Vector3(0.15f, 0.5f, 0.5f), metal);
            SetConnectorParts(truck, new Vector3(0.15f, 0.72f, 0f), new Vector3(0.16f, 0.18f, 0.18f),
                new Vector3(0.12f, 0.98f, 0f), red, red, Vector3.right);
        }

        static Transform Connector(Transform parent, string name, string displayName, Vector3 position,
            HoseConfig config, bool canBurst)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.AddComponent<NetworkObject>();
            var connector = go.AddComponent<HoseConnector>();
            var so = new SerializedObject(connector);
            so.FindProperty("_displayName").stringValue = displayName;
            so.FindProperty("_config").objectReferenceValue = config;
            so.FindProperty("_canBurst").boolValue = canBurst;
            so.ApplyModifiedPropertiesWithoutUndo();
            return go.transform;
        }

        // З'єднання рукава (окрема ціль для E — від'єднати), точка виходу рукава і ручка вентиля
        // (не static — повертається).
        static void SetConnectorParts(Transform root, Vector3 couplingLocal, Vector3 couplingSize, Vector3 handleLocal,
            Material couplingMaterial, Material handleMaterial, Vector3 outletDirection)
        {
            var coupling = GameObject.CreatePrimitive(PrimitiveType.Cube);
            coupling.name = "Coupling";
            coupling.transform.SetParent(root, false);
            coupling.transform.localPosition = couplingLocal;
            coupling.transform.localScale = couplingSize;
            coupling.GetComponent<MeshRenderer>().sharedMaterial = couplingMaterial;
            var couplingSo = new SerializedObject(coupling.AddComponent<HoseCoupling>());
            couplingSo.FindProperty("_connector").objectReferenceValue = root.GetComponent<HoseConnector>();
            couplingSo.ApplyModifiedPropertiesWithoutUndo();

            // Точка виходу — дитина кореня (не масштабованого патрубка): forward — куди б'є вода.
            var outlet = new GameObject("OutletPoint").transform;
            outlet.SetParent(root, false);
            outlet.localPosition = couplingLocal;
            outlet.localRotation = Quaternion.LookRotation(outletDirection, Vector3.up);
            var jet = (ParticleSystem)PrefabUtility.InstantiatePrefab(SprayVfxBuilder.HoseJet, outlet);
            jet.transform.localPosition = Vector3.zero;
            jet.transform.localRotation = Quaternion.identity;

            var handle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            handle.name = "ValveHandle";
            handle.transform.SetParent(root, false);
            handle.transform.localPosition = handleLocal;
            handle.transform.localScale = new Vector3(0.35f, 0.05f, 0.07f);
            handle.GetComponent<MeshRenderer>().sharedMaterial = handleMaterial;

            var so = new SerializedObject(root.GetComponent<HoseConnector>());
            so.FindProperty("_outlet").objectReferenceValue = outlet;
            so.FindProperty("_valveHandle").objectReferenceValue = handle.transform;
            so.FindProperty("_outletJet").objectReferenceValue = jet;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------- Джерела води ----------

        /// <summary>
        /// Великі джерела води (<see cref="WaterSource"/>): кран-раковина у східній кімнаті,
        /// колодязь на схід від будинку, ставок на заході двору біля опори.
        /// Ставок і колодязь проводять струм. Пісочниця — джерело піску для відра.
        /// </summary>
        void BuildWaterSources()
        {
            var group = Group(WaterSourcesName);
            var water = LoadOrCreateMaterial("Greybox_Water", new Color(0.25f, 0.5f, 0.85f));
            var stone = LoadOrCreateMaterial("Greybox_Stone", new Color(0.45f, 0.43f, 0.4f));
            var metal = LoadOrCreateMaterial("Greybox_Dark", new Color(0.12f, 0.12f, 0.14f));

            // Кран: тумба з раковиною біля східної стіни, кран над нею.
            float eastFace = HouseMaxX - _config.WallThickness * 0.5f;
            var sink = Source(group, "Tap", "tap", new Vector3(eastFace - 0.3f, 0f, 7.5f), conductive: false);
            BoxAt(sink, "Cabinet", new Vector3(0f, 0.42f, 0f), new Vector3(0.6f, 0.84f, 0.8f), _leaf);
            BoxAt(sink, "Basin", new Vector3(-0.02f, 0.86f, 0f), new Vector3(0.45f, 0.04f, 0.6f), water);
            BoxAt(sink, "Faucet", new Vector3(0.22f, 1.0f, 0f), new Vector3(0.06f, 0.24f, 0.06f), metal);
            BoxAt(sink, "Spout", new Vector3(0.14f, 1.1f, 0f), new Vector3(0.18f, 0.04f, 0.04f), metal);

            // Колодязь: кам'яний циліндр з водою зверху і дашком на стовпчиках.
            var well = Source(group, "Well", "well", new Vector3(10f, 0f, 4f), conductive: true,
                surface: new Vector3(0f, 0.91f, 0f), radius: 0.55f, heightTolerance: 0.6f);
            Cylinder(well, "Ring", new Vector3(0f, 0.45f, 0f), new Vector3(1.4f, 0.45f, 1.4f), stone, collider: true);
            Cylinder(well, "Water", new Vector3(0f, 0.91f, 0f), new Vector3(1.1f, 0.01f, 1.1f), water, collider: false);
            BoxAt(well, "PostLeft", new Vector3(-0.65f, 1.2f, 0f), new Vector3(0.1f, 1.5f, 0.1f), _leaf);
            BoxAt(well, "PostRight", new Vector3(0.65f, 1.2f, 0f), new Vector3(0.1f, 1.5f, 0.1f), _leaf);
            BoxAt(well, "Roof", new Vector3(0f, 2f, 0f), new Vector3(1.6f, 0.08f, 1.2f), _roof);

            // Ставок: пласка вода врівень із землею (по ній можна ходити) з кам'яним бортиком.
            // Поруч з опорою — дріт дістає до води.
            var pond = Source(group, "Pond", "pond", new Vector3(-10f, 0f, 1.5f), conductive: true,
                surface: new Vector3(0f, 0.04f, 0f), radius: 1.9f, heightTolerance: 0.4f);
            BoxAt(pond, "Water", new Vector3(0f, 0.02f, 0f), new Vector3(4f, 0.04f, 3f), water);
            BoxAt(pond, "RimNorth", new Vector3(0f, 0.1f, 1.6f), new Vector3(4.4f, 0.2f, 0.2f), stone);
            BoxAt(pond, "RimSouth", new Vector3(0f, 0.1f, -1.6f), new Vector3(4.4f, 0.2f, 0.2f), stone);
            BoxAt(pond, "RimWest", new Vector3(-2.1f, 0.1f, 0f), new Vector3(0.2f, 0.2f, 3f), stone);
            BoxAt(pond, "RimEast", new Vector3(2.1f, 0.1f, 0f), new Vector3(0.2f, 0.2f, 3f), stone);

            // Пісочниця у дворі: пісок з дерев'яним бортиком (не вода — окремий маркер SandSource).
            var sandMaterial = LoadOrCreateMaterial("Greybox_Sand", new Color(0.86f, 0.74f, 0.45f));
            var sandbox = new GameObject("Sandbox").transform;
            sandbox.SetParent(group, false);
            sandbox.position = new Vector3(8f, 0f, -2f);
            sandbox.gameObject.AddComponent<SandSource>();
            BoxAt(sandbox, "Sand", new Vector3(0f, 0.08f, 0f), new Vector3(2.3f, 0.16f, 2.3f), sandMaterial);
            BoxAt(sandbox, "RimNorth", new Vector3(0f, 0.12f, 1.2f), new Vector3(2.5f, 0.24f, 0.1f), _leaf);
            BoxAt(sandbox, "RimSouth", new Vector3(0f, 0.12f, -1.2f), new Vector3(2.5f, 0.24f, 0.1f), _leaf);
            BoxAt(sandbox, "RimWest", new Vector3(-1.2f, 0.12f, 0f), new Vector3(0.1f, 0.24f, 2.3f), _leaf);
            BoxAt(sandbox, "RimEast", new Vector3(1.2f, 0.12f, 0f), new Vector3(0.1f, 0.24f, 2.3f), _leaf);
        }

        static Transform Source(Transform parent, string name, string displayName, Vector3 position, bool conductive,
            Vector3 surface = default, float radius = 1f, float heightTolerance = 0.4f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var source = go.AddComponent<WaterSource>();
            var so = new SerializedObject(source);
            so.FindProperty("_displayName").stringValue = displayName;
            so.FindProperty("_conductive").boolValue = conductive;
            so.FindProperty("_surfaceOffset").vector3Value = surface;
            so.FindProperty("_radius").floatValue = radius;
            so.FindProperty("_heightTolerance").floatValue = heightTolerance;
            so.ApplyModifiedPropertiesWithoutUndo();
            return go.transform;
        }

        // Box ставить світову позицію; тут — відносно джерела.
        static void BoxAt(Transform parent, string name, Vector3 local, Vector3 size, Material material) =>
            Box(parent, name, parent.position + local, size, material);

        static void Cylinder(Transform parent, string name, Vector3 localCenter, Vector3 scale, Material material, bool collider)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localCenter;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.isStatic = true;
        }

        WallOpening Door(float center) =>
            new WallOpening(center - _config.DoorWidth * 0.5f, _config.DoorWidth, 0f, _config.DoorHeight);

        WallOpening Window(float center) =>
            new WallOpening(center - _config.WindowWidth * 0.5f, _config.WindowWidth,
                _config.WindowSill, _config.WindowSill + _config.WindowHeight);

        // ---------- Тестовий куток контролера ----------

        void BuildTestCorner()
        {
            var corner = Group("TestCorner");

            // Сходи: 6 сходинок по 0.25 m (stepOffset контролера — 0.3 m).
            const int steps = 6;
            const float rise = 0.25f, run = 0.4f, stairsWidth = 2f, stairsX = 11f, stairsZ = -12f;
            for (int i = 0; i < steps; i++)
            {
                float top = rise * (i + 1);
                Box(corner, $"Step{i}", new Vector3(stairsX, top * 0.5f, stairsZ + run * i + run * 0.5f),
                    new Vector3(stairsWidth, top, run), _accent);
            }

            // Платформа 1.5 m одразу за сходами.
            float platformTop = rise * steps;
            float platformMinZ = stairsZ + run * steps;
            const float platformDepth = 3f;
            Box(corner, "Platform", new Vector3(11.5f, platformTop * 0.5f, platformMinZ + platformDepth * 0.5f),
                new Vector3(4f, platformTop, platformDepth), _accent);

            // Пандус 30° з платформи вниз (+z). slopeLimit контролера — 45°.
            const float angle = 30f, rampThickness = 0.2f, rampWidth = 2f;
            float rampLength = platformTop / Mathf.Sin(angle * Mathf.Deg2Rad);
            float rampRun = rampLength * Mathf.Cos(angle * Mathf.Deg2Rad);
            var rotation = Quaternion.Euler(angle, 0f, 0f);
            var surfaceMid = new Vector3(12.5f, platformTop * 0.5f, platformMinZ + platformDepth + rampRun * 0.5f);
            Box(corner, "Ramp30", surfaceMid - rotation * Vector3.up * (rampThickness * 0.5f),
                new Vector3(rampWidth, rampThickness, rampLength), _accent, rotation);

            // Низька балка: прохід 1.3 m — стоячи не пройти, присівши — можна.
            var beamCenter = new Vector3(10f, 0f, -1f);
            Box(corner, "LowBeam", beamCenter + new Vector3(0f, 1.45f, 0f), new Vector3(1f, 0.3f, 3f), _accent);
            foreach (float dz in new[] { -1.5f, 1.5f })
            foreach (float dx in new[] { -0.45f, 0.45f })
                Box(corner, "BeamPost", beamCenter + new Vector3(dx, 0.65f, dz), new Vector3(0.1f, 1.3f, 0.1f), _accent);

        }

        // ---------- Примітиви ----------

        Transform Group(string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(_root, false);
            return t;
        }

        /// <summary>
        /// Стіна по осьовій лінії from → to у площині XZ, з прорізами.
        /// extendEnds — подовжити на півтовщини з кожного боку, щоб закрити кути.
        /// </summary>
        void Wall(Transform parent, string name, Vector2 from, Vector2 to, float height, float thickness,
            Material material, bool extendEnds, params WallOpening[] openings)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);

            var dir2 = (to - from).normalized;
            var dir = new Vector3(dir2.x, 0f, dir2.y);
            float extend = extendEnds ? thickness * 0.5f : 0f;
            float length = Vector2.Distance(from, to) + extend * 2f;
            var origin = new Vector3(from.x, 0f, from.y) - dir * extend;
            var rotation = Quaternion.Euler(0f, -Mathf.Atan2(dir.z, dir.x) * Mathf.Rad2Deg, 0f);

            var shifted = new List<WallOpening>(openings.Length);
            foreach (var o in openings) shifted.Add(new WallOpening(o.Start + extend, o.Width, o.Bottom, o.Top));

            int index = 0;
            foreach (var piece in WallLayout.Split(length, height, shifted))
            {
                var center = origin + dir * piece.center.x + Vector3.up * piece.center.y;
                Box(group, $"{name}_{index++}", center, new Vector3(piece.width, piece.height, thickness), material, rotation);
            }
        }

        static void Box(Transform parent, string name, Vector3 center, Vector3 size, Material material,
            Quaternion? rotation = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(center, rotation ?? Quaternion.identity);
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            go.isStatic = true;
        }

        static Material LoadOrCreateMaterial(string name, Color color)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.1f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
