using System.Collections.Generic;
using FireDemo.Fire;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Будинок 20 × 30 м (x 11..31, z −15..15), 9 поверхів. Схема поверху (осьові лінії стін):
    /// <code>
    ///  z 15 ┌──────────┬────────┬─────┬───────────────┐  північ — глуха стіна (сусід)
    ///       │          │  ліфт  │стояк│  сходи (марші │
    ///  11.5 │ фасадні  ├────────┴─────┤   уздовж x)   │
    ///       │ кімнати  │    хол       ├───────────────┤ 9
    ///   5   │ x 11..   │  ┌────────┐  │ кімната ядра  │
    ///       │   16.5   │  │ атріум │  ├───────────────┤ 5
    ///       │ (вулиця) │  │ 19..23 │  │ задні кімнати │
    ///       │          │  │ −8..2  │  │ x 25.5..31    │
    ///       │          │  └────────┘  │  (провулок)   │
    /// −10.5 │          ├──────────────┤               │
    ///       │          │ південні кімн.│               │
    ///  −15  └──────────┴──────────────┴───────────────┘
    ///      x 11      16.5   19   23   25.5           31
    /// </code>
    /// Галереї навколо атріуму — 2.5–3 м. Атріум — світловий колодязь крізь поверхи
    /// <see cref="StreetConfig.AtriumBottomFloor"/>..<see cref="StreetConfig.AtriumTopFloor"/>, над ним — скляний ліхтар.
    /// Кожен поверх має свій план (<see cref="FloorPlan"/>). Ліфт зламаний (кабіна застрягла між 1-м і 2-м),
    /// двері шахти вибиваються сокирою. Пожежна драбина — на задньому фасаді.
    /// </summary>
    public sealed partial class StreetLevelBuilder
    {
        // ---------- Розмітка будинку (м) ----------
        const float TowerMinX = 11f, TowerMaxX = 31f, TowerMinZ = -15f, TowerMaxZ = 15f;
        const float FrontBandX = 16.5f, BackBandX = 25.5f, SouthBandZ = -10.5f, CoreMinZ = 5f;
        const float AtriumMinX = 19f, AtriumMaxX = 23f, AtriumMinZ = -8f, AtriumMaxZ = 2f;
        // Сходова клітка x 23..31, z 9..15: майданчик поверху x 23..25, марші x 25..29, проміжний майданчик x 29..31.
        const float StairMinX = 23f, StairMinZ = 9f, StairCoreZ = 12f, FlightStartX = 25f, FlightEndX = 29f;
        // Ліфтова шахта x 16.5..20, стояк x 20..23 — обидва z 11.5..15.
        const float ShaftMaxX = 20f, ShaftMinZ = 11.5f;
        // Пожежна драбина: майданчики x 31..33.5, z −7.5..2.5; марші в смузі x 32.2..33.5 від z −6.5 до 0.5.
        const float EscapeMinZ = -7.5f, EscapeMaxZ = 2.5f, EscapeWalkX = 32.2f, EscapeMaxX = 33.5f;
        const float EscapeFlightMinZ = -6.5f, EscapeFlightMaxZ = 0.5f, EscapeDoorZ = -1.25f;
        /// <summary>Індекс вікна фасаду, яке вибиває вибух (z = −13.75 + 2.5·i → −8.75, кухня квартири A).</summary>
        const int BlastWindowIndex = 2;

        /// <summary>План поверху.</summary>
        enum FloorPlan { Ground, Office, Clinic, Flats, Hostel, Studio }

        static FloorPlan PlanFor(int floor) => floor switch
        {
            1 => FloorPlan.Ground,
            2 => FloorPlan.Office,
            3 => FloorPlan.Clinic,
            6 => FloorPlan.Hostel,
            9 => FloorPlan.Studio,
            _ => FloorPlan.Flats,
        };

        // Отвір атріуму — у плитах поверхів над дном атріуму і до верхнього поверху атріуму.
        bool HasAtriumHole(int floor) => floor > _config.AtriumBottomFloor && floor <= _config.AtriumTopFloor;
        bool HasSkylight(int floor) => floor == _config.AtriumTopFloor + 1;

        float It => _config.InteriorWallThickness;
        float Et => _config.ExteriorWallThickness;

        // Поточний поверх, що будується: група і висота підлоги (для коротких викликів F/L нижче).
        Transform _floorGroup, _furnitureGroup;
        float _floorY;
        bool _fireFloor;

        void BuildTower()
        {
            var tower = Group("Tower");
            for (int floor = 1; floor <= _config.FloorCount; floor++)
                BuildTowerFloor(tower, floor);
            _roomWall = null;
            BuildRoof(tower);
            BuildFireEscape(tower);
            BuildFacadeDetails(tower);

            // Вивіски над вітринами 1-го поверху.
            var sign = Mat("Street_SignGreen", new Color(0.15f, 0.42f, 0.3f));
            Box(tower, "ShopSign", new Vector3(TowerMinX - Et * 0.5f - 0.1f, 3.25f, -9f), new Vector3(0.2f, 0.6f, 11f), sign, collider: false);
            var sign2 = Mat("Street_SignRed", new Color(0.6f, 0.16f, 0.14f));
            Box(tower, "ShopSign", new Vector3(TowerMinX - Et * 0.5f - 0.1f, 3.25f, 8.5f), new Vector3(0.2f, 0.6f, 11f), sign2, collider: false);

            // Точка вибуху: перед вікном кухні квартири A поверху вибуху, зовні.
            var explosion = new GameObject("ExplosionPoint").transform;
            explosion.SetParent(tower, false);
            explosion.position = new Vector3(TowerMinX - 0.3f, FloorBase(_config.ExplosionFloor) + 1.7f, FrontWindowZ(BlastWindowIndex));
            explosion.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
        }

        static float FrontWindowZ(int index) => TowerMinZ + 1.25f + 2.5f * index;

        void BuildTowerFloor(Transform tower, int floor)
        {
            var group = new GameObject($"Floor{floor}").transform;
            group.SetParent(tower, false);
            _floorGroup = group;
            _furnitureGroup = new GameObject("Furniture").transform;
            _furnitureGroup.SetParent(group, false);
            _floorY = FloorBase(floor);
            float y = _floorY;
            var plan = PlanFor(floor);
            bool fire = IsFireFloor(floor);
            _fireFloor = fire;
            _roomWall = WallMaterial(plan);

            Slab(group, floor);
            if (fire) Radiators(group, y);
            BuildExteriorWalls(group, floor, plan, fire);
            BuildCoreWalls(group, floor);
            Stairs(group, y);
            ElevatorShaft(group, floor);
            if (HasAtriumHole(floor)) AtriumRailing(group, y);
            if (fire && HasAtriumHole(floor + 1)) AtriumVents(group, y);

            switch (plan)
            {
                case FloorPlan.Ground: GroundPlan(group, y); break;
                case FloorPlan.Office: OfficePlan(group, y); break;
                case FloorPlan.Clinic: ClinicPlan(group, y); break;
                case FloorPlan.Flats: FlatsPlan(group, y, floor); break;
                case FloorPlan.Hostel: HostelPlan(group, y); break;
                case FloorPlan.Studio: StudioPlan(group, y); break;
            }
        }

        /// <summary>
        /// Прорізи вогню по краю атріуму (над цим поверхом — отвір): жар з клітинок біля краю йде
        /// до клітинок біля краю поверхом вище. Кожні ~1.8 м по периметру, трохи назовні від отвору.
        /// </summary>
        void AtriumVents(Transform parent, float y)
        {
            var group = new GameObject("AtriumFireVents").transform;
            group.SetParent(parent, false);
            const float step = 1.8f, outside = 0.6f, lift = 0.5f;
            var corners = new[]
            {
                new Vector2(AtriumMinX - outside, AtriumMinZ - outside), new Vector2(AtriumMaxX + outside, AtriumMinZ - outside),
                new Vector2(AtriumMaxX + outside, AtriumMaxZ + outside), new Vector2(AtriumMinX - outside, AtriumMaxZ + outside),
            };
            int index = 0;
            for (int side = 0; side < 4; side++)
            {
                var a = corners[side];
                var b = corners[(side + 1) % 4];
                int count = Mathf.Max(1, Mathf.RoundToInt(Vector2.Distance(a, b) / step));
                for (int i = 0; i < count; i++)
                {
                    var p = Vector2.Lerp(a, b, (i + 0.5f) / count);
                    var go = new GameObject($"AtriumVent_{index++}");
                    go.transform.SetParent(group, false);
                    go.transform.position = new Vector3(p.x, y + lift, p.y);
                    go.AddComponent<FireVent>().Setup(true, Vector3.zero, Vector3.zero, Vector3.zero);
                }
            }
        }

        // ---------- Плити ----------

        void Slab(Transform group, int floor)
        {
            float y = FloorBase(floor), s = _config.SlabThickness;
            var holes = new List<Rect>();
            if (floor > 1)
            {
                holes.Add(Rect.MinMaxRect(FlightStartX, StairMinZ, TowerMaxX, TowerMaxZ));
                holes.Add(Rect.MinMaxRect(FrontBandX, ShaftMinZ, ShaftMaxX, TowerMaxZ));
            }
            if (HasAtriumHole(floor) || HasSkylight(floor))
                holes.Add(Rect.MinMaxRect(AtriumMinX, AtriumMinZ, AtriumMaxX, AtriumMaxZ));
            SlabWithHoles(group, "Slab", Rect.MinMaxRect(TowerMinX, TowerMinZ, TowerMaxX, TowerMaxZ), holes, y, s, FloorMaterial(PlanFor(floor)));

            if (HasSkylight(floor))
            {
                // Скляний ліхтар над атріумом — по ньому можна ходити.
                Box(group, "Skylight", new Vector3((AtriumMinX + AtriumMaxX) * 0.5f, y - 0.05f, (AtriumMinZ + AtriumMaxZ) * 0.5f),
                    new Vector3(AtriumMaxX - AtriumMinX, 0.1f, AtriumMaxZ - AtriumMinZ), _glass);
                for (float x = AtriumMinX + 1f; x < AtriumMaxX - 0.1f; x += 1f)
                    Box(group, "SkylightBeam", new Vector3(x, y - 0.12f, (AtriumMinZ + AtriumMaxZ) * 0.5f),
                        new Vector3(0.08f, 0.12f, AtriumMaxZ - AtriumMinZ), _metal, collider: false);
            }
        }

        /// <summary>Плита <paramref name="outer"/> мінус прямокутні отвори (смуги по x, сусідні однакові — злиті).</summary>
        static void SlabWithHoles(Transform parent, string name, Rect outer, List<Rect> holes, float topY, float thickness, Material material)
        {
            int index = 0;
            foreach (var r in SubtractRects(outer, holes))
                Box(parent, $"{name}_{index++}", new Vector3(r.center.x, topY - thickness * 0.5f, r.center.y),
                    new Vector3(r.width, thickness, r.height), material);
        }

        /// <summary>Прямокутник мінус отвори (осі XZ ↔ Rect x/y). Чиста геометрія.</summary>
        internal static List<Rect> SubtractRects(Rect outer, List<Rect> holes)
        {
            var xs = new List<float> { outer.xMin, outer.xMax };
            foreach (var h in holes)
            {
                xs.Add(Mathf.Clamp(h.xMin, outer.xMin, outer.xMax));
                xs.Add(Mathf.Clamp(h.xMax, outer.xMin, outer.xMax));
            }
            xs.Sort();
            var strips = new List<Rect>();
            for (int i = 0; i < xs.Count - 1; i++)
            {
                float x0 = xs[i], x1 = xs[i + 1];
                if (x1 - x0 < 0.001f) continue;
                float mid = (x0 + x1) * 0.5f;
                var cuts = new List<Vector2>();
                foreach (var h in holes)
                    if (h.xMin < mid && mid < h.xMax) cuts.Add(new Vector2(h.yMin, h.yMax));
                cuts.Sort((a, b) => a.x.CompareTo(b.x));
                float z = outer.yMin;
                foreach (var c in cuts)
                {
                    if (c.x > z + 0.001f) strips.Add(Rect.MinMaxRect(x0, z, x1, Mathf.Min(c.x, outer.yMax)));
                    z = Mathf.Max(z, c.y);
                }
                if (z < outer.yMax - 0.001f) strips.Add(Rect.MinMaxRect(x0, z, x1, outer.yMax));
            }
            // Злити сусідні смуги з однаковим діапазоном z.
            for (int i = 0; i < strips.Count; i++)
            for (int j = i + 1; j < strips.Count; j++)
            {
                var a = strips[i];
                var b = strips[j];
                if (Mathf.Abs(a.yMin - b.yMin) < 0.001f && Mathf.Abs(a.yMax - b.yMax) < 0.001f && Mathf.Abs(a.xMax - b.xMin) < 0.001f)
                {
                    strips[i] = Rect.MinMaxRect(a.xMin, a.yMin, b.xMax, a.yMax);
                    strips.RemoveAt(j);
                    j = i;
                }
            }
            return strips;
        }

        // ---------- Зовнішні стіни ----------

        void BuildExteriorWalls(Transform group, int floor, FloorPlan plan, bool fire)
        {
            float y = FloorBase(floor);
            bool openable = fire || floor == 1;
            var front = new Vector2(TowerMinX, TowerMinZ);
            var frontEnd = new Vector2(TowerMinX, TowerMaxZ);
            var back = new Vector2(TowerMaxX, TowerMinZ);
            var backEnd = new Vector2(TowerMaxX, TowerMaxZ);
            var south = new Vector2(TowerMinX, TowerMinZ);
            var southEnd = new Vector2(TowerMaxX, TowerMinZ);

            if (plan == FloorPlan.Ground)
            {
                // Фасад (від z −15): мінімаркет (вітрина + двері), головний вхід (подвійні двері + бічне скло), кав'ярня.
                ExteriorWall(group, "Front", front, frontEnd, y, floor, openable, -1f,
                    Glass(0.5f, 8.5f, 0.4f, 2.9f), Door(10f, 1.4f, 2.4f),
                    Glass(12.9f, 1f, 0.4f, 2.6f), Door(15f, 2f, 2.6f), Glass(16.1f, 1f, 0.4f, 2.6f),
                    Glass(17.75f, 9f, 0.4f, 2.9f), Door(28.25f, 1.3f, 2.4f));
                // Ззаду: двері в провулок (забиті дошками) і вікна комори та поштової.
                ExteriorWall(group, "Back", back, backEnd, y, floor, openable, 1f,
                    Window(1.25f), Window(3.75f), Door(7f, 1.2f, 2.2f), Window(11.25f), Window(16.25f), Window(21.25f));
                // З проходу: бічний вхід у службовий коридор.
                ExteriorWall(group, "South", south, southEnd, y, floor, openable, 1f,
                    Window(2.75f), Door(7f, 1.4f, 2.4f), Window(12f), Window(17.25f));
            }
            else
            {
                // На поверсі вибуху навколо вікна вибуху — проріз, закритий шматками (вириває вибух); вікно — у ньому.
                bool breach = floor == _config.ExplosionFloor;
                var frontOpenings = new List<Opening>();
                for (int i = 0; i < 12; i++)
                    frontOpenings.Add(breach && i == BlastWindowIndex ? new Opening(BlastBreachRect(), OpeningKind.Gap) : Window(1.25f + 2.5f * i));
                ExteriorWall(group, "Front", front, frontEnd, y, floor, openable, -1f, frontOpenings.ToArray());
                if (breach)
                {
                    SlidingWindowIn(group, $"Window_Front_{floor}_{BlastWindowIndex}", front, frontEnd, y,
                        Window(FrontWindowZ(BlastWindowIndex) - TowerMinZ).Rect, -1f);
                    BuildBlastBreach(group, floor);
                }

                // Ззаду — вікна (крім сходової клітки) і двері на пожежну драбину.
                var backOpenings = new List<Opening>();
                for (int i = 0; i < 9; i++)
                {
                    float z = TowerMinZ + 1.25f + 2.5f * i;
                    backOpenings.Add(Mathf.Approximately(z, EscapeDoorZ) ? Door(z - TowerMinZ, _config.DoorWidth, _config.DoorHeight) : Window(z - TowerMinZ));
                }
                ExteriorWall(group, "Back", back, backEnd, y, floor, openable, 1f, backOpenings.ToArray());
                ExteriorWall(group, "South", south, southEnd, y, floor, openable, 1f,
                    Window(2.75f), Window(8f), Window(12f), Window(17.25f));
            }
            // Північ — глуха стіна, до неї прибудований сусід.
            ExteriorWall(group, "North", new Vector2(TowerMinX, TowerMaxZ), new Vector2(TowerMaxX, TowerMaxZ), y, floor, openable, 1f);
        }

        // ---------- Ядро: сходи, ліфт, стояк, кімната ядра ----------

        void BuildCoreWalls(Transform group, int floor)
        {
            float y = FloorBase(floor);
            // Сходова клітка: двері з холу, стіна до кімнати ядра.
            InteriorWall(group, "StairWest", new Vector2(StairMinX, StairMinZ), new Vector2(StairMinX, TowerMaxZ), y, Door(1.2f));
            InteriorWall(group, "StairSouth", new Vector2(StairMinX, StairMinZ), new Vector2(TowerMaxX, StairMinZ), y);
            // Ліфтова шахта і стояк (електрика, труби).
            InteriorWall(group, "ShaftWest", new Vector2(FrontBandX, ShaftMinZ), new Vector2(FrontBandX, TowerMaxZ), y);
            InteriorWall(group, "ShaftEast", new Vector2(ShaftMaxX, ShaftMinZ), new Vector2(ShaftMaxX, TowerMaxZ), y);
            InteriorWall(group, "Riser", new Vector2(ShaftMaxX, ShaftMinZ), new Vector2(StairMinX, ShaftMinZ), y, Door(1.5f, 1f));
            // Кімната ядра x 23..31, z 5..9 — вхід з кінця східної галереї.
            InteriorWall(group, "CoreRoom", new Vector2(StairMinX, CoreMinZ), new Vector2(TowerMaxX, CoreMinZ), y, Door(1.25f));
            InteriorWall(group, "CoreRoomWest", new Vector2(StairMinX, CoreMinZ), new Vector2(StairMinX, StairMinZ), y);
        }

        /// <summary>
        /// Шахта: стіна з дверима (виламуються сокирою) на кожному поверсі, кабіна застрягла між 1-м і 2-м поверхом.
        /// </summary>
        void ElevatorShaft(Transform group, int floor)
        {
            float y = FloorBase(floor);
            const float doorCenter = 1.75f, doorWidth = 1.2f;
            var from = new Vector2(FrontBandX, ShaftMinZ);
            var to = new Vector2(ShaftMaxX, ShaftMinZ);
            var opening = new WallOpening(doorCenter - doorWidth * 0.5f, doorWidth, 0f, _config.DoorHeight);
            Wall(group, $"ShaftFront_{floor}", from, to, y, WallHeight, It, _wall, false, opening);

            // Стулки дверей ліфта — одна руйнівна панель (дві половинки — візуал).
            var root = new GameObject($"ElevatorDoor_{floor}");
            root.transform.SetParent(group, false);
            root.transform.position = new Vector3(FrontBandX + doorCenter, y + _config.DoorHeight * 0.5f, ShaftMinZ);
            root.AddComponent<NetworkObject>();
            var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = "Panel";
            panel.transform.SetParent(root.transform, false);
            panel.transform.localScale = new Vector3(doorWidth - 0.04f, _config.DoorHeight - 0.04f, 0.05f);
            panel.GetComponent<MeshRenderer>().sharedMaterial = _elevatorSteel;
            Box(root.transform, "Seam", root.transform.position + new Vector3(0f, 0f, -0.03f), new Vector3(0.02f, _config.DoorHeight - 0.1f, 0.01f), _dark, collider: false);
            AddBreakable(root, "elevator door", 3, panel.GetComponent<MeshRenderer>(), panel.GetComponent<Collider>(), _woodChips, fragments: 0,
                minImpactImpulse: DoorBreakImpulse);

            // Кнопка виклику й табло над дверима.
            Box(group, "CallButton", new Vector3(FrontBandX + doorCenter + 0.85f, y + 1.2f, ShaftMinZ - It * 0.5f - 0.01f),
                new Vector3(0.1f, 0.18f, 0.02f), _elevatorSteel, collider: false);
            Box(group, "FloorDisplay", new Vector3(FrontBandX + doorCenter, y + _config.DoorHeight + 0.2f, ShaftMinZ - It * 0.5f - 0.01f),
                new Vector3(0.5f, 0.15f, 0.02f), _dark, collider: false);

            if (floor != 1) return;
            // Кабіна: між 1-м і 2-м поверхом. Дно шахти — плита 1-го поверху.
            float inset = 0.12f;
            var cabMin = new Vector3(FrontBandX + inset, y + 1.6f, ShaftMinZ + inset);
            var cabMax = new Vector3(ShaftMaxX - inset, y + 1.6f + 2.5f, TowerMaxZ - inset);
            Box(group, "ElevatorCab", (cabMin + cabMax) * 0.5f, cabMax - cabMin, _elevatorSteel);
            Box(group, "ElevatorCabTrim", new Vector3((cabMin.x + cabMax.x) * 0.5f, cabMin.y + 0.05f, cabMin.z - 0.02f),
                new Vector3(cabMax.x - cabMin.x, 0.1f, 0.04f), _dark, collider: false);
            // Троси.
            for (int i = 0; i < 3; i++)
                Box(group, "ElevatorCable", new Vector3(17.8f + i * 0.2f, cabMax.y + (FloorBase(_config.FloorCount + 1) - cabMax.y) * 0.5f, 13.2f),
                    new Vector3(0.03f, FloorBase(_config.FloorCount + 1) - cabMax.y, 0.03f), _dark, collider: false);
        }

        /// <summary>
        /// Два марші з поверху <paramref name="y"/> на наступний: марш A (z 12..15) вгору до x 29,
        /// проміжний майданчик, марш B (z 9..12) назад до x 25. Колайдер — невидимий пандус, сходинки — візуал.
        /// </summary>
        void Stairs(Transform parent, float y)
        {
            var stairs = new GameObject("Stairs").transform;
            stairs.SetParent(parent, false);
            float half = _config.FloorHeight * 0.5f, run = FlightEndX - FlightStartX;
            float zA0 = StairCoreZ + It * 0.5f, zA1 = TowerMaxZ - Et * 0.5f;
            float zB0 = StairMinZ + It * 0.5f, zB1 = StairCoreZ - It * 0.5f;
            const int steps = 12;

            Flight(stairs, "FlightA", new Vector3(FlightStartX, y, (zA0 + zA1) * 0.5f), Vector3.right, run, half, zA1 - zA0, steps, _stairMat);
            Flight(stairs, "FlightB", new Vector3(FlightEndX, y + half, (zB0 + zB1) * 0.5f), Vector3.left, run, half, zB1 - zB0, steps, _stairMat);
            Box(stairs, "MidLanding", new Vector3((FlightEndX + TowerMaxX - Et * 0.5f) * 0.5f, y + half - 0.1f, (zB0 + zA1) * 0.5f),
                new Vector3(TowerMaxX - Et * 0.5f - FlightEndX, 0.2f, zA1 - zB0), _slab);
            Box(stairs, "CoreWall", new Vector3((FlightStartX + FlightEndX) * 0.5f, y + _config.FloorHeight * 0.5f, StairCoreZ),
                new Vector3(run, _config.FloorHeight, It), _wall);

            // Поручні вздовж зовнішніх боків маршів (на стінах).
            float slope = Mathf.Atan2(half, run) * Mathf.Rad2Deg;
            float railLength = Mathf.Sqrt(run * run + half * half);
            Box(stairs, "HandrailA", new Vector3((FlightStartX + FlightEndX) * 0.5f, y + half * 0.5f + 0.95f, zA1 - 0.06f),
                new Vector3(railLength, 0.05f, 0.05f), _metal, collider: false, rotation: Quaternion.Euler(0f, 0f, slope));
            Box(stairs, "HandrailB", new Vector3((FlightStartX + FlightEndX) * 0.5f, y + half * 1.5f + 0.95f, zB0 + 0.06f),
                new Vector3(railLength, 0.05f, 0.05f), _metal, collider: false, rotation: Quaternion.Euler(0f, 0f, -slope));
            // Номер поверху на стіні майданчика.
            Box(stairs, "FloorSign", new Vector3(StairMinX + It * 0.5f + 0.01f, y + 1.8f, 13.5f), new Vector3(0.02f, 0.4f, 0.4f), _signWhite, collider: false);
        }

        /// <summary>
        /// Марш від <paramref name="start"/> (центр нижнього краю) у напрямку <paramref name="dir"/> (горизонтальний орт):
        /// <paramref name="run"/> по горизонталі, <paramref name="rise"/> вгору, ширина <paramref name="width"/>.
        /// Сходинки — візуал без колайдерів; ходимо по невидимому пандусу через середини сходинок.
        /// </summary>
        void Flight(Transform parent, string name, Vector3 start, Vector3 dir, float run, float rise, float width, int steps, Material material)
        {
            var yaw = Quaternion.LookRotation(dir, Vector3.up);
            float stepRun = run / steps, stepRise = rise / steps;
            for (int i = 0; i < steps; i++)
            {
                float topY = start.y + stepRise * (i + 1);
                var c = start + dir * (stepRun * (i + 0.5f));
                // Металеві сходинки — тонкі рифлені пластини, бетонні — масивні.
                float stepThickness = material == _escapeMetal ? 0.05f : 0.24f;
                Box(parent, $"{name}_Step{i}", new Vector3(c.x, topY - stepThickness * 0.5f, c.z), new Vector3(width, stepThickness, stepRun), material,
                    collider: false, rotation: yaw);
            }
            float length = Mathf.Sqrt(run * run + rise * rise);
            float angle = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
            var tilt = yaw * Quaternion.Euler(-angle, 0f, 0f);
            var mid = start + dir * (run * 0.5f) + Vector3.up * (rise * 0.5f);
            if (material == _escapeMetal)
            {
                // Металевий марш — два бічні косоури-швелери, між ними видно сходинки знизу.
                var side = yaw * Vector3.right;
                foreach (float s in new[] { -1f, 1f })
                    Box(parent, $"{name}_Stringer", mid + side * (s * (width * 0.5f - 0.03f)) - tilt * Vector3.up * 0.1f,
                        new Vector3(0.06f, 0.3f, length), material, collider: false, rotation: tilt, castShadows: false);
            }
            else
            {
                // Бетонний марш — суцільний косоур під сходинками.
                Box(parent, $"{name}_Stringer", mid - tilt * Vector3.up * 0.25f, new Vector3(width, 0.2f, length), _slab, collider: false, rotation: tilt);
            }

            // Пандус проходить через середини сходинок (на півсходинки вище за лінію носків).
            const float thickness = 0.2f;
            var surfaceMid = mid + Vector3.up * (stepRise * 0.5f);
            var ramp = new GameObject($"{name}_Ramp");
            ramp.transform.SetParent(parent, false);
            ramp.transform.SetPositionAndRotation(surfaceMid - tilt * Vector3.up * (thickness * 0.5f), tilt);
            ramp.AddComponent<BoxCollider>().size = new Vector3(width, thickness, length);
            ramp.isStatic = true;
        }

        /// <summary>Скляне огородження атріуму на висоту 1.1 м по краях отвору.</summary>
        void AtriumRailing(Transform group, float y)
        {
            Railing(group, new Vector2(AtriumMinX, AtriumMinZ), new Vector2(AtriumMaxX, AtriumMinZ), y);
            Railing(group, new Vector2(AtriumMinX, AtriumMaxZ), new Vector2(AtriumMaxX, AtriumMaxZ), y);
            Railing(group, new Vector2(AtriumMinX, AtriumMinZ), new Vector2(AtriumMinX, AtriumMaxZ), y);
            Railing(group, new Vector2(AtriumMaxX, AtriumMinZ), new Vector2(AtriumMaxX, AtriumMaxZ), y);
        }

        void Railing(Transform parent, Vector2 from, Vector2 to, float y, float height = 1.1f)
        {
            var dir2 = (to - from).normalized;
            var rotation = Quaternion.Euler(0f, -Mathf.Atan2(dir2.y, dir2.x) * Mathf.Rad2Deg, 0f);
            float length = Vector2.Distance(from, to);
            var mid = (from + to) * 0.5f;
            Box(parent, "RailGlass", new Vector3(mid.x, y + height * 0.5f, mid.y), new Vector3(length, height, 0.04f), _railGlass, rotation: rotation, castShadows: false);
            Box(parent, "RailTop", new Vector3(mid.x, y + height + 0.03f, mid.y), new Vector3(length, 0.06f, 0.08f), _metal, collider: false, rotation: rotation);
        }

        // ---------- Дах ----------

        void BuildRoof(Transform tower)
        {
            var roof = new GameObject("Roof").transform;
            roof.SetParent(tower, false);
            float y = FloorBase(_config.FloorCount + 1), s = _config.SlabThickness;
            SlabWithHoles(roof, "RoofSlab", Rect.MinMaxRect(TowerMinX, TowerMinZ, TowerMaxX, TowerMaxZ),
                new List<Rect> { Rect.MinMaxRect(FlightStartX, StairMinZ, TowerMaxX, TowerMaxZ) }, y, s, _slab);

            // Парапет з карнизом.
            Wall(roof, "ParapetWest", new Vector2(TowerMinX, TowerMinZ), new Vector2(TowerMinX, TowerMaxZ), y, 1.1f, Et, _exterior, true);
            Wall(roof, "ParapetEast", new Vector2(TowerMaxX, TowerMinZ), new Vector2(TowerMaxX, TowerMaxZ), y, 1.1f, Et, _exterior, true);
            Wall(roof, "ParapetSouth", new Vector2(TowerMinX, TowerMinZ), new Vector2(TowerMaxX, TowerMinZ), y, 1.1f, Et, _exterior, true);
            Wall(roof, "ParapetNorth", new Vector2(TowerMinX, TowerMaxZ), new Vector2(TowerMaxX, TowerMaxZ), y, 1.1f, Et, _exterior, true);

            // Будка виходу на дах над сходовою кліткою: двері на захід, як на поверхах.
            float h = _config.FloorHeight;
            InteriorWall(roof, "HutWest", new Vector2(StairMinX, StairMinZ), new Vector2(StairMinX, TowerMaxZ), y, Door(1.2f));
            Wall(roof, "HutSouth", new Vector2(StairMinX, StairMinZ), new Vector2(TowerMaxX, StairMinZ), y, h, Et, _exterior, true);
            Wall(roof, "HutEast", new Vector2(TowerMaxX, StairMinZ), new Vector2(TowerMaxX, TowerMaxZ), y + 1.1f, h - 1.1f, Et, _exterior, false);
            Wall(roof, "HutNorth", new Vector2(StairMinX, TowerMaxZ), new Vector2(TowerMaxX, TowerMaxZ), y + 1.1f, h - 1.1f, Et, _exterior, false);
            Box(roof, "HutRoof", new Vector3((StairMinX + TowerMaxX) * 0.5f, y + h + 0.1f, (StairMinZ + TowerMaxZ) * 0.5f),
                new Vector3(TowerMaxX - StairMinX + 0.4f, 0.2f, TowerMaxZ - StairMinZ + 0.4f), _slab);
            // Будка машинного відділення ліфта.
            Box(roof, "LiftMachineRoom", new Vector3((FrontBandX + ShaftMaxX) * 0.5f, y + 1.3f, (ShaftMinZ + TowerMaxZ) * 0.5f),
                new Vector3(ShaftMaxX - FrontBandX, 2.6f, TowerMaxZ - ShaftMinZ), _exterior);

            // Бак з водою на опорах — джерело води на даху.
            var tank = Source(roof, "RoofTank", "water tank", new Vector3(15f, y, -9f), false, new Vector3(0f, 1.2f, 0f), 2f, 1.5f);
            foreach (var leg in new[] { new Vector3(-0.9f, 0.6f, -0.9f), new Vector3(0.9f, 0.6f, -0.9f), new Vector3(-0.9f, 0.6f, 0.9f), new Vector3(0.9f, 0.6f, 0.9f) })
                BoxAt(tank, "TankLeg", leg, new Vector3(0.15f, 1.2f, 0.15f), _metal);
            Cylinder(tank, "Tank", new Vector3(0f, 2.4f, 0f), new Vector3(2.6f, 1.2f, 2.6f), _tankWood, collider: true);
            Cylinder(tank, "TankCap", new Vector3(0f, 3.75f, 0f), new Vector3(2.7f, 0.15f, 2.7f), _metal, collider: false);
            BoxAt(tank, "TankTap", new Vector3(1.35f, 1.4f, 0f), new Vector3(0.3f, 0.12f, 0.12f), _metal);

            // Кондиціонери, витяжки, антена.
            for (int i = 0; i < 4; i++)
            {
                var c = new Vector3(14f + i * 2.2f, y + 0.55f, 4f);
                Box(roof, "AirConditioner", c, new Vector3(1.6f, 1.1f, 1.2f), _acUnit);
                Cylinder(roof, "AcFan", c - new Vector3(0f, -0.56f, 0f), new Vector3(0.9f, 0.02f, 0.9f), _dark, collider: false);
            }
            Box(roof, "Vent", new Vector3(28f, y + 0.5f, -10f), new Vector3(1.4f, 1f, 1.4f), _metal);
            Box(roof, "Vent", new Vector3(28f, y + 0.5f, -4f), new Vector3(1.4f, 1f, 1.4f), _metal);
            Box(roof, "Antenna", new Vector3(12.5f, y + 3f, 13f), new Vector3(0.08f, 6f, 0.08f), _metal, collider: false);
        }

        // ---------- Пожежна драбина ----------

        /// <summary>
        /// Відкрита пожежна драбина на задньому фасаді: майданчики на кожному поверсі з 2-го (z −7.5..2.5),
        /// марші в зовнішній смузі x 32.2..33.5 від землі до 9-го поверху, двері з квартир на майданчики.
        /// </summary>
        void BuildFireEscape(Transform tower)
        {
            var escape = new GameObject("FireEscape").transform;
            escape.SetParent(tower, false);
            float h = _config.FloorHeight, wallFace = TowerMaxX + Et * 0.5f;
            float flightWidth = EscapeMaxX - EscapeWalkX;
            for (int floor = 1; floor < _config.FloorCount; floor++)
            {
                float y = FloorBase(floor);
                Flight(escape, $"EscapeFlight_{floor}", new Vector3((EscapeWalkX + EscapeMaxX) * 0.5f, y, EscapeFlightMinZ), Vector3.forward,
                    EscapeFlightMaxZ - EscapeFlightMinZ, h, flightWidth - 0.04f, 18, _escapeMetal);
                // Похилі поручні з обох боків маршу (йдуть разом зі сходинками, а не на висоті поверху).
                foreach (float x in new[] { EscapeWalkX + 0.03f, EscapeMaxX - 0.03f })
                    SlopedRail(new Vector3(x, y, EscapeFlightMinZ), new Vector3(x, y + h, EscapeFlightMaxZ));
            }
            for (int floor = 2; floor <= _config.FloorCount; floor++)
            {
                float y = FloorBase(floor);
                // Прохід уздовж стіни й майданчики на кінцях маршів (над маршем знизу — відкрито).
                Grating(new Vector3((wallFace + EscapeWalkX) * 0.5f, y, (EscapeMinZ + EscapeMaxZ) * 0.5f), new Vector3(EscapeWalkX - wallFace, 0.08f, EscapeMaxZ - EscapeMinZ));
                Grating(new Vector3((EscapeWalkX + EscapeMaxX) * 0.5f, y, (EscapeMinZ + EscapeFlightMinZ) * 0.5f), new Vector3(flightWidth, 0.08f, EscapeFlightMinZ - EscapeMinZ));
                Grating(new Vector3((EscapeWalkX + EscapeMaxX) * 0.5f, y, (EscapeFlightMaxZ + EscapeMaxZ) * 0.5f), new Vector3(flightWidth, 0.08f, EscapeMaxZ - EscapeFlightMaxZ));
                // Огородження майданчиків: зовнішнє (лише над майданчиками — над маршем похилий поручень) і торці.
                Rail(new Vector3(EscapeMaxX, y, (EscapeMinZ + EscapeFlightMinZ) * 0.5f), new Vector3(0.05f, 1.1f, EscapeFlightMinZ - EscapeMinZ));
                Rail(new Vector3(EscapeMaxX, y, (EscapeFlightMaxZ + EscapeMaxZ) * 0.5f), new Vector3(0.05f, 1.1f, EscapeMaxZ - EscapeFlightMaxZ));
                Rail(new Vector3((wallFace + EscapeMaxX) * 0.5f, y, EscapeMinZ), new Vector3(EscapeMaxX - wallFace, 1.1f, 0.05f));
                Rail(new Vector3((wallFace + EscapeMaxX) * 0.5f, y, EscapeMaxZ), new Vector3(EscapeMaxX - wallFace, 1.1f, 0.05f));
                // Між проходом і отвором маршу знизу — невидима стінка (видно лише похилий поручень маршу вище),
                // щоб не зістрибнути з проходу в отвір на марш нижче.
                Guard(new Vector3(EscapeWalkX - 0.03f, y, (EscapeFlightMinZ + EscapeFlightMaxZ) * 0.5f), new Vector3(0.05f, 1.1f, EscapeFlightMaxZ - EscapeFlightMinZ));
                Guard(new Vector3(EscapeMaxX, y, (EscapeFlightMinZ + EscapeFlightMaxZ) * 0.5f), new Vector3(0.05f, 1.1f, EscapeFlightMaxZ - EscapeFlightMinZ));
                // Кронштейни під майданчиком.
                foreach (float z in new[] { EscapeMinZ + 0.3f, EscapeMaxZ - 0.3f })
                    Box(escape, "Bracket", new Vector3((wallFace + EscapeMaxX) * 0.5f, y - 0.35f, z), new Vector3(EscapeMaxX - wallFace, 0.08f, 0.08f),
                        _escapeMetal, collider: false, rotation: Quaternion.Euler(0f, 0f, 15f));
            }

            void Guard(Vector3 baseCenter, Vector3 size)
            {
                var guard = new GameObject("RailGuard");
                guard.transform.SetParent(escape, false);
                guard.transform.position = baseCenter + Vector3.up * size.y * 0.5f;
                guard.AddComponent<BoxCollider>().size = size;
                guard.isStatic = true;
            }

            // Поручень уздовж маршу: від низу до верху на 1 м над лінією сходинок, стійки до сходинок, колайдер-смуга.
            void SlopedRail(Vector3 bottom, Vector3 top)
            {
                const float railHeight = 1f;
                var d = top - bottom;
                var tilt = Quaternion.LookRotation(d.normalized, Vector3.up);
                var rail = new GameObject("FlightRail");
                rail.transform.SetParent(escape, false);
                rail.transform.SetPositionAndRotation((bottom + top) * 0.5f + Vector3.up * (railHeight * 0.5f), tilt);
                rail.AddComponent<BoxCollider>().size = new Vector3(0.05f, railHeight, d.magnitude);
                rail.isStatic = true;
                var up = Vector3.up * railHeight;
                Box(rail.transform, "Top", (bottom + top) * 0.5f + up, new Vector3(0.06f, 0.06f, d.magnitude), _escapeMetal, collider: false, rotation: tilt);
                Box(rail.transform, "Mid", (bottom + top) * 0.5f + up * 0.5f, new Vector3(0.03f, 0.03f, d.magnitude), _escapeMetal, collider: false, rotation: tilt);
                int posts = Mathf.Max(2, Mathf.CeilToInt(d.magnitude / 1.2f) + 1);
                for (int i = 0; i < posts; i++)
                {
                    var p = Vector3.Lerp(bottom, top, i / (posts - 1f));
                    Box(rail.transform, "Post", p + up * 0.5f, new Vector3(0.04f, railHeight, 0.04f), _escapeMetal, collider: false);
                }
            }

            void Grating(Vector3 top, Vector3 size) =>
                Box(escape, "Grating", top - Vector3.up * size.y * 0.5f, size, _escapeMetal);

            void Rail(Vector3 baseCenter, Vector3 size)
            {
                // Колайдер — суцільний; візуал — поручень і стійки.
                var rail = new GameObject("Rail");
                rail.transform.SetParent(escape, false);
                rail.transform.position = baseCenter + Vector3.up * size.y * 0.5f;
                rail.AddComponent<BoxCollider>().size = size;
                rail.isStatic = true;
                Box(rail.transform, "Top", baseCenter + Vector3.up * size.y, new Vector3(Mathf.Max(size.x, 0.06f), 0.06f, Mathf.Max(size.z, 0.06f)), _escapeMetal, collider: false);
                Box(rail.transform, "Mid", baseCenter + Vector3.up * size.y * 0.5f, new Vector3(Mathf.Max(size.x, 0.03f), 0.03f, Mathf.Max(size.z, 0.03f)), _escapeMetal, collider: false);
                float length = Mathf.Max(size.x, size.z);
                bool alongX = size.x > size.z;
                int posts = Mathf.Max(2, Mathf.CeilToInt(length / 1.2f) + 1);
                for (int i = 0; i < posts; i++)
                {
                    float t = -length * 0.5f + length * i / (posts - 1);
                    var p = baseCenter + (alongX ? new Vector3(t, 0f, 0f) : new Vector3(0f, 0f, t)) + Vector3.up * size.y * 0.5f;
                    Box(rail.transform, "Post", p, new Vector3(0.04f, size.y, 0.04f), _escapeMetal, collider: false);
                }
            }
        }

        // ---------- Плани поверхів ----------

        // Короткі обгортки для планів: стіни поточного поверху.
        void Iw(string name, float x0, float z0, float x1, float z1, params Opening[] openings) =>
            InteriorWall(_floorGroup, name, new Vector2(x0, z0), new Vector2(x1, z1), _floorY, openings);

        void GlassWall(string name, float x0, float z0, float x1, float z1, params Opening[] openings)
        {
            var from = new Vector2(x0, z0);
            var to = new Vector2(x1, z1);
            var rects = new WallOpening[openings.Length];
            for (int i = 0; i < openings.Length; i++) rects[i] = openings[i].Rect;
            Wall(_floorGroup, name, from, to, _floorY, WallHeight, 0.06f, _partitionGlass, false, rects);
            // Рама: стійки кожні 1.5 м і верхній ригель. У прорізах (двері) стійок немає — раму дає коробка дверей.
            float length = Vector2.Distance(from, to);
            var dir = (to - from).normalized;
            var rotation = Quaternion.Euler(0f, -Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, 0f);
            for (float d = 0f; d <= length + 0.01f; d += 1.5f)
            {
                if (InOpening(d, rects, 0.15f)) continue;
                var p = from + dir * d;
                Box(_floorGroup, $"{name}_Mullion", new Vector3(p.x, _floorY + WallHeight * 0.5f, p.y), new Vector3(0.06f, WallHeight, 0.1f), _metal,
                    collider: false, rotation: rotation);
            }
            for (int i = 0; i < openings.Length; i++)
                if (openings[i].Kind == OpeningKind.Door)
                    DoorLeaf(_floorGroup, $"Door_{name}_{Mathf.RoundToInt(_floorY)}_{i}", from, to, _floorY, openings[i].Rect, _glassDoor, 0.06f);
        }

        /// <summary>Чи точка вздовж стіни <paramref name="d"/> потрапляє в проріз (з запасом <paramref name="margin"/>).</summary>
        static bool InOpening(float d, WallOpening[] openings, float margin)
        {
            foreach (var o in openings)
                if (d > o.Start - margin && d < o.End + margin) return true;
            return false;
        }

        /// <summary>Світло кімнати (вимикач — на стіні за вказаною точкою й нормаллю, або без нього).</summary>
        void L(string name, float x, float z, float sx = float.NaN, float sz = 0f, Vector3 normal = default)
        {
            Vector3? sw = float.IsNaN(sx) ? null : new Vector3(sx, _floorY + 1.2f, sz);
            RoomLight(_floorGroup, name, new Vector3(x, _floorY + WallHeight - 0.4f, z), sw, normal);
            // Плафон.
            Box(_floorGroup, $"{name}_Fixture", new Vector3(x, _floorY + WallHeight - 0.04f, z), new Vector3(0.7f, 0.06f, 0.7f), _lamp, collider: false, castShadows: false);
        }

        void GroundPlan(Transform g, float y)
        {
            // Мінімаркет (x 11..16.5, z −15..−2.5): службові двері в хол.
            Iw("ShopWall", FrontBandX, TowerMinZ, FrontBandX, -2.5f, Door(11.25f));
            Iw("ShopVestibule", TowerMinX, -2.5f, FrontBandX, -2.5f);
            // Тамбур головного входу (z −2.5..2.5) відкритий у хол; кав'ярня (z 2.5..15).
            Iw("CafeVestibule", TowerMinX, 2.5f, FrontBandX, 2.5f);
            Iw("CafeWall", FrontBandX, 2.5f, FrontBandX, ShaftMinZ, Door(2f));
            // Службовий коридор уздовж півдня (бічний вхід з проходу) — двері в хол і в комору.
            Iw("ServiceWall", FrontBandX, SouthBandZ, BackBandX, SouthBandZ, Door(4.5f, 1.6f));
            Iw("StorageWall", BackBandX, TowerMinZ, BackBandX, SouthBandZ, Door(2.25f));
            Iw("MailWall", BackBandX, SouthBandZ, BackBandX, CoreMinZ, Door(7.5f));
            Iw("StorageDivider", BackBandX, -5f, TowerMaxX, -5f);

            L("Shop", 13.75f, -9f, FrontBandX - It * 0.5f - 0.01f, -5.5f, Vector3.left);
            L("Cafe", 13.75f, 8.5f, FrontBandX - It * 0.5f - 0.01f, 6f, Vector3.left);
            L("Lobby", 21f, -3f);
            L("LobbyNorth", 20f, 8f);
            L("Service", 21f, -12.75f);
            L("Storage", 28.25f, -10f, BackBandX + It * 0.5f + 0.01f, -11.5f, Vector3.right);
            L("Mail", 28.25f, 0f);

            // Мінімаркет: стелажі рядами, холодильники вздовж стіни, каса біля входу.
            foreach (float z in new[] { -13.2f, -10.8f, -8.4f })
            {
                F("bookcaseOpen", 13.2f, z, 90f); F("bookcaseOpen", 13.2f, z + 0.8f, 90f);
                F("bookcaseOpen", 13.8f, z, -90f); F("bookcaseOpen", 13.8f, z + 0.8f, -90f);
            }
            for (int i = 0; i < 5; i++) F("kitchenFridgeLarge", 16f, -14.3f + i * 1.05f, -90f);
            F("kitchenBar", 12.2f, -3.6f, 90f); F("kitchenBar", 13.06f, -3.6f, 90f);
            F("cardboardBoxClosed", 15.6f, -3.2f, 10f); F("cardboardBoxOpen", 14.9f, -3.4f, 0f);

            // Кав'ярня: столики біля вітрини, барна стійка з кавомашиною.
            foreach (float z in new[] { 4.3f, 7.3f, 10.3f })
            {
                F("tableRound", 12.6f, z, 0f);
                F("chairCushion", 12.6f, z - 1.05f, 0f); F("chairCushion", 12.6f, z + 1.05f, 180f);
            }
            for (int i = 0; i < 4; i++) F("kitchenBar", 15.6f, 6.8f + i * 0.86f, -90f);
            F("kitchenCoffeeMachine", 15.6f, 7.5f, -90f, 0.84f);
            F("stoolBar", 14.8f, 7.2f, 0f); F("stoolBar", 14.8f, 8.4f, 0f); F("stoolBar", 14.8f, 9.6f, 0f);
            F("pottedPlant", 11.6f, 13.8f, 0f);

            // Хол: рецепція, диванчики, рослини, поштові скриньки.
            F("desk", 18.2f, 7.2f, 180f); F("desk", 19.7f, 7.2f, 180f);
            F("chairDesk", 18.9f, 8.2f, 180f);
            F("computerScreen", 18.4f, 7.1f, 180f, 0.77f);
            F("loungeSofa", 20.9f, -9.5f, 0f); F("loungeSofa", 20.9f, -6.5f, 180f);
            F("tableCoffee", 20.9f, -8f, 0f);
            F("pottedPlant", 17f, -10f, 0f); F("pottedPlant", 24.4f, -10f, 0f); F("pottedPlant", 17f, 4.6f, 0f); F("pottedPlant", 25f, 4.4f, 0f);
            F("rugRectangle", 21f, -1.5f, 0f, 0f, false);
            for (int i = 0; i < 4; i++)
                Box(g, "Mailboxes", new Vector3(BackBandX - It * 0.5f - 0.15f, y + 1.1f, -9.5f + i * 0.9f), new Vector3(0.3f, 1.2f, 0.85f), _mailbox);

            // Службовий коридор і комора: ящики, стелажі.
            F("bookcaseOpen", 28f, -14.4f, 0f); F("bookcaseOpen", 29f, -14.4f, 0f); F("bookcaseOpen", 30.2f, -12f, -90f);
            F("cardboardBoxClosed", 26.4f, -6f, 15f); F("cardboardBoxClosed", 26.9f, -6.2f, 0f); F("cardboardBoxOpen", 27.4f, -5.9f, 40f);
            F("cardboardBoxClosed", 23.8f, -14.4f, 0f); F("cardboardBoxClosed", 24.4f, -14.4f, 20f);
            F("trashcan", 16.9f, -14.4f, 0f);
            // Пошта/туалети: шафки.
            F("bookcaseClosedDoors", 30.4f, 2f, -90f); F("bookcaseClosedDoors", 30.4f, 3f, -90f);
            // Кімната ядра — котельня.
            Cylinder(g, "Boiler", new Vector3(28.5f, y + 1.1f, 7f), new Vector3(1.4f, 1.1f, 1.4f), _boiler, collider: true);
            Box(g, "Pipe", new Vector3(28.5f, y + 2.7f, 7f), new Vector3(0.2f, 1.4f, 0.2f), _metal, collider: false);
        }

        void OfficePlan(Transform g, float y)
        {
            // Open-space: фасадна смуга й західна галерея — одне ціле; скляна переговорна біля ліфта.
            GlassWall("MeetingSouth", TowerMinX, CoreMinZ, FrontBandX, CoreMinZ, Door(4.4f));
            GlassWall("MeetingEast", FrontBandX, CoreMinZ, FrontBandX, ShaftMinZ);
            // Південь: кухонька і туалети.
            Iw("KitchenWall", FrontBandX, SouthBandZ, BackBandX, SouthBandZ, Door(1.5f), Door(6.5f));
            Iw("WcDivider", 21f, TowerMinZ, 21f, SouthBandZ);
            // Ззаду: два кабінети.
            Iw("BackWall", BackBandX, TowerMinZ, BackBandX, CoreMinZ, Door(7.5f), Door(15f));
            Iw("BackDivider", BackBandX, -5f, TowerMaxX, -5f);

            L("OpenSpaceA", 13.75f, -9f, TowerMinX + Et * 0.5f + 0.01f, -12.5f, Vector3.right);
            L("OpenSpaceB", 13.75f, 0f);
            L("Meeting", 13.75f, 8.2f);
            L("Atrium", 21f, -3f);
            L("Kitchen", 18.75f, -12.75f, FrontBandX + It * 0.5f + 0.01f, -12f, Vector3.right);
            L("OfficeC", 28.25f, -10f);
            L("OfficeD", 28.25f, 0f);

            // Острівці столів з моніторами.
            foreach (float z in new[] { -13f, -9.5f, -6f, -2.5f, 1f })
            foreach (float x in new[] { 12.4f, 14.6f })
            {
                F("desk", x, z, 0f);
                F("chairDesk", x, z - 0.75f, 0f);
                F("computerScreen", x - 0.2f, z + 0.1f, 0f, 0.77f);
                F("computerKeyboard", x - 0.15f, z - 0.15f, 0f, 0.77f);
            }
            // Переговорна.
            F("table", 13.6f, 8.3f, 90f);
            foreach (float z in new[] { 7.2f, 9.4f })
            {
                F("chairModernCushion", 12.6f, z, 90f); F("chairModernCushion", 14.6f, z, -90f);
            }
            F("televisionModern", 11.4f, 8.3f, 90f, 1f);
            // Сад на дні атріуму: рослини, лавки.
            foreach (var p in new[] { new Vector2(19.6f, -7.4f), new Vector2(22.4f, -7.4f), new Vector2(19.6f, 1.4f), new Vector2(22.4f, 1.4f) })
                F("pottedPlant", p.x, p.y, 0f);
            F("pottedPlant", 21f, -3f, 0f, 0.53f);
            Box(g, "Planter", new Vector3(21f, y + 0.25f, -3f), new Vector3(2.4f, 0.5f, 4f), _planter);
            Box(g, "PlanterSoil", new Vector3(21f, y + 0.51f, -3f), new Vector3(2.2f, 0.02f, 3.8f), _soil, collider: false);
            F("bench", 19.5f, -3f, 90f); F("bench", 22.5f, -3f, -90f);
            // Кухонька: шафки, холодильник, кавоварка; туалети.
            for (int i = 0; i < 2; i++) F("kitchenCabinet", 17.3f + i * 0.86f, -14.4f, 180f);
            F("kitchenFridge", 20.3f, -14.3f, 180f);
            F("kitchenMicrowave", 17.3f, -14.4f, 180f, 0.9f);
            F("tableRound", 18.8f, -12f, 0f);
            F("toilet", 22.2f, -14.3f, 180f); F("toilet", 24.4f, -14.3f, 180f);
            F("bathroomSink", 23.3f, -11f, 0f);
            // Кабінети.
            F("desk", 28.2f, -9.5f, 180f); F("chairDesk", 28.2f, -8.6f, 180f); F("bookcaseClosed", 30.4f, -12f, -90f);
            F("desk", 28.2f, 2.5f, 180f); F("chairDesk", 28.2f, 3.4f, 180f); F("loungeChair", 27f, -3.5f, 30f);
            // Серверна в кімнаті ядра — стійки.
            for (int i = 0; i < 4; i++) Box(g, "ServerRack", new Vector3(25f + i * 1.3f, y + 1f, 8.3f), new Vector3(0.7f, 2f, 0.9f), _serverRack);
        }

        void ClinicPlan(Transform g, float y)
        {
            // Три кабінети з фасаду, два ззаду; південна смуга — зала очікування, відкрита в галерею.
            Iw("CabinetsWall", FrontBandX, TowerMinZ, FrontBandX, ShaftMinZ, Door(7.5f), Door(15f), Door(23f));
            Iw("Cabinet12", TowerMinX, -5f, FrontBandX, -5f);
            Iw("Cabinet23", TowerMinX, CoreMinZ, FrontBandX, CoreMinZ);
            Iw("BackWall", BackBandX, TowerMinZ, BackBandX, CoreMinZ, Door(5f), Door(15f));
            Iw("BackDivider", BackBandX, -5f, TowerMaxX, -5f);

            L("Cabinet1", 13.75f, -10f, FrontBandX - It * 0.5f - 0.01f, -6.3f, Vector3.left);
            L("Cabinet2", 13.75f, 0f, FrontBandX - It * 0.5f - 0.01f, 1.3f, Vector3.left);
            L("Cabinet3", 13.75f, 10f);
            L("Waiting", 21f, -12.75f);
            L("Ward", 28.25f, -10f);
            L("Lab", 28.25f, 0f);

            foreach (float z in new[] { -12.5f, -2.5f, 9f })
            {
                F("bedSingle", 12.3f, z, 90f);
                F("desk", 15f, z + 1.6f, 180f); F("chairDesk", 15f, z + 2.5f, 180f);
                F("bathroomCabinet", 15.6f, z - 1.6f, -90f);
            }
            // Зала очікування й рецепція.
            for (int i = 0; i < 3; i++) F("benchCushion", 18f + i * 2.6f, -14.3f, 0f);
            F("pottedPlant", 24.9f, -14.4f, 0f);
            F("desk", 18.2f, 7.2f, 180f); F("desk", 19.7f, 7.2f, 180f); F("chairDesk", 18.9f, 8.2f, 180f);
            // Палата і лабораторія.
            F("bedSingle", 28.8f, -13.4f, 0f); F("bedSingle", 28.8f, -8.4f, 180f);
            F("tableCross", 28.2f, 1f, 0f);
            for (int i = 0; i < 2; i++) F("bookcaseClosedDoors", 30.4f, 2.4f + i, -90f);
            // Склад кисневих балонів у кімнаті ядра.
            for (int i = 0; i < 6; i++)
                Cylinder(g, "OxygenTank", new Vector3(24f + i * 0.45f, y + 0.75f, 8.4f), new Vector3(0.35f, 0.75f, 0.35f), _oxygen, collider: true);
        }

        void FlatsPlan(Transform g, float y, int floor)
        {
            bool explosion = floor == _config.ExplosionFloor;
            bool furnished = IsFireFloor(floor);
            // Квартира A (z −15..0): спальня / кухня / вітальня; двері з галереї у вітальню.
            // Двері квартири A на поверсі вибуху вибиті — порожній проріз.
            Iw("FlatsWest", FrontBandX, TowerMinZ, FrontBandX, ShaftMinZ, explosion ? Gap(12.5f) : Door(12.5f), Door(18f));
            Iw("FlatA_Bedroom", TowerMinX, -10f, FrontBandX, -10f, Door(4.6f));
            Iw("FlatA_Kitchen", TowerMinX, -5f, FrontBandX, -5f, explosion ? Gap(4.6f) : Door(4.6f));
            Iw("FlatA_B", TowerMinX, 0f, FrontBandX, 0f);
            // Квартира B (z 0..15): вітальня / спальня.
            Iw("FlatB_Bedroom", TowerMinX, 7.5f, FrontBandX, 7.5f, Door(4.6f));
            // Студія E на півдні.
            Iw("StudioWall", FrontBandX, SouthBandZ, BackBandX, SouthBandZ, Door(1.5f));
            // Ззаду: квартира C (з ванною) і D (вихід на пожежну драбину).
            Iw("BackWall", BackBandX, TowerMinZ, BackBandX, CoreMinZ, Door(7.5f), Door(13f));
            Iw("FlatC_D", BackBandX, -5f, TowerMaxX, -5f);
            Iw("FlatC_Bath", BackBandX, -12.5f, TowerMaxX, -12.5f, Door(1f));
            // Центр без атріуму (7–8): комірчини.
            if (!HasAtriumHole(floor) && !HasSkylight(floor))
            {
                Iw("StoreWest", AtriumMinX, AtriumMinZ, AtriumMinX, AtriumMaxZ, Door(5f));
                Iw("StoreEast", AtriumMaxX, AtriumMinZ, AtriumMaxX, AtriumMaxZ);
                Iw("StoreSouth", AtriumMinX, AtriumMinZ, AtriumMaxX, AtriumMinZ);
                Iw("StoreNorth", AtriumMinX, AtriumMaxZ, AtriumMaxX, AtriumMaxZ);
            }
            if (!furnished)
            {
                // Порожні поверхи: кілька коробок, світла немає.
                F("cardboardBoxClosed", 12f, -14f, 0f); F("cardboardBoxClosed", 12.5f, 13.8f, 30f); F("loungeSofa", 28f, -2f, 90f);
                return;
            }

            L("FlatA_Living", 13.75f, -2.5f, FrontBandX - It * 0.5f - 0.01f, -4.2f, Vector3.left);
            L("FlatA_Kitchen", 13.75f, -7.5f);
            L("FlatA_Bedroom", 13.75f, -12.5f);
            L("FlatB", 13.75f, 3.75f, FrontBandX - It * 0.5f - 0.01f, 1.8f, Vector3.left);
            L("Gallery", 21f, -9.25f);
            L("FlatC", 28.25f, -8.5f, BackBandX + It * 0.5f + 0.01f, -6.3f, Vector3.right);
            L("FlatD", 28.25f, 0f);

            // Квартира A: спальня, кухня (плита — біля вікна, де вибух), вітальня.
            F("bedDouble", 13f, -13.2f, 90f); F("sideTable", 11.6f, -10.7f, 90f);
            F("kitchenStove", 11.6f, -8.75f, 90f);
            F("kitchenCabinet", 11.6f, -9.61f, 90f); F("kitchenCabinet", 11.6f, -7.89f, 90f);
            F("kitchenFridgeLarge", 11.7f, -6f, 90f);
            F("tableCross", 14.5f, -7.5f, 0f); F("chair", 14.5f, -8.3f, 0f); F("chair", 14.5f, -6.7f, 180f);
            F("loungeSofa", 13.7f, -0.6f, 180f); F("tableCoffee", 13.7f, -2f, 0f);
            F("cabinetTelevision", 13.7f, -4.6f, 0f); F("televisionModern", 13.7f, -4.6f, 0f, 0.63f);
            // Квартира B.
            F("loungeDesignSofa", 12f, 3.5f, 90f); F("tableCoffeeGlass", 13.4f, 3.5f, 0f);
            F("bookcaseOpen", 15.9f, 1f, -90f); F("pottedPlant", 11.6f, 6.8f, 0f);
            F("bedDouble", 13.2f, 12.2f, 90f); F("cabinetBed", 15.8f, 14.2f, -90f);
            // Студія E.
            F("bedSingle", 24.4f, -13.6f, 0f); F("kitchenCabinet", 17.2f, -14.4f, 180f); F("kitchenStoveElectric", 18.06f, -14.4f, 180f);
            F("tableRound", 20.5f, -12.6f, 0f);
            // Квартира C: ванна, ліжко.
            F("bathtub", 28.3f, -14.3f, 0f); F("toilet", 30.4f, -13.4f, -90f);
            F("bedDouble", 28.8f, -9f, 0f); F("bookcaseClosed", 30.4f, -6f, -90f);
            // Квартира D: вітальня з виходом на драбину.
            F("loungeSofaCorner", 27f, 3f, 0f); F("tableCoffee", 27.8f, 1.5f, 0f); F("desk", 28.2f, -4.3f, 0f); F("chairDesk", 28.2f, -3.5f, 180f);
            // Кімната ядра — пральня.
            F("washer", 24f, 8.4f, 180f); F("dryer", 24.8f, 8.4f, 180f); F("washerDryerStacked", 25.6f, 8.4f, 180f);

            if (!explosion) return;
            // Після вибуху: двері вибито, в коридорі уламки, перекинуті меблі.
            F("cardboardBoxOpen", 17.4f, -2.2f, 35f); F("chair", 18.1f, -1.4f, 75f);
            Box(g, "Debris", new Vector3(17.6f, y + 0.1f, -3.4f), new Vector3(1.1f, 0.2f, 0.4f), _leaf, rotation: Quaternion.Euler(0f, 30f, 8f));
            Box(g, "Debris", new Vector3(18.3f, y + 0.06f, -2.9f), new Vector3(0.7f, 0.12f, 0.5f), _wall, rotation: Quaternion.Euler(0f, -20f, 0f));
            // Кіптява — на стелі біля вирваної стіни (на самій стіні не можна: там рвана дірка до сусідніх вікон).
            Box(g, "Soot", new Vector3(TowerMinX + 1.3f, y + WallHeight - 0.02f, FrontWindowZ(BlastWindowIndex)), new Vector3(2.4f, 0.02f, 3.6f), _soot, collider: false);
        }

        void HostelPlan(Transform g, float y)
        {
            Iw("HostelWest", FrontBandX, TowerMinZ, FrontBandX, ShaftMinZ, Door(7.5f), Gap(15f, 2.4f), Door(23f));
            Iw("Kitchen_Lounge", TowerMinX, -5f, FrontBandX, -5f);
            Iw("Lounge_Dorm", TowerMinX, CoreMinZ, FrontBandX, CoreMinZ);
            Iw("ShowersWall", FrontBandX, SouthBandZ, BackBandX, SouthBandZ, Door(4.5f));
            Iw("BackWall", BackBandX, TowerMinZ, BackBandX, CoreMinZ, Door(7.5f), Door(15f));
            Iw("BackDivider", BackBandX, -5f, TowerMaxX, -5f);

            L("Kitchen", 13.75f, -10f, FrontBandX - It * 0.5f - 0.01f, -6.3f, Vector3.left);
            L("Lounge", 13.75f, 0f);
            L("DormFront", 13.75f, 10f);
            L("Showers", 21f, -12.75f);
            L("DormC", 28.25f, -10f);
            L("DormD", 28.25f, 0f);

            // Спільна кухня.
            for (int i = 0; i < 4; i++) F("kitchenCabinet", 11.6f, -14.2f + i * 0.86f, 90f);
            F("kitchenStove", 11.6f, -10.76f, 90f); F("kitchenFridgeLarge", 11.7f, -6f, 90f);
            F("tableCloth", 14.4f, -10f, 90f);
            foreach (float z in new[] { -11f, -9f }) { F("chair", 13.6f, z, 90f); F("chair", 15.2f, z, -90f); }
            // Вітальня.
            F("loungeSofaLong", 12f, 0f, 90f); F("tableCoffee", 13.5f, 0f, 0f); F("loungeChair", 15f, -3f, -60f);
            F("televisionVintage", 15.8f, 2.5f, -90f); F("rugRound", 13.6f, 0f, 0f, 0f, false);
            // Спальні з двоярусними ліжками.
            F("bedBunk", 12.35f, 6.4f, 90f); F("bedBunk", 12.35f, 9.4f, 90f); F("bedBunk", 12.35f, 12.6f, 90f);
            foreach (float z in new[] { -14f, -11f, -8f })
                F("bedBunk", 29.65f, z, -90f);
            F("bedBunk", 29.65f, -3.6f, -90f); F("bedBunk", 29.65f, 3.6f, -90f);
            F("cardboardBoxClosed", 26.4f, -14.3f, 0f);
            // Душові.
            F("showerRound", 17.3f, -14.2f, 0f); F("showerRound", 18.6f, -14.2f, 0f);
            F("toilet", 23f, -14.3f, 180f); F("toilet", 24.4f, -14.3f, 180f); F("bathroomSink", 20.8f, -11.1f, 0f);
            // Кімната ядра — комора білизни.
            F("bookcaseClosed", 24f, 8.4f, 180f); F("bookcaseClosed", 25f, 8.4f, 180f);
        }

        void StudioPlan(Transform g, float y)
        {
            // Мансарда-майстерня: усе відкрито, ззаду — одна кімната, на півдні — комора.
            Iw("StoreWall", FrontBandX, SouthBandZ, BackBandX, SouthBandZ, Door(4.5f));
            Iw("BackWall", BackBandX, TowerMinZ, BackBandX, CoreMinZ, Door(10f));
            // Колони замість стін навколо центру.
            foreach (var p in new[] { new Vector2(AtriumMinX, AtriumMinZ), new Vector2(AtriumMaxX, AtriumMinZ), new Vector2(AtriumMinX, AtriumMaxZ), new Vector2(AtriumMaxX, AtriumMaxZ), new Vector2(FrontBandX, -7f), new Vector2(FrontBandX, 1f) })
                Box(g, "Column", new Vector3(p.x, y + WallHeight * 0.5f, p.y), new Vector3(0.4f, WallHeight, 0.4f), _exterior);
            foreach (float z in new[] { -12f, -7f, -2f, 3f, 8f })
            {
                F("table", 13.5f, z, 0f);
                F("cardboardBoxClosed", 15.6f, z + 0.8f, 20f);
            }
            F("bookcaseOpen", 21f, -9.8f, 180f); F("bookcaseOpen", 22f, -9.8f, 180f);
            F("loungeSofa", 21f, 3.6f, 180f);
            F("desk", 28.2f, -9f, 0f); F("bookcaseClosedWide", 30.3f, 0f, -90f);
        }

        // ---------- Меблі ----------

        /// <summary>
        /// Меблі Kenney (Furniture Kit) у кімнаті поточного поверху: центр габаритів — у (x, z), низ — на підлозі
        /// (+ <paramref name="lift"/>, напр. на стільниці), <paramref name="yaw"/> — поворот навколо вертикалі.
        /// Колайдер — коробка за габаритами (дрібниця на стільниці — без колайдера).
        /// </summary>
        void F(string model, float x, float z, float yaw, float lift = 0f, bool collider = true)
        {
            // Рухомі меблі — фізичні мережеві предмети (точка спавну), решта — статична модель.
            if (collider && _props.IsPhysical(model))
            {
                WorldProp(model, new Vector3(x, _floorY + lift, z), yaw + FurnitureYawOffset);
                return;
            }
            var prefab = LoadFurniture(model);
            if (prefab == null) return;
            var root = new GameObject(model);
            root.transform.SetParent(_furnitureGroup, false);
            root.transform.SetPositionAndRotation(new Vector3(x, _floorY + lift, z), Quaternion.Euler(0f, yaw + FurnitureYawOffset, 0f));

            var instance = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, root.transform);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            var bounds = LocalBounds(instance, root.transform);
            instance.transform.localPosition = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
            foreach (var t in instance.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
            root.isStatic = true;
            // На поверхах з вогнем статичні меблі горять (вузли FireSystem) і не зливаються в меш поверху.
            var fireMaterial = _fireFloor ? FireMaterialPresets.ForModel(model) : null;
            if (fireMaterial != null) root.AddComponent<Flammable>().Setup(fireMaterial);
            bool small = bounds.size.y < 0.25f || lift > 0f;
            if (collider && !small)
            {
                var box = root.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, bounds.size.y * 0.5f, 0f);
                box.size = bounds.size;
            }
        }

        // Фронт моделей Kenney — до −z; поворот 180°, щоб yaw = 0 означав «обличчям до +z».
        const float FurnitureYawOffset = 180f;
        readonly Dictionary<string, GameObject> _furniturePrefabs = new();

        GameObject LoadFurniture(string model)
        {
            if (_furniturePrefabs.TryGetValue(model, out var cached)) return cached;
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"{FurnitureKit}{model}.fbx");
            if (prefab == null) Debug.LogWarning($"[Setup] Furniture model not found: {model}");
            _furniturePrefabs[model] = prefab;
            return prefab;
        }

        static Bounds LocalBounds(GameObject instance, Transform space)
        {
            var bounds = new Bounds();
            bool first = true;
            foreach (var filter in instance.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var b = mesh.bounds;
                var m = space.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = m.MultiplyPoint3x4(corner);
                    if (first) { bounds = new Bounds(p, Vector3.zero); first = false; }
                    else bounds.Encapsulate(p);
                }
            }
            return bounds;
        }
    }
}
