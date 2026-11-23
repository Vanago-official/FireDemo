using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>Параметри сокири: удар, шкода, розрив гідранта, кидок із закрутом.</summary>
    [CreateAssetMenu(fileName = "AxeConfig", menuName = "FireDemo/Axe Config")]
    public sealed class AxeConfig : ScriptableObject
    {
        [Header("Удар")]
        [Tooltip("Дальність удару від очей, м.")]
        [Min(0.5f)] public float Reach = 2.2f;

        [Tooltip("Пауза між ударами, с.")]
        [Min(0.1f)] public float SwingCooldown = 0.8f;

        [Tooltip("Тривалість анімації змаху, с.")]
        [Min(0.05f)] public float SwingDuration = 0.55f;

        [Tooltip("Віддача сокири від влучання, с.")]
        [Min(0.05f)] public float RecoilDuration = 0.3f;

        [Tooltip("Трус камери того, хто влучив (0..1).")]
        [Range(0f, 1f)] public float HitShake = 0.22f;

        [Tooltip("Імпульс у предмет чи стулку, куди влучив змах, Н·с (ящик 15 кг відлітає на метр-два).")]
        [Min(0f)] public float HitImpulse = 45f;

        [Tooltip("Змах згори вниз штовхає предмет уперед, а не в підлогу: вертикальна складова напрямку не нижча за цю.")]
        [Range(-1f, 1f)] public float HitLift = 0.2f;

        [Header("Шкода гравцю")]
        [Tooltip("Удар лишає таку частку максимального здоров'я (0.3 = 30%).")]
        [Range(0f, 1f)] public float LeaveHealthFraction = 0.3f;

        [Tooltip("Якщо здоров'я вже не більше цієї частки — удар добиває (0.4 = 40%).")]
        [Range(0f, 1f)] public float KillAtOrBelowFraction = 0.4f;

        [Tooltip("Нокдаун від удару, с.")]
        [Min(0.1f)] public float KnockSeconds = 1f;

        [Tooltip("Поштовх від того, хто б'є, м/с.")]
        [Min(0f)] public float KnockImpulse = 5f;

        [Header("Гідрант")]
        [Tooltip("Шанс розірвати гідрант одним ударом.")]
        [Range(0f, 1f)] public float HydrantBurstChance = 0.3f;

        [Header("Кидок")]
        [Tooltip("З такої швидкості кидок — «бойовий»: закрут і удар при влучанні, м/с.")]
        [Min(0f)] public float ThrowMinSpeed = 6f;

        [Tooltip("Швидкість обертання «через голову», рад/с.")]
        [Min(0f)] public float ThrowSpin = 20f;

        [Tooltip("Скільки секунд після кидка влучання ще рахується ударом.")]
        [Min(0.1f)] public float ThrowHitWindow = 3f;

        [Tooltip("Мінімальна швидкість удару кинутої сокири об ціль, м/с.")]
        [Min(0f)] public float ThrowHitMinSpeed = 4f;

        [Tooltip("Перші секунди після кидка сокира не б'є кидача (щоб не влучити, щойно вилетіла з рук). Потім — б'є: кинув угору — впала на голову.")]
        [Min(0f)] public float ThrowerGraceSeconds = 0.3f;
    }
}
