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

        // Предмети (паливо — на предмет з множником 1; множник — з габаритів, див. Flammable)
        public static FireMaterial Wood => Get("Wood", fuel: 70f, ignition: 1.6f, growth: 0.07f, output: 1.3f, flame: 1.2f, smoke: 1f);
        public static FireMaterial Fabric => Get("Fabric", fuel: 45f, ignition: 0.6f, growth: 0.18f, output: 1.5f, flame: 1.4f, smoke: 1.6f);
        public static FireMaterial Paper => Get("Paper", fuel: 15f, ignition: 0.35f, growth: 0.35f, output: 1.2f, flame: 1f, smoke: 0.8f);
        public static FireMaterial Plastic => Get("Plastic", fuel: 35f, ignition: 1.3f, growth: 0.1f, output: 1.1f, flame: 0.9f, smoke: 2.5f);

        /// <summary>
        /// Матеріал меблів Kenney за назвою моделі; null — не горить (метал, кераміка, скло).
        /// </summary>
        public static FireMaterial ForModel(string model)
        {
            string m = model.ToLowerInvariant();
            if (m.Contains("fridge") || m.Contains("washer") || m.Contains("dryer") || m.Contains("stove") || m.Contains("microwave")
                || m.Contains("toilet") || m.Contains("shower") || m.Contains("bathtub") || m.Contains("sink") || m.Contains("glass")
                || m.Contains("dumpster") || m.Contains("streetbin") || m.Contains("radiator"))
                return null;
            if (m.Contains("cardboard") || m.Contains("book")) return m.Contains("bookcase") ? Wood : Paper;
            if (m.Contains("sofa") || m.Contains("cushion") || m.Contains("bed") && !m.Contains("cabinetbed") || m.Contains("lounge")
                || m.Contains("rug") || m.Contains("tablecloth") || m.Contains("curtain"))
                return Fabric;
            if (m.Contains("computer") || m.Contains("television") || m.Contains("coffeemachine") || m.Contains("trashcan")
                || m.Contains("cone") || m.Contains("plant"))
                return Plastic;
            return Wood;
        }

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
