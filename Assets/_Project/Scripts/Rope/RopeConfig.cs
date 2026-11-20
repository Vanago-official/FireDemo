using UnityEngine;

namespace FireDemo.Rope
{
    /// <summary>Параметри фізичних мотузок: рукав шланга, дріт, шнур фена.</summary>
    [CreateAssetMenu(fileName = "RopeConfig", menuName = "FireDemo/Rope Config")]
    public sealed class RopeConfig : ScriptableObject
    {
        [Tooltip("Відстань між точками, м. Менше — точніше чіпляється за тонке, але дорожче.")]
        [Min(0.05f)] public float SegmentLength = 0.2f;

        [Min(2)] public int MinPoints = 6;
        [Min(2)] public int MaxPoints = 100;

        [Tooltip("Ітерацій обмеження довжини за крок.")]
        [Min(1)] public int Iterations = 10;

        public Vector3 Gravity = new(0f, -9.81f, 0f);

        [Range(0.5f, 1f)] public float Damping = 0.97f;

        [Tooltip("Тертя точки, що торкається поверхні (0..1).")]
        [Range(0f, 1f)] public float Friction = 0.4f;

        [Tooltip("Дотик — зачеп за кут, якщо |normal.y| менше за це (підлога не рахується).")]
        [Range(0f, 1f)] public float WrapMaxNormalY = 0.7f;

        [Tooltip("Нижче цього зсуву за крок мотузка засинає, м.")]
        [Min(0f)] public float SleepThreshold = 0.0015f;

        [Tooltip("Кінець стрибнув далі за це — мотузку перекладаємо заново, м.")]
        [Min(0.5f)] public float TeleportDistance = 3f;

        public RopeSettings ToSettings() => new()
        {
            Iterations = Iterations,
            Gravity = Gravity,
            Damping = Damping,
            Friction = Friction,
            WrapMaxNormalY = WrapMaxNormalY,
            SleepThreshold = SleepThreshold,
            TeleportDistance = TeleportDistance,
        };
    }
}
