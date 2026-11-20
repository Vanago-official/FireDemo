using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>Струм: удари, наелектризовані калюжі, шнури й дроти.</summary>
    [CreateAssetMenu(fileName = "ElectricConfig", menuName = "FireDemo/Electric Config")]
    public sealed class ElectricConfig : ScriptableObject
    {
        [Header("Удар струмом")]
        [Min(0f)] public float ShockDamage = 25f;
        [Tooltip("Скільки гравець лежить після удару, с.")]
        [Min(0.1f)] public float ShockKnockSeconds = 2f;
        [Tooltip("Сила поштовху (зміна швидкості), м/с.")]
        [Min(0f)] public float ShockImpulse = 5f;
        [Tooltip("Тремтіння камери того, кого б'є струмом (0..1); триває весь нокдаун.")]
        [Range(0f, 1f)] public float ShockShakeTrauma = 0.85f;
        [Tooltip("Частота тремтіння від струму (дрібне й часте), Гц-подібна.")]
        [Min(1f)] public float ShockShakeFrequency = 35f;
        [Tooltip("Повторний удар того самого гравця — не частіше, с.")]
        [Min(0f)] public float ShockCooldown = 2f;
        [Tooltip("Шанс удару за секунду гасіння електричного вогню водою.")]
        [Range(0f, 1f)] public float FireShockChancePerSecond = 0.3f;
        [Tooltip("Шанс удару за секунду, поки струмінь води б'є в наелектризовану воду.")]
        [Range(0f, 1f)] public float StreamShockChancePerSecond = 0.3f;

        [Header("Джерела")]
        [Tooltip("Вогонь ближче за це до живого джерела — електричний, м.")]
        [Min(0.1f)] public float ElectricalFireRadius = 1.5f;
        [Tooltip("Джерело, що лежить ближче за це від краю калюжі, теж її електризує, м.")]
        [Min(0f)] public float SourceInPuddleMargin = 0.2f;
        [Tooltip("Водойми (калюжі, ставок) з зазором між краями не більше цього — з'єднані, струм іде далі, м.")]
        [Min(0f)] public float WaterContactMargin = 0.1f;
        [Tooltip("Довжина шнура фена: далі вилка висмикується з розетки, м.")]
        [Min(0.5f)] public float DryerCordLength = 2.5f;
        [Tooltip("Жорсткість шнура фена на згин (0..1).")]
        [Range(0f, 1f)] public float DryerCordStiffness = 0.5f;
        [Tooltip("Довжина дроту від опори: далі дріт вириває з рук і тягне назад, м.")]
        [Min(1f)] public float WireLength = 8f;
        [Tooltip("Жорсткість дроту на згин (0..1).")]
        [Range(0f, 1f)] public float WireStiffness = 0.75f;
        [Tooltip("Сила, з якою натягнутий дріт тягне кінець назад, м/с².")]
        [Min(0f)] public float WirePullAcceleration = 25f;

        [Header("Сервер")]
        [Tooltip("Як часто сервер перераховує струм (калюжі, вогонь, удари), с.")]
        [Min(0.05f)] public float TickInterval = 0.2f;
    }
}
