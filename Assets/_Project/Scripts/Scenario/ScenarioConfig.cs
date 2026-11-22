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
        [Min(0f)] public float ApproachDuration = 4.5f;
        [Tooltip("Траєкторія — крива Безьє в площині «назовні від вікна / вгору» відносно точки вибуху, м. " +
            "Старт далеко за спинами гравців, дві контрольні точки, фініш — у вікні.")]
        public Vector2 FlightStart = new(430f, 48f);
        public Vector2 FlightControlA = new(170f, 50f);
        public Vector2 FlightControlB = new(55f, 34f);
        [Tooltip("Наскільки вглиб за точку вибуху (у квартиру) влітає шахед, м.")]
        [Min(0f)] public float FlightEndDepth = 1.5f;
        [Tooltip("Розгін у пікіруванні: 1 — рівна швидкість, більше — повільніше на початку, швидше в кінці.")]
        [Range(1f, 2.5f)] public float FlightAcceleration = 1.7f;
        [Tooltip("За скільки секунд до влучання шахед свистить у пікіруванні.")]
        [Min(0f)] public float DiveLead = 0.75f;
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

        [Header("Вогняна куля (мультяшні клуби)")]
        [Tooltip("Розмір вогняної кулі, м (діаметр найбільшого клубу).")]
        [Min(0.5f)] public float FireballSize = 5f;
        [Tooltip("Наскільки клуби розлітаються від вікна, м.")]
        [Min(0f)] public float FireballSpread = 3.5f;
        [Tooltip("Наскільки клуби піднімаються за життя, м.")]
        [Min(0f)] public float FireballRise = 5f;
        [Tooltip("Скільки клуб горить (далі — дим), с.")]
        [Min(0.05f)] public float FireballHeatTime = 1.1f;
        [Tooltip("Скільки живе клуб (вогонь → дим → лопається), с.")]
        [Min(0.1f)] public float FireballLifetime = 3.4f;
        [Tooltip("Колір клубу від гарячого (0) до холодного диму (1).")]
        public Gradient FireballColor = DefaultFireballColor();
        [Tooltip("Колір контуру клубів.")]
        public Color FireballOutline = new(0.12f, 0.04f, 0.02f);
        [Tooltip("Товщина контуру (частка розміру клубу).")]
        [Range(0f, 0.3f)] public float FireballOutlineWidth = 0.08f;
        [Tooltip("Вторинні вибухи з сусідніх вікон: (зсув уздовж фасаду, м; запізнення, с; масштаб).")]
        public Vector3[] SecondaryBlasts = { new(2.5f, 0.35f, 0.55f), new(-2.5f, 0.8f, 0.45f) };
        [Tooltip("Куди перекошений викид (x — уздовж фасаду, y — угору; частки напрямку). Нуль — симетрична куля.")]
        public Vector2 FireballBias = new(0.35f, 0.45f);
        [Tooltip("Наскільки клуби «кипять» (нерівномірно розтягуються), частка розміру.")]
        [Range(0f, 0.5f)] public float FireballBoil = 0.22f;
        [Tooltip("Наскільки далі за решту відлітають клапті, що відірвались (множник).")]
        [Min(1f)] public float TatterReach = 2.6f;
        [Tooltip("Довжина язиків полум'я, м.")]
        [Min(0.5f)] public float SpikeLength = 7f;
        [Tooltip("Товщина язика біля основи, м.")]
        [Min(0.05f)] public float SpikeWidth = 1.1f;
        [Tooltip("Скільки живе язик (вистрілює, рветься, втягується), с.")]
        [Min(0.05f)] public float SpikeTime = 0.55f;
        [Tooltip("Швидкість палаючих уламків, м/с (мін, макс).")]
        public Vector2 EmberSpeed = new(9f, 17f);
        [Tooltip("Скільки летить палаючий уламок, с.")]
        [Min(0.2f)] public float EmberLifetime = 2.6f;
        [Tooltip("Розмір палаючого уламка (вогню навколо нього), м.")]
        [Min(0.05f)] public float EmberSize = 0.7f;
        [Tooltip("Шапка диму над вибухом: розмір клубу, м; коли з'являється і скільки живе, с.")]
        [Min(0.5f)] public float CapSize = 6.5f;
        [Min(0f)] public float CapDelay = 0.55f;
        [Min(0.5f)] public float CapLifetime = 7f;
        [Tooltip("Колір шапки диму.")]
        public Color CapColor = new(0.17f, 0.15f, 0.15f);
        [Tooltip("Радіус ударної хвилі по фасаду, м.")]
        [Min(0.5f)] public float ShockwaveRadius = 16f;
        [Tooltip("Скільки триває ударна хвиля, с.")]
        [Min(0.05f)] public float ShockwaveDuration = 0.5f;

        [Header("Вибиті вікна")]
        [Tooltip("Вікна ближче за цей радіус від точки вибуху вибиває хвилею, м.")]
        [Min(0f)] public float WindowBreakRadius = 4.6f;
        [Tooltip("Швидкість хвилі, що б'є вікна, м/с (дальші б'ються пізніше).")]
        [Min(1f)] public float WindowBreakWaveSpeed = 40f;
        [Tooltip("Сила удару по вікну (куди летить скло), м/с.")]
        [Min(0f)] public float WindowBreakPush = 6f;

        [Header("Шматок фасаду")]
        [Tooltip("Швидкість назовні від стіни, м/с (мін, макс).")]
        public Vector2 ChunkOutwardSpeed = new(5f, 10f);
        [Tooltip("Швидкість угору, м/с (мін, макс).")]
        public Vector2 ChunkUpSpeed = new(0.5f, 4f);
        [Tooltip("Розліт від центру вибуху вбік, м/с.")]
        [Min(0f)] public float ChunkSpread = 3f;
        [Tooltip("Обертання шматків, рад/с.")]
        [Min(0f)] public float ChunkSpin = 5f;
        [Tooltip("Висота вулиці для повтору падіння (локальні копії), м.")]
        public float ChunkGroundY = -0.1f;
        [Tooltip("Відскок копій у повторі від землі (0..1).")]
        [Range(0f, 0.9f)] public float ChunkBounce = 0.3f;

        [Header("Оглушення гравця")]
        [Tooltip("Наскільки розширюється поле зору від удару хвилі, градусів.")]
        [Min(0f)] public float FovKick = 16f;
        [Tooltip("Звук глухне до цієї частоти зрізу, Гц.")]
        [Min(100f)] public float DeafCutoff = 450f;
        [Tooltip("Скільки триває оглушення (включно з відновленням), с.")]
        [Min(0.1f)] public float DeafDuration = 4.5f;
        [Tooltip("Гучність писку у вухах.")]
        [Range(0f, 1f)] public float EarRingVolume = 0.35f;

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

        [Header("Мигалки й сирени")]
        [Tooltip("Період мигалки (дві спалахи з кожного боку), с.")]
        [Min(0.1f)] public float BeaconPeriod = 0.6f;
        [Tooltip("Яскравість світла мигалки.")]
        [Min(0f)] public float BeaconIntensity = 8f;
        [Tooltip("Дальність світла мигалки, м.")]
        [Min(0.5f)] public float BeaconRange = 12f;
        [Tooltip("Сирени звучать з початку катсцени; гучність наприкінці повернення камери (далі — тиша).")]
        [Range(0f, 1f)] public float SirenVolume = 0.9f;
        [Tooltip("За скільки секунд після початку катсцени сирени чутно на повну (наближаються).")]
        [Min(0.1f)] public float SirenFadeIn = 3f;

        static Gradient DefaultFireballColor()
        {
            var g = new Gradient();
            g.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.97f, 0.75f), 0f),
                    new GradientColorKey(new Color(1f, 0.78f, 0.18f), 0.15f),
                    new GradientColorKey(new Color(1f, 0.42f, 0.08f), 0.4f),
                    new GradientColorKey(new Color(0.7f, 0.14f, 0.05f), 0.65f),
                    new GradientColorKey(new Color(0.22f, 0.2f, 0.2f), 1f),
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }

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
