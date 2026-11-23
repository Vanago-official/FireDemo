using System.Collections.Generic;
using FireDemo.Axe;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Рваний пролом від ракети: фасад (x = 11) поверхів <see cref="BreachBottomFloor"/>..<see cref="BreachTopFloor"/>,
    /// z <see cref="BreachMinZ"/>..<see cref="BreachMaxZ"/>. Стіна в зоні на кожному поверсі розколота радіальними тріщинами
    /// від точки удару (<see cref="FractureMath.Radial"/>). Відвалюється все всередині «арки» (знизу на всю ширину,
    /// зверху — заокруглено до 2-го поверху) з шумом по краю, тож дірка велика, на два поверхи й рвана:
    /// <list type="bullet">
    /// <item>Chunk_* — падають: in-scene мережеві тіла (кінематичні до вибуху; кидає <c>FacadeBreach</c>);</item>
    /// <item>Dust_* — дрібні уламки в зоні падіння: зникають у пилу (ховає <c>FacadeBreach</c>), без колайдера;</item>
    /// <item>Wall_* — лишаються стіною (статичні, з колайдером; дрібні — без).</item>
    /// </list>
    /// Вікна, що опинились у зоні (вітрини, підйомне вікно), б'є хвиля, а їхні рами ховаються разом зі стіною.
    /// Меші — в одному ассеті.
    /// </summary>
    public sealed partial class StreetLevelBuilder
    {
        /// <summary>Група шматків фасаду поверху вибуху (шлях від кореня Level) — нижній поверх пролому.</summary>
        public static string BlastBreachPathFor(StreetConfig c) => $"Tower/Floor{BreachBottomFloor}/{BlastBreachName}";

        /// <summary>Групи шматків фасаду всіх поверхів пролому (шляхи від кореня Level).</summary>
        public static string[] BlastBreachPaths()
        {
            var paths = new string[BreachTopFloor - BreachBottomFloor + 1];
            for (int f = BreachBottomFloor; f <= BreachTopFloor; f++) paths[f - BreachBottomFloor] = $"Tower/Floor{f}/{BlastBreachName}";
            return paths;
        }

        /// <summary>Префікс дрібних уламків, що зникають у пилу при вибуху.</summary>
        public const string BreachDustPrefix = "Dust_";

        const string BlastBreachName = "BlastBreach";
        const string BreachMeshesPath = "Assets/_Project/Art/Level/FacadeChunks.asset";
        const float ConcreteDensity = 2200f, ChunkMinMass = 6f, ChunkMaxMass = 22f;
        /// <summary>Шматок менший за це (м²) — дрібниця: без колайдера, у зоні падіння — пил.</summary>
        const float BreachDustArea = 0.3f;
        /// <summary>Скільки найбільших шматків на поверх стають мережевими тілами (решта — пил).</summary>
        const int BreachMaxChunksPerFloor = 22;
        /// <summary>Пролом знизу (на висоту <see cref="BreachArchStart"/> від землі) — на всю ширину, далі — арка.</summary>
        const float BreachArchStart = 1.4f;
        /// <summary>Наскільки арка не доходить до стелі 2-го поверху, м.</summary>
        const float BreachTopMargin = 0.6f;
        /// <summary>Наскільки пролом вужчий за зону з кожного боку, м (решта — рваний край стіни).</summary>
        const float BreachSideMargin = 0.7f;
        /// <summary>Шум краю пролому (частка радіуса арки).</summary>
        const float BreachEdgeNoise = 0.14f;

        // Шматки пролому, накопичені по поверхах (меші зберігаються разом в останньому).
        readonly List<Mesh> _breachMeshes = new();

        /// <summary>
        /// «Відстань» точки фасаду (z, y світу) від центру пролому в частках арки: менше 1 — усередині (падає).
        /// Чиста геометрія (шум — з <paramref name="noise"/>).
        /// </summary>
        public static float BreachArchDistance(float z, float y, float floorHeight, float noise)
        {
            float center = (BreachMinZ + BreachMaxZ) * 0.5f;
            float half = (BreachMaxZ - BreachMinZ) * 0.5f - BreachSideMargin;
            float top = (BreachTopFloor - BreachBottomFloor + 1) * floorHeight + (BreachBottomFloor - 1) * floorHeight - BreachTopMargin;
            float nz = (z - center) / Mathf.Max(0.1f, half);
            float ny = Mathf.Max(0f, y - BreachArchStart) / Mathf.Max(0.1f, top - BreachArchStart);
            float angle = Mathf.Atan2(ny, nz);
            float edge = BreachEdgeNoise * (Mathf.Sin(angle * 7f + 1.3f) * 0.6f + Mathf.Sin(angle * 13f + 0.4f) * 0.4f);
            return Mathf.Sqrt(nz * nz + ny * ny) + edge + noise;
        }

        /// <summary>Шматки зони пролому на поверсі <paramref name="floor"/> (падають, пил, лишаються).</summary>
        void BuildBlastBreach(Transform floorGroup, int floor)
        {
            var old = floorGroup.Find(BlastBreachName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var group = new GameObject(BlastBreachName).transform;
            group.SetParent(floorGroup, false);
            if (floor == BreachBottomFloor) _breachMeshes.Clear();

            float y = FloorBase(floor);
            float fh = _config.FloorHeight;
            // Зона в координатах стіни «Front» (u — від z = TowerMinZ, v — від підлоги поверху).
            var zone = new Rect(BreachMinZ - TowerMinZ, 0f, BreachMaxZ - BreachMinZ, fh);
            // Точка удару — центр пролому на висоті влучання (на 2-му поверсі — знизу зони: тріщини йдуть угору).
            float impactWorldY = BlastSequenceImpactY;
            var impact = new Vector2(zone.center.x, Mathf.Clamp(impactWorldY - y, 0.05f, fh - 0.05f));

            var random = new System.Random(31 * floor + 7);
            var polygons = new List<Vector2[]>();
            // Вище 1-го поверху в зоні є вікна маски — дрібніша сітка, щоб між вікнами лишались шматки.
            if (floor > BreachBottomFloor) FractureMath.Radial(zone.size, impact - zone.center, 26, 7, random, polygons);
            else FractureMath.Radial(zone.size, impact - zone.center, 15, 5, random, polygons);

            // Вікна, що потрапили в зону (їх б'є хвиля, рами ховаються) — у шматки під них не кладемо стіну.
            var windowRects = new List<Rect>();
            foreach (Transform child in floorGroup)
            {
                if (!child.name.StartsWith("Window_Front_")) continue;
                var bounds = new Bounds(child.position, Vector3.zero);
                foreach (var r in child.GetComponentsInChildren<Renderer>(true)) bounds.Encapsulate(r.bounds);
                if (bounds.center.z < BreachMinZ || bounds.center.z > BreachMaxZ) continue;
                windowRects.Add(Rect.MinMaxRect(bounds.min.z - TowerMinZ, bounds.min.y - y, bounds.max.z - TowerMinZ, bounds.max.y - y));
                // Дзеркальне вікно маски (BuildBreachCover) на 1-му поверсі — теж отвір.
                if (floor == BreachBottomFloor && child.name.EndsWith($"_{BlastWindowIndex}") && Mathf.Abs(bounds.center.z) > bounds.size.z * 0.5f + 0.15f)
                    windowRects.Add(Rect.MinMaxRect(-bounds.max.z - TowerMinZ, bounds.min.y - y, -bounds.min.z - TowerMinZ, bounds.max.y - y));
            }
            // Вікна маски на поверхах пролому вище 1-го: у стіні під ними — отвори.
            if (floor > BreachBottomFloor)
            {
                for (int i = 0; i < 12; i++)
                {
                    if (!InBreach(i) || IsBalconyDoor(floor, i)) continue;
                    float z0 = FrontWindowZ(i) - _config.WindowWidth * 0.5f - TowerMinZ;
                    windowRects.Add(new Rect(z0, _config.WindowSill, _config.WindowWidth, _config.WindowHeight));
                }
            }

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            // Локальні осі шматка: x — уздовж фасаду (+z світу), y — угору, z — назовні (−x світу).
            var rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
            var falling = new List<(Vector2[] poly, float area)>();
            int dust = 0, staying = 0, chunks = 0;
            foreach (var local in polygons)
            {
                var polygon = new Vector2[local.Length];
                for (int i = 0; i < local.Length; i++) polygon[i] = local[i] + zone.center;
                var centroid = FractureMath.Centroid(polygon);
                // Шматок, що хоч трохи заходить у вікно, не кладемо: інакше він затуляє скло рваним краєм
                // (щілини навколо вікна ззовні закриває маска фасаду).
                bool inWindow = false;
                foreach (var w in windowRects) inWindow |= w.Contains(centroid) || Overlaps(polygon, w);
                if (inWindow) continue;
                float area = Mathf.Abs(FractureMath.Area(polygon));
                float jitter = ((float)random.NextDouble() - 0.5f) * 0.2f;
                float d = BreachArchDistance(TowerMinZ + centroid.x, y + centroid.y, fh, jitter);
                if (d < 1f)
                {
                    falling.Add((polygon, area));
                    continue;
                }
                var mesh = PieceMesh(polygon, vertices, normals, triangles, out var position, y);
                StaticPiece(group, $"Wall_{staying++}", mesh, position, rotation, _exterior, collider: area >= 0.03f);
            }

            // Найбільші шматки — тіла, решта — пил (мережевих тіл — десятки, не сотні).
            falling.Sort((a, b) => b.area.CompareTo(a.area));
            foreach (var (polygon, area) in falling)
            {
                var mesh = PieceMesh(polygon, vertices, normals, triangles, out var position, y);
                if (area >= BreachDustArea && chunks < BreachMaxChunksPerFloor)
                    Chunk(group, $"Chunk_{chunks++}", mesh, position, rotation, area * Et, _exterior);
                else
                    StaticPiece(group, $"{BreachDustPrefix}{dust++}", mesh, position, rotation, _exterior, collider: false);
            }

            if (floor == BreachTopFloor) SaveMeshes(_breachMeshes);
            Debug.Log($"[Setup] Blast breach floor {floor}: {chunks} falling, {dust} dust, {staying} staying pieces");
        }

        /// <summary>Чи перетинається опуклий багатокутник із прямокутником (трохи зменшеним, щоб не чіпляти дотики).</summary>
        static bool Overlaps(Vector2[] polygon, Rect rect)
        {
            var r = Rect.MinMaxRect(rect.xMin + 0.03f, rect.yMin + 0.03f, rect.xMax - 0.03f, rect.yMax - 0.03f);
            var min = polygon[0];
            var max = polygon[0];
            foreach (var v in polygon)
            {
                if (r.Contains(v)) return true;
                min = Vector2.Min(min, v);
                max = Vector2.Max(max, v);
            }
            if (max.x <= r.xMin || min.x >= r.xMax || max.y <= r.yMin || min.y >= r.yMax) return false;
            // Кут прямокутника всередині багатокутника.
            foreach (var c in new[] { r.min, r.max, new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMin) })
                if (InsidePolygon(polygon, c)) return true;
            // Ребро багатокутника перетинає сторону прямокутника.
            var corners = new[] { r.min, new Vector2(r.xMax, r.yMin), r.max, new Vector2(r.xMin, r.yMax) };
            for (int i = 0; i < polygon.Length; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Length];
                for (int k = 0; k < 4; k++)
                    if (SegmentsCross(a, b, corners[k], corners[(k + 1) % 4])) return true;
            }
            return false;
        }

        static bool InsidePolygon(Vector2[] polygon, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                var a = polygon[i];
                var b = polygon[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        static bool SegmentsCross(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float Cross(Vector2 o, Vector2 u, Vector2 v) => (u.x - o.x) * (v.y - o.y) - (u.y - o.y) * (v.x - o.x);
            float d1 = Cross(c, d, a), d2 = Cross(c, d, b), d3 = Cross(a, b, c), d4 = Cross(a, b, d);
            return d1 * d2 < 0f && d3 * d4 < 0f;
        }

        /// <summary>Група «цілого фасаду» над проломом (шлях від кореня Level): ховається у мить вибуху.</summary>
        public const string BreachCoverPath = "Tower/" + BreachCoverName;
        const string BreachCoverName = "BreachCover";

        /// <summary>
        /// «Цілий фасад» над зоною пролому до вибуху: тонка стіна з тією ж текстурою (UV у метрах, як у злитих стін),
        /// вікна 2-го поверху (копії вигляду вікон 3-го), друге підйомне вікно на 1-му, підвіконня, перемички й середини
        /// карнизів. Лише рендерери, нестатичні (не зливаються) — їх ховає <c>FacadeBreach</c>. Шматки пролому — за нею.
        /// </summary>
        void BuildBreachCover(Transform tower)
        {
            var old = tower.Find(BreachCoverName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var cover = new GameObject(BreachCoverName).transform;
            cover.SetParent(tower, false);
            var wall = new GameObject("Wall").transform;
            wall.SetParent(cover, false);

            float fh = _config.FloorHeight;
            float face = TowerMinX - Et * 0.5f;
            const float skin = 0.02f;
            float wallX = face - skin * 0.5f;

            // Отвори «вікон» у стіні маски: (поверх, z-центр, низ, верх, ширина).
            var holes = new List<(int floor, float z, float bottom, float top, float width)>();

            // 1-й поверх: справжнє підйомне вікно пролому + його копія поруч (симетрично).
            var blastWindow = tower.Find($"Floor{BreachBottomFloor}/Window_Front_{BreachBottomFloor}_{BlastWindowIndex}");
            if (blastWindow != null)
            {
                var b = VisualBounds(blastWindow);
                holes.Add((BreachBottomFloor, b.center.z, b.min.y, b.max.y, b.size.z));
                float mirrorZ = -b.center.z;
                if (Mathf.Abs(mirrorZ - b.center.z) > b.size.z + 0.3f)
                {
                    CopyVisual(blastWindow, cover, new Vector3(0f, 0f, mirrorZ - b.center.z));
                    holes.Add((BreachBottomFloor, mirrorZ, b.min.y, b.max.y, b.size.z));
                }
            }

            // 2-й поверх (і вище в зоні пролому): вікна як на поверсі над проломом.
            for (int floor = BreachBottomFloor + 1; floor <= BreachTopFloor; floor++)
            {
                float y = FloorBase(floor);
                float sill = y + _config.WindowSill, head = sill + _config.WindowHeight;
                for (int i = 0; i < 12; i++)
                {
                    if (!InBreach(i) || IsBalconyDoor(floor, i)) continue;
                    float z = FrontWindowZ(i);
                    var template = tower.Find($"Floor{BreachTopFloor + 1}/Window_Front_{BreachTopFloor + 1}_{i}");
                    if (template != null) CopyVisual(template, cover, Vector3.down * ((BreachTopFloor + 1 - floor) * fh));
                    holes.Add((floor, z, sill, head, _config.WindowWidth));
                    Box(cover, "Sill", new Vector3(face - 0.12f, sill - 0.04f, z), new Vector3(0.24f, 0.08f, _config.WindowWidth + 0.3f), _windowTrim, collider: false);
                    Box(cover, "Lintel", new Vector3(face - 0.05f, head + 0.08f, z), new Vector3(0.1f, 0.16f, _config.WindowWidth + 0.2f), _windowTrim, collider: false);
                }
                // Середина міжповерхового карниза над проломом.
                Box(cover, "Cornice", new Vector3(face - 0.12f, y, (BreachMinZ + BreachMaxZ) * 0.5f), new Vector3(0.24f, 0.22f, BreachMaxZ - BreachMinZ), _cornice, collider: false);
            }
            // Середини цоколя і поясу вітрин.
            float mid = (BreachMinZ + BreachMaxZ) * 0.5f, span = BreachMaxZ - BreachMinZ;
            Box(cover, "Plinth", new Vector3(face - 0.05f, 0.2f, mid), new Vector3(0.1f, 0.4f, span), _dark, collider: false);
            Box(cover, "StoreBand", new Vector3(face - 0.08f, 3.25f, mid), new Vector3(0.16f, 0.7f, span), _cornice, collider: false);

            // Стіна маски: на кожному поверсі — смуги під/над вікнами і простінки між ними.
            for (int floor = BreachBottomFloor; floor <= BreachTopFloor; floor++)
            {
                float y0 = FloorBase(floor), y1 = y0 + fh;
                var row = holes.FindAll(h => h.floor == floor);
                row.Sort((a, b) => a.z.CompareTo(b.z));
                if (row.Count == 0)
                {
                    WallPiece(wall, wallX, skin, BreachMinZ, BreachMaxZ, y0, y1);
                    continue;
                }
                float bottom = float.MaxValue, top = float.MinValue;
                foreach (var h in row)
                {
                    bottom = Mathf.Min(bottom, h.bottom);
                    top = Mathf.Max(top, h.top);
                }
                WallPiece(wall, wallX, skin, BreachMinZ, BreachMaxZ, y0, bottom);
                WallPiece(wall, wallX, skin, BreachMinZ, BreachMaxZ, top, y1);
                float z = BreachMinZ;
                foreach (var h in row)
                {
                    WallPiece(wall, wallX, skin, z, h.z - h.width * 0.5f, bottom, top);
                    z = h.z + h.width * 0.5f;
                }
                WallPiece(wall, wallX, skin, z, BreachMaxZ, bottom, top);
            }
            CombineStatic(wall);

            // Маска ховається у мить вибуху — не статична, без колайдерів і тіней на шматки за нею.
            foreach (var t in cover.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.isStatic = false;
                foreach (var c in t.GetComponents<Collider>()) Object.DestroyImmediate(c);
            }
        }

        void WallPiece(Transform parent, float x, float depth, float z0, float z1, float y0, float y1)
        {
            if (z1 - z0 < 0.01f || y1 - y0 < 0.01f) return;
            Box(parent, "CoverWall", new Vector3(x, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(depth, y1 - y0, z1 - z0), _exterior, collider: false);
        }

        static Bounds VisualBounds(Transform root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(root.position, Vector3.zero);
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>Копія вигляду (лише меші й матеріали) об'єкта зі зсувом — без мережевих компонентів і колайдерів.</summary>
        static void CopyVisual(Transform source, Transform parent, Vector3 offset)
        {
            var root = new GameObject(source.name + "_Cover").transform;
            root.SetParent(parent, false);
            foreach (var r in source.GetComponentsInChildren<MeshRenderer>(true))
            {
                var filter = r.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null || !r.enabled) continue;
                var go = new GameObject(r.name);
                go.transform.SetParent(root, false);
                go.transform.SetPositionAndRotation(r.transform.position + offset, r.transform.rotation);
                go.transform.localScale = r.transform.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var copy = go.AddComponent<MeshRenderer>();
                copy.sharedMaterials = r.sharedMaterials;
                copy.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        /// <summary>Висота влучання ракети над землею, м (як у якорі Anchors/MissileImpact).</summary>
        const float BlastSequenceImpactY = 1.8f;

        Mesh PieceMesh(Vector2[] polygon, List<Vector3> vertices, List<Vector3> normals, List<int> triangles, out Vector3 position, float floorY)
        {
            var offset = FractureMath.Extrude(polygon, Et, vertices, normals, triangles);
            var mesh = new Mesh { name = $"FacadeChunk_{_breachMeshes.Count}" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            _breachMeshes.Add(mesh);
            position = new Vector3(TowerMinX, floorY + offset.y, TowerMinZ + offset.x);
            return mesh;
        }

        // Шматок, що лишається стіною (або пил, який сховає вибух): статичний, без фізики.
        static void StaticPiece(Transform parent, string name, Mesh mesh, Vector3 position, Quaternion rotation, Material material,
            bool collider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (collider)
            {
                var c = go.AddComponent<MeshCollider>();
                c.sharedMesh = mesh;
                c.convex = true;
            }
            // Пил ховається при вибуху — його не можна зливати статичним батчингом.
            go.isStatic = !name.StartsWith(BreachDustPrefix);
        }

        // Мережеве тіло-шматок: кінематичне до вибуху, опуклий колайдер, синхронізація з сервера.
        // Кінематичність веде FacadeBreach (AutoUpdateKinematicState вимкнено: інакше на сервері тіло стає
        // фізичним одразу при спавні й шматок падає на старті раунду).
        static FireDemo.Interaction.InteractionConfig _interactionConfig =>
            AssetDatabase.LoadAssetAtPath<FireDemo.Interaction.InteractionConfig>(Root + "/Settings/InteractionConfig.asset");

        static void Chunk(Transform parent, string name, Mesh mesh, Vector3 position, Quaternion rotation, float volume,
            Material material, Vector3? scale = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = scale ?? Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            if (scale.HasValue) go.AddComponent<BoxCollider>();
            else
            {
                var collider = go.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                collider.convex = true;
            }
            var body = go.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.mass = Mathf.Clamp(volume * ConcreteDensity, scale.HasValue ? 4f : ChunkMinMass, ChunkMaxMass);
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.angularDamping = 0.2f;
            go.AddComponent<NetworkObject>();
            go.AddComponent<NetworkTransform>();
            var networkBody = go.AddComponent<NetworkRigidbody>();
            networkBody.AutoUpdateKinematicState = false;
            networkBody.AutoSetKinematicOnDespawn = false;
            // Уламок можна схопити ЛКМ і перенести (важкий — гойдається й відстає).
            PropPrefabBuilder.AddCarryable(go, _interactionConfig, "rubble");
        }

        static void SaveMeshes(List<Mesh> meshes)
        {
            if (meshes.Count == 0) return;
            AssetDatabase.DeleteAsset(BreachMeshesPath);
            AssetDatabase.CreateAsset(meshes[0], BreachMeshesPath);
            for (int i = 1; i < meshes.Count; i++) AssetDatabase.AddObjectToAsset(meshes[i], meshes[0]);
            AssetDatabase.SaveAssets();
        }
    }
}
