using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// Рідина з частинок (<see cref="FluidSimulation"/>): вода на підлозі тече, злипається в калюжі,
    /// стікає зі схилів і падає з країв. Об'єм — умовні «літри», як у інструментах.
    /// </summary>
    [CreateAssetMenu(fileName = "FluidConfig", menuName = "FireDemo/Fluid Config")]
    public sealed class FluidConfig : ScriptableObject
    {
        [Header("Частинки")]
        [Tooltip("Об'єм однієї частинки, л. Менше — дрібніша вода, але більше частинок.")]
        [Min(0.001f)] public float ParticleVolume = 0.04f;
        [Tooltip("Найбільше частинок; далі нова вода доливається в найближчу частинку (об'єм зберігається).")]
        [Range(16, 8192)] public int MaxParticles = 2500;
        [Tooltip("Радіус взаємодії частинок, м.")]
        [Min(0.02f)] public float InteractionRadius = 0.3f;
        [Tooltip("Радіус частинки для зіткнень зі стінами, м.")]
        [Min(0.005f)] public float CollisionRadius = 0.04f;

        [Header("Тиск і злипання (подвійна густина, Clavet 2005)")]
        [Tooltip("Густина спокою: більше — калюжа щільніша й менша.")]
        [Min(0.01f)] public float RestDensity = 2f;
        [Tooltip("Жорсткість тиску: як сильно густа вода розштовхується, а рідка — стягується (поверхневий натяг).")]
        [Min(0f)] public float Stiffness = 12f;
        [Tooltip("Ближній тиск: не дає частинкам злипнутися в точку.")]
        [Min(0f)] public float NearStiffness = 30f;
        [Tooltip("Лінійна в'язкість: сусіди вирівнюють швидкості, вода тече потоком.")]
        [Min(0f)] public float ViscosityLinear = 0.3f;
        [Tooltip("Квадратична в'язкість: гасить різкі зіткнення струменів.")]
        [Min(0f)] public float ViscosityQuadratic = 0.2f;

        [Header("Рух по поверхні")]
        [Tooltip("Гравітація, м/с².")]
        public float Gravity = 9.81f;
        [Tooltip("Тертя об підлогу, 1/с: швидкість спадає в e разів за 1/Friction с.")]
        [Min(0f)] public float Friction = 2.5f;
        [Tooltip("Схил слабший за це (прискорення, м/с²) — вода стоїть (плівка тримається).")]
        [Min(0f)] public float SlopeStaticAccel = 0.6f;
        [Tooltip("Скільки підлога може йти вгору під частинкою за крок (поріг, дрібна сходинка), м.")]
        [Min(0f)] public float StepUp = 0.12f;
        [Tooltip("Скільки вниз — і частинка ще «тече»; глибше — падає, м.")]
        [Min(0f)] public float StepDown = 0.15f;
        [Tooltip("Підлога з нормаллю y менше за це — стіна.")]
        [Range(0f, 1f)] public float FloorNormalY = 0.6f;
        [Tooltip("Частка швидкості, що лишається після падіння на підлогу.")]
        [Range(0f, 1f)] public float LandingKeep = 0.45f;
        [Tooltip("Частка швидкості, що лишається після удару об стіну в польоті.")]
        [Range(0f, 1f)] public float WallBounce = 0.15f;
        [Tooltip("Частка швидкості, з якою крапля відскакує від гравця (струмінь розбивається об тіло).")]
        [Range(0f, 1f)] public float BodyBounce = 0.3f;
        [Tooltip("Нижче цієї висоти частинка зникає (впала за межі світу), м.")]
        public float KillY = -30f;

        [Header("Крок")]
        [Tooltip("Найбільший крок симуляції, с (довший кадр ділиться на підкроки).")]
        [Min(0.002f)] public float MaxSubstep = 1f / 30f;
        [Tooltip("Найбільше підкроків за кадр (захист від «спіралі смерті»).")]
        [Range(1, 16)] public int MaxSubsteps = 4;

        [Header("Острови (калюжі)")]
        [Tooltip("Частинки ближче за це — одна вода (струм, калюжа), частка радіуса взаємодії.")]
        [Range(0.2f, 1.5f)] public float IslandLink = 0.9f;
        [Tooltip("Різниця висот, за якої частинки ще одна вода, м.")]
        [Min(0.01f)] public float LevelTolerance = 0.2f;

        [Header("Висихання")]
        [Tooltip("Скільки води висихає з частинки за секунду, л/с. 0 — не висихає до кінця раунду.")]
        [Min(0f)] public float EvaporationPerSecond;
    }
}
