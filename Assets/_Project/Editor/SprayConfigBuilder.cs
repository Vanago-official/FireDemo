using FireDemo.Extinguish;
using UnityEditor;
using UnityEngine;

namespace FireDemo.EditorTools
{
    /// <summary>
    /// Конфіги спреїв і відра в Settings/. Нові асети отримують стартові значення інструмента;
    /// наявні не перезаписуються (налаштування автора зберігаються).
    /// </summary>
    public static class SprayConfigBuilder
    {
        const string Folder = "Assets/_Project/Settings";

        public static SprayConfig Sprayer { get; private set; }
        public static SprayConfig Water { get; private set; }
        /// <summary>Пінний вогнегасник (асет лишився з назвою PowderExtinguisherConfig — посилання в префабах цілі).</summary>
        public static SprayConfig Foam { get; private set; }
        public static BucketConfig Bucket { get; private set; }

        public static void LoadOrCreate()
        {
            // Пульверизатор — дуже слабкий, малий заряд, набирається біля води.
            Sprayer = LoadOrCreate<SprayConfig>("SprayerConfig", c =>
            {
                c.Range = 3f;
                c.CoolingRadius = 0.6f;
                c.CoolingPerSecond = 0.12f;
                c.Capacity = 5f;
                c.Refillable = true;
                c.RefillPerSecond = 2.5f;
                c.WaterPerSecond = 0.05f;
                c.StreamSpeed = 5f;
                c.ConductsElectricity = true;
            });
            // Водяний — середній, одноразовий, лишає калюжі, може вдарити струмом.
            Water = LoadOrCreate<SprayConfig>("WaterExtinguisherConfig", c =>
            {
                c.Range = 7f;
                c.CoolingRadius = 1f;
                c.CoolingPerSecond = 0.5f;
                c.Capacity = 12f;
                c.WaterPerSecond = 0.4f;
                c.ConductsElectricity = true;
            });
            // Пінний — трохи сильніший, заряд ±25%, лишає піну (рідина з частинок), без струму.
            Foam = LoadOrCreate<SprayConfig>("PowderExtinguisherConfig", c =>
            {
                c.Range = 6f;
                c.CoolingRadius = 1.3f;
                c.CoolingPerSecond = 0.6f;
                c.Capacity = 10f;
                c.CapacitySpread = 0.25f;
                c.WaterPerSecond = 0f;
                c.FoamPerSecond = 1.2f;
                c.StreamSpeed = 10f;
                c.StreamSpread = 0.6f;
                c.ConductsElectricity = false;
            });
            // Відро — значення за замовчуванням з класу.
            Bucket = LoadOrCreate<BucketConfig>("BucketConfig", _ => { });
        }

        static T LoadOrCreate<T>(string name, System.Action<T> defaults) where T : ScriptableObject
        {
            string path = $"{Folder}/{name}.asset";
            var config = AssetDatabase.LoadAssetAtPath<T>(path);
            if (config != null) return config;
            config = ScriptableObject.CreateInstance<T>();
            defaults(config);
            AssetDatabase.CreateAsset(config, path);
            return config;
        }
    }
}
