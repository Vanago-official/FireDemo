using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>Налаштування вигляду вогню (лише локально, по мережі нічого не йде).</summary>
    [CreateAssetMenu(fileName = "FireVfxConfig", menuName = "FireDemo/Fire VFX Config")]
    public sealed class FireVfxConfig : ScriptableObject
    {
        [Header("Дальність і бюджет")]
        [Tooltip("Далі за цю відстань від камери вогонь не малюється (лишаються світло й слід на підлозі), м.")]
        [Min(5f)] public float MaxDistance = 45f;

        [Tooltip("До цієї відстані — повна густина; далі частинок менше (∝ (FullDetail/d)²), м.")]
        [Min(1f)] public float FullDetailDistance = 14f;

        [Tooltip("Як часто оновлюється список того, що горить (с).")]
        [Range(0.05f, 1f)] public float RefreshInterval = 0.15f;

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

        [Header("Дим під стелею")]
        [Tooltip("Клубів під стелею за секунду на кожне палаюче вогнище кластера (до 40 вогнищ).")]
        [Min(0f)] public float CeilingSmokeRate = 0.25f;
        [Tooltip("Найнижче, куди опускається шар диму від стелі, м.")]
        [Min(0.2f)] public float CeilingSmokeMaxDepth = 1.3f;
        public Vector2 CeilingSmokeLifetime = new(7f, 11f);
        public Color CeilingSmokeColor = new(0.12f, 0.11f, 0.1f, 0.5f);

        [Header("Іскри")]
        [Min(0f)] public float EmberRatePerCell = 0.7f;
        [Min(0f)] public float ElectricalSparkRate = 4f;

        [Header("Піктограма вогню")]
        [Tooltip("Висота мальованої піктограми над палаючою клітинкою, м (на предметах — більша, від розміру).")]
        [Min(0.1f)] public float MarkerSize = 1.4f;
        [Tooltip("Розкид розміру між вогнищами: множник (мін, макс), сталий для кожного вогнища.")]
        public Vector2 MarkerSizeRange = new(0.6f, 1.3f);
        [Tooltip("Наскільки повільно «дихає» розмір кожного вогнища (частка розміру).")]
        [Range(0f, 0.5f)] public float MarkerBreath = 0.15f;
        [Tooltip("Зсув піктограми від центру клітинки, частка розміру клітинки (сітка не читається як сітка).")]
        [Range(0f, 1f)] public float MarkerJitter = 0.75f;
        [Tooltip("Частка клітинок, де поруч горить ще один, менший язик (купки замість рівних рядів).")]
        [Range(0f, 1f)] public float MarkerExtraChance = 0.35f;
        [Tooltip("Непрозорість піктограми.")]
        [Range(0f, 1f)] public float MarkerAlpha = 0.95f;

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
