using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>Налаштування системи вогню. Одиниці: секунди, метри, «тепло» (займання при 1).</summary>
    [CreateAssetMenu(fileName = "FireConfig", menuName = "FireDemo/Fire Config")]
    public sealed class FireConfig : ScriptableObject
    {
        [Header("Симуляція (сервер)")]
        [Tooltip("Скільки разів на секунду сервер рахує вогонь.")]
        [Range(1f, 20f)] public float TickRate = 5f;

        [Tooltip("Скільки секунд горить вузол з множником палива 1 на повній інтенсивності.")]
        [Min(1f)] public float BaseFuel = 45f;

        [Tooltip("Інтенсивність одразу після займання (0..1).")]
        [Range(0.05f, 1f)] public float StartIntensity = 0.25f;

        [Tooltip("Наскільки за секунду росте інтенсивність вузла, що горить.")]
        [Min(0f)] public float IntensityGrowth = 0.08f;

        [Header("Поширення")]
        [Tooltip("Радіус, у якому вузол, що горить, гріє сусідів, м.")]
        [Min(0.5f)] public float SpreadRadius = 2.2f;

        [Tooltip("Тепло за секунду, яке отримує сусід впритул від вогню інтенсивності 1. Спадає лінійно до 0 на краю радіуса.")]
        [Min(0f)] public float SpreadHeat = 0.35f;

        [Tooltip("Наскільки за секунду холоне вузол, що не горить.")]
        [Min(0f)] public float HeatDecay = 0.05f;

        [Tooltip("Висота над вузлом, на якій перевіряється, чи не заважає стіна поширенню, м.")]
        [Min(0f)] public float BlockCheckHeight = 1f;

        [Header("Раунд")]
        [Tooltip("Скільки вузлів сервер підпалює на старті раунду.")]
        [Min(0)] public int SeedCount = 2;

        [Header("Візуал (локально)")]
        [Tooltip("Максимум одночасних ефектів полум'я — найближчі до камери вузли.")]
        [Range(1, 32)] public int MaxFlameVfx = 12;

        [Tooltip("Максимум точкових джерел світла від вогню (без тіней).")]
        [Range(0, 4)] public int MaxFireLights = 2;
    }
}
