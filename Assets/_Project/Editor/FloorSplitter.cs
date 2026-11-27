using System.Collections.Generic;
using FireDemo.Mission;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Розрізає злиті меші будинку (<see cref="PartMerger"/>, CombineLevel) по поверхах: трикутник іде в поверх за
    /// висотою свого центру. Спуск місії (<see cref="FloorRemoval"/>) ховає рендерери цілком — злитий на всю висоту
    /// меш (карнизи, рамки вікон, кондиціонери) лишався висіти над знесеними поверхами.
    /// Межа поверху — на <see cref="SlabOffset"/> нижче підлоги: так само, як плита перекриття у <see cref="FloorRemoval"/>.
    /// Ріжеться лише статичний меш з MeshFilter + MeshRenderer без колайдера, що помітно стирчить у наступний поверх.
    /// </summary>
    public static class FloorSplitter
    {
        /// <summary>Нижче підлоги поверху на стільки — уже цей поверх (більше за плиту перекриття FloorRemoval, 0.25 м).</summary>
        const float SlabOffset = 0.3f;

        /// <summary>Скільки меш може стирчати над межею наступного поверху, не розрізаний, м.</summary>
        const float MaxStick = 0.5f;

        const string TowerPath = "Level/Tower";
        const string MissionConfigPath = "Assets/_Project/Settings/MissionConfig.asset";
        const string MeshesPath = "Assets/_Project/Art/Level/MergedParts.asset";

        /// <summary>Розрізати все під <paramref name="root"/>. Повертає, скільки мешів розрізано.</summary>
        public static int Split(Transform root, float floorHeight, System.Action<Mesh> persist)
        {
            int split = 0;
            var referenced = PartMerger.CollectReferencedObjects(root);
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var go = renderer.gameObject;
                var filter = go.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null || !go.isStatic || go.GetComponent<Collider>() != null) continue;
                if (go.GetComponents<Component>().Length != 3 || go.transform.childCount > 0) continue;
                // На що посилаються скрипти — не чіпаємо (посилання зламалося б).
                if (referenced.Contains(go) || referenced.Contains(renderer) || referenced.Contains(filter) || referenced.Contains(go.transform)) continue;
                if (SplitOne(renderer, filter, floorHeight, persist)) split++;
            }
            return split;
        }

        static int FloorOf(float y, float floorHeight) => Mathf.FloorToInt((y + SlabOffset) / floorHeight) + 1;

        static bool SplitOne(MeshRenderer renderer, MeshFilter filter, float floorHeight, System.Action<Mesh> persist)
        {
            var b = renderer.bounds;
            // Лише те, що помітно (> MaxStick) стирчить над межею наступного поверху: меш поверху, що на плиту
            // заходить у наступний, і так ховається разом із ним (центр нижче), а розріз дав би зайві draw calls.
            int centerFloor = FloorOf(b.center.y, floorHeight);
            if (b.max.y - (centerFloor * floorHeight - SlabOffset) <= MaxStick) return false;

            var source = filter.sharedMesh;
            var toWorld = renderer.transform.localToWorldMatrix;
            var vertices = source.vertices;
            // Поверх → по сабмешу список трикутників (індекси джерела).
            var byFloor = new SortedDictionary<int, List<int>[]>();
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                var tris = source.GetTriangles(sub);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    float y = toWorld.MultiplyPoint3x4((vertices[tris[i]] + vertices[tris[i + 1]] + vertices[tris[i + 2]]) / 3f).y;
                    int floor = FloorOf(y, floorHeight);
                    if (!byFloor.TryGetValue(floor, out var lists))
                    {
                        lists = new List<int>[source.subMeshCount];
                        for (int s = 0; s < lists.Length; s++) lists[s] = new List<int>();
                        byFloor[floor] = lists;
                    }
                    lists[sub].Add(tris[i]);
                    lists[sub].Add(tris[i + 1]);
                    lists[sub].Add(tris[i + 2]);
                }
            }
            if (byFloor.Count < 2) return false;

            var go = renderer.gameObject;
            var flags = GameObjectUtility.GetStaticEditorFlags(go);
            foreach (var pair in byFloor)
            {
                var mesh = Extract(source, pair.Value, $"{source.name}_F{pair.Key}");
                persist(mesh);
                var part = new GameObject($"{go.name}_F{pair.Key}");
                part.transform.SetParent(go.transform.parent, false);
                part.transform.SetLocalPositionAndRotation(go.transform.localPosition, go.transform.localRotation);
                part.transform.localScale = go.transform.localScale;
                part.layer = go.layer;
                GameObjectUtility.SetStaticEditorFlags(part, flags);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = part.AddComponent<MeshRenderer>();
                r.sharedMaterials = renderer.sharedMaterials;
                r.shadowCastingMode = renderer.shadowCastingMode;
                r.receiveShadows = renderer.receiveShadows;
            }
            Debug.Log($"[Gfx] Split '{go.name}' into {byFloor.Count} floor parts");
            Object.DestroyImmediate(go);
            return true;
        }

        /// <summary>Новий меш лише з потрібних вершин (нормалі, UV, кольори, тангенти — якщо є).</summary>
        static Mesh Extract(Mesh source, List<int>[] subTriangles, string name)
        {
            var remap = new Dictionary<int, int>();
            var order = new List<int>();
            var newSubs = new List<int>[subTriangles.Length];
            for (int s = 0; s < subTriangles.Length; s++)
            {
                newSubs[s] = new List<int>(subTriangles[s].Count);
                foreach (int index in subTriangles[s])
                {
                    if (!remap.TryGetValue(index, out int mapped))
                    {
                        mapped = order.Count;
                        remap[index] = mapped;
                        order.Add(index);
                    }
                    newSubs[s].Add(mapped);
                }
            }

            var mesh = new Mesh { name = name };
            if (order.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(Pick(source.vertices, order));
            var normals = source.normals;
            if (normals.Length > 0) mesh.SetNormals(Pick(normals, order));
            var tangents = source.tangents;
            if (tangents.Length > 0) mesh.SetTangents(Pick(tangents, order));
            var colors = source.colors;
            if (colors.Length > 0) mesh.SetColors(Pick(colors, order));
            var uv = source.uv;
            if (uv.Length > 0) mesh.SetUVs(0, Pick(uv, order));
            var uv2 = source.uv2;
            if (uv2.Length > 0) mesh.SetUVs(1, Pick(uv2, order));
            mesh.subMeshCount = newSubs.Length;
            for (int s = 0; s < newSubs.Length; s++) mesh.SetTriangles(newSubs[s], s);
            mesh.RecalculateBounds();
            return mesh;
        }

        static List<T> Pick<T>(T[] source, List<int> order)
        {
            var result = new List<T>(order.Count);
            foreach (int i in order) result.Add(source[i]);
            return result;
        }

        /// <summary>Розрізати будинок у відкритій сцені, не перебудовуючи рівень.</summary>
        [MenuItem("FireDemo/Graphics/Split Tower Meshes By Floor")]
        public static void SplitOpenScene()
        {
            var tower = GameObject.Find(TowerPath);
            var config = AssetDatabase.LoadAssetAtPath<MissionConfig>(MissionConfigPath);
            if (tower == null || config == null)
            {
                Debug.LogError("[Gfx] Split by floor: no Level/Tower or MissionConfig");
                return;
            }
            int n = Split(tower.transform, config.FloorHeight, PartMerger.MeshStore(MeshesPath));
            AssetDatabase.SaveAssets();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(tower.scene);
            Debug.Log($"[Gfx] Split by floor: {n} meshes");
        }
    }
}
