using UnityEngine;

namespace FireDemo.Mission
{
    /// <summary>Налаштування місії: етапи, таймери спуску, поразка й перемотка, фінал, удар шахеда.</summary>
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

        [Header("Спуск під шахедами")]
        [Tooltip("Час на кожен відрізок спуску, с: дах→5, 5→4, 4→3, 3→2, 2→1, 1→вулиця.")]
        public float[] SegmentTimes = { 40f, 35f, 35f, 30f, 30f, 30f };
        [Tooltip("Запас на першу рацію (кіт знайдено → шахеди), с — додається до першого відрізка.")]
        [Min(0f)] public float FirstSegmentLead = 5f;
        [Tooltip("Через скільки секунд після «кіт знайдено» оператор каже про шахеди.")]
        [Min(0f)] public float ShahedWarningDelay = 3f;
        [Tooltip("Тікати таймером з цього залишку, с.")]
        [Min(0f)] public float TickFrom = 10f;
        [Tooltip("Скільки летить шахед, видимий до влучання, с.")]
        [Min(0.3f)] public float StrikeFlight = 2.5f;
        [Tooltip("Точок підпалу на знищеному поверсі.")]
        [Range(0, 12)] public int StrikeIgniteCount = 5;
        [Tooltip("Радіус кулі вибуху шахеда, м.")]
        [Min(0.5f)] public float StrikeBlastSize = 4f;
        [Tooltip("Тривалість кулі вибуху, с.")]
        [Min(0.2f)] public float StrikeBlastDuration = 2.2f;

        [Header("Поразка й перемотка")]
        [Tooltip("Катсцена: шахед влітає в поверх з гравцем, с.")]
        [Min(0.5f)] public float GameOverStrike = 3f;
        [Tooltip("Екран GAME OVER, с.")]
        [Min(0.5f)] public float GameOverScreen = 2.5f;
        [Tooltip("Перемотка плівки, с.")]
        [Min(0.5f)] public float GameOverRewind = 3f;

        [Header("Фінал")]
        [Tooltip("Кіт вважається у швидкій у цьому радіусі від точки швидкої, м.")]
        [Min(0.5f)] public float AmbulanceRadius = 3f;
        [Tooltip("Репліка «відбій» після початку фіналу, с.")]
        [Min(0f)] public float AllClearVoiceDelay = 2.5f;
        [Tooltip("Екран «Дякую за гру» — через стільки секунд після кінця фінальної катсцени.")]
        [Min(0f)] public float ThanksDelay = 1f;

        [Header("Кіт")]
        [Tooltip("Як часто нявкає кіт у руках, с (діапазон).")]
        public Vector2 MeowInterval = new(4f, 9f);
    }
}
