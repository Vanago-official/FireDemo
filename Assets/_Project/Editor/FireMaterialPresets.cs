using FireDemo.Fire;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Пресети <see cref="FireMaterial"/> у <c>Settings/Fire/</c>. Створюються з числами за замовчуванням, якщо їх ще немає;
    /// наявні не перезаписуються — налаштування в інспекторі зберігаються.
    /// </summary>
    public static class FireMaterialPresets
    {
        const string Folder = "Assets/_Project/Settings/Fire";

        // Підлога
        public static FireMaterial Parquet => Get("Parquet", fuel: 50f, ignition: 1.2f, growth: 0.08f, output: 1f, flame: 0.9f, smoke: 1f);
        public static FireMaterial Carpet => Get("Carpet", fuel: 30f, ignition: 0.7f, growth: 0.15f, output: 1.1f, flame: 0.8f, smoke: 1.3f);
        public static FireMaterial Linoleum => Get("Linoleum", fuel: 25f, ignition: 1.5f, growth: 0.06f, output: 0.8f, flame: 0.6f, smoke: 1.6f);
        public static FireMaterial Tile => Get("Tile", fuel: 0f, ignition: 1f, growth: 0f, output: 0f, flame: 0f, smoke: 0f);

        static FireMaterial Get(string name, float fuel, float ignition, float growth, float output, float flame, float smoke)
        {
            string path = $"{Folder}/{name}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<FireMaterial>(path);
            if (asset != null) return asset;

            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/_Project/Settings", "Fire");
            asset = ScriptableObject.CreateInstance<FireMaterial>();
            asset.Fuel = fuel;
            asset.IgnitionHeat = ignition;
            asset.Growth = growth;
            asset.HeatOutput = output;
            asset.FlameHeight = Mathf.Max(0.1f, flame);
            asset.Smoke = smoke;
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            return asset;
        }
    }
}
