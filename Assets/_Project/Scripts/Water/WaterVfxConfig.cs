using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// Локальний вигляд води (нічого не синхронізує): мокрі плями на поверхнях, бризки
    /// й кола там, куди влучають краплі струменя.
    /// </summary>
    [CreateAssetMenu(fileName = "WaterVfxConfig", menuName = "FireDemo/Water Vfx Config")]
    public sealed class WaterVfxConfig : ScriptableObject
    {
        [Header("Мокрі плями")]
        [Tooltip("Скільки плям одночасно; далі замінюється найсухіша.")]
        [Range(1, 128)] public int MaxSpots = 48;
        [Tooltip("Влучання ближче за це від краю плями робить її більшою, а не нову, м.")]
        [Min(0f)] public float MergeDistance = 0.15f;
        [Tooltip("Розмір нової плями (радіус), м.")]
        [Min(0.02f)] public float SpotMinSize = 0.12f;
        [Tooltip("Найбільший радіус плями, м.")]
        [Min(0.02f)] public float SpotMaxSize = 0.5f;
        [Tooltip("На скільки росте пляма з кожною краплею, м.")]
        [Min(0f)] public float SpotGrowPerHit = 0.006f;
        [Tooltip("Скільки пляма лишається повністю мокрою після останньої краплі, с.")]
        [Min(0f)] public float SpotHoldSeconds = 6f;
        [Tooltip("За скільки висихає, с.")]
        [Min(0.1f)] public float SpotDrySeconds = 20f;
        [Tooltip("Як швидко ростуть патьоки (частка повної довжини за секунду).")]
        [Min(0f)] public float DripSpeed = 0.35f;
        [Tooltip("Довжина патьоків відносно радіуса плями.")]
        [Min(0f)] public float DripLength = 3f;

        [Header("Поверхня рідини (калюжі з частинок)")]
        [Tooltip("Крок вершин поверхні, м. Менше — плавніший край, але більше роботи.")]
        [Min(0.02f)] public float SurfaceSpacing = 0.06f;
        [Tooltip("Радіус, на який частинка «розмазує» воду, м. Має перекривати відстань між частинками.")]
        [Min(0.05f)] public float SurfaceRadius = 0.22f;
        [Tooltip("Товщина спокійної калюжі, л/м² (має відповідати густині рідини).")]
        [Min(0.01f)] public float SurfaceRestThickness = 2f;
        [Tooltip("Поріг «тут вода» у частках спокійної товщини (той самий, що _Threshold у FluidWater).")]
        [Range(0.05f, 2f)] public float SurfaceThreshold = 0.45f;
        [Tooltip("Висота рівня: вода на різних поверхах не змішується, м.")]
        [Min(0.3f)] public float SurfaceLevelHeight = 1f;
        [Tooltip("За скільки висихає мокрий слід, де вода протекла, с.")]
        [Min(0f)] public float WetTrailSeconds = 25f;
        [Tooltip("Наскільки опуклий край калюжі (нахил нормалі від схилу товщини).")]
        [Min(0f)] public float SurfaceBulge = 0.6f;
        [Tooltip("Скільки разів на секунду перебудовується поверхня, Гц (краплі в польоті — щокадру).")]
        [Min(1f)] public float SurfaceRate = 30f;
        [Tooltip("Розмір краплі в польоті з об'ємом 0.04 л, м (більші — пропорційно кореню кубічному з об'єму).")]
        [Min(0.01f)] public float DropletSize = 0.05f;
        [Tooltip("Найбільша крапля в польоті, м.")]
        [Min(0.01f)] public float DropletMaxSize = 0.15f;
        [Tooltip("Скільки іскор над наелектризованою водою.")]
        [Range(0, 8)] public int MaxElectricSparks = 4;

        [Header("Влучання крапель")]
        [Tooltip("Скільки влучань за кадр обробляється (решта — лише гасне частинка).")]
        [Range(1, 64)] public int ImpactsPerFrame = 12;
        [Tooltip("Скільки бризок вилітає з одного влучання.")]
        [Range(0, 8)] public int SplashPerImpact = 2;
        [Tooltip("Швидкість бризок, м/с.")]
        [Min(0f)] public float SplashSpeed = 1.8f;
        [Tooltip("Яка частка швидкості краплі відскакує.")]
        [Range(0f, 1f)] public float SplashBounce = 0.2f;
        [Tooltip("Шанс клубка мряки на влучання.")]
        [Range(0f, 1f)] public float MistChance = 0.12f;
        [Tooltip("Не частіше за це кола на воді, с.")]
        [Min(0f)] public float RippleInterval = 0.06f;
    }
}
