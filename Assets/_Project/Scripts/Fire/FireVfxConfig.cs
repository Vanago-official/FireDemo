using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>Налаштування вигляду вогню (лише локально, по мережі нічого не йде).</summary>
    [CreateAssetMenu(fileName = "FireVfxConfig", menuName = "FireDemo/Fire VFX Config")]
    public sealed class FireVfxConfig : ScriptableObject
    {
        [Header("Дальність і бюджет")]
        [Tooltip("Далі за цю відстань від камери вогонь не малюється частинками (лишаються світло й слід на підлозі), м.")]
        [Min(5f)] public float MaxDistance = 45f;

        [Tooltip("До цієї відстані — повна густина; далі частинок менше (∝ (FullDetail/d)²), м.")]
        [Min(1f)] public float FullDetailDistance = 14f;

        [Tooltip("Як часто оновлюється список того, що горить (с).")]
        [Range(0.05f, 1f)] public float RefreshInterval = 0.15f;

        [Header("Полум'я")]
        [Tooltip("Язиків полум'я за секунду з клітинки на повній силі.")]
        [Min(0f)] public float FlameRatePerCell = 6f;

        [Tooltip("Язиків полум'я за секунду з квадратного метра поверхні предмета на повній силі.")]
        [Min(0f)] public float FlameRatePerM2 = 4f;

        [Tooltip("Розмір язика (мін, макс) на повній силі, м. Множиться на FlameHeight матеріалу.")]
        public Vector2 FlameSize = new(0.9f, 1.6f);

        [Tooltip("Час життя язика (мін, макс), с.")]
        public Vector2 FlameLifetime = new(0.55f, 0.95f);

        [Tooltip("Швидкість угору (мін, макс), м/с.")]
        public Vector2 FlameRise = new(0.35f, 0.8f);

        public Color FlameTint = Color.white;
        [Tooltip("Відтінок електричного вогню.")]
        public Color ElectricalTint = new(0.55f, 0.75f, 1f);

        [Header("Дим")]
        [Tooltip("Клубів диму за секунду з клітинки на повній силі (× Smoke матеріалу).")]
        [Min(0f)] public float SmokeRatePerCell = 0.9f;

        [Tooltip("Клубів диму з тліючої клітинки (нагріта, ще не горить).")]
        [Min(0f)] public float SmolderSmokeRate = 0.15f;

        public Vector2 SmokeSize = new(0.7f, 1.2f);
        public Vector2 SmokeLifetime = new(4f, 6.5f);
        public Vector2 SmokeRise = new(0.45f, 0.8f);
        public Color SmokeColor = new(0.16f, 0.15f, 0.14f, 0.55f);
        public Color SmolderSmokeColor = new(0.5f, 0.5f, 0.5f, 0.25f);

        [Header("Іскри й марево")]
        [Min(0f)] public float EmberRatePerCell = 0.7f;
        [Min(0f)] public float ElectricalSparkRate = 4f;
        [Min(0f)] public float HazeRatePerCell = 0.5f;
        [Tooltip("Марево — лише ближче за цю відстань, м.")]
        [Min(1f)] public float HazeDistance = 18f;

        [Header("Світло")]
        [Tooltip("Розмір кластера вогню для одного джерела світла, м.")]
        [Min(1f)] public float LightCluster = 4f;
        public Color LightColor = new(1f, 0.55f, 0.2f);
        [Min(0f)] public float LightIntensity = 2.2f;
        [Tooltip("Дальність світла на кластер з однієї клітинки; росте з корнем кількості, м.")]
        [Min(0.5f)] public float LightRange = 5f;
        [Min(0.5f)] public float MaxLightRange = 12f;

        [Header("Слід на підлозі")]
        [Tooltip("Як часто оновлюється слід на підлозі (с).")]
        [Range(0.05f, 2f)] public float FloorRefreshInterval = 0.3f;

        [Tooltip("Розмір плями на клітинку (множник кроку сітки).")]
        [Range(1f, 2.5f)] public float FloorDecalScale = 1.5f;
    }
}
