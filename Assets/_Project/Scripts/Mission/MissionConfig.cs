using UnityEngine;

namespace FireDemo.Mission
{
    /// <summary>Налаштування місії: етапи, таймери спуску, поразка й перемотка, фінал, удар ракети.</summary>
    [CreateAssetMenu(fileName = "MissionConfig", menuName = "FireDemo/Mission Config")]
    public sealed class MissionConfig : ScriptableObject
    {
        [Header("Будинок")]
        [Tooltip("Висота поверху, м (як у StreetConfig).")]
        [Min(2.5f)] public float FloorHeight = 3.6f;
        [Tooltip("Номер даху як «поверху» (5 поверхів + дах = 6).")]
        [Range(2, 12)] public int RoofFloor = 6;
        [Tooltip("Поверх зараховано, коли гравець спустився нижче підлоги поверху вище на стільки метрів (≈ 2/3 маршу).")]
        [Min(0f)] public float FloorMargin = 2.2f;

        [Header("Вступ")]
        [Tooltip("Якщо вступ не повідомив про влучання ракети — етап «Поверхи» за стільки секунд від старту раунду.")]
        [Min(5f)] public float IntroFallback = 60f;

        [Header("Спуск під ракетами")]
        [Tooltip("Час на кожен відрізок спуску, с: дах→5, 5→4, 4→3, 3→2, 2→1, 1→вулиця. Таймер скидається на кожному поверсі. " +
            "3→2 — довше: на 3-му поверсі завал.")]
        public float[] SegmentTimes = { 11f, 11f, 11f, 22f, 11f, 11f };
        [Tooltip("Запас на першу рацію (кіт знайдено → ракети), с — додається до першого відрізка.")]
        [Min(0f)] public float FirstSegmentLead = 8f;
        [Tooltip("Через скільки секунд після «кіт знайдено» оператор каже про ракети (один раз).")]
        [Min(0f)] public float MissileWarningDelay = 3f;
        [Tooltip("Тікати таймером з цього залишку, с.")]
        [Min(0f)] public float TickFrom = 5f;
        [Tooltip("Від «поверх пройдено» до влучання, с: стільки чути свист ракети.")]
        [Min(0.3f)] public float StrikeDelay = 1.6f;
        [Tooltip("Скільки ракету видно в польоті до влучання, с (не більше за StrikeDelay).")]
        [Min(0.1f)] public float StrikeFlight = 0.7f;
        [Tooltip("Радіус кулі вибуху ракети, м.")]
        [Min(0.5f)] public float StrikeBlastSize = 12f;
        [Tooltip("Тремтіння камери від ракети поруч (1 — звичайний максимум, більше — підсилене).")]
        [Min(0f)] public float StrikeShake = 3.5f;
        [Tooltip("Скільки триває тремтіння від ракети, с.")]
        [Min(0.1f)] public float StrikeShakeSeconds = 2f;
        [Tooltip("Червоний спалах на весь екран при влучанні ракети: найбільша непрозорість 0..1.")]
        [Range(0f, 1f)] public float StrikeRedAlpha = 0.8f;
        [Tooltip("Скільки тане червоний екран, с.")]
        [Min(0.1f)] public float StrikeRedSeconds = 2.5f;
        [Tooltip("Тривалість кулі вибуху, с.")]
        [Min(0.2f)] public float StrikeBlastDuration = 2.2f;

        [Header("Поразка й перемотка")]
        [Tooltip("Катсцена: ракета влучає в поверх з гравцем, с.")]
        [Min(0.5f)] public float GameOverStrike = 3f;
        [Tooltip("Екран GAME OVER, с.")]
        [Min(0.5f)] public float GameOverScreen = 2.5f;
        [Tooltip("Перемотка плівки, с.")]
        [Min(0.5f)] public float GameOverRewind = 3f;
        [Tooltip("Поразка, бо всі лежать: екран GAME OVER (без ракети й перемотки), с — потім чекпойнт або рестарт.")]
        [Min(0.5f)] public float KnockoutScreen = 4f;

        [Header("Чекпойнти спуску")]
        [Tooltip("Безпечна точка гравця — лише коли під ногами є земля не далі за цю відстань, м.")]
        [Min(0.1f)] public float CheckpointGroundProbe = 0.6f;
        [Tooltip("За скільки секунд до кінця екрана поразки гравці вже встають на чекпойнті: світ відкочується, коли вони там " +
                 "(інакше рукав, шнур і тригери спрацювали б на старі місця гравців).")]
        [Min(0f)] public float CheckpointReviveLead = 0.6f;
        [Tooltip("Гравець далі за це від чекпойнта в мить відкату, м — ставимо ще раз.")]
        [Min(0.1f)] public float CheckpointSnapDistance = 0.75f;

        [Header("Фінал")]
        [Tooltip("Кіт вважається у швидкій у цьому радіусі від точки швидкої, м.")]
        [Min(0.5f)] public float AmbulanceRadius = 3f;
        [Tooltip("Репліка «відбій» після початку фіналу, с.")]
        [Min(0f)] public float AllClearVoiceDelay = 2.5f;
        [Tooltip("Екран «Дякую за гру» — через стільки секунд після кінця фінальної катсцени.")]
        [Min(0f)] public float ThanksDelay = 1f;

        [Header("Збереження")]
        [Tooltip("Скільки показувати плашку «Збережено», с (разом із появою й згасанням).")]
        [Min(0.5f)] public float SaveToastSeconds = 2.5f;

        [Header("Кіт")]
        [Tooltip("Як часто нявкає кіт у руках, с (діапазон).")]
        public Vector2 MeowInterval = new(4f, 9f);
    }
}
