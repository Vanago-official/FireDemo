using UnityEngine;

namespace FireDemo.Jelly
{
    /// <summary>Параметри желе (squash &amp; stretch). Окремі асети для предметів і для гравця.</summary>
    [CreateAssetMenu(fileName = "JellyConfig", menuName = "FireDemo/Jelly Config")]
    public sealed class JellyConfig : ScriptableObject
    {
        [Header("Пружина")]
        [Tooltip("Жорсткість, 1/с². Частота коливань = √k / 2π (180 → ~2 Гц).")]
        [Min(1f)] public float Stiffness = 180f;

        [Tooltip("Загасання, 1/с. Менше — довше труситься.")]
        [Min(0f)] public float Damping = 6f;

        [Header("Удар")]
        [Tooltip("Зміна швидкості, менша за цю (м/с), — не удар (гравітація, плавний розгін).")]
        [Min(0f)] public float Threshold = 0.8f;

        [Tooltip("Пікове стиснення на кожен м/с понад поріг (0.05 = 5 %).")]
        [Min(0f)] public float Sensitivity = 0.05f;

        [Tooltip("Найбільша деформація (0.35 = 35 %).")]
        [Range(0.01f, 0.8f)] public float MaxDeform = 0.35f;

        [Tooltip("За скільки секунд опорна швидкість наздоганяє поточну. Більше — розгін теж трусить.")]
        [Min(0.01f)] public float FollowSeconds = 0.05f;

        [Tooltip("Згладжування заміру швидкості, с (прибирає тремтіння від різних частот фізики й кадрів).")]
        [Min(0f)] public float VelocitySmoothing = 0.02f;

        [Header("Інше")]
        [Tooltip("Предмет у руках трусить лише на цю частку (щоб не желювало від руху мишею).")]
        [Range(0f, 1f)] public float HeldScale = 0.25f;

        [Tooltip("Швидше за це (м/с) — телепорт (респавн), не удар.")]
        [Min(1f)] public float TeleportSpeed = 40f;

        [Tooltip("Деформація, меншу за цю, вважаємо спокоєм — меш малюється звичайно.")]
        [Min(1e-5f)] public float RestEpsilon = 0.002f;
    }
}
