using System.Collections.Generic;
using FireDemo.Axe;
using FireDemo.Electric;
using FireDemo.Extinguish;
using FireDemo.Interaction;
using FireDemo.Water;
using FireDemo.Fire;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Деталі локації: фасад будинку (карнизи, підвіконня, балкони, кондиціонери, водостоки, козирок, маркізи),
    /// вулиця (плитка, бордюри, дерева, лавки, урни, зупинка, кіоск, паркомати, зливи, знаки),
    /// фон з моделей Kenney City Kit, а також об'єднання статичних мешів (менше draw call).
    /// </summary>
    public sealed partial class StreetLevelBuilder
    {
        const string CityKit = "Assets/ThirdParty/Kenney/CityKitCommercial/Models/";
        const string RoadKit = "Assets/ThirdParty/Kenney/CityKitRoads/Models/";
        const string NatureKit = "Assets/ThirdParty/Kenney/NatureKit/Models/";

        Material _cornice, _windowTrim, _awningRed, _awningGreen, _treeSoil, _wood, _kioskMat, _busStopMat, _meterMat,
            _drainMat, _sidewalkTiles;
        Material _roomWall;

        void InitDetailMaterials()
        {
            _cornice = Mat("Tower_Cornice", new Color(0.74f, 0.68f, 0.6f));
            _windowTrim = Mat("Tower_WindowTrim", new Color(0.86f, 0.84f, 0.8f));
            _awningRed = Mat("Street_AwningRed", new Color(0.62f, 0.15f, 0.14f));
            _awningGreen = Mat("Street_AwningGreen", new Color(0.16f, 0.4f, 0.26f));
            _treeSoil = Mat("Street_TreeSoil", new Color(0.2f, 0.15f, 0.1f));
            _wood = Mat("Street_BenchWood", new Color(0.5f, 0.34f, 0.2f));
            _kioskMat = Mat("Street_Kiosk", new Color(0.18f, 0.32f, 0.24f), 0.3f);
            _busStopMat = Mat("Street_BusStop", new Color(0.3f, 0.32f, 0.35f), 0.4f);
            _meterMat = Mat("Street_Meter", new Color(0.35f, 0.37f, 0.4f), 0.5f);
            _drainMat = Mat("Street_Drain", new Color(0.08f, 0.08f, 0.09f));
            _sidewalkTiles = Mat("Street_SidewalkTiles", new Color(0.62f, 0.61f, 0.6f));
            var tiles = LoadOrCreateTileTexture();
            _sidewalkTiles.SetTexture("_BaseMap", tiles);
            _sidewalkTiles.mainTexture = tiles;
            EditorUtility.SetDirty(_sidewalkTiles);
        }

        // ---------- Матеріали поверхів ----------

        Material FloorMaterial(FloorPlan plan) => plan switch
        {
            FloorPlan.Hall => Mat("Tower_FloorStone", new Color(0.55f, 0.53f, 0.5f), 0.4f),
            FloorPlan.OpenOffice => Mat("Tower_FloorCarpet", new Color(0.36f, 0.38f, 0.42f)),
            _ => Mat("Tower_FloorWood", new Color(0.52f, 0.37f, 0.24f), 0.3f),
        };

        Material WallMaterial(FloorPlan plan) => plan switch
        {
            FloorPlan.Hall => Mat("Tower_WallStudio", new Color(0.68f, 0.66f, 0.64f)),
            FloorPlan.OpenOffice => Mat("Tower_WallOffice", new Color(0.82f, 0.83f, 0.84f)),
            _ => Mat("Tower_WallFlat", new Color(0.86f, 0.8f, 0.72f)),
        };

        // ---------- Фасад будинку ----------

        /// <summary>Поверх з виступами під вікнами: вилізти у вікно й пройти до іншого — без сокири.</summary>
        const int LedgeFloor = 5;
        const float LedgeDepth = 0.6f, LedgeThickness = 0.2f, LedgeTop = 0.45f;

        /// <summary>
        /// Виступи (з колайдерами) уздовж фасаду, тилу й південної стіни <see cref="LedgeFloor"/>-го поверху — трохи нижче
        /// за підвіконня: вилізти у вікно, пройти по виступу й залізти в інше вікно.
        /// </summary>
        void BuildLedges(Transform g, float front, float back, float south, float length, float width)
        {
            if (LedgeFloor > _config.FloorCount) return;
            float top = FloorBase(LedgeFloor) + Mathf.Min(LedgeTop, _config.WindowSill - 0.05f);
            float y = top - LedgeThickness * 0.5f;
            var along = new Vector3(LedgeDepth, LedgeThickness, length + LedgeDepth * 2f);
            Box(g, "Ledge", new Vector3(front - LedgeDepth * 0.5f, y, 0f), along, _cornice, collider: true);
            Box(g, "Ledge", new Vector3(back + LedgeDepth * 0.5f, y, 0f), along, _cornice, collider: true);
            Box(g, "Ledge", new Vector3((TowerMinX + TowerMaxX) * 0.5f, y, south - LedgeDepth * 0.5f),
                new Vector3(width + LedgeDepth * 2f, LedgeThickness, LedgeDepth), _cornice, collider: true);
        }

        void BuildFacadeDetails(Transform tower)
        {
            var g = new GameObject("FacadeDetails").transform;
            g.SetParent(tower, false);
            float front = TowerMinX - Et * 0.5f, back = TowerMaxX + Et * 0.5f, south = TowerMinZ - Et * 0.5f;
            float length = TowerMaxZ - TowerMinZ + Et, width = TowerMaxX - TowerMinX + Et;
            float roofY = FloorBase(_config.FloorCount + 1);

            // Міжповерхові карнизи; на висоті 2-го поверху над проломом (z −5..5) карниза немає.
            for (int floor = 2; floor <= _config.FloorCount; floor++)
            {
                float y = FloorBase(floor);
                if (floor <= BreachTopFloor)
                {
                    FrontStrip(g, "Cornice", front - 0.12f, y, 0.24f, 0.22f);
                }
                else
                {
                    Box(g, "Cornice", new Vector3(front - 0.12f, y, 0f), new Vector3(0.24f, 0.22f, length), _cornice, collider: false);
                }
                Box(g, "Cornice", new Vector3((TowerMinX + TowerMaxX) * 0.5f, y, south - 0.12f), new Vector3(width, 0.22f, 0.24f), _cornice, collider: false);
                Box(g, "Cornice", new Vector3(back + 0.1f, y - 0.25f, 0f), new Vector3(0.2f, 0.18f, length), _cornice, collider: false);
            }
            // Вінцевий карниз і цоколь (цоколь і пояс вітрин — обабіч пролому).
            Box(g, "TopCornice", new Vector3(front - 0.3f, roofY + 0.85f, 0f), new Vector3(0.6f, 0.5f, length + 0.6f), _cornice, collider: false);
            Box(g, "TopCornice", new Vector3((TowerMinX + TowerMaxX) * 0.5f, roofY + 0.85f, south - 0.3f), new Vector3(width + 0.6f, 0.5f, 0.6f), _cornice, collider: false);
            FrontStrip(g, "Plinth", front - 0.05f, 0.2f, 0.1f, 0.4f, _dark);
            FrontStrip(g, "StoreBand", front - 0.08f, 3.25f, 0.16f, 0.7f);

            // Підвіконня і перемички вікон 2+ поверхів.
            for (int floor = 2; floor <= _config.FloorCount; floor++)
            {
                float y = FloorBase(floor);
                float sill = y + _config.WindowSill, head = sill + _config.WindowHeight;
                for (int i = 0; i < 12; i++)
                {
                    if (!HasFrontWindow(floor, i)) continue;
                    float z = FrontWindowZ(i);
                    Box(g, "Sill", new Vector3(front - 0.12f, sill - 0.04f, z), new Vector3(0.24f, 0.08f, _config.WindowWidth + 0.3f), _windowTrim, collider: false);
                    Box(g, "Lintel", new Vector3(front - 0.05f, head + 0.08f, z), new Vector3(0.1f, 0.16f, _config.WindowWidth + 0.2f), _windowTrim, collider: false);
                }
                foreach (float x in SouthWindowsX(floor))
                    Box(g, "Sill", new Vector3(x, sill - 0.04f, south - 0.12f), new Vector3(_config.WindowWidth + 0.3f, 0.08f, 0.24f), _windowTrim, collider: false);
                foreach (int i in BackWindows(floor))
                    Box(g, "Sill", new Vector3(back + 0.1f, sill - 0.04f, FrontWindowZ(i)), new Vector3(0.2f, 0.08f, _config.WindowWidth + 0.3f), _windowTrim, collider: false);

                // Кондиціонери під кількома вікнами (детерміновано за поверхом); на 5-му — виступ замість них.
                for (int k = 0; k < 2 && floor != LedgeFloor; k++)
                {
                    int i = (floor * 5 + k * 7) % 12;
                    if (!HasFrontWindow(floor, i) || (floor == BalconyFloor && FrontWindowZ(i) > BalconyMinZ && FrontWindowZ(i) < BalconyMaxZ)) continue;
                    var c = new Vector3(front - 0.3f, y + _config.WindowSill - 0.35f, FrontWindowZ(i));
                    Box(g, "WallAc", c, new Vector3(0.5f, 0.55f, 0.8f), _acUnit, collider: false);
                    Box(g, "WallAcGrille", c + new Vector3(-0.26f, 0f, 0f), new Vector3(0.02f, 0.4f, 0.6f), _dark, collider: false);
                }
            }

            BuildLedges(g, front, back, south, length, width);

            // Водостоки на кутах фасаду.
            foreach (float z in new[] { TowerMinZ - 0.05f, TowerMaxZ - 0.3f })
            {
                // По сегменту на поверх: спуск місії зносить будинок поверхами — труба не має стирчати над руїною.
                float fh = _config.FloorHeight;
                for (float y0 = 0f; y0 < roofY - 0.01f; y0 += fh)
                {
                    float y1 = Mathf.Min(roofY, y0 + fh);
                    Cylinder(g, "Drainpipe", new Vector3(front - 0.15f, (y0 + y1) * 0.5f, z), new Vector3(0.14f, (y1 - y0) * 0.5f, 0.14f), _metal, collider: false);
                }
            }

            // Козирки над дверима магазину (z −9 і 9) і табличка з номером.
            foreach (float dz in new[] { -9f, 9f })
            {
                Box(g, "EntranceCanopy", new Vector3(front - 0.9f, 2.95f, dz), new Vector3(1.8f, 0.15f, 2.4f), _metal, collider: false);
                foreach (float z in new[] { dz - 1f, dz + 1f })
                    Box(g, "CanopyRod", new Vector3(front - 0.9f, 3.5f, z), new Vector3(0.04f, 1.1f, 0.04f), _metal, collider: false,
                        rotation: Quaternion.Euler(0f, 0f, -55f));
            }
            Box(g, "HouseNumber", new Vector3(front - 0.02f, 2.7f, 10.6f), new Vector3(0.03f, 0.3f, 0.4f), _signWhite, collider: false);

            // Маркізи над вітринами (обабіч пролому).
            Awning(g, front, -12.5f, 4f, _awningGreen);
            Awning(g, front, 12.5f, 4f, _awningRed);
        }

        /// <summary>Горизонтальна смуга по фасаду (x = <paramref name="x"/>) з розривом на пролом z −5..5.</summary>
        void FrontStrip(Transform g, string name, float x, float y, float depth, float height, Material material = null)
        {
            var m = material != null ? material : _cornice;
            float south = TowerMinZ - Et * 0.5f, north = TowerMaxZ + Et * 0.5f;
            Box(g, name, new Vector3(x, y, (south + BreachMinZ) * 0.5f), new Vector3(depth, height, BreachMinZ - south), m, collider: false);
            Box(g, name, new Vector3(x, y, (BreachMaxZ + north) * 0.5f), new Vector3(depth, height, north - BreachMaxZ), m, collider: false);
        }

        // Похила маркіза з фалдою; без колайдера.
        void Awning(Transform g, float face, float z, float length, Material material)
        {
            const float depth = 1.4f, slope = 22f;
            var rotation = Quaternion.Euler(0f, 0f, slope);
            Box(g, "Awning", new Vector3(face - depth * 0.5f * Mathf.Cos(slope * Mathf.Deg2Rad), 2.75f, z), new Vector3(depth, 0.05f, length), material,
                collider: false, rotation: rotation);
            Box(g, "AwningValance", new Vector3(face - depth * Mathf.Cos(slope * Mathf.Deg2Rad), 2.4f, z), new Vector3(0.03f, 0.28f, length), material, collider: false);
        }

        // ---------- Деталі інтер'єру ----------

        /// <summary>Наличники дверей (з обох боків стіни) — без колайдерів.</summary>
        void DoorTrim(Transform parent, Vector2 from, Vector2 to, float y, WallOpening o, float wallThickness)
        {
            var dir2 = (to - from).normalized;
            var dir = new Vector3(dir2.x, 0f, dir2.y);
            var rotation = Quaternion.Euler(0f, -Mathf.Atan2(dir.z, dir.x) * Mathf.Rad2Deg, 0f);
            var start = new Vector3(from.x, y, from.y) + dir * o.Start;
            float depth = wallThickness + 0.04f, h = o.Top - o.Bottom;
            // Наличник заходить у проріз на 1 см: інакше його грань збігається з торцем стіни й мерехтить (z-fighting).
            const float inset = 0.01f;
            Box(parent, "Trim", start - dir * (0.04f - inset) + Vector3.up * (o.Bottom + h * 0.5f), new Vector3(0.08f, h, depth), _windowTrim, collider: false, rotation: rotation, castShadows: false);
            Box(parent, "Trim", start + dir * (o.Width + 0.04f - inset) + Vector3.up * (o.Bottom + h * 0.5f), new Vector3(0.08f, h, depth), _windowTrim, collider: false, rotation: rotation, castShadows: false);
            Box(parent, "Trim", start + dir * (o.Width * 0.5f) + Vector3.up * (o.Top + 0.04f - inset), new Vector3(o.Width + 0.16f - inset * 2f, 0.08f, depth), _windowTrim, collider: false, rotation: rotation, castShadows: false);
        }

        // ---------- Електрика будинку ----------

        /// <summary>
        /// Щитки всіх поверхів (від головного рубильника), проводка в кабель-каналах під стелею вздовж ліній
        /// смуг плану (фасадна, задня, поперечні біля ядра й півдня), стояк від рубильника на фасаді,
        /// <see cref="BuildingWiring"/> з даними для сервера і <see cref="PoweredLights"/> — світло поверху від щитка.
        /// </summary>
        void BuildingPower(Transform group, ElectricPanel main)
        {
            float it = _config.InteriorWallThickness;
            var conduit = Mat("Tower_Conduit", new Color(0.78f, 0.78f, 0.76f));
            int floors = _config.FloorCount;
            var bases = new float[floors];
            var panels = new ElectricPanel[floors];
            var runs = new List<BuildingWiring.Run>();
            for (int floor = 1; floor <= floors; floor++)
            {
                float y = FloorBase(floor), ceiling = y + WallHeight - 0.06f;
                bases[floor - 1] = y;
                // Щиток поверху — на південному боці стіни N-клітки (z = 11), у залі / задній північній кімнаті.
                var panelPosition = new Vector3(25.5f, y + 1.4f, StairNMinZ - it * 0.5f - 0.01f);
                var panel = Panel(group, $"Panel_{floor}", panelPosition, Vector3.back, upstream: main, displayName: "floor power");
                panels[floor - 1] = panel;

                // Від щитка вгору до стелі, далі мережа каналів.
                float pz = panelPosition.z - 0.05f;
                Box(group, "ConduitRiser", new Vector3(panelPosition.x, (y + 1.65f + ceiling) * 0.5f, pz),
                    new Vector3(0.06f, ceiling - y - 1.65f, 0.06f), conduit, collider: false, castShadows: false);
                // Канали: уздовж стіни N-клітки до коридору, уздовж коридору (x 20.5), поперек біля фасаду й ззаду.
                float cx = (CorridorMinX + CorridorMaxX) * 0.5f, fx = TowerMinX + 1f, bx = 30f;
                Run(new Vector3(panelPosition.x, ceiling, pz), new Vector3(cx, ceiling, pz));
                Run(new Vector3(cx, ceiling, pz), new Vector3(cx, ceiling, StairSMaxZ + 0.35f));
                Run(new Vector3(fx, ceiling, -6f), new Vector3(cx, ceiling, -6f));
                Run(new Vector3(fx, ceiling, 6f), new Vector3(cx, ceiling, 6f));
                Run(new Vector3(cx, ceiling, -6f), new Vector3(bx, ceiling, -6f));
                Run(new Vector3(cx, ceiling, 6f), new Vector3(bx, ceiling, 6f));

                void Run(Vector3 a, Vector3 b)
                {
                    runs.Add(new BuildingWiring.Run { From = a, To = b, Floor = floor - 1 });
                    var d = b - a;
                    var size = new Vector3(Mathf.Abs(d.x) + 0.08f, 0.05f, Mathf.Abs(d.z) + 0.08f);
                    if (Mathf.Abs(d.x) > Mathf.Abs(d.z)) size.z = 0.1f; else size.x = 0.1f;
                    Box(group, "Conduit", (a + b) * 0.5f, size, conduit, collider: false, castShadows: false);
                    // Розподільчі коробки.
                    int boxes = Mathf.Max(1, Mathf.FloorToInt(d.magnitude / 5f));
                    for (int i = 1; i <= boxes; i++)
                        Box(group, "JunctionBox", Vector3.Lerp(a, b, i / (boxes + 1f)) - Vector3.up * 0.04f, new Vector3(0.16f, 0.07f, 0.16f),
                            conduit, collider: false, castShadows: false);
                }

                // Світло поверху — від щитка.
                var floorGroup = _root.Find($"Tower/Floor{floor}");
                if (floorGroup == null) continue;
                var lights = floorGroup.GetComponentsInChildren<Light>(true);
                var switches = new LightSwitch[lights.Length];
                foreach (var sw in floorGroup.GetComponentsInChildren<LightSwitch>(true))
                {
                    var list = new SerializedObject(sw).FindProperty("_lights");
                    for (int k = 0; k < list.arraySize; k++)
                    {
                        int index = System.Array.IndexOf(lights, list.GetArrayElementAtIndex(k).objectReferenceValue as Light);
                        if (index >= 0) switches[index] = sw;
                    }
                }
                var powered = panel.gameObject.AddComponent<PoweredLights>();
                Set(powered, so =>
                {
                    so.FindProperty("_panel").objectReferenceValue = panel;
                    SetArray(so.FindProperty("_lights"), lights);
                    SetArray(so.FindProperty("_switches"), switches);
                });
            }

            // Стояк від рубильника по задньому фасаду до даху + табличка над рубильником.
            float back = TowerMaxX + _config.ExteriorWallThickness * 0.5f;
            // Стояк — по сегменту на поверх (будинок на спуску зносить поверхами).
            float riserTop = FloorBase(floors) + WallHeight;
            // Індекс поверху — цілий (float-ділення 3.6 / 3.6 може дати 0.999… і зациклити).
            for (int floor = 1; floor <= floors; floor++)
            {
                float y0 = Mathf.Max(2.2f, FloorBase(floor));
                float y1 = floor == floors ? riserTop : Mathf.Min(riserTop, FloorBase(floor + 1));
                if (y1 - y0 < 0.01f) continue;
                Box(group, "MainRiser", new Vector3(back + 0.08f, (y0 + y1) * 0.5f, AlleyPanelZ),
                    new Vector3(0.1f, y1 - y0, 0.1f), _metal, collider: false, castShadows: false);
            }
            Box(group, "MainSign", new Vector3(back + 0.04f, 2.55f, AlleyPanelZ), new Vector3(0.02f, 0.3f, 0.7f),
                Mat("Street_HazardYellow", new Color(0.9f, 0.75f, 0.1f)), collider: false, castShadows: false);

            var wiring = group.gameObject.AddComponent<BuildingWiring>();
            Set(wiring, so =>
            {
                var b = so.FindProperty("_floorBases");
                b.arraySize = bases.Length;
                for (int i = 0; i < bases.Length; i++) b.GetArrayElementAtIndex(i).floatValue = bases[i];
                SetArray(so.FindProperty("_floorPanels"), panels);
                var r = so.FindProperty("_runs");
                r.arraySize = runs.Count;
                for (int i = 0; i < runs.Count; i++)
                {
                    var e = r.GetArrayElementAtIndex(i);
                    e.FindPropertyRelative("From").vector3Value = runs[i].From;
                    e.FindPropertyRelative("To").vector3Value = runs[i].To;
                    e.FindPropertyRelative("Floor").intValue = runs[i].Floor;
                }
                so.FindProperty("_footprint").rectValue = Rect.MinMaxRect(TowerMinX, TowerMinZ, TowerMaxX, TowerMaxZ);
            });
        }

        static void SetArray(SerializedProperty property, Object[] values)
        {
            property.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        // ---------- Деталі дверей і вікон ----------

        /// <summary>
        /// Деталі стулки дверей (дочірні Hinge, без колайдерів — рухаються разом зі стулкою): з обох боків
        /// дві філенки (або скляна вставка зверху — у вхідних), ручка-важіль з розеткою біля вільного краю.
        /// Повертає рендерери, щоб сховати їх разом зі стулкою, коли двері виламані.
        /// </summary>
        List<Renderer> DoorDetails(Transform hinge, Transform leaf, bool glazed, bool panels = true)
        {
            var list = new List<Renderer>();
            var c = leaf.localPosition;
            var size = leaf.localScale;
            float w = size.x, h = size.y, half = size.z * 0.5f;
            float bottom = c.y - h * 0.5f;
            var panel = Mat("Tower_DoorPanel", new Color(0.42f, 0.33f, 0.27f));
            void Part(string name, Vector3 local, Vector3 partSize, Material material)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = name;
                Object.DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(hinge, false);
                go.transform.localPosition = local;
                go.transform.localScale = partSize;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = ShadowCastingMode.Off;
                list.Add(r);
            }
            if (glazed)
                Part("DoorGlass", new Vector3(c.x, bottom + h * 0.68f, c.z), new Vector3(w * 0.6f, h * 0.38f, size.z + 0.012f), _glass);
            foreach (float s in new[] { -1f, 1f })
            {
                float z = c.z + s * (half + 0.006f);
                if (panels)
                    Part("DoorPanel", new Vector3(c.x, bottom + h * 0.27f, z), new Vector3(w * 0.62f, h * 0.34f, 0.012f), panel);
                if (panels && !glazed)
                    Part("DoorPanel", new Vector3(c.x, bottom + h * 0.7f, z), new Vector3(w * 0.62f, h * 0.36f, 0.012f), panel);
                // Ручка біля вільного краю (петлі — на x = 0).
                float hx = c.x + w * 0.5f - 0.09f;
                Part("DoorRose", new Vector3(hx, bottom + 1.0f, c.z + s * (half + 0.008f)), new Vector3(0.05f, 0.07f, 0.016f), _metal);
                Part("DoorHandle", new Vector3(hx - 0.05f, bottom + 1.0f, c.z + s * (half + 0.045f)), new Vector3(0.13f, 0.022f, 0.022f), _metal);
                Part("DoorHandleNeck", new Vector3(hx, bottom + 1.0f, c.z + s * (half + 0.028f)), new Vector3(0.022f, 0.022f, 0.04f), _metal);
            }
            return list;
        }

        /// <summary>Імпульс удару, що розбиває вікно (кулак — 30, кинутий стілець ~10–20, чашка ~2), Н·с.</summary>
        const float WindowBreakImpulse = 8f;

        /// <summary>Пів довжини променя «чи відкрите вікно» поперек прорізу, м (стулки — ±0.035 м).</summary>
        const float WindowProbeHalf = 0.12f;

        /// <summary>
        /// Підйомне вікно в прорізі: корінь (NetworkObject + <see cref="SlidingWindow"/> + Breakable) у нижньому
        /// лівому куті прорізу; верхня стулка нерухома (зовні), нижня (всередині) — кінематичне тіло, що їде вгору
        /// на 55 % висоти й ховається за верхньою та в стіні над прорізом. Відчинене — щілина ~1.2 м (пролізти
        /// присівши); розбите — скло обох стулок зникає, рами лишаються. outwardSign — як у ExteriorWall.
        /// </summary>
        void SlidingWindowIn(Transform parent, string name, Vector2 from, Vector2 to, float y, WallOpening o, float outwardSign)
        {
            var dir2 = (to - from).normalized;
            var dir = new Vector3(dir2.x, 0f, dir2.y);
            var rotation = Quaternion.Euler(0f, -Mathf.Atan2(dir.z, dir.x) * Mathf.Rad2Deg, 0f);
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(new Vector3(from.x, y, from.y) + dir * o.Start + Vector3.up * o.Bottom, rotation);
            root.AddComponent<NetworkObject>();

            float w = o.Width, h = o.Top - o.Bottom;
            float upperHeight = h * 0.5f, lowerHeight = h * 0.55f, travel = h * 0.55f;
            const float sashGap = 0.035f;

            var upper = Sash("UpperSash", new Vector3(0f, h - upperHeight, outwardSign * sashGap), upperHeight, out var upperGlass);
            var lower = Sash("LowerSash", new Vector3(0f, 0f, -outwardSign * sashGap), lowerHeight, out var lowerGlass);
            var body = lower.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            var window = root.AddComponent<SlidingWindow>();
            Set(window, so =>
            {
                so.FindProperty("_config").objectReferenceValue = _openableConfig;
                so.FindProperty("_sash").objectReferenceValue = lower;
                so.FindProperty("_sashBody").objectReferenceValue = body;
                so.FindProperty("_sashGlass").objectReferenceValue = lowerGlass.GetComponent<Collider>();
                so.FindProperty("_travel").floatValue = travel;
            });
            var breakable = root.AddComponent<Breakable>();
            Set(breakable, so =>
            {
                so.FindProperty("_displayName").stringValue = "window";
                so.FindProperty("_hitsToBreak").intValue = 1;
                so.FindProperty("_debris").objectReferenceValue = _glassShards;
                var renderers = so.FindProperty("_renderers");
                renderers.arraySize = 2;
                renderers.GetArrayElementAtIndex(0).objectReferenceValue = upperGlass.GetComponent<Renderer>();
                renderers.GetArrayElementAtIndex(1).objectReferenceValue = lowerGlass.GetComponent<Renderer>();
                var colliders = so.FindProperty("_colliders");
                colliders.arraySize = 2;
                colliders.GetArrayElementAtIndex(0).objectReferenceValue = upperGlass.GetComponent<Collider>();
                colliders.GetArrayElementAtIndex(1).objectReferenceValue = lowerGlass.GetComponent<Collider>();
                // Б'ється кулаком і кинутим предметом (стілець, ящик), а не чашкою.
                so.FindProperty("_minImpactImpulse").floatValue = WindowBreakImpulse;
            });
            // Вогонь крізь вікно: відчинене чи розбите — полум'я лиже фасад до поверху вище;
            // закрите над сильним вогнем — скло лопається від жару. Точка-джерело — підлога кімнати біля вікна,
            // промінь — крізь нижню стулку (на 0.3 м над підвіконням), короткий: лише крізь обидві стулки,
            // щоб не зачепити меблі під вікном.
            var vent = root.AddComponent<FireVent>();
            vent.Setup(false,
                new Vector3(w * 0.5f, 0.5f - o.Bottom, -outwardSign * 0.7f),
                new Vector3(w * 0.5f, 0.3f, -outwardSign * WindowProbeHalf),
                new Vector3(w * 0.5f, 0.3f, outwardSign * WindowProbeHalf));
            root.AddComponent<BurstWhenOverheated>().Setup(new Vector3(0f, 0f, outwardSign));

            // Стулка: скло з колайдером + рама з брусків (без колайдерів).
            Transform Sash(string sashName, Vector3 local, float height, out GameObject glass)
            {
                var sash = new GameObject(sashName).transform;
                sash.SetParent(root.transform, false);
                sash.localPosition = local;
                glass = GameObject.CreatePrimitive(PrimitiveType.Cube);
                glass.name = "Glass";
                glass.transform.SetParent(sash, false);
                glass.transform.localPosition = new Vector3(w * 0.5f, height * 0.5f, 0f);
                glass.transform.localScale = new Vector3(w - 0.04f, height - 0.02f, 0.03f);
                glass.GetComponent<MeshRenderer>().sharedMaterial = _glass;
                const float bar = 0.06f, depth = 0.06f;
                void Bar(Vector3 center, Vector3 size)
                {
                    var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.name = "Frame";
                    Object.DestroyImmediate(go.GetComponent<Collider>());
                    go.transform.SetParent(sash, false);
                    go.transform.localPosition = center;
                    go.transform.localScale = size;
                    var r = go.GetComponent<MeshRenderer>();
                    r.sharedMaterial = _windowTrim;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                }
                Bar(new Vector3(bar * 0.5f, height * 0.5f, 0f), new Vector3(bar, height, depth));
                Bar(new Vector3(w - bar * 0.5f, height * 0.5f, 0f), new Vector3(bar, height, depth));
                Bar(new Vector3(w * 0.5f, bar * 0.5f, 0f), new Vector3(w, bar, depth));
                Bar(new Vector3(w * 0.5f, height - bar * 0.5f, 0f), new Vector3(w, bar, depth));
                // Ручка-скоба на нижній стулці зсередини.
                if (sashName == "LowerSash")
                    Bar(new Vector3(w * 0.5f, bar * 1.5f, -outwardSign * 0.05f), new Vector3(0.18f, 0.03f, 0.03f));
                return sash;
            }
        }

        /// <summary>Рама статичного скла: периметр і хрестовина (вітрини — темний метал, лише периметр і стійка).</summary>
        void PaneFrame(Transform parent, Vector3 center, Quaternion rotation, float width, float height, bool shop)
        {
            var material = shop ? _escapeMetal : _windowTrim;
            const float bar = 0.07f, depth = 0.1f;
            var right = rotation * Vector3.right;
            void Bar(Vector3 offset, Vector3 size) =>
                Box(parent, "PaneFrame", center + right * offset.x + Vector3.up * offset.y, size, material, collider: false,
                    rotation: rotation, castShadows: false);
            float hw = width * 0.5f - bar * 0.5f, hh = height * 0.5f - bar * 0.5f;
            Bar(new Vector3(-hw, 0f), new Vector3(bar, height, depth));
            Bar(new Vector3(hw, 0f), new Vector3(bar, height, depth));
            Bar(new Vector3(0f, -hh), new Vector3(width, bar, depth));
            Bar(new Vector3(0f, hh), new Vector3(width, bar, depth));
            if (width > 0.8f) Bar(Vector3.zero, new Vector3(bar * 0.8f, height, depth * 0.8f));
            if (!shop) Bar(new Vector3(0f, height * 0.18f), new Vector3(width, bar * 0.8f, depth * 0.8f));
        }

        /// <summary>Радіатори під вікнами фасаду на поверхах з вогнем.</summary>
        void Radiators(Transform group, float y, int floor)
        {
            float x = TowerMinX + Et * 0.5f + 0.06f;
            for (int i = 0; i < 12; i++)
                if (floor > 1 && HasFrontWindow(floor, i))
                    Box(group, "Radiator", new Vector3(x, y + 0.27f, FrontWindowZ(i)), new Vector3(0.1f, 0.36f, 1.1f), _acUnit, collider: false, castShadows: false);
        }

        // ---------- Вулиця ----------

        void BuildStreetDetails()
        {
            var g = Group("StreetDetails");
            var tree = AssetDatabase.LoadAssetAtPath<GameObject>(NatureKit + "tree_detailed.fbx");
            var treeAlt = AssetDatabase.LoadAssetAtPath<GameObject>(NatureKit + "tree_oak.fbx");

            // Дерева в приямках біля бордюру (між ліхтарями), з ґратками.
            int n = 0;
            for (float z = -100f; z <= 100f; z += 16f)
            foreach (float side in new[] { -1f, 1f })
            {
                float tz = z + 12f;
                if (side < 0 && (Mathf.Abs(tz - 12f) < 3f || Mathf.Abs(tz) < 5f)) continue;   // фонтан, точки появи
                if (side > 0 && tz > -20f && tz < 1f) continue;                                 // спорядження, прохід
                var p = new Vector3(side * (RoadHalf + 1f), 0f, tz);
                Box(g, "TreePit", p + Vector3.up * 0.01f, new Vector3(1.3f, 0.02f, 1.3f), _treeSoil, collider: false);
                Box(g, "TreeGuard", p + new Vector3(0f, 0.25f, 0.65f), new Vector3(1.3f, 0.5f, 0.03f), _escapeMetal, collider: false);
                Box(g, "TreeGuard", p + new Vector3(0f, 0.25f, -0.65f), new Vector3(1.3f, 0.5f, 0.03f), _escapeMetal, collider: false);
                var model = (n++ % 3 == 0 ? treeAlt : tree);
                if (model == null) continue;
                var t = (GameObject)PrefabUtility.InstantiatePrefab(model, g);
                t.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, n * 47f, 0f));
                t.transform.localScale = Vector3.one * 1.7f;
                SetStatic(t);
                if (tz > PlayMinZ && tz < PlayMaxZ)
                {
                    var trunk = new GameObject("TreeTrunk");
                    trunk.transform.SetParent(g, false);
                    trunk.transform.position = p + Vector3.up * 1.5f;
                    trunk.AddComponent<BoxCollider>().size = new Vector3(0.35f, 3f, 0.35f);
                    trunk.isStatic = true;
                }
            }

            // Лавки, урни, паркомати, зливні решітки.
            foreach (float z in new[] { -30f, -12f, 18f, 30f })
                WorldProp("StreetBench", new Vector3(-SidewalkOuter + 0.6f, 0f, z), 90f);
            foreach (float z in new[] { -24.6f, -8f, 8f, 24.6f })
            {
                WorldProp("StreetBin", new Vector3(-RoadHalf - 0.5f, 0f, z), 0f);
                if (z < -10f || z > 20f) WorldProp("StreetBin", new Vector3(RoadHalf + 0.5f, 0f, z + 2f), 0f);
            }
            for (float z = -34f; z <= 34f; z += 7f)
            {
                if (Mathf.Abs(z) < 4f) continue;
                Box(g, "MeterPole", new Vector3(-RoadHalf - 0.35f, 0.6f, z), new Vector3(0.06f, 1.2f, 0.06f), _meterMat, collider: false);
                Box(g, "MeterHead", new Vector3(-RoadHalf - 0.35f, 1.3f, z), new Vector3(0.18f, 0.28f, 0.14f), _meterMat, collider: false);
            }
            for (float z = -110f; z <= 110f; z += 22f)
            foreach (float side in new[] { -1f, 1f })
                Box(g, "StormDrain", new Vector3(side * (RoadHalf - 0.35f), -RoadDepth + 0.006f, z + 5f), new Vector3(0.5f, 0.01f, 1f), _drainMat, collider: false);

            // Зупинка: навіс, скляна стінка, лавка.
            var stop = new Vector3(-SidewalkOuter + 1.3f, 0f, 22f);
            Box(g, "BusStopRoof", stop + new Vector3(0f, 2.5f, 0f), new Vector3(1.8f, 0.1f, 4f), _busStopMat);
            Box(g, "BusStopBack", stop + new Vector3(-0.85f, 1.25f, 0f), new Vector3(0.05f, 2.4f, 3.8f), _partitionGlass);
            foreach (float z in new[] { -1.9f, 1.9f })
                Box(g, "BusStopPost", stop + new Vector3(-0.85f, 1.25f, z), new Vector3(0.08f, 2.5f, 0.08f), _busStopMat);
            WorldProp("StreetBench", stop + new Vector3(-0.5f, 0f, 0f), 90f);
            Box(g, "BusStopSign", stop + new Vector3(0.95f, 1.4f, 2.2f), new Vector3(0.06f, 2.8f, 0.06f), _metal);
            Box(g, "BusStopPlate", stop + new Vector3(0.95f, 2.6f, 2.2f), new Vector3(0.04f, 0.5f, 0.5f), _signWhite, collider: false);

            // Газетний кіоск.
            var kiosk = new Vector3(-SidewalkOuter + 1.2f, 0f, -16f);
            Box(g, "Kiosk", kiosk + new Vector3(0f, 1.2f, 0f), new Vector3(1.8f, 2.4f, 2.6f), _kioskMat);
            Box(g, "KioskRoof", kiosk + new Vector3(0.2f, 2.5f, 0f), new Vector3(2.4f, 0.12f, 3f), _kioskMat, collider: false);
            Box(g, "KioskWindow", kiosk + new Vector3(0.91f, 1.5f, 0f), new Vector3(0.02f, 0.8f, 2f), _shopGlass, collider: false);
            for (int i = 0; i < 4; i++)
                Box(g, "Magazines", kiosk + new Vector3(0.95f, 0.6f + i * 0.18f, -0.8f + (i % 2) * 0.3f), new Vector3(0.1f, 0.14f, 0.8f),
                    i % 2 == 0 ? _awningRed : _signWhite, collider: false);

            // Пожежна сигналізація-тумба біля входу в будинок і поштова скринька навпроти.
            Box(g, "AlarmBox", new Vector3(RoadHalf + 0.6f, 0.7f, 3f), new Vector3(0.25f, 1.4f, 0.25f), _awningRed);
            Box(g, "Mailbox", new Vector3(-RoadHalf - 0.6f, 0.6f, -6f), new Vector3(0.55f, 1.2f, 0.5f), Mat("Street_MailboxBlue", new Color(0.12f, 0.22f, 0.45f), 0.4f));

            // Стовпчики біля зебри й знаки на розі проходу.
            foreach (float x in new[] { -10f, -8.5f, 8.5f, 10f })
                Cylinder(g, "Bollard", new Vector3(x, 0.45f, -24.2f), new Vector3(0.22f, 0.45f, 0.22f), _escapeMetal, collider: true);
            Model(g, RoadKit + "road-sign-street.fbx", new Vector3(RoadHalf + 0.5f, 0f, -18.6f), 0f);
            Model(g, RoadKit + "road-sign-stop.fbx", new Vector3(-RoadHalf - 0.5f, 0f, -18.6f), 0f);

            // Провулок: моделі сміттєвих баків, будмайданчик-ліхтар, палети.
            WorldProp("dumpster", new Vector3(AlleyMaxX - 1.4f, 0f, 19.6f), 180f);
            Model(g, RoadKit + "construction-light.fbx", new Vector3(AlleyMaxX - 0.6f, 0f, -22f), 0f);
            for (int i = 0; i < 3; i++)
                WorldProp("Pallet", new Vector3(AlleyMaxX - 1f, i * 0.14f, -24f), i * 7f);
        }

        /// <summary>Модель Kenney як статична декорація (колайдер — коробка за габаритами, за бажанням).</summary>
        GameObject Model(Transform parent, string path, Vector3 position, float yaw, float scale = 1f, bool collider = false, bool shadows = true)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning($"[Setup] Model not found: {path}");
                return null;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = Vector3.one * scale;
            SetStatic(go);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            if (collider)
            {
                var b = LocalBounds(go, go.transform);
                var box = go.AddComponent<BoxCollider>();
                box.center = b.center;
                box.size = b.size;
            }
            return go;
        }

        static void SetStatic(GameObject go)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
        }

        // ---------- Фасади сусідніх будинків ----------

        // Сітка вікон текстури фасаду (FacadeWindows): вікно 1.7 × 1.8 м кожні 3 м, поверх 3.2 м, низ вікна +0.9.
        const float NeighbourBay = 3f, NeighbourFloor = 3.2f, NeighbourSill = 0.9f, NeighbourWindowTop = 2.7f;

        /// <summary>
        /// Об'ємні деталі фасаду сусіда на грані x = min.x (faceSign −1) або max.x (+1), вирівняні з вікнами текстури.
        /// Стиль за індексом фасаду: 0 — класичний (пілястри, пояси), 1 — сірий (пояси, кондиціонери),
        /// 2 — цегляний (пожежна драбина на фасаді), 3 — скляний (імпости, темні пояси).
        /// З вітринами — перший поверх з простінками, дверима, вивісками й маркізами.
        /// </summary>
        void DecorateFacade(Transform parent, Vector3 min, Vector3 max, float faceSign, int style, bool shops, bool shadows)
        {
            var g = new GameObject("FacadeDetails").transform;
            g.SetParent(parent, false);
            float faceX = faceSign > 0f ? max.x : min.x;
            float length = max.z - min.z, height = max.y - min.y;
            style %= 4;

            // Точка на фасаді: u — вздовж грані від початку UV текстури, out — назовні.
            Vector3 At(float u, float y, float outward) =>
                new(faceX + faceSign * outward, y, faceSign > 0f ? min.z + u : max.z - u);
            void Part(string name, float u, float y, float outward, float depth, float h, float w, Material m, bool collider = false) =>
                Box(g, name, At(u, y, outward + depth * 0.5f), new Vector3(depth, h, w), m, collider: collider, castShadows: shadows && depth > 0.15f);

            int firstFloor = shops ? 1 : 0;
            int floors = Mathf.FloorToInt((height - 0.8f) / NeighbourFloor);
            int columns = Mathf.FloorToInt((length - 0.3f) / NeighbourBay);
            var trim = style == 2 ? Mat("Street_StoneTrim", new Color(0.78f, 0.74f, 0.66f)) : _windowTrim;
            var band = style == 3 ? Mat("Street_GlassSpandrel", new Color(0.2f, 0.24f, 0.28f), 0.6f) : _cornice;

            for (int j = firstFloor; j < floors; j++)
            {
                float y0 = j * NeighbourFloor;
                for (int k = 0; k < columns; k++)
                {
                    float u = k * NeighbourBay + NeighbourBay * 0.5f;
                    if (style == 3)
                        continue;
                    Part("Sill", u, y0 + NeighbourSill - 0.04f, 0f, 0.2f, 0.08f, 1.95f, trim);
                    Part("Lintel", u, y0 + NeighbourWindowTop + 0.1f, 0f, style == 2 ? 0.08f : 0.12f, 0.2f, 1.9f, trim);
                    // Кондиціонери — псевдовипадково, лише на сірих і класичних.
                    if (style <= 1 && ((j * 7 + k * 13 + Mathf.RoundToInt(min.z)) % 9) == 0)
                    {
                        Part("WallAc", u, y0 + NeighbourSill + 0.35f, 0f, 0.5f, 0.5f, 0.75f, _acUnit);
                        Part("WallAcGrille", u, y0 + NeighbourSill + 0.35f, 0.5f, 0.02f, 0.38f, 0.55f, _dark);
                    }
                }
                // Міжповерхові пояси.
                if (style != 2 && j > firstFloor)
                    Part("FloorBand", length * 0.5f, y0, 0f, style == 3 ? 0.06f : 0.12f, style == 3 ? 0.5f : 0.16f, length, band);
            }

            // Пілястри (класичний) або імпости (скляний) між вікнами на всю висоту над першим поверхом.
            if (style == 0 || style == 3)
            {
                float yFrom = firstFloor * NeighbourFloor + (shops ? 1f : 0f), yTo = height - 0.6f;
                for (int k = 0; k <= columns; k++)
                {
                    float u = k * NeighbourBay;
                    if (u < 0.2f || u > length - 0.2f) continue;
                    if (style == 0) Part("Pilaster", u, (yFrom + yTo) * 0.5f, 0f, 0.14f, yTo - yFrom, 0.45f, _cornice);
                    else Part("Mullion", u, (yFrom + yTo) * 0.5f, 0f, 0.08f, yTo - yFrom, 0.12f, _escapeMetal);
                }
            }

            // Цегляний — пожежна драбина на фасаді (як у Нью-Йорку): майданчики, огородження, марші між ними.
            if (style == 2 && columns >= 3)
            {
                float u0 = NeighbourBay * 1f + 0.2f, u1 = NeighbourBay * 3f - 0.2f, uc = (u0 + u1) * 0.5f, w = u1 - u0;
                for (int j = Mathf.Max(1, firstFloor); j < floors; j++)
                {
                    float y = j * NeighbourFloor;
                    Part("EscapeDeck", uc, y - 0.04f, 0f, 1.1f, 0.06f, w, _escapeMetal);
                    Part("EscapeRail", uc, y + 0.95f, 1.06f, 0.04f, 0.05f, w, _escapeMetal);
                    for (float d = -w * 0.5f; d <= w * 0.5f + 0.01f; d += w / 6f)
                        Part("EscapePost", uc + d, y + 0.48f, 1.06f, 0.03f, 0.95f, 0.03f, _escapeMetal);
                    if (j + 1 >= floors) continue;
                    // Марш: похила смуга від одного кінця майданчика до іншого кінця вищого.
                    float slope = Mathf.Atan2(NeighbourFloor, w - 1.2f) * Mathf.Rad2Deg * (faceSign > 0f ? 1f : -1f);
                    Box(g, "EscapeStair", At(uc, y + NeighbourFloor * 0.5f, 0.75f), new Vector3(0.5f, 0.05f, Mathf.Sqrt(NeighbourFloor * NeighbourFloor + (w - 1.2f) * (w - 1.2f))),
                        _escapeMetal, collider: false, rotation: Quaternion.Euler(-slope, 0f, 0f), castShadows: false);
                }
                // Висувна драбина до тротуару.
                Part("EscapeLadder", u1 - 0.4f, NeighbourFloor * 0.5f + 0.6f, 0.6f, 0.04f, NeighbourFloor - 1.2f, 0.45f, _escapeMetal);
            }

            // Надбудова на даху.
            Box(g, "RoofBulkhead", new Vector3((min.x + max.x) * 0.5f - faceSign * (max.x - min.x) * 0.25f, max.y + 1.3f, (min.z + max.z) * 0.5f),
                new Vector3(3.5f, 2.6f, Mathf.Min(4f, length * 0.4f)), _cornice, collider: false, castShadows: shadows);

            if (!shops) return;

            // Перший поверх: прольоти з простінками, вітрини, двері, вивіски, маркізи.
            var signs = new[]
            {
                Mat("Street_AwningRed", new Color(0.62f, 0.15f, 0.14f)),
                Mat("Street_AwningGreen", new Color(0.16f, 0.4f, 0.26f)),
                Mat("Street_AwningBlue", new Color(0.16f, 0.26f, 0.5f)),
                Mat("Street_AwningOrange", new Color(0.82f, 0.45f, 0.12f)),
                Mat("Street_SignBlack", new Color(0.1f, 0.1f, 0.11f), 0.4f),
            };
            int bays = Mathf.Max(1, Mathf.RoundToInt(length / 5f));
            float bayWidth = length / bays;
            int seed = Mathf.Abs(Mathf.RoundToInt(min.z * 3f + max.x));
            for (int i = 0; i <= bays; i++)
                Part("Pier", i * bayWidth, 1.85f, 0f, 0.25f, 3.7f, 0.45f, style == 3 ? _escapeMetal : _cornice, collider: true);
            for (int i = 0; i < bays; i++)
            {
                float uc = (i + 0.5f) * bayWidth, inner = bayWidth - 0.5f;
                var sign = signs[(seed + i) % signs.Length];
                Part("Storefront", uc, 1.75f, 0.01f, 0.04f, 2.9f, inner, _shopGlass);
                Part("Kickplate", uc, 0.2f, 0.02f, 0.05f, 0.4f, inner, _dark);
                Part("SignBoard", uc, 3.55f, 0f, 0.14f, 0.6f, inner, sign);
                Part("SignLetters", uc, 3.55f, 0.14f, 0.01f, 0.22f, inner * 0.55f, _signWhite);
                if ((seed + i) % 2 == 0)
                {
                    Part("ShopDoor", uc + inner * 0.25f, 1.15f, 0.04f, 0.04f, 2.3f, 1.05f, _escapeMetal);
                    Part("ShopDoorGlass", uc + inner * 0.25f, 1.35f, 0.08f, 0.01f, 1.6f, 0.75f, _shopGlass);
                }
                if ((seed + i) % 3 != 2)
                {
                    // Маркіза: похила, фалда спереду.
                    const float depth = 1.2f, slopeDeg = 20f;
                    float cos = Mathf.Cos(slopeDeg * Mathf.Deg2Rad);
                    Box(g, "Awning", At(uc, 3.05f, depth * 0.5f * cos), new Vector3(depth, 0.05f, inner), sign, collider: false,
                        rotation: Quaternion.Euler(0f, 0f, -faceSign * slopeDeg), castShadows: shadows);
                    Part("AwningValance", uc, 2.75f, depth * cos, 0.03f, 0.26f, inner, sign);
                }
            }
        }

        // ---------- Фон з моделей City Kit ----------

        static readonly string[] Skyscrapers = { "building-skyscraper-a", "building-skyscraper-b", "building-skyscraper-c", "building-skyscraper-d", "building-skyscraper-e" };
        static readonly string[] MidRises = { "building-a", "building-b", "building-c", "building-d", "building-e", "building-f", "building-g", "building-h", "building-i", "building-j" };

        /// <summary>Будинок City Kit фасадом до вулиці: займає x від лінії забудови вглиб, z — від <paramref name="z"/> вздовж <paramref name="dirZ"/>.
        /// Повертає зайняту довжину вздовж вулиці.</summary>
        float CityModel(Transform parent, string name, float side, float dirZ, float z, float scale)
        {
            // Модель «дивиться» в +z — повертаємо фасадом до осі вулиці.
            var go = Model(parent, CityKit + name + ".fbx", Vector3.zero, side < 0 ? 90f : -90f, scale, collider: false, shadows: false);
            if (go == null) return 10f;
            var bounds = new Bounds();
            bool first = true;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (first) { bounds = r.bounds; first = false; }
                else bounds.Encapsulate(r.bounds);
            }
            float streetEdge = side < 0 ? bounds.max.x : bounds.min.x;
            float zEdge = dirZ > 0 ? bounds.min.z : bounds.max.z;
            go.transform.position = new Vector3(side * SidewalkOuter - streetEdge, 0f, z - zEdge);
            return bounds.size.z;
        }

        // ---------- Об'єднання статичних мешів ----------

        /// <summary>
        /// Зливає статичні рендерери групи в один меш на матеріал (дочірній "Combined_*"); колайдери лишаються.
        /// Не чіпає мережеві об'єкти, тіла, джерела води/піску — у них свої рендерери.
        /// <paramref name="perFloor"/> — окремий меш на кожен поверх (за висотою центру): спуск місії прибирає
        /// будинок поверхами, а фасадні дрібниці на всю висоту лишились би висіти.
        /// </summary>
        void CombineStatic(Transform group, bool perFloor = false)
        {
            var byMaterial = new Dictionary<(Material, int), List<CombineInstance>>();
            var shadowsOff = new HashSet<Material>();
            var stripped = new List<MeshRenderer>();
            var toLocal = group.worldToLocalMatrix;
            foreach (var r in group.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.gameObject.isStatic || !r.enabled) continue;
                if (r.GetComponentInParent<NetworkObject>(true) != null || r.GetComponentInParent<Rigidbody>(true) != null) continue;
                if (r.GetComponentInParent<WaterSource>(true) != null || r.GetComponentInParent<SandSource>(true) != null) continue;
                if (r.GetComponentInParent<Flammable>(true) != null) continue;
                var filter = r.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                var materials = r.sharedMaterials;
                var mesh = filter.sharedMesh;
                // Карниз угорі поверху (трохи нижче за підлогу наступного) лишається своєму поверху.
                int band = perFloor ? Mathf.FloorToInt((r.bounds.center.y + 0.3f) / _config.FloorHeight) : 0;
                for (int s = 0; s < mesh.subMeshCount && s < materials.Length; s++)
                {
                    var m = materials[s];
                    if (m == null) continue;
                    if (!byMaterial.TryGetValue((m, band), out var list)) byMaterial[(m, band)] = list = new List<CombineInstance>();
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = toLocal * r.localToWorldMatrix });
                    if (r.shadowCastingMode == ShadowCastingMode.Off) shadowsOff.Add(m);
                }
                stripped.Add(r);
            }
            if (stripped.Count == 0) return;

            foreach (var ((material, band), list) in byMaterial)
            {
                string suffix = perFloor ? $"_F{band + 1}" : "";
                var mesh = new Mesh { name = $"{group.name}_{material.name}{suffix}", indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(list.ToArray(), true, true);
                mesh.RecalculateBounds();
                // Текстуровані поверхні (дерево, плитка, штукатурка…) — UV у метрах, щоб не розтягувались.
                if (SurfaceTextureBaker.IsSurfaceMaterial(material)) SurfaceTextureBaker.ApplyWorldUv(mesh, group.localToWorldMatrix);
                _meshes.Add(mesh);
                var go = new GameObject($"Combined_{material.name}{suffix}");
                go.transform.SetParent(group, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                // Дрібниці (меблі на стільницях, наличники) тіней не дають; прозоре скло — теж.
                bool transparent = material.renderQueue >= (int)RenderQueue.Transparent;
                renderer.shadowCastingMode = transparent || shadowsOff.Contains(material) ? ShadowCastingMode.Off : ShadowCastingMode.On;
                go.isStatic = true;
                // Скло не закриває огляд: для occlusion culling воно лише «закривається», а не закриває інше.
                if (transparent) GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(go) & ~StaticEditorFlags.OccluderStatic);
            }

            foreach (var r in stripped)
            {
                var go = r.gameObject;
                Object.DestroyImmediate(r.GetComponent<MeshFilter>());
                Object.DestroyImmediate(r);
                // Порожні листки (без колайдерів і дітей) — прибираємо.
                if (go.transform.childCount == 0 && go.GetComponents<Component>().Length == 1) Object.DestroyImmediate(go);
            }
        }

        void CombineLevel()
        {
            // Electric зливається: кабель-канали статичні, щитки й розетки (NetworkObject) CombineStatic пропускає сам.
            var skip = new HashSet<string> { FireAreasName, PropPointsName, "Vehicles", BarriersName, CutsceneName,
                WaterSourcesName, HoseConnectorsName, "Boards", "Bounds", "Tower" };
            foreach (Transform child in _root)
                if (!skip.Contains(child.name)) CombineStatic(child, perFloor: child.name == "Electric");
            // Будинок — по поверхах (окреме відсікання за камерою; фасадні деталі — теж поверхами).
            foreach (Transform child in _root.Find("Tower")) CombineStatic(child, perFloor: true);
        }

        // ---------- Текстура плитки тротуару ----------

        const string TileTexturePath = Root + "/Art/Level/SidewalkTiles.asset";

        /// <summary>128×128 = 1 м: 2×2 плитки по 0.5 м зі швами. Тінт — у матеріалі.</summary>
        static Texture2D LoadOrCreateTileTexture()
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TileTexturePath);
            if (texture != null) return texture;
            const int size = 128, cell = 64;
            texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "SidewalkTiles", wrapMode = TextureWrapMode.Repeat };
            var random = new System.Random(3);
            var shades = new float[4];
            for (int i = 0; i < 4; i++) shades[i] = 0.9f + (float)random.NextDouble() * 0.1f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int lx = x % cell, ly = y % cell;
                bool grout = lx < 2 || ly < 2;
                float v = grout ? 0.62f : shades[(y / cell) * 2 + x / cell] - ((x * 7 + y * 13) % 11) * 0.004f;
                texture.SetPixel(x, y, new Color(v, v, v));
            }
            texture.Apply(true);
            AssetDatabase.CreateAsset(texture, TileTexturePath);
            return texture;
        }
    }
}
