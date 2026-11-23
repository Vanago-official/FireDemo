using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>Параметри локальних уламків скла (<see cref="GlassShatter"/>).</summary>
    [CreateAssetMenu(fileName = "GlassShatterConfig", menuName = "FireDemo/Glass Shatter Config")]
    public sealed class GlassShatterConfig : ScriptableObject
    {
        [Tooltip("Скільки уламків скла може бути в сцені одночасно (старі зникають першими).")]
        [Range(10, 400)] public int MaxShards = 160;
        [Tooltip("Променів-тріщин на шибку: базово + за кожен м² площі.")]
        [Min(4)] public int BaseRays = 5;
        [Min(0f)] public float RaysPerSquareMeter = 2f;
        [Min(4)] public int MaxRays = 12;
        [Tooltip("Кілець тріщин: 2 для малих шибок, 3 — від цієї площі, м².")]
        [Min(0.1f)] public float ThreeRingsArea = 2.5f;
        [Tooltip("Товщина уламка, м.")]
        [Min(0.002f)] public float Thickness = 0.016f;
        [Tooltip("Різати шматки на трикутники (гострі уламки) замість багатокутників.")]
        public bool Triangulate = true;

        [Tooltip("Швидкість у бік удару, м/с (мін, макс; біля точки удару — більша).")]
        public Vector2 PushSpeed = new(1.2f, 4.5f);
        [Tooltip("Розліт від точки удару в площині шибки, м/с.")]
        [Min(0f)] public float RadialSpeed = 1.4f;
        [Tooltip("Випадкова добавка до швидкості, м/с.")]
        [Min(0f)] public float RandomSpeed = 0.5f;
        [Tooltip("Обертання, рад/с.")]
        [Min(0f)] public float Spin = 10f;
        [Tooltip("Густина скла, кг/м³ (маса = густина × об'єм у межах нижче).")]
        [Min(1f)] public float Density = 2500f;
        [Min(0.005f)] public float MinMass = 0.02f;
        [Min(0.01f)] public float MaxMass = 0.8f;

        [Tooltip("Скільки уламок лежить, с (мін, макс), потім тане.")]
        public Vector2 Lifetime = new(6f, 9f);
        [Tooltip("Скільки уламок тане (зменшується), с.")]
        [Min(0.05f)] public float FadeTime = 0.6f;
        [Tooltip("Удар, з якого уламок дзенькає, м/с.")]
        [Min(0.1f)] public float TinkleSpeed = 1.3f;
        [Tooltip("Скільки разів уламок може дзенькнути.")]
        [Range(0, 5)] public int MaxTinkles = 2;
    }
}
