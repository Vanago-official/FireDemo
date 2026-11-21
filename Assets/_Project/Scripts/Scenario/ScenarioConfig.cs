using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Налаштування вступу раунду: вибух, реакція гравців, катсцена (приїзд машин, огородження), повернення.
    /// </summary>
    [CreateAssetMenu(fileName = "ScenarioConfig", menuName = "FireDemo/Scenario Config")]
    public sealed class ScenarioConfig : ScriptableObject
    {
        [Header("Вибух")]
        [Tooltip("Через скільки секунд після старту раунду вибухає.")]
        [Min(0f)] public float ExplosionDelay = 3f;
        [Tooltip("Скільки вузлів вогню підпалює вибух (у квартирі за вікном).")]
        [Range(1, 12)] public int IgniteCount = 5;
        [Tooltip("Радіус пошуку вузла вогню біля кожної точки підпалу, м.")]
        [Min(0.5f)] public float IgniteRadius = 2.5f;
        [Tooltip("Сила тремтіння камери гравця одразу після вибуху (0..1).")]
        [Range(0f, 1f)] public float ExplosionShake = 0.8f;
        [Tooltip("Швидкість згасання тремтіння, 1/с.")]
        [Min(0.1f)] public float ShakeFade = 1.5f;

        [Header("Реакція")]
        [Tooltip("Скільки після вибуху гравці стоять без керування до катсцени, с.")]
        [Min(0f)] public float ReactionDuration = 1.6f;

        [Header("Катсцена")]
        [Tooltip("Тривалість кадрів катсцени, с. Кадри (точки камери) — у CutsceneCamera в сцені, у тому ж порядку.")]
        public float[] ShotDurations = { 4.5f, 5.5f, 4f };
        [Tooltip("Кадр, у якому приїжджають машини (індекс у ShotDurations).")]
        [Min(0)] public int ArrivalShot = 1;
        [Tooltip("Кадр, у якому з'являються огородження.")]
        [Min(0)] public int BarrierShot = 2;
        [Tooltip("Кадр-повтор вибуху в сповільненні (−1 — без повтору).")]
        public int ReplayShot = 0;
        [Tooltip("Швидкість частинок під час повтору вибуху (1 — звичайна).")]
        [Range(0.05f, 1f)] public float ReplaySpeed = 0.3f;
        [Tooltip("Камера повертається з останнього кадру в голову гравця, с.")]
        [Min(0.1f)] public float ReturnDuration = 1.2f;

        [Header("Машини й огородження")]
        [Tooltip("Звідки (м позаду місця стоянки, проти напрямку руху) заїжджають машини.")]
        [Min(5f)] public float VehicleTravel = 90f;
        [Tooltip("Запізнення кожної машини (частка кадру приїзду) у порядку StreetLevelBuilder.VehiclePaths " +
            "(пожежна, швидка). Швидка стоїть попереду в тій самій смузі — тож вона має приїхати першою, інакше проїде крізь пожежну.")]
        public float[] ArrivalLags = { 0.3f, 0f };
        [Tooltip("З якої глибини під землею піднімаються огородження, м.")]
        [Min(0.1f)] public float BarrierRise = 1.4f;
        [Tooltip("Наскільки кожне наступне огородження відстає (частка кадру).")]
        [Range(0f, 0.2f)] public float BarrierStagger = 0.05f;
    }
}
