using UnityEngine;

namespace FireDemo.Hose
{
    /// <summary>Параметри пожежного шланга: рукав, струмінь, напір, допомога товариша, «політ».</summary>
    [CreateAssetMenu(fileName = "HoseConfig", menuName = "FireDemo/Hose Config")]
    public sealed class HoseConfig : ScriptableObject
    {
        [Header("Рукав")]
        [Tooltip("Довжина рукава від гідранта / машини, м (по горизонталі).")]
        [Min(1f)] public float HoseLength = 15f;
        [Tooltip("Жорсткість рукава на згин (0 — як шнурок, 1 — майже не гнеться).")]
        [Range(0f, 1f)] public float HoseStiffness = 0.92f;

        [Header("Струмінь")]
        [Tooltip("Дальність струменя, м.")]
        [Min(0.5f)] public float Range = 10f;

        [Tooltip("Як часто сервер рахує струмінь, с.")]
        [Min(0.02f)] public float TickInterval = 0.1f;

        [Tooltip("Радіус охолодження навколо точки, куди дістав струмінь, м.")]
        [Min(0.1f)] public float CoolingRadius = 1.4f;

        [Tooltip("Охолодження за секунду (інтенсивність вогню 0..1).")]
        [Min(0f)] public float CoolingPerSecond = 1.1f;

        [Tooltip("Скільки води (умовні літри) за секунду падає в калюжу.")]
        [Min(0f)] public float WaterPerSecond = 1f;

        [Tooltip("Вода проводить струм: гасіння електричного вогню чи води під струмом може вдарити.")]
        public bool ConductsElectricity = true;

        [Header("Напір")]
        [Tooltip("За скільки секунд безперервного струменя смуга напору заповнюється.")]
        [Min(0.1f)] public float PressureFillSeconds = 5f;

        [Tooltip("За скільки секунд повна смуга спадає до нуля (наконечник закритий або допомагають).")]
        [Min(0.1f)] public float PressureDecaySeconds = 2.5f;

        [Tooltip("Після повної смуги контроль повертається, коли напір спаде до цього рівня.")]
        [Range(0f, 0.99f)] public float ControlRegainLevel = 0.6f;

        [Header("Шланг переміг")]
        [Tooltip("Як часто кидає гравця, поки смуга повна, с.")]
        [Min(0.1f)] public float FlingInterval = 0.7f;

        [Tooltip("Сила кидка (зміна швидкості), м/с.")]
        [Min(0f)] public float FlingImpulse = 7f;

        [Tooltip("Скільки секунд гравець лежить після кидка (продовжується наступним кидком).")]
        [Min(0.1f)] public float FlingKnockSeconds = 1.2f;

        [Header("Допомога товариша")]
        [Tooltip("Помічник має стояти не далі, м.")]
        [Min(0.5f)] public float HelpRange = 2.5f;

        [Header("Відпущений шланг")]
        [Tooltip("Реактивна сила струменя на відпущений шланг, Н.")]
        [Min(0f)] public float LooseThrust = 60f;

        [Tooltip("Випадкове смикання відпущеного шланга, Н.")]
        [Min(0f)] public float LooseJitter = 35f;

        [Header("Розрив гідранта")]
        [Tooltip("Шанс розриву за секунду, поки вентиль гідранта відкритий (0.005 = 0.5%/с).")]
        [Range(0f, 1f)] public float BurstChancePerSecond = 0.005f;

        [Tooltip("Вибух відкидає гравців у цьому радіусі, м.")]
        [Min(0f)] public float BlastRadius = 3f;

        [Tooltip("Сила вибуху (зміна швидкості), м/с.")]
        [Min(0f)] public float BlastImpulse = 9f;

        [Min(0.1f)] public float BlastKnockSeconds = 2f;

        [Header("Гейзер")]
        [Tooltip("Над гідрантом у цьому радіусі гравця підкидає, м.")]
        [Min(0.1f)] public float GeyserRadius = 0.8f;

        [Tooltip("Висота стовпа, м (до неї гравця ще підкидає).")]
        [Min(0.5f)] public float GeyserHeight = 6f;

        [Tooltip("Сила підкидання вгору, м/с.")]
        [Min(0f)] public float GeyserLiftImpulse = 11f;

        [Min(0.1f)] public float GeyserKnockSeconds = 1.5f;

        [Tooltip("Бризки гасять вогонь у цьому радіусі, м.")]
        [Min(0f)] public float GeyserCoolingRadius = 2.5f;

        [Min(0f)] public float GeyserCoolingPerSecond = 0.6f;

        [Tooltip("Вода в калюжу довкола, л/с.")]
        [Min(0f)] public float GeyserWaterPerSecond = 1.5f;

        [Tooltip("Наскільки далеко від гідранта падає вода, м.")]
        [Min(0f)] public float GeyserSplashRadius = 1.2f;

        [Header("Відкритий патрубок (шланг від'єднали, вентиль відкритий)")]
        [Min(0.5f)] public float OutletRange = 6f;

        [Min(0.1f)] public float OutletCoolingRadius = 1f;

        [Min(0f)] public float OutletCoolingPerSecond = 0.7f;

        [Min(0f)] public float OutletWaterPerSecond = 1f;

        [Tooltip("Гравця в струмені ближче за це збиває, м.")]
        [Min(0f)] public float OutletKnockRange = 2f;

        [Min(0f)] public float OutletKnockImpulse = 6f;

        [Min(0.1f)] public float OutletKnockSeconds = 1.2f;

        [Header("Гідрант / патрубок — спільне")]
        [Tooltip("Як часто сервер рахує патрубок і гейзер, с.")]
        [Min(0.02f)] public float ConnectorTickInterval = 0.1f;

        [Tooltip("Як часто одного гравця може збити гейзер чи струмінь патрубка, с.")]
        [Min(0.1f)] public float WaterKnockCooldown = 1.5f;
    }
}
