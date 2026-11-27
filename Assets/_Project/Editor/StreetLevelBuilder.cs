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
using UnityEngine.Rendering;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Міська локація (1 unit = 1 m): вулиця вздовж Z (дорога x −7..7, тротуари по 4 м),
    /// 5-поверховий будинок з дахом на східному боці (x 11..31, z −15..15, план — у <c>Level/StreetLevelBuilder.Tower.cs</c>,
    /// якорі механік — у <c>Level/StreetLevelBuilder.Anchors.cs</c>),
    /// прохід (z −19..−15) у провулок за будинком (x 31..38), сусідні будинки й фонові висотки.
    /// Механіки (вогонь, щитки, розетки, крани) — на поверхах <see cref="StreetConfig.FireFloors"/>.
    /// Викликається з <see cref="M1SceneBuilder"/>; сама сцену не зберігає.
    /// </summary>
    public sealed partial class StreetLevelBuilder
    {
        const string Root = "Assets/_Project";
        const string ConfigPath = Root + "/Settings/StreetConfig.asset";
        const string OpenableConfigPath = Root + "/Settings/OpenableConfig.asset";
        const string MeshesPath = Root + "/Art/Level/StreetMeshes.asset";
        const string FacadeTexturePath = Root + "/Art/Level/FacadeWindows.asset";
        const string CarKit = "Assets/ThirdParty/Kenney/CarKit/Models/";
        const string FurnitureKit = "Assets/ThirdParty/Kenney/FurnitureKit/Models/";

        // Шляхи від кореня Level — їх читає M1SceneBuilder.
        public const string PropPointsName = "PropPoints";
        /// <summary>Суфікс імені точки спавну: предмет лише в коопі (PropSpawner.Entry.MinPlayers = 2).</summary>
        public const string CoopOnlySuffix = "_coop";
        /// <summary>Точки спорядження з машин (без суфікса _coop): з'являються, лише коли машини доїхали у вступі.</summary>
        public static readonly HashSet<string> VehicleGearPoints = new()
        {
            "Hose_0", "Hose_1", "Axe_0", "Axe_1", "WaterExtinguisher_0", "PowderExtinguisher_0", "Sprayer_0", "Bucket_0", "Medkit_9",
        };
        public const string FireAreasName = "FireAreas";
        public const string AmbulancePointPath = "Vehicles/AmbulancePoint";
        public const string ElectricGroupName = "Electric";
        public const string PolePanelPath = "Electric/PolePanel";
        public const string WireAnchorPath = "Electric/WireAnchor";
        public const string WaterSourcesName = "WaterSources";
        public const string HoseConnectorsName = "HoseConnectors";
        /// <summary>Точка вибуху: перед проломом фасаду 1-го поверху.</summary>
        public const string ExplosionPointPath = "Tower/ExplosionPoint";
        /// <summary>Машини в порядку приїзду (корінь — місце стоянки, forward — напрям руху).</summary>
        public static readonly string[] VehiclePaths = { "Vehicles/FireTruck", "Vehicles/Ambulance" };
        /// <summary>Огородження й конуси, що з'являються в катсцені.</summary>
        public const string BarriersName = "Barriers";
        /// <summary>Точки камери катсцени: Shot{i}_From, Shot{i}_To, Shot{i}_LookAt.</summary>
        public const string CutsceneName = "Cutscene";
        /// <summary>Вікно, яке вибиває вибух (шлях від кореня Level).</summary>
        public static string BlastWindowPathFor(StreetConfig c) =>
            $"Tower/Floor{c.ExplosionFloor}/Window_Front_{c.ExplosionFloor}_{BlastWindowIndex}";

        // ---------- Розмітка (м) ----------
        // Вулиця: дорога x −7..7 нижче тротуарів на 0.15; тротуари x −11..−7 і 7..11, верх — y = 0.
        const float RoadHalf = 7f, SidewalkOuter = 11f, RoadDepth = 0.15f;
        // Будинок — у StreetLevelBuilder.Tower.cs. Прохід у провулок (з півдня від будинку) і провулок.
        const float PassageMinZ = -19f;
        const float AlleyMinX = TowerMaxX, AlleyMaxX = 38f, AlleyMinZ = -26f, AlleyMaxZ = 22f;
        // Щиток будинку (головний рубильник) на задній стіні в провулку: z (x = 31.24, y = 1.5).
        const float AlleyPanelZ = -4f;
        // Ігрова зона вздовж вулиці (далі — невидимі стіни).
        const float PlayMinZ = -32f, PlayMaxZ = 32f;
        // Квартал навколо: сусідні будинки займають z −40..40.
        const float BlockMinZ = -40f, BlockMaxZ = 40f;

        // Розмір текстури фасаду в метрах: 2 вікна × 2 поверхи.
        const float FacadeTileU = 6f, FacadeTileV = 6.4f;

        StreetConfig _config;
        WorldPropBuilder _props;
        Transform _propPointsGroup;
        readonly Dictionary<string, int> _propCounts = new();
        OpenableConfig _openableConfig;
        ElectricConfig _electricConfig;
        HoseConfig _hoseConfig;
        Transform _root;
        Material _asphalt, _sidewalk, _curb, _yellow, _white, _floor, _wall, _exterior, _slab, _accent, _leaf,
            _glass, _shopGlass, _dark, _indicator, _metal, _brick, _lamp,
            _elevatorSteel, _stairMat, _signWhite, _railGlass, _escapeMetal, _tankWood, _acUnit, _partitionGlass, _glassDoor,
            _mailbox, _boiler, _planter, _soil, _serverRack, _oxygen, _soot;
        Material[] _facades;
        readonly List<Mesh> _meshes = new();
        readonly Dictionary<Vector3, Mesh> _facadeMeshes = new();
        int _boardIndex;
        ParticleSystem _glassShards, _woodChips, _hoseJet, _hydrantGeyser;
        Material _cable;

        public static StreetConfig LoadOrCreateConfig() => LoadOrCreate<StreetConfig>(ConfigPath);

        /// <summary>Будує корінь "Level" у активній сцені.</summary>
        public static Transform BuildLevel() => new StreetLevelBuilder().Build();

        /// <summary>Чотири точки спавну на західному тротуарі навпроти будинку, обличчям до нього (+x).</summary>
        public static Transform[] BuildSpawnPoints()
        {
            var parent = new GameObject("SpawnPoints").transform;
            var positions = new[]
            {
                new Vector3(-9f, 0.05f, -2.25f),
                new Vector3(-9f, 0.05f, -0.75f),
                new Vector3(-9f, 0.05f, 0.75f),
                new Vector3(-9f, 0.05f, 2.25f),
            };
            var points = new Transform[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                var point = new GameObject($"SpawnPoint{i}").transform;
                point.SetParent(parent, false);
                point.SetPositionAndRotation(positions[i], Quaternion.Euler(0f, 90f, 0f));
                points[i] = point;
            }
            return points;
        }

        StreetLevelBuilder() { }

        float FloorBase(int floor) => (floor - 1) * _config.FloorHeight;
        float WallHeight => _config.FloorHeight - _config.SlabThickness;
        bool IsFireFloor(int floor) => System.Array.IndexOf(_config.FireFloors, floor) >= 0;

        Transform Build()
        {
            _config = LoadOrCreateConfig();
            _openableConfig = LoadOrCreate<OpenableConfig>(OpenableConfigPath);
            _electricConfig = LoadOrCreate<ElectricConfig>(Root + "/Settings/ElectricConfig.asset");
            _hoseConfig = AssetDatabase.LoadAssetAtPath<HoseConfig>(Root + "/Settings/HoseConfig.asset");
            _props = new WorldPropBuilder();

            _asphalt = Mat("Street_Asphalt", new Color(0.17f, 0.17f, 0.19f), 0.35f);
            _sidewalk = Mat("Street_Sidewalk", new Color(0.52f, 0.51f, 0.5f));
            _curb = Mat("Street_Curb", new Color(0.66f, 0.65f, 0.63f));
            _yellow = Mat("Street_MarkingYellow", new Color(0.85f, 0.62f, 0.12f));
            _white = Mat("Street_MarkingWhite", new Color(0.86f, 0.86f, 0.84f));
            _floor = Mat("Greybox_Floor", new Color(0.58f, 0.57f, 0.55f));
            _wall = Mat("Greybox_Wall", new Color(0.78f, 0.78f, 0.78f));
            _exterior = Mat("Street_TowerWall", new Color(0.62f, 0.55f, 0.48f));
            _slab = Mat("Street_TowerSlab", new Color(0.48f, 0.45f, 0.42f));
            _accent = Mat("Greybox_Accent", new Color(0.50f, 0.53f, 0.58f));
            _leaf = Mat("Greybox_Door", new Color(0.55f, 0.45f, 0.38f));
            _glass = GlassMat("Greybox_Window", new Color(0.72f, 0.86f, 0.92f, 0.2f));
            _shopGlass = GlassMat("Street_ShopGlass", new Color(0.55f, 0.7f, 0.75f, 0.28f), 0.8f);
            _dark = Mat("Greybox_Dark", new Color(0.12f, 0.12f, 0.14f));
            _indicator = Mat("Greybox_Indicator", new Color(0.2f, 1f, 0.3f));
            _metal = Mat("Street_Metal", new Color(0.25f, 0.27f, 0.29f), 0.5f);
            _brick = Mat("Street_Brick", new Color(0.45f, 0.26f, 0.2f));
            _lamp = Mat("Street_Lamp", new Color(1f, 0.93f, 0.75f));
            _elevatorSteel = Mat("Tower_ElevatorSteel", new Color(0.62f, 0.64f, 0.66f), 0.6f);
            _stairMat = Mat("Tower_Stairs", new Color(0.55f, 0.53f, 0.5f));
            _signWhite = Mat("Tower_SignWhite", new Color(0.9f, 0.9f, 0.88f));
            _railGlass = GlassMat("Tower_RailGlass", new Color(0.62f, 0.82f, 0.86f, 0.22f));
            _escapeMetal = Mat("Tower_EscapeMetal", new Color(0.16f, 0.17f, 0.18f), 0.3f);
            _tankWood = Mat("Tower_TankWood", new Color(0.42f, 0.3f, 0.2f));
            _acUnit = Mat("Tower_AcUnit", new Color(0.78f, 0.78f, 0.76f), 0.3f);
            _partitionGlass = GlassMat("Tower_PartitionGlass", new Color(0.7f, 0.86f, 0.9f, 0.18f));
            _glassDoor = GlassMat("Tower_GlassDoor", new Color(0.6f, 0.8f, 0.86f, 0.22f));
            _mailbox = Mat("Tower_Mailbox", new Color(0.55f, 0.5f, 0.32f), 0.4f);
            _boiler = Mat("Tower_Boiler", new Color(0.7f, 0.25f, 0.18f), 0.3f);
            _planter = Mat("Tower_Planter", new Color(0.4f, 0.38f, 0.36f));
            _soil = Mat("Tower_Soil", new Color(0.22f, 0.16f, 0.1f));
            _serverRack = Mat("Tower_ServerRack", new Color(0.1f, 0.11f, 0.13f), 0.4f);
            _oxygen = Mat("Tower_Oxygen", new Color(0.2f, 0.45f, 0.75f), 0.5f);
            _soot = Mat("Tower_Soot", new Color(0.06f, 0.05f, 0.05f));
            // Готові VFX-префаби й матеріал кабелю — з диска (їхні білдери тут не запускаємо).
            _glassShards = Vfx("GlassShards");
            _woodChips = Vfx("WoodChips");
            _hoseJet = Vfx("HoseJet");
            _hydrantGeyser = Vfx("HydrantGeyser");
            _cable = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/Cable.mat");
            var facadeTexture = LoadOrCreateFacadeTexture();
            _facades = new[]
            {
                FacadeMat("Street_FacadeBeige", new Color(0.86f, 0.8f, 0.7f), facadeTexture),
                FacadeMat("Street_FacadeGrey", new Color(0.7f, 0.72f, 0.74f), facadeTexture),
                FacadeMat("Street_FacadeBrick", new Color(0.72f, 0.48f, 0.4f), facadeTexture),
                FacadeMat("Street_FacadeBlue", new Color(0.58f, 0.66f, 0.76f), facadeTexture),
            };
            InitDetailMaterials();
            AssetDatabase.DeleteAsset(MeshesPath);

            _root = new GameObject("Level").transform;
            BuildStreet();
            BuildTower();
            BuildAlley();
            BuildStreetDetails();
            BuildNeighbours();
            BuildBackdrop();
            BuildBounds();
            BuildVehicles();
            BuildFireAreas();
            BuildElectric();
            BuildWaterSources();
            BuildHoseConnectors();
            BuildBarriers();
            BuildCutscenePoints();
            BuildPropPoints();
            BuildAnchors();
            // Кроки фіч ([LevelBuildStep]): механіки поверхів, NPC, вступ тощо — у своїх файлах.
            FeatureHooks.RunLevelSteps(new LevelBuildContext { Root = _root, Config = _config });
            CombineLevel();
            // Рами вікон, дошки дверей тощо — один меш на (батько, матеріал): менше draw calls.
            PartMerger.Merge(_root, _meshes.Add);
            // Злите на всю висоту будинку — по поверхах: спуск місії зносить будинок поверхами.
            var tower = _root.Find("Tower");
            if (tower != null) FloorSplitter.Split(tower, _config.FloorHeight, _meshes.Add);
            SaveMeshes();

            // Довгий туман — щоб фонові висотки читалися силуетами, як у перспективі вулиці.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 45f;
            RenderSettings.fogEndDistance = 260f;
            return _root;
        }

        // ---------- Вулиця ----------

        void BuildStreet()
        {
            var street = Group("Street");
            float length = _config.BackdropLength * 2f + 40f;

            // Земля під усім — страховка від падіння за межі. Верх — y = −0.4.
            Box(street, "Underground", new Vector3(0f, -0.5f, 0f), new Vector3(140f, 0.2f, length), _asphalt);
            // Дорога: верх −0.15; тротуари: верх 0, бордюр — бічна грань тротуару.
            Box(street, "Road", new Vector3(0f, -RoadDepth - 0.1f, 0f), new Vector3(RoadHalf * 2f, 0.2f, length), _asphalt);
            float sidewalkWidth = SidewalkOuter - RoadHalf;
            // Плитка 0.5 м: текстура = 1 м, верхня грань куба — UV (x, z) на весь розмір.
            _sidewalkTiles.SetTextureScale("_BaseMap", new Vector2(sidewalkWidth, length));
            EditorUtility.SetDirty(_sidewalkTiles);
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * (RoadHalf + sidewalkWidth * 0.5f);
                Box(street, side < 0 ? "SidewalkWest" : "SidewalkEast", new Vector3(x, -0.2f, 0f),
                    new Vector3(sidewalkWidth, 0.4f, length), _sidewalkTiles);
                // Бордюр — гранітний брус, трохи вищий за тротуар.
                Box(street, side < 0 ? "CurbWest" : "CurbEast", new Vector3(side * (RoadHalf + 0.12f), -0.065f, 0f),
                    new Vector3(0.24f, 0.17f, length), _curb, collider: false);
            }

            // Подвійна жовта по центру, білі пунктири між смугами.
            float lineY = -RoadDepth + 0.005f;
            foreach (float x in new[] { -0.15f, 0.15f })
                Box(street, "CenterLine", new Vector3(x, lineY, 0f), new Vector3(0.12f, 0.01f, length), _yellow, collider: false);
            for (float z = -120f; z <= 120f; z += 9f)
            foreach (float x in new[] { -3.5f, 3.5f })
                Box(street, "LaneDash", new Vector3(x, lineY, z), new Vector3(0.12f, 0.01f, 3f), _white, collider: false);

            // Зебра за проходом до провулку і стоп-лінія.
            for (float x = -6.25f; x <= 6.3f; x += 1.25f)
                Box(street, "Zebra", new Vector3(x, lineY, -22f), new Vector3(0.6f, 0.01f, 3.5f), _white, collider: false);
            Box(street, "StopLine", new Vector3(-3.5f, lineY, -19.6f), new Vector3(7f, 0.01f, 0.4f), _white, collider: false);

            // Люки.
            Cylinder(street, "Manhole", new Vector3(-1.8f, lineY, 6f), new Vector3(0.8f, 0.006f, 0.8f), _metal, collider: false);
            Cylinder(street, "Manhole", new Vector3(3.6f, lineY, 24f), new Vector3(0.8f, 0.006f, 0.8f), _metal, collider: false);

            // Ліхтарі вздовж обох тротуарів (колайдер — лише в ігровій зоні).
            for (float z = -112f; z <= 112f; z += 16f)
            foreach (float side in new[] { -1f, 1f })
                StreetLamp(street, new Vector3(side * (RoadHalf + 0.6f), 0f, z + (side > 0 ? 4f : 6f)), -side,
                    collider: z > PlayMinZ - 8f && z < PlayMaxZ);

            // Світлофори біля зебри.
            TrafficLight(street, new Vector3(-RoadHalf - 0.5f, 0f, -24.2f));
            TrafficLight(street, new Vector3(RoadHalf + 0.5f, 0f, -19.8f));

            // Припарковані авто на західній смузі (східні смуги — для пожежної машини); за огородженнями — поза ігровою зоною.
            float[] carZ = { -32f, -14f, -7.5f, 9f, 16f, 32.5f, 48f, 66f, -55f };
            for (int i = 0; i < carZ.Length; i++)
                ParkedCar(street, ParkedCarModels[i % ParkedCarModels.Length], new Vector3(-5.6f, -RoadDepth, carZ[i]), i % 4 == 3 ? 0f : 180f);
        }

        void StreetLamp(Transform parent, Vector3 basePosition, float armDirection, bool collider)
        {
            var lamp = new GameObject("StreetLamp").transform;
            lamp.SetParent(parent, false);
            lamp.position = basePosition;
            BoxAt(lamp, "Pole", new Vector3(0f, 3.5f, 0f), new Vector3(0.16f, 7f, 0.16f), _metal, collider);
            BoxAt(lamp, "Arm", new Vector3(armDirection * 0.9f, 6.9f, 0f), new Vector3(1.8f, 0.1f, 0.12f), _metal, false);
            BoxAt(lamp, "Head", new Vector3(armDirection * 1.7f, 6.8f, 0f), new Vector3(0.6f, 0.12f, 0.3f), _lamp, false);
        }

        void TrafficLight(Transform parent, Vector3 basePosition)
        {
            var t = new GameObject("TrafficLight").transform;
            t.SetParent(parent, false);
            t.position = basePosition;
            var red = Mat("Street_LightRed", new Color(0.9f, 0.15f, 0.1f));
            BoxAt(t, "Pole", new Vector3(0f, 1.8f, 0f), new Vector3(0.14f, 3.6f, 0.14f), _metal, true);
            BoxAt(t, "Box", new Vector3(0f, 3.2f, 0f), new Vector3(0.35f, 0.9f, 0.3f), _dark, false);
            BoxAt(t, "Red", new Vector3(0f, 3.45f, 0f), new Vector3(0.37f, 0.18f, 0.18f), red, false);
        }

        static readonly string[] ParkedCarModels =
            { "sedan", "taxi", "suv", "van", "hatchback-sports", "delivery", "sedan-sports", "suv-luxury", "police" };

        /// <summary>Припаркована машина Car Kit: статична, колайдер — коробка кузова за габаритами моделі.</summary>
        void ParkedCar(Transform parent, string model, Vector3 position, float yaw)
        {
            // Car Kit імпортується ×2 (під пожежну); легковики в ньому — «іграшкові», ×0.65 дає ~1.95 × 3.3 м.
            var go = Model(parent, CarKit + model + ".fbx", position, yaw, scale: 0.65f, collider: true);
            if (go != null) go.name = "ParkedCar";
        }

        // ---------- Прорізи ----------

        enum OpeningKind { Door, Window, Glass, Gap }

        readonly struct Opening
        {
            public readonly WallOpening Rect;
            public readonly OpeningKind Kind;
            public Opening(WallOpening rect, OpeningKind kind) { Rect = rect; Kind = kind; }
        }

        Opening Door(float center, float width = -1f, float height = -1f)
        {
            if (width < 0f) width = _config.DoorWidth;
            if (height < 0f) height = _config.DoorHeight;
            return new Opening(new WallOpening(center - width * 0.5f, width, 0f, height), OpeningKind.Door);
        }

        Opening Window(float center) =>
            new(new WallOpening(center - _config.WindowWidth * 0.5f, _config.WindowWidth,
                _config.WindowSill, _config.WindowSill + _config.WindowHeight), OpeningKind.Window);

        static Opening Glass(float start, float width, float bottom, float top) =>
            new(new WallOpening(start, width, bottom, top), OpeningKind.Glass);

        /// <summary>Порожній дверний проріз (без стулки).</summary>
        Opening Gap(float center, float width = -1f)
        {
            if (width < 0f) width = _config.DoorWidth;
            return new Opening(new WallOpening(center - width * 0.5f, width, 0f, _config.DoorHeight), OpeningKind.Gap);
        }

        /// <summary>
        /// Зовнішня стіна поверху. Двері — завжди стулки (<see cref="Openable"/>); вікна — стулки лише на
        /// поверхах з вогнем, на інших — статичне скло. outwardSign: −1, якщо назовні — бік −локальної z стулки
        /// (фасад x = 11), +1 — навпаки; задає, куди відчиняються вікна.
        /// </summary>
        void ExteriorWall(Transform parent, string name, Vector2 from, Vector2 to, float y, int floor, bool openableWindows,
            float outwardSign, params Opening[] openings)
        {
            var rects = new WallOpening[openings.Length];
            for (int i = 0; i < openings.Length; i++) rects[i] = openings[i].Rect;
            string fullName = $"{name}_{floor}";
            Wall(parent, fullName, from, to, y, _config.FloorHeight, _config.ExteriorWallThickness, _exterior, true, rects);

            for (int i = 0; i < openings.Length; i++)
            {
                var o = openings[i];
                switch (o.Kind)
                {
                    case OpeningKind.Door:
                        DoorLeaf(parent, $"Door_{fullName}_{i}", from, to, y, o.Rect, trimThickness: _config.ExteriorWallThickness, glazed: true);
                        break;
                    case OpeningKind.Window:
                        // Усі вікна будинку — підйомні; розбиті — пролом на всю висоту, можна вилізти.
                        SlidingWindowIn(parent, $"Window_{fullName}_{i}", from, to, y, o.Rect, outwardSign);
                        break;
                    case OpeningKind.Gap:
                        break;
                    default:
                        var paneMaterial = o.Kind == OpeningKind.Glass ? _shopGlass : _glass;
                        // Перший поверх (вітрини, скло біля входу) — б'ється: з вулиці можна влізти.
                        if (floor == 1) BreakablePaneInOpening(parent, $"Glass_{fullName}_{i}", from, to, y, o.Rect, paneMaterial);
                        else PaneInOpening(parent, $"Glass_{fullName}_{i}", from, to, y, o.Rect, paneMaterial);
                        break;
                }
            }
        }

        void InteriorWall(Transform parent, string name, Vector2 from, Vector2 to, float y, params Opening[] openings)
        {
            var rects = new WallOpening[openings.Length];
            for (int i = 0; i < openings.Length; i++) rects[i] = openings[i].Rect;
            Wall(parent, name, from, to, y, WallHeight, _config.InteriorWallThickness, _roomWall != null ? _roomWall : _wall, false, rects);
            for (int i = 0; i < openings.Length; i++)
                if (openings[i].Kind == OpeningKind.Door)
                    DoorLeaf(parent, $"Door_{name}_{Mathf.RoundToInt(y)}_{i}", from, to, y, openings[i].Rect);
        }

        void DoorLeaf(Transform parent, string name, Vector2 from, Vector2 to, float y, WallOpening o, Material material = null,
            float trimThickness = -1f, bool glazed = false)
        {
            DoorTrim(parent, from, to, y, o, trimThickness < 0f ? _config.InteriorWallThickness : trimThickness);
            var leaf = Leaf(parent, name, from, to, y, o, -95f, "door", material != null ? material : _leaf, pushAway: true);
            var mesh = leaf.GetComponentInChildren<MeshRenderer>();
            // Філенки, ручки, скляна вставка — ламаються разом зі стулкою.
            // Скляні двері (у скляних перегородках) — лише ручки, без філенок поверх скла.
            var renderers = DoorDetails(leaf.transform.Find("Hinge"), mesh.transform, glazed, panels: material != _glassDoor);
            renderers.Insert(0, mesh);
            AddBreakable(leaf, "door", 3, renderers.ToArray(), mesh.GetComponent<Collider>(), _woodChips, fragments: 5,
                minImpactImpulse: DoorBreakImpulse);

            // Дерев'яні двері на поверхах з вогнем горять; згорілі — розвалюються (і пропускають вогонь далі).
            if (!glazed && material != _glassDoor && IsFireFloor(Mathf.RoundToInt(y / _config.FloorHeight) + 1))
            {
                var flammable = leaf.AddComponent<Flammable>();
                flammable.Setup(FireMaterialPresets.Wood);
                Set(flammable, so =>
                {
                    var list = so.FindProperty("_renderers");
                    list.arraySize = renderers.Count;
                    for (int i = 0; i < renderers.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
                });
                leaf.AddComponent<BreakWhenBurnt>();
            }
        }

        // Статичне скло в прорізі (з колайдером — не випасти з 7-го поверху).
        void PaneInOpening(Transform parent, string name, Vector2 from, Vector2 to, float y, WallOpening o, Material material)
        {
            var dir2 = (to - from).normalized;
            var dir = new Vector3(dir2.x, 0f, dir2.y);
            var rotation = Quaternion.Euler(0f, -Mathf.Atan2(dir.z, dir.x) * Mathf.Rad2Deg, 0f);
            var center = new Vector3(from.x, y, from.y) + dir * (o.Start + o.Width * 0.5f) + Vector3.up * ((o.Bottom + o.Top) * 0.5f);
            Box(parent, name, center, new Vector3(o.Width, o.Top - o.Bottom, 0.04f), material, rotation: rotation);
            PaneFrame(parent, center, rotation, o.Width, o.Top - o.Bottom, material == _shopGlass);
        }

        /// <summary>
        /// Скло в прорізі, що б'ється (як вікна): корінь з NetworkObject і <see cref="Breakable"/>, дочірнє скло
        /// з колайдером (CombineStatic об'єкти з NetworkObject не зливає — меш лишається окремим і ховається).
        /// Рама — статична. Б'ється сокирою, кулаком і кинутим важким предметом.
        /// </summary>
        void BreakablePaneInOpening(Transform parent, string name, Vector2 from, Vector2 to, float y, WallOpening o, Material material)
        {
            var dir2 = (to - from).normalized;
            var dir = new Vector3(dir2.x, 0f, dir2.y);
            var rotation = Quaternion.Euler(0f, -Mathf.Atan2(dir.z, dir.x) * Mathf.Rad2Deg, 0f);
            var center = new Vector3(from.x, y, from.y) + dir * (o.Start + o.Width * 0.5f) + Vector3.up * ((o.Bottom + o.Top) * 0.5f);
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(center, rotation);
            root.AddComponent<NetworkObject>();
            BoxLocal(root.transform, "Glass", Vector3.zero, new Vector3(o.Width, o.Top - o.Bottom, 0.04f), material);
            var glass = root.transform.Find("Glass");
            AddBreakable(root, "window", 1, glass.GetComponent<Renderer>(), glass.GetComponent<Collider>(), _glassShards,
                minImpactImpulse: WindowBreakImpulse);
            PaneFrame(parent, center, rotation, o.Width, o.Top - o.Bottom, material == _shopGlass);
        }

        GameObject Leaf(Transform parent, string name, Vector2 from, Vector2 to, float y, WallOpening o, float openAngle,
            string displayName, Material material, bool pushAway)
        {
            var dir2 = (to - from).normalized;
            var dir = new Vector3(dir2.x, 0f, dir2.y);
            var rotation = Quaternion.Euler(0f, -Mathf.Atan2(dir.z, dir.x) * Mathf.Rad2Deg, 0f);
            var hingePosition = new Vector3(from.x, y, from.y) + dir * o.Start + Vector3.up * o.Bottom;
            const float gap = 0.02f;
            var size = new Vector3(o.Width - gap * 2f, (o.Top - o.Bottom) - gap * 2f, 0.05f);
            return CreateOpenable(parent, name, hingePosition, rotation, new Vector3(gap, gap, 0f), size,
                openAngle, displayName, material, pushAway);
        }

        /// <summary>Мережевий об'єкт: корінь (NetworkObject + Openable) → Hinge → Leaf.</summary>
        GameObject CreateOpenable(Transform parent, string name, Vector3 hingePosition, Quaternion rotation,
            Vector3 leafOffset, Vector3 leafSize, float openAngle, string displayName, Material material, bool pushAway)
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
            var hingeBody = hinge.gameObject.AddComponent<Rigidbody>();
            hingeBody.isKinematic = true;
            hingeBody.interpolation = RigidbodyInterpolation.Interpolate;
            var contact = hinge.gameObject.AddComponent<OpenableContact>();
            Set(contact, so => so.FindProperty("_openable").objectReferenceValue = openable);

            Set(openable, so =>
            {
                so.FindProperty("_config").objectReferenceValue = _openableConfig;
                so.FindProperty("_hinge").objectReferenceValue = hinge;
                so.FindProperty("_hingeBody").objectReferenceValue = hingeBody;
                so.FindProperty("_openAngle").floatValue = openAngle;
                so.FindProperty("_displayName").stringValue = displayName;
                so.FindProperty("_pushAway").boolValue = pushAway;
            });
            return root;
        }

        /// <summary>Точкове світло кімнати + (необов'язково) вимикач на стіні.</summary>
        void RoomLight(Transform parent, string name, Vector3 lightPosition, Vector3? switchPosition, Vector3 switchNormal)
        {
            var lightGo = new GameObject($"{name}_Light");
            lightGo.transform.SetParent(parent, false);
            lightGo.transform.position = lightPosition;
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 8f;
            light.intensity = 3f;
            light.color = new Color(1f, 0.92f, 0.8f);
            light.shadows = LightShadows.None;
            if (switchPosition == null) return;

            var root = new GameObject($"{name}_Switch");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(switchPosition.Value, Quaternion.LookRotation(switchNormal, Vector3.up));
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
            Set(lightSwitch, so =>
            {
                so.FindProperty("_initialState").boolValue = true;
                so.FindProperty("_rocker").objectReferenceValue = rocker.transform;
                var lights = so.FindProperty("_lights");
                lights.arraySize = 1;
                lights.GetArrayElementAtIndex(0).objectReferenceValue = light;
            });
        }

        // ---------- Провулок ----------

        void BuildAlley()
        {
            var alley = Group("Alley");
            // Підлога проходу й провулку на рівні тротуару.
            float passageMaxZ = TowerMinZ - _config.ExteriorWallThickness * 0.5f;
            Box(alley, "PassageGround", new Vector3((TowerMinX + AlleyMinX) * 0.5f, -0.2f, (PassageMinZ + passageMaxZ) * 0.5f),
                new Vector3(AlleyMinX - TowerMinX, 0.4f, passageMaxZ - PassageMinZ), _sidewalk);
            Box(alley, "AlleyGround", new Vector3((AlleyMinX + AlleyMaxX) * 0.5f, -0.2f, (AlleyMinZ + AlleyMaxZ) * 0.5f),
                new Vector3(AlleyMaxX - AlleyMinX, 0.4f, AlleyMaxZ - AlleyMinZ), _asphalt);

            // Глухі цегляні стіни в кінцях провулку.
            Box(alley, "DeadEndSouth", new Vector3((AlleyMinX + AlleyMaxX) * 0.5f, 2f, AlleyMinZ), new Vector3(AlleyMaxX - AlleyMinX, 4f, 0.3f), _brick);
            Box(alley, "DeadEndNorth", new Vector3((AlleyMinX + AlleyMaxX) * 0.5f, 2f, AlleyMaxZ), new Vector3(AlleyMaxX - AlleyMinX, 4f, 0.3f), _brick);
            // Ворота-ґрати проходу з боку вулиці відчинені — лише стовпчики.
            Box(alley, "GatePost", new Vector3(TowerMinX - 0.1f, 1.3f, PassageMinZ + 0.15f), new Vector3(0.25f, 2.6f, 0.25f), _metal);

            // Сміттєві баки. Модель дивиться в +x — розвертаємо лицем у провулок, спиною до стіни.
            WorldProp("dumpster", new Vector3(AlleyMaxX - 1.4f, 0f, -18f), 180f);
            WorldProp("dumpster", new Vector3(AlleyMaxX - 1.4f, 0f, 16f), 180f);
        }

        // ---------- Сусідні будинки й фон ----------

        void BuildNeighbours()
        {
            var group = Group("Neighbours");
            // Схід (наш бік): до провулку.
            Building(group, new Vector3(TowerMinX, 0f, TowerMaxZ), new Vector3(AlleyMinX, 36f, 24f), 1, shopFacingX: -1f);
            Building(group, new Vector3(TowerMinX, 0f, 24f), new Vector3(AlleyMinX, 22f, BlockMaxZ), 2, shopFacingX: -1f);
            Building(group, new Vector3(TowerMinX, 0f, -27f), new Vector3(AlleyMinX, 18f, PassageMinZ), 3, shopFacingX: -1f);
            Building(group, new Vector3(TowerMinX, 0f, BlockMinZ), new Vector3(AlleyMinX, 45f, -27f), 0, shopFacingX: -1f);
            // Захід (навпроти).
            Building(group, new Vector3(-27f, 0f, BlockMinZ), new Vector3(-SidewalkOuter, 50f, -22f), 1, shopFacingX: 1f);
            Building(group, new Vector3(-27f, 0f, -22f), new Vector3(-SidewalkOuter, 24f, -4f), 2, shopFacingX: 1f);
            Building(group, new Vector3(-27f, 0f, -4f), new Vector3(-SidewalkOuter, 33f, 14f), 0, shopFacingX: 1f);
            Building(group, new Vector3(-27f, 0f, 14f), new Vector3(-SidewalkOuter, 60f, BlockMaxZ), 3, shopFacingX: 1f);
            // За провулком.
            Building(group, new Vector3(AlleyMaxX, 0f, BlockMinZ), new Vector3(58f, 30f, -5f), 2, 0f);
            Building(group, new Vector3(AlleyMaxX, 0f, -5f), new Vector3(58f, 52f, BlockMaxZ), 1, 0f);
        }

        /// <summary>
        /// Фонові висотки вздовж вулиці за межами кварталу — без колайдерів і (далеко) без тіней.
        /// Наприкінці вулиці — висока вежа зі ступінчастою верхівкою (точка перспективи).
        /// </summary>
        void BuildBackdrop()
        {
            var group = Group("Backdrop");
            var random = new System.Random(_config.BackdropSeed);
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

            foreach (float dirZ in new[] { -1f, 1f })
            foreach (float side in new[] { -1f, 1f })
            {
                float z = BlockMaxZ;
                while (z < _config.BackdropLength)
                {
                    // Ближче — середньоповерхівки City Kit, далі — хмарочоси.
                    float depth = z < 90f
                        ? CityModel(group, MidRises[random.Next(MidRises.Length)], side, dirZ, dirZ * z, Range(1.8f, 2.6f))
                        : CityModel(group, Skyscrapers[random.Next(Skyscrapers.Length)], side, dirZ, dirZ * z, Range(1.6f, 2.8f));
                    z += depth + (random.NextDouble() < 0.2 ? 6f : 0.5f);
                }
            }

            // Вежа в кінці вулиці трохи збоку від осі.
            var tower = new Vector3(-8f, 0f, _config.BackdropLength + 30f);
            float[] widths = { 34f, 26f, 18f, 10f, 4f };
            float[] heights = { 120f, 40f, 25f, 18f, 30f };
            float y = 0f;
            for (int i = 0; i < widths.Length; i++)
            {
                float w = widths[i] * 0.5f;
                Building(group, new Vector3(tower.x - w, y, tower.z - w), new Vector3(tower.x + w, y + heights[i], tower.z + w),
                    1, 0f, collider: false, shadows: false);
                y += heights[i];
            }
        }

        /// <summary>
        /// Будинок-коробка з текстурою вікон (UV у метрах). Нижній поверх з боку вулиці — вітрина з навісом.
        /// </summary>
        void Building(Transform parent, Vector3 min, Vector3 max, int facade, float shopFacingX, bool collider = true, bool shadows = true)
        {
            var size = max - min;
            var go = new GameObject("Building");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3((min.x + max.x) * 0.5f, min.y, (min.z + max.z) * 0.5f);
            go.AddComponent<MeshFilter>().sharedMesh = FacadeMesh(size);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _facades[facade % _facades.Length];
            renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (collider)
            {
                var box = go.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, size.y * 0.5f, 0f);
                box.size = size;
            }
            go.isStatic = true;
            // Вінцевий карниз і міжповерховий пояс над першим поверхом.
            Box(go.transform, "Cornice", new Vector3(go.transform.position.x, max.y - 0.3f, go.transform.position.z),
                new Vector3(size.x + 0.5f, 0.6f, size.z + 0.5f), _cornice, collider: false, castShadows: shadows);
            if (min.y <= 0f)
                Box(go.transform, "Band", new Vector3(go.transform.position.x, 4.1f, go.transform.position.z),
                    new Vector3(size.x + 0.3f, 0.3f, size.z + 0.3f), _cornice, collider: false, castShadows: false);
            // Дерев'яна водонапірна бочка на даху — нью-йоркський силует.
            if (collider && size.y < 40f && (Mathf.RoundToInt(min.z) & 1) == 0)
            {
                var top = new Vector3(go.transform.position.x + size.x * 0.2f, max.y, go.transform.position.z);
                foreach (var leg in new[] { new Vector3(-0.8f, 0f, -0.8f), new Vector3(0.8f, 0f, -0.8f), new Vector3(-0.8f, 0f, 0.8f), new Vector3(0.8f, 0f, 0.8f) })
                    Box(go.transform, "TowerLeg", top + leg + Vector3.up * 1f, new Vector3(0.15f, 2f, 0.15f), _escapeMetal, collider: false);
                Cylinder(go.transform, "WaterTower", go.transform.InverseTransformPoint(top + Vector3.up * 3.2f), new Vector3(2.4f, 1.2f, 2.4f), _tankWood, collider: false);
                Cylinder(go.transform, "WaterTowerRoof", go.transform.InverseTransformPoint(top + Vector3.up * 4.6f), new Vector3(2.6f, 0.2f, 2.6f), _escapeMetal, collider: false);
            }
            if (!collider || min.y > 0f) return;
            // Ближні будинки — об'ємні деталі фасаду до вулиці (або до провулку), як у головного будинку.
            DecorateFacade(go.transform, min, max, Mathf.Approximately(shopFacingX, 0f) ? -1f : shopFacingX, facade,
                shops: !Mathf.Approximately(shopFacingX, 0f), shadows);
        }

        // Межі: невидимі стіни поперек вулиці в кінцях ігрової зони.
        void BuildBounds()
        {
            var group = Group("Bounds");
            foreach (float z in new[] { PlayMinZ, PlayMaxZ })
            {
                var go = new GameObject("InvisibleWall");
                go.transform.SetParent(group, false);
                go.transform.position = new Vector3(0f, 3f, z);
                go.AddComponent<BoxCollider>().size = new Vector3(SidewalkOuter * 2f, 7f, 0.5f);
                go.isStatic = true;
            }
        }

        // ---------- Машини ----------

        /// <summary>
        /// Пожежна машина і швидка — на місцях стоянки перед будинком (приїзд — сценарій).
        /// Корінь — колайдер під модель; модель Kenney — дочірній Visual.
        /// </summary>
        void BuildVehicles()
        {
            var group = Group("Vehicles");
            Vehicle(group, "FireTruck", CarKit + "firetruck.fbx", new Vector3(3.5f, -RoadDepth, -2f));
            Vehicle(group, "Ambulance", CarKit + "ambulance.fbx", new Vector3(3.5f, -RoadDepth, 14f));
            var point = new GameObject("AmbulancePoint").transform;
            point.SetParent(group, false);
            point.SetPositionAndRotation(new Vector3(3.5f, -RoadDepth + 0.05f, 10.3f), Quaternion.Euler(0f, 180f, 0f));
        }

        static void Vehicle(Transform parent, string name, string modelPath, Vector3 position)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null)
            {
                Debug.LogWarning($"[Setup] Vehicle model not found: {modelPath}");
                return;
            }
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            visual.name = "Visual";
            visual.transform.localPosition = Vector3.zero;
            foreach (var c in visual.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);

            var bounds = new Bounds(position, Vector3.zero);
            foreach (var r in visual.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
            var box = root.AddComponent<BoxCollider>();
            box.center = bounds.center - position;
            box.size = bounds.size;
            // Машина їде в катсцені — кінематичне тіло, щоб рухомий колайдер не був «статичним».
            var body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
        }

        // ---------- Огородження ----------

        /// <summary>
        /// Бар'єри-«козли» поперек дороги в кінцях ігрової зони і конуси навколо машини.
        /// Їх показує й піднімає сценарій (ScenarioStage); колайдери — на кінематичних тілах.
        /// </summary>
        void BuildBarriers()
        {
            var group = Group(BarriersName);
            // Фізичні копії для ScenarioPropHandoff.
            _props.Get("Sawhorse");
            _props.Get("cone");
            var red = Mat("Street_BarrierRed", new Color(0.8f, 0.14f, 0.1f));
            foreach (float z in new[] { -28f, 28f })
            for (float x = -5.25f; x <= 5.3f; x += 3.5f)
                Sawhorse(group, new Vector3(x, -RoadDepth, z), red);
            // Тротуари теж перекриті (за огородженням — невидимі стіни).
            // Трохи ближче до центру, ніж дорожні, — щоб не впиратися в ліхтарі.
            foreach (float z in new[] { -27.4f, 27.4f })
            foreach (float x in new[] { -9f, 9f })
                Sawhorse(group, new Vector3(x, 0f, z), red);

            var cone = AssetDatabase.LoadAssetAtPath<GameObject>(CarKit + "cone.fbx");
            if (cone == null) return;
            var conePositions = new[]
            {
                new Vector3(1.4f, -RoadDepth, -7f), new Vector3(1.4f, -RoadDepth, -3f), new Vector3(1.4f, -RoadDepth, 1f),
                new Vector3(3.5f, -RoadDepth, -7.5f), new Vector3(1.4f, -RoadDepth, 10f), new Vector3(1.4f, -RoadDepth, 18f),
            };
            foreach (var position in conePositions)
            {
                var root = new GameObject("Cone");
                root.transform.SetParent(group, false);
                root.transform.position = position;
                var model = (GameObject)PrefabUtility.InstantiatePrefab(cone, root.transform);
                model.name = "Visual";
                model.transform.localPosition = Vector3.zero;
                foreach (var c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                var box = root.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.35f, 0f);
                box.size = new Vector3(0.45f, 0.7f, 0.45f);
                root.AddComponent<Rigidbody>().isKinematic = true;
            }
        }

        // «Козел» 3.2 м: дві смугасті дошки на двох А-подібних ніжках.
        void Sawhorse(Transform parent, Vector3 position, Material red)
        {
            var root = new GameObject("Barrier");
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            root.AddComponent<Rigidbody>().isKinematic = true;
            const float width = 3.2f;
            foreach (float x in new[] { -1.4f, 1.4f })
            {
                Part($"Leg", new Vector3(x, 0.55f, 0.18f), new Vector3(0.08f, 1.1f, 0.08f), _metal, Quaternion.Euler(-12f, 0f, 0f));
                Part($"Leg", new Vector3(x, 0.55f, -0.18f), new Vector3(0.08f, 1.1f, 0.08f), _metal, Quaternion.Euler(12f, 0f, 0f));
            }
            foreach (float y in new[] { 0.6f, 1.0f })
            {
                // Смуги: червоний/білий по 0.4 м.
                for (int i = 0; i < 8; i++)
                {
                    float x = -width * 0.5f + 0.2f + i * 0.4f;
                    Part("Stripe", new Vector3(x, y, 0f), new Vector3(0.4f, 0.22f, 0.05f), i % 2 == 0 ? red : _white, Quaternion.identity);
                }
            }

            void Part(string name, Vector3 local, Vector3 size, Material material, Quaternion rotation)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = name;
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = local;
                go.transform.localRotation = rotation;
                go.transform.localScale = size;
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
            }
        }

        // ---------- Точки камери катсцени ----------

        /// <summary>
        /// Кадр 0 — повтор вибуху (камера над вулицею, на вікно); кадр 1 — машини заїжджають (камера низько
        /// на розмітці, стежить за пожежною); кадр 2 — огородження і швидка (камера з півночі вздовж вулиці).
        /// </summary>
        void BuildCutscenePoints()
        {
            var group = Group(CutsceneName);
            var explosion = _root.Find(ExplosionPointPath);
            var truck = _root.Find(VehiclePaths[0]);

            Transform Point(string name, Vector3 position, Vector3? lookAt = null)
            {
                var t = new GameObject(name).transform;
                t.SetParent(group, false);
                t.position = position;
                if (lookAt.HasValue) t.rotation = Quaternion.LookRotation(lookAt.Value - position, Vector3.up);
                return t;
            }

            Point("Shot0_From", new Vector3(-6f, 7f, -20f), explosion.position);
            Point("Shot0_To", new Vector3(-2f, 10f, -13f), explosion.position);
            var look0 = Point("Shot0_LookAt", explosion.position);
            look0.SetParent(explosion, true);

            Point("Shot1_From", new Vector3(-1.5f, 0.6f, -26f));
            Point("Shot1_To", new Vector3(0.5f, 1.4f, -15f));
            var look1 = Point("Shot1_LookAt", truck.position + Vector3.up * 1.5f);
            look1.SetParent(truck, true);

            Point("Shot2_From", new Vector3(-5f, 6f, 40f), new Vector3(1f, 0f, 20f));
            Point("Shot2_To", new Vector3(-3f, 3.5f, 35f), new Vector3(3f, 1f, 14f));
            Point("Shot2_LookAt", new Vector3(1.5f, 0.6f, 24f));
        }

        // ---------- Територія вогню ----------

        /// <summary>
        /// Зони вогню (<see cref="FireArea"/>): кожен поверх з вогнем — увесь план без сходових кліток (і без дірки 4-го),
        /// балкон 3-го поверху, дах (без будки клітки) і провулок біля щитка (синій вогонь). На клітинки їх ділить
        /// <see cref="FireSystem"/>; клітинки, що потрапили в стіну, він відкидає сам. Де саме горить — групи вогню
        /// (<c>Level/FireGroups</c>, <see cref="BuildAnchors"/>).
        /// </summary>
        void BuildFireAreas()
        {
            var group = Group(FireAreasName);
            float inset = _config.FireAreaInset;
            float check = WallHeight - 0.5f;
            void Area(string name, float y, float minX, float maxX, float minZ, float maxZ, FireMaterial material, float solidCheck)
            {
                var go = new GameObject(name);
                go.transform.SetParent(group, false);
                go.transform.position = new Vector3((minX + maxX) * 0.5f, y, (minZ + maxZ) * 0.5f);
                go.AddComponent<FireArea>().Setup(new Vector2(maxX - minX, maxZ - minZ), material, material == null, solidCheck);
            }

            foreach (int floor in _config.FireFloors)
            {
                float y = FloorBase(floor);
                Area($"Floor_{floor}", y, TowerMinX + inset, TowerMaxX - inset, TowerMinZ + inset, TowerMaxZ - inset, FloorFireMaterial(PlanFor(floor)), check);
                foreach (StairSide side in new[] { StairSide.North, StairSide.South })
                {
                    if (floor == 1 && side == StairSide.South) continue;   // на 1-му поверсі S-клітки немає — зал
                    Area($"NoStairs{side}_{floor}", y, StairMinX, TowerMaxX, BandMinZ(side), BandMaxZ(side), null, check);
                }
                if (floor == HoleFloor) Area($"NoHole_{floor}", y, CorridorMinX - 0.3f, CorridorMaxX + 0.3f, HoleMinZ - 0.3f, HoleMaxZ + 0.3f, null, check);
                if (floor == BalconyFloor)
                    Area($"Balcony_{floor}", y, BalconyMinX + 0.1f, TowerMinX - Et * 0.5f - 0.05f, BalconyMinZ + 0.1f, BalconyMaxZ - 0.1f, FireMaterialPresets.Wood, 1f);
            }
            // Дах (руберойд) без будки клітки й провулок біля щитка.
            float roofY = FloorBase(_config.FloorCount + 1);
            var roofSide = ArrivalSide(_config.FloorCount + 1);
            Area("Roof", roofY, TowerMinX + inset, TowerMaxX - inset, TowerMinZ + inset, TowerMaxZ - inset, FireMaterialPresets.Linoleum, 1f);
            Area("NoRoofHut", roofY, StairMinX - 0.2f, TowerMaxX, BandMinZ(roofSide) - 0.2f, BandMaxZ(roofSide) + 0.2f, null, 1f);
            // Провулок: синій вогонь на всю ширину перед рубильником (обійти не вийде — лише піском).
            Area("Alley", 0f, AlleyMinX + 0.3f, AlleyMaxX - 0.4f, -10f, 2f, FireMaterialPresets.Linoleum, 2.5f);
        }

        static FireMaterial FloorFireMaterial(FloorPlan plan) => plan switch
        {
            FloorPlan.Hall => FireMaterialPresets.Linoleum,
            FloorPlan.OpenOffice => FireMaterialPresets.Carpet,
            _ => FireMaterialPresets.Parquet,
        };

        // ---------- Електрика ----------

        /// <summary>
        /// Головний рубильник будинку — на задній стіні в провулку (<c>Anchors/Alley/Panel</c>): вимикає весь будинок.
        /// На кожному поверсі з вогнем: щиток біля N-клітки, розетки біля фасаду й ззаду; на 2-му — комп'ютер на столі.
        /// Опора з дротом (без щитка) — у провулку: дріт лежить у зоні синього вогню перед рубильником.
        /// </summary>
        void BuildElectric()
        {
            var group = Group(ElectricGroupName);
            float it = _config.InteriorWallThickness, t = _config.ExteriorWallThickness;
            // Головний рубильник на задньому фасаді (у провулку): знеструмлює всю будівлю.
            var main = Panel(group, "MainBreaker", new Vector3(TowerMaxX + t * 0.5f + 0.09f, 1.5f, AlleyPanelZ), Vector3.right, scale: 1.8f,
                displayName: "main breaker");
            BuildingPower(group, main);
            foreach (int floor in _config.FireFloors)
            {
                float y = FloorBase(floor);
                var panel = group.Find($"Panel_{floor}").GetComponent<ElectricPanel>();
                Socket(group, $"SocketA_{floor}", new Vector3(TowerMinX + t * 0.5f + 0.01f, y + 0.45f, -10.2f), Vector3.right, panel);
                Socket(group, $"SocketBack_{floor}", new Vector3(TowerMaxX - t * 0.5f - 0.01f, y + 0.45f, -5f), Vector3.left, panel);
                if (floor != 2) continue;
                // Стіл — меблі open-space (OfficePlan), комп'ютер — на ньому.
                Computer(group, new Vector3(27f, y + 0.77f, -5.85f), panel);
            }

            // Опора в провулку без щитка: дріт звисає згори в зону синього вогню перед рубильником і завжди під струмом.
            var pole = AlleyPolePosition;
            Box(group, "Pole", pole + new Vector3(0f, 3f, 0f), new Vector3(0.25f, 6f, 0.25f), _leaf);
            var anchor = new GameObject("WireAnchor").transform;
            anchor.SetParent(group, false);
            anchor.position = pole + new Vector3(0f, 5.6f, 0f);
        }

        ElectricPanel Panel(Transform parent, string name, Vector3 position, Vector3 normal, float scale = 1f,
            ElectricPanel upstream = null, string displayName = "power")
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(normal, Vector3.up));
            root.transform.localScale = Vector3.one * scale;
            root.AddComponent<NetworkObject>();

            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "Box";
            box.transform.SetParent(root.transform, false);
            box.transform.localScale = new Vector3(0.4f, 0.5f, 0.1f);
            box.GetComponent<MeshRenderer>().sharedMaterial = _dark;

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
            lamp.GetComponent<MeshRenderer>().sharedMaterial = _indicator;

            var panel = root.AddComponent<ElectricPanel>();
            Set(panel, so =>
            {
                so.FindProperty("_initialState").boolValue = true;
                so.FindProperty("_lever").objectReferenceValue = lever;
                so.FindProperty("_indicator").objectReferenceValue = lamp.GetComponent<MeshRenderer>();
                so.FindProperty("_upstream").objectReferenceValue = upstream;
                so.FindProperty("_displayName").stringValue = displayName;
            });
            return panel;
        }

        void Socket(Transform parent, string name, Vector3 position, Vector3 normal, ElectricPanel panel)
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
            plate.GetComponent<MeshRenderer>().sharedMaterial = _dark;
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
            cord.sharedMaterial = _cable;

            var socket = root.AddComponent<PowerSocket>();
            Set(socket, so =>
            {
                so.FindProperty("_config").objectReferenceValue = _electricConfig;
                so.FindProperty("_panel").objectReferenceValue = panel;
                so.FindProperty("_plugPoint").objectReferenceValue = plug;
                so.FindProperty("_cord").objectReferenceValue = cord;
                so.FindProperty("_rope").objectReferenceValue = PropPrefabBuilder.LoadOrCreateRopeConfig();
                so.FindProperty("_handle").objectReferenceValue = PropPrefabBuilder.AddRopeHandle(root, "cord");
            });
        }

        void Computer(Transform parent, Vector3 position, ElectricPanel panel)
        {
            var root = new GameObject("Computer");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, Quaternion.LookRotation(Vector3.forward, Vector3.up));
            root.AddComponent<NetworkObject>();

            var monitor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            monitor.name = "Monitor";
            monitor.transform.SetParent(root.transform, false);
            monitor.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            monitor.transform.localScale = new Vector3(0.5f, 0.36f, 0.08f);
            monitor.GetComponent<MeshRenderer>().sharedMaterial = _dark;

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
            stand.GetComponent<MeshRenderer>().sharedMaterial = _dark;

            var computer = root.AddComponent<PowerComputer>();
            Set(computer, so =>
            {
                so.FindProperty("_initialState").boolValue = true;
                so.FindProperty("_panel").objectReferenceValue = panel;
                so.FindProperty("_screen").objectReferenceValue = screen.GetComponent<MeshRenderer>();
            });
        }

        // ---------- Вода, пісок ----------

        /// <summary>
        /// Кран-раковина на кожному поверсі з вогнем (біля стіни N-клітки); фонтан на західному тротуарі
        /// (проводить струм, у ньому гасне гравець); бак на даху (StreetLevelBuilder.Tower).
        /// Купку піску з відром у провулку ставить модуль Building (<c>Anchors/Alley/Sand</c>).
        /// </summary>
        void BuildWaterSources()
        {
            var group = Group(WaterSourcesName);
            var water = Mat("Greybox_Water", new Color(0.25f, 0.5f, 0.85f));
            var stone = Mat("Greybox_Stone", new Color(0.45f, 0.43f, 0.4f));
            float t = _config.ExteriorWallThickness;

            foreach (int floor in _config.FireFloors)
            {
                // Раковина спиною до стіни; кран — з боку стіни (локальна −x).
                var (position, wall) = TapPlacement(floor);
                var sink = Source(group, $"Tap_{floor}", "tap", position, false);
                sink.rotation = Quaternion.FromToRotation(Vector3.left, wall);
                BoxLocal(sink, "Cabinet", new Vector3(0f, 0.42f, 0f), new Vector3(0.6f, 0.84f, 0.8f), _leaf);
                BoxLocal(sink, "Basin", new Vector3(0.02f, 0.86f, 0f), new Vector3(0.45f, 0.04f, 0.6f), water);
                BoxLocal(sink, "Faucet", new Vector3(-0.22f, 1.0f, 0f), new Vector3(0.06f, 0.24f, 0.06f), _metal);
                BoxLocal(sink, "Spout", new Vector3(-0.14f, 1.1f, 0f), new Vector3(0.18f, 0.04f, 0.04f), _metal);
            }

            // Фонтан: круглий кам'яний борт 0.5 м, вода зверху.
            var fountain = Source(group, "Fountain", "fountain", new Vector3(-9f, 0f, 12f), true,
                new Vector3(0f, 0.45f, 0f), 1.1f, 0.6f);
            Cylinder(fountain, "Rim", new Vector3(0f, 0.25f, 0f), new Vector3(2.8f, 0.25f, 2.8f), stone, collider: true);
            Cylinder(fountain, "Water", new Vector3(0f, 0.46f, 0f), new Vector3(2.4f, 0.01f, 2.4f), water, collider: false);
            Cylinder(fountain, "Column", new Vector3(0f, 0.9f, 0f), new Vector3(0.3f, 0.45f, 0.3f), stone, collider: true);
        }

        // Де стоїть раковина на поверсі: позиція (на підлозі) і напрям до стіни за нею.
        (Vector3, Vector3) TapPlacement(int floor)
        {
            float y = FloorBase(floor), it = _config.InteriorWallThickness;
            // Біля південної стіни N-клітки (зал 1–2 поверху / задня північна кімната 3–5), правіше за щиток.
            return (new Vector3(28.3f, y, StairNMinZ - it * 0.5f - 0.4f), Vector3.forward);
        }

        static Transform Source(Transform parent, string name, string displayName, Vector3 position, bool conductive,
            Vector3 surface = default, float radius = 1f, float heightTolerance = 0.4f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var source = go.AddComponent<WaterSource>();
            Set(source, so =>
            {
                so.FindProperty("_displayName").stringValue = displayName;
                so.FindProperty("_conductive").boolValue = conductive;
                so.FindProperty("_surfaceOffset").vector3Value = surface;
                so.FindProperty("_radius").floatValue = radius;
                so.FindProperty("_heightTolerance").floatValue = heightTolerance;
            });
            return go.transform;
        }

        // ---------- Шланг ----------

        /// <summary>Гідранти на східному тротуарі й у провулку; патрубок на правому боці пожежної машини.</summary>
        void BuildHoseConnectors()
        {
            var group = Group(HoseConnectorsName);
            var red = Mat("Greybox_Hydrant", new Color(0.8f, 0.12f, 0.1f));
            Hydrant(group, "Hydrant", new Vector3(RoadHalf + 0.9f, 0f, -16f), red);
            Hydrant(group, "HydrantAlley", new Vector3(AlleyMaxX - 0.5f, 0f, -14f), red);

            // Патрубок — дитина машини: їде разом з нею (in-scene NetworkObject не перепідвішується, лише рухається з батьком).
            var truckRoot = _root.Find(VehiclePaths[0]);
            var truck = Connector(truckRoot != null ? truckRoot : group, "TruckOutlet", "fire truck", new Vector3(4.95f, -RoadDepth, -1.7f), canBurst: false);
            BoxAt(truck, "Panel", new Vector3(0f, 0.8f, 0f), new Vector3(0.15f, 0.5f, 0.5f), _metal);
            SetConnectorParts(truck, new Vector3(0.15f, 0.72f, 0f), new Vector3(0.16f, 0.18f, 0.18f),
                new Vector3(0.12f, 0.98f, 0f), red, red, Vector3.right);
        }

        void Hydrant(Transform parent, string name, Vector3 position, Material red)
        {
            var hydrant = Connector(parent, name, "hydrant", position, canBurst: true);
            Cylinder(hydrant, "Body", new Vector3(0f, 0.45f, 0f), new Vector3(0.35f, 0.45f, 0.35f), red, collider: true);
            Cylinder(hydrant, "Cap", new Vector3(0f, 0.93f, 0f), new Vector3(0.42f, 0.04f, 0.42f), red, collider: false);
            SetConnectorParts(hydrant, new Vector3(-0.24f, 0.55f, 0f), new Vector3(0.16f, 0.18f, 0.18f),
                new Vector3(0f, 1.0f, 0f), _dark, _dark, Vector3.left);
            var geyser = (ParticleSystem)PrefabUtility.InstantiatePrefab(_hydrantGeyser, hydrant);
            geyser.transform.localPosition = new Vector3(0f, 1f, 0f);
            geyser.transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            Set(hydrant.GetComponent<HoseConnector>(), so => so.FindProperty("_geyser").objectReferenceValue = geyser);
        }

        Transform Connector(Transform parent, string name, string displayName, Vector3 position, bool canBurst)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.AddComponent<NetworkObject>();
            var connector = go.AddComponent<HoseConnector>();
            Set(connector, so =>
            {
                so.FindProperty("_displayName").stringValue = displayName;
                so.FindProperty("_config").objectReferenceValue = _hoseConfig;
                so.FindProperty("_canBurst").boolValue = canBurst;
            });
            return go.transform;
        }

        void SetConnectorParts(Transform root, Vector3 couplingLocal, Vector3 couplingSize, Vector3 handleLocal,
            Material couplingMaterial, Material handleMaterial, Vector3 outletDirection)
        {
            var coupling = GameObject.CreatePrimitive(PrimitiveType.Cube);
            coupling.name = "Coupling";
            coupling.transform.SetParent(root, false);
            coupling.transform.localPosition = couplingLocal;
            coupling.transform.localScale = couplingSize;
            coupling.GetComponent<MeshRenderer>().sharedMaterial = couplingMaterial;
            Set(coupling.AddComponent<HoseCoupling>(), so =>
                so.FindProperty("_connector").objectReferenceValue = root.GetComponent<HoseConnector>());

            var outlet = new GameObject("OutletPoint").transform;
            outlet.SetParent(root, false);
            outlet.localPosition = couplingLocal;
            outlet.localRotation = Quaternion.LookRotation(outletDirection, Vector3.up);
            var jet = (ParticleSystem)PrefabUtility.InstantiatePrefab(_hoseJet, outlet);
            jet.transform.localPosition = Vector3.zero;
            jet.transform.localRotation = Quaternion.identity;

            var handle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            handle.name = "ValveHandle";
            handle.transform.SetParent(root, false);
            handle.transform.localPosition = handleLocal;
            handle.transform.localScale = new Vector3(0.35f, 0.05f, 0.07f);
            handle.GetComponent<MeshRenderer>().sharedMaterial = handleMaterial;

            Set(root.GetComponent<HoseConnector>(), so =>
            {
                so.FindProperty("_outlet").objectReferenceValue = outlet;
                so.FindProperty("_valveHandle").objectReferenceValue = handle.transform;
                so.FindProperty("_outletJet").objectReferenceValue = jet;
            });
        }

        // ---------- Дошки ----------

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
            plank.transform.localRotation = Quaternion.Euler(0f, 0f, (index * 37 % 13 - 6) * 0.8f);
            var renderer = plank.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            AddBreakable(root, "boards", 2, renderer, plank.GetComponent<Collider>(), _woodChips, fragments: 2,
                minImpactImpulse: DoorBreakImpulse);
        }

        /// <summary>
        /// Імпульс кинутого предмета, що рахується як один удар сокирою по дверях і дошках, Н·с:
        /// стілець (~5 кг × 8 м/с) — 2 удари, вогнегасник — 1–2, чашка — нічого.
        /// </summary>
        const float DoorBreakImpulse = 15f;

        static void AddBreakable(GameObject root, string displayName, int hits, Renderer renderer, Collider collider,
            ParticleSystem debris, int fragments = 0, float minImpactImpulse = 0f) =>
            AddBreakable(root, displayName, hits, new[] { renderer }, collider, debris, fragments, minImpactImpulse);

        static void AddBreakable(GameObject root, string displayName, int hits, Renderer[] rendererList, Collider collider,
            ParticleSystem debris, int fragments = 0, float minImpactImpulse = 0f)
        {
            var breakable = root.AddComponent<Breakable>();
            Set(breakable, so =>
            {
                so.FindProperty("_displayName").stringValue = displayName;
                so.FindProperty("_hitsToBreak").intValue = hits;
                so.FindProperty("_debris").objectReferenceValue = debris;
                so.FindProperty("_fragmentCount").intValue = fragments;
                so.FindProperty("_minImpactImpulse").floatValue = minImpactImpulse;
                var renderers = so.FindProperty("_renderers");
                renderers.arraySize = rendererList.Length;
                for (int i = 0; i < rendererList.Length; i++)
                    renderers.GetArrayElementAtIndex(i).objectReferenceValue = rendererList[i];
                var colliders = so.FindProperty("_colliders");
                colliders.arraySize = 1;
                colliders.GetArrayElementAtIndex(0).objectReferenceValue = collider;
            });
        }

        // ---------- Точки спавну предметів ----------

        Transform PropPoints => _propPointsGroup != null ? _propPointsGroup : (_propPointsGroup = Group(PropPointsName));

        /// <summary>
        /// Фізичний предмет локації: точка спавну "<key>_<n>" (PropSpawner спавнить префаб WorldPropBuilder
        /// на старті раунду й повертає на місце при скиданні). Позиція — на підлозі (півот префаба — центр низу).
        /// </summary>
        void WorldProp(string key, Vector3 floorPosition, float yaw)
        {
            if (_props.Get(key) == null) return;
            _propCounts.TryGetValue(key, out int n);
            _propCounts[key] = n + 1;
            var p = new GameObject($"{key}_{n}").transform;
            p.SetParent(PropPoints, false);
            p.SetPositionAndRotation(floorPosition + Vector3.up * 0.02f, Quaternion.Euler(0f, yaw, 0f));
        }

        void BuildPropPoints()
        {
            var group = PropPoints;
            void Point(string prefab, int index, Vector3 position, float yaw = 0f, bool coopOnly = false)
            {
                var p = new GameObject($"{prefab}_{index}{(coopOnly ? CoopOnlySuffix : string.Empty)}").transform;
                p.SetParent(group, false);
                p.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            }

            // Спорядження — на східному тротуарі біля пожежної машини, південніше кратера (x 6..10, z −3..3).
            // Соло: рукав, водяний і порошковий вогнегасники, сокира. Кооп додає ще рукав, сокиру, пульверизатор і відро.
            Point("Hose", 0, new Vector3(7.8f, 0.3f, -6.5f), 180f);
            Point("Hose", 1, new Vector3(7.8f, 0.3f, -8f), 180f, coopOnly: true);
            Point("Axe", 0, new Vector3(8.6f, 0.3f, -9.5f), 90f);
            Point("Axe", 1, new Vector3(8.6f, 0.3f, -10.5f), 90f, coopOnly: true);
            Point("WaterExtinguisher", 0, new Vector3(8.4f, 0.4f, -12f));
            Point("PowderExtinguisher", 0, new Vector3(9.1f, 0.4f, -12f));
            Point("Sprayer", 0, new Vector3(9.8f, 0.3f, -12f), coopOnly: true);
            Point("Bucket", 0, new Vector3(8.4f, 0.3f, -13.5f), coopOnly: true);
            // Біля швидкої — одна аптечка (сама швидка ще й лікує тих, хто підійшов, — HealthSystem).
            Point("Medkit", 9, new Vector3(7.6f, 0.3f, 12.5f), 90f);
            // Провулок: відро біля купки піску, ящики, каміння; кінець дроту — у зоні синього вогню перед рубильником.
            // Відро в провулку (біля піску) ставить BuildingBuilder (Bucket_5) разом з виділенням.
            Point("Crate", 0, new Vector3(34f, 0.45f, 12f));
            Point("Crate", 1, new Vector3(34.4f, 0.45f, 13.2f), 20f);
            Point("Crate", 2, new Vector3(14f, 0.45f, -17f), -10f);
            Point("Rock", 0, new Vector3(35.5f, 0.3f, 4f));
            Point("Rock", 1, new Vector3(36f, 0.3f, 4.6f));
            Point("LiveWire", 0, AlleyWireEndPosition + Vector3.up * 0.15f);
            // Поверх 1: сокира й порошковий вогнегасник (варіант Б для 2-го поверху), фен біля задньої розетки.
            Point("Axe", 2, new Vector3(27.5f, 0.3f, -12.5f), 90f);
            Point("PowderExtinguisher", 1, new Vector3(22.5f, 0.4f, 10.3f));
            Point("HairDryer", 0, new Vector3(29.8f, 0.3f, -5.6f));
            // Поверх 2: другий порошковий біля прибуття, водяний — біля виходу.
            float y2 = FloorBase(2);
            Point("PowderExtinguisher", 2, new Vector3(22.6f, y2 + 0.4f, 12.8f));
            Point("WaterExtinguisher", 1, new Vector3(22.6f, y2 + 0.4f, -12.5f));
            // Поверх 3: водяний вогнегасник у південному холі (для вогню на балконі).
            Point("WaterExtinguisher", 2, new Vector3(23f, FloorBase(3) + 0.4f, -14f));
        }

        // ---------- Фасади: меш і текстура ----------

        /// <summary>Коробка з UV у метрах (текстура фасаду тайлиться); основа — у y = 0, центр по XZ.</summary>
        Mesh FacadeMesh(Vector3 size)
        {
            if (_facadeMeshes.TryGetValue(size, out var cached)) return cached;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float hx = size.x * 0.5f, hz = size.z * 0.5f;

            // Нормаль грані = Cross(v, u); трикутники (0,2,1),(0,3,2) — передня грань у Unity.
            void Face(Vector3 origin, Vector3 u, Vector3 v, float uLen, float vLen, bool textured)
            {
                int i = verts.Count;
                verts.Add(origin);
                verts.Add(origin + u * uLen);
                verts.Add(origin + u * uLen + v * vLen);
                verts.Add(origin + v * vLen);
                if (textured)
                {
                    float uu = uLen / FacadeTileU, vv = vLen / FacadeTileV;
                    uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(uu, 0f));
                    uvs.Add(new Vector2(uu, vv)); uvs.Add(new Vector2(0f, vv));
                }
                else
                    for (int k = 0; k < 4; k++) uvs.Add(new Vector2(0.01f, 0.01f));
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 1);
                tris.Add(i); tris.Add(i + 3); tris.Add(i + 2);
            }

            Face(new Vector3(hx, 0f, -hz), Vector3.forward, Vector3.up, size.z, size.y, true);  // +x
            Face(new Vector3(-hx, 0f, hz), Vector3.back, Vector3.up, size.z, size.y, true);     // −x
            Face(new Vector3(hx, 0f, hz), Vector3.left, Vector3.up, size.x, size.y, true);      // +z
            Face(new Vector3(-hx, 0f, -hz), Vector3.right, Vector3.up, size.x, size.y, true);   // −z
            Face(new Vector3(-hx, size.y, -hz), Vector3.right, Vector3.forward, size.x, size.z, false); // верх

            var mesh = new Mesh { name = $"Facade_{size.x:0.#}x{size.y:0.#}x{size.z:0.#}" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _facadeMeshes[size] = mesh;
            _meshes.Add(mesh);
            return mesh;
        }

        void SaveMeshes()
        {
            if (_meshes.Count == 0) return;
            AssetDatabase.CreateAsset(_meshes[0], MeshesPath);
            for (int i = 1; i < _meshes.Count; i++) AssetDatabase.AddObjectToAsset(_meshes[i], _meshes[0]);
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Текстура 128×128 = 2 × 2 вікна: світла стіна, темні вікна (одне — світиться), смужка міжповерхового пояса.
        /// Колір будинку задає тінт матеріалу.
        /// </summary>
        static Texture2D LoadOrCreateFacadeTexture()
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(FacadeTexturePath);
            if (texture != null) return texture;
            const int size = 128, cell = 64;
            texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "FacadeWindows", wrapMode = TextureWrapMode.Repeat };
            var wall = new Color(0.9f, 0.9f, 0.9f);
            var band = new Color(0.72f, 0.72f, 0.72f);
            var windows = new[]
            {
                new Color(0.16f, 0.2f, 0.25f), new Color(0.22f, 0.27f, 0.33f),
                new Color(0.95f, 0.82f, 0.55f), new Color(0.13f, 0.16f, 0.2f),
            };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int cx = x / cell, cy = y / cell, lx = x % cell, ly = y % cell;
                Color c = ly < 4 ? band : wall;
                if (lx >= 14 && lx < 50 && ly >= 18 && ly < 54) c = windows[cy * 2 + cx];
                texture.SetPixel(x, y, c);
            }
            texture.Apply(true);
            AssetDatabase.CreateAsset(texture, FacadeTexturePath);
            return texture;
        }

        static Material FacadeMat(string name, Color tint, Texture2D texture)
        {
            var material = Mat(name, tint);
            material.SetTexture("_BaseMap", texture);
            material.mainTexture = texture;
            EditorUtility.SetDirty(material);
            return material;
        }

        // ---------- Примітиви ----------

        Transform Group(string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(_root, false);
            return t;
        }

        /// <summary>Стіна по осьовій лінії from → to у площині XZ від висоти baseY, з прорізами.</summary>
        static void Wall(Transform parent, string name, Vector2 from, Vector2 to, float baseY, float height, float thickness,
            Material material, bool extendEnds, params WallOpening[] openings)
        {
            var group = new GameObject(name).transform;
            group.SetParent(parent, false);

            var dir2 = (to - from).normalized;
            var dir = new Vector3(dir2.x, 0f, dir2.y);
            float extend = extendEnds ? thickness * 0.5f : 0f;
            float length = Vector2.Distance(from, to) + extend * 2f;
            var origin = new Vector3(from.x, baseY, from.y) - dir * extend;
            var rotation = Quaternion.Euler(0f, -Mathf.Atan2(dir.z, dir.x) * Mathf.Rad2Deg, 0f);

            var shifted = new List<WallOpening>(openings.Length);
            foreach (var o in openings) shifted.Add(new WallOpening(o.Start + extend, o.Width, o.Bottom, o.Top));

            int index = 0;
            foreach (var piece in WallLayout.Split(length, height, shifted))
            {
                var center = origin + dir * piece.center.x + Vector3.up * piece.center.y;
                Box(group, $"{name}_{index++}", center, new Vector3(piece.width, piece.height, thickness), material, rotation: rotation);
            }
        }

        static void Box(Transform parent, string name, Vector3 center, Vector3 size, Material material,
            bool collider = true, Quaternion? rotation = null, bool castShadows = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(center, rotation ?? Quaternion.identity);
            go.transform.localScale = size;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (!castShadows) renderer.shadowCastingMode = ShadowCastingMode.Off;
            go.isStatic = true;
        }

        // Box у локальних координатах батька (з його поворотом).
        static void BoxLocal(Transform parent, string name, Vector3 local, Vector3 size, Material material, bool collider = true) =>
            Box(parent, name, parent.TransformPoint(local), size, material, collider, parent.rotation);

        // Box відносно батька (без повороту).
        static void BoxAt(Transform parent, string name, Vector3 local, Vector3 size, Material material, bool collider = true) =>
            Box(parent, name, parent.position + local, size, material, collider);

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

        static Material Mat(string name, Color color, float smoothness = 0.1f)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find(MaterialShaders.Lit));
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>
        /// Скло (вікна, двері, перегородки, огородження) на шейдері FireDemo/Glass: прозоре в лоб,
        /// з відбиттями під кутом. Шейдер і колір застосовуються і до наявного матеріалу.
        /// </summary>
        /// <param name="color">rgb — відтінок, a — прозорість, коли дивишся в лоб.</param>
        internal static Material GlassMat(string name, Color color, float reflectivity = 0.6f)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var shader = Shader.Find("FireDemo/Glass");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            if (material.shader != shader) material.shader = shader;
            material.SetColor("_Tint", color);
            material.SetFloat("_Reflectivity", reflectivity);
            material.SetFloat("_EdgeAlpha", 0.5f);
            material.SetFloat("_Smudge", 0.15f);
            material.SetFloat("_MaxReflection", 0.45f);
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        static ParticleSystem Vfx(string name)
        {
            var vfx = AssetDatabase.LoadAssetAtPath<ParticleSystem>($"{Root}/VFX/{name}.prefab");
            if (vfx == null) Debug.LogError($"[Setup] VFX prefab not found: {name}");
            return vfx;
        }

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        static void Set(Object target, System.Action<SerializedObject> apply)
        {
            var so = new SerializedObject(target);
            apply(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
