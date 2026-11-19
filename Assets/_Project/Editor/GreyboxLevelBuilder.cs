using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Сіра тестова локація з примітивів (1 unit = 1 m): двір з парканом, одноповерховий
    /// будинок (коридор + 3 кімнати), заглушка пожежної машини, тестовий куток контролера.
    /// Викликається з <see cref="M1SceneBuilder"/>; сама сцену не зберігає.
    /// </summary>
    public sealed class GreyboxLevelBuilder
    {
        const string Root = "Assets/_Project";
        const string ConfigPath = Root + "/Settings/GreyboxConfig.asset";

        // Будинок: x -6..6, z 2..11 (вхід з півдня, з боку спавну).
        const float HouseMinX = -6f, HouseMaxX = 6f, HouseMinZ = 2f, HouseMaxZ = 11f;
        const float CorridorHalfWidth = 1f;

        Material _ground, _floor, _wall, _accent, _roof;
        GreyboxConfig _config;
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

            _root = new GameObject("Level").transform;
            BuildYard();
            BuildHouse();
            BuildTestCorner();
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
            Wall(house, "WallFront", new Vector2(HouseMinX, HouseMinZ), new Vector2(HouseMaxX, HouseMinZ), h, t, _wall, true,
                Window(2.5f), Door(width * 0.5f), Window(width - 2.5f));
            Wall(house, "WallBack", new Vector2(HouseMinX, HouseMaxZ), new Vector2(HouseMaxX, HouseMaxZ), h, t, _wall, true,
                Window(2.5f), Door(width * 0.5f), Window(width - 2.5f));
            Wall(house, "WallWest", new Vector2(HouseMinX, HouseMinZ), new Vector2(HouseMinX, HouseMaxZ), h, t, _wall, true,
                Window(2f), Window(7f));
            Wall(house, "WallEast", new Vector2(HouseMaxX, HouseMinZ), new Vector2(HouseMaxX, HouseMaxZ), h, t, _wall, true,
                Window(3f), Window(6f));

            // Коридор x -1..1 від переднього до заднього входу; ліворуч 2 кімнати, праворуч 1 велика.
            float midZ = center.z;
            Wall(house, "CorridorWest", new Vector2(-CorridorHalfWidth, HouseMinZ), new Vector2(-CorridorHalfWidth, HouseMaxZ), h, t, _wall, false,
                Door(2f), Door(7f));
            Wall(house, "CorridorEast", new Vector2(CorridorHalfWidth, HouseMinZ), new Vector2(CorridorHalfWidth, HouseMaxZ), h, t, _wall, false,
                Door(depth * 0.5f));
            Wall(house, "WestDivider", new Vector2(HouseMinX, midZ), new Vector2(-CorridorHalfWidth, midZ), h, t, _wall, false);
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

            // Ящик 1 × 1 × 1 m — орієнтир масштабу і для стрибка.
            Box(corner, "Crate", new Vector3(7f, 0.5f, -4f), Vector3.one, _accent);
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
