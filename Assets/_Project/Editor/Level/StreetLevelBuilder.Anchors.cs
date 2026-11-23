using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Якорі механік (<c>Level/Anchors/…</c>) і маркери груп вогню (<c>Level/FireGroups/…</c>, діти Min/Max).
    /// Якір — порожній Transform: позиція + forward (напрям «обличчям», «у кімнату» тощо). Модулі фіч
    /// (Intro, Building, Rescue, Mission, Fire) знаходять їх за шляхом у своїх <see cref="LevelBuildStepAttribute"/>-кроках.
    /// Координати — з плану <c>StreetLevelBuilder.Tower.cs</c>.
    /// </summary>
    public sealed partial class StreetLevelBuilder
    {
        public const string AnchorsName = "Anchors";
        public const string FireGroupsName = "FireGroups";

        // Провулок: опора з дротом, кінець дроту (у синьому вогні), купка піску й відро.
        static readonly Vector3 AlleyPolePosition = new(35.5f, 0f, -6.5f);
        static readonly Vector3 AlleyWireEndPosition = new(33f, 0f, -4.5f);
        static readonly Vector3 AlleySandPosition = new(36.6f, 0f, -11.6f);
        static readonly Vector3 AlleyBucketPosition = new(34.4f, 0f, -13.6f);

        Transform _anchors;

        void BuildAnchors()
        {
            _anchors = Group(AnchorsName);
            float h = _config.FloorHeight, wall = WallHeight;
            int roof = _config.FloorCount + 1;
            float Y(int floor) => FloorBase(floor);

            // ---------- Вступ ----------
            A("MissileImpact", new Vector3(TowerMinX, 1.8f, 0f), Vector3.left);
            A("Crater", new Vector3(8f, 0f, 0f), Vector3.left);
            // Натовп гуляє тротуарами (x −11..−7 і 7..11) у межах Min/Max; тікає до Flee_*; вибігає з будинку дверима z 9.
            A("Crowd/Min", new Vector3(-SidewalkOuter, 0f, -28f), Vector3.forward);
            A("Crowd/Max", new Vector3(SidewalkOuter, 0f, 28f), Vector3.forward);
            A("Crowd/Flee_0", new Vector3(-9f, 0f, -30f), Vector3.back);
            A("Crowd/Flee_1", new Vector3(-9f, 0f, 30f), Vector3.forward);
            A("Crowd/Flee_2", new Vector3(9f, 0f, -30f), Vector3.back);
            A("Crowd/Flee_3", new Vector3(9f, 0f, 30f), Vector3.forward);
            A("Crowd/BuildingExit", new Vector3(TowerMinX - 0.6f, 0f, 9f), Vector3.left);

            // ---------- Поверхи: прибуття, вихід униз, об'єм ----------
            // Arrive — майданчик клітки прибуття (обличчям у поверх, −x); Leave — проріз клітки, якою спускаються (обличчям у клітку, +x).
            // Поверх 1: прибуття/вихід — пролом.
            A("Floor1/Arrive", new Vector3(12.5f, 0f, 0f), Vector3.right);
            A("Floor1/Leave", new Vector3(12.5f, 0f, 0f), Vector3.left);
            for (int floor = 2; floor <= roof; floor++)
            {
                var side = ArrivalSide(floor);
                float doorZ = StairDoorZ(side);
                A($"Floor{floor}/Arrive", new Vector3(25f, Y(floor), side == StairSide.North ? 12f : -12f), Vector3.left);
                A($"Floor{floor}/Leave", new Vector3(StairMinX - 0.6f, Y(floor), doorZ), Vector3.right);
            }
            for (int floor = 1; floor <= _config.FloorCount; floor++)
            {
                float minX = floor == BalconyFloor ? BalconyMinX : TowerMinX;
                A($"Floor{floor}/Bounds/Min", new Vector3(minX, Y(floor) - 0.1f, TowerMinZ), Vector3.forward);
                A($"Floor{floor}/Bounds/Max", new Vector3(TowerMaxX, Y(floor) + h - 0.1f, TowerMaxZ), Vector3.forward);
            }
            A($"Floor{roof}/Bounds/Min", new Vector3(TowerMinX, Y(roof) - 0.1f, TowerMinZ), Vector3.forward);
            A($"Floor{roof}/Bounds/Max", new Vector3(TowerMaxX, Y(roof) + 6f, TowerMaxZ), Vector3.forward);

            // ---------- Поверх 2: Ansul, спринклери, дроти з пролому ----------
            float y2 = Y(2);
            // Ansul — на сходах: стіна клітки біля дверей, з боку майданчика (видно, щойно піднявся).
            A("F2/Ansul", new Vector3(StairMinX + It * 0.5f + 0.02f, y2 + 1.3f, 12.2f), Vector3.right);
            A("F2/Sprinklers/Min", new Vector3(TowerMinX + 0.3f, y2, TowerMinZ + 0.3f), Vector3.forward);
            A("F2/Sprinklers/Max", new Vector3(TowerMaxX - 0.3f, y2 + wall, TowerMaxZ - 0.3f), Vector3.forward);
            // Вузькі місця 2-го поверху: обірваний дріт від коробки на стіні клітки, після Ansul — калюжа під струмом.
            // Pool_i — прямокутник калюжі (Min/Max; пляма — еліпс, вписаний з запасом), дріт i у ній.
            float wallX = StairMinX - It * 0.5f - 0.02f;
            Wire("F2/Wire_0", new Vector3(StairMinX - 0.3f, y2, 11.4f), new Vector3(OfficeChokeX - 0.05f, y2, OfficeChokeZ - 1.1f));
            Pool("F2/Pool_0", new Vector3(21.2f, y2, OfficeChokeZ - 1.7f), new Vector3(wallX, y2, OfficeChokeZ + 1.7f));
            Wire("F2/Wire_1", new Vector3(StairMinX - 0.3f, y2, -11.4f), new Vector3(OfficeChokeX - 0.05f, y2, -OfficeChokeZ + 1.1f));
            Pool("F2/Pool_1", new Vector3(21.2f, y2, -OfficeChokeZ - 1.7f), new Vector3(wallX, y2, -OfficeChokeZ + 1.7f));
            Wire("F2/Wire_2", new Vector3(27.5f, y2, StairSMaxZ + 0.3f), new Vector3(StairMinX - 0.4f, y2, OfficeChokeBackZ));
            Pool("F2/Pool_2", new Vector3(22.3f, y2, OfficeChokeBackZ - 1.6f), new Vector3(26f, y2, OfficeChokeBackZ + 1.6f));

            // ---------- Провулок ----------
            float back = TowerMaxX + Et * 0.5f;
            A("Alley/Panel", new Vector3(back + 0.09f, 1.5f, AlleyPanelZ), Vector3.right);
            A("Alley/BlueFire/Min", new Vector3(31.4f, 0f, -9.5f), Vector3.forward);
            A("Alley/BlueFire/Max", new Vector3(37.5f, 0f, 1.5f), Vector3.forward);
            Wire("Alley/Wire", AlleyPolePosition + new Vector3(0f, 5.6f, 0f), AlleyWireEndPosition);
            A("Alley/Sand", AlleySandPosition, Vector3.left);
            A("Alley/Bucket", AlleyBucketPosition, Vector3.left);

            // ---------- Поверх 3: завал, балка, обвал, вогонь на балконі ----------
            float y3 = Y(3);
            A("F3/Rubble/Min", new Vector3(CorridorMinX + 0.1f, y3, HoleMinZ), Vector3.forward);
            A("F3/Rubble/Max", new Vector3(CorridorMaxX - 0.1f, y3 + wall, HoleMaxZ), Vector3.forward);
            // Балка поперек коридору під стелею, над завалом (forward — уздовж балки).
            A("F3/Beam", new Vector3((CorridorMinX + CorridorMaxX) * 0.5f, y3 + wall - 0.4f, 0f), Vector3.right);
            // Стеля обвалюється, коли гравець іде коридором від S-клітки до завалу.
            A("F3/CollapseTrigger/Min", new Vector3(CorridorMinX, y3, -9f), Vector3.forward);
            A("F3/CollapseTrigger/Max", new Vector3(CorridorMaxX, y3 + wall, -4f), Vector3.forward);
            A("F3/BalconyFire/Min", new Vector3(BalconyMinX + 0.1f, y3, -2f), Vector3.forward);
            A("F3/BalconyFire/Max", new Vector3(TowerMinX - Et * 0.5f - 0.05f, y3, 2f), Vector3.forward);

            // ---------- Поверх 4: дірка, дошки, кооп ----------
            float y4 = Y(4);
            A("F4/Hole/Min", new Vector3(CorridorMinX, y4, HoleMinZ), Vector3.forward);
            A("F4/Hole/Max", new Vector3(CorridorMaxX, y4, HoleMaxZ), Vector3.forward);
            A("F4/Planks", new Vector3(14.5f, y4, 6.5f), Vector3.back);                 // фасадна кімната 2.5..10 (до дірки)
            A("F4/CoopBeam", new Vector3(CorridorMinX + 0.35f, y4, 0f), Vector3.back);   // вузька балка через дірку, з півночі на південь
            A("F4/CoopDoor", new Vector3(CorridorMinX, y4, -5.5f), Vector3.left);       // проріз кімнати −10..−2.5 (за діркою)
            A("F4/CoopPlanks", new Vector3(14.5f, y4, -6.5f), Vector3.forward);

            // ---------- Поверх 5: двері кімнат з NPC (прорізи без стулок) ----------
            float y5 = Y(5);
            A("F5/Door_0", new Vector3(CorridorMinX, y5, -5.5f), Vector3.left);
            A("F5/Door_1", new Vector3(CorridorMinX, y5, 5.5f), Vector3.left);
            A("F5/Door_2", new Vector3(CorridorMaxX, y5, -5.5f), Vector3.right);

            // ---------- NPC (+ Window — центр вікна кімнати, куди викидати) ----------
            float winY = _config.WindowSill + _config.WindowHeight * 0.5f;
            Npc("Npc/F3_0", new Vector3(27f, y3, 5f), new Vector3(TowerMaxX, y3 + winY, FrontWindowZ(8)));
            Npc("Npc/F4_0", new Vector3(27f, y4, 5f), new Vector3(TowerMaxX, y4 + winY, FrontWindowZ(8)));
            Npc("Npc/F5_0", new Vector3(14f, y5, -6f), new Vector3(TowerMinX, y5 + winY, FrontWindowZ(3)));
            Npc("Npc/F5_1", new Vector3(14f, y5, 6f), new Vector3(TowerMinX, y5 + winY, FrontWindowZ(8)));
            Npc("Npc/F5_2", new Vector3(27f, y5, -5.5f), new Vector3(TowerMaxX, y5 + winY, FrontWindowZ(3)));

            // ---------- Дах: коти в кільці вогню (південно-західний кут) ----------
            float yr = Y(roof);
            A("Roof/Cat_0", new Vector3(14f, yr, -11.5f), Vector3.right);
            A("Roof/Cat_1", new Vector3(14.6f, yr, -10f), Vector3.right);
            A("Roof/FireRing/Min", new Vector3(12f, yr, -13.8f), Vector3.forward);
            A("Roof/FireRing/Max", new Vector3(16.8f, yr, -7.8f), Vector3.forward);

            // ---------- Аптечки (поверхи 2–5, у холах біля кліток) ----------
            A("Medkit_0", new Vector3(19.6f, y2, 13.8f), Vector3.left);
            A("Medkit_1", new Vector3(21.5f, y3, -14.2f), Vector3.left);
            A("Medkit_2", new Vector3(21.5f, y3, 14.2f), Vector3.left);
            A("Medkit_3", new Vector3(21.5f, y4, 14.2f), Vector3.left);
            A("Medkit_4", new Vector3(21.5f, y4, -14.2f), Vector3.left);
            A("Medkit_5", new Vector3(21.5f, y5, -14.2f), Vector3.left);

            // ---------- Гідранти (самі гідранти — HoseConnectors) ----------
            A("Hydrant_0", new Vector3(RoadHalf + 0.9f, 0f, -16f), Vector3.left);
            A("Hydrant_1", new Vector3(AlleyMaxX - 0.5f, 0f, -14f), Vector3.left);

            BuildFireGroups();
        }

        /// <summary>
        /// Групи вогню: прямокутники клітинок (Min/Max на підлозі). Поверхи 1–2 — увесь поверх (8 груп),
        /// 3 — балкон і вхід на балкон з R3A, 4–5 — по 2 малих, дах — кільце навколо кота, провулок — синій (електричний).
        /// </summary>
        void BuildFireGroups()
        {
            var root = Group(FireGroupsName);
            void G(string name, int floor, float minX, float minZ, float maxX, float maxZ)
            {
                float y = FloorBase(floor);
                var g = new GameObject(name).transform;
                g.SetParent(root, false);
                g.position = new Vector3((minX + maxX) * 0.5f, y, (minZ + maxZ) * 0.5f);
                Point(g, "Min", new Vector3(minX, y, minZ), Vector3.forward);
                Point(g, "Max", new Vector3(maxX, y, maxZ), Vector3.forward);
            }

            // Поверх 1: зал — 3 смуги по x × 3 по z, кут N-клітки виключено (задня смуга — 2 групи).
            float[][] xBands = { new[] { 11.5f, 17f }, new[] { 17.5f, 23.5f } };
            float[][] zBands = { new[] { -14.5f, -5.5f }, new[] { -4.5f, 4.5f }, new[] { 5.5f, 14.5f } };
            int n = 0;
            foreach (var xb in xBands)
            foreach (var zb in zBands)
                G($"F1_G{n++}", 1, xb[0], zb[0], xb[1], zb[1]);
            G($"F1_G{n++}", 1, 24.5f, -14.5f, 30.5f, -5.5f);
            G($"F1_G{n}", 1, 24.5f, -4.5f, 30.5f, 10.5f);

            // Поверх 2: те саме, задня смуга між клітками (z −10.5..10.5) — 2 групи.
            n = 0;
            foreach (var xb in xBands)
            foreach (var zb in zBands)
                G($"F2_G{n++}", 2, xb[0], zb[0], xb[1], zb[1]);
            G($"F2_G{n++}", 2, 24.5f, -10.5f, 30.5f, -0.5f);
            G($"F2_G{n}", 2, 24.5f, 0.5f, 30.5f, 10.5f);

            // Поверх 3: прохід на балкон — сам балкон посередині і вхід з R3A.
            G("F3_G0", 3, BalconyMinX + 0.1f, -2f, TowerMinX - Et * 0.5f - 0.05f, 2f);
            G("F3_G1", 3, 11.5f, -7.5f, 13f, -5f);
            // Поверх 4: задня південна кімната й південний кінець коридору (за діркою).
            G("F4_G0", 4, 25f, -9f, 30f, -3f);
            G("F4_G1", 4, CorridorMinX + 0.5f, -9f, CorridorMaxX - 0.5f, -6f);
            // Поверх 5: північна фасадна кімната й північний кінець коридору.
            G("F5_G0", 5, 12f, 11f, 17f, 14f);
            G("F5_G1", 5, CorridorMinX + 0.5f, 6f, CorridorMaxX - 0.5f, 9f);
            // Більше вогню на 3–5: кімнати й відрізки коридору (майданчики сходів і двері кліток — вільні,
            // середина коридору 4-го — дірка над завалом).
            G("F3_G2", 3, 12f, 3f, 18f, 9.5f);
            G("F3_G3", 3, CorridorMinX + 0.5f, 5f, CorridorMaxX - 0.5f, 9f);
            G("F3_G4", 3, 25f, 1f, 30f, 9f);
            G("F3_G5", 3, 25f, -9f, 30f, -2f);
            G("F4_G2", 4, 12f, 3f, 18f, 9.5f);
            G("F4_G3", 4, 12f, -9.5f, 18f, -3f);
            G("F4_G4", 4, CorridorMinX + 0.5f, 4f, CorridorMaxX - 0.5f, 8f);
            G("F4_G5", 4, 25f, 2f, 30f, 9f);
            G("F5_G2", 5, 12f, -9.5f, 18f, -3f);
            G("F5_G3", 5, CorridorMinX + 0.5f, -9f, CorridorMaxX - 0.5f, -5f);
            G("F5_G4", 5, 25f, -9f, 30f, -2f);
            G("F5_G5", 5, 25f, 2f, 30f, 9f);
            G("F5_G6", 5, 12f, -2f, 18f, 2f);
            // Дах: кільце навколо котів (прямокутник; самі коти в середині — модуль Mission лишає їх у центрі).
            G("Roof_G0", _config.FloorCount + 1, 12f, -13.8f, 16.8f, -7.8f);
            // Провулок: синій електричний вогонь на всю ширину перед рубильником.
            G("Alley_Blue", 1, 31.4f, -9.5f, 37.5f, 1.5f);
        }

        Transform A(string path, Vector3 position, Vector3 forward)
        {
            var parent = _anchors;
            var parts = path.Split('/');
            for (int i = 0; i < parts.Length - 1; i++)
            {
                var child = parent.Find(parts[i]);
                if (child == null)
                {
                    child = new GameObject(parts[i]).transform;
                    child.SetParent(parent, false);
                }
                parent = child;
            }
            return Point(parent, parts[^1], position, forward);
        }

        static Transform Point(Transform parent, string name, Vector3 position, Vector3 forward)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
            return t;
        }

        /// <summary>Дріт: якір з дітьми A (джерело / край пролому) і B (кінець на підлозі).</summary>
        void Pool(string path, Vector3 min, Vector3 max)
        {
            var root = A(path, (min + max) * 0.5f, Vector3.forward);
            Point(root, "Min", min, Vector3.forward);
            Point(root, "Max", max, Vector3.forward);
        }

        void Wire(string path, Vector3 a, Vector3 b)
        {
            var root = A(path, (a + b) * 0.5f, b - a);
            Point(root, "A", a, b - a);
            Point(root, "B", b, b - a);
        }

        /// <summary>NPC: якір обличчям до дверей кімнати, дитина Window — центр вікна (forward — назовні).</summary>
        void Npc(string path, Vector3 position, Vector3 window)
        {
            var outward = window.x <= TowerMinX + 0.01f ? Vector3.left : Vector3.right;
            var root = A(path, position, -outward);
            Point(root, "Window", window, outward);
        }
    }
}
