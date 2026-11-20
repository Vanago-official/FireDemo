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

        [Header("Удар рукою (ПКМ з порожніми руками)")]
        [Tooltip("Дальність удару від очей, м.")]
        [Min(0.3f)] public float PunchReach = 1.8f;
        [Tooltip("Пауза між ударами, с.")]
        [Min(0.05f)] public float PunchCooldown = 0.5f;
        [Tooltip("Імпульс у те, у що влучив кулак, Н·с (ящик 15 кг відсувається на пів метра, важке ледь хитається). Він же — сила удару по ламкому.")]
        [Min(0f)] public float PunchImpulse = 30f;
        [Tooltip("Удар згори вниз штовхає предмет уперед, а не в підлогу: вертикальна складова напрямку не нижча за цю (0.2 — трохи підкидає).")]
        [Range(-1f, 1f)] public float PunchLift = 0.2f;
        [Tooltip("Шкода гравцю за удар.")]
        [Min(0f)] public float PunchDamage = 5f;
        [Tooltip("Поштовх гравця від удару (без нокдауну), м/с.")]
        [Min(0f)] public float PunchPlayerPush = 3f;
        [Tooltip("За скільки секунд поштовх набирає швидкість (з інерцією, як віддача шланга), с.")]
        [Min(0.01f)] public float PunchPushSeconds = 0.08f;
        [Tooltip("Удари по тому самому гравцю з паузою, не довшою за цю, — одна серія, с.")]
        [Min(0f)] public float PunchComboWindow = 2f;
        [Tooltip("Котрий удар серії збиває з ніг (0 — жоден).")]
        [Min(0)] public int PunchComboKnock = 3;
        [Min(0.1f)] public float PunchKnockSeconds = 1f;
        [Tooltip("Тривалість анімації кулака, с.")]
        [Min(0.05f)] public float PunchDuration = 0.25f;
        [Tooltip("Наскільки кулак вилітає вперед, м.")]
        [Min(0f)] public float PunchFistTravel = 0.45f;
        [Tooltip("Поштовх камери того, хто б'є (і того, кого вдарили — удвічі сильніший).")]
        [Range(0f, 1f)] public float PunchShake = 0.15f;
    }
}
