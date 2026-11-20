using UnityEngine;

namespace FireDemo.Health
{
    /// <summary>Здоров'я, нокдаун, захист костюма від вогню, перенесення товариша, швидка.</summary>
    [CreateAssetMenu(fileName = "HealthConfig", menuName = "FireDemo/Health Config")]
    public sealed class HealthConfig : ScriptableObject
    {
        [Header("Здоров'я")]
        [Min(1f)] public float MaxHealth = 100f;

        [Header("Нокдаун")]
        [Tooltip("Скільки гравець оглушений після того, як встав, с.")]
        [Min(0f)] public float StunDuration = 2f;
        [Tooltip("Множник швидкості під час оглушення.")]
        [Range(0.1f, 1f)] public float StunSpeedMultiplier = 0.5f;

        [Header("Захист костюма від вогню (шкала 0..1)")]
        [Tooltip("Наскільки за секунду падає захист, коли поруч вогонь (1 / 0.2 = 5 с у вогні).")]
        [Min(0.01f)] public float SuitDrainRate = 0.2f;
        [Tooltip("Наскільки за секунду костюм холоне (захист відновлюється).")]
        [Min(0.01f)] public float SuitRecoverRate = 0.1f;
        [Tooltip("Ближче цієї відстані до вузла, що горить, гравець «у вогні», м.")]
        [Min(0.1f)] public float FireContactRadius = 0.9f;
        [Tooltip("Далі цієї відстані вогонь костюм не гріє, м.")]
        [Min(1f)] public float FireHeatRadius = 15f;
        [Tooltip("Втрата здоров'я за секунду у вогні без захисту.")]
        [Min(0f)] public float FireDamagePerSecond = 20f;
        [Tooltip("Як часто сервер рахує нагрів гравців, с.")]
        [Min(0.05f)] public float HeatTickInterval = 0.2f;

        [Header("Перенесення товариша")]
        [Tooltip("Множник швидкості того, хто несе товариша (бігти не може).")]
        [Range(0.1f, 1f)] public float CarrySpeedMultiplier = 0.7f;
        [Tooltip("Де лежить товариш відносно носія (на плечі), м.")]
        public Vector3 CarryOffset = new(0f, 1.55f, 0.1f);

        [Header("Швидка")]
        [Tooltip("Наскільки близько до точки швидкої треба піднести товариша, м.")]
        [Min(0.5f)] public float AmbulanceRadius = 3f;
    }
}
