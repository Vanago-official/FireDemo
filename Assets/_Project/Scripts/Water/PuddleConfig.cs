using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// Калюжі в грі (поверх рідини з <see cref="FluidConfig"/>): як часто сервер рахує й шле воду,
    /// де «є вода» для гасіння, струму й ковзання. Об'єм — умовні «літри».
    /// </summary>
    [CreateAssetMenu(fileName = "PuddleConfig", menuName = "FireDemo/Puddle Config")]
    public sealed class PuddleConfig : ScriptableObject
    {
        [Tooltip("Крок симуляції рідини на сервері, с.")]
        [Min(0.005f)] public float SimulationStep = 1f / 30f;

        [Tooltip("Як часто сервер шле клієнтам змінені частинки, с.")]
        [Min(0.02f)] public float SyncInterval = 1f / 15f;

        [Tooltip("Як швидко клієнт доганяє позицію з мережі, 1/с.")]
        [Min(1f)] public float ClientSmoothing = 14f;

        [Tooltip("Точка «у воді», якщо частинка ближче за це по горизонталі, м.")]
        [Min(0.02f)] public float WaterReach = 0.2f;

        [Tooltip("Різниця висот, за якої точка ще «у воді», м.")]
        [Min(0.05f)] public float HeightTolerance = 0.4f;

        [Tooltip("Як часто сервер рахує острови, гасіння вогню й тіла у воді, с.")]
        [Min(0.05f)] public float TickInterval = 0.2f;

        [Header("Вогонь")]
        [Tooltip("Вогонь гасне, якщо вода ближче за це до його вузла, м.")]
        [Min(0f)] public float FireReach = 0.35f;
        [Tooltip("Охолодження вогню біля води за тік — достатньо, щоб погасити будь-який вогонь.")]
        [Min(0f)] public float FireCoolingPerTick = 2f;

        [Header("Тіла у воді")]
        [Tooltip("Радіус, у якому гравець розштовхує воду, м.")]
        [Min(0f)] public float PlayerPushRadius = 0.45f;
        [Tooltip("Наскільки сильно тіло захоплює воду (0..1 за крок).")]
        [Range(0f, 1f)] public float PushStrength = 0.35f;
        [Tooltip("Тіла повільніші за це воду не штовхають, м/с.")]
        [Min(0f)] public float PushMinSpeed = 0.4f;

        [Header("Підсковзнутися на калюжі")]
        [Tooltip("Чи ковзають на цій рідині (піна порошкового вогнегасника — ні).")]
        public bool Slippery = true;
        [Tooltip("Ноги вгору — підкидання, м/с.")]
        [Min(0f)] public float SlipLift = 2.5f;
        [Tooltip("Скільки лежить після падіння, с.")]
        [Min(0.1f)] public float SlipKnockSeconds = 1.2f;
        [Tooltip("Як часто сервер перевіряє гравців у калюжах, с.")]
        [Min(0.02f)] public float SlipTickInterval = 0.1f;

        [Header("Підсковзнутися: вхід у калюжу / піну")]
        [Tooltip("Шанс підсковзнутися, ступивши в калюжу чи піну на ходу (перевірка один раз на вхід; знову — після виходу).")]
        [Range(0f, 1f)] public float SlipEntryChance = 0.75f;
        [Tooltip("Ковзає на вході той, хто йде швидше за це, м/с (хода — так, стояти на місці — ні).")]
        [Min(0f)] public float SlipEntryMinSpeed = 2f;
        [Tooltip("Ривок: множник до горизонтальної швидкості в мить підсковзування.")]
        [Min(1f)] public float SlipBoostMultiplier = 2f;
        [Tooltip("Ривок: добавка швидкості в напрямку руху, м/с.")]
        [Min(0f)] public float SlipBoostAdd = 4f;
        [Tooltip("Швидкість, з якою розлітаються предмети з рук і слотів, м/с.")]
        [Min(0f)] public float SlipDropSpeed = 3.5f;
    }
}
