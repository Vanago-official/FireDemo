using UnityEngine;

namespace FireDemo.Rescue
{
    /// <summary>Налаштування NPC, яких треба «врятувати» (поверхи 3–5): характер, бійка, нокаут, перенесення.</summary>
    [CreateAssetMenu(fileName = "RescueConfig", menuName = "FireDemo/Rescue Config")]
    public sealed class RescueConfig : ScriptableObject
    {
        [Header("Характер")]
        [Tooltip("З якої відстані до гравця NPC починає відмовлятися йти, м.")]
        [Min(0.5f)] public float RefuseRadius = 4f;
        [Tooltip("Пауза між репліками відмови, с.")]
        [Min(0.5f)] public float RefuseCooldown = 5f;
        [Tooltip("Скільки разів можна вмовляти (E), перш ніж NPC кинеться битися.")]
        [Min(1)] public int AnnoyanceToFight = 2;
        [Tooltip("Без контакту з гравцем стільки секунд — NPC заспокоюється (знову в шоці).")]
        [Min(1f)] public float CalmDownSeconds = 8f;
        [Tooltip("Поштовх тілом (гравець врізався) з імпульсом від цього — провокація, Н·с.")]
        [Min(0f)] public float ShoveProvokeImpulse = 25f;

        [Header("Бійка")]
        [Tooltip("Швидкість, з якою NPC іде на гравця, м/с.")]
        [Min(0.1f)] public float ChaseSpeed = 2.4f;
        [Tooltip("Як далеко від свого місця NPC може відійти, м.")]
        [Min(1f)] public float LeashRadius = 7f;
        [Tooltip("Дальність удару кулаком, м (від центру до центру).")]
        [Min(0.3f)] public float PunchRange = 1.3f;
        [Tooltip("Пауза між ударами, с.")]
        [Min(0.2f)] public float PunchInterval = 1.3f;
        [Tooltip("Замах перед влучанням, с (гравець встигає відскочити).")]
        [Min(0f)] public float PunchWindup = 0.35f;
        [Tooltip("Шкода гравцю за удар, HP.")]
        [Min(0f)] public float PunchDamage = 9f;
        [Tooltip("Кожен N-й удар серії збиває гравця з ніг (0 — ніколи).")]
        [Min(0)] public int PunchKnockEvery = 4;
        [Tooltip("Поштовх при збиванні, м/с.")]
        [Min(0f)] public float PunchKnockPush = 4f;
        [Min(0.1f)] public float PunchKnockSeconds = 1.2f;
        [Tooltip("Тремтіння камери від удару 0..1.")]
        [Range(0f, 1f)] public float PunchShake = 0.35f;
        [Tooltip("Шанс відскочити вбік, коли гравець поруч (на кожен удар).")]
        [Range(0f, 1f)] public float DodgeChance = 0.35f;
        [Tooltip("Швидкість відскоку, м/с.")]
        [Min(0f)] public float DodgeSpeed = 3.5f;
        [Min(0.05f)] public float DodgeSeconds = 0.35f;

        [Header("Витримка")]
        [Tooltip("Скільки «шкоди» витримує до нокауту (удар кулаком — 1).")]
        [Min(0.5f)] public float Endurance = 5f;
        [Tooltip("Удар з імпульсом від цього (сокира) — важкий, Н·с.")]
        [Min(0f)] public float HeavyStrikeImpulse = 40f;
        [Tooltip("Шкода важкого удару (сокира).")]
        [Min(0f)] public float HeavyStrikeDamage = 2.5f;
        [Tooltip("Кинутий предмет влучив зі швидкістю від цієї — це удар, м/с.")]
        [Min(0.5f)] public float ThrownHitSpeed = 7f;
        [Tooltip("Без тями стільки секунд — прокидається і знову б'ється.")]
        [Min(1f)] public float WakeSeconds = 25f;

        [Header("Тіло без тями")]
        [Tooltip("Маса млявого тіла, кг. Мала — щоб пожежник підняв і викинув у вікно (комедійна фізика).")]
        [Min(1f)] public float KnockedMass = 18f;
        [Tooltip("Поштовх від удару, що вирубив, м/с.")]
        [Min(0f)] public float KnockoutPush = 3f;
        [Tooltip("Пружина руки при перенесенні.")]
        [Min(1f)] public float GrabStiffness = 160f;
        [Min(0f)] public float GrabDamping = 14f;
        [Min(1f)] public float GrabMaxForce = 600f;
        [Min(0f)] public float GrabAngularDamping = 4f;
        [Tooltip("Відстань тримання перед очима, м.")]
        [Min(0.5f)] public float CarryDistance = 1.6f;
        [Tooltip("Зачепилося далі за це — вислизає з рук, м.")]
        [Min(0.5f)] public float CarryBreakDistance = 3f;
        [Tooltip("Без оновлень прицілу стільки секунд — відпускаємо.")]
        [Min(0.1f)] public float CarryTimeout = 0.5f;

        [Header("Порятунок")]
        [Tooltip("Корпус будинку в плані (x, z): мін.")]
        public Vector2 BuildingMin = new(11f, -15f);
        [Tooltip("Корпус будинку в плані (x, z): макс.")]
        public Vector2 BuildingMax = new(31f, 15f);
        [Tooltip("Наскільки нижче підлоги свого поверху треба впасти поза корпусом, м.")]
        [Min(0.5f)] public float RescueDrop = 2f;
        [Tooltip("Після вильоту з вікна — зникнути, коли приземлився, або не пізніше, с.")]
        [Min(0.5f)] public float VanishAfter = 4f;

        [Header("Репліки (субтитри; звук — SoundId VoiceNpc*)")]
        public string SpeakerName = "Мешканець";
        public string[] RefuseLines =
        {
            "Я нікуди не піду!", "Не чіпайте мене!", "Відчепіться, я в шоці!", "Це мій дім, я лишаюся!", "Ідіть геть!",
        };
        public string[] FightLines = { "На тобі!", "Я тебе зараз!", "Геть!" };
        public string[] HurtLines = { "Ай!", "Ой!", "Відпусти!" };
        [Tooltip("Субтитри показуємо, якщо локальний гравець ближче, м.")]
        [Min(1f)] public float SubtitleRadius = 14f;
        [Tooltip("Скільки секунд показувати субтитр.")]
        [Min(0.5f)] public float SubtitleSeconds = 2.2f;
    }
}
