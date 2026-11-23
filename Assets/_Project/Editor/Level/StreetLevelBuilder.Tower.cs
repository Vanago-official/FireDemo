using System.Collections.Generic;
using FireDemo.Fire;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Будинок 20 × 30 м (x 11..31, z −15..15), 5 поверхів + дах (y = 18). Фасад на вулицю — x = 11, провулок — за x = 31,
    /// північна стіна (z = 15) — глуха (сусід). Дві сходові клітки чергуються — між ними поверх треба пройти наскрізь:
    /// <code>
    ///  z 15 ┌──────────┬─────────┬───────────────┐
    ///       │ кімната  │  хол N  │ N-клітка      │  N: 1→2, 3→4, 5→дах
    ///  12.5 │ (двері)  │         ▯ (двері x=24)  │
    ///   11  ├──────────┤  ┌──────┴───────────────┤
    ///   10  ├──────────┤  │                      │
    ///       │  R3B     │к │  задня кімната       │
    ///  2.5  ├──────────┤о │  (0..11)             │
    ///       │ середня  │р ├──────────────────────┤ 0
    /// −2.5  ├──────────┤и │  задня кімната       │
    ///       │  R3A     │д │  (−11..0)            │
    ///  −10  ├──────────┤о │                      │
    ///  −11  │          │р └──────┬───────────────┤
    ///       │ кімната  │  хол S  ▯ S-клітка      │  S: 2→3, 4→5
    ///  −15  └──────────┴─────────┴───────────────┘
    ///      x 11       19   22   24             31
    /// </code>
    /// Поверх 1 — просторий зал (магазин), поверх 2 — open-space офіс (лише клітки й колони); поверхи 3–5 — коридорні
    /// (план вище). Пролом від ракети — фасад поверхів 1–2, z −5..5 (шматки будує <c>StreetLevelBuilder.Breach.cs</c>).
    /// Поверх 3 — балкон уздовж фасаду (x 9.6..11, z −9..9) з дверима з R3A і R3B: обхід завалу в коридорі.
    /// Поверх 4 — дірка в підлозі коридору (x 19..22, z −1.5..1.5) над завалом 3-го поверху.
    /// Поверх 5 — кімнати з NPC (прорізи дверей без стулок — замкнені двері ставить модуль Building).
    /// Якорі механік — <c>Level/Anchors/…</c> (<see cref="BuildAnchors"/>), групи вогню — <c>Level/FireGroups/…</c>.
    /// </summary>
    public sealed partial class StreetLevelBuilder
    {
        // ---------- Розмітка будинку (м) ----------
        const float TowerMinX = 11f, TowerMaxX = 31f, TowerMinZ = -15f, TowerMaxZ = 15f;
        // Сходові клітки x 24..31: N — z 11..15, S — z −15..−11. Двері — у стіні x = 24.
        // Майданчик x 24..26, марші x 26..29.5 (зовнішня смуга — вгору від x 26, внутрішня — назад), проміжний майданчик x 29.5..31.
        const float StairMinX = 24f, StairNMinZ = 11f, StairSMaxZ = -11f, FlightStartX = 26f, FlightEndX = 29.5f;
        // Коридор поверхів 3–5 і стіни кімнат.
        const float CorridorMinX = 19f, CorridorMaxX = 22f;
        static readonly float[] FrontRoomWalls = { -10f, -2.5f, 2.5f, 10f };
        // Балкон 3-го поверху.
        const int BalconyFloor = 3;
        const float BalconyMinX = 9.6f, BalconyMinZ = -9f, BalconyMaxZ = 9f;
        // Дірка в підлозі 4-го поверху (над завалом 3-го).
        const int HoleFloor = 4;
        const float HoleMinZ = -1.5f, HoleMaxZ = 1.5f;

        /// <summary>Пролом від ракети у фасаді (x = 11): z і поверхи (для <c>StreetLevelBuilder.Breach.cs</c>).</summary>
        internal const float BreachMinZ = -5f, BreachMaxZ = 5f;
        internal const int BreachBottomFloor = 1, BreachTopFloor = 2;

        /// <summary>
        /// Індекс вікна фасаду в пролом 1-го поверху (z = −13.75 + 2.5·i → −1.25): підйомне вікно в центрі пролому,
        /// яке вибиває вибух (шлях — <see cref="BlastWindowPathFor"/>).
        /// </summary>
        const int BlastWindowIndex = 5;

        /// <summary>План поверху.</summary>
        enum FloorPlan { Hall, OpenOffice, Corridor }

        static FloorPlan PlanFor(int floor) => floor switch
        {
            1 => FloorPlan.Hall,
            2 => FloorPlan.OpenOffice,
            _ => FloorPlan.Corridor,
        };

        enum StairSide { North, South }

        /// <summary>Клітка, де починається марш угору з поверху (1, 3, 5 — N; 2, 4 — S).</summary>
        static StairSide StairsUpFrom(int floor) => floor % 2 == 1 ? StairSide.North : StairSide.South;

        /// <summary>Клітка, якою прибувають на поверх (2+; дах — 6).</summary>
        static StairSide ArrivalSide(int floor) => StairsUpFrom(floor - 1);

        static float BandMinZ(StairSide s) => s == StairSide.North ? StairNMinZ : TowerMinZ;
        static float BandMaxZ(StairSide s) => s == StairSide.North ? TowerMaxZ : StairSMaxZ;
        /// <summary>Центр дверей клітки (z) у стіні x = 24.</summary>
        static float StairDoorZ(StairSide s) => s == StairSide.North ? 13.5f : -13.5f;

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
            BuildBalcony(tower);
            BuildFacadeDetails(tower);
            BuildBreachCover(tower);

            // Вивіски над вітринами 1-го поверху (обабіч пролому).
            var sign = Mat("Street_SignGreen", new Color(0.15f, 0.42f, 0.3f));
            Box(tower, "ShopSign", new Vector3(TowerMinX - Et * 0.5f - 0.1f, 3.25f, -11f), new Vector3(0.2f, 0.6f, 7f), sign, collider: false);
            var sign2 = Mat("Street_SignRed", new Color(0.6f, 0.16f, 0.14f));
            Box(tower, "ShopSign", new Vector3(TowerMinX - Et * 0.5f - 0.1f, 3.25f, 11f), new Vector3(0.2f, 0.6f, 7f), sign2, collider: false);

            // Точка вибуху: перед проломом 1-го поверху, зовні.
            var explosion = new GameObject("ExplosionPoint").transform;
            explosion.SetParent(tower, false);
            explosion.position = new Vector3(TowerMinX - 0.3f, FloorBase(_config.ExplosionFloor) + 1.7f, 0f);
            explosion.rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
        }

        static float FrontWindowZ(int index) => TowerMinZ + 1.25f + 2.5f * index;

        /// <summary>Чи вікно фасаду <paramref name="index"/> потрапляє в пролом від ракети.</summary>
        static bool InBreach(int index) => FrontWindowZ(index) > BreachMinZ && FrontWindowZ(index) < BreachMaxZ;

        /// <summary>Двері на балкон 3-го поверху: замість вікон фасаду 3 (R3A) і 8 (R3B).</summary>
        static bool IsBalconyDoor(int floor, int index) => floor == BalconyFloor && (index == 3 || index == 8);

        /// <summary>Чи є звичайне вікно фасаду <paramref name="index"/> на поверсі (2+).</summary>
        static bool HasFrontWindow(int floor, int index) =>
            !(floor >= BreachBottomFloor && floor <= BreachTopFloor && InBreach(index)) && !IsBalconyDoor(floor, index);

        /// <summary>Вікна задньої стіни (x = 31): z-індекси як у <see cref="FrontWindowZ"/>.</summary>
        static IEnumerable<int> BackWindows(int floor)
        {
            if (floor == 1)
            {
                // Поруч дверей у провулок (z −8) і щитка (z −4) — суцільна стіна.
                foreach (int i in new[] { 0, 1, 3, 5, 6, 7, 8 }) yield return i;
                yield break;
            }
            // Без сходових кліток (z −15..−11 і 11..15).
            for (int i = 2; i <= 9; i++) yield return i;
        }

        /// <summary>Вікна південної стіни (z = −15): центри вздовж x.</summary>
        static float[] SouthWindowsX(int floor) => floor == 1 ? new[] { 14f, 21.5f } : new[] { 14f, 17.5f, 21.5f };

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
            if (fire) Radiators(group, y, floor);
            BuildExteriorWalls(group, floor);
            BuildStairwells(group, floor);

            switch (plan)
            {
                case FloorPlan.Hall: HallPlan(group, y); break;
                case FloorPlan.OpenOffice: OfficePlan(group, y); break;
                case FloorPlan.Corridor: CorridorPlan(group, y, floor); break;
            }
        }

        // ---------- Плити ----------

        void Slab(Transform group, int floor)
        {
            float y = FloorBase(floor), s = _config.SlabThickness;
            var holes = new List<Rect>();
            if (floor > 1) holes.Add(StairHole(ArrivalSide(floor)));
            if (floor == HoleFloor) holes.Add(Rect.MinMaxRect(CorridorMinX, HoleMinZ, CorridorMaxX, HoleMaxZ));
            SlabWithHoles(group, "Slab", Rect.MinMaxRect(TowerMinX, TowerMinZ, TowerMaxX, TowerMaxZ), holes, y, s, FloorMaterial(PlanFor(floor)));

            if (floor == HoleFloor)
            {
                // Рвані краї дірки: обламані шматки плити й арматура (візуал).
                var rebar = _metal;
                for (int i = 0; i < 6; i++)
                {
                    float x = CorridorMinX + 0.25f + i * 0.5f;
                    Box(group, "HoleRebar", new Vector3(x, y - 0.12f, HoleMinZ + 0.25f), new Vector3(0.03f, 0.03f, 0.6f), rebar, collider: false,
                        rotation: Quaternion.Euler(20f + i * 7f, 0f, 0f));
                    Box(group, "HoleRebar", new Vector3(x + 0.1f, y - 0.12f, HoleMaxZ - 0.25f), new Vector3(0.03f, 0.03f, 0.6f), rebar, collider: false,
                        rotation: Quaternion.Euler(-25f - i * 5f, 0f, 0f));
                }
                Box(group, "HoleLip", new Vector3(20f, y - 0.25f, HoleMinZ - 0.15f), new Vector3(1.4f, 0.3f, 0.3f), _slab, collider: false,
                    rotation: Quaternion.Euler(-18f, 0f, 0f));
                Box(group, "HoleLip", new Vector3(21.2f, y - 0.25f, HoleMaxZ + 0.15f), new Vector3(1.2f, 0.3f, 0.3f), _slab, collider: false,
                    rotation: Quaternion.Euler(22f, 0f, 0f));
            }
        }

        /// <summary>Отвір у плиті над маршами клітки (від проміжного майданчика до x 26).</summary>
        static Rect StairHole(StairSide s) => Rect.MinMaxRect(FlightStartX, BandMinZ(s), TowerMaxX, BandMaxZ(s));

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

        void BuildExteriorWalls(Transform group, int floor)
        {
            float y = FloorBase(floor);
            const bool openable = true;
            var front = new Vector2(TowerMinX, TowerMinZ);
            var frontEnd = new Vector2(TowerMinX, TowerMaxZ);
            var back = new Vector2(TowerMaxX, TowerMinZ);
            var backEnd = new Vector2(TowerMaxX, TowerMaxZ);
            var south = new Vector2(TowerMinX, TowerMinZ);
            var southEnd = new Vector2(TowerMaxX, TowerMinZ);
            var breach = new Opening(new WallOpening(BreachMinZ - TowerMinZ, BreachMaxZ - BreachMinZ, 0f, _config.FloorHeight), OpeningKind.Gap);

            if (floor == 1)
            {
                // Фасад (від z −15): вітрина, двері, вітрина | пролом | вітрина, двері, вітрина.
                ExteriorWall(group, "Front", front, frontEnd, y, floor, openable, -1f,
                    Glass(0.6f, 3.8f, 0.4f, 2.9f), Door(6f, 1.6f, 2.5f), Glass(7.3f, 2.4f, 0.4f, 2.9f),
                    breach,
                    Glass(20.3f, 2.4f, 0.4f, 2.9f), Door(24f, 1.6f, 2.5f), Glass(25.6f, 3.8f, 0.4f, 2.9f));
                // Підйомне вікно в центрі пролому — його вибиває вибух (BlastWindowPathFor).
                SlidingWindowIn(group, $"Window_Front_{floor}_{BlastWindowIndex}", front, frontEnd, y,
                    Window(FrontWindowZ(BlastWindowIndex) - TowerMinZ).Rect, -1f);
                // Ззаду (провулок): суцільна стіна без дверей, лише вікна; біля щитка (z −4) — без вікон.
                var backOpenings = new List<Opening>();
                foreach (int i in BackWindows(floor)) backOpenings.Add(Window(FrontWindowZ(i) - TowerMinZ));
                ExteriorWall(group, "Back", back, backEnd, y, floor, openable, 1f, backOpenings.ToArray());
                // З проходу: бічний вхід.
                var southOpenings = new List<Opening> { Door(7f, 1.4f, 2.4f) };
                foreach (float x in SouthWindowsX(floor)) southOpenings.Add(Window(x - TowerMinX));
                ExteriorWall(group, "South", south, southEnd, y, floor, openable, 1f, southOpenings.ToArray());
            }
            else
            {
                var frontOpenings = new List<Opening>();
                for (int i = 0; i < 12; i++)
                {
                    if (IsBalconyDoor(floor, i)) frontOpenings.Add(Door(FrontWindowZ(i) - TowerMinZ, _config.DoorWidth, _config.DoorHeight));
                    else if (HasFrontWindow(floor, i)) frontOpenings.Add(Window(FrontWindowZ(i) - TowerMinZ));
                }
                if (floor <= BreachTopFloor) frontOpenings.Add(breach);
                ExteriorWall(group, "Front", front, frontEnd, y, floor, openable, -1f, frontOpenings.ToArray());

                var backOpenings = new List<Opening>();
                foreach (int i in BackWindows(floor)) backOpenings.Add(Window(FrontWindowZ(i) - TowerMinZ));
                ExteriorWall(group, "Back", back, backEnd, y, floor, openable, 1f, backOpenings.ToArray());
                var southOpenings = new List<Opening>();
                foreach (float x in SouthWindowsX(floor)) southOpenings.Add(Window(x - TowerMinX));
                ExteriorWall(group, "South", south, southEnd, y, floor, openable, 1f, southOpenings.ToArray());
            }
            // Пролом від ракети (фасад поверхів 1–2): шматки, що падають, — у Breach.cs.
            if (floor >= BreachBottomFloor && floor <= BreachTopFloor) BuildBlastBreach(group, floor);
            // Північ — глуха стіна, до неї прибудований сусід.
            ExteriorWall(group, "North", new Vector2(TowerMinX, TowerMaxZ), new Vector2(TowerMaxX, TowerMaxZ), y, floor, openable, 1f);
        }

        // ---------- Сходові клітки ----------

        /// <summary>
        /// Обидві клітки поверху: стіни (західна з прорізом дверей і стіна до поверху), марш угору (якщо з цього поверху
        /// йдуть сходи) і огородження над отвором (якщо на поверх прибувають). На 1-му поверсі S-клітки немає — там зал.
        /// </summary>
        void BuildStairwells(Transform group, int floor)
        {
            float y = FloorBase(floor);
            foreach (StairSide side in new[] { StairSide.North, StairSide.South })
            {
                bool up = StairsUpFrom(floor) == side;
                bool arrive = floor > 1 && ArrivalSide(floor) == side;
                if (!up && !arrive) continue;
                string tag = side == StairSide.North ? "N" : "S";
                float minZ = BandMinZ(side), maxZ = BandMaxZ(side);
                float innerZ = side == StairSide.North ? minZ : maxZ;
                // Західна стіна з дверним прорізом (без стулки: швидко бігти з котом / рукавом).
                InteriorWall(group, $"Stair{tag}West", new Vector2(StairMinX, minZ), new Vector2(StairMinX, maxZ), y,
                    Gap(StairDoorZ(side) - minZ, 1.5f));
                InteriorWall(group, $"Stair{tag}Inner", new Vector2(StairMinX, innerZ), new Vector2(TowerMaxX, innerZ), y);
                if (up) Stairs(group, y, side);
                if (arrive) StairRails(group, y, side);
                // Номер поверху на стіні майданчика.
                Box(group, "FloorSign", new Vector3(StairMinX + It * 0.5f + 0.01f, y + 1.8f, side == StairSide.North ? 11.8f : -11.8f),
                    new Vector3(0.02f, 0.4f, 0.4f), _signWhite, collider: false);
                L($"Stair{tag}", 25f, (minZ + maxZ) * 0.5f);
            }
        }

        /// <summary>Смуга маршу, що йде вгору від x 26 (зовнішня — біля стіни корпусу) і внутрішня (назад до x 26).</summary>
        static (float a0, float a1, float b0, float b1, float core) FlightBands(StairSide s) => s == StairSide.North
            ? (13f, TowerMaxZ, StairNMinZ, 13f, 13f)
            : (TowerMinZ, -13f, -13f, StairSMaxZ, -13f);

        /// <summary>
        /// Два марші з поверху <paramref name="y"/> на наступний: марш A (зовнішня смуга) від x 26 угору до x 29.5, проміжний
        /// майданчик, марш B (внутрішня смуга) назад до x 26. Колайдер — невидимий пандус, сходинки — візуал.
        /// </summary>
        void Stairs(Transform parent, float y, StairSide side)
        {
            var stairs = new GameObject($"Stairs{side}").transform;
            stairs.SetParent(parent, false);
            float half = _config.FloorHeight * 0.5f, run = FlightEndX - FlightStartX;
            var (a0, a1, b0, b1, core) = FlightBands(side);
            float wallHalf = Et * 0.5f, itHalf = It * 0.5f;
            // Обрізаємо смуги на товщину стін (зовнішньої / ядра / внутрішньої стіни клітки).
            float aMin = side == StairSide.North ? a0 + itHalf : a0 + wallHalf;
            float aMax = side == StairSide.North ? a1 - wallHalf : a1 - itHalf;
            float bMin = side == StairSide.North ? b0 + itHalf : b0 + itHalf;
            float bMax = side == StairSide.North ? b1 - itHalf : b1 - itHalf;
            const int steps = 12;

            Flight(stairs, "FlightA", new Vector3(FlightStartX, y, (aMin + aMax) * 0.5f), Vector3.right, run, half, aMax - aMin, steps, _stairMat);
            Flight(stairs, "FlightB", new Vector3(FlightEndX, y + half, (bMin + bMax) * 0.5f), Vector3.left, run, half, bMax - bMin, steps, _stairMat);
            float landMinZ = Mathf.Min(a0, b0), landMaxZ = Mathf.Max(a1, b1);
            Box(stairs, "MidLanding", new Vector3((FlightEndX + TowerMaxX - wallHalf) * 0.5f, y + half - 0.1f, (landMinZ + landMaxZ) * 0.5f),
                new Vector3(TowerMaxX - wallHalf - FlightEndX, 0.2f, landMaxZ - landMinZ - It), _slab);
            Box(stairs, "CoreWall", new Vector3((FlightStartX + FlightEndX) * 0.5f, y + _config.FloorHeight * 0.5f, core),
                new Vector3(run, _config.FloorHeight, It), _wall);
            // Під маршем B низько — закриваємо стінкою, щоб не битись головою.
            Box(stairs, "UnderFlight", new Vector3(FlightStartX + 0.1f, y + (_config.FloorHeight - 0.45f) * 0.5f, (bMin + bMax) * 0.5f),
                new Vector3(It, _config.FloorHeight - 0.45f, bMax - bMin), _wall);

            // Поручні вздовж зовнішніх боків маршів.
            float slope = Mathf.Atan2(half, run) * Mathf.Rad2Deg;
            float railLength = Mathf.Sqrt(run * run + half * half);
            float railA = side == StairSide.North ? aMax - 0.06f : aMin + 0.06f;
            float railB = side == StairSide.North ? bMin + 0.06f : bMax - 0.06f;
            Box(stairs, "HandrailA", new Vector3((FlightStartX + FlightEndX) * 0.5f, y + half * 0.5f + 0.95f, railA),
                new Vector3(railLength, 0.05f, 0.05f), _metal, collider: false, rotation: Quaternion.Euler(0f, 0f, slope));
            Box(stairs, "HandrailB", new Vector3((FlightStartX + FlightEndX) * 0.5f, y + half * 1.5f + 0.95f, railB),
                new Vector3(railLength, 0.05f, 0.05f), _metal, collider: false, rotation: Quaternion.Euler(0f, 0f, -slope));
        }

        /// <summary>На поверсі прибуття: огородження отвору над маршем A і над стіною ядра (марш B лишається відкритим).</summary>
        void StairRails(Transform parent, float y, StairSide side)
        {
            var (a0, a1, _, _, core) = FlightBands(side);
            Railing(parent, new Vector2(FlightStartX, a0), new Vector2(FlightStartX, a1), y);
            Railing(parent, new Vector2(FlightStartX, core), new Vector2(FlightEndX, core), y);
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
                Box(parent, $"{name}_Step{i}", new Vector3(c.x, topY - 0.12f, c.z), new Vector3(width, 0.24f, stepRun), material,
                    collider: false, rotation: yaw);
            }
            float length = Mathf.Sqrt(run * run + rise * rise);
            float angle = Mathf.Atan2(rise, run) * Mathf.Rad2Deg;
            var tilt = yaw * Quaternion.Euler(-angle, 0f, 0f);
            var mid = start + dir * (run * 0.5f) + Vector3.up * (rise * 0.5f);
            // Бетонний марш — суцільний косоур під сходинками.
            Box(parent, $"{name}_Stringer", mid - tilt * Vector3.up * 0.25f, new Vector3(width, 0.2f, length), _slab, collider: false, rotation: tilt);

            // Пандус проходить через середини сходинок (на півсходинки вище за лінію носків).
            const float thickness = 0.2f;
            var surfaceMid = mid + Vector3.up * (stepRise * 0.5f);
            var ramp = new GameObject($"{name}_Ramp");
            ramp.transform.SetParent(parent, false);
            ramp.transform.SetPositionAndRotation(surfaceMid - tilt * Vector3.up * (thickness * 0.5f), tilt);
            ramp.AddComponent<BoxCollider>().size = new Vector3(width, thickness, length);
            ramp.isStatic = true;
        }

        /// <summary>Огородження на висоту <paramref name="height"/>: скло з поручнем, суцільний колайдер.</summary>
        void Railing(Transform parent, Vector2 from, Vector2 to, float y, float height = 1.1f)
        {
            var dir2 = (to - from).normalized;
            var rotation = Quaternion.Euler(0f, -Mathf.Atan2(dir2.y, dir2.x) * Mathf.Rad2Deg, 0f);
            float length = Vector2.Distance(from, to);
            var mid = (from + to) * 0.5f;
            Box(parent, "RailGlass", new Vector3(mid.x, y + height * 0.5f, mid.y), new Vector3(length, height, 0.04f), _railGlass, rotation: rotation, castShadows: false);
            Box(parent, "RailTop", new Vector3(mid.x, y + height + 0.03f, mid.y), new Vector3(length, 0.06f, 0.08f), _metal, collider: false, rotation: rotation);
        }

        // ---------- Балкон 3-го поверху ----------

        /// <summary>
        /// Довгий балкон уздовж фасаду 3-го поверху (x 9.6..11, z −9..9): двері з R3A (z −6.25) і R3B (z 6.25) — обхід
        /// завалу в коридорі. Огородження — суцільний колайдер (не випасти), візуал — поручень і прути.
        /// </summary>
        void BuildBalcony(Transform tower)
        {
            var g = new GameObject("Balcony").transform;
            g.SetParent(tower.Find($"Floor{BalconyFloor}"), false);
            float y = FloorBase(BalconyFloor), face = TowerMinX - Et * 0.5f;
            float depth = face - BalconyMinX, length = BalconyMaxZ - BalconyMinZ;
            Box(g, "BalconySlab", new Vector3(BalconyMinX + depth * 0.5f, y - 0.1f, 0f), new Vector3(depth, 0.2f, length), _cornice);
            var rails = new[]
            {
                (new Vector3(BalconyMinX, y + 0.55f, 0f), new Vector3(0.05f, 1.1f, length)),
                (new Vector3(BalconyMinX + depth * 0.5f, y + 0.55f, BalconyMinZ), new Vector3(depth, 1.1f, 0.05f)),
                (new Vector3(BalconyMinX + depth * 0.5f, y + 0.55f, BalconyMaxZ), new Vector3(depth, 1.1f, 0.05f)),
            };
            foreach (var (center, size) in rails)
            {
                var rail = new GameObject("BalconyRail");
                rail.transform.SetParent(g, false);
                rail.transform.position = center;
                rail.AddComponent<BoxCollider>().size = size;
                rail.isStatic = true;
                Box(g, "BalconyRailTop", center + Vector3.up * 0.55f, new Vector3(Mathf.Max(size.x, 0.06f), 0.05f, Mathf.Max(size.z, 0.06f)), _escapeMetal, collider: false);
                bool alongZ = size.z > size.x;
                float len = alongZ ? size.z : size.x;
                for (float d = -len * 0.5f + 0.15f; d <= len * 0.5f - 0.1f; d += 0.3f)
                    Box(g, "BalconyBar", center + (alongZ ? new Vector3(0f, 0f, d) : new Vector3(d, 0f, 0f)), new Vector3(0.025f, 1.1f, 0.025f), _escapeMetal, collider: false);
            }
            // Кронштейни під плитою.
            for (float z = BalconyMinZ + 0.5f; z <= BalconyMaxZ; z += 3f)
                Box(g, "BalconyBracket", new Vector3(BalconyMinX + depth * 0.5f, y - 0.35f, z), new Vector3(depth, 0.08f, 0.1f), _escapeMetal, collider: false,
                    rotation: Quaternion.Euler(0f, 0f, -18f));
            // Горщики й складане крісло на балконі (не заважають пройти).
            Box(g, "BalconyPot", new Vector3(BalconyMinX + 0.25f, y + 0.2f, -8.4f), new Vector3(0.35f, 0.4f, 0.35f), _planter);
            Box(g, "BalconyPot", new Vector3(BalconyMinX + 0.25f, y + 0.2f, 8.4f), new Vector3(0.35f, 0.4f, 0.35f), _planter);
        }

        // ---------- Дах ----------

        void BuildRoof(Transform tower)
        {
            var roof = new GameObject("Roof").transform;
            roof.SetParent(tower, false);
            float y = FloorBase(_config.FloorCount + 1), s = _config.SlabThickness;
            var side = ArrivalSide(_config.FloorCount + 1);
            _floorGroup = roof;
            _floorY = y;
            SlabWithHoles(roof, "RoofSlab", Rect.MinMaxRect(TowerMinX, TowerMinZ, TowerMaxX, TowerMaxZ),
                new List<Rect> { StairHole(side) }, y, s, _slab);

            // Парапет з карнизом.
            Wall(roof, "ParapetWest", new Vector2(TowerMinX, TowerMinZ), new Vector2(TowerMinX, TowerMaxZ), y, 1.1f, Et, _exterior, true);
            Wall(roof, "ParapetEast", new Vector2(TowerMaxX, TowerMinZ), new Vector2(TowerMaxX, TowerMaxZ), y, 1.1f, Et, _exterior, true);
            Wall(roof, "ParapetSouth", new Vector2(TowerMinX, TowerMinZ), new Vector2(TowerMaxX, TowerMinZ), y, 1.1f, Et, _exterior, true);
            Wall(roof, "ParapetNorth", new Vector2(TowerMinX, TowerMaxZ), new Vector2(TowerMaxX, TowerMaxZ), y, 1.1f, Et, _exterior, true);

            // Будка виходу на дах над кліткою: двері на захід, як на поверхах.
            float h = _config.FloorHeight, minZ = BandMinZ(side), maxZ = BandMaxZ(side);
            float innerZ = side == StairSide.North ? minZ : maxZ, outerZ = side == StairSide.North ? maxZ : minZ;
            InteriorWall(roof, "HutWest", new Vector2(StairMinX, minZ), new Vector2(StairMinX, maxZ), y, Gap(StairDoorZ(side) - minZ, 1.5f));
            Wall(roof, "HutInner", new Vector2(StairMinX, innerZ), new Vector2(TowerMaxX, innerZ), y, h, Et, _exterior, true);
            Wall(roof, "HutEast", new Vector2(TowerMaxX, minZ), new Vector2(TowerMaxX, maxZ), y + 1.1f, h - 1.1f, Et, _exterior, false);
            Wall(roof, "HutOuter", new Vector2(StairMinX, outerZ), new Vector2(TowerMaxX, outerZ), y + 1.1f, h - 1.1f, Et, _exterior, false);
            Box(roof, "HutRoof", new Vector3((StairMinX + TowerMaxX) * 0.5f, y + h + 0.1f, (minZ + maxZ) * 0.5f),
                new Vector3(TowerMaxX - StairMinX + 0.4f, 0.2f, maxZ - minZ + 0.4f), _slab);
            StairRails(roof, y, side);
            L("RoofHut", 25f, (minZ + maxZ) * 0.5f);

            // Бак з водою на опорах — джерело води на даху.
            var tank = Source(roof, "RoofTank", "water tank", new Vector3(16f, y, 9f), false, new Vector3(0f, 1.2f, 0f), 2f, 1.5f);
            foreach (var leg in new[] { new Vector3(-0.9f, 0.6f, -0.9f), new Vector3(0.9f, 0.6f, -0.9f), new Vector3(-0.9f, 0.6f, 0.9f), new Vector3(0.9f, 0.6f, 0.9f) })
                BoxAt(tank, "TankLeg", leg, new Vector3(0.15f, 1.2f, 0.15f), _metal);
            Cylinder(tank, "Tank", new Vector3(0f, 2.4f, 0f), new Vector3(2.6f, 1.2f, 2.6f), _tankWood, collider: true);
            Cylinder(tank, "TankCap", new Vector3(0f, 3.75f, 0f), new Vector3(2.7f, 0.15f, 2.7f), _metal, collider: false);
            BoxAt(tank, "TankTap", new Vector3(1.35f, 1.4f, 0f), new Vector3(0.3f, 0.12f, 0.12f), _metal);

            // Кондиціонери, витяжки, антена (кут з котом — південний захід — вільний).
            for (int i = 0; i < 3; i++)
            {
                var c = new Vector3(21f + i * 2.2f, y + 0.55f, 3f);
                Box(roof, "AirConditioner", c, new Vector3(1.6f, 1.1f, 1.2f), _acUnit);
                Cylinder(roof, "AcFan", c - new Vector3(0f, -0.56f, 0f), new Vector3(0.9f, 0.02f, 0.9f), _dark, collider: false);
            }
            Box(roof, "Vent", new Vector3(28f, y + 0.5f, -10f), new Vector3(1.4f, 1f, 1.4f), _metal);
            Box(roof, "Vent", new Vector3(28f, y + 0.5f, -4f), new Vector3(1.4f, 1f, 1.4f), _metal);
            Box(roof, "Antenna", new Vector3(12.5f, y + 3f, 13f), new Vector3(0.08f, 6f, 0.08f), _metal, collider: false);
        }

        // ---------- Плани поверхів ----------

        // Короткі обгортки для планів: стіни поточного поверху.
        void Iw(string name, float x0, float z0, float x1, float z1, params Opening[] openings) =>
            InteriorWall(_floorGroup, name, new Vector2(x0, z0), new Vector2(x1, z1), _floorY, openings);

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

        /// <summary>Квадратна колона від підлоги до стелі.</summary>
        void Column(float x, float z) =>
            Box(_floorGroup, "Column", new Vector3(x, _floorY + WallHeight * 0.5f, z), new Vector3(0.45f, WallHeight, 0.45f), _slab);

        /// <summary>Поверх 1: просторий зал магазину. Горить увесь — тут показують рукав від машини / гідранта.</summary>
        void HallPlan(Transform g, float y)
        {
            foreach (float x in new[] { 16.5f, 21.5f })
            foreach (float z in new[] { -9f, 0f, 9f })
                Column(x, z);
            Column(27f, -6f); Column(27f, 4f);

            L("HallSouth", 15f, -9f, TowerMinX + Et * 0.5f + 0.01f, -12.5f, Vector3.right);
            L("HallMid", 18f, 0f);
            L("HallNorth", 15f, 9f);
            L("HallBack", 27.5f, -1f);

            // Стелажі вздовж стін (низькі — не закривають зал), холодильники біля задньої стіни.
            foreach (float z in new[] { -12.5f, -11.5f })
            {
                F("bookcaseOpen", 18.5f, z, 90f); F("bookcaseOpen", 19.5f, z, -90f);
            }
            foreach (float z in new[] { 11.5f, 12.5f })
            {
                F("bookcaseOpen", 15f, z, 90f); F("bookcaseOpen", 16f, z, -90f);
            }
            for (int i = 0; i < 3; i++) F("kitchenFridgeLarge", 30.3f, 1f + i * 1.05f, -90f);
            // Каса біля дверей, коробки з товаром.
            F("kitchenBar", 12.4f, -7f, 90f); F("kitchenBar", 12.4f, -6.14f, 90f);
            F("cardboardBoxClosed", 25f, -9.5f, 10f); F("cardboardBoxOpen", 25.7f, -9.8f, 0f); F("cardboardBoxClosed", 28.5f, -12f, 25f);
            F("cardboardBoxClosed", 29f, 8f, 0f); F("cardboardBoxOpen", 28.4f, 8.6f, 30f);
            F("pottedPlant", 23f, 10.5f, 0f); F("pottedPlant", 12f, 13.8f, 0f);
            F("trashcan", 23.5f, -14.4f, 0f);
        }

        /// <summary>
        /// Поверх 2: open-space офіс (горить увесь). Клітки N (прибуття, біля неї важіль Ansul) і S (вихід), колони,
        /// низькі острівці столів — прохід по всьому поверху, дроти з пролому лежать на підлозі.
        /// </summary>
        void OfficePlan(Transform g, float y)
        {
            foreach (float x in new[] { 16.5f, 21.5f })
            foreach (float z in new[] { -9f, 0f, 9f })
                Column(x, z);

            L("OfficeSouth", 15f, -9f, TowerMinX + Et * 0.5f + 0.01f, -12.5f, Vector3.right);
            L("OfficeMid", 18f, 0f);
            L("OfficeNorth", 15f, 9f);
            L("OfficeBack", 27.5f, -4f);
            L("OfficeBackN", 27.5f, 6f);

            // Острівці столів з моніторами (ряди вздовж z, проходи між ними ≥ 2 м).
            foreach (float z in new[] { -12.5f, -7f, 6.5f, 12f })
            foreach (float x in new[] { 13f, 14.6f })
            {
                F("desk", x, z, 0f);
                F("chairDesk", x, z - 0.75f, 0f);
                F("computerScreen", x - 0.2f, z + 0.1f, 0f, 0.77f);
            }
            // Ззаду — кабінетні столи (на одному — комп'ютер, див. BuildElectric).
            F("desk", 27f, -6f, 0f); F("chairDesk", 27f, -6.75f, 0f);
            F("desk", 28.5f, 2f, 0f); F("chairDesk", 28.5f, 1.25f, 0f);
            F("bookcaseClosed", 30.4f, -9f, -90f); F("bookcaseClosedWide", 30.4f, 6f, -90f);
            F("loungeSofa", 21f, -13.5f, 0f); F("tableCoffee", 21f, -12.2f, 0f);
            F("pottedPlant", 18.6f, -6.5f, 0f); F("pottedPlant", 18.6f, 6.5f, 0f);

            // Скляні перегородки: поверх закритий, але проглядається. Коридор x 20..24 від N-клітки до S-клітки,
            // ліворуч — open space (2 проходи), праворуч — кабінети. Вузькі місця (дроти + калюжі Ansul, Anchors F2/Pool_*):
            // поперечні перегородки біля обох кліток і прохід до кабінету з комп'ютером.
            float wallMinZ = TowerMinZ + Et * 0.5f, wallMaxZ = TowerMaxZ - Et * 0.5f;
            GlassPartition("OfficeWest", new Vector2(OfficeCorridorMinX, wallMinZ), new Vector2(OfficeCorridorMinX, wallMaxZ),
                (-5f - wallMinZ, 1.4f), (5f - wallMinZ, 1.4f));
            GlassPartition("OfficeEast", new Vector2(StairMinX, StairSMaxZ), new Vector2(StairMinX, StairNMinZ),
                (OfficeChokeBackZ - StairSMaxZ, OfficeChokeWidth), (5f - StairSMaxZ, 1.4f));
            foreach (float z in new[] { OfficeChokeZ, -OfficeChokeZ })
            {
                GlassPartition(z > 0f ? "OfficeChokeN" : "OfficeChokeS", new Vector2(OfficeCorridorMinX + It * 0.5f, z), new Vector2(StairMinX - It * 0.5f, z),
                    (OfficeChokeX - OfficeCorridorMinX - It * 0.5f, OfficeChokeWidth));
            }
        }

        // Розмітка 2-го поверху (скляні перегородки, вузькі місця — див. OfficePlan і Anchors F2/Wire_*, F2/Pool_*).
        const float OfficeCorridorMinX = 20f, OfficeChokeZ = 9.5f, OfficeChokeX = 23.35f, OfficeChokeWidth = 1.1f, OfficeChokeBackZ = -4f;

        /// <summary>
        /// Офісна скляна перегородка на всю висоту: суцільний цоколь 0.9 м і фриз над 2.5 м, між ними скло (з колайдером)
        /// панелями до 1.6 м з імпостами. <paramref name="gaps"/> — проходи без стулок: (центр від початку, ширина).
        /// </summary>
        void GlassPartition(string name, Vector2 from, Vector2 to, params (float center, float width)[] gaps)
        {
            const float sill = 0.9f, head = 2.5f, mullion = 0.1f, maxPane = 1.6f;
            float length = Vector2.Distance(from, to);
            var sorted = new List<(float center, float width)>(gaps);
            sorted.Sort((a, b) => a.center.CompareTo(b.center));
            var rects = new List<WallOpening>();
            var panes = new List<WallOpening>();
            float start = 0f;
            for (int i = 0; i <= sorted.Count; i++)
            {
                float end = i < sorted.Count ? sorted[i].center - sorted[i].width * 0.5f : length;
                float span = end - start - mullion;
                if (span > 0.3f)
                {
                    int n = Mathf.CeilToInt(span / (maxPane + mullion));
                    float pane = span / n - mullion;
                    for (int k = 0; k < n; k++)
                    {
                        var o = new WallOpening(start + mullion + k * (pane + mullion), pane, sill, head);
                        rects.Add(o);
                        panes.Add(o);
                    }
                }
                if (i < sorted.Count)
                {
                    rects.Add(new WallOpening(sorted[i].center - sorted[i].width * 0.5f, sorted[i].width, 0f, _config.DoorHeight));
                    start = sorted[i].center + sorted[i].width * 0.5f;
                }
            }
            Wall(_floorGroup, name, from, to, _floorY, WallHeight, It, _roomWall != null ? _roomWall : _wall, false, rects.ToArray());
            for (int i = 0; i < panes.Count; i++) PaneInOpening(_floorGroup, $"{name}_Glass_{i}", from, to, _floorY, panes[i], _glass);
        }

        /// <summary>
        /// Поверхи 3–5: коридор x 19..22 уздовж z, холи біля кліток (x 19..24, z ±11..±15), фасадні кімнати x 11..19
        /// (стіни z −10, −2.5, 2.5, 10) і дві задні кімнати x 22..31 (z −11..0, 0..11).
        /// 3 — R3A/R3B відкриті (обхід через балкон), 4 — двері кімнати з дошками для коопу без стулки,
        /// 5 — три кімнати з NPC без стулок (замкнені двері ставить модуль Building).
        /// </summary>
        void CorridorPlan(Transform g, float y, int floor)
        {
            // Фасадні кімнати (від z −15): двері в коридор / хол на стіні x = 19.
            // 0: −15..−10, 1: −10..−2.5 (R3A), 2: −2.5..2.5, 3: 2.5..10 (R3B), 4: 10..15.
            var frontDoorZ = new[] { -12.5f, -5.5f, 0f, 5.5f, 12.5f };
            var frontKinds = new OpeningKind[5];
            for (int i = 0; i < 5; i++) frontKinds[i] = OpeningKind.Door;
            var backKinds = new[] { OpeningKind.Door, OpeningKind.Door };
            if (floor == 3) { frontKinds[1] = OpeningKind.Gap; frontKinds[3] = OpeningKind.Gap; }
            if (floor == 4) frontKinds[1] = OpeningKind.Gap;                                    // кооп: дошки за «замкненими» дверима
            if (floor == 5) { frontKinds[1] = OpeningKind.Gap; frontKinds[3] = OpeningKind.Gap; backKinds[0] = OpeningKind.Gap; }

            var front = new Opening[5];
            for (int i = 0; i < 5; i++)
                front[i] = frontKinds[i] == OpeningKind.Gap ? Gap(frontDoorZ[i] - TowerMinZ) : Door(frontDoorZ[i] - TowerMinZ);
            Iw("CorridorWest", CorridorMinX, TowerMinZ, CorridorMinX, TowerMaxZ, front);
            Opening BackDoor(int i, float z) => backKinds[i] == OpeningKind.Gap ? Gap(z - StairSMaxZ) : Door(z - StairSMaxZ);
            Iw("CorridorEast", CorridorMaxX, StairSMaxZ, CorridorMaxX, StairNMinZ, BackDoor(0, -5.5f), BackDoor(1, 5.5f));
            // Стіни задніх кімнат з боку холів (продовження стін кліток) і між ними.
            Iw("BackRoomsNorth", CorridorMaxX, StairNMinZ, StairMinX, StairNMinZ);
            Iw("BackRoomsSouth", CorridorMaxX, StairSMaxZ, StairMinX, StairSMaxZ);
            Iw("BackDivider", CorridorMaxX, 0f, TowerMaxX, 0f);
            for (int i = 0; i < FrontRoomWalls.Length; i++)
                Iw($"FrontDivider{i}", TowerMinX, FrontRoomWalls[i], CorridorMinX, FrontRoomWalls[i]);

            float wallIn = TowerMinX + Et * 0.5f + 0.01f;
            L("CorridorS", 20.5f, -6f);
            L("CorridorN", 20.5f, 6f);
            L("HallS", 21.5f, -13f);
            L("HallN", 21.5f, 13f);
            L("Front0", 15f, -12.5f, CorridorMinX - It * 0.5f - 0.01f, -11f, Vector3.left);
            L("Front1", 15f, -6.25f, CorridorMinX - It * 0.5f - 0.01f, -4f, Vector3.left);
            L("Front2", 15f, 0f);
            L("Front3", 15f, 6.25f, CorridorMinX - It * 0.5f - 0.01f, 4f, Vector3.left);
            L("Front4", 15f, 12.5f);
            L("BackS", 26.5f, -5.5f, CorridorMaxX + It * 0.5f + 0.01f, -7f, Vector3.right);
            L("BackN", 26.5f, 5.5f, CorridorMaxX + It * 0.5f + 0.01f, 7f, Vector3.right);

            switch (floor)
            {
                case 3:
                    // Житлові кімнати: R3A — вітальня з дверима на балкон, R3B — спальня, задня північна — кімната NPC.
                    F("loungeSofa", 16.5f, -8.5f, -90f); F("tableCoffee", 15.2f, -8.5f, 0f);
                    F("televisionModern", 17.6f, -4f, -90f);
                    F("bedDouble", 16.8f, 8.2f, -90f); F("sideTable", 17.9f, 6.6f, 0f);
                    F("bedSingle", 13f, -13.2f, 90f); F("bookcaseClosed", 18.4f, 13.8f, -90f);
                    F("tableRound", 14.5f, 0f, 0f); F("chair", 13.6f, 0f, 90f);
                    F("bedSingle", 29.6f, 9f, 180f); F("loungeChair", 25f, 2f, 30f); F("bookcaseOpen", 30.4f, 3f, -90f);
                    F("kitchenCabinet", 30.4f, -9f, -90f); F("kitchenStove", 30.4f, -8.14f, -90f); F("tableRound", 26.5f, -5f, 0f);
                    break;
                case 4:
                    // Північна фасадна — склад дощок (дошки кладе Building), південна фасадна — кімната з дошками для коопу.
                    F("cardboardBoxClosed", 13f, 8.8f, 10f); F("cardboardBoxOpen", 12.2f, 3.4f, 0f);
                    F("bookcaseOpen", 18.4f, -8.8f, -90f);
                    F("bedSingle", 29.6f, 9f, 180f); F("desk", 28f, 1.2f, 0f); F("chairDesk", 28f, 1.95f, 180f);
                    F("loungeSofa", 26.5f, -9.6f, 0f); F("tableCoffee", 26.5f, -8.3f, 0f);
                    F("bedDouble", 13.2f, -13f, 90f); F("bedDouble", 13.2f, 13f, 90f);
                    F("tableRound", 14.5f, 0f, 0f);
                    break;
                case 5:
                    // Три кімнати з NPC (Door_0..2), решта — звичайні.
                    F("bedDouble", 13.2f, -7.5f, 90f); F("sideTable", 12f, -4.4f, 0f);
                    F("bedSingle", 13f, 8f, 90f); F("desk", 17f, 4.2f, 0f); F("chairDesk", 17f, 4.95f, 180f);
                    F("loungeSofa", 26.5f, -9.6f, 0f); F("tableCoffee", 26.5f, -8.3f, 0f); F("bookcaseClosed", 30.4f, -3f, -90f);
                    F("bedDouble", 29f, 8.5f, 180f); F("bedSingle", 13f, -13.2f, 90f); F("bedSingle", 13f, 13.2f, 90f);
                    F("tableRound", 14.5f, 0f, 0f);
                    break;
            }
            F("pottedPlant", 23.4f, -14.3f, 0f); F("pottedPlant", 23.4f, 14.3f, 0f);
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
