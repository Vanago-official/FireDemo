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
    /// Шматок фасаду, який вириває вибух. У стіні поверху вибуху навколо вікна — зона до сусідніх вікон на всю висоту
    /// поверху, розколота радіальними тріщинами від вікна (<see cref="FractureMath.Radial"/>, окремо в кожній смузі
    /// навколо вікна). Відвалюються не всі шматки, а ті, що ближче до вікна, з випадковою межею, тож край дірки рваний:
    /// <list type="bullet">
    /// <item>Chunk_* — падають: in-scene мережеві тіла (кінематичні до вибуху; кидає <c>FacadeBreach</c>);</item>
    /// <item>Dust_* — дрібні уламки в зоні падіння: зникають у пилу (ховає <c>FacadeBreach</c>), без колайдера;</item>
    /// <item>Wall_* — лишаються стіною (статичні, з колайдером; дрібні — без).</item>
    /// </list>
    /// Підвіконня й перемичка вікна вибуху теж падають. Меші — в одному ассеті.
    /// </summary>
    public sealed partial class StreetLevelBuilder
    {
        /// <summary>Група шматків фасаду (шлях від кореня Level).</summary>
        public static string BlastBreachPathFor(StreetConfig c) => $"Tower/Floor{c.ExplosionFloor}/{BlastBreachName}";

        /// <summary>Префікс дрібних уламків, що зникають у пилу при вибуху.</summary>
        public const string BreachDustPrefix = "Dust_";

        const string BlastBreachName = "BlastBreach";
        const string BreachMeshesPath = "Assets/_Project/Art/Level/FacadeChunks.asset";
        /// <summary>Крок вікон фасаду, м (див. FrontWindowZ).</summary>
        const float FrontWindowStep = 2.5f;
        const float ConcreteDensity = 2200f, ChunkMinMass = 20f, ChunkMaxMass = 140f;
        /// <summary>Шматок менший за це (м²) — дрібниця: без колайдера, у зоні падіння — пил.</summary>
        const float BreachDustArea = 0.03f;
        /// <summary>Межа падіння: відстань від вікна до центру шматка, м — база й випадкова добавка.</summary>
        const float BreachFallBase = 0.2f, BreachFallJitter = 0.5f;

        /// <summary>Ширина простінку між вікнами (з кожного боку зони), м.</summary>
        float BreachSide => FrontWindowStep - _config.WindowWidth;

        /// <summary>Зона фасаду поверху вибуху, що може обвалитись (у координатах стіни «Front»: від z = TowerMinZ).</summary>
        WallOpening BlastBreachRect()
        {
            float center = FrontWindowZ(BlastWindowIndex) - TowerMinZ;
            float width = _config.WindowWidth + BreachSide * 2f;
            return new WallOpening(center - width * 0.5f, width, 0f, _config.FloorHeight);
        }

        /// <summary>Шматки зони навколо вікна вибуху (падають, пил, лишаються) + підвіконня і перемичка.</summary>
        void BuildBlastBreach(Transform floorGroup, int floor)
        {
            var old = floorGroup.Find(BlastBreachName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var group = new GameObject(BlastBreachName).transform;
            group.SetParent(floorGroup, false);

            float y = FloorBase(floor);
            var hole = BlastBreachRect();
            float side = BreachSide;
            float winStart = hole.Start + side, winEnd = hole.End - side;
            float sill = _config.WindowSill, head = sill + _config.WindowHeight;
            var window = new Rect(winStart, sill, winEnd - winStart, head - sill);

            // Смуги навколо вікна, кожна розколюється від центру вікна (точка удару — найближча в смузі).
            var random = new System.Random(5 * floor + 17);
            var strips = new[]
            {
                (rect: new Rect(hole.Start, hole.Bottom, side, hole.Top - hole.Bottom), rays: 7, rings: 3),
                (rect: new Rect(winEnd, hole.Bottom, side, hole.Top - hole.Bottom), rays: 7, rings: 3),
                (rect: new Rect(winStart, hole.Bottom, winEnd - winStart, sill - hole.Bottom), rays: 6, rings: 2),
                (rect: new Rect(winStart, head, winEnd - winStart, hole.Top - head), rays: 6, rings: 3),
            };
            var polygons = new List<Vector2[]>();
            var pieces = new List<Vector2[]>();
            foreach (var strip in strips)
            {
                if (strip.rect.width < 0.01f || strip.rect.height < 0.01f) continue;
                polygons.Clear();
                FractureMath.Radial(strip.rect.size, window.center - strip.rect.center, strip.rays, strip.rings, random, polygons);
                foreach (var p in polygons)
                {
                    for (int i = 0; i < p.Length; i++) p[i] += strip.rect.center;
                    pieces.Add(p);
                }
            }

            var meshes = new List<Mesh>();
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            // Локальні осі шматка: x — уздовж фасаду (+z світу), y — угору, z — назовні (−x світу).
            var rotation = Quaternion.LookRotation(Vector3.left, Vector3.up);
            int falling = 0, dust = 0, staying = 0;
            foreach (var polygon in pieces)
            {
                var centroid = FractureMath.Centroid(polygon);
                float area = Mathf.Abs(FractureMath.Area(polygon));
                float fromWindow = DistanceToRect(centroid, window);
                bool falls = fromWindow < BreachFallBase + BreachFallJitter * (float)random.NextDouble();
                bool tiny = area < BreachDustArea;

                var offset = FractureMath.Extrude(polygon, Et, vertices, normals, triangles);
                var mesh = new Mesh { name = $"FacadeChunk_{meshes.Count}" };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();
                meshes.Add(mesh);
                var position = new Vector3(TowerMinX, y + offset.y, TowerMinZ + offset.x);
                if (falls && !tiny) Chunk(group, $"Chunk_{falling++}", mesh, position, rotation, area * Et, _exterior);
                else if (falls) StaticPiece(group, $"{BreachDustPrefix}{dust++}", mesh, position, rotation, _exterior, collider: false);
                else StaticPiece(group, $"Wall_{staying++}", mesh, position, rotation, _exterior, collider: !tiny);
            }

            // Підвіконня й перемичка вікна вибуху — теж летять (на інших вікнах — статичні, див. фасадні деталі).
            float front = TowerMinX - Et * 0.5f, z = FrontWindowZ(BlastWindowIndex);
            var sillSize = new Vector3(0.24f, 0.08f, _config.WindowWidth + 0.3f);
            var lintelSize = new Vector3(0.1f, 0.16f, _config.WindowWidth + 0.2f);
            var boxMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            Chunk(group, "Sill", boxMesh, new Vector3(front - 0.12f, y + sill - 0.04f, z), Quaternion.identity,
                sillSize.x * sillSize.y * sillSize.z, _windowTrim, sillSize);
            Chunk(group, "Lintel", boxMesh, new Vector3(front - 0.05f, y + head + 0.08f, z), Quaternion.identity,
                lintelSize.x * lintelSize.y * lintelSize.z, _windowTrim, lintelSize);

            SaveMeshes(meshes);
            Debug.Log($"[Setup] Blast breach: {falling} falling, {dust} dust, {staying} staying pieces");
        }

        static float DistanceToRect(Vector2 p, Rect r)
        {
            float dx = Mathf.Max(r.xMin - p.x, 0f, p.x - r.xMax);
            float dy = Mathf.Max(r.yMin - p.y, 0f, p.y - r.yMax);
            return Mathf.Sqrt(dx * dx + dy * dy);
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
