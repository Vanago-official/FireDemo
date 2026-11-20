using FireDemo.Extinguish;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Конфіги спреїв у Settings/. Нові асети отримують стартові значення інструмента;
    /// наявні не перезаписуються (налаштування автора зберігаються).
    /// </summary>
    public static class SprayConfigBuilder
    {
        const string Folder = "Assets/_Project/Settings";

        public static SprayConfig Sprayer { get; private set; }
        public static SprayConfig Water { get; private set; }
        public static SprayConfig Powder { get; private set; }

        public static void LoadOrCreate()
        {
            // Пульверизатор — дуже слабкий, малий заряд, набирається біля води.
            Sprayer = LoadOrCreate("SprayerConfig", c =>
            {
                c.Range = 3f;
                c.CoolingRadius = 0.6f;
                c.CoolingPerSecond = 0.12f;
                c.Capacity = 5f;
                c.Refillable = true;
                c.RefillPerSecond = 2.5f;
                c.WaterPerSecond = 0.05f;
                c.ConductsElectricity = true;
            });
            // Водяний — середній, одноразовий, лишає калюжі, може вдарити струмом.
            Water = LoadOrCreate("WaterExtinguisherConfig", c =>
            {
                c.Range = 7f;
                c.CoolingRadius = 1f;
                c.CoolingPerSecond = 0.5f;
                c.Capacity = 12f;
                c.WaterPerSecond = 0.4f;
                c.ConductsElectricity = true;
            });
            // Порошковий — трохи сильніший, заряд ±25%, без калюж і без струму.
            Powder = LoadOrCreate("PowderExtinguisherConfig", c =>
            {
                c.Range = 6f;
                c.CoolingRadius = 1.3f;
                c.CoolingPerSecond = 0.6f;
                c.Capacity = 10f;
                c.CapacitySpread = 0.25f;
                c.WaterPerSecond = 0f;
                c.ConductsElectricity = false;
            });
        }

        static SprayConfig LoadOrCreate(string name, System.Action<SprayConfig> defaults)
        {
            string path = $"{Folder}/{name}.asset";
            var config = AssetDatabase.LoadAssetAtPath<SprayConfig>(path);
            if (config != null) return config;
            config = ScriptableObject.CreateInstance<SprayConfig>();
            defaults(config);
            AssetDatabase.CreateAsset(config, path);
            return config;
        }
    }
}
