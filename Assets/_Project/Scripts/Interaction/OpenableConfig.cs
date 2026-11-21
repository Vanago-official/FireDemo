using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>Спільні налаштування дверей, вікон і шафок: стулка на пружинному шарнірі.</summary>
    [CreateAssetMenu(fileName = "OpenableConfig", menuName = "FireDemo/Openable Config")]
    public sealed class OpenableConfig : ScriptableObject
    {
        [Tooltip("Жорсткість пружини шарніра (E — відчинити/зачинити), 1/с².")]
        [Min(1f)] public float Stiffness = 60f;
        [Tooltip("Згасання, 1/с. Менше — довше гойдається.")]
        [Min(0f)] public float Damping = 7f;
        [Tooltip("Жорсткість, поки стулку тягнуть рукою (ЛКМ), 1/с².")]
        [Min(1f)] public float GrabStiffness = 120f;
        [Tooltip("Відскок від упору (0 — глухо, 1 — пружно).")]
        [Range(0f, 1f)] public float Bounce = 0.35f;
        [Tooltip("Найбільша кутова швидкість, градусів/с.")]
        [Min(10f)] public float MaxSpeed = 720f;

        [Header("Тягнути рукою (ЛКМ)")]
        [Tooltip("Найближче до очей, де тримаєш стулку, м.")]
        [Min(0.3f)] public float GrabMinDistance = 0.8f;
        [Tooltip("Рука далі за це від точки захоплення — стулка вислизає, м.")]
        [Min(0.3f)] public float GrabBreakDistance = 1.5f;
        [Tooltip("Без оновлень прицілу довше за це — відпустити, с.")]
        [Min(0.1f)] public float GrabTimeout = 0.5f;

        [Header("Підйомні вікна")]
        [Tooltip("Швидкість стулки підйомного вікна, м/с.")]
        [Min(0.1f)] public float WindowSlideSpeed = 1.6f;

        [Header("Удари")]
        [Tooltip("Умовна маса стулки для ударів, кг: легші двері відлітають сильніше.")]
        [Min(0.5f)] public float LeafMass = 20f;
        [Tooltip("Слабші удари ігноруються, Н·с.")]
        [Min(0f)] public float MinHitImpulse = 1f;

        [Header("Мережа")]
        [Tooltip("Кут шлемо, коли змінився більше за це, градуси.")]
        [Min(0.01f)] public float SyncThreshold = 0.5f;
        [Tooltip("Клієнт згладжує кут до серверного, 1/с.")]
        [Min(1f)] public float ClientSmoothing = 20f;
    }
}
