using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Зливає дрібні частини, що рухаються разом (рами стулок вікон, дошки дверей, ніжки козла), в один меш
    /// на (батько, матеріал): менше draw calls без зміни поведінки — частини й так їдуть разом з батьком.
    /// Зливається лише «німий» листок: Transform + MeshFilter + MeshRenderer, без дітей, колайдерів, скриптів,
    /// один матеріал, увімкнений, не частина вкладеного префаба і без посилань на нього із серіалізованих полів.
    /// </summary>
    public static class PartMerger
    {
        /// <summary>
        /// Злити частини під <paramref name="root"/>. <paramref name="persist"/> зберігає новий меш в асет
        /// (меші сцени й префабів мають жити в асетах). Повертає, скільки рендерерів прибрано.
        /// </summary>
        public static int Merge(Transform root, System.Action<Mesh> persist)
        {
            var referenced = CollectReferencedObjects(root);
            var groups = new Dictionary<(Transform, Material, ShadowCastingMode, int, StaticEditorFlags), List<MeshRenderer>>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!IsMergeable(r, referenced)) continue;
                var go = r.gameObject;
                var key = (go.transform.parent, r.sharedMaterial, r.shadowCastingMode, go.layer, GameObjectUtility.GetStaticEditorFlags(go));
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<MeshRenderer>();
                list.Add(r);
            }

            int removed = 0;
            foreach (var ((parent, material, shadows, layer, flags), list) in groups)
            {
                if (list.Count < 2) continue;
                var toLocal = parent.worldToLocalMatrix;
                var combine = new CombineInstance[list.Count];
                for (int i = 0; i < list.Count; i++)
                    combine[i] = new CombineInstance { mesh = list[i].GetComponent<MeshFilter>().sharedMesh, transform = toLocal * list[i].transform.localToWorldMatrix };
                var mesh = new Mesh { name = $"{parent.name}_{material.name}_Merged" };
                mesh.CombineMeshes(combine, true, true);
                mesh.RecalculateBounds();
                persist(mesh);

                var merged = new GameObject($"Merged_{material.name}");
                merged.transform.SetParent(parent, false);
                merged.layer = layer;
                GameObjectUtility.SetStaticEditorFlags(merged, flags);
                merged.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = merged.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = shadows;
                foreach (var r in list) Object.DestroyImmediate(r.gameObject);
                removed += list.Count - 1;
            }
            return removed;
        }

        /// <summary>Зберігач мешів: перший — новий асет за шляхом, решта — його під-асети.</summary>
        public static System.Action<Mesh> MeshStore(string path) => mesh =>
        {
            var container = AssetDatabase.LoadMainAssetAtPath(path);
            string folder = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(System.IO.Path.GetDirectoryName(folder).Replace('\\', '/'), System.IO.Path.GetFileName(folder));
            if (container == null) AssetDatabase.CreateAsset(mesh, path);
            else AssetDatabase.AddObjectToAsset(mesh, container);
        };

        /// <summary>Застосувати до відкритої сцени (Level) і наявних префабів предметів вулиці, не перебудовуючи їх.</summary>
        [MenuItem("FireDemo/Graphics/Merge Moving Parts")]
        public static void MergeSceneAndProps()
        {
            int removed = 0;
            var level = GameObject.Find("Level");
            if (level != null) removed += Merge(level.transform, MeshStore(SceneMeshesPath));
            int props = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs/Props/World" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var visual = root.transform.Find("Visual");
                    int n = visual != null ? Merge(visual, MeshStore(WorldPropBuilder.MergedMeshesPath)) : 0;
                    if (n > 0) { PrefabUtility.SaveAsPrefabAsset(root, path); props += n; }
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets();
            if (level != null) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(level.scene);
            Debug.Log($"[Gfx] Merged parts: level -{removed} renderers, world props -{props} renderers");
        }

        const string SceneMeshesPath = "Assets/_Project/Art/Level/MergedParts.asset";

        static bool IsMergeable(MeshRenderer r, HashSet<Object> referenced)
        {
            var go = r.gameObject;
            if (!r.enabled || !go.activeSelf || go.transform.childCount > 0 || go.transform.parent == null) return false;
            if (r.sharedMaterials.Length != 1 || r.sharedMaterial == null) return false;
            if (PrefabUtility.IsPartOfPrefabInstance(go)) return false;
            if (go.GetComponents<Component>().Length != 3) return false;
            var filter = go.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return false;
            return !referenced.Contains(go) && !referenced.Contains(r) && !referenced.Contains(filter) && !referenced.Contains(go.transform);
        }

        /// <summary>Усе, на що посилаються серіалізовані поля скриптів відкритих сцен і кореня: такі частини не чіпаємо.</summary>
        internal static HashSet<Object> CollectReferencedObjects(Transform root)
        {
            var result = new HashSet<Object>();
            var behaviours = new List<MonoBehaviour>(root.GetComponentsInChildren<MonoBehaviour>(true));
            if (root.gameObject.scene.IsValid())
                behaviours.AddRange(Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            foreach (var behaviour in behaviours)
            {
                if (behaviour == null) continue;
                var it = new SerializedObject(behaviour).GetIterator();
                while (it.Next(true))
                    if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue != null)
                        result.Add(it.objectReferenceValue);
            }
            return result;
        }
    }
}
