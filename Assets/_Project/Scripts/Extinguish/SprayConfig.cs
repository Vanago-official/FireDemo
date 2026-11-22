using UnityEngine;

namespace FireDemo.Extinguish
{
    /// <summary>
    /// Параметри спрею (пульверизатор, водяний / пінний вогнегасник). Один клас
    /// <see cref="SprayTool"/> — різні інструменти відрізняються лише цим конфігом.
    /// Заряд вимірюється в секундах безперервного розпилення.
    /// </summary>
    [CreateAssetMenu(fileName = "SprayConfig", menuName = "FireDemo/Spray Config")]
    public sealed class SprayConfig : ScriptableObject
    {
        [Header("Струмінь")]
        [Tooltip("Дальність струменя, м.")]
        [Min(0.5f)] public float Range = 5f;

        [Tooltip("Як часто сервер рахує струмінь, с.")]
        [Min(0.02f)] public float TickInterval = 0.1f;

        [Tooltip("Радіус охолодження навколо точки, куди дістав струмінь, м.")]
        [Min(0.1f)] public float CoolingRadius = 1f;

        [Tooltip("Охолодження за секунду (інтенсивність вогню 0..1).")]
        [Min(0f)] public float CoolingPerSecond = 0.5f;

        [Header("Заряд")]
        [Tooltip("Повний заряд — секунди безперервного розпилення.")]
        [Min(0.1f)] public float Capacity = 10f;

        [Tooltip("Випадковий розкид ємності: 0.25 = ±25%.")]
        [Range(0f, 0.9f)] public float CapacitySpread;

        [Tooltip("Чи можна набрати воду (ЛКМ, приціл на джерелі води).")]
        public bool Refillable;

        [Tooltip("Скільки секунд заряду набирається за секунду біля джерела.")]
        [Min(0f)] public float RefillPerSecond = 2f;

        [Tooltip("З якої відстані можна набрати воду, м.")]
        [Min(0.5f)] public float RefillReach = 2.5f;

        [Header("Вода й піна")]
        [Tooltip("Скільки води (умовні літри) за секунду вилітає в калюжу. 0 — без води.")]
        [Min(0f)] public float WaterPerSecond = 0.3f;

        [Tooltip("Скільки піни (умовні літри) за секунду вилітає. Більше 0 — пінний вогнегасник (агент — піна).")]
        [Min(0f)] public float FoamPerSecond;

        [Tooltip("Швидкість крапель біля сопла, м/с (як у частинок струменя).")]
        [Min(0.5f)] public float StreamSpeed = 12f;

        [Tooltip("Розкид крапель поперек струменя, м/с.")]
        [Min(0f)] public float StreamSpread = 0.4f;

        [Tooltip("Вода проводить струм: гасіння електричного вогню може вдарити гравця.")]
        public bool ConductsElectricity = true;

        [Header("Тріскання від удару (кинули чи впустили)")]
        [Tooltip("Імпульс удару, з якого балон може тріснути, Н·с. 0 — не тріскає (пульверизатор).")]
        [Min(0f)] public float BurstImpulse;
        [Tooltip("Шанс тріснути при такому ударі.")]
        [Range(0f, 1f)] public float BurstChance = 0.3f;
        [Tooltip("Радіус, де гасить залишок заряду, м.")]
        [Min(0.1f)] public float BurstRadius = 2f;
        [Tooltip("Скільки «секунд струменя» охолодження дає кожна секунда залишку при трісканні (усе разом — сильніше).")]
        [Min(0f)] public float BurstCoolingMultiplier = 2f;
        [Tooltip("Балон відлітає, як ракета, м/с.")]
        [Min(0f)] public float BurstKick = 8f;
    }
}
