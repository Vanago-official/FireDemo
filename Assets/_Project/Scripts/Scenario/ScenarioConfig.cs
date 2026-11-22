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
        [Min(0f)] public float ExplosionDelay = 10f;
        [Tooltip("Скільки вузлів вогню підпалює вибух (у квартирі за вікном).")]
        [Range(1, 12)] public int IgniteCount = 5;
        [Tooltip("Радіус пошуку вузла вогню біля кожної точки підпалу, м.")]
        [Min(0.5f)] public float IgniteRadius = 2.5f;
        [Tooltip("Сила тремтіння камери гравця одразу після вибуху (0..1).")]
        [Range(0f, 1f)] public float ExplosionShake = 1f;
        [Tooltip("Швидкість згасання тремтіння, 1/с.")]
        [Min(0.1f)] public float ShakeFade = 1.5f;

        [Header("Шахед")]
        [Tooltip("За скільки секунд до вибуху з'являється звук і шахед починає підліт.")]
        [Min(0f)] public float ApproachDuration = 7f;
        [Tooltip("Траєкторія — крива Безьє в площині «назовні від вікна / вгору» відносно точки вибуху, м. " +
            "Старт далеко за спинами гравців, дві контрольні точки, фініш — у вікні.")]
        public Vector2 FlightStart = new(280f, 30f);
        public Vector2 FlightControlA = new(110f, 32f);
        public Vector2 FlightControlB = new(45f, 29f);
        [Tooltip("Наскільки вглиб за точку вибуху (у квартиру) влітає шахед, м.")]
        [Min(0f)] public float FlightEndDepth = 1.5f;
        [Tooltip("Розгін у пікіруванні: 1 — рівна швидкість, більше — повільніше на початку, швидше в кінці.")]
        [Range(1f, 2f)] public float FlightAcceleration = 1.25f;
        [Tooltip("Гучність гудіння: на початку підльоту і в мить влучання.")]
        [Range(0f, 1f)] public float BuzzVolumeStart = 0.03f;
        [Range(0f, 1f)] public float BuzzVolumeEnd = 1f;
        [Tooltip("Як швидко наростає гучність (степінь прогресу підльоту).")]
        [Range(1f, 5f)] public float BuzzVolumePower = 2.5f;
        [Tooltip("Висота тону гудіння: на початку і в кінці підльоту (ефект наближення).")]
        public Vector2 BuzzPitch = new(0.92f, 1.1f);

        [Header("Спалах вибуху")]
        [Tooltip("Пікова яскравість світла вибуху.")]
        [Min(0f)] public float FlashIntensity = 120f;
        [Tooltip("Дальність світла вибуху, м (освітлює вулицю).")]
        [Min(1f)] public float FlashRange = 90f;
        [Tooltip("Колір світла: спалах → вогонь → жар (за часом від вибуху, 0..1 = 0..FlashDuration).")]
        public Gradient FlashColor = DefaultFlashColor();
        [Tooltip("Скільки триває спалах світла, с.")]
        [Min(0.1f)] public float FlashDuration = 4f;
        [Tooltip("Колір, у який фарбується вулиця (ambient і сонце).")]
        public Color StreetTint = new(1f, 0.35f, 0.08f);
        [Tooltip("Наскільки сильно вулиця фарбується в StreetTint одразу після вибуху (0..1).")]
        [Range(0f, 1f)] public float StreetTintStrength = 0.85f;
        [Tooltip("Скільки секунд вулиця повертається до звичайного кольору.")]
        [Min(0.1f)] public float StreetTintDuration = 5f;
        [Tooltip("Повноекранний спалах: колір і непрозорість на піку.")]
        public Color ScreenFlashColor = new(1f, 0.85f, 0.55f, 0.9f);
        [Tooltip("Залишковий теплий відтінок екрана після спалаху.")]
        public Color ScreenGlowColor = new(1f, 0.3f, 0.05f, 0.3f);

        [Header("Реакція")]
        [Tooltip("Скільки після вибуху гравці стоять без керування до катсцени, с.")]
        [Min(0f)] public float ReactionDuration = 1.6f;

        [Header("Катсцена")]
        [Tooltip("Тривалість кадрів катсцени, с. Кадри (точки камери) — у CutsceneCamera в сцені, у тому ж порядку.")]
        public float[] ShotDurations = { 6f, 5.5f, 4f };
        [Tooltip("Кадр, у якому приїжджають машини (індекс у ShotDurations).")]
        [Min(0)] public int ArrivalShot = 1;
        [Tooltip("Кадр, у якому з'являються огородження.")]
        [Min(0)] public int BarrierShot = 2;
        [Tooltip("Кадр-повтор вибуху в сповільненні (−1 — без повтору).")]
        public int ReplayShot = 0;
        [Tooltip("Швидкість частинок під час повтору вибуху (1 — звичайна).")]
        [Range(0.05f, 1f)] public float ReplaySpeed = 0.3f;
        [Tooltip("Частка кадру-повтору, за яку шахед сповільнено долітає до вікна (далі — вибух).")]
        [Range(0f, 0.9f)] public float ReplayLead = 0.3f;
        [Tooltip("Яку частку траєкторії (останню) показує повтор.")]
        [Range(0.01f, 0.5f)] public float ReplayFlightSpan = 0.12f;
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

        static Gradient DefaultFlashColor()
        {
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.95f, 0.8f), 0f),
                    new GradientColorKey(new Color(1f, 0.7f, 0.2f), 0.08f),
                    new GradientColorKey(new Color(1f, 0.35f, 0.05f), 0.35f),
                    new GradientColorKey(new Color(0.8f, 0.1f, 0.02f), 1f),
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }
    }
}
