using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>Числа взаємодії: дальність, кидок, перенесення перед прицілом.</summary>
    [CreateAssetMenu(fileName = "InteractionConfig", menuName = "FireDemo/Interaction Config")]
    public sealed class InteractionConfig : ScriptableObject
    {
        [Header("Дальність")]
        [Tooltip("Дальність прицілу для взаємодії, м.")]
        [Min(0.5f)] public float Reach = 3f;
        [Tooltip("«Магніт» прицілу: якщо промінь влучив поруч із предметом (ближче за цей радіус), береться предмет, м.")]
        [Min(0f)] public float AimAssistRadius = 0.35f;
        [Tooltip("Запас дальності на сервері (затримка мережі), м.")]
        [Min(0f)] public float ServerReachTolerance = 0.75f;

        [Header("Предмет у руках")]
        [Tooltip("Де висить предмет у руках, відносно ніг гравця (x — вправо, z — вперед).")]
        public Vector3 HoldOffset = new Vector3(0.28f, 1.38f, 0.6f);

        [Tooltip("Підбір: скільки предмет лежить на місці, поки рука до нього тягнеться, с.")]
        [Min(0f)] public float PickupFlyDelay = 0.075f;

        [Tooltip("Підбір: за скільки предмет долітає з місця в руки, с.")]
        [Min(0.01f)] public float PickupFlySeconds = 0.15f;

        [Header("Скинути / кинути (Q)")]
        [Tooltip("Коротше за це — просто скинути, довше — заряджати кидок, с.")]
        [Min(0.05f)] public float TapThreshold = 0.2f;
        [Tooltip("Час повного заряду кидка після порогу, с.")]
        [Min(0.1f)] public float MaxChargeTime = 1f;
        [Tooltip("Швидкість, з якою предмет скидається вперед, м/с.")]
        [Min(0f)] public float DropSpeed = 1f;
        [Min(0f)] public float ThrowSpeedMin = 6f;
        [Min(0f)] public float ThrowSpeedMax = 16f;
        [Tooltip("Предмети, важчі за цю масу, летять повільніше, кг.")]
        [Min(0.1f)] public float ThrowReferenceMass = 2f;

        [Header("Схопити тіло (ЛКМ): пружина від руки до точки захоплення")]
        [Tooltip("Найменша відстань від очей до точки захоплення, м.")]
        [Min(0.5f)] public float CarryMinDistance = 1.2f;
        [Tooltip("Жорсткість пружини, 1/с². Більше — тугіше тримається біля руки.")]
        [Min(1f)] public float GrabStiffness = 150f;
        [Tooltip("Згасання пружини, 1/с. Менше — більше гойдається.")]
        [Min(0f)] public float GrabDamping = 12f;
        [Tooltip("Найбільша сила руки, Н. Тіло, важче за сила/9.8 кг, не піднімеш — лише волочиш.")]
        [Min(1f)] public float GrabMaxForce = 300f;
        [Tooltip("Гасіння обертання схопленого тіла, 1/с (щоб не крутилося, як дзиґа).")]
        [Min(0f)] public float GrabAngularDamping = 3f;
        [Tooltip("Якщо точка захоплення застрягла далі за це від руки — відпустити, м.")]
        [Min(0.5f)] public float CarryBreakDistance = 3f;
        [Tooltip("Без оновлень прицілу довше за це — відпустити, с.")]
        [Min(0.1f)] public float CarryTimeout = 0.5f;

        [Header("Штовхання тілом (вбіг у предмет чи двері)")]
        [Tooltip("Найбільший імпульс одного поштовху, Н·с. Легке летить зі швидкістю гравця, важке ледь зсувається.")]
        [Min(0f)] public float ShoveMaxImpulse = 40f;
        [Tooltip("Як часто власник шле поштовх одній і тій самій цілі, с.")]
        [Min(0.02f)] public float ShoveInterval = 0.1f;
        [Tooltip("Повільніше за це (м/с) у ціль не штовхаємо.")]
        [Min(0f)] public float ShoveMinSpeed = 0.3f;
        [Tooltip("Сервер не приймає поштовх, якщо точка далі за це від гравця, м.")]
        [Min(0.5f)] public float ShoveReach = 3f;

        [Header("Мережа")]
        [Tooltip("Як часто власник шле напрямок прицілу, поки щось тягне чи використовує, с.")]
        [Min(0.02f)] public float AimSendInterval = 0.05f;
    }
}
