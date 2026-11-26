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

        [Header("Падіння й удари тілом")]
        [Tooltip("З такої швидкості приземлення / удару тілом (м/с) болить. 10 м/с ≈ падіння з 2.5 м.")]
        [Min(0f)] public float FallDamageMinSpeed = 10f;
        [Tooltip("Здоров'я за кожен м/с понад поріг.")]
        [Min(0f)] public float FallDamagePerSpeed = 6f;
        [Tooltip("З такої швидкості ще й збиває з ніг, м/с (≈ падіння з 5 м).")]
        [Min(0f)] public float FallKnockSpeed = 14f;
        [Min(0.1f)] public float FallKnockSeconds = 1.5f;
        [Tooltip("Сервер не вірить швидкості, більшій за цю, м/с.")]
        [Min(1f)] public float FallMaxReportedSpeed = 40f;
        [Tooltip("Не частіше одного удару за стільки секунд (тіло підстрибує).")]
        [Min(0f)] public float FallCooldown = 0.4f;
        [Tooltip("Удари, між якими менше цього, — одне падіння: шкода за найсильнішим ударом, а не сумою, с.")]
        [Min(0f)] public float FallComboWindow = 1.5f;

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

        [Header("Гравець горить")]
        [Tooltip("Шкода, поки гравець горить поза вогнем, HP/с. Займається, щойно вогонь почав віднімати здоров'я.")]
        [Min(0f)] public float BurnDamagePerSecond = 4f;

        [Tooltip("Як часто гравець, що горить, підпалює вузол вогню поруч, разів/с (у середньому).")]
        [Min(0f)] public float BurnSpreadPerSecond = 0.25f;

        [Tooltip("Наскільки далеко від гравця може зайнятися вузол, м.")]
        [Min(0.1f)] public float BurnSpreadRadius = 1.5f;

        [Tooltip("Тіло гравця для влучання струменя: висота й радіус капсули, м.")]
        [Min(0.5f)] public float BurnBodyHeight = 1.8f;
        [Min(0.1f)] public float BurnBodyRadius = 0.4f;

        [Header("Перенесення товариша")]
        [Tooltip("Множник швидкості того, хто несе товариша (бігти не може).")]
        [Range(0.1f, 1f)] public float CarrySpeedMultiplier = 0.7f;
        [Tooltip("Де лежить товариш відносно носія (на плечі), м.")]
        public Vector3 CarryOffset = new(0f, 1.55f, 0.1f);

        [Header("Швидка")]
        [Tooltip("Наскільки близько до точки швидкої треба піднести товариша, м.")]
        [Min(0.5f)] public float AmbulanceRadius = 3f;

        [Header("Підйом після поразки")]
        [Tooltip("Скільки секунд після підйому (чекпойнт, швидка, рестарт) гравця не можна поранити й підпалити.")]
        [Min(0f)] public float ReviveGraceSeconds = 5f;
        [Tooltip("Вогонь у цьому радіусі від точки підйому гасне, м.")]
        [Min(0f)] public float ReviveClearRadius = 3.5f;
        [Tooltip("Гравець ближче за це до точки швидкої лікується, м (вся машина — в радіусі).")]
        [Min(0.5f)] public float AmbulanceHealRadius = 5.5f;
        [Tooltip("Скільки здоров'я за секунду відновлює гравець біля швидкої.")]
        [Min(0f)] public float AmbulanceHealPerSecond = 40f;
    }
}
