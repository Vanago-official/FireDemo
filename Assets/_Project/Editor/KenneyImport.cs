using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Імпорт моделей Kenney з <c>Assets/ThirdParty/Kenney/</c>:
    /// <list type="bullet">
    /// <item>при першому імпорті FBX задає масштаб пака (щоб інстанси мали масштаб 1 і 1 unit = 1 m);</item>
    /// <item>меню <b>FireDemo/Setup/Remap Kenney Materials</b> перепризначає вбудовані матеріали на власні URP Lit
    /// <c>Materials/Kenney/Kenney_&lt;назва&gt;.mat</c>: наявні — як є, нові — з приглушеним кольором оригіналу
    /// (проєкт у Gamma — кольори Kenney кислотні); текстурний «colormap» міських паків — URP Lit з цією текстурою.</item>
    /// <item>меблям і природі (<see cref="BoxUvPacks"/>) — UV у метрах box-проєкцією, під текстури поверхонь.</item>
    /// </list>
    /// Уже налаштовані FBX (з .meta) не чіпає.
    /// </summary>
    public sealed class KenneyImport : AssetPostprocessor
    {
        const string KenneyRoot = "Assets/ThirdParty/Kenney/";
        const string MaterialFolder = "Assets/_Project/Materials/Kenney";

        // Масштаб імпорту за паком, щоб 1 unit = 1 m: меблі в оригіналі — у «плитках» по 5 м; міські паки дрібні
        // (будинок ~1.3, смітник ~0.37) — підігнано так, щоб смітник був ~2.6 м, ліхтар ~4.7 м, будинок ~13 м.
        static readonly Dictionary<string, float> PackScale = new()
        {
            { "FurnitureKit", 0.2f },
            { "CityKitCommercial", 10f },
            { "CityKitRoads", 7f },
            { "CarKit", 2f },
        };

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(KenneyRoot) || !assetImporter.importSettingsMissing) return;
            var importer = (ModelImporter)assetImporter;
            string pack = assetPath.Substring(KenneyRoot.Length).Split('/')[0];
            if (PackScale.TryGetValue(pack, out float scale)) importer.globalScale = scale;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            importer.importCameras = false;
            importer.importLights = false;
        }

        // Паки з однотонними матеріалами: їхні UV не розраховані на текстуру (розкид до десятків одиниць),
        // тож при імпорті UV замінюються box-проєкцією в метрах — текстури поверхонь лягають рівно.
        // Міські паки й машини мають свій colormap з правильними UV — їх не чіпаємо.
        static readonly string[] BoxUvPacks = { "FurnitureKit", "NatureKit" };

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith(KenneyRoot)) return;
            string pack = assetPath.Substring(KenneyRoot.Length).Split('/')[0];
            if (System.Array.IndexOf(BoxUvPacks, pack) < 0) return;
            var toRoot = root.transform.worldToLocalMatrix;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                // В осях моделі (з урахуванням масштабу вузла) — однаково для інстансів будь-де у світі.
                SurfaceTextureBaker.ApplyWorldUv(filter.sharedMesh, toRoot * filter.transform.localToWorldMatrix);
            }
        }

        /// <summary>Переімпортувати паки з box-UV (після зміни правила проєкції).</summary>
        [MenuItem("FireDemo/Setup/Reimport Kenney Box UV")]
        public static void ReimportBoxUv()
        {
            int count = 0;
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (var pack in BoxUvPacks)
                foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { KenneyRoot + pack }))
                {
                    AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(guid), ImportAssetOptions.ForceUpdate);
                    count++;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
            Debug.Log($"[Setup] Kenney box UV: reimported {count} models");
        }

        [MenuItem("FireDemo/Setup/Remap Kenney Materials")]
        public static void RemapAll()
        {
            int changed = 0;
            foreach (var pack in PackScale.Keys)
            {
                foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { KenneyRoot + pack }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (Remap(path, pack)) changed++;
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[Setup] Kenney materials remapped in {changed} models");
        }

        /// <summary>Задати масштаб пака вже імпортованим моделям (імпортованим до появи цього постпроцесора).</summary>
        [MenuItem("FireDemo/Setup/Apply Kenney Import Scale")]
        public static void ApplyScale()
        {
            int changed = 0;
            foreach (var (pack, scale) in PackScale)
            {
                foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { KenneyRoot + pack }))
                {
                    var importer = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as ModelImporter;
                    if (importer == null || Mathf.Approximately(importer.globalScale, scale)) continue;
                    importer.globalScale = scale;
                    importer.SaveAndReimport();
                    changed++;
                }
            }
            Debug.Log($"[Setup] Kenney import scale applied to {changed} models");
        }

        static bool Remap(string path, string pack)
        {
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) return false;
            var existing = importer.GetExternalObjectMap();
            bool dirty = false;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is not Material embedded) continue;
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), embedded.name);
                if (existing.ContainsKey(id)) continue;
                importer.AddRemap(id, LoadOrCreate(embedded, pack));
                dirty = true;
            }
            if (dirty) importer.SaveAndReimport();
            return dirty;
        }

        static Material LoadOrCreate(Material embedded, string pack)
        {
            string name = embedded.name.Replace(' ', '_');
            // Текстурні палітри різних паків звуться однаково («colormap») — розводимо за паком.
            if (embedded.mainTexture != null) name = $"{pack}_{name}";
            string path = $"{MaterialFolder}/Kenney_{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;

            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var texture = embedded.mainTexture;
            if (texture != null)
            {
                // Палітра-текстура міських паків: колір — з текстури.
                material.SetTexture("_BaseMap", texture);
                material.SetColor("_BaseColor", Color.white);
            }
            else
            {
                Color.RGBToHSV(embedded.color, out float h, out float s, out float v);
                material.SetColor("_BaseColor", Color.HSVToRGB(h, s * 0.65f, Mathf.Lerp(v, 0.55f, 0.25f)));
            }
            material.SetFloat("_Smoothness", name.Contains("glass") || name.Contains("metal") ? 0.5f : 0.15f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
