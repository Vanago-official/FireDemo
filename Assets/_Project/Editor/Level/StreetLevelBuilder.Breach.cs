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
        const float ConcreteDensity = 2200f, ChunkMinMass = 20f, ChunkMaxMass = 160f;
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
            FractureMath.Radial(zone.size, impact - zone.center, 15, 5, random, polygons);

            // Вікна, що потрапили в зону (їх б'є хвиля, рами ховаються) — у шматки під них не кладемо стіну.
            var windowRects = new List<Rect>();
            foreach (Transform child in floorGroup)
            {
                if (!child.name.StartsWith("Window_Front_")) continue;
                var bounds = new Bounds(child.position, Vector3.zero);
                foreach (var r in child.GetComponentsInChildren<Renderer>(true)) bounds.Encapsulate(r.bounds);
                if (bounds.center.z < BreachMinZ || bounds.center.z > BreachMaxZ) continue;
                windowRects.Add(Rect.MinMaxRect(bounds.min.z - TowerMinZ, bounds.min.y - y, bounds.max.z - TowerMinZ, bounds.max.y - y));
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
                bool inWindow = false;
                foreach (var w in windowRects) inWindow |= w.Contains(centroid);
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
