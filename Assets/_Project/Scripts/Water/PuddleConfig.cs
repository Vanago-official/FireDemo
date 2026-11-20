using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>Калюжі від води (шланг, відро, вогнегасник). Об'єм — умовні «літри».</summary>
    [CreateAssetMenu(fileName = "PuddleConfig", menuName = "FireDemo/Puddle Config")]
    public sealed class PuddleConfig : ScriptableObject
    {
        [Tooltip("Максимум калюж; далі вода доливається в найближчу.")]
        [Range(1, 64)] public int MaxPuddles = 32;

        [Tooltip("Цільовий радіус = коефіцієнт × √об'єму, м.")]
        [Min(0.01f)] public float RadiusPerSqrtVolume = 0.5f;
        [Min(0.05f)] public float MinRadius = 0.25f;
        [Min(0.1f)] public float MaxRadius = 3f;

        [Tooltip("Швидкість розтікання, м/с.")]
        [Min(0.01f)] public float SpreadSpeed = 0.4f;

        [Tooltip("Вода ближче за це від краю калюжі доливається в неї, м.")]
        [Min(0f)] public float MergeMargin = 0.3f;

        [Tooltip("Різниця висот, за якої точка ще «в калюжі», м.")]
        [Min(0.05f)] public float HeightTolerance = 0.4f;

        [Tooltip("Як часто сервер оновлює калюжі (розтікання, гасіння вогню), с.")]
        [Min(0.05f)] public float TickInterval = 0.2f;

        [Tooltip("Охолодження вогню в калюжі за тік — достатньо, щоб погасити будь-який вогонь.")]
        [Min(0f)] public float FireCoolingPerTick = 2f;

        [Header("Підсковзнутися на калюжі")]
        [Tooltip("Ковзає лише той, хто біжить швидше за це, м/с.")]
        [Min(0f)] public float SlipMinSpeed = 5.5f;
        [Tooltip("Шанс підсковзнутися за секунду бігу по калюжі (0.15 — у середньому раз на ~7 с).")]
        [Range(0f, 5f)] public float SlipChancePerSecond = 0.15f;
        [Tooltip("Швидкість, з якою несе вперед: множник до швидкості бігу.")]
        [Min(0f)] public float SlipSpeedMultiplier = 1.4f;
        [Tooltip("Ноги вгору — підкидання, м/с.")]
        [Min(0f)] public float SlipLift = 2.5f;
        [Tooltip("Скільки лежить після падіння, с.")]
        [Min(0.1f)] public float SlipKnockSeconds = 1.2f;
        [Tooltip("Як часто сервер перевіряє гравців у калюжах, с.")]
        [Min(0.02f)] public float SlipTickInterval = 0.1f;
    }
}
