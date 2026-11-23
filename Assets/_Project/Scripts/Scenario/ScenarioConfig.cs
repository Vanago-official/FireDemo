using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Налаштування вступу раунду: натовп, шахед, вибух-«гриб», ударна хвиля, реакція гравців, рація,
    /// катсцена (повтор, приїзд машин, люди вибігають з будинку), повернення керування.
    /// </summary>
    [CreateAssetMenu(fileName = "ScenarioConfig", menuName = "FireDemo/Scenario Config")]
    public sealed class ScenarioConfig : ScriptableObject
    {
        /// <summary>Версія значень за замовчуванням. Ассет зі старішою версією білдер скидає до нових типових значень.</summary>
        public const int CurrentVersion = 3;
        [HideInInspector] public int Version = CurrentVersion;

        [Header("Вибух")]
        [Tooltip("Через скільки секунд після старту раунду шахед влучає в будинок.")]
        [Min(0f)] public float ExplosionDelay = 11.5f;
        [Tooltip("Сила тремтіння камери гравця одразу після вибуху (0..1).")]
        [Range(0f, 1f)] public float ExplosionShake = 1f;
        [Tooltip("Швидкість згасання тремтіння, 1/с.")]
        [Min(0.1f)] public float ShakeFade = 1.2f;

        [Header("Підліт")]
        [Tooltip("За скільки секунд до вибуху чути гудіння і шахед починає видимий підліт.")]
        [Min(0f)] public float ApproachDuration = 6f;

        [Header("Балістична ракета (BallisticMissile; у вступі не використовується)")]
        [Tooltip("Старт ракети відносно точки влучання, м: (уздовж фасаду, угору, назовні від стіни).")]
        public Vector3 MissileStart = new(70f, 420f, 60f);
        [Tooltip("Контрольна точка кривої (робить траєкторію трохи дугою), м — у тій самій рамці.")]
        public Vector3 MissileControl = new(25f, 160f, 30f);
        [Tooltip("Наскільки вглиб будинку закінчується політ, м.")]
        [Min(0f)] public float MissileEndDepth = 2f;
        [Tooltip("Розгін: 1 — рівна швидкість, більше — повільніше на початку, швидше в кінці.")]
        [Range(1f, 3f)] public float MissileAcceleration = 1.35f;
        [Tooltip("Гучність свисту на початку і в мить влучання.")]
        public Vector2 WhistleVolume = new(0.25f, 1f);

        [Header("Натовп")]
        [Tooltip("Через скільки секунд після вибуху натовп завмирає, кричить і тікає (підльоту не помічає).")]
        [Min(0f)] public float CrowdAlertLead = 0.15f;
        [Tooltip("Скільки людина стоїть, задерши голову, перед тим як тікати, с (мін, макс).")]
        public Vector2 CrowdFreeze = new(0.5f, 1.1f);
        [Tooltip("Швидкість прогулянки, м/с (мін, макс).")]
        public Vector2 CrowdWalkSpeed = new(1.1f, 1.6f);
        [Tooltip("Швидкість втечі, м/с (мін, макс).")]
        public Vector2 CrowdRunSpeed = new(5.5f, 7.5f);
        [Tooltip("До якого |z| тікають (далі — зникають), м.")]
        [Min(10f)] public float CrowdFleeDistance = 48f;
        [Tooltip("Гучність гомону натовпу.")]
        [Range(0f, 1f)] public float CrowdMurmurVolume = 0.55f;
        [Tooltip("Через скільки секунд після вибуху з будинку починають вибігати люди.")]
        [Min(0f)] public float RunOutDelay = 11f;
        [Tooltip("Інтервал між людьми, що вибігають, с.")]
        [Min(0.05f)] public float RunOutInterval = 0.55f;
        [Tooltip("Скільки метрів біжать від будинку на вулицю, перш ніж звернути вздовж неї.")]
        [Min(1f)] public float RunOutDistance = 9f;

        [Header("Ударна хвиля по гравцях")]
        [Tooltip("Радіус, у якому хвиля збиває гравців з ніг, м.")]
        [Min(1f)] public float KnockRadius = 34f;
        [Tooltip("Поштовх біля вибуху і на краю радіуса, м/с.")]
        public Vector2 KnockImpulse = new(16f, 6f);
        [Tooltip("Скільки гравець лежить, с.")]
        [Min(0.1f)] public float KnockSeconds = 2.2f;
        [Tooltip("Швидкість хвилі по землі, м/с (дальніх збиває пізніше).")]
        [Min(1f)] public float KnockWaveSpeed = 70f;

        [Header("Шахед вступу")]
        [Tooltip("Траєкторія — крива Безьє в площині «назовні від вікна / вгору» відносно точки вибуху, м. " +
            "Старт далеко за спинами гравців, дві контрольні точки, фініш — у вікні.")]
        // Крутий кінець: будинки навпроти — до 33 м, шахед пікірує з-над їхніх дахів.
        public Vector2 FlightStart = new(430f, 95f);
        public Vector2 FlightControlA = new(150f, 95f);
        public Vector2 FlightControlB = new(20f, 62f);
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

        [Header("Гриб вибуху: ніжка і шапка")]
        [Tooltip("Висота, до якої піднімається шапка гриба, м (над точкою влучання).")]
        [Min(1f)] public float MushroomHeight = 13f;
        [Tooltip("За скільки секунд шапка піднімається на висоту.")]
        [Min(0.1f)] public float MushroomRiseTime = 2.2f;
        [Tooltip("Радіус кільця шапки на піку, м.")]
        [Min(0.5f)] public float MushroomCapRadius = 5f;
        [Tooltip("Наскільки ніжка зміщена назовні від стіни (на вулицю), м.")]
        [Min(0f)] public float MushroomOutset = 3f;

        [Header("Вогняна куля (мультяшні клуби)")]
        [Tooltip("Розмір вогняної кулі, м (діаметр найбільшого клубу).")]
        [Min(0.5f)] public float FireballSize = 5.5f;
        [Tooltip("Наскільки клуби розлітаються від вікна, м.")]
        [Min(0f)] public float FireballSpread = 3.5f;
        [Tooltip("Наскільки клуби піднімаються за життя, м.")]
        [Min(0f)] public float FireballRise = 5f;
        [Tooltip("Скільки клуб горить (далі — дим), с.")]
        [Min(0.05f)] public float FireballHeatTime = 1.1f;
        [Tooltip("Скільки живе клуб (вогонь → дим → лопається), с.")]
        [Min(0.1f)] public float FireballLifetime = 4.2f;
        [Tooltip("Колір клубу від гарячого (0) до холодного диму (1).")]
        public Gradient FireballColor = DefaultFireballColor();
        [Tooltip("Колір контуру клубів.")]
        public Color FireballOutline = new(0.12f, 0.04f, 0.02f);
        [Tooltip("Товщина контуру (частка розміру клубу).")]
        [Range(0f, 0.3f)] public float FireballOutlineWidth = 0.08f;
        [Tooltip("Вторинні вибухи з сусідніх вікон: (зсув уздовж фасаду, м; запізнення, с; масштаб).")]
        public Vector3[] SecondaryBlasts = { new(4f, 0.25f, 0.5f), new(-4f, 0.45f, 0.45f) };
        [Tooltip("Куди перекошений викид (x — уздовж фасаду, y — угору; частки напрямку). Нуль — симетрична куля.")]
        public Vector2 FireballBias = new(0.1f, 0.35f);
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
        [Min(0.5f)] public float CapSize = 4.2f;
        [Min(0f)] public float CapDelay = 0.25f;
        [Min(0.5f)] public float CapLifetime = 7.5f;
        [Tooltip("Колір шапки диму.")]
        public Color CapColor = new(0.17f, 0.15f, 0.15f);
        [Tooltip("Радіус кільця ударної хвилі по землі, м.")]
        [Min(0.5f)] public float ShockwaveRadius = 30f;
        [Tooltip("Скільки триває кільце ударної хвилі, с.")]
        [Min(0.05f)] public float ShockwaveDuration = 0.7f;

        [Header("Вибиті вікна")]
        [Tooltip("Вікна фасаду ближче за цю відстань уздовж фасаду від влучання вибиває хвилею, м.")]
        [Min(0f)] public float WindowBreakRadius = 20f;
        [Tooltip("Вибиває вікна поверхів від 1-го до цього включно.")]
        [Min(1)] public int WindowBreakMaxFloor = 4;
        [Tooltip("Кожне N-те вікно в зоні вціліє (0 — вибити всі). «Більшість», а не всі.")]
        [Min(0)] public int WindowSurviveEvery = 5;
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

        [Header("Рація")]
        [Tooltip("Через скільки секунд після кінця вступу (повернення керування) оператор каже, що сталося.")]
        [Min(0f)] public float RadioDelay = 1.5f;

        [Header("Реакція")]
        [Tooltip("Скільки після вибуху гравці лежать/стоять без керування до катсцени, с.")]
        [Min(0f)] public float ReactionDuration = 2f;

        [Header("Катсцена")]
        [Tooltip("Тривалість кадрів катсцени, с. Кадри (точки камери) — у CutsceneCamera в сцені, у тому ж порядку.")]
        public float[] ShotDurations = { 4.5f, 4.5f, 5f };
        [Tooltip("Кадр, у якому приїжджають машини (індекс у ShotDurations).")]
        [Min(0)] public int ArrivalShot = 1;
        [Tooltip("Кадр, у якому з'являються огородження.")]
        [Min(0)] public int BarrierShot = 2;
        [Tooltip("Кадр-повтор вибуху в сповільненні (−1 — без повтору).")]
        public int ReplayShot = 0;
        [Tooltip("Швидкість частинок під час повтору вибуху (1 — звичайна).")]
        [Range(0.05f, 1f)] public float ReplaySpeed = 0.3f;
        [Tooltip("Частка кадру-повтору, за яку шахед сповільнено долітає до будинку (далі — вибух).")]
        [Range(0f, 0.9f)] public float ReplayLead = 0.4f;
        [Tooltip("Яку частку траєкторії (останню) показує повтор.")]
        [Range(0.01f, 0.5f)] public float ReplayFlightSpan = 0.06f;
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
