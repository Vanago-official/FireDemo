using UnityEngine;

namespace FireDemo.Impact
{
    /// <summary>
    /// Числа ударів: кинуті й падаючі предмети, зіткнення гравців. Імпульс — Н·с (маса × швидкість удару).
    /// </summary>
    [CreateAssetMenu(fileName = "ImpactConfig", menuName = "FireDemo/Impact Config")]
    public sealed class ImpactConfig : ScriptableObject
    {
        [Header("Удар предметом")]
        [Tooltip("Повільніші зіткнення (м/с) — не удар: покладений чи штовхнутий предмет нікого не б'є.")]
        [Min(0f)] public float MinImpactSpeed = 4f;
        [Tooltip("З такого імпульсу удар починає ранити гравця, Н·с.")]
        [Min(0f)] public float PlayerDamageThreshold = 10f;
        [Tooltip("Здоров'я за кожен Н·с понад поріг.")]
        [Min(0f)] public float DamagePerImpulse = 1.2f;
        [Tooltip("Найбільша шкода від одного удару.")]
        [Min(0f)] public float MaxDamage = 40f;
        [Tooltip("З такого імпульсу удар збиває з ніг, Н·с.")]
        [Min(0f)] public float KnockImpulseThreshold = 25f;
        [Tooltip("Швидкість, яку отримує збитий гравець, м/с.")]
        [Min(0f)] public float KnockPush = 4f;
        [Min(0.1f)] public float KnockSeconds = 1f;
        [Tooltip("Найбільше «ударів сокирою» від одного удару предметом по ламкому.")]
        [Min(1)] public int MaxHitsPerImpact = 3;
        [Tooltip("Стільки секунд після кидка предмет не б'є того, хто кинув (кинув угору — впаде вже на голову).")]
        [Min(0f)] public float ThrowerGraceSeconds = 0.3f;
        [Tooltip("Повторний удар по тій самій цілі не раніше, ніж через, с (брязкіт об підлогу — не сотня ударів).")]
        [Min(0f)] public float TargetCooldown = 0.2f;

        [Header("Зіткнення гравців")]
        [Tooltip("Вбіг у товариша з такою швидкістю (м/с) — збиває його з ніг.")]
        [Min(0f)] public float BumpKnockSpeed = 6f;
        [Tooltip("Швидкість, яку отримує збитий товариш, на 1 м/с швидкості того, хто вбіг.")]
        [Min(0f)] public float BumpPushPerSpeed = 0.7f;
        [Min(0.1f)] public float BumpKnockSeconds = 1f;
        [Tooltip("Один гравець не може збити того самого частіше, с.")]
        [Min(0f)] public float BumpCooldown = 1.5f;
        [Tooltip("Маса гравця для поштовхів, кг.")]
        [Min(1f)] public float PlayerMass = 80f;
    }
}
